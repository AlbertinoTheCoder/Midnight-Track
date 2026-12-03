using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  static readonly Color[] CarLinerTints={
   new Color(.25f,.34f,.34f), new Color(.35f,.32f,.29f), new Color(.27f,.32f,.41f)
  };
  static readonly Color[] CarFloorThreads={
   new Color(.095f,.27f,.25f),new Color(.25f,.16f,.19f),new Color(.13f,.19f,.32f)
  };
  Material InteriorFinish(string label,Color shade,float smooth,float metal=0f)
  {
   var m=Mat(steel.shader,shade);m.name=label;
   if(m.HasProperty("_Smoothness"))m.SetFloat("_Smoothness",smooth);
   if(m.HasProperty("_Metallic"))m.SetFloat("_Metallic",metal);
   return m;
  }
  void BuildCarriageFinish(int id)
  {
   float z=id*14f;
   var top=InteriorFinish("Bone china enamel / Car "+(id+1),Color.Lerp(new Color(.54f,.56f,.54f),CarLinerTints[id],.18f),.39f);
   var panel=InteriorFinish("Textured mica wall liner / Car "+(id+1),CarLinerTints[id],.26f);
   var edge=InteriorFinish("Dark powder coat / Car "+(id+1),new Color(.091f,.123f,.144f),.35f,.14f);
   var brass=InteriorFinish("Brushed brass carriage trim",new Color(.53f,.38f,.24f),.48f,.44f);
   var pinstripe=InteriorFinish("Enamel carriage accent",Color.Lerp(CarColors[id],new Color(.12f,.15f,.17f),.48f),.37f);
   var kit=transform.Find("Car "+(id+1)+" Blender interior");
   if(kit)foreach(var m in kit.GetComponentsInChildren<MeshRenderer>()){
    if(m.name.StartsWith("Window sill"))m.sharedMaterial=brass;
    else if(m.name.StartsWith("Window top lip"))m.sharedMaterial=top;
    else if(m.name.StartsWith("Window upright"))m.sharedMaterial=edge;
    else if(m.name.StartsWith("Door frame jamb")||m.name.StartsWith("Vestibule header"))m.sharedMaterial=edge;
   }
   for(int side=-1;side<=1;side+=2){
    if(id==0&&side<0){
     BuildCarriageLinerSpan(side,z-6.49f,StationDoorZ-StationDoorHalf-.16f,panel,top,edge,brass,pinstripe);
     BuildCarriageLinerSpan(side,StationDoorZ+StationDoorHalf+.16f,z+6.49f,panel,top,edge,brass,pinstripe);
    }else BuildCarriageLinerSpan(side,z-6.49f,z+6.49f,panel,top,edge,brass,pinstripe);
    float signZ=z+(id==0&&side<0?1.8f:.9f);
    PaintSign(new Vector3(side*1.976f,2.412f,signZ),Quaternion.LookRotation(Vector3.right*side,Vector3.up),
     "NIGHT SERVICE 0"+(id+1),.82f,.12f,pinstripe);
   }
   BuildCarriageRunner(id,z);
   // Plain toe-kick brass at the walk-through rim, not a new barrier or extra light source.
   for(int side=-1;side<=1;side+=2){
    float end=z+(side<0?-6.65f:6.65f);
    Cube("Brass vestibule reveal L",new Vector3(-.821f,.38f,end),new Vector3(.026f,.62f,.026f),brass,false);
    Cube("Brass vestibule reveal R",new Vector3(.821f,.38f,end),new Vector3(.026f,.62f,.026f),brass,false);
   }
  }
  void BuildCarriageLinerSpan(int side,float a,float b,Material panel,Material top,Material edge,Material brass,Material pinstripe)
  {
   float len=b-a; if(len<.1f)return;float z=(a+b)*.5f;
   Cube("Brushed skirting",new Vector3(side*2.013f,.115f,z),new Vector3(.023f,.082f,len),edge,false);
   Cube("Inset knee wall liner",new Vector3(side*2.030f,.464f,z),new Vector3(.018f,.57f,len),panel,false);
   Cube("Interior belt brass bead",new Vector3(side*2.005f,.906f,z),new Vector3(.016f,.020f,len),brass,false);
   Cube("Color-coded enamel belt",new Vector3(side*2.018f,.931f,z),new Vector3(.025f,.034f,len),pinstripe,false);
   Cube("Soft enamel ceiling fillet",new Vector3(side*2.017f,2.444f,z),new Vector3(.045f,.45f,len),top,false);
   Cube("Upper brass inlay",new Vector3(side*1.989f,2.255f,z),new Vector3(.014f,.017f,len),brass,false);
   for(float p=a+1.56f;p<b-.18f;p+=1.56f){
    Cube("Liner panel joint",new Vector3(side*2.016f,.457f,p),new Vector3(.006f,.55f,.009f),edge,false);
    Cube("Ceiling fillet seam",new Vector3(side*1.993f,2.442f,p),new Vector3(.006f,.405f,.009f),edge,false);
   }
  }
  void BuildCarriageRunner(int id,float center)
  {
   const int w=128,h=64;var tex=new Texture2D(w,h,TextureFormat.RGBA32,true);
   tex.name="Woven aisle pattern Car "+(id+1);tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.anisoLevel=6;
   var data=new Color32[w*h];var main=new Color(.18f,.22f,.254f);
   var seam=Color.Lerp(CarFloorThreads[id],new Color(.64f,.52f,.34f),.30f);
   var edge=new Color(.095f,.124f,.154f);
   for(int y=0;y<h;y++)for(int x=0;x<w;x++){
    int d=Mathf.Min(x,w-1-x);
    float grain=.91f+.08f*((x+y)&1)+.07f*Mathf.Sin(x*.83f+y*.79f);
    float ribs=(x+y*(x<w/2?1:-1)+128)%16<2?.11f:0f;
    Color c=d<3?edge:d<5?seam:Color.Lerp(main,CarFloorThreads[id],ribs+.105f);
    data[x+y*w]=new Color(c.r*grain,c.g*grain,c.b*grain,1f);
   }
   tex.SetPixels32(data);tex.Apply(true,true);
   var mat=InteriorFinish("Textile runner material",Color.white,.14f);
   if(mat.HasProperty("_BaseMap"))mat.SetTexture("_BaseMap",tex);else mat.mainTexture=tex;
   var plane=new GameObject("Tailored woven aisle runner / Car "+(id+1));plane.transform.SetParent(transform,false);
   plane.transform.localPosition=new Vector3(0,.021f,center);
   var mesh=new Mesh{name="Aisle runner crowned inlay"};const float z=6.47f;
   mesh.vertices=new[]{new Vector3(-.617f,0,-z),new Vector3(-.617f,0,z),new Vector3(.617f,0,z),new Vector3(.617f,0,-z)};
   mesh.uv=new[]{Vector2.zero,new Vector2(0,14),new Vector2(1,14),Vector2.right};
   mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();
   plane.AddComponent<MeshFilter>().sharedMesh=mesh;
   plane.AddComponent<MeshRenderer>().sharedMaterial=mat;
  }
 }
}
