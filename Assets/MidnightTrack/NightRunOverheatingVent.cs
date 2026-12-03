using UnityEngine;

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        enum VentState { Normal, Blocked, Cooling }
        VentState ventState;
        Transform ventPanel, ventFan, ventObstruction, ventFog;
        FaultWorldCue ventMarker;
        TextMesh ventReadout;
        Material ventFogMaterial;
        AudioSource ventRattle;
        AudioClip ventRattleClip;
        Texture2D ventFogTexture;
        MeshRenderer[] ventMeter;
        Vector3 ventInteractionPoint;
        float ventHeat, ventFanAngle;
        bool ventAwaitRelease;
        bool OverheatingVentFault => ventState != VentState.Normal;

        void BuildOverheatingVent()
        {
            if (ventPanel) return;
            EnsureWorldMaterials();
            ventPanel = WorldAnchor(transform,"Car 02 ventilation service unit",new Vector3(-2.01f,1.35f,17.46f));
            ventPanel.rotation=Quaternion.LookRotation(Vector3.right,Vector3.up);
            WorldSolid(ventPanel,"Vent cabinet",new Vector3(0,0,.052f),new Vector3(.56f,.59f,.104f),worldBody);
            WorldSolid(ventPanel,"Vent inset",new Vector3(0,.035f,.111f),new Vector3(.428f,.330f,.028f),worldDark);
            WorldLabel(ventPanel,"CAR 02 / VENT CONTROL",new Vector3(0,.234f,.124f),.027f);
            ventReadout=WorldLabel(ventPanel,"",new Vector3(0,-.153f,.123f),.029f);
            var fanRim=WorldRound(ventPanel,"Fan intake rim",new Vector3(0,.038f,.133f),.304f,.033f,.304f,worldMetal);
            fanRim.localRotation=Quaternion.Euler(90f,0f,0f);
            var fanWell=WorldRound(ventPanel,"Dark fan intake",new Vector3(0,.038f,.155f),.263f,.018f,.263f,worldDark);
            fanWell.localRotation=Quaternion.Euler(90f,0f,0f);
            ventFan=WorldAnchor(ventPanel,"Spinning vent rotor",new Vector3(0,.038f,.177f));
            var hub=WorldRound(ventFan,"Rotor hub",Vector3.zero,.071f,.021f,.071f,worldMetal);
            hub.localRotation=Quaternion.Euler(90f,0f,0f);
            for (int n=0;n<6;n++) {
                float angle=n*60f;
                var blade=WorldAnchor(ventFan,"Metal rotor blade",Vector3.zero);
                blade.localRotation=Quaternion.Euler(0,0,angle);
                WorldSolid(blade,"Pitched fan vane",new Vector3(.022f,.081f,0),new Vector3(.049f,.103f,.012f),worldMetal).localRotation=Quaternion.Euler(0,0,-18f);
            }
            for (int n=-2;n<=2;n++) {
                float y=n*.049f;
                float width=2f*Mathf.Sqrt(.125f*.125f-y*y);
                WorldSolid(ventPanel,"Steel safety grille",new Vector3(0,.038f+y,.199f),new Vector3(width,.015f,.012f),worldBody);
            }
            ventObstruction=WorldAnchor(ventPanel,"Rag caught in intake",new Vector3(.029f,.048f,.211f));
            var rag=Mat(steel.shader,new Color(.59f,.27f,.10f));
            for(int n=0;n<4;n++){
                var fold=SkinPart(ventObstruction,"Pinched cloth fold",PrimitiveType.Sphere,rag);
                fold.localPosition=new Vector3(n*.026f-.047f,(n%2==0?-.022f:.017f),.005f*n);
                fold.localScale=new Vector3(.095f,.089f,.024f);
                fold.localRotation=Quaternion.Euler(0,0,31f-n*23f);
            }
            ventMeter=new MeshRenderer[8];
            for(int i=0;i<ventMeter.Length;i++)ventMeter[i]=WorldSolid(ventPanel,"Thermal LED bar "+(i+1),new Vector3(-.15f+i*.042f,-.215f,.126f),new Vector3(.031f,.024f,.013f),worldDark).GetComponent<MeshRenderer>();
            ventInteractionPoint=ventPanel.TransformPoint(new Vector3(0,.026f,.20f));

            var sound=WorldAnchor(ventPanel,"Faulty fan rattle source",new Vector3(0,.04f,.22f));
            ventRattle=sound.gameObject.AddComponent<AudioSource>();ventRattle.playOnAwake=false;ventRattle.loop=true;
            ventRattle.spatialBlend=1f;ventRattle.minDistance=.55f;ventRattle.maxDistance=5.8f;
            ventRattle.rolloffMode=AudioRolloffMode.Linear;ventRattle.volume=.23f;
            ventRattleClip=MakeVentRattle();ventRattle.clip=ventRattleClip;
            BuildVentWindowFog();
            ventMarker=BuildFaultWorldCue(ventPanel,"Vent service fault beacon",new Vector3(0,0,.116f),new Vector3(.56f,.59f,.104f),true);
            ResetOverheatingVent();
        }

        void BuildVentWindowFog()
        {
            var shader=Shader.Find("Sprites/Default");
            if(!shader)return;
            ventFogMaterial=new Material(shader){name="Vent window condensation"};
            const int w=96,h=64;ventFogTexture=new Texture2D(w,h,TextureFormat.RGBA32,false);
            ventFogTexture.name="Procedural condensation";ventFogTexture.wrapMode=TextureWrapMode.Clamp;
            var pixels=new Color32[w*h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                float u=x/(float)(w-1),v=y/(float)(h-1);
                float flecks=Mathf.PerlinNoise(u*29f+.3f,v*15f+13.8f);
                float clouds=Mathf.PerlinNoise(u*4f+3.9f,v*5f+6f);
                float drips=Mathf.Pow(Mathf.PerlinNoise(u*61f+2.6f,v*2.7f+1),5f);
                float edge=Mathf.SmoothStep(0f,1f,Mathf.Clamp01(Mathf.Min(Mathf.Min(u,1f-u),Mathf.Min(v,1f-v))*13f));
                pixels[y*w+x]=new Color32(181,205,214,(byte)Mathf.RoundToInt(255f*Mathf.Clamp01((.27f+.44f*clouds+.15f*flecks+.16f*drips)*edge)));
            }
            ventFogTexture.SetPixels32(pixels);ventFogTexture.Apply(false,true);ventFogMaterial.mainTexture=ventFogTexture;
            ventFog=WorldAnchor(transform,"Condensation in overheated Car 02",Vector3.zero);
            float[] z={-6.02f,-3.75f,-1.25f,1.25f,3.75f,6.02f};
            for(int side=-1;side<=1;side+=2)for(int i=0;i<z.Length;i++){
                Collider ignore;
                var layer=WorldPart(ventFog,"Fogged carriage window",new Vector3(side*2.094f,1.60f,14f+z[i]),new Vector3(i==0||i==5?1.62f:2.28f,1.24f,1f),ventFogMaterial,out ignore,PrimitiveType.Quad);
                layer.localRotation=Quaternion.Euler(0,side*90f,0);
                var r=layer.GetComponent<MeshRenderer>();r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
            }
        }

        static AudioClip MakeVentRattle()
        {
            const int rate=24000,count=24000;
            var data=new float[count];var r=new System.Random(18431);
            for(int i=0;i<count;i++){
                float t=i/(float)rate;
                float hit=Mathf.Exp(-Mathf.Repeat(t*17f,1f)*9f);
                float n=(float)(r.NextDouble()*2-1);
                float start=Mathf.Clamp01(t/.005f)*Mathf.Clamp01((1f-t)/.005f);
                data[i]=start*(Mathf.Sin(t*2f*Mathf.PI*98f)*.19f+hit*(Mathf.Sin(t*2f*Mathf.PI*903f)*.31f+n*.26f));
            }
            var clip=AudioClip.Create("Vent bearing rattle",count,1,rate,false);clip.SetData(data,0);return clip;
        }

        void ResetOverheatingVent()
        {
            ventState=VentState.Normal;ventHeat=0f;ventAwaitRelease=false;ventFanAngle=0f;
            if(ventObstruction)ventObstruction.gameObject.SetActive(false);
            if(ventRattle)ventRattle.Stop();
            if(ventFog)ventFog.gameObject.SetActive(false);
            ventMarker?.SetVisible(false,false);
            UpdateOverheatingVentGauge();
        }

        void TriggerOverheatingVent()
        {
            if(OverheatingVentFault||!ventPanel)return;
            ventState=VentState.Blocked;ventHeat=.78f;ventAwaitRelease=false;
            if(ventObstruction)ventObstruction.gameObject.SetActive(true);
            if(ventFog)ventFog.gameObject.SetActive(true);
            ventMarker?.SetVisible(true,CanReachOverheatingVent());
            if(ventRattle){ventRattle.pitch=1f;ventRattle.Play();SetOverheatingVentPaused(paused||ghostPanelActive);}
            UpdateOverheatingVentGauge();
            ExtraNotice("CAR 02 / Vent overheating. A blockage is stopping the fan.",false);
        }

        void SetOverheatingVentPaused(bool value)
        {
            if(!ventRattle||ventState!=VentState.Blocked)return;
            if(value)ventRattle.Pause();else ventRattle.UnPause();
        }

        bool CanReachOverheatingVent() => OverheatingVentFault&&!paused&&!ghostPanelActive&&eyes&&panelJob<0&&ExtraAim(ventInteractionPoint,2.25f,.76f);

        bool TryOverheatingVentStart()
        {
            if(!CanReachOverheatingVent())return false;
            if(ventState==VentState.Blocked){
                ventState=VentState.Cooling;ventAwaitRelease=true;
                if(ventObstruction)ventObstruction.gameObject.SetActive(false);
                if(ventRattle)ventRattle.Stop();
                message="CAR 02 / Blockage cleared. Release "+PlayerKeyLabel(KeyCode.E)+", then hold it to cool.";messageFor=3.4f;
            }
            return true;
        }

        void TickOverheatingVent(float dt)
        {
            if(!ventPanel)return;
            bool blocked=ventState==VentState.Blocked;
            float rotation=blocked?82f+45f*Mathf.Sin(elapsed*19f):ventState==VentState.Cooling?680f:470f;
            ventFanAngle=Mathf.Repeat(ventFanAngle+dt*rotation,360f);
            ventFan.localRotation=Quaternion.Euler(0f,0f,ventFanAngle);
            if(!OverheatingVentFault)return;
            bool reach=CanReachOverheatingVent();
            ventMarker?.SetVisible(OverheatingVentFault,reach);
            bool held=Held(KeyCode.E);
            if(!held)ventAwaitRelease=false;
            if(blocked)ventHeat=Mathf.Min(1f,ventHeat+dt*.036f);
            else if(reach&&held&&!ventAwaitRelease){
                ventHeat=Mathf.Max(0f,ventHeat-dt*.30f);
                if(ventHeat<=0f){
                    ResetOverheatingVent();
                    RestartFaultTimer(VentFaultTimer);
                    ExtraNotice("CAR 02 / Ventilation restored. Windows clearing.",true);
                    return;
                }
            }
            if(ventFogMaterial)ventFogMaterial.color=new Color(.97f,.99f,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.88f,ventHeat)));
            UpdateOverheatingVentGauge();
        }

        void UpdateOverheatingVentGauge()
        {
            if(!ventReadout||ventMeter==null)return;
            var tint=ventState==VentState.Blocked?new Color(1f,.40f,.25f):ventState==VentState.Cooling?new Color(1f,.77f,.41f):new Color(.47f,1f,.76f);
            int c=Mathf.RoundToInt(Mathf.Lerp(24f,86f,ventHeat));
            ventReadout.text=ventState==VentState.Normal?"24 C   /   ONLINE":c+" C   /   "+(ventState==VentState.Blocked?"BLOCKED":"COOLING");
            ventReadout.color=tint;
            int active=Mathf.Max(1,Mathf.CeilToInt(ventHeat*ventMeter.Length));
            for(int i=0;i<ventMeter.Length;i++){
                var target=i>=active?worldDark:ventState==VentState.Blocked?red:ventState==VentState.Cooling?worldAmber:worldMint;
                if(ventMeter[i].sharedMaterial!=target)ventMeter[i].sharedMaterial=target;
            }
        }

        void DrawOverheatingVentHud(float sw,float sh)
        {
            if(!CanReachOverheatingVent())return;
            float w=Mathf.Min(sw-30,340);var r=new Rect((sw-w)*.5f,sh*.75f,w,61f);
            HudPanel(r,ventState==VentState.Blocked?HudRed:HudAmber);
            var interact=PlayerKeyLabel(KeyCode.E);
            var prompt=ventState==VentState.Blocked?interact+"  /  REMOVE FAN OBSTRUCTION":ventAwaitRelease?"RELEASE "+interact+" TO ARM COOLING":"HOLD "+interact+"  /  COOL VENT TO 24 C";
            GUI.Label(new Rect(r.x+12,r.y+4,w-24,20),prompt,footer);
            GUI.Label(new Rect(r.x+12,r.y+23,w-24,20),"CAR 02   /   TEMPERATURE "+Mathf.RoundToInt(Mathf.Lerp(24f,86f,ventHeat))+" C",footer);
            Draw(new Rect(r.x+12,r.y+47,w-24,6f),new Color(.19f,.26f,.30f));
            Draw(new Rect(r.x+12,r.y+47,(w-24)*ventHeat,6f),ventState==VentState.Blocked?HudRed:HudAmber);
        }
    }
}
