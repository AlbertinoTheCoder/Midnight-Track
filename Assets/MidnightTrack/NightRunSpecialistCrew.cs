using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  const int CrewRoleCount=5;
  static readonly int[] CrewPrices={80,65,90,55,70};
  static readonly string[] CrewTitles={"JUNCTION","LIGHTS","RELAY","SEATS","TRACTION"};
  static readonly float[] CrewRepairDuration={17f,19f,16f,17f,4f};
  static readonly Color[] CrewJacketColors={new Color(.14f,.28f,.33f),new Color(.11f,.29f,.19f),new Color(.26f,.19f,.36f),new Color(.43f,.23f,.13f),new Color(.13f,.19f,.33f)};
  static readonly Color[] CrewHelmetColors={new Color(.94f,.57f,.13f),new Color(.66f,.84f,.30f),new Color(.72f,.55f,.91f),new Color(.91f,.38f,.16f),new Color(.47f,.71f,.94f)};
  readonly bool[] crewHired=new bool[CrewRoleCount];
  readonly float[] crewTaskAge=new float[CrewRoleCount];
  readonly GameObject[] stationCrew=new GameObject[CrewRoleCount];
  void HireTech(int role)
  {
   bool atMenu=CanHireAtMainMenu;
   if((!complete&&!atMenu)||role<0||role>=CrewRoleCount||crewHired[role]||stationCredits<CrewPrices[role])return;
   stationCredits-=CrewPrices[role];crewHired[role]=true;
   if(atMenu)SaveDispatchCheckpoint();else SaveDispatchHire();
  }
  Vector3 CrewHome(int role)
  {
   if(role<3)return new Vector3(-.69f,0f,panels[role].position.z-2.85f);
   return role==SeatFaultTimer?new Vector3(.69f,0f,10.8f):new Vector3(-.66f,0f,-9.33f);
  }
  Quaternion CrewHomeFacing(int role)=>Quaternion.Euler(0,role==TractionFaultTimer?135f:90f,0);
  bool CrewCanRepair(int role)
  {
   if(role<3)return down[role]&&panelJob!=role;
    if(role==SeatFaultTimer)return seatStage==SeatRepairStage.Fallen&&seatFallAge>=SeatFlightDuration;
   return cabOffline;
  }
   Vector3 CrewWorkPoint(int role)=>role<3?panels[role].position:role==SeatFaultTimer?(seatStage==SeatRepairStage.Fallen?seatFlightEnd:seatMountPoint):cabResetButton.position;
  Vector3 CrewWorkStop(int role,Vector3 work)
  {
   if(role==TractionFaultTimer)return new Vector3(-.35f,0f,work.z+.52f);
    if(role==SeatFaultTimer)return new Vector3(Mathf.Clamp(work.x,-.32f,.32f),0f,work.z-.61f);
   return new Vector3(Mathf.Sign(work.x)*1.13f,0f,work.z);
  }
  void ResetCrewStations()
  {
   for(int i=0;i<CrewRoleCount;i++){
    ClearCrewGesture(i);crewTaskAge[i]=0;
    if(stationCrew[i])stationCrew[i].transform.SetPositionAndRotation(CrewHome(i),CrewHomeFacing(i));
   }
  }
  void PoseCrewWorkHand(int role,int side,Vector3 worldTarget)
  {
   var hand=crewHands[role,side];var sleeve=crewSleeves[role,side];if(!hand||sleeve==null)return;
   var shoulder=new Vector3(side==0?-.11f:.11f,1.145f,-.006f);
   var wrist=hand.parent.InverseTransformPoint(worldTarget);
   wrist=shoulder+Vector3.ClampMagnitude(wrist-shoulder,.64f);
   var elbow=Vector3.Lerp(shoulder,wrist,.48f)+new Vector3(side==0?-.04f:.04f,-.088f,-.035f);
   FitPearlArm(sleeve,shoulder,elbow,wrist,.048f,.031f);
   hand.localPosition=wrist;var axis=elbow-wrist;
   if(axis.sqrMagnitude>.0001f)hand.localRotation=Quaternion.FromToRotation(Vector3.up,axis);
  }
  void TickStationCrew(float dt)
  {
   for(int role=0;role<CrewRoleCount;role++)
   {
    var crew=stationCrew[role];if(!crewHired[role]||!crew)continue;
    bool work=CrewCanRepair(role);
    if(!work){crewTaskAge[role]=0;ClearCrewGesture(role);}
     if(role==SeatFaultTimer&&work&&crewSeatVisual){TickCrewSeatWork(dt);continue;}
     var point=work?CrewWorkPoint(role):CrewHome(role);
     if(!work){
      float wave=Mathf.Sin(elapsed*.44f+role*1.41f);
      point.z+=wave*(role==TractionFaultTimer?.64f:1.04f);
     }
     var stop=work?CrewWorkStop(role,point):point;
    var avatar=crew.transform;Vector3 previous=avatar.position;previous.y=0f;
     var delta=stop-previous;var step=Vector3.MoveTowards(previous,stop,dt*(work?1.95f:.56f));
    bool moving=(step-previous).sqrMagnitude>.000001f;
    bool arrived=(stop-step).sqrMagnitude<.065f*.065f;
    var face=work?Vector3.ProjectOnPlane(point-step,Vector3.up):Vector3.zero;
    if(!arrived&&delta.sqrMagnitude>.0001f)face=delta;
    var facing=face.sqrMagnitude>.0001f?Quaternion.LookRotation(face.normalized,Vector3.up):CrewHomeFacing(role);
    avatar.rotation=Quaternion.RotateTowards(avatar.rotation,facing,dt*(moving?540f:360f));
    avatar.position=step;
    PoseEngineerGait(role,moving,dt);
    if(!work||!arrived||Quaternion.Angle(avatar.rotation,facing)>17f)continue;
     if(role==SeatFaultTimer){TickCrewSeatWork(dt);continue;}
    if(crewTaskAge[role]<=0){message=CrewTitles[role]+" OPERATOR / Working.";messageFor=3f;}
    crewTaskAge[role]+=dt;
    float p=Mathf.Clamp01(crewTaskAge[role]/CrewRepairDuration[role]);
     bool ready=role<3?TickCrewPanelGesture(role,p):PoseCrewTractionSpecialist(p);
    if(!ready||!CrewCanRepair(role))continue;
    crewTaskAge[role]=0f;
    if(role<3){SetFault(role,false);PlaySystemCue(restoredCue);message=CrewTitles[role]+" OPERATOR / Restored.";messageFor=5f;}
    else CompleteTractionRepair("TRACTION OPERATOR / Traction restored.");
    ClearCrewGesture(role);
   }
  }
  void CompleteSeatRepair(string notice)
  {
   var car=SeatCarText;seatStage=SeatRepairStage.Secured;seatDockLamp.sharedMaterial=green;
   RestartFaultTimer(SeatFaultTimer);
   for(int i=0;i<2;i++){boltProgress[i]=1;boltHeads[i].sharedMaterial=steel;}
   if(seatDismount>=0){seatReturning=true;seatMotionAge=0;}
   RestoreExtraSeat();seatHardware.gameObject.SetActive(false);
   ExtraNotice(car+" / "+notice,true);
  }
  void CompleteTractionRepair(string notice)
  {
   cabOffline=false;cabButtonAge=.20f;RestartFaultTimer(TractionFaultTimer);
   cabStatusLamp.sharedMaterial=green;cabResetLamp.sharedMaterial=extraDead;cabAlertLight.enabled=false;
   ExtraNotice(notice,true);
  }
  static float CrewEase(float a,float b,float p)=>Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(a,b,p));
  sealed class CrewPanelVisual
  {
   public Transform rig,door,driver,lever,slider;
   public readonly Transform[] controls=new Transform[4], sockets=new Transform[4];
   public Transform[] coverScrews;
   public readonly Vector3[] screwsAt=new Vector3[CabinetPinCount];
   public readonly bool[] screwsDropped=new bool[CabinetPinCount];
   public readonly LineRenderer[] cables=new LineRenderer[4];
   public readonly TextMesh[] display=new TextMesh[3];
   public readonly MeshRenderer[] pilots=new MeshRenderer[3];
   public LineRenderer signal,reference;
  }
  readonly CrewPanelVisual[] crewPanelVisual=new CrewPanelVisual[3];
  static readonly int[] CrewFuseGoal={2,0,1};
  static readonly int[] CrewWireOrder={2,0,3,1};
  void ClearCrewGesture(int role)
  {
   if(role==SeatFaultTimer){StopCrewSeatVisual();return;}
   if(role==TractionFaultTimer){StopCrewTractionVisual();return;}
   var p=crewPanelVisual[role];if(p==null)return;
   if(p.rig){p.rig.gameObject.SetActive(false);Destroy(p.rig.gameObject);}
   crewPanelVisual[role]=null;
    if(panelHighlights[role])panelHighlights[role].SetActive(down[role]&&panelJob!=role);
   if(idleCabinets[role]&&panelJob!=role)idleCabinets[role].gameObject.SetActive(true);
  }
  CrewPanelVisual BuildCrewPanelGesture(int role)
  {
   EnsureWorldMaterials();
   var j=new CrewPanelVisual();crewPanelVisual[role]=j;
   var rig=j.rig=WorldAnchor(transform,"Specialist servicing "+Names[role],transform.InverseTransformPoint(panels[role].position));
   rig.rotation=Quaternion.LookRotation(Vector3.left,Vector3.up);
   if(idleCabinets[role])idleCabinets[role].gameObject.SetActive(false);
    if(panelHighlights[role])panelHighlights[role].SetActive(false);
   WorldSolid(rig,"Railway service face",new Vector3(0,0,.146f),new Vector3(.54f,.79f,.028f),worldBody);
   WorldSolid(rig,"Equipment name plate",new Vector3(0,.307f,.163f),new Vector3(.46f,.09f,.012f),worldDark);
   WorldLabel(rig,Names[role].ToUpperInvariant(),new Vector3(0,.308f,.179f),.034f);
   WorldSolid(rig,"Recessed lever channel",new Vector3(.201f,-.06f,.176f),new Vector3(.091f,.238f,.028f),worldDark);
   j.lever=WorldRound(rig,"Technician reset lever",new Vector3(.201f,.012f,.211f),.051f,.074f,.046f,worldAmber);
   var lamp=WorldAnchor(rig,"Technician inspection light",new Vector3(-.24f,.27f,.54f)).gameObject.AddComponent<Light>();
   lamp.type=LightType.Point;lamp.intensity=.7f;lamp.range=1.30f;lamp.color=new Color(.91f,.96f,1f);
   if(role==1)
   {
    WorldSolid(rig,"Recessed wiring bay",new Vector3(-.052f,-.041f,.177f),new Vector3(.38f,.52f,.015f),worldDark);
    j.door=WorldAnchor(rig,"Hinged crew access cover",new Vector3(-.247f,-.041f,CabinLightsCoverDepth));
    WorldSolid(j.door,"Steel access cover",new Vector3(.196f,0,0),new Vector3(.389f,.536f,.020f),worldMetal);
    WorldLabel(j.door,"ACCESS COVER",new Vector3(.196f,.035f,.016f),.021f);
    j.driver=WorldAnchor(rig,"Specialist screwdriver",Vector3.zero);
    WorldRound(j.driver,"Steel bit",new Vector3(.034f,0,0),.011f,.069f,.011f,worldMetal,-90f);
    WorldRound(j.driver,"Insulated grip",new Vector3(.106f,0,0),.035f,.076f,.035f,worldAmber,-90f);
    for(int i=0;i<4;i++){
     float y=.129f-i*.108f;
     j.sockets[i]=WorldRound(rig,"Matching "+WireCodes[i]+" socket",new Vector3(.083f,.129f-CrewWireOrder[i]*.108f,.215f),.046f,.024f,.046f,worldWireMats[i]);
     j.sockets[i].localRotation=Quaternion.Euler(90f,0f,0f);
     j.cables[i]=WorldLine(rig,"Flexible crew cable "+WireCodes[i],worldWireMats[i],.014f,16);
    }
    j.slider=WorldAnchor(rig,"Crew cable plugs",Vector3.zero);
    for(int i=0;i<4;i++)WorldRound(j.slider,"Molded crew plug "+WireCodes[i],new Vector3(-.137f,.117f-i*.108f,.211f),.029f,.034f,.029f,worldWireMats[i],-90f);
   }
   else if(role==0)
   {
    WorldSolid(rig,"Junction fuse well",new Vector3(-.052f,-.025f,.17f),new Vector3(.40f,.48f,.026f),worldDark);
    WorldLabel(rig,"TARGET       SELECTOR",new Vector3(-.054f,.190f,.200f),.019f);
    for(int i=0;i<3;i++){
     float y=.105f-i*.138f;
     WorldSolid(rig,"Recessed fuse channel",new Vector3(-.052f,y,.187f),new Vector3(.372f,.105f,.008f),worldBody);
     WorldLabel(rig,FuseLabels[CrewFuseGoal[i]],new Vector3(-.141f,y,.205f),.027f);
     j.controls[i]=WorldRound(rig,"Rotary fuse selector",new Vector3(.038f,y,.219f),.076f,.041f,.076f,worldMetal);
     WorldSolid(j.controls[i],"Pointer notch",new Vector3(0,.94f,.27f),new Vector3(.15f,.10f,.32f),worldDark);
     j.display[i]=WorldLabel(rig,"",new Vector3(.038f,y-.046f,.251f),.018f);
     var pilot=WorldRound(rig,"Fuse match pilot",new Vector3(-.053f,y,.209f),.018f,.011f,.018f,worldAmber);
     pilot.localRotation=Quaternion.Euler(90f,0f,0f);j.pilots[i]=pilot.GetComponent<MeshRenderer>();
    }
   }
   else
   {
    WorldSolid(rig,"Scope face",new Vector3(-.054f,.062f,.175f),new Vector3(.38f,.282f,.027f),worldDark);
    for(int row=0;row<4;row++)WorldSolid(rig,"Scope grid",new Vector3(-.054f,-.05f+row*.074f,.191f),new Vector3(.358f,.002f,.002f),worldMetal);
    j.reference=WorldLine(rig,"Reference signal trace",worldMint,.008f,37);
    j.signal=WorldLine(rig,"Incoming signal trace",worldAmber,.005f,37);
    WorldSolid(rig,"Phase fader rail",new Vector3(-.055f,-.188f,.173f),new Vector3(.36f,.044f,.017f),worldDark);
    j.slider=WorldSolid(rig,"Phase fader handle",new Vector3(-.225f,-.188f,.211f),new Vector3(.044f,.073f,.041f),worldMetal);
    WorldLabel(rig,"PHASE",new Vector3(-.055f,-.252f,.192f),.024f);
   }
   if(role!=1){
     j.door=WorldAnchor(rig,"Hinged crew access cover",new Vector3(-.241f,-.028f,.269f));
     WorldSolid(j.door,"Inset gasket frame",new Vector3(.241f,0f,-.009f),new Vector3(.500f,.535f,.009f),worldDark);
     WorldSolid(j.door,"Steel access cover",new Vector3(.241f,0f,0f),new Vector3(.482f,.501f,.020f),worldBody);
     WorldSolid(j.door,"Embossed warning plate",new Vector3(.241f,.023f,.015f),new Vector3(.245f,.105f,.012f),worldDark);
     WorldLabel(j.door,"ACCESS COVER",new Vector3(.241f,.023f,.025f),.021f);
    j.driver=WorldAnchor(rig,"Specialist screwdriver",Vector3.zero);
    WorldRound(j.driver,"Steel bit",new Vector3(.034f,0f,0f),.011f,.069f,.011f,worldMetal,-90f);
    WorldRound(j.driver,"Insulated grip",new Vector3(.106f,0f,0f),.035f,.076f,.035f,worldAmber,-90f);
   }
   BuildCabinetHingeBarrels(j.door,role==1?.193f:.180f);
   j.coverScrews=new Transform[CabinetPinCount];
   for(int i=0;i<CabinetPinCount;i++){
     float x=role==1?.353f:.446f,y=role==1?.225f:.207f;
     var screw=WorldRound(j.door,"Technician turning pin",new Vector3(x,i==0?y:-y,.022f),.044f,.017f,.044f,worldMetal);
     screw.localRotation=Quaternion.Euler(90f,0f,0f);j.coverScrews[i]=screw;
     WorldSolid(screw,"Screw slot",new Vector3(0,.8f,0),new Vector3(.72f,.15f,.17f),worldDark);
   }
   return j;
  }
  void TickCrewOtherCover(CrewPanelVisual j,int role,float p)
  {
   float turn=Mathf.InverseLerp(.03f,.25f,p)*CabinetPinCount;
   int current=Mathf.Clamp(Mathf.FloorToInt(turn),0,CabinetPinCount-1);
   for(int i=0;i<CabinetPinCount;i++){
    var s=j.coverScrews[i];float u=Mathf.Clamp01(turn-i);
    if(!j.screwsDropped[i]){
     var pos=s.localPosition;pos.z=.022f+.024f*u;s.localPosition=pos;
     s.localRotation=Quaternion.AngleAxis(440f*u,Vector3.forward)*Quaternion.Euler(90f,0f,0f);
     if(u>=1f){j.screwsDropped[i]=true;j.screwsAt[i]=s.position;s.SetParent(j.rig,true);}
    }
    if(j.screwsDropped[i]){
     float d=Mathf.InverseLerp(.03f+.055f*(i+1),.115f+.055f*(i+1),p);
     var at=j.screwsAt[i]+j.rig.forward*(.23f*d);at.y=Mathf.Lerp(at.y,.035f,d*d);
     s.SetPositionAndRotation(at,Quaternion.Euler(35+450*d,i*20f,320*d));
    }
   }
   j.door.localRotation=Quaternion.Euler(0,-111f*CrewEase(.25f,.40f,p),0);
   j.driver.gameObject.SetActive(p<.29f);
   var reach=j.door.TransformPoint(new Vector3(.446f,-.03f,.02f));
   if(p<.29f){
    var screwAt=j.screwsDropped[current]?j.screwsAt[current]:j.coverScrews[current].position;
    var belt=stationCrew[role].transform.TransformPoint(new Vector3(.18f,.89f,.04f));
    var tip=Vector3.Lerp(belt,screwAt+j.rig.forward*.011f,CrewEase(0,.03f,p)*(1f-CrewEase(.25f,.29f,p)));
    j.driver.SetPositionAndRotation(tip,Quaternion.AngleAxis(turn*440f,j.rig.forward)*Quaternion.FromToRotation(Vector3.right,j.rig.forward));
    reach=j.driver.TransformPoint(Vector3.right*.106f);
   }
   if(p<.40f)PoseCrewWorkHand(role,1,reach);
  }
  bool TickCrewPanelGesture(int role,float p)
  {
   var j=crewPanelVisual[role]??BuildCrewPanelGesture(role);
   if(role!=1){
    TickCrewOtherCover(j,role,p);
    if(p<.40f)return false;
    p=Mathf.InverseLerp(.40f,1f,p);
   }
   Vector3 reach;
   if(role==1)
   {
    float turn=Mathf.InverseLerp(.05f,.43f,p)*CabinetPinCount;int active=Mathf.Clamp(Mathf.FloorToInt(turn),0,CabinetPinCount-1);
    for(int i=0;i<CabinetPinCount;i++){
     var screw=j.coverScrews[i];float u=Mathf.Clamp01(turn-i);
     if(!j.screwsDropped[i]){
      var at=screw.localPosition;at.z=.022f+.024f*u;screw.localPosition=at;
      screw.localRotation=Quaternion.AngleAxis(460f*u,Vector3.forward)*Quaternion.Euler(90f,0f,0f);
      if(u>=1){j.screwsDropped[i]=true;j.screwsAt[i]=screw.position;screw.SetParent(j.rig,true);}
     }
     if(j.screwsDropped[i]){
      float drop=Mathf.InverseLerp(.05f+.095f*(i+1),.105f+.095f*(i+1),p);
      var at=j.screwsAt[i]+j.rig.forward*(.23f*drop);at.y=Mathf.Lerp(at.y,.035f,drop*drop);
      screw.SetPositionAndRotation(at,Quaternion.Euler(35+450*drop,20*i,320*drop));
     }
    }
    j.door.localRotation=Quaternion.Euler(0,-111f*CrewEase(.44f,.56f,p),0);
    float wiring=Mathf.InverseLerp(.56f,.90f,p)*4f;int activeWire=Mathf.Clamp(Mathf.FloorToInt(wiring),0,3);
    for(int i=0;i<4;i++){
     float u=CrewEase(i,i+1,wiring);
     var plug=j.slider.GetChild(i);
     var start=new Vector3(-.202f,.129f-i*.108f,.212f);
     var end=Vector3.Lerp(new Vector3(-.137f,.117f-i*.108f,.211f),j.sockets[i].localPosition+Vector3.forward*.022f,u);
     end.z+=Mathf.Sin(u*Mathf.PI)*.052f;plug.localPosition=end;
     for(int k=0;k<16;k++){
      float t=k/15f;var v=Vector3.Lerp(start,end,t);v.y-=.036f*Mathf.Sin(t*Mathf.PI);v.z+=.023f*Mathf.Sin(t*Mathf.PI);j.cables[i].SetPosition(k,v);
     }
    }
    j.driver.gameObject.SetActive(p<.50f);
    if(p<.50f){
     var screwAt=j.screwsDropped[active]?j.screwsAt[active]:j.coverScrews[active].position;
     var belt=stationCrew[role].transform.TransformPoint(new Vector3(.18f,.89f,.04f));
     var driverAt=Vector3.Lerp(belt,screwAt+j.rig.forward*.011f,CrewEase(0,.05f,p)*(1f-CrewEase(.43f,.50f,p)));
     var driverRot=Quaternion.AngleAxis(turn*460f,j.rig.forward)*Quaternion.FromToRotation(Vector3.right,j.rig.forward);
     j.driver.SetPositionAndRotation(driverAt,driverRot);reach=j.driver.TransformPoint(Vector3.right*.106f);
    }else reach=p<.56f?j.door.TransformPoint(new Vector3(.357f,-.05f,.022f)):j.slider.GetChild(activeWire).position+j.rig.forward*.025f;
   }
   else if(role==0)
   {
    float step=Mathf.InverseLerp(.05f,.82f,p)*3f;int active=Mathf.Clamp(Mathf.FloorToInt(step),0,2);
    for(int i=0;i<3;i++){
     float u=CrewEase(i,i+1,step);int start=(CrewFuseGoal[i]+1)%3;
     j.controls[i].localRotation=Quaternion.AngleAxis(start*120f+240f*u,Vector3.forward)*Quaternion.Euler(90f,0,0);
     int reading=(start+(u>=1f?2:u>=.52f?1:0))%3;
     j.display[i].text=FuseLabels[reading];j.pilots[i].sharedMaterial=u>=1f?worldMint:worldAmber;
    }
    reach=j.controls[active].position+j.rig.forward*.036f;
   }
   else
   {
    float u=CrewEase(.11f,.82f,p);float residual=2.65f*(1f-u)+Mathf.Sin(u*Mathf.PI*2f)*.38f;
    j.slider.localPosition=new Vector3(Mathf.Lerp(-.225f,.021f,u),-.188f,.211f);
    for(int i=0;i<37;i++){
     float s=i/36f,x=Mathf.Lerp(-.225f,.112f,s),phase=s*19f;
     j.reference.SetPosition(i,new Vector3(x,.064f+Mathf.Sin(phase)*.078f,.199f));
     j.signal.SetPosition(i,new Vector3(x,.064f+Mathf.Sin(phase+residual)*.078f,.204f));
    }
    j.signal.sharedMaterial=u>=1f?worldMint:worldAmber;reach=j.slider.position+j.rig.forward*.037f;
   }
   float lever=CrewEase(.89f,.935f,p);j.lever.localPosition=new Vector3(.201f,.012f-.125f*lever,.211f);
   var hand=Vector3.Lerp(reach,j.lever.position+j.rig.forward*.039f,CrewEase(role==1?.89f:.82f,.925f,p));
   if(p>.935f){
    j.door.localRotation=Quaternion.Euler(0,-111f*(1f-CrewEase(.936f,.995f,p)),0);
    var edge=j.door.TransformPoint(new Vector3(role==1?.353f:.446f,-.046f,.024f));
    hand=Vector3.Lerp(hand,edge,CrewEase(.935f,.970f,p));
   }
   PoseCrewWorkHand(role,1,hand);
   return p>=1f;
  }
  bool crewSeatVisual,crewTractionVisual;
  Transform crewSeatVisualRig;
   Vector3 crewSeatFrom,crewSeatPickupFeet,crewSeatMountFeet;
   Quaternion crewSeatCarryRelative;
  Quaternion crewSeatFromRot,crewSeatLeftRot,crewSeatRightRot;
  void StopCrewSeatVisual()
  {
   if(!crewSeatVisual)return;
   if(seatStage==SeatRepairStage.Fallen&&crewSeatVisualRig&&seatFaultRig==crewSeatVisualRig)
    seatFaultRig.SetPositionAndRotation(crewSeatFrom,crewSeatFromRot);
   if(seatStage==SeatRepairStage.Fallen||seatStage==SeatRepairStage.Carrying){
    if(seatBolts[0])seatBolts[0].localRotation=crewSeatLeftRot;
    if(seatBolts[1])seatBolts[1].localRotation=crewSeatRightRot;
   }
    crewSeatVisual=false;crewSeatVisualRig=null;SyncSeatRepairMarker();
  }
  void TickCrewSeatWork(float dt)
  {
   int role=SeatFaultTimer;if(!CrewCanRepair(role))return;
   if(crewTaskAge[role]<=0){message="SEAT TECH / Retrieving the fallen seat.";messageFor=3f;}
   crewTaskAge[role]+=dt;
   if(!PoseCrewSeatSpecialist(Mathf.Clamp01(crewTaskAge[role]/CrewRepairDuration[role]),dt)||!CrewCanRepair(role))return;
   crewTaskAge[role]=0f;CompleteSeatRepair("Seat technician secured the seat.");ClearCrewGesture(role);
  }
  void PoseCrewSeatGrounded(Transform crew,Vector3 feet,float crouch,bool moving,float dt)
  {
   crew.position=feet+Vector3.down*crouch;
   PoseEngineerGait(SeatFaultTimer,moving,dt);
   if(crouch<=.001f)return;
   for(int i=0;i<2;i++){
    int side=i*2-1;var boot=crewBoots[SeatFaultTimer,i];
    if(boot){boot.localPosition=new Vector3(side*.10f,.052f+crouch,.055f);boot.localRotation=Quaternion.identity;}
    FitPearlArm(crewTrousers[SeatFaultTimer,i],new Vector3(side*.052f,.779f,-.01f),
     new Vector3(side*.092f,.43f+crouch*.54f,.105f+crouch*.26f),
     new Vector3(side*.10f,.10f+crouch,.045f),.067f,.048f);
   }
  }
  bool PoseCrewSeatSpecialist(float p,float dt)
  {
   int role=SeatFaultTimer;
   if(!CrewCanRepair(role)||!seatFaultRig||!stationCrew[role]){StopCrewSeatVisual();return false;}
   var crew=stationCrew[role].transform;
   if(!crewSeatVisual||crewSeatVisualRig!=seatFaultRig){
    StopCrewSeatVisual();crewSeatVisual=true;crewSeatVisualRig=seatFaultRig;SyncSeatRepairMarker();
    crewSeatFrom=seatFaultRig.position;crewSeatFromRot=seatFaultRig.rotation;
    crewSeatLeftRot=seatBolts[0].localRotation;crewSeatRightRot=seatBolts[1].localRotation;
    crewSeatPickupFeet=crew.position;crewSeatPickupFeet.y=0f;
    crewSeatMountFeet=new Vector3(Mathf.Sign(seatMountPoint.x)*.89f,0f,seatMountPoint.z+.10f);
    crewSeatCarryRelative=Quaternion.Inverse(crew.rotation)*seatMountFacing;
   }
   float lift=CrewEase(.125f,.27f,p),place=CrewEase(.59f,.71f,p),stand=CrewEase(.955f,1f,p);
   var entry=crewSeatPickupFeet;var settle=crewSeatMountFeet;
   var bend=new Vector3(Mathf.Clamp(entry.x,-.30f,.30f),0f,settle.z);
   float route=Mathf.InverseLerp(.27f,.58f,p);
   float first=Vector3.Distance(entry,bend),last=Vector3.Distance(bend,settle),run=route*(first+last);
   var feet=run<first?Vector3.Lerp(entry,bend,run/Mathf.Max(.001f,first)):
    Vector3.Lerp(bend,settle,(run-first)/Mathf.Max(.001f,last));
   if(p<=.27f)feet=entry;if(p>=.58f)feet=settle;
   var before=crew.position;before.y=0f;
   bool moving=(feet-before).sqrMagnitude>.000001f;
   var aim=p<.27f?crewSeatFrom-feet:p<.58f?(run<first?bend-entry:settle-bend):seatMountPoint-feet;
   aim.y=0f;if(aim.sqrMagnitude>.0001f)crew.rotation=Quaternion.RotateTowards(crew.rotation,Quaternion.LookRotation(aim,Vector3.up),440f*dt);
   float crouch=(.43f*CrewEase(.01f,.115f,p)*(1f-lift)+.48f*CrewEase(.60f,.76f,p))*(1f-stand);
   float gaitScale=moving?Mathf.Clamp((feet-before).magnitude/Mathf.Max(.001f,dt)/1.20f,.52f,1.35f):1f;
   PoseCrewSeatGrounded(crew,feet,crouch,moving,dt*gaitScale);
   var carryPoint=crew.position+crew.forward*.62f+Vector3.up*(.31f+crouch*.54f);
   var carried=Vector3.Lerp(crewSeatFrom,carryPoint,lift);
   var facing=Quaternion.Slerp(crewSeatFromRot,crew.rotation*crewSeatCarryRelative,lift);
   seatFaultRig.SetPositionAndRotation(Vector3.Lerp(carried,seatMountPoint,place),Quaternion.Slerp(facing,seatMountFacing,place));
   if(p<.74f){
    for(int s=0;s<2;s++){
     float sign=s==0?-1f:1f;var ready=crew.TransformPoint(new Vector3(sign*.16f,.74f,.12f));
     var grip=seatFaultRig.TransformPoint(new Vector3(.13f,.46f,sign*.205f));
     PoseCrewWorkHand(role,s,Vector3.Lerp(ready,grip,CrewEase(.035f,.125f,p)));
    }
   }else{
    float left=CrewEase(.745f,.848f,p),right=CrewEase(.848f,.955f,p);
    seatBolts[0].localRotation=crewSeatLeftRot*Quaternion.Euler(0,520f*left,0);
    seatBolts[1].localRotation=crewSeatRightRot*Quaternion.Euler(0,520f*right,0);
    int bolt=p<.848f?0:1;float d=bolt==0?left:right;
    var orbit=seatMountFacing*new Vector3(Mathf.Cos(d*9.08f)*.048f,0,Mathf.Sin(d*9.08f)*.048f);
    PoseCrewWorkHand(role,0,Vector3.Lerp(seatDock.position+Vector3.up*.16f,crew.TransformPoint(new Vector3(-.14f,.72f,.08f)),stand));
    PoseCrewWorkHand(role,1,Vector3.Lerp(seatBolts[bolt].position+orbit+Vector3.up*.11f,crew.TransformPoint(new Vector3(.14f,.72f,.08f)),stand));
   }
   return p>=1f;
  }
  void StopCrewTractionVisual()
  {
   if(!crewTractionVisual)return;
   crewTractionVisual=false;
   if(cabOffline&&cabButtonAge<=0&&cabResetButton){var at=cabResetButton.position;at.y=1.355f;cabResetButton.position=at;}
  }
  bool PoseCrewTractionSpecialist(float p)
  {
   crewTractionVisual=true;
   var button=cabResetButton.position;button.y=1.355f-.026f*CrewEase(.67f,.82f,p);cabResetButton.position=button;
   var ready=stationCrew[4].transform.TransformPoint(new Vector3(.16f,.81f,.15f));
   PoseCrewWorkHand(4,1,Vector3.Lerp(ready,button+Vector3.up*.048f,CrewEase(0,.66f,p)));
   return p>=1f;
  }
 }
}
