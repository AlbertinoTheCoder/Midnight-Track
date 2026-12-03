using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
  static readonly bool PlaytestToolsEnabled=true;
#else
  static readonly bool PlaytestToolsEnabled=false;
#endif
  bool playtestOpen;
  int playtestSpeed=1,playtestDestination;
  string playtestShiftText="";
  GUIStyle playtestEntry;
  static readonly int[] PlaytestSpeeds={1,2,4,8};
  float PlaytestClockDelta(float dt)=>PlaytestToolsEnabled?dt*playtestSpeed:dt;
  void ShowPlaytestPanel(bool value)
  {
   if(value&&!playtestOpen)playtestShiftText=Mathf.Min(shiftLevel+1,99).ToString();
   playtestOpen=value;
   SyncPlayerCursor();
   PauseNightScore(value||paused);
   SetOverheatingVentPaused(value||paused||ghostPanelActive);
  }
  bool TickPlaytestPanelInput()
  {
   if(!PlaytestToolsEnabled)return false;
   if(Press(KeyCode.P)||(playtestOpen&&Press(KeyCode.Escape))){
    ShowPlaytestPanel(!playtestOpen);return true;
   }
   return playtestOpen;
  }
  void PlaytestHire(int role)
  {
   if(role<0||role>=CrewRoleCount||crewHired[role])return;
   dispatchPracticeRun=true;crewHired[role]=true;
   if(complete||lost||stationDeparting||shiftPassengerCount<=0)return;
   SpawnStationCrew();
   if(stationBoarding&&stationBoardAge<stationDoorClose){
    QueueCrewBoarding(Mathf.Max(stationBoardAge+.90f,stationDoorClose+.28f));
    return;
   }
   crewAlreadyBoarded[role]=true;
  }
  void PlaytestSetSpeed(int speed)
  {
   if(System.Array.IndexOf(PlaytestSpeeds,speed)<0)return;
   playtestSpeed=speed;
  }
  void PlaytestSkipShift(int destination)
  {
   if(!PlaytestToolsEnabled||playtestDestination!=0||destination<1||destination>99||destination==shiftLevel)return;
   dispatchPracticeRun=true;playtestDestination=destination;
   ShowPlaytestPanel(false);
   if(complete){FinishPlaytestSkip();return;}
   CloseGhostAnnouncementPanel();
   ClosePanelJob();
   lost=false;SetPause(false);
   if(stationDeparting)return;
   if(stationBoarding)EndStationBoarding();
   BeginStationDeparture();
  }
  bool FinishPlaytestSkip()
  {
   if(playtestDestination==0)return false;
   shiftLevel=playtestDestination-1;
   playtestDestination=0;
   complete=true;
   AdvanceStation();
   return true;
  }
  bool PlaytestPanelButton(Rect rect,string label,Color accent,bool enabled=true)
  {
   bool over=rect.Contains(Event.current.mousePosition);
   Draw(rect,enabled?(over?Color.white:accent):new Color(.12f,.22f,.24f));
   if(!enabled){
    GUI.Label(rect,label,task);
    return false;
   }
   return GUI.Button(rect,label,hudButton);
  }
  bool DrawPlaytestPanel(float sw,float sh)
  {
   if(!PlaytestToolsEnabled)return false;
   if(!playtestOpen){
    if(playtestSpeed!=1&&!paused&&!stationBoarding&&panelJob<0){
     var flag=new Rect(sw-149f,18f,131f,25f);
     HudPanel(flag,HudAmber);GUI.Label(flag,$"{playtestSpeed}x CLOCK / P",task);
    }
    return false;
   }
   Draw(new Rect(0f,0f,sw,sh),new Color(.015f,.033f,.045f,.84f));
   const float height=408f;
   float width=Mathf.Min(610f,sw-32f),x=(sw-width)*.5f,y=(sh-height)*.5f;
   var panel=new Rect(x,y,width,height);
   HudPanel(panel,hardMode?HudRed:HudAmber);
   GUI.Label(new Rect(x+24f,y+14f,width-150f,22f),"MIDNIGHT TRACK  /  PLAYTEST",footer);
   GUI.Label(new Rect(x+23f,y+35f,width-48f,48f),"ADMIN PANEL",title);
   if(PlaytestPanelButton(new Rect(x+width-115f,y+19f,91f,32f),"CLOSE",HudMint))ShowPlaytestPanel(false);
   float right=x+width*.51f,col=width*.49f-24f;
   Draw(new Rect(right-12f,y+97f,1f,230f),HudEdge);
   GUI.Label(new Rect(x+24f,y+92f,width*.46f,26f),"CREW  /  FREE HIRES",info);
   for(int role=0;role<CrewRoleCount;role++){
    var slot=new Rect(x+24f,y+126f+39f*role,right-x-49f,34f);
    Draw(slot,new Color(.036f,.077f,.092f));
    GUI.Label(new Rect(slot.x+8f,slot.y,slot.width-99f,34f),DepotTitles[role],footer);
    if(PlaytestPanelButton(new Rect(slot.xMax-84f,slot.y+1f,84f,32f),crewHired[role]?"HIRED":"ADD",HudMint,!crewHired[role]))PlaytestHire(role);
   }
   GUI.Label(new Rect(right,y+92f,col,26f),"FAST FORWARD",info);
   GUI.Label(new Rect(right,y+119f,col,22f),"SHIFT CLOCK AND CREW ONLY",footer);
   float speedWidth=(col-18f)/4f;
   for(int i=0;i<PlaytestSpeeds.Length;i++){
    int speed=PlaytestSpeeds[i];
    var cell=new Rect(right+i*(speedWidth+6f),y+150f,speedWidth,35f);
    if(PlaytestPanelButton(cell,$"{speed}x",speed==playtestSpeed?HudMint:new Color(.46f,.60f,.66f)))PlaytestSetSpeed(speed);
   }
   GUI.Label(new Rect(right,y+204f,col,26f),"JUMP TO SHIFT",info);
   if(playtestEntry==null){
    playtestEntry=new GUIStyle(GUIStyle.none){alignment=TextAnchor.MiddleCenter,fontSize=20,fontStyle=FontStyle.Bold};
    playtestEntry.normal.textColor=playtestEntry.focused.textColor=Color.white;
   }
   var entry=new Rect(right,y+236f,76f,38f);
   HudPanel(entry,HudMint);
   playtestShiftText=GUI.TextField(entry,playtestShiftText,2,playtestEntry);
   bool valid=int.TryParse(playtestShiftText,out int destination)&&destination>=1&&destination<=99&&destination!=shiftLevel;
   if(PlaytestPanelButton(new Rect(right+87f,y+236f,col-87f,38f),"JUMP",HudAmber,valid&&playtestDestination==0))PlaytestSkipShift(destination);
   Draw(new Rect(x+24f,y+334f,width-48f,1f),HudEdge);
   var modeButton=new Rect(x+24f,y+349f,width-48f,39f);
   if(PlaytestPanelButton(modeButton,hardMode?"NORMAL MODE / RESTART RUN":"HARD MODE / RESTART RUN",hardMode?HudMint:HudRed))ToggleHardMode();
   return true;
  }
 }
}
