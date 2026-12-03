using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
   const float RiseFromSeatSeconds=.48f,StationExitStand=3.10f,StationExitWalk=6.46f/2.5f,StationPlatformOrigin=-6.46f;
  bool stationDeparting;
  void BeginStationDeparture()
  {
   if(stationBoarding)return;
   if(!stationPlatform){OnStationDepartureFinished();return;}
   var order=new System.Collections.Generic.List<int>();
   for(int i=0;i<shiftPassengerCount;i++)if(passengerRigs[i]&&passengerHeads[i])order.Add(i);
   if(order.Count==0){OnStationDepartureFinished();return;}
   order.Sort((a,b)=>Mathf.Abs(passengerRigs[a].transform.position.z-StationDoorZ).CompareTo(Mathf.Abs(passengerRigs[b].transform.position.z-StationDoorZ)));
   stationBoardAge=stationBoardEnd=0f;float previousDoor=-1f;
   foreach(int i in order){
    var rig=passengerRigs[i].transform;
    var r=new BoardingRider{index=i,rig=rig,seat=rig.position,seatRotation=rig.rotation,currentFacing=rig.rotation};
    r.seat.y=SeatedPassengerY;r.second=Mathf.Abs(r.seat.z-StationDoorZ)/3f;
    r.start=Mathf.Max(.23f,previousDoor+.47f-StationExitStand-r.second);
    previousDoor=r.start+StationExitStand+r.second;
    stationBoardEnd=Mathf.Max(stationBoardEnd,previousDoor+StationExitWalk);
    boardingRiders[i]=r;
   }
   stationBoarding=stationDeparting=true;stationPlatform.gameObject.SetActive(true);SetStationDoor(0);
   message="STATION / Passengers are leaving the train.";messageFor=7f;
  }
  void TickStationDeparture(float dt)
  {
   stationBoardAge+=dt;
   SetStationDoor(BoardingEase(stationBoardAge/.86f)*(1f-BoardingEase((stationBoardAge-stationBoardEnd)/.77f)));
   for(int i=0;i<boardingRiders.Length;i++){
    var r=boardingRiders[i];if(r==null||r.gone)continue;
    float age=stationBoardAge-r.start;if(age<0f)continue;
     if(age>=StationExitStand+r.second+StationExitWalk){r.gone=true;r.rig.gameObject.SetActive(false);var departingBag=passengerLuggage[i];if(departingBag!=null)departingBag.root.gameObject.SetActive(false);continue;}
     if(r.pose==null){
      var head=passengerHeads[i];
      r.exitHeadStart=head.localRotation;
      r.exitHeadLevel=Quaternion.Inverse(r.rig.rotation)*idleHeads[i];
     EndPassengerPage(i);EndPassengerPocket(i);
     r.pose=MakeBoardingPose(i,true);
     if(passengerProps[i])passengerProps[i].gameObject.SetActive(false);
    }
    var face=r.seat.x<0?Vector3.right:Vector3.left;
     float stand=BoardingEase(age/RiseFromSeatSeconds);
    var row=new Vector3(0,SeatedPassengerY,r.seat.z);var door=new Vector3(0,SeatedPassengerY,StationDoorZ);
    var outside=new Vector3(StationPlatformOrigin,SeatedPassengerY,StationDoorZ);Vector3 pos, travel;
     var bag=passengerLuggage[i];
     float sway=.23f;
     var overFeet=r.seat+face*sway;
     var rackStand=r.seat+face*LuggageApproachGap;
     if(bag!=null)rackStand.z=bag.home.z;
     float toRack=BoardingEase((age-RiseFromSeatSeconds)/.74f);
     float toAisle=BoardingEase((age-2.53f)/.57f);
     if(age<RiseFromSeatSeconds){pos=Vector3.Lerp(r.seat,overFeet,stand);travel=face;}
     else if(age<StationExitStand){
      pos=Vector3.Lerp(Vector3.Lerp(overFeet,rackStand,toRack),row,toAisle);travel=face;
     }
    else if(age<StationExitStand+r.second){pos=Vector3.Lerp(row,door,(age-StationExitStand)/Mathf.Max(.001f,r.second));travel=(door-row).normalized;}
    else{pos=Vector3.Lerp(door,outside,(age-StationExitStand-r.second)/StationExitWalk);travel=Vector3.left;}
     float stepAge=Mathf.Max(0f,age-RiseFromSeatSeconds),stride=stepAge*11.7f;
     float motion=BoardingEase(stepAge/.27f)*(1f-BoardingEase((age-1.10f)/.13f))+BoardingEase((age-2.53f)/.29f);
     float bob=(.5f-.5f*Mathf.Cos(stride*2f))*.022f*motion;
     float rootRise=StationStandingRise*stand;
     float hop=bag!=null?LuggageStowHop(age-.56f):0f;
     float lean=bag!=null?LuggageStowLean(age-.56f):0f;
     pos.y+=bob+rootRise+hop;
    var goal=Quaternion.AngleAxis(Vector3.SignedAngle(face,travel,Vector3.up),Vector3.up)*r.seatRotation;
    if(bag!=null&&age<StationExitStand){
     float turn=BoardingEase((age-.80f)/.51f)*(1f-BoardingEase((age-2.04f)/.49f));
     r.currentFacing=Quaternion.AngleAxis(Mathf.Sign(r.seat.x)*180f*turn,Vector3.up)*r.seatRotation;
    }else r.currentFacing=Quaternion.Slerp(r.currentFacing,goal,1f-Mathf.Exp(-15f*dt));
    r.rig.SetPositionAndRotation(pos,r.currentFacing);
     passengerHeads[i].localRotation=Quaternion.Slerp(r.exitHeadStart,r.exitHeadLevel,BoardingEase(age/.33f));
     var p=r.pose;
     for(int k=0;k<2;k++){
      Vector3? ankle=null;Vector2? lip=null;
      if(age<RiseFromSeatSeconds+.20f){
       float gap=sway*stand;
       var planted=p.sitAnkles[k]-new Vector3(0f,bob+rootRise,gap);
       float swing=BoardingEase(stepAge/.20f);
       var step=new Vector3(k==0?-.087f:.087f,.060f-bob-rootRise,Mathf.Sin(stride+k*Mathf.PI)*.24f*motion);
       ankle=Vector3.Lerp(planted,step,swing);
       if(age<RiseFromSeatSeconds)lip=new Vector2((carriageKit?.40f:.42f)-gap,(carriageKit?.725f:.635f)-p.frame.position.y);
      }
      PoseStationWalkLeg(p,k,stride,motion,1f-stand,bob,rootRise,poseArrivalFoot:ankle,arrivalSeatLip:lip);
     }
     if(p.uprightTorso){
      float forwardLean=stand*(1f-stand)*4f;
      p.uprightTorso.localRotation=Quaternion.Euler(12f*forwardLean+21f*lean,0f,0f)*p.uprightTorso.localRotation;
      p.uprightTorso.localPosition+=Vector3.forward*(.085f*lean);
     }
      TickPassengerLuggageOutbound(r,age,dt,lean);
   }
   if(stationBoardAge<stationBoardEnd+.77f)return;
   ClearDepartingPassengers();stationDeparting=stationBoarding=false;SetStationDoor(0);
   if(stationPlatform)stationPlatform.gameObject.SetActive(false);
   OnStationDepartureFinished();
  }
  void ClearDepartingPassengers()
  {
   for(int i=0;i<shiftPassengerCount;i++){
    var r=boardingRiders[i];if(r!=null&&r.pose!=null){ReleasePearlArms(r.pose.curved);ReleasePearlArms(r.pose.walkLegs);}
     ReleasePassengerLuggage(i);
    EndPassengerPocket(i);EndPassengerPage(i);
    if(passengerPagePoses[i]!=null)ReleasePearlArms(passengerPagePoses[i].curved);
    if(phonePoses[i]!=null){var phonePose=phonePoses[i];if(phonePose.swipeSleeve!=null&&phonePose.swipeSleeve.mesh)Destroy(phonePose.swipeSleeve.mesh);if(phonePose.holdingSleeve!=null&&phonePose.holdingSleeve.mesh)Destroy(phonePose.holdingSleeve.mesh);}
    var special=seatPassengerPoses[i];if(special!=null){
     ReleasePearlArms(special.legs);
     if(special.waveSleeve!=null&&special.waveSleeve.mesh)Destroy(special.waveSleeve.mesh);
     if(special.braceSleeve!=null&&special.braceSleeve.mesh)Destroy(special.braceSleeve.mesh);
    }
    ReleaseFittedSeatLegs(i);
    if(passengerRigs[i]){passengerRigs[i].SetActive(false);Destroy(passengerRigs[i]);}
    boardingRiders[i]=null;passengerRigs[i]=null;passengerHeads[i]=null;idleHeads[i]=Quaternion.identity;
    passengerEyes[i]=null;eyeRestScale[i]=null;eyeUpAxis[i]=null;passengerSmiles[i]=null;passengerSurprised[i]=null;
    passengerProps[i]=null;passengerPages[i]=null;phonePoses[i]=null;passengerScreens[i]=null;passengerBrows[i]=null;
    passengerFrowns[i]=null;passengerPagePoses[i]=null;passengerPageClock[i]=0;passengerPageCooldown[i]=0;
    passengerPageTurning[i]=false;seatPassengerPoses[i]=null;
   }
   shiftPassengerCount=0;
  }
 }
}
