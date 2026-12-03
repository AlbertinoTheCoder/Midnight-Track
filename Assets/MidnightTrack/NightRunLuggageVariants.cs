using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  static readonly Color32[] PassengerLuggageShells={
   new Color32(45,99,124,255), new Color32(186,106,52,255), new Color32(71,112,89,255),
   new Color32(140,67,84,255), new Color32(115,120,134,255),
   new Color32(96,126,69,255), new Color32(128,74,130,255), new Color32(63,125,133,255),
   new Color32(191,133,61,255), new Color32(61,82,133,255),
   new Color32(132,49,60,255), new Color32(49,121,112,255), new Color32(151,115,66,255),
   new Color32(93,82,134,255), new Color32(80,107,135,255)
  };
  static readonly Vector2[] PassengerLuggageProfiles={
   new Vector2(.92f,.92f), new Vector2(1.09f,.89f), new Vector2(.95f,1.10f),
   new Vector2(1.04f,1.05f), new Vector2(1.10f,.98f)
  };
  static readonly int LuggageBaseColorId=Shader.PropertyToID("_BaseColor");
  static readonly int LuggageLegacyColorId=Shader.PropertyToID("_Color");
  void ApplyPassengerLuggageVariant(Transform root,int rider,int kind)
  {
   int index=(rider/3+(shiftLevel-1)*2+kind*3)%5;
   var profile=PassengerLuggageProfiles[index];
   root.localScale=new Vector3(profile.x,1f,profile.y);
   Color shell=PassengerLuggageShells[kind*5+index];
   Color trim=Color.Lerp(shell,new Color(.12f,.10f,.13f),.54f);
   var props=new MaterialPropertyBlock();
   foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>()){
    var material=renderer.sharedMaterial;if(!material)continue;
    var name=material.name;
    bool main=name.StartsWith("Midnight blue polycarbonate")||name.StartsWith("Pine nylon")||name.StartsWith("Oxblood canvas");
    bool detail=name.StartsWith("Canvas binding")||name.StartsWith("Cognac webbing")||name.StartsWith("Suitcase copper trim");
    if(!main&&!detail)continue;
    var tint=main?shell:trim;
    if(renderer.name.StartsWith("Coloured face inset")||renderer.name.StartsWith("Gusseted front pouch"))
     tint=Color.Lerp(shell,new Color(.89f,.69f,.43f),index%2==0?.22f:.06f);
    props.Clear();renderer.GetPropertyBlock(props);
    props.SetColor(LuggageBaseColorId,tint);props.SetColor(LuggageLegacyColorId,tint);
    renderer.SetPropertyBlock(props);
   }
  }
 }
}
