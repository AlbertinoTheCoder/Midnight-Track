using System.Collections.Generic;
using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  bool hardMode;
  const float HardFaultSeconds=20f;
  static readonly Color HardRed=new Color(1f,.075f,.045f);
  static readonly Color HardGlow=new Color(1.7f,.06f,.034f);
  Color[] normalCarLight=new Color[3];
  readonly Color[,] normalCeilingWash=new Color[3,4];
  bool hardPaletteCached;
  int NewFaultCount()=>(GhostAnnouncementFault?1:0)+(OverheatingVentFault?1:0)+PassengerLuggageFaultCount();
  int LiveFaultCount()=>(down[0]?1:0)+(down[1]?1:0)+(down[2]?1:0)
   +(seatStage!=SeatRepairStage.Secured?1:0)+(cabOffline?1:0)+hardSeatJobs.Count+NewFaultCount();
  bool HardAtFaultCapacity()=>LiveFaultCount()>=2;
  AudioClip joltCrack;
  sealed class HardSeatJob
  {
   public Transform rig;
   public List<ExtraSeatPiece> pieces;
   public Vector3 mount, first, end, riderHome;
   public Quaternion facing;
   public Bounds bounds;
   public float heading, age;
   public int car, rider=-1;
   public PassengerPose waitingPose;
  }
  readonly List<HardSeatJob> hardSeatJobs=new List<HardSeatJob>();
  readonly HashSet<int> hardWaitingRiders=new HashSet<int>();
  bool IsHardWaitingRider(int i)=>hardMode&&hardWaitingRiders.Contains(i);
  void ToggleHardMode()
  {
   if(!PlaytestToolsEnabled)return;
   ShowPlaytestPanel(false);
   playtestDestination=0;playtestSpeed=1;shiftLevel=1;stationCredits=0;
   ResetRun();
   ClearDepartingPassengers();
   for(int i=0;i<CrewRoleCount;i++){
    crewHired[i]=crewAlreadyBoarded[i]=false;crewBoardingRiders[i]=null;
    if(stationCrew[i]){stationCrew[i].SetActive(false);Destroy(stationCrew[i]);stationCrew[i]=null;}
    for(int k=0;k<2;k++){
     if(crewSleeves[i,k]!=null&&crewSleeves[i,k].mesh)Destroy(crewSleeves[i,k].mesh);
     if(crewTrousers[i,k]!=null&&crewTrousers[i,k].mesh)Destroy(crewTrousers[i,k].mesh);
     crewSleeves[i,k]=crewTrousers[i,k]=null;crewHands[i,k]=crewBoots[i,k]=null;
    }
   }
   hardMode=!hardMode;
   dispatchPracticeRun=false;
   if(!hardMode)LoadDispatchSave();
   ResetAtmosphere();
   ApplyHardLights();
   StartOrResumeNightShift();
  }
  void ApplyHardLights()
  {
   for(int i=0;i<lamps.Length;i++){
    if(!hardPaletteCached)normalCarLight[i]=lamps[i].color;
    lamps[i].color=hardMode?HardRed:normalCarLight[i];
    for(int k=0;k<poweredFill[i].Length;k++){
     var wash=poweredFill[i][k];if(!hardPaletteCached)normalCeilingWash[i,k]=wash.color;
     wash.color=hardMode?HardRed:normalCeilingWash[i,k];
    }
    SetDecorativeLights(i,down[i]);
   }
   hardPaletteCached=true;
   TickBlackout(1f);
  }
  void PlaySharpRailCrack()
  {
   if(!joltCrack){
    const int rate=24000,count=3200;
    var rnd=new System.Random(2719);var samples=new float[count];float floorNoise=0f;
    for(int i=0;i<count;i++){
     float time=i/(float)rate;
     float noise=(float)(rnd.NextDouble()*2.0-1.0);floorNoise=Mathf.Lerp(floorNoise,noise,.24f);
     float attack=Mathf.Min(1f,time/.00075f),click=(noise-floorNoise)*Mathf.Exp(-time*410f);
     float ping=(Mathf.Sin(time*10760f)*.34f+Mathf.Sin(time*15330f)*.21f+Mathf.Sin(time*20120f)*.12f)*Mathf.Exp(-time*65f);
     samples[i]=Mathf.Clamp(attack*(click*.85f+ping),-.84f,.84f);
    }
    joltCrack=AudioClip.Create("Sharp rail impact",count,1,rate,false);joltCrack.SetData(samples,0);
   }
   railSfx.PlayOneShot(joltCrack,.40f);
  }
  HardSeatJob CaptureHardSeat()
  {
   return new HardSeatJob{rig=seatFaultRig,pieces=new List<ExtraSeatPiece>(movedSeatPieces),mount=seatMountPoint,facing=seatMountFacing,car=seatCar,
    first=seatFlightFirst,end=seatFlightEnd,bounds=seatFlightBounds,heading=seatFlightHeading,age=seatFallAge};
  }
  void LoadHardSeat(HardSeatJob job)
  {
   seatFaultRig=job.rig;seatMountPoint=job.mount;seatMountFacing=job.facing;seatCar=job.car;
   seatFlightFirst=job.first;seatFlightEnd=job.end;seatFlightBounds=job.bounds;seatFlightHeading=job.heading;seatFallAge=job.age;
   movedSeatPieces.Clear();movedSeatPieces.AddRange(job.pieces);
  }
  bool IsLooseHardSeat(Transform part)
  {
   if(seatStage!=SeatRepairStage.Secured&&seatFaultRig&&part.IsChildOf(seatFaultRig))return true;
   foreach(var job in hardSeatJobs)if(job.rig&&part.IsChildOf(job.rig))return true;
   return false;
  }
  void BreakHardSeatOnJolt()
  {
   if(!hardMode||stationBoarding||complete||lost )return;
   var candidates=new List<MeshRenderer>();
   foreach(var r in GetComponentsInChildren<MeshRenderer>()){
    if(!r.enabled||!(r.name.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase)||r.name=="Passenger bench"))continue;
    if(r.transform.IsChildOf(fallbackSeatRig)||IsLooseHardSeat(r.transform))continue;
    candidates.Add(r);
   }
   if(candidates.Count==0)return;
   var target=candidates[Random.Range(0,candidates.Count)];
   int rider=-1;
   for(int i=0;i<shiftPassengerCount;i++){
    var avatar=passengerRigs[i];if(!avatar||i==seatDismount||IsHardWaitingRider(i))continue;
    var p=avatar.transform.position;var pos=target.bounds.center;
    if(Mathf.Sign(p.x)==Mathf.Sign(pos.x)&&Mathf.Abs(p.z-pos.z)<.55f){rider=i;break;}
   }
   if(seatStage==SeatRepairStage.Secured&&seatDismount<0&&hardSeatJobs.Count==0){TriggerSeatIncident(rider,target);return;}
   var primary=CaptureHardSeat();
   ChooseExtraSeat(target,true,primary.rig);PrepareSeatFlight();seatFallAge=0f;
   var extra=CaptureHardSeat();extra.rider=rider;
   LoadHardSeat(primary);
   if(rider>=0){
    EndPassengerPage(rider);EndPassengerPocket(rider);
    var avatar=passengerRigs[rider].transform;extra.riderHome=avatar.position;
    extra.waitingPose=MakeBoardingPose(rider,true);
    if(passengerProps[rider])passengerProps[rider].gameObject.SetActive(false);
    var p=avatar.position;p.x=Mathf.Sign(p.x)*1.13f;p.z+=.45f;avatar.position=p;
    for(int s=0;s<2;s++)PoseStationWalkLeg(extra.waitingPose,s,0f,0f,0f,0f);
    hardWaitingRiders.Add(rider);
   }
   hardSeatJobs.Add(extra);
   message=$"HARD MODE / Another seat broke loose ({hardSeatJobs.Count} waiting).";messageFor=4f;
  }
  void RestoreHardWaitingRider(HardSeatJob job)
  {
   int i=job.rider;if(i<0)return;hardWaitingRiders.Remove(i);
   var actor=passengerRigs[i];if(!actor)return;
   actor.transform.position=job.riderHome;
   if(job.waitingPose!=null)EndBoardingPose(i,job.waitingPose);
   if(passengerProps[i])passengerProps[i].gameObject.SetActive(true);
  }
  void TickHardSeatJobs(float dt)
  {
   if(hardSeatJobs.Count==0)return;
   if(hardSeatJobs.Exists(job=>job.age<SeatFlightDuration)){
    var main=CaptureHardSeat();
    foreach(var job in hardSeatJobs){
     if(job.age>=SeatFlightDuration)continue;
     LoadHardSeat(job);TickSeatFlight(dt);job.age=seatFallAge;
    }
    LoadHardSeat(main);
   }
   if(seatStage!=SeatRepairStage.Secured||seatDismount>=0)return;
   var next=hardSeatJobs[0];hardSeatJobs.RemoveAt(0);LoadHardSeat(next);
   RestoreHardWaitingRider(next);
   if(next.rider>=0&&passengerRigs[next.rider])BeginSeatPassenger(next.rider);
   seatStage=SeatRepairStage.Fallen;boltProgress[0]=boltProgress[1]=0;
   seatHardware.SetPositionAndRotation(seatMountPoint,seatMountFacing);seatHardware.gameObject.SetActive(true);
   seatDockLamp.sharedMaterial=extraSafety;for(int i=0;i<2;i++)boltHeads[i].sharedMaterial=extraSafety;
   SyncSeatRepairMarker();
  }
  void ClearHardSeatJobs()
  {
   if(hardSeatJobs.Count==0)return;
   var main=CaptureHardSeat();
   foreach(var job in hardSeatJobs){RestoreHardWaitingRider(job);LoadHardSeat(job);RestoreExtraSeat();}
   hardSeatJobs.Clear();hardWaitingRiders.Clear();LoadHardSeat(main);
  }
 }
}
