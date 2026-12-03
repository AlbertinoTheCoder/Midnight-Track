using UnityEngine;

namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  const string DispatchSaveKey="MidnightTrack.DispatchSave.v1";
  [System.Serializable] sealed class DispatchSave
  {
   public int version=1, unlocked=1, shift=1, credits, crew;
   public bool clearedLast;
  }
  DispatchSave dispatchSave=new DispatchSave();
  bool dispatchOpen,dispatchShiftList,dispatchPracticeRun,dispatchCrewOpen;
  bool DispatchAtMainMenu=>!tutorialActive&&!complete&&!lost&&!stationBoarding&&shiftPassengerCount<=0&&elapsed<=.25f;
  bool CanHireAtMainMenu=>paused&&dispatchCrewOpen&&DispatchAtMainMenu&&CanWriteDispatchSave;
  int dispatchShiftPage,dispatchPending=-1,tutorialReturnShift,tutorialReturnCredits,tutorialReturnCrew;
  bool tutorialReturnHard,tutorialReturnPractice;
  int CrewSaveMask(){int mask=0;for(int i=0;i<CrewRoleCount;i++)if(crewHired[i])mask|=1<<i;return mask;}
  void ApplyCrewSaveMask(int mask)
  {
   for(int i=0;i<CrewRoleCount;i++){
    crewHired[i]=(mask&(1<<i))!=0;
    if(stationCrew[i])stationCrew[i].SetActive(crewHired[i]);
    if(!crewHired[i])crewAlreadyBoarded[i]=false;
   }
  }
  void LoadDispatchSave()
  {
   DispatchSave read=null;
   if(PlayerPrefs.HasKey(DispatchSaveKey)){
    try{read=JsonUtility.FromJson<DispatchSave>(PlayerPrefs.GetString(DispatchSaveKey));}
    catch(System.ArgumentException){ } 
   }
   dispatchSave=read!=null&&read.version==1?read:new DispatchSave();
   dispatchSave.unlocked=Mathf.Clamp(dispatchSave.unlocked,1,99);
   dispatchSave.shift=Mathf.Clamp(dispatchSave.shift,1,dispatchSave.unlocked);
   dispatchSave.credits=Mathf.Clamp(dispatchSave.credits,0,999999);
   dispatchSave.crew&=(1<<CrewRoleCount)-1;
   shiftLevel=dispatchSave.shift;stationCredits=dispatchSave.credits;ApplyCrewSaveMask(dispatchSave.crew);
  }
  bool CanWriteDispatchSave=>!hardMode&&!tutorialActive&&!dispatchPracticeRun;
  void SaveDispatchCheckpoint()
  {
   if(!CanWriteDispatchSave)return;
   dispatchSave.shift=Mathf.Clamp(shiftLevel,1,dispatchSave.unlocked);
   dispatchSave.credits=Mathf.Clamp(stationCredits,0,999999);dispatchSave.crew=CrewSaveMask();
   PlayerPrefs.SetString(DispatchSaveKey,JsonUtility.ToJson(dispatchSave));PlayerPrefs.Save();
  }
  void SaveDispatchArrival()
  {
   if(!CanWriteDispatchSave){stationCredits+=80+shiftLevel*20;return;}
   // Payout once per newly completed shift; replay never unlocks a later shift early.
   if(shiftLevel==dispatchSave.unlocked&&(shiftLevel<99||!dispatchSave.clearedLast)){
    stationCredits+=80+shiftLevel*20;
    dispatchSave.unlocked=Mathf.Min(99,shiftLevel+1);
    if(shiftLevel==99)dispatchSave.clearedLast=true;
   }
   int here=shiftLevel;shiftLevel=Mathf.Min(99,here+1);
   SaveDispatchCheckpoint();shiftLevel=here;
  }
  void SaveDispatchHire()
  {
   if(!CanWriteDispatchSave)return;
   int here=shiftLevel;shiftLevel=Mathf.Min(dispatchSave.unlocked,here+1);
   SaveDispatchCheckpoint();shiftLevel=here;
  }
  void PrepareDispatchShift(int level)
  {
   // Clear the active incident before removing any riders or props it refers to.
   ResetRun();
   ClearDepartingPassengers();
   for(int i=0;i<CrewRoleCount;i++)crewAlreadyBoarded[i]=false;
   shiftLevel=Mathf.Clamp(level,1,99);
   ResetFaultTimers();dispatchOpen=dispatchShiftList=dispatchCrewOpen=false;dispatchPending=-1;playerSettingsOpen=false;
  }
  void RestartOrSelectDispatchShift(int level,bool select)
  {
   if(select&&(hardMode||level<1||level>dispatchSave.unlocked))return;
   if(select&&dispatchPracticeRun){
    stationCredits=dispatchSave.credits;ApplyCrewSaveMask(dispatchSave.crew);
    dispatchPracticeRun=false;playtestSpeed=1;playtestDestination=0;
   }
   PrepareDispatchShift(level);
   SaveDispatchCheckpoint();
   StartOrResumeNightShift();
  }
  bool DispatchHasLiveShift=>!complete&&!lost&&(elapsed>.25f||stationBoarding);
  void RequestDispatchChange(int choice)
  {
   if(DispatchHasLiveShift){dispatchPending=choice;return;}
   ApplyDispatchChange(choice);
  }
  void RequestDispatchMainMenu()
  {
   if(DispatchHasLiveShift){dispatchPending=-4;return;}
   ReturnToDispatchMainMenu();
  }
  void ReturnToDispatchMainMenu()
  {
   // Only the station checkpoint survives. Do not write while leaving a shift.
   hardMode=dispatchPracticeRun=playtestOpen=false;
   playtestSpeed=1;playtestDestination=0;
   LoadDispatchSave();
   PrepareDispatchShift(dispatchSave.shift);
   ApplyHardLights();SetPause(true);
  }
  void ResetDispatchCampaign()
  {
   if(!paused||!DispatchAtMainMenu||!CanWriteDispatchSave)return;
   dispatchSave=new DispatchSave();
   stationCredits=0;ApplyCrewSaveMask(0);
   PrepareDispatchShift(1);
   SaveDispatchCheckpoint();
   SetPause(true);
  }
  // 0 restarts, -2 starts training, -3 exits training, -4 returns to title, -5 resets the campaign, positive selects a shift.
  void ApplyDispatchChange(int choice)
  {
   dispatchPending=-1;
   if(choice==-3)EndTutorial();
   else if(choice==-2)BeginTutorial();
   else if(choice==-4)ReturnToDispatchMainMenu();
   else if(choice==-5)ResetDispatchCampaign();
   else RestartOrSelectDispatchShift(choice==0?shiftLevel:choice,choice>0);
  }
  void StartTutorialSandbox()
  {
   tutorialReturnShift=complete&&!hardMode&&!dispatchPracticeRun?dispatchSave.shift:shiftLevel;
   tutorialReturnCredits=stationCredits;tutorialReturnCrew=CrewSaveMask();
   tutorialReturnHard=hardMode;tutorialReturnPractice=dispatchPracticeRun;
   dispatchPracticeRun=true;hardMode=false;
   PrepareDispatchShift(1);
   ApplyHardLights();ApplyCrewSaveMask(0);stationCredits=0;
   // Training has no riders, timer, or chance of loss, and does not touch the campaign.
   SetPause(false);
  }
  void ReturnFromTutorialSandbox()
  {
   hardMode=tutorialReturnHard;dispatchPracticeRun=tutorialReturnPractice;
   stationCredits=tutorialReturnCredits;ApplyCrewSaveMask(tutorialReturnCrew);
   PrepareDispatchShift(tutorialReturnShift);
   ApplyHardLights();SetPause(true);
  }
  bool TickDispatchInput()
  {
   if(playerSettingsOpen&&dispatchPending!=-5&&TickPlayerSettingsInput())return true;
   if(Press(KeyCode.Escape)){
    if(dispatchPending!=-1){dispatchPending=-1;return true;}
    if(tutorialActive){SetPause(!paused);return true;}
    if(dispatchShiftList){dispatchShiftList=false;return true;}
    if(dispatchCrewOpen){dispatchCrewOpen=false;return true;}
    if(complete){dispatchOpen=!dispatchOpen;return true;}
    if(lost){dispatchOpen=true;return true;}
    if(paused){StartOrResumeNightShift();return true;}
    CloseGhostAnnouncementPanel();ClosePanelJob();SetPause(true);dispatchOpen=true;
    return true;
   }
   if(!paused)return false;
   if(complete&&!dispatchOpen)return false; // Let the station's shop handle its hotkeys.
   if(dispatchCrewOpen){
    if(CanHireAtMainMenu){
     for(int role=0;role<CrewRoleCount;role++)
      if(Press((KeyCode)((int)KeyCode.Alpha1+role))){HireTech(role);break;}
    }
    return true;
   }
   if(dispatchShiftList||dispatchPending!=-1)return true;
   if(Press(KeyCode.R)&&(lost||!complete)&&!tutorialActive){RequestDispatchChange(0);return true;}
   if(Press(KeyCode.Return)&&!lost&&!complete)StartOrResumeNightShift();
   return true;
  }
  bool DispatchButton(Rect r,string label,Color accent,bool enabled=true)
  {
   var was=GUI.enabled;GUI.enabled=was&&enabled;
   Draw(r,enabled?(r.Contains(Event.current.mousePosition)?Color.white:accent):new Color(.14f,.22f,.24f));
   bool click=GUI.Button(r,label,hudButton);
   GUI.enabled=was;return click;
  }
  static readonly Color DispatchInk=new Color(.023f,.047f,.066f);
  static readonly Color DispatchDeck=new Color(.049f,.082f,.103f);
  static readonly Color DispatchRowColor=new Color(.076f,.116f,.139f);
  static readonly Color DispatchLine=new Color(.19f,.29f,.33f);
  static readonly Color DispatchPaper=new Color(.94f,.925f,.86f);
  static readonly Color DispatchMuted=new Color(.62f,.72f,.73f);
  static readonly Color DispatchGold=new Color(.86f,.67f,.37f);
  GUIStyle boardTitle,boardSmall,boardBody,boardNumber,boardButtonText,boardButtonDark,boardButtonHint,boardDimText;
  GUIStyle BoardStyle(int size,Color textColor,bool bold=false,bool wrap=false)
  {
   var st=new GUIStyle(footer){fontSize=size,alignment=TextAnchor.MiddleLeft,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,wordWrap=wrap,clipping=TextClipping.Clip,padding=new RectOffset(0,0,0,0)};
   st.normal.textColor=textColor;return st;
  }
  void EnsureDispatchBoardStyles()
  {
   if(boardTitle!=null)return;
   boardTitle=BoardStyle(33,DispatchPaper,true);
   boardSmall=BoardStyle(11,DispatchGold,true);
   boardBody=BoardStyle(13,DispatchMuted,false,true);
   boardNumber=BoardStyle(23,DispatchPaper,true);
   boardButtonText=BoardStyle(15,DispatchPaper,true);
   boardButtonDark=BoardStyle(16,DispatchInk,true);
   boardButtonHint=BoardStyle(11,DispatchMuted,true);
   boardDimText=BoardStyle(13,new Color(.53f,.63f,.66f),true);
  }
  bool BoardButton(Rect r,string label,string key,bool primary=false,bool enabled=true,bool danger=false)
  {
   var input=GUI.enabled;bool hot=input&&enabled&&r.Contains(Event.current.mousePosition);
   var color=!enabled?DispatchInk:primary?(hot?Color.white:HudMint):hot?new Color(.14f,.22f,.24f):DispatchRowColor;
   if(danger&&enabled&&primary)color=hot?new Color(1f,.77f,.72f):new Color(.93f,.58f,.52f);
   Draw(r,color);Draw(new Rect(r.x,r.yMax-1f,r.width,1f),primary?new Color(.16f,.38f,.33f):DispatchLine);
   if(hot&&!primary)Draw(new Rect(r.x,r.y,2,r.height),danger?HudRed:DispatchGold);
   GUI.enabled=input&&enabled;
   bool clicked=GUI.Button(r,GUIContent.none,GUIStyle.none);
   GUI.enabled=input;
   var labelStyle=!enabled?boardDimText:primary?boardButtonDark:boardButtonText;
   var keyStyle=primary?boardButtonDark:boardButtonHint;
   var caption=new GUIContent(label);
   var shortcut=new GUIContent(key);
   Rect captionBox,badge;
   LayoutDispatchButtonText(r,caption,shortcut,labelStyle,keyStyle,out captionBox,out badge);
   GUI.Label(captionBox,caption,labelStyle);
   if(badge.width>0){
    Draw(badge,primary?new Color(.14f,.54f,.43f,.27f):DispatchInk);
    GUI.Label(new Rect(badge.x+7f,badge.y,badge.width-14f,badge.height),shortcut,keyStyle);
   }
   return clicked;
  }
  static void LayoutDispatchButtonText(Rect button,GUIContent label,GUIContent key,GUIStyle labelStyle,GUIStyle keyStyle,out Rect caption,out Rect badge)
  {
   float available=Mathf.Max(0,button.width-24f);
   float keyWidth=string.IsNullOrEmpty(key.text)?0f:Mathf.Ceil(keyStyle.CalcSize(key).x)+20f;
   float labelWidth=Mathf.Ceil(labelStyle.CalcSize(label).x);
   if(keyWidth>0f&&labelWidth+keyWidth+10f>available)keyWidth=0f;
   badge=keyWidth>0f?new Rect(button.xMax-12f-keyWidth,button.center.y-10f,keyWidth,20f):Rect.zero;
   caption=new Rect(button.x+12f,button.y,available-(keyWidth>0f?keyWidth+10f:0f),button.height);
  }
  void DispatchRouteArt(Rect side)
  {
   GUI.BeginGroup(side);
   Draw(new Rect(0,0,side.width,side.height),new Color(.039f,.077f,.094f));
   float xx=28f,top=166f,bottom=side.height-40f;
   var rail=new Color(.54f,.43f,.27f);
   Draw(new Rect(xx,top,2,bottom-top),rail);
   for(int i=0;i<5;i++){
    float y=Mathf.Lerp(top,bottom,i/4f);
    bool focus=i==Mathf.Clamp(shiftLevel-1,0,4);
    Draw(new Rect(xx-4,y-4,10,10),focus?HudMint:rail);
    Draw(new Rect(xx-2,y-2,6,6),focus?new Color(.16f,.32f,.29f):DispatchInk);
    if(i==0||i==4||focus)
     GUI.Label(new Rect(xx+17,y-11,side.width-xx-21,22),i==0?"DEPOT":i==4?"TERMINAL":"ON ROUTE",boardSmall);
   }
   for(int i=0;i<8;i++)Draw(new Rect(15+i*19,side.height-16,13,2),new Color(.25f,.22f,.16f));
   GUI.Label(new Rect(22,25,side.width-30,20),"SERVICE BOARD",boardSmall);
   GUI.Label(new Rect(22,49,side.width-28,36),tutorialActive?"T / 01":"MT / 03",boardNumber);
   GUI.Label(new Rect(22,88,side.width-28,32),tutorialActive?"TRAINING LINK":"NIGHT SERVICE",boardButtonHint);
   GUI.EndGroup();
  }
  void DrawDispatchMenu(float sw,float sh)
  {
   EnsureDispatchBoardStyles();
   Draw(new Rect(0,0,sw,sh),new Color(.012f,.026f,.039f,.84f));
   if(playerSettingsOpen){
    bool active=GUI.enabled;GUI.enabled=active&&dispatchPending!=-5;
    DrawPlayerSettings(sw,sh);GUI.enabled=active;
    if(dispatchPending==-5)DrawDispatchConfirmation(sw,sh);
    return;
   }
   bool lesson=tutorialActive;
   float w=Mathf.Min(776,sw-32),h=420f,x=(sw-w)*.5f,y=(sh-h)*.5f;
   float sidebar=w>=658f?174f:0f;
   Draw(new Rect(x-3,y+5,w+6,h+7),new Color(0,0,0,.34f));Draw(new Rect(x,y,w,h),DispatchInk);
   if(sidebar>0){DispatchRouteArt(new Rect(x+1,y+1,sidebar-1,h-2));Draw(new Rect(x+sidebar-1,y,1,h),DispatchLine);}
   Draw(new Rect(x,y,w,2),DispatchGold);Draw(new Rect(x,y+h-1,w,1),DispatchLine);
   float l=x+sidebar+23,cw=w-sidebar-46;
   string mode=lesson?"CAPTAIN VALE  /  TRAINING":hardMode?"HARD MODE  /  DISPATCH":dispatchPracticeRun?"PLAYTEST  /  DISPATCH":"NIGHT SERVICE  /  DISPATCH";
   GUI.Label(new Rect(l,y+18,cw,20),mode,boardSmall);
   string heading=lesson?"Tutorial paused":dispatchCrewOpen?"Hire crew":dispatchShiftList?"Choose a shift":lost?"Signal lost":complete?"Station reached":DispatchHasLiveShift?"Shift paused":"Midnight Track";
   GUI.Label(new Rect(l,y+40,cw,49),heading,boardTitle);
   Draw(new Rect(l,y+91,cw,1),DispatchLine);
   var stamp=new Rect(l,y+105,cw,61);Draw(stamp,DispatchDeck);
   if(lesson)
   {
    GUI.Label(new Rect(l+12,y+112,cw-24,20),"PRACTICE SESSION",boardSmall);
    GUI.Label(new Rect(l+12,y+133,cw-24,26),"Your repair and radio briefing are on hold.",boardBody);
   }
   else
   {
    Draw(new Rect(l+cw*.5f,y+116,1,39),DispatchLine);
    GUI.Label(new Rect(l+12,y+112,cw*.5f-20,18),"CURRENT SHIFT",boardButtonHint);
    GUI.Label(new Rect(l+12,y+130,cw*.5f-20,28),shiftLevel.ToString("00"),boardNumber);
    GUI.Label(new Rect(l+cw*.5f+12,y+112,cw*.5f-20,18),"CREW BALANCE",boardButtonHint);
    GUI.Label(new Rect(l+cw*.5f+12,y+130,cw*.5f-20,28),stationCredits+" CR",boardNumber);
   }
   bool wasEnabled=GUI.enabled;GUI.enabled=wasEnabled&&dispatchPending==-1;
   if(lesson)
   {
    if(BoardButton(new Rect(l,y+183,cw,47),"Resume tutorial","ESC",primary:true))SetPause(false);
    if(BoardButton(new Rect(l,y+242,cw,38),"Settings",">"))playerSettingsOpen=true;
    if(BoardButton(new Rect(l,y+292,cw,38),"Exit tutorial",">",danger:true))dispatchPending=-3;
    GUI.Label(new Rect(l,y+350,cw,41),"Training is separate from your campaign save.",boardBody);
   }
   else if(dispatchCrewOpen)
   {
    for(int role=0;role<CrewRoleCount;role++)DrawDepotHireCard(new Rect(l,y+175+role*39f,cw,35f),role);
    if(BoardButton(new Rect(l,y+375,cw,32),"Back to main menu","ESC"))dispatchCrewOpen=false;
   }
   else if(dispatchShiftList)
   {
    const int pageSize=9;
    int maxPage=Mathf.Max(0,(dispatchSave.unlocked-1)/pageSize);dispatchShiftPage=Mathf.Clamp(dispatchShiftPage,0,maxPage);
    float bw=(cw-16)/3f;
    for(int i=0;i<pageSize;i++){
     int level=dispatchShiftPage*pageSize+i+1;if(level>99)break;
     var bounds=new Rect(l+(bw+8)*(i%3),y+182+(i/3)*40,bw,33);
     if(BoardButton(bounds,level>dispatchSave.unlocked?$"Locked {level:00}":$"Shift {level:00}","",primary:level==shiftLevel&&level<=dispatchSave.unlocked,enabled:level<=dispatchSave.unlocked))RequestDispatchChange(level);
    }
    if(BoardButton(new Rect(l,y+315,cw*.45f,35),"Back","ESC"))dispatchShiftList=false;
    if(BoardButton(new Rect(l+cw-94,y+315,42,35),"<","",enabled:dispatchShiftPage>0))dispatchShiftPage--;
    if(BoardButton(new Rect(l+cw-42,y+315,42,35),">","",enabled:dispatchShiftPage<maxPage))dispatchShiftPage++;
    GUI.Label(new Rect(l,y+365,cw,30),$"Clearing a shift unlocks the next.   {dispatchSave.unlocked:00} available.",boardBody);
   }
   else
   {
    string resume=complete?"Back to depot":lost?"Restart shift":DispatchHasLiveShift?"Resume shift":"Start shift";
    if(BoardButton(new Rect(l,y+182,cw,44),resume,complete?"ESC":lost?"R":"ENTER",primary:true,danger:lost)){
     if(complete)dispatchOpen=false;else if(lost)RequestDispatchChange(0);else StartOrResumeNightShift();
    }
    float half=(cw-10)*.5f;
    if(BoardButton(new Rect(l,y+239,half,37),"Unlocked shifts","",enabled:!hardMode)){dispatchShiftList=true;dispatchShiftPage=Mathf.Clamp((shiftLevel-1)/9,0,(dispatchSave.unlocked-1)/9);}
    if(BoardButton(new Rect(l+half+10,y+239,half,37),"Settings",">"))playerSettingsOpen=true;
    if(BoardButton(new Rect(l,y+286,half,37),"Tutorial",">"))RequestDispatchChange(-2);
    if(DispatchAtMainMenu&&CanWriteDispatchSave){
     if(BoardButton(new Rect(l+half+10,y+286,half,37),"Hire crew",">"))dispatchCrewOpen=true;
    }else if(BoardButton(new Rect(l+half+10,y+286,half,37),"Restart shift","R",enabled:!complete&&!lost))RequestDispatchChange(0);
    if(!DispatchAtMainMenu||!CanWriteDispatchSave){
     if(BoardButton(new Rect(l,y+332,cw,36),"Return to Main Menu",">",danger:!lost&&!complete))RequestDispatchMainMenu();
    }
    Draw(new Rect(l,y+379,cw,1),DispatchLine);
    GUI.Label(new Rect(l,y+384,cw,27),hardMode||dispatchPracticeRun?"Playtest changes do not affect your campaign.":"Progress, credits and crew autosave at stations.",boardBody);
   }
   GUI.enabled=wasEnabled;
   DrawDispatchConfirmation(sw,sh);
  }
  void DrawDispatchConfirmation(float sw,float sh)
  {
   if(dispatchPending!=-1)
   {
    Draw(new Rect(0,0,sw,sh),new Color(.012f,.020f,.03f,.87f));
    float modalW=Mathf.Min(440,sw-32);
    var c=new Rect((sw-modalW)*.5f,(sh-172)*.5f,modalW,172);
    Draw(c,DispatchInk);Draw(new Rect(c.x,c.y,c.width,2),DispatchGold);
    bool exit=dispatchPending==-3, toMain=dispatchPending==-4, reset=dispatchPending==-5;
    GUI.Label(new Rect(c.x+18,c.y+14,c.width-36,28),reset?"RESET CAMPAIGN PROGRESS?":exit?"EXIT PILOT TRAINING?":"LEAVE THIS SHIFT?",boardButtonText);
    GUI.Label(new Rect(c.x+18,c.y+46,c.width-36,54),reset?"This permanently clears unlocked shifts, credits and hired crew. Your settings stay.":exit?"Your current tutorial attempt ends. Your campaign save stays as it was.":"You'll lose progress in this shift. Saved credits, crew and unlocked shifts stay.",boardBody);
    if(BoardButton(new Rect(c.x+18,c.y+114,(c.width-46)*.5f,37),"Cancel","ESC"))dispatchPending=-1;
    if(BoardButton(new Rect(c.center.x+5,c.y+114,(c.width-46)*.5f,37),reset?"Reset Progress":exit?"Exit tutorial":toMain?"Return to Main Menu":"Continue",">",primary:true,danger:reset||exit||toMain))ApplyDispatchChange(dispatchPending);
   }
  }
 }
}
