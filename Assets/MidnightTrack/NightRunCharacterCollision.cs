using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  sealed class CharacterCollisionBody
  {
   public GameObject owner;
   public CapsuleCollider proxy;
   public Renderer skull,hips;
  }
  CharacterCollisionBody[] passengerCollisionBodies,crewCollisionBodies;
  void LateUpdate()
  {
   if(!motor)return;
   if(passengerCollisionBodies==null)passengerCollisionBodies=new CharacterCollisionBody[passengerRigs.Length];
   if(crewCollisionBodies==null)crewCollisionBodies=new CharacterCollisionBody[stationCrew.Length];
   bool changes=false;
   for(int i=0;i<passengerRigs.Length;i++){
    var actor=passengerRigs[i];
    float bottom=actor?actor.transform.position.y+.025f:0f;bool upright=false;
    if(actor&&i==seatDismount&&seatPassengerPoses[i]!=null){
     upright=true;bottom=CharacterFeetFloor(seatPassengerPoses[i].shoes,.053f,actor.transform.position.y);
    }else if(actor&&BoardingPassenger(i)&&boardingRiders[i]?.pose!=null){
     upright=true;bottom=CharacterFeetFloor(boardingRiders[i].pose.shoes,.044f,actor.transform.position.y);
    }
    changes|=FitCharacterCollision(ref passengerCollisionBodies[i],actor,upright?.145f:.167f,bottom,false);
   }
   for(int i=0;i<stationCrew.Length;i++){
    var actor=stationCrew[i];float bottom=actor?Mathf.Max(.014f,actor.transform.position.y+.014f):0f;
    changes|=FitCharacterCollision(ref crewCollisionBodies[i],actor,.154f,bottom,true);
   }
   if(changes)Physics.SyncTransforms();
  }
  static float CharacterFeetFloor(Transform[] shoes,float halfThickness,float fallback)
  {
   float y=float.PositiveInfinity;
   if(shoes!=null)foreach(var foot in shoes)if(foot)y=Mathf.Min(y,foot.position.y-halfThickness);
   return float.IsPositiveInfinity(y)?fallback+.025f:Mathf.Clamp(y,.008f,.30f);
  }
  bool FitCharacterCollision(ref CharacterCollisionBody body,GameObject actor,float radius,float bottom,bool crew)
  {
   if(!actor||!actor.activeInHierarchy){
    if(body!=null&&body.proxy){if(!actor){body.proxy.enabled=false;Destroy(body.proxy.gameObject);body=null;return true;}if(body.proxy.enabled){body.proxy.enabled=false;return true;}}
    return false;
   }
   bool changed=false;
   if(body==null||body.owner!=actor||!body.proxy){
    if(body!=null&&body.proxy){body.proxy.enabled=false;Destroy(body.proxy.gameObject);}
    var obj=new GameObject((crew?"Crew solid capsule / ":"Passenger solid capsule / ")+actor.name);
    obj.layer=2;obj.transform.SetParent(transform,false);
    var c=obj.AddComponent<CapsuleCollider>();c.enabled=false;c.isTrigger=false;c.direction=1;
    var renderers=actor.GetComponentsInChildren<Renderer>(true);
    var skull=System.Array.Find(renderers,r=>r.name.StartsWith("Oversized round head",System.StringComparison.OrdinalIgnoreCase));
    var hips=System.Array.Find(renderers,r=>r.name=="Hip cap"||r.name=="Jacket waist"||r.name=="Work jacket");
    body=new CharacterCollisionBody{owner=actor,proxy=c,skull=skull,hips=hips};changed=true;
   }
   var p=actor.transform.position;
   if(body.hips)p=Vector3.Lerp(p,body.hips.bounds.center,.76f);
   if(body.skull)p=Vector3.Lerp(p,body.skull.bounds.center,.34f);
   float top=body.skull?body.skull.bounds.max.y-.018f:actor.transform.position.y+(crew?1.54f:1.40f);
   top=Mathf.Max(bottom+.72f,top);p.y=(top+bottom)*.5f;
   var proxy=body.proxy;var t=proxy.transform;
   if((t.position-p).sqrMagnitude>.0000001f){t.position=p;changed=true;}
   if(Mathf.Abs(proxy.radius-radius)>.001f){proxy.radius=radius;changed=true;}
   if(Mathf.Abs(proxy.height-(top-bottom))>.001f){proxy.height=top-bottom;changed=true;}
   var player=motor.transform.TransformPoint(motor.center);
   float dx=p.x-player.x,dz=p.z-player.z;
   float margin=proxy.enabled?-Mathf.Min(.11f,motor.skinWidth+.029f):.028f;
   float minDistance=Mathf.Max(.12f,radius+motor.radius+margin);
   bool overlap=motor.enabled&&bottom<player.y+motor.height*.5f-.06f&&top>player.y-motor.height*.5f+.06f&&dx*dx+dz*dz<minDistance*minDistance;
   bool enabled=!overlap;
   if(proxy.enabled!=enabled){proxy.enabled=enabled;changed=true;}
   return changed;
  }
 }
}
