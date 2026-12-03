using System;
using UnityEngine;

namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  const float StationDoorZ=-3.60f, StationDoorHalf=.62f, StationDoorX=-2.055f;
  readonly Transform[] stationDoorLeaves=new Transform[2];
  Transform stationPlatform;
  bool stationBoarding;
  float stationBoardAge, stationBoardEnd, stationDoorClose;
  readonly BoardingRider[] boardingRiders=new BoardingRider[PassengerCapacity];
  readonly PassengerPocket[] passengerPockets=new PassengerPocket[PassengerCapacity];

  sealed class BoardingRider
  {
   public int index;
   public PassengerPose pose;
   public Transform rig;
   public Vector3 seat,luggageHeadHome;
    public Quaternion seatRotation, currentFacing, exitHeadStart, exitHeadLevel;
   public float start, first, second;
    public bool gone;
  }
  sealed class PassengerPocket
  {
   public PassengerPose pose;
   public Transform prop;
   public Vector3 at, scale;
   public Quaternion rotation;
   public float age;
  }
  sealed class PassengerPose
  {
   public Transform frame;
   public Vector3 hip;
   public readonly Vector3[] sitAnkles=new Vector3[2];
   public Renderer[] hidden;
   public bool[] visible;
   public Transform[] shoes=new Transform[2];
   public PearlArmCurve[] walkLegs;
   public Transform uprightTorso;
   public Vector3 seatedTorsoCenter,uprightTorsoCenter;
   public Quaternion seatedTorsoRotation;
    public Transform[] hands=new Transform[2];
    public PearlArmCurve[] curved=new PearlArmCurve[2];
  }
  static float BoardingEase(float t)=>Mathf.SmoothStep(0f,1f,Mathf.Clamp01(t));
  const int PearlRings=12,PearlSides=10;
  sealed class PearlArmCurve
  {
   public Mesh mesh;
   public Vector3[] vertices=new Vector3[(PearlRings+1)*PearlSides];
   public Vector3[] normals=new Vector3[(PearlRings+1)*PearlSides];
  }
  static PearlArmCurve BuildPearlArm(Transform parent,Material material,string name)
  {
   var go=new GameObject(name); go.transform.SetParent(parent,false);
   var arm=new PearlArmCurve{mesh=new Mesh{name=name}};arm.mesh.MarkDynamic();
   go.AddComponent<MeshFilter>().sharedMesh=arm.mesh;
   go.AddComponent<MeshRenderer>().sharedMaterial=material;
   arm.mesh.vertices=arm.vertices;
   var indices=new int[PearlRings*PearlSides*6];int w=0;
   for(int ring=0;ring<PearlRings;ring++)for(int s=0;s<PearlSides;s++){
    int a=ring*PearlSides+s,b=(ring+1)*PearlSides+s,c=(ring+1)*PearlSides+(s+1)%PearlSides,d=ring*PearlSides+(s+1)%PearlSides;
    indices[w++]=a;indices[w++]=c;indices[w++]=b;indices[w++]=a;indices[w++]=d;indices[w++]=c;
   }
   arm.mesh.triangles=indices;
   return arm;
  }
  static void FitPearlArm(PearlArmCurve arm,Vector3 shoulder,Vector3 elbow,Vector3 wrist,float thick=.043f,float thin=.025f)
  {
   if(arm==null||!arm.mesh)return;
   var forearm=(wrist-elbow).normalized;
   var p0=shoulder-(elbow-shoulder).normalized*.018f;
   var p1=Vector3.Lerp(shoulder,elbow,.91f);
   var p2=Vector3.Lerp(wrist,elbow,.89f);
   var p3=wrist+forearm*.022f;
   for(int r=0;r<=PearlRings;r++){
    float t=r/(float)PearlRings,u=1f-t;
    var pos=u*u*u*p0+3f*u*u*t*p1+3f*u*t*t*p2+t*t*t*p3;
    var tangent=(3f*u*u*(p1-p0)+6f*u*t*(p2-p1)+3f*t*t*(p3-p2)).normalized;
    if(tangent.sqrMagnitude<.5f)tangent=Vector3.up;
    var a=Vector3.Cross(tangent,Mathf.Abs(tangent.x)<.97f?Vector3.right:Vector3.forward).normalized;
    var b=Vector3.Cross(tangent,a);
    float radius=Mathf.Lerp(thick,thin,t)*(.97f+.06f*Mathf.Sin(t*Mathf.PI));
    if(r==0||r==PearlRings)radius*=.68f;
    for(int s=0;s<PearlSides;s++){
     float angle=s*Mathf.PI*2f/PearlSides;int i=r*PearlSides+s;
     var radial=a*Mathf.Cos(angle)+b*Mathf.Sin(angle);arm.normals[i]=radial;arm.vertices[i]=pos+radius*radial;
    }
   }
   arm.mesh.vertices=arm.vertices;arm.mesh.normals=arm.normals;arm.mesh.RecalculateBounds();
  }
  static void ReleasePearlArms(PearlArmCurve[] arms)
  {
   if(arms==null)return;foreach(var arm in arms)if(arm!=null&&arm.mesh)Destroy(arm.mesh);
  }

  void BuildStationDoor()
  {
   var meshes=GetComponentsInChildren<MeshRenderer>();
   foreach(var m in meshes){
    var b=m.bounds;
    if(b.center.x> -1.95f || b.min.z>=StationDoorZ+StationDoorHalf || b.max.z<=StationDoorZ-StationDoorHalf)continue;
    string n=m.name;
    bool trim=n.StartsWith("Window shade behind trim")||n.StartsWith("Window sill")||n.StartsWith("Window top lip")||n.StartsWith("Window upright");
    bool shell=n=="Lower wall"||n=="Upper wall"||n=="Dark windows"||n=="Carriage waist trim"||n=="Window post";
    if(!trim&&!shell)continue;
    m.enabled=false;var collider=m.GetComponent<Collider>();bool wasSolid=collider&&collider.enabled;
    if(collider)collider.enabled=false;
    for(int i=0;i<2;i++){
     float lo=i==0?b.min.z:Mathf.Max(b.min.z,StationDoorZ+StationDoorHalf);
     float hi=i==0?Mathf.Min(b.max.z,StationDoorZ-StationDoorHalf):b.max.z;
     if(hi-lo<.005f)continue;
     Cube(n+" / doorway edge",new Vector3(b.center.x,b.center.y,(lo+hi)*.5f),
      new Vector3(Mathf.Max(.015f,b.size.x),Mathf.Max(.012f,b.size.y),hi-lo),m.sharedMaterial,shell&&wasSolid);
    }
   }
   var trimMat=Mat(steel.shader,new Color(.24f,.38f,.43f));var doorMat=Mat(steel.shader,new Color(.12f,.22f,.26f));
   var yellow=Mat(steel.shader,new Color(.79f,.54f,.10f));var lamp=Mat(steel.shader,new Color(.35f,.83f,.80f),true);
   for(int s=-1;s<=1;s+=2){
    Cube("Station door jamb",new Vector3(StationDoorX,1.10f,StationDoorZ+s*(StationDoorHalf+.027f)),new Vector3(.20f,2.2f,.073f),trimMat,false);
    var leaf=Cube("Station sliding door "+(s<0?"L":"R"),new Vector3(StationDoorX,1.105f,StationDoorZ+s*.305f),new Vector3(.095f,2.17f,.611f),doorMat,false).transform;
    stationDoorLeaves[s<0?0:1]=leaf;
    var stripe=Cube("Station door safety stripe",leaf.position+new Vector3(.051f,-.89f,0),new Vector3(.009f,.056f,.55f),yellow,false);
    stripe.transform.SetParent(leaf,true);
    var inset=Cube("Station door inset",leaf.position+new Vector3(.052f,.40f,0),new Vector3(.022f,.64f,.34f),glass,false);
    inset.transform.SetParent(leaf,true);
   }
   Cube("Station door header",new Vector3(StationDoorX,2.25f,StationDoorZ),new Vector3(.19f,.17f,1.43f),trimMat,false);
    Cube("Upper station door bulkhead",new Vector3(-2.145f,2.540f,StationDoorZ),new Vector3(.234f,.435f,1.252f),steel,false);
   Cube("Station door status",new Vector3(StationDoorX+.107f,2.25f,StationDoorZ),new Vector3(.012f,.026f,.22f),lamp,false);
   Cube("Station door threshold",new Vector3(StationDoorX,.012f,StationDoorZ),new Vector3(.31f,.022f,1.25f),yellow,false);
   var barrier=new GameObject("Invisible station door player barrier");barrier.transform.SetParent(transform,false);
   barrier.transform.position=new Vector3(StationDoorX-.067f,1.36f,StationDoorZ);
   barrier.AddComponent<BoxCollider>().size=new Vector3(.17f,2.72f,1.35f);
   stationPlatform=new GameObject("Night platform glimpse").transform;stationPlatform.SetParent(transform,false);
   var platformMat=Mat(steel.shader,new Color(.18f,.22f,.25f));var platformWall=Mat(steel.shader,new Color(.10f,.18f,.23f));
   AddPlatformCube("Wet platform",new Vector3(-4.11f,-.13f,StationDoorZ),new Vector3(3.83f,.23f,7.8f),platformMat);
   AddPlatformCube("Platform edge stripe",new Vector3(-2.41f,-.011f,StationDoorZ),new Vector3(.13f,.017f,7f),yellow);
   AddPlatformCube("Foggy station backdrop",new Vector3(-6.14f,1.56f,StationDoorZ),new Vector3(.20f,3.3f,8f),platformWall);
   for(int k=-1;k<=1;k++){
    // Keep the entire platform-to-door lane clear of columns.
    float z=StationDoorZ+(k==0?.97f:k*2.15f);
    AddPlatformCube("Platform column",new Vector3(-4.65f,1.44f,z),new Vector3(.16f,2.88f,.16f),trimMat);
    AddPlatformCube("Platform ceiling lamp",new Vector3(-4.65f,2.79f,z),new Vector3(.68f,.055f,.16f),lamp);
   }
   AddPlatformCube("Station marker",new Vector3(-4.83f,1.81f,StationDoorZ-.30f),new Vector3(.065f,.29f,1.08f),platformWall);
   AddPlatformCube("Station marker glow",new Vector3(-4.79f,1.81f,StationDoorZ-.30f),new Vector3(.010f,.042f,.81f),lamp);
   var fixture=new GameObject("Platform fog lighting").AddComponent<Light>();fixture.transform.SetParent(stationPlatform,false);
   fixture.transform.position=new Vector3(-4f,2.37f,StationDoorZ);fixture.type=LightType.Point;
   fixture.color=new Color(.53f,.78f,.87f);fixture.range=4.2f;fixture.intensity=2.2f;
   var fogShader=Shader.Find("Sprites/Default");
   if(fogShader)for(int i=0;i<4;i++){
    var fog=new Material(fogShader);fog.color=new Color(.25f,.40f,.48f,.10f+i*.055f);fog.renderQueue=3000+i;
    var veil=GameObject.CreatePrimitive(PrimitiveType.Quad);veil.name="Local platform fog "+(i+1);
    var collider=veil.GetComponent<Collider>();if(collider)collider.enabled=false;
    veil.transform.SetParent(stationPlatform,false);
    veil.transform.SetPositionAndRotation(new Vector3(-3.87f-i*.63f,1.4f,StationDoorZ),Quaternion.Euler(0,90,0));
    veil.transform.localScale=new Vector3(7.7f,3.0f,1f);veil.GetComponent<MeshRenderer>().sharedMaterial=fog;
   }
   stationPlatform.gameObject.SetActive(false);
  }
  void AddPlatformCube(string label,Vector3 position,Vector3 size,Material material)
  { Cube(label,position,size,material,false).transform.SetParent(stationPlatform,true); }

  void SetStationDoor(float amount)
  {
   for(int i=0;i<2;i++)if(stationDoorLeaves[i]){
    var p=stationDoorLeaves[i].position;
    p.z=StationDoorZ+(i==0?-1f:1f)*(.305f+amount*.65f);stationDoorLeaves[i].position=p;
   }
  }

  readonly Mesh[][] fittedSeatLegMeshes=new Mesh[PassengerCapacity][];
  static Vector3 LegCubic(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t)
  {
   float u=1f-t;return u*u*u*a+3f*u*u*t*b+3f*u*t*t*c+t*t*t*d;
  }
  static Vector3 RoundedLegCenter(Vector3 hip,Vector3 knee,Vector3 foot,Vector2 lip,float t,float blend)
  {
   var raw=LegCubic(hip-(knee-hip).normalized*.018f,Vector3.Lerp(hip,knee,.91f),Vector3.Lerp(foot,knee,.89f),foot+(foot-knee).normalized*.022f,t);
   if(blend<=0f)return raw;
   var crest=new Vector3(Mathf.Lerp(hip.x,foot.x,.75f),lip.y+.085f,lip.x+.078f);
   var tangent=new Vector3(0f,-.35f,.93675f);
   var topHip=hip;topHip.y=Mathf.Max(topHip.y,lip.y+.085f);
   var smooth=t<=.47f?LegCubic(topHip,Vector3.Lerp(topHip,crest,.39f),crest-tangent*.10f,crest,t/.47f):
    LegCubic(crest,crest+tangent*.086f,foot+new Vector3(0f,.22f,.035f),foot-Vector3.up*.025f,(t-.47f)/.53f);
   return Vector3.Lerp(raw,smooth,blend);
  }
  static float FullLegRadius(float t)=>Mathf.Lerp(.074f,.050f,t);
  static bool RoundedLegClearsCushion(Vector3 hip,Vector3 knee,Vector3 foot,Vector2 lip,float blend)
  {
   for(int n=0;n<=36;n++){
    float t=n/36f;var at=RoundedLegCenter(hip,knee,foot,lip,t,blend);
    float y=Mathf.Max(0f,Mathf.Max(at.y-lip.y,lip.y-.13f-at.y)),z=Mathf.Max(0f,at.z-lip.x);
    float r=FullLegRadius(t)+.008f;if(y*y+z*z<r*r)return false;
   }
   return true;
  }
  static void FitRoundedSeatedTube(PearlArmCurve arm,Vector3 hip,Vector3 knee,Vector3 foot,Vector2 lip,float seated)
  {
   if(arm==null||!arm.mesh)return;
   float blend=BoardingEase(seated);
   if(blend<1f&&!RoundedLegClearsCushion(hip,knee,foot,lip,blend)){
    float lo=blend,hi=1f;
    for(int i=0;i<8;i++){float mid=(lo+hi)*.5f;if(RoundedLegClearsCushion(hip,knee,foot,lip,mid))hi=mid;else lo=mid;}
    blend=hi;
   }
   for(int ring=0;ring<=PearlRings;ring++){
    float t=ring/(float)PearlRings;
    var at=RoundedLegCenter(hip,knee,foot,lip,t,blend);
    var tangent=(RoundedLegCenter(hip,knee,foot,lip,Mathf.Min(1f,t+.005f),blend)-RoundedLegCenter(hip,knee,foot,lip,Mathf.Max(0f,t-.005f),blend)).normalized;
    if(tangent.sqrMagnitude<.5f)tangent=Vector3.up;
    var a=Vector3.Cross(tangent,Mathf.Abs(tangent.x)<.97f?Vector3.right:Vector3.forward).normalized;var b=Vector3.Cross(tangent,a);
    float r=Mathf.Lerp(Mathf.Lerp(.066f,.047f,t),FullLegRadius(t),blend);
    for(int s=0;s<PearlSides;s++){
     float angle=s*Mathf.PI*2f/PearlSides;int i=ring*PearlSides+s;
     var radial=a*Mathf.Cos(angle)+b*Mathf.Sin(angle);arm.normals[i]=radial;arm.vertices[i]=at+r*radial;
    }
   }
   arm.mesh.vertices=arm.vertices;arm.mesh.normals=arm.normals;arm.mesh.RecalculateBounds();
  }
  static PearlArmCurve NewSeatedTubeMesh()
  {
   var arm=new PearlArmCurve{mesh=new Mesh{name="Full rounded seated passenger leg"}};
   arm.mesh.vertices=arm.vertices;var indices=new int[PearlRings*PearlSides*6];int w=0;
   for(int ring=0;ring<PearlRings;ring++)for(int s=0;s<PearlSides;s++){
    int a=ring*PearlSides+s,b=(ring+1)*PearlSides+s,c=(ring+1)*PearlSides+(s+1)%PearlSides,d=ring*PearlSides+(s+1)%PearlSides;
    indices[w++]=a;indices[w++]=c;indices[w++]=b;indices[w++]=a;indices[w++]=d;indices[w++]=c;
   }
   arm.mesh.triangles=indices;return arm;
  }
  void FitImportedSeatedLegs(int i,PassengerPose pose,Renderer[] source)
  {
   if(fittedSeatLegMeshes[i]!=null)return;
   var copies=new System.Collections.Generic.List<Mesh>(2);var frame=pose.frame;
   var lip=new Vector2(carriageKit?.40f:.42f,(carriageKit?.725f:.635f)-frame.position.y);
   foreach(var renderer in source){
    if(!renderer.name.StartsWith("Seated leg",StringComparison.OrdinalIgnoreCase))continue;
    var filter=renderer.GetComponent<MeshFilter>();if(!filter)continue;
    int k=frame.InverseTransformPoint(renderer.bounds.center).x<0f?0:1;float side=k==0?-1f:1f;
    var arm=NewSeatedTubeMesh();var hip=pose.hip+new Vector3(side*.053f,.031f,0f);var foot=pose.sitAnkles[k];
    FitRoundedSeatedTube(arm,hip,(hip+foot)*.5f,foot,lip,1f);
    for(int j=0;j<arm.vertices.Length;j++){
     arm.vertices[j]=filter.transform.InverseTransformPoint(frame.TransformPoint(arm.vertices[j]));
     arm.normals[j]=filter.transform.localToWorldMatrix.transpose.MultiplyVector(frame.TransformDirection(arm.normals[j])).normalized;
    }
    arm.mesh.vertices=arm.vertices;arm.mesh.normals=arm.normals;arm.mesh.RecalculateBounds();
    filter.sharedMesh=arm.mesh;copies.Add(arm.mesh);
   }
   fittedSeatLegMeshes[i]=copies.ToArray();
  }
  void ReleaseFittedSeatLegs(int i)
  {
   var copies=fittedSeatLegMeshes[i];if(copies==null)return;
   foreach(var mesh in copies)if(mesh)Destroy(mesh);fittedSeatLegMeshes[i]=null;
  }
  PassengerPose MakeBoardingPose(int i,bool legs)
  {
   var rig=passengerRigs[i].transform;var face=rig.position.x<0?Vector3.right:Vector3.left;
   var all=rig.GetComponentsInChildren<Renderer>(true);var p=new PassengerPose();
   p.frame=PassengerFrame(rig,legs?"Boarding walk pose":"Pocket reach pose",rig.position,Quaternion.LookRotation(face,Vector3.up));
   var hip=Array.Find(all,m=>m.name=="Hip cap");p.hip=hip?p.frame.InverseTransformPoint(hip.bounds.center):new Vector3(0,.76f,.015f);
   var leg=Array.Find(all,m=>m.name.StartsWith("Seated leg"));var shoe=Array.Find(all,m=>m.name.StartsWith("Slate shoe"));
   var hand=Array.Find(all,m=>m.name.StartsWith("Rounded hand"));var skin=hand?hand.sharedMaterial:steel;
   var body=legs?Array.Find(all,m=>m.name=="Continuous curved body"):null;
   if(body){
    p.uprightTorso=SkinPart(p.frame,"Upright rounded walking torso",PrimitiveType.Sphere,body.sharedMaterial);
    p.seatedTorsoCenter=p.frame.InverseTransformPoint(body.bounds.center);
    p.uprightTorsoCenter=new Vector3(p.hip.x,p.seatedTorsoCenter.y+.014f,
         Mathf.Lerp(p.hip.z,.016f,.55f));
    p.seatedTorsoRotation=Quaternion.Euler(8f,0f,0f);
     p.uprightTorso.localScale=new Vector3(.238f,.530f,.194f);
    p.uprightTorso.localPosition=p.uprightTorsoCenter;
   }
   p.hidden=Array.FindAll(all,m=>m.name.StartsWith("Rounded hand")||m.name.StartsWith("Soft seated arm")||
     legs&&(m==body||m==hip||m.name.StartsWith("Seated leg")||m.name.StartsWith("Slate shoe")));
   p.visible=new bool[p.hidden.Length];
   for(int k=0;k<p.hidden.Length;k++){p.visible[k]=p.hidden[k].enabled;p.hidden[k].enabled=false;}
   if(phonePoses[i]!=null)phonePoses[i].frame.gameObject.SetActive(false);
   if(legs){
    p.walkLegs=new PearlArmCurve[2];
    var seatedShoes=Array.FindAll(all,m=>m.name.StartsWith("Slate shoe"));
    for(int k=0;k<2;k++){
     float sign=k==0?-1f:1f;
     var original=Array.Find(seatedShoes,m=>p.frame.InverseTransformPoint(m.bounds.center).x*sign>0f);
     p.sitAnkles[k]=original?p.frame.InverseTransformPoint(original.bounds.center)-new Vector3(0,-.013f,.046f):new Vector3(sign*.087f,.060f,.41f);
    }
   }
   if(legs)FitImportedSeatedLegs(i,p,all);
   for(int k=0;k<2;k++){
     p.curved[k]=BuildPearlArm(p.frame,skin,"Curved gesture arm");
    p.hands[k]=SkinPart(p.frame,"Gesture hand",PrimitiveType.Sphere,skin);p.hands[k].localScale=new Vector3(.073f,.097f,.067f);
    if(!legs)continue;
    p.walkLegs[k]=BuildPearlArm(p.frame,leg?leg.sharedMaterial:steel,"Seamless boarding trouser");
    p.shoes[k]=SkinPart(p.frame,"Boarding shoe",PrimitiveType.Sphere,shoe?shoe.sharedMaterial:steel);
    p.shoes[k].localScale=new Vector3(.112f,.090f,.205f);
   }
   return p;
  }
  void EndBoardingPose(int i,PassengerPose p)
  {
   ReleasePearlArms(p.curved);ReleasePearlArms(p.walkLegs);
   if(p.frame){p.frame.gameObject.SetActive(false);Destroy(p.frame.gameObject);}
   for(int k=0;k<p.hidden.Length;k++)if(p.hidden[k])p.hidden[k].enabled=p.visible[k];
   if(phonePoses[i]!=null)phonePoses[i].frame.gameObject.SetActive(true);
  }
  static void BoardingArm(PassengerPose p,int k,Vector3 wrist)
  {
   float sign=k==0?-1f:1f;var shoulder=new Vector3(sign*.106f,1.075f,-.016f);
   var elbow=Vector3.Lerp(shoulder,wrist,.48f)+new Vector3(sign*.036f,-.021f,-.047f);
    FitPearlArm(p.curved[k],shoulder,elbow,wrist);
   var handDirection=(wrist-elbow).normalized;
   p.hands[k].localPosition=wrist+handDirection*.022f;
   p.hands[k].localRotation=Quaternion.FromToRotation(Vector3.up,handDirection);
  }
   const float StationStandingRise=.132f;
   static void PoseStationWalkLeg(PassengerPose p,int k,float stride,float motion,float seated,float bob,float rootRise=0f,float plantFoot=-1f,Vector3? poseArrivalFoot=null,Vector2? arrivalSeatLip=null)
  {
   if(k==0&&p.uprightTorso){
    p.uprightTorso.localPosition=Vector3.Lerp(p.uprightTorsoCenter,p.seatedTorsoCenter,seated);
    var standing=Quaternion.Euler(.8f,Mathf.Sin(stride)*2.1f*motion,Mathf.Cos(stride)*1.15f*motion);
    p.uprightTorso.localRotation=Quaternion.Slerp(standing,p.seatedTorsoRotation,seated);
   }
   float side=k==0?-1f:1f, phase=stride+k*Mathf.PI;
   float forward=Mathf.Sin(phase)*.24f*motion;
   float swing=Mathf.Max(0f,Mathf.Cos(phase));
   float lift=swing*swing*.086f*motion;
    var hip=p.hip+new Vector3(side*Mathf.Lerp(.041f,.053f,seated),Mathf.Lerp(.079f,.031f,seated),0f);
    float z=plantFoot>=0f?plantFoot:Mathf.Lerp(forward,.41f,seated);
    var foot=new Vector3(side*.087f,.060f+lift-bob-rootRise,z);
    if(poseArrivalFoot.HasValue)foot=poseArrivalFoot.Value;
    var delta=foot-hip;float dist=Mathf.Max(.001f,delta.magnitude);
    var axis=delta/dist;
    const float thigh=.49f,shin=.445f;
    float reach=Mathf.Min(dist,thigh+shin-.001f);
    float along=(thigh*thigh-shin*shin+reach*reach)/(2f*reach);
    float bend=Mathf.Sqrt(Mathf.Max(0f,thigh*thigh-along*along));
    var kneeBend=Vector3.ProjectOnPlane(Vector3.forward,axis).normalized;
    if(kneeBend.sqrMagnitude<.01f)kneeBend=Vector3.up;
    var knee=hip+axis*along+kneeBend*bend;
    if(arrivalSeatLip.HasValue)FitRoundedSeatedTube(p.walkLegs[k],hip,knee,foot,arrivalSeatLip.Value,seated);
    else FitPearlArm(p.walkLegs[k],hip,knee,foot,.066f,.047f);
   p.shoes[k].localPosition=foot+new Vector3(0f,-.013f,.046f);
   p.shoes[k].localRotation=Quaternion.Euler(-swing*swing*Mathf.Sin(phase)*17f*motion,side*3f,0f);
   BoardingArm(p,k,new Vector3(side*.151f,Mathf.Lerp(.70f,.80f,seated)+lift*.16f,
        Mathf.Lerp(-forward*.67f,.24f,seated)));
  }
  void BeginPassengerPocket(int i,float delay=0f)
  {
   if(!passengerRigs[i]||!passengerProps[i])return;
    EndPassengerPage(i);
   EndPassengerPocket(i);
   var prop=passengerProps[i];
   var p=new PassengerPocket{prop=prop,at=prop.localPosition,rotation=prop.localRotation,scale=prop.localScale,
    age=-delay,pose=MakeBoardingPose(i,false)};
   passengerPockets[i]=p;prop.gameObject.SetActive(false);
   for(int k=0;k<2;k++)BoardingArm(p.pose,k,new Vector3(k==0?-.15f:.15f,.79f,.22f));
  }
  void EndPassengerPocket(int i)
  {
   var p=passengerPockets[i];if(p==null)return;
   if(p.prop){p.prop.SetLocalPositionAndRotation(p.at,p.rotation);p.prop.localScale=p.scale;p.prop.gameObject.SetActive(true);}
   EndBoardingPose(i,p.pose);passengerPockets[i]=null;
  }
  void EndPassengerPockets(){for(int i=0;i<PassengerCapacity;i++)EndPassengerPocket(i);}
  bool TickPassengerPocket(int i,float dt)
  {
   var p=passengerPockets[i];if(p==null)return false;p.age+=dt;
   if(p.age>=.84f){EndPassengerPocket(i);return false;}
   var pose=p.pose;
   bool reading=passengerPages[i];
   var rest=new Vector3(.15f,reading?.87f:.78f,.19f);
   var pocket=new Vector3(reading?.183f:.164f,reading?.89f:.78f,.025f);
   var target=pose.frame.InverseTransformPoint(p.prop.parent.TransformPoint(p.at));
   float reach=BoardingEase(p.age/.24f),draw=BoardingEase((p.age-.24f)/.46f);
   var emerging=Vector3.Lerp(pocket,target,draw)+Vector3.up*(Mathf.Sin(draw*Mathf.PI)*.052f);
   var wrist=p.age<.24f?Vector3.Lerp(rest,pocket,reach):emerging+new Vector3(.015f,-.025f,-.018f);
   BoardingArm(pose,1,wrist);
   BoardingArm(pose,0,Vector3.Lerp(new Vector3(-.14f,.78f,.23f),target+new Vector3(-.075f,-.027f,.009f),BoardingEase((p.age-.45f)/.35f)));
   if(p.age>=.24f){
    p.prop.gameObject.SetActive(true);p.prop.position=pose.frame.TransformPoint(emerging);
    p.prop.localScale=p.scale*Mathf.Lerp(.30f,1f,BoardingEase((p.age-.24f)/.25f));
    p.prop.localRotation=p.rotation*Quaternion.Euler((1f-draw)*49f,0f,(1f-draw)*18f);
   }
   return true;
  }

  readonly PassengerPose[] passengerPagePoses=new PassengerPose[PassengerCapacity];
  readonly float[] passengerPageClock=new float[PassengerCapacity], passengerPageCooldown=new float[PassengerCapacity];
  readonly bool[] passengerPageTurning=new bool[PassengerCapacity];
  void ResetPageTurn(int i)
  {
   var leaf=passengerPages[i];if(leaf){leaf.gameObject.SetActive(false);leaf.localRotation=Quaternion.identity;}
   if(passengerPageTurning[i])passengerPageCooldown[i]=3.15f+(i%4)*.43f;
   passengerPageTurning[i]=false;passengerPageClock[i]=0;
  }
  void EndPassengerPage(int i)
  {
   var p=passengerPagePoses[i];if(p==null||!p.frame||!p.frame.gameObject.activeSelf)return;
   ResetPageTurn(i);p.frame.gameObject.SetActive(false);
   for(int k=0;k<p.hidden.Length;k++)if(p.hidden[k])p.hidden[k].enabled=p.visible[k];
  }
  void EndPassengerPages()
  {
   for(int i=0;i<PassengerCapacity;i++){EndPassengerPage(i);passengerPageCooldown[i]=.75f+(i%4)*.24f;}
  }
  void TickPassengerPage(int i,float dt,bool seated,bool allowed)
  {
   var leaf=passengerPages[i];var book=passengerProps[i];if(!leaf||!book||dt<=0)return;
   if(!seated||!book.gameObject.activeInHierarchy){EndPassengerPage(i);return;}
   var p=passengerPagePoses[i];
   if(p==null){p=MakeBoardingPose(i,false);p.frame.name="Persistent curved reading arms";passengerPagePoses[i]=p;}
   else if(!p.frame.gameObject.activeSelf){
    var rig=passengerRigs[i].transform;p.frame.SetPositionAndRotation(rig.position,Quaternion.LookRotation(rig.position.x<0?Vector3.right:Vector3.left,Vector3.up));
    for(int k=0;k<p.hidden.Length;k++)if(p.hidden[k]){p.visible[k]=p.hidden[k].enabled;p.hidden[k].enabled=false;}
    p.frame.gameObject.SetActive(true);
   }
   var rightRest=p.frame.InverseTransformPoint(book.TransformPoint(new Vector3(.123f,-.020f,-.060f)));
   var leftGrip=p.frame.InverseTransformPoint(book.TransformPoint(new Vector3(-.133f,-.024f,-.070f)));
   var wrist=rightRest;
   if(!allowed)ResetPageTurn(i);
   else{
    if(!passengerPageTurning[i]){
     passengerPageCooldown[i]-=dt;
     if(passengerPageCooldown[i]<=0f)passengerPageTurning[i]=true;
    }
    if(passengerPageTurning[i]){
     float t=passengerPageClock[i]+=dt;
     if(t>=1.55f)ResetPageTurn(i);
     else{
      float turn=BoardingEase((t-.34f)/.76f);
      leaf.localRotation=Quaternion.Euler(0,0,178f*turn);leaf.gameObject.SetActive(t>=.27f&&t<1.17f);
      var edge=p.frame.InverseTransformPoint(leaf.TransformPoint(new Vector3(.142f,.005f,.065f)))+new Vector3(.007f,.028f,-.028f);
      wrist=Vector3.Lerp(rightRest,edge,BoardingEase(t/.34f));
      if(t>1.10f){float back=BoardingEase((t-1.10f)/.45f);wrist=Vector3.Lerp(edge,rightRest,back)+Vector3.up*(Mathf.Sin(back*Mathf.PI)*.052f);}
     }
    }
   }
   BoardingArm(p,1,wrist);BoardingArm(p,0,leftGrip);
  }
  Material passengerBookInk;
  void PrintTurningSheet(Transform leaf)
  {
   if(!passengerBookInk)passengerBookInk=Mat(steel.shader,new Color(.095f,.067f,.048f));
   for(int side=-1;side<=1;side+=2)
    for(int row=0;row<5;row++)
     PassengerPart(leaf,side>0?"Printed page line / front":"Printed page line / back",
      new Vector3(.075f,side*.0031f,.055f-row*.024f),new Vector3(row==4?.078f:.108f,.001f,.003f),passengerBookInk);
  }
   bool BoardingPassenger(int i)
   {
    var r=boardingRiders[i];return stationBoarding&&r!=null&&(!stationDeparting||r.pose!=null||r.gone);
   }
  const float SeatArrivalTurn=.68f, SeatArrivalSit=.85f, SeatApproachGap=.42f, LuggageApproachGap=.70f;
  float RiderTurnSeconds(int i)=>PassengerLuggageStowSeconds(i)>0f?SeatArrivalTurn:0f;
  void BeginStationBoarding(int first)
  {
    if(!stationPlatform)return;
   stationBoardAge=stationBoardEnd=stationDoorClose=0f;
    float nextCrewStart=1.08f;
   for(int i=first;i<shiftPassengerCount;i++){
    var obj=passengerRigs[i];if(!obj||!passengerHeads[i])continue;
     EndPassengerPage(i);
    EndPassengerPocket(i);
    var rig=obj.transform;var rider=new BoardingRider{index=i,rig=rig,seat=rig.position,seatRotation=rig.rotation,luggageHeadHome=passengerHeads[i].localPosition,pose=MakeBoardingPose(i,true)};
     QueuePassengerLuggage(rider);
    if(passengerProps[i])passengerProps[i].gameObject.SetActive(false);
     rider.start=1.08f+(i-first)*.48f;rider.first=-StationPlatformOrigin/2.5f;rider.second=Mathf.Abs(rider.seat.z-StationDoorZ)/3f;
    var face=rider.seat.x<0?Vector3.right:Vector3.left;
    rider.currentFacing=Quaternion.AngleAxis(Vector3.SignedAngle(face,Vector3.right,Vector3.up),Vector3.up)*rider.seatRotation;
    boardingRiders[i]=rider;
     nextCrewStart=Mathf.Max(nextCrewStart,rider.start+.74f);
     stationBoardEnd=Mathf.Max(stationBoardEnd,rider.start+rider.first+rider.second+PassengerLuggageStowSeconds(i)+RiderTurnSeconds(i)+SeatArrivalSit);
    stationDoorClose=Mathf.Max(stationDoorClose,rider.start+rider.first-.37f);
    rig.gameObject.SetActive(false);
   }
    QueueCrewBoarding(nextCrewStart);
   if(stationBoardEnd<=0f)return;
   stationBoarding=true;stationPlatform.gameObject.SetActive(true);SetStationDoor(0);
    message="STATION / Boarding in progress. Departure held.";messageFor=7f;
   if(motor&&eyes){yaw=-65f;pitch=0f;motor.transform.rotation=Quaternion.Euler(0,yaw,0);eyes.transform.localRotation=Quaternion.identity;}
   SetPause(false);
  }
  void FinishBoardingRider(BoardingRider r,bool reveal)
  {
   if(r.rig){
    r.rig.SetPositionAndRotation(r.seat,r.seatRotation);r.rig.gameObject.SetActive(true);
    if(passengerHeads[r.index])passengerHeads[r.index].localPosition=r.luggageHeadHome;
     if(r.pose!=null)EndBoardingPose(r.index,r.pose);
     StorePassengerLuggage(r.index);
    if(reveal)BeginPassengerPocket(r.index,.13f);
    else if(passengerProps[r.index])passengerProps[r.index].gameObject.SetActive(true);
   }
   boardingRiders[r.index]=null;
  }
  void EndStationBoarding()
  {
   if(!stationBoarding)return;
   for(int i=0;i<boardingRiders.Length;i++)if(boardingRiders[i]!=null)FinishBoardingRider(boardingRiders[i],false);
    for(int role=0;role<CrewRoleCount;role++)FinishCrewBoarding(role);
    stationDeparting=stationBoarding=false;SetStationDoor(0);if(stationPlatform)stationPlatform.gameObject.SetActive(false);
  }
  void TickStationBoarding(float dt)
  {
    if(stationDeparting){TickStationDeparture(dt);return;}
   stationBoardAge+=dt;
   SetStationDoor(BoardingEase(stationBoardAge/.86f)*(1f-BoardingEase((stationBoardAge-stationDoorClose)/.77f)));
   for(int i=0;i<boardingRiders.Length;i++){
    var r=boardingRiders[i];if(r==null)continue;
    float age=stationBoardAge-r.start;if(age<0)continue;
    float seatAge=age-r.first-r.second;
     float stow=PassengerLuggageStowSeconds(i),turn=RiderTurnSeconds(i),sitAge=seatAge-stow-turn;
     if(sitAge>=SeatArrivalSit){FinishBoardingRider(r,true);continue;}
     var face=r.seat.x<0?Vector3.right:Vector3.left;
     float settle=sitAge<0?0f:BoardingEase(sitAge/SeatArrivalSit);
     bool pivot=turn>0f&&seatAge>=stow&&sitAge<0f;
     float pivotPhase=pivot?Mathf.Clamp01((seatAge-stow)/turn):0f;
     var from=new Vector3(StationPlatformOrigin,SeatedPassengerY,StationDoorZ);var corner=new Vector3(0,SeatedPassengerY,StationDoorZ);
    var row=new Vector3(0,SeatedPassengerY,r.seat.z);Vector3 pos, travel;
    if(age<r.first){pos=Vector3.Lerp(from,corner,age/r.first);travel=Vector3.right;}
    else if(age<r.first+r.second){pos=Vector3.Lerp(corner,row,(age-r.first)/Mathf.Max(.001f,r.second));travel=(row-corner).normalized;}
     else if(sitAge<0f){
      // Stow from the aisle. Step toward the cushion only after turning most of the way.
      float gap=pivot?Mathf.Lerp(LuggageApproachGap,SeatApproachGap,BoardingEase((pivotPhase-.86f)/.14f)):LuggageApproachGap;
      var shelfStand=r.seat+face*(stow>0f?gap:SeatApproachGap);
      pos=Vector3.Lerp(row,shelfStand,BoardingEase(seatAge/.49f));travel=-face;
     }else{
      var seatApproach=r.seat+face*SeatApproachGap;
      pos=Vector3.Lerp(seatApproach,r.seat,settle);travel=face;
     }
     float stride=pivot?pivotPhase*Mathf.PI*2f:age*11.7f,motion=seatAge<.49f?1f:1f-BoardingEase((seatAge-.49f)/.22f);
     if(pivot)motion=.36f*Mathf.Sin(Mathf.PI*pivotPhase);
    float bob=(.5f-.5f*Mathf.Cos(stride*2f))*.022f*motion;
     float rootRise=StationStandingRise*(1f-settle);
     float stowHop=stow>0f?LuggageStowHop(seatAge):0f;
     float stowLean=stow>0f?LuggageStowLean(seatAge):0f;
     pos.y+=bob+rootRise+stowHop;
    var goal=Quaternion.AngleAxis(Vector3.SignedAngle(face,travel,Vector3.up),Vector3.up)*r.seatRotation;
    if(pivot)r.currentFacing=Quaternion.AngleAxis(Mathf.Sign(r.seat.x)*180f*(1f-BoardingEase(pivotPhase)),Vector3.up)*r.seatRotation;
    else if(turn>0f&&sitAge>=0f)r.currentFacing=r.seatRotation;
    else r.currentFacing=Quaternion.Slerp(r.currentFacing,goal,1f-Mathf.Exp(-15f*dt));
    r.rig.SetPositionAndRotation(pos,r.currentFacing);
    if(!r.rig.gameObject.activeSelf)r.rig.gameObject.SetActive(true);
    var p=r.pose;
     for(int k=0;k<2;k++){
      Vector3? planted=null;Vector2? lip=null;
      if(sitAge>=0f){
       // The torso moves back onto the cushion, but the shoes stay planted in the aisle.
       float gap=SeatApproachGap*(1f-settle);
       var ankle=p.sitAnkles[k];ankle.z-=gap;ankle.y-=bob+rootRise;planted=ankle;
       lip=new Vector2((carriageKit?.40f:.42f)-gap,(carriageKit?.725f:.635f)-p.frame.position.y);
      }
      PoseStationWalkLeg(p,k,stride,motion,settle,bob,rootRise,poseArrivalFoot:planted,arrivalSeatLip:lip);
     }
     if(stowLean>0f&&p.uprightTorso){
      p.uprightTorso.localPosition+=Vector3.forward*(.106f*stowLean);
      p.uprightTorso.localRotation=Quaternion.Euler(25f*stowLean,0f,0f)*p.uprightTorso.localRotation;
     }
     if(passengerHeads[i])passengerHeads[i].localPosition=r.luggageHeadHome+r.rig.InverseTransformVector(p.frame.forward*(.182f*stowLean));
     if(seatAge<stow||seatAge<0f)TickPassengerLuggageInbound(r,seatAge,dt);
   }
    TickCrewBoarding(dt);
   if(stationBoardAge>=Mathf.Max(stationBoardEnd,stationDoorClose+.77f)){
    EndStationBoarding();message=$"Shift {shiftLevel:00} / {shiftPassengerCount} passengers aboard.";messageFor=7f;
   }
  }
 }
}
