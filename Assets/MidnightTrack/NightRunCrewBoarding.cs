using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  readonly bool[] crewAlreadyBoarded=new bool[CrewRoleCount];
  readonly CrewBoardingRider[] crewBoardingRiders=new CrewBoardingRider[CrewRoleCount];
  sealed class CrewBoardingRider
  {
   public Transform rig;
   public Vector3 home;
   public float start,enter,aisle,last;
   public Quaternion facing;
  }
  void QueueCrewBoarding(float start)
  {
   for(int role=0;role<CrewRoleCount;role++){
    var obj=stationCrew[role];if(!crewHired[role]||!obj||crewAlreadyBoarded[role]||crewBoardingRiders[role]!=null)continue;
    var home=CrewHome(role);
    var rider=new CrewBoardingRider{rig=obj.transform,home=home,start=start,enter=-StationPlatformOrigin/2.42f,aisle=Mathf.Abs(home.z-StationDoorZ)/3.18f,last=Mathf.Abs(home.x)/1.82f,facing=Quaternion.LookRotation(Vector3.right,Vector3.up)};
    crewBoardingRiders[role]=rider;
    obj.transform.SetPositionAndRotation(new Vector3(StationPlatformOrigin,0f,StationDoorZ),rider.facing);
    obj.SetActive(false);
    stationDoorClose=Mathf.Max(stationDoorClose,rider.start+rider.enter-.32f);
    stationBoardEnd=Mathf.Max(stationBoardEnd,rider.start+rider.enter+rider.aisle+rider.last+.30f);
    start+=.74f;
   }
  }
  void FinishCrewBoarding(int role)
  {
   var rider=crewBoardingRiders[role];if(rider==null)return;
   if(rider.rig){
    rider.rig.SetPositionAndRotation(rider.home,CrewHomeFacing(role));
    PoseEngineerGait(role,false,1f);
    rider.rig.gameObject.SetActive(true);crewAlreadyBoarded[role]=true;
   }
   crewBoardingRiders[role]=null;
  }
  void TickCrewBoarding(float dt)
  {
   for(int role=0;role<CrewRoleCount;role++){
    var rider=crewBoardingRiders[role];if(rider==null)continue;
    if(!rider.rig){crewBoardingRiders[role]=null;continue;}
    float age=stationBoardAge-rider.start;if(age<0f)continue;
    var from=new Vector3(StationPlatformOrigin,0f,StationDoorZ);var corner=new Vector3(0f,0f,StationDoorZ);
    var aisleEnd=new Vector3(0f,0f,rider.home.z);Vector3 pos;Quaternion target;
    bool walking=true;
    if(age<rider.enter){pos=Vector3.Lerp(from,corner,age/rider.enter);target=Quaternion.LookRotation(Vector3.right,Vector3.up);}
    else if(age<rider.enter+rider.aisle){pos=Vector3.Lerp(corner,aisleEnd,(age-rider.enter)/Mathf.Max(.001f,rider.aisle));target=Quaternion.LookRotation((aisleEnd-corner).normalized,Vector3.up);}
    else if(age<rider.enter+rider.aisle+rider.last){float u=(age-rider.enter-rider.aisle)/Mathf.Max(.001f,rider.last);pos=Vector3.Lerp(aisleEnd,rider.home,u);target=Quaternion.LookRotation(rider.home.x<0f?Vector3.left:Vector3.right,Vector3.up);}
    else{pos=rider.home;target=CrewHomeFacing(role);walking=false;if(age>=rider.enter+rider.aisle+rider.last+.30f){FinishCrewBoarding(role);continue;}}
    rider.facing=Quaternion.RotateTowards(rider.facing,target,dt*570f);
    rider.rig.SetPositionAndRotation(pos,rider.facing);
    if(!rider.rig.gameObject.activeSelf)rider.rig.gameObject.SetActive(true);
    PoseEngineerGait(role,walking,dt);
   }
  }
 }
}
