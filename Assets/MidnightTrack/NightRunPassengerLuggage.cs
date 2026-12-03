using System;
using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  const float LuggageShelfY=1.96f, LuggageStowTime=1.69f;
  enum BagMode { Waiting, Racked, Falling, Floor, Carried, PickupGlide, ReturnGlide }
  sealed class PassengerBag
  {
   public Transform root,pull,pullGrip,rackGrip;
   public Transform[] wheels;
   public BagStrap[] activeStraps; public MeshRenderer[] stockStraps;
   public Vector3 pullRest,home,land;
   public Quaternion homeYaw;
   public int car,kind;
   public BagMode mode;
   public float dropAge,glideAge;
   public Vector3 glideFrom;
   public Quaternion glideFromRotation;
  }
  readonly PassengerBag[] passengerLuggage=new PassengerBag[PassengerCapacity];
  readonly GameObject[] passengerBagModels=new GameObject[3];
  static readonly string[] PassengerBagNames={"MT_WheeledSuitcase","MT_NylonBackpack","MT_CanvasHoldall"};
  int activePassengerBag=-1;
  FaultWorldCue luggageMarker;
  void ClearPassengerLuggageMarker()
  {
   if(luggageMarker==null)return;
   luggageMarker.SetVisible(false,false);if(luggageMarker.root)Destroy(luggageMarker.root.gameObject);
   luggageMarker=null;
  }
  void ShowPassengerLuggageMarker(PassengerBag b)
  {
   ClearPassengerLuggageMarker();if(!b.root)return;
   var bounds=GetFaultFocusBounds(b.root,new Bounds(new Vector3(0,.255f,0),new Vector3(.32f,.46f,.28f)));
   var size=bounds.size;
   size=new Vector3(Mathf.Clamp(size.x,.21f,.70f),Mathf.Clamp(size.y,.23f,.78f),Mathf.Clamp(size.z,.17f,.65f));
   luggageMarker=BuildFaultWorldCue(b.root,"Loose luggage fault beacon",bounds.center,size,false,b.kind==0?PrimitiveType.Cube:PrimitiveType.Sphere);
   luggageMarker?.SetVisible(true,false);
  }
  bool passengerLuggageRacksBuilt;
  void BuildPassengerLuggageRacks()
  {
   if(passengerLuggageRacksBuilt)return;passengerLuggageRacksBuilt=true;
   foreach(var m in GetComponentsInChildren<MeshRenderer>()){
    if(!m.name.StartsWith("Overhead rack rail")&&!m.name.StartsWith("Luggage rack support"))continue;
    m.enabled=false;var collider=m.GetComponent<Collider>();if(collider)collider.enabled=false;
   }
   for(int i=0;i<PassengerBagNames.Length;i++)passengerBagModels[i]=Resources.Load<GameObject>(PassengerBagNames[i]);
   var shelf=Mat(steel.shader,new Color(.15f,.23f,.27f));var lip=Mat(steel.shader,new Color(.30f,.39f,.39f));
   var rubber=Mat(steel.shader,new Color(.061f,.081f,.084f));
   for(int car=0;car<3;car++)for(int s=-1;s<=1;s+=2){
    float z=car*14f;
    if(car==0&&s<0){LuggageShelfSpan(s,z-6.46f,StationDoorZ-StationDoorHalf-.16f,shelf,lip,rubber);
     LuggageShelfSpan(s,StationDoorZ+StationDoorHalf+.16f,z+6.46f,shelf,lip,rubber);}
    else LuggageShelfSpan(s,z-6.46f,z+6.46f,shelf,lip,rubber);
   }
  }
  void LuggageShelfSpan(int side,float a,float b,Material tray,Material lip,Material rubber)
  {
   float length=b-a;if(length<.1f)return;float z=(a+b)*.5f,x=side*1.76f;
   Cube("Luggage shelf deck",new Vector3(x,LuggageShelfY-.037f,z),new Vector3(.58f,.064f,length),tray,true);
   Cube("Luggage shelf grip",new Vector3(x,LuggageShelfY-.001f,z),new Vector3(.514f,.008f,length-.025f),rubber,false);
   Cube("Luggage shelf retaining edge",new Vector3(side*1.48f,LuggageShelfY+.045f,z),new Vector3(.039f,.097f,length),lip,true);
   int braces=Mathf.Max(2,Mathf.CeilToInt(length/2.5f));
   for(int i=0;i<braces;i++){
    float at=Mathf.Lerp(a+.055f,b-.055f,i/(float)(braces-1));
    Cube("Luggage shelf bracket",new Vector3(side*1.91f,LuggageShelfY-.11f,at),new Vector3(.22f,.164f,.046f),lip,false);
   }
  }
  const int StrapSections=24;
  Material backpackWebbing;
  sealed class BagStrap
  {
   public Mesh mesh;
   public GameObject visual;
   public Vector3[] points=new Vector3[7],vertices=new Vector3[(StrapSections+1)*2],normals=new Vector3[(StrapSections+1)*2];
  }
  void BuildBackpackStraps(PassengerBag b)
  {
   b.stockStraps=Array.FindAll(b.root.GetComponentsInChildren<MeshRenderer>(true),m=>m.name.StartsWith("Padded shoulder strap",StringComparison.OrdinalIgnoreCase));
   if(!backpackWebbing)backpackWebbing=Mat(steel.shader,new Color(.16f,.19f,.17f));
   b.activeStraps=new BagStrap[2];
   for(int side=0;side<2;side++){
    var s=new BagStrap{mesh=new Mesh{name="Fitted backpack webbing"},visual=new GameObject("Fitted backpack shoulder strap")};
    s.mesh.MarkDynamic();s.visual.transform.SetParent(b.root,false);s.visual.AddComponent<MeshFilter>().sharedMesh=s.mesh;
    var m=s.visual.AddComponent<MeshRenderer>();m.sharedMaterial=backpackWebbing;m.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    s.mesh.vertices=s.vertices;
    var tri=new int[StrapSections*12];int v=0;
    for(int k=0;k<StrapSections;k++){
     int a=k*2,c=a+2;tri[v++]=a;tri[v++]=c;tri[v++]=a+1;tri[v++]=c;tri[v++]=c+1;tri[v++]=a+1;
     tri[v++]=a;tri[v++]=a+1;tri[v++]=c;tri[v++]=c;tri[v++]=a+1;tri[v++]=c+1;
    }
    s.mesh.triangles=tri;s.visual.SetActive(false);b.activeStraps[side]=s;
   }
  }
  static void SetBackpackStrapVisibility(PassengerBag b,bool fitted)
  {
   if(b.activeStraps==null)return;
   foreach(var stock in b.stockStraps)if(stock)stock.enabled=!fitted;
   foreach(var s in b.activeStraps)if(s.visual.activeSelf!=fitted)s.visual.SetActive(fitted);
  }
  static Vector3 StrapSpline(Vector3[] p,float at)
  {
   int i=Mathf.Min(p.Length-2,Mathf.FloorToInt(at));float t=at-i,t2=t*t,t3=t2*t;
   var a=p[Mathf.Max(0,i-1)];var b=p[i];var c=p[i+1];var d=p[Mathf.Min(p.Length-1,i+2)];
   return .5f*((2f*b)+(-a+c)*t+(2f*a-5f*b+4f*c-d)*t2+(-a+3f*b-3f*c+d)*t3);
  }
  void UpdateBackpackStraps(PassengerBag b,Transform walker,float worn)
  {
   if(b.activeStraps==null)return;SetBackpackStrapVisibility(b,true);
   for(int i=0;i<2;i++){
    var s=b.activeStraps[i];float f=i==0?-1f:1f;
    s.points[0]=new Vector3(f*.102f,.312f,-.107f);
    s.points[1]=Vector3.Lerp(new Vector3(f*.108f,.337f,-.152f),b.root.InverseTransformPoint(walker.TransformPoint(new Vector3(-f*.092f,1.151f,-.102f))),worn);
    s.points[2]=Vector3.Lerp(new Vector3(f*.115f,.277f,-.188f),b.root.InverseTransformPoint(walker.TransformPoint(new Vector3(-f*.091f,1.158f,.044f))),worn);
    s.points[3]=Vector3.Lerp(new Vector3(f*.121f,.200f,-.191f),b.root.InverseTransformPoint(walker.TransformPoint(new Vector3(-f*.105f,1.047f,.123f))),worn);
    s.points[4]=Vector3.Lerp(new Vector3(f*.126f,.130f,-.163f),b.root.InverseTransformPoint(walker.TransformPoint(new Vector3(-f*.117f,.920f,.126f))),worn);
    s.points[5]=Vector3.Lerp(new Vector3(f*.110f,.093f,-.130f),b.root.InverseTransformPoint(walker.TransformPoint(new Vector3(-f*.126f,.838f,.035f))),worn);
    s.points[6]=new Vector3(f*.102f,.057f,-.107f);
    for(int k=0;k<=StrapSections;k++){
     float t=6f*k/StrapSections;var center=StrapSpline(s.points,t);
     var tangent=(StrapSpline(s.points,Mathf.Min(6f,t+.035f))-StrapSpline(s.points,Mathf.Max(0f,t-.035f))).normalized;
     var across=Vector3.ProjectOnPlane(Vector3.right,tangent).normalized;
     if(across.sqrMagnitude<.1f)across=Vector3.ProjectOnPlane(Vector3.forward,tangent).normalized;
     var normal=Vector3.Cross(tangent,across);int at=k*2;
     s.vertices[at]=center-across*.0145f;s.vertices[at+1]=center+across*.0145f;s.normals[at]=s.normals[at+1]=normal;
    }
    s.mesh.vertices=s.vertices;s.mesh.normals=s.normals;s.mesh.RecalculateBounds();
   }
  }
  float PassengerLuggageStowSeconds(int i)=>passengerLuggage[i]!=null?LuggageStowTime:0f;
  void QueuePassengerLuggage(BoardingRider r)
  {
   if(passengerLuggage[r.index]!=null)return;
   int kind=r.index%3;var root=new GameObject((kind==0?"Roller suitcase":kind==1?"Nylon backpack":"Canvas holdall")+" / passenger "+(r.index+1)).transform;
   root.SetParent(transform,false);
   var model=passengerBagModels[kind];if(!model){Destroy(root.gameObject);return;}
   Instantiate(model,root,false);
   ApplyPassengerLuggageVariant(root,r.index,kind);
   foreach(var c in root.GetComponentsInChildren<Collider>())c.enabled=false;
   var children=root.GetComponentsInChildren<Transform>(true);
   var pull=Array.Find(children,x=>x.name=="Telescoping Pull Handle");
   float side=Mathf.Sign(r.seat.x),z=r.seat.z;
   int car=CurrentCar(z);
   if(car==0&&side<0&&Mathf.Abs(z-StationDoorZ)<StationDoorHalf+.32f)
    z=StationDoorZ+Mathf.Sign(z-StationDoorZ)*(StationDoorHalf+.37f);
   var item=new PassengerBag{root=root,kind=kind,home=new Vector3(side*1.76f,LuggageShelfY+.007f,z),
    homeYaw=Quaternion.Euler(0,side<0?90f:-90f,0),car=car,pull=pull,pullRest=pull?pull.localPosition:Vector3.zero,
    wheels=Array.FindAll(children,x=>x.name.StartsWith("Wheel Tread")||x.name.StartsWith("Wheel Hub")),
    pullGrip=Array.Find(children,x=>x.name.StartsWith("Pull Grip Point")),rackGrip=Array.Find(children,x=>x.name.StartsWith("Rack Grip Point")),mode=BagMode.Waiting};
   if(kind==1)BuildBackpackStraps(item);
   root.gameObject.SetActive(false);passengerLuggage[r.index]=item;
  }
  void SetLuggageHandle(PassengerBag b,float extend)
  {
   if(!b.pull)return;
   var basePosition=b.pull.parent.TransformPoint(b.pullRest);
   b.pull.position=basePosition-b.root.up*.21f*(1f-Mathf.Clamp01(extend));
  }
  void StorePassengerLuggage(int i)
  {
   var b=passengerLuggage[i];if(b==null)return;
   b.root.gameObject.SetActive(true);b.root.SetPositionAndRotation(b.home,b.homeYaw);
   SetLuggageHandle(b,0f);b.mode=BagMode.Racked;SetBackpackStrapVisibility(b,false);
  }
  void ReleasePassengerLuggage(int i)
  {
   var b=passengerLuggage[i];if(b?.activeStraps!=null)foreach(var strap in b.activeStraps)if(strap.mesh)Destroy(strap.mesh);
   if(b!=null&&b.root){b.root.gameObject.SetActive(false);Destroy(b.root.gameObject);}
   if(activePassengerBag==i){activePassengerBag=-1;ClearPassengerLuggageMarker();}passengerLuggage[i]=null;
  }
  void ResetPassengerLuggage()
  {
   activePassengerBag=-1;ClearPassengerLuggageMarker();
   for(int i=0;i<passengerLuggage.Length;i++)if(passengerLuggage[i]!=null)StorePassengerLuggage(i);
  }
  Vector3 LuggageGrip(PassengerBag b,bool pull)
  {
   var marker=pull?b.pullGrip:b.rackGrip;
   return marker&&Vector3.Distance(marker.position,b.root.position)>.18f?marker.position:
    b.root.TransformPoint(new Vector3(0,pull?.63f:b.kind==0?.426f:b.kind==1?.38f:.337f,pull?.094f:0f));
  }
  Quaternion LuggagePassengerFacing(Transform frame)
  {
   var dir=Vector3.ProjectOnPlane(frame.forward,Vector3.up);
   return dir.sqrMagnitude>.0001f?Quaternion.LookRotation(dir,Vector3.up):Quaternion.identity;
  }
  void PassengerCarryPose(BoardingRider r,PassengerBag b,out Vector3 at,out Quaternion q)
  {
   var frame=r.pose.frame;q=LuggagePassengerFacing(frame);
   if(b.kind==0){
    q=q*Quaternion.Euler(12f,0f,0f)*Quaternion.Euler(0,180f,0);
    at=frame.TransformPoint(new Vector3(.247f,0,-.262f));
    at.y=.006f+.038f-(q*Vector3.Scale(b.root.localScale,new Vector3(0,.038f,-.035f))).y;
   }else if(b.kind==1){q*=Quaternion.Euler(0,180f,0);at=frame.TransformPoint(new Vector3(0,.755f,-.228f));}
   else at=frame.TransformPoint(new Vector3(.255f,.455f,-.01f));
  }
  static float LuggageStowHop(float age)
  {
   float t=(age-.84f)/.58f;
   return t>0f&&t<1f?.38f*4f*t*(1f-t):0f;
  }
  static float LuggageStowLean(float age)=>BoardingEase((age-.84f)/.23f)*(1f-BoardingEase((age-1.14f)/.27f));
  static Vector3 LuggageHandShoulder(int arm,float lean=0f)=>new Vector3(arm==0?-.106f:.106f,1.075f+.014f*lean,-.016f+.210f*lean);
  void PosePassengerLuggageGrip(BoardingRider r,PassengerBag b,Vector3 grip,float trailing,int arm=1,float lean=0f)
  {
   var p=r.pose;float side=arm==0?-1f:1f;var local=p.frame.InverseTransformPoint(grip);
   var shoulder=LuggageHandShoulder(arm,lean);
   local=shoulder+Vector3.ClampMagnitude(local-shoulder,.56f);
   var pullingElbow=new Vector3(side*.249f,.855f,.068f);
   var workingElbow=Vector3.Lerp(shoulder,local,.53f)+new Vector3(side*.041f,-.035f,-.068f);
   var elbow=Vector3.Lerp(workingElbow,pullingElbow,trailing);
   var wrist=local+Vector3.ClampMagnitude(elbow-local,.037f);
   FitPearlArm(p.curved[arm],shoulder,elbow,wrist,.043f,.025f);
   p.hands[arm].localPosition=local;
   var handleAxis=p.frame.InverseTransformDirection(b.root.right);
   p.hands[arm].localRotation=Quaternion.FromToRotation(Vector3.up,handleAxis);
  }
  void TickPassengerLuggageInbound(BoardingRider r,float seatAge,float dt)
  {
   var b=passengerLuggage[r.index];if(b==null)return;
   PassengerCarryPose(r,b,out var carried,out var carryYaw);
   if(!b.root.gameObject.activeSelf)b.root.gameObject.SetActive(true);
   float lift=BoardingEase((seatAge-.40f)/1.14f);
   float regrip=BoardingEase((seatAge-.34f)/.44f);
   if(lift>=1f){StorePassengerLuggage(r.index);return;}
   var p=r.pose;
   float lean=LuggageStowLean(seatAge);
   var lip=new Vector3(Mathf.Sign(b.home.x)*1.46f,b.home.y+.062f,b.home.z);
   Vector3 at=lift<.72f?Vector3.Lerp(carried,lip,BoardingEase(lift/.72f)):
    Vector3.Lerp(lip,b.home,BoardingEase((lift-.72f)/.28f));
   if(b.kind==1&&lift>0f&&lift<.72f)
    at+=p.frame.right*(.24f*Mathf.Sin(Mathf.PI*lift/.72f));
   var q=Quaternion.Slerp(carryYaw,b.homeYaw,BoardingEase(lift/.72f));
   b.root.SetPositionAndRotation(at,q);SetLuggageHandle(b,1f-regrip);
   UpdateBackpackStraps(b,p.frame,1f-BoardingEase((seatAge-.35f)/.72f));
   if(seatAge<.32f&&b.kind==0)foreach(var wheel in b.wheels)wheel.RotateAround(wheel.position,q*Vector3.right,-dt*950f);
   if(b.kind==1&&regrip<.01f)return;
   float twoHands=BoardingEase((lift-.065f)/.235f);
   float release=BoardingEase((lift-.72f)/.24f);
   float side=Vector3.Dot(b.root.right,p.frame.right)<0f?-1f:1f;
   float near=Vector3.Dot(b.root.forward,-p.frame.forward)<0f?-1f:1f;
   var underRight=b.root.TransformPoint(new Vector3(side*.095f,.060f,near*.080f));
   var underLeft=b.root.TransformPoint(new Vector3(-side*.095f,.060f,near*.080f));
   var handle=b.kind==0?Vector3.Lerp(LuggageGrip(b,true),LuggageGrip(b,false),regrip):LuggageGrip(b,false);
   var rightGrip=Vector3.Lerp(handle,underRight,twoHands);
   // Limit the load to the reachable envelope; while carrying, the palms follow its contact points.
   var correction=Vector3.zero;
   for(int k=0;k<3;k++){
    var s=p.frame.TransformPoint(LuggageHandShoulder(1,lean));
    var offset=rightGrip+correction-s;correction+=Vector3.ClampMagnitude(offset,.551f)-offset;
    s=p.frame.TransformPoint(LuggageHandShoulder(0,lean));
    offset=underLeft+correction-s;correction+=(Vector3.ClampMagnitude(offset,.551f)-offset)*twoHands;
   }
   correction*=1f-release;
   b.root.position+=correction;rightGrip+=correction;underLeft+=correction;
   if(b.kind==1&&regrip<.85f)
    rightGrip=Vector3.Lerp(p.frame.TransformPoint(new Vector3(.14f,1.14f,-.125f)),rightGrip,BoardingEase(regrip/.85f));
   var idleR=p.frame.TransformPoint(new Vector3(.15f,.70f,.01f));
   var idleL=p.frame.TransformPoint(new Vector3(-.14f,.72f,.06f));
   PosePassengerLuggageGrip(r,b,Vector3.Lerp(rightGrip,idleR,release),b.kind==0?1f-regrip:0f,lean:lean);
   if(twoHands>.01f)PosePassengerLuggageGrip(r,b,Vector3.Lerp(idleL,underLeft,twoHands*(1f-release)),0f,0,lean);
  }
  void TickPassengerLuggageOutbound(BoardingRider r,float age,float dt,float lean)
  {
   var b=passengerLuggage[r.index];if(b==null||age<1.30f)return;
   var p=r.pose;
   PassengerCarryPose(r,b,out var at,out var yaw);
   float pull=BoardingEase((age-1.40f)/.31f);
   float lower=BoardingEase((age-1.68f)/.42f);
   float carry=BoardingEase((age-2.03f)/.54f);
   float reach=BoardingEase((age-1.30f)/.21f);
   var edge=new Vector3(Mathf.Sign(b.home.x)*1.33f,b.home.y+.095f,b.home.z);
   var chest=p.frame.TransformPoint(new Vector3(0f,.77f,.29f));
   var handoff=Vector3.Lerp(Vector3.Lerp(b.home,edge,pull),chest,lower);
   b.root.SetPositionAndRotation(Vector3.Lerp(handoff,at,carry),
     Quaternion.Slerp(Quaternion.Slerp(b.homeYaw,LuggagePassengerFacing(p.frame),lower),yaw,carry));
   SetLuggageHandle(b,carry);
   UpdateBackpackStraps(b,p.frame,BoardingEase((carry-.63f)/.37f));
   if(b.kind==0&&age>=2.57f)foreach(var wheel in b.wheels)wheel.RotateAround(wheel.position,yaw*Vector3.right,-dt*950f);
   if(b.kind==1&&carry>=.999f)return;
   var grip=b.root.TransformPoint(new Vector3(.10f,.075f,.02f));
   var support=b.root.TransformPoint(new Vector3(-.10f,.075f,.02f));
   if(Vector3.Dot(b.root.right,p.frame.right)<0f){var swap=grip;grip=support;support=swap;}
   var idleR=p.frame.TransformPoint(new Vector3(.15f,.70f,.01f));
   var idleL=p.frame.TransformPoint(new Vector3(-.14f,.72f,.06f));
   var carryGrip=LuggageGrip(b,b.kind==0);
   PosePassengerLuggageGrip(r,b,Vector3.Lerp(idleR,Vector3.Lerp(grip,carryGrip,carry),reach),b.kind==0?carry:0f,lean:lean);
   if(carry<.999f)PosePassengerLuggageGrip(r,b,Vector3.Lerp(idleL,support,reach*(1f-carry)),0f,0,lean);
  }
  bool PassengerLuggageAvailable()
  {
   if(!FaultUnlocked(LuggageFaultTimer)||activePassengerBag>=0||stationBoarding)return false;
   foreach(var bag in passengerLuggage)if(bag!=null&&bag.mode==BagMode.Racked)return true;
   return false;
  }
  void TriggerLuggageFault()
  {
   if(!PassengerLuggageAvailable())return;
   int i=-1,count=0;
   for(int n=0;n<passengerLuggage.Length;n++)if(passengerLuggage[n]!=null&&passengerLuggage[n].mode==BagMode.Racked&&UnityEngine.Random.Range(0,++count)==0)i=n;
   if(i<0)return;
   var b=passengerLuggage[i];activePassengerBag=i;b.dropAge=0f;b.mode=BagMode.Falling;
   b.land=new Vector3(Mathf.Sign(b.home.x)*.69f,.024f,Mathf.Clamp(b.home.z+UnityEngine.Random.Range(-.51f,.51f),b.car*14f-6.2f,b.car*14f+6.2f));
   ShowPassengerLuggageMarker(b);
   ExtraNotice("CAR "+(b.car+1).ToString("00")+" / Luggage knocked off its rack.",false);
  }
  int PassengerLuggageFaultCount()=>activePassengerBag>=0?1:0;
  bool PlayerHasLuggageInHands(){if(activePassengerBag<0)return false;var b=passengerLuggage[activePassengerBag];return b!=null&&(b.mode==BagMode.PickupGlide||b.mode==BagMode.Carried||b.mode==BagMode.ReturnGlide);}
  void TickPassengerLuggage(float dt)
  {
   if(activePassengerBag<0||!eyes)return;var b=passengerLuggage[activePassengerBag];if(b==null){activePassengerBag=-1;ClearPassengerLuggageMarker();return;}
   if(b.mode==BagMode.Falling){
    b.dropAge+=dt;float d=Mathf.Clamp01(b.dropAge/.68f), bounce=Mathf.InverseLerp(.68f,.95f,b.dropAge);
    var at=Vector3.Lerp(b.home,b.land,d);
    at.y=Mathf.Lerp(b.home.y,b.land.y,d*d)+Mathf.Sin(bounce*Mathf.PI)*.17f;
    b.root.SetPositionAndRotation(at,b.homeYaw*Quaternion.Euler(0,46f*d,0));
    if(b.dropAge>=.95f){b.mode=BagMode.Floor;b.root.position=b.land;if(luggageMarker==null)ShowPassengerLuggageMarker(b);if(railSfx&&railAccents!=null&&railAccents.Length>0)FireRailAccent(2,false);}
   }else if(b.mode==BagMode.PickupGlide||b.mode==BagMode.ReturnGlide){
    bool returning=b.mode==BagMode.ReturnGlide;b.glideAge+=dt;
    float t=Mathf.Clamp01(b.glideAge/(returning?.34f:.28f));float u=BoardingEase(t);
    var goal=returning?b.home:eyes.transform.TransformPoint(new Vector3(.43f,-.69f,.74f));
    var facing=returning?b.homeYaw:Quaternion.Euler(0,eyes.transform.eulerAngles.y,0);
    var at=Vector3.Lerp(b.glideFrom,goal,u)+Vector3.up*(Mathf.Sin(Mathf.PI*u)*(returning?.10f:.045f));
    b.root.SetPositionAndRotation(at,Quaternion.Slerp(b.glideFromRotation,facing,u));
    if(t>=1f){
     if(!returning)b.mode=BagMode.Carried;
     else{ClearPassengerLuggageMarker();StorePassengerLuggage(activePassengerBag);activePassengerBag=-1;RestartFaultTimer(LuggageFaultTimer);ExtraNotice("LUGGAGE / Safely back on the shelf.",true);}
    }
   }else if(b.mode==BagMode.Carried){
    b.root.SetPositionAndRotation(eyes.transform.TransformPoint(new Vector3(.43f,-.69f,.74f)),Quaternion.Euler(0,eyes.transform.eulerAngles.y,0));
   }
  }
  Vector3 LuggageInteractionPoint(PassengerBag b)
  { return b.mode==BagMode.Carried?b.home+Vector3.up*.03f:b.root.position+Vector3.up*.19f; }
  bool TryPassengerLuggageInteraction()
  {
   if(activePassengerBag<0||seatStage==SeatRepairStage.Carrying||seatStage==SeatRepairStage.Docking||!eyes)return false;
   var b=passengerLuggage[activePassengerBag];if(b==null)return false;
   if(b.mode==BagMode.PickupGlide||b.mode==BagMode.ReturnGlide)return true;
   if(b.mode!=BagMode.Floor&&b.mode!=BagMode.Carried)return false;
   if(!ExtraAim(LuggageInteractionPoint(b),2.65f,.76f))return false;
   b.glideFrom=b.root.position;b.glideFromRotation=b.root.rotation;b.glideAge=0f;
   if(b.mode==BagMode.Floor){b.mode=BagMode.PickupGlide;ClearPassengerLuggageMarker();ExtraNotice("LUGGAGE / Return it to its original shelf.",true);}
   else b.mode=BagMode.ReturnGlide;
   return true;
  }
  void DrawPassengerLuggageHud(float sw,float sh)
  {
   if(paused||activePassengerBag<0||!eyes)return;var b=passengerLuggage[activePassengerBag];if(b==null)return;
   bool moving=b.mode==BagMode.PickupGlide||b.mode==BagMode.ReturnGlide;
   bool carried=b.mode==BagMode.Carried||moving;
   var note=new Rect(sw>=640f?sw-266f:18f,96f,248f,32f);
   HudPanel(note,HudAmber);
   GUI.Label(new Rect(note.x+11f,note.y+6f,note.width-15f,20f),"CAR "+(b.car+1).ToString("00")+(carried?" / LUGGAGE RACK":" / FALLEN LUGGAGE"),footer);
   if(moving||(b.mode!=BagMode.Floor&&!carried)||!ExtraAim(LuggageInteractionPoint(b),2.65f,.76f))return;
   float x=(sw-250f)*.5f,y=sh*.75f;
   HudPanel(new Rect(x,y,250f,45f),HudAmber);
   GUI.Label(new Rect(x+12f,y+4f,235f,20f),PlayerKeyLabel(KeyCode.E)+" OR CLICK",footer);
   GUI.Label(new Rect(x+12f,y+20f,235f,22f),carried?"RETURN TO LUGGAGE RACK":"PICK UP LUGGAGE",info);
  }
 }
}
