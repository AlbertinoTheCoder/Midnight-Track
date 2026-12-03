using UnityEngine;
namespace MidnightTrack
{
 public sealed partial class NightRun
 {
  const float ScrewCheckSpeed=259f, ScrewCheckWidth=60f, ScrewCheckLead=.42f;
  float screwCheckAge,screwCheckStart;
  float ScrewCheckAngle=>Mathf.Max(0f,(screwCheckAge-ScrewCheckLead)*ScrewCheckSpeed);
  bool IsScrewCheckHit(float angle)=>angle>=screwCheckStart&&angle<=screwCheckStart+ScrewCheckWidth;
  void TickScrewCheck(float dt,Ray ray,bool press)
  {
   if(screwHeld>=0)
   {
    screwCheckAge+=dt;
    if((press||Press(KeyCode.Space))&&screwCheckAge>=ScrewCheckLead)
    {
     int i=screwHeld;
     if(IsScrewCheckHit(ScrewCheckAngle))
     {
      screwTurns[i]=1f;
      var screw=worldScrews[i];var p=screw.localPosition;p.z=.044f;screw.localPosition=p;
      screw.localRotation=Quaternion.Euler(0,0,100f);
      PopCabinScrew(i);
      jobFeedback=ScrewsLeft()==0?"COVER RELEASED":$"SCREW {i+1:00} RELEASED";
     }
     else jobFeedback="MISSED THE MARK  /  CLICK SCREW TO RETRY";
     screwHeld=-1;
    }
    else
    {
     if(ScrewCheckAngle>=360f){screwHeld=-1;jobFeedback="TIME EXPIRED  /  CLICK SCREW TO RETRY";}
    }
   }
   else if(press)
   {
    for(int i=0;i<CabinetPinCount;i++)
    {
     if(screwTurns[i]>=1f||!WorldHit(worldScrewHits[i],ray))continue;
     screwHeld=i;screwCheckAge=0f;screwCheckStart=UnityEngine.Random.Range(78f,249f);jobFeedback="";
     if(screwPanelAudio&&screwTurnCue)screwPanelAudio.PlayOneShot(screwTurnCue,.48f);
     break;
    }
   }
   if(screwHeld>=0)
   {
    worldDriver.gameObject.SetActive(true);
    worldDriver.localPosition=worldPanel.InverseTransformPoint(worldScrews[screwHeld].position)+Vector3.forward*.039f;
    worldDriver.localRotation=Quaternion.Euler(0,0,-36f);
   }
   else if(WorldPoint(ray,worldDoor,.052f,out Vector3 cursor))
   {
    worldDriver.gameObject.SetActive(true);
    worldDriver.localPosition=worldPanel.InverseTransformPoint(worldDoor.TransformPoint(cursor));
    worldDriver.localRotation=Quaternion.Euler(0,0,-36f);
   }
   else worldDriver.gameObject.SetActive(false);
  }
  static Vector2 ScrewRingPoint(Vector2 center,float radius,float degrees)
  {
   float radians=degrees*Mathf.Deg2Rad;
   return center+radius*new Vector2(Mathf.Sin(radians),-Mathf.Cos(radians));
  }
  GUIStyle screwTitleStyle,screwActionStyle,screwHintStyle;
  static GUIStyle ScrewLabel(GUIStyle basis,int size)
  {
   var style=new GUIStyle(basis){alignment=TextAnchor.MiddleCenter,fontSize=size,fontStyle=FontStyle.Bold};
   style.normal.textColor=Color.white;return style;
  }
  void ScrewDot(Vector2 p,float radius,Color color)
  {
   int steps=Mathf.CeilToInt(radius);
   for(int i=-steps;i<=steps;i++){
    float half=Mathf.Sqrt(Mathf.Max(0f,radius*radius-i*i));
    if(half>0f)Draw(new Rect(p.x-half,p.y+i-.5f,half*2f,1.08f),color);
   }
  }
  void DrawScrewCheck(float sw,float sh)
  {
   if(Event.current.type!=EventType.Repaint)return;
   screwTitleStyle??=ScrewLabel(task,17);
   screwActionStyle??=ScrewLabel(task,18);
   screwHintStyle??=ScrewLabel(footer,13);
   float radius=Mathf.Clamp(sh*.135f,45f,77f), half=radius+33f;
   float x=Mathf.Clamp(sw*.5f+Mathf.Min(sw*.28f,270f),half+12f,sw-half-12f),y=sh*.48f;
   var center=new Vector2(x,y);
   float angle=ScrewCheckAngle;
   bool ready=screwCheckAge>=ScrewCheckLead, within=ready&&IsScrewCheckHit(angle);
   var border=within?HudMint:HudAmber;
   HudPanel(new Rect(x-half,y-radius-47f,half*2f,radius*2f+91f),border);
   Draw(new Rect(x-half+4f,y-radius-46f,half*2f-5f,radius*2f+89f),new Color(.025f,.047f,.060f,1f));
   GUI.Label(new Rect(x-half,y-radius-43f,half*2f,25f),$"SCREW {screwHeld+1:00} / 04",screwTitleStyle);
   for(int i=0;i<120;i++){
    float a=i*3f;var p=ScrewRingPoint(center,radius,a);
    Draw(new Rect(p.x-2.5f,p.y-2.5f,5f,5f),new Color(.65f,.75f,.79f,1f));
   }
   for(float a=screwCheckStart;a<=screwCheckStart+ScrewCheckWidth+.01f;a+=2f){
    var p=ScrewRingPoint(center,radius,a);
    Draw(new Rect(p.x-5.5f,p.y-5.5f,11f,11f),new Color(.19f,1f,.57f,1f));
   }
   ScrewDot(ScrewRingPoint(center,radius,screwCheckStart),4f,Color.white);
   ScrewDot(ScrewRingPoint(center,radius,screwCheckStart+ScrewCheckWidth),4f,Color.white);
   for(float r=radius-23f;r<radius;r+=2f){
    var p=ScrewRingPoint(center,r,angle);
    Draw(new Rect(p.x-2f,p.y-2f,4f,4f),Color.white);
   }
   var dot=ScrewRingPoint(center,radius,angle);
   ScrewDot(dot,9f,new Color(.035f,.055f,.065f));
   ScrewDot(dot,6.6f,within?Color.white:HudAmber);
   GUI.Label(new Rect(x-half,y-12f,half*2f,25f),within?"NOW!":ready?"TIME IT":"READY",screwActionStyle);
   GUI.Label(new Rect(x-half,y+radius+14f,half*2f,22f),$"CLICK OR {PlayerKeyLabel(KeyCode.Space)} IN GREEN",screwHintStyle);
  }
 }
}
