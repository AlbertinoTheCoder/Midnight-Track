using UnityEngine;
namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        readonly Transform[] cabDialNeedles=new Transform[3];
        TextMesh cabTractionReadout, cabRouteReadout;
        Material cabReadoutMint,cabReadoutAmber;
        float cabDisplayRefresh;
        void BuildCabInstruments()
        {
            var desk=WorldAnchor(transform,"Cab instrument desk / MT-01",new Vector3(0,0,-9.98f));
            var enamel=Mat(steel.shader,new Color(.095f,.169f,.18f));
            var dark=Mat(steel.shader,new Color(.022f,.04f,.045f));
            var trim=Mat(steel.shader,new Color(.43f,.51f,.53f));
            cabReadoutMint=Mat(steel.shader,new Color(.19f,.60f,.53f),true);
            cabReadoutAmber=Mat(steel.shader,new Color(.80f,.37f,.09f),true);
            WorldSolid(desk,"Raised instrument binnacle",new Vector3(.66f,1.48f,-.047f),new Vector3(1.09f,.42f,.17f),enamel);
            WorldSolid(desk,"Brushed fascia band",new Vector3(.66f,1.666f,.052f),new Vector3(1.02f,.017f,.018f),trim);
            var legend=new[]{"BUS","TRACTION","SIGNAL"};
            for(int i=0;i<3;i++)
            {
                float x=.31f+i*.35f;
                var gauge=WorldAnchor(desk,"Analog "+legend[i]+" gauge",new Vector3(x,1.538f,.054f));
                WorldRound(gauge,"Machined ring",Vector3.zero,.27f,.036f,.27f,trim).localRotation=Quaternion.Euler(90,0,0);
                WorldRound(gauge,"Matte dial",new Vector3(0,0,.020f),.230f,.012f,.230f,dark).localRotation=Quaternion.Euler(90,0,0);
                for(int j=0;j<7;j++){
                    float a=Mathf.Lerp(122f,-122f,j/6f);
                    var rot=Quaternion.Euler(0,0,a);
                    var notch=WorldSolid(gauge,"Graduation",rot*(Vector3.up*.085f)+Vector3.forward*.030f,new Vector3(.005f,j%3==0?.019f:.013f,.004f),j==0?cabReadoutAmber:trim);
                    notch.localRotation=rot;
                }
                var needle=WorldAnchor(gauge,"Gauge needle pivot",new Vector3(0,0,.040f));
                WorldSolid(needle,"Needle",new Vector3(0,.032f,0),new Vector3(.007f,.092f,.004f),cabReadoutMint);
                WorldRound(gauge,"Needle hub",new Vector3(0,0,.048f),.027f,.009f,.027f,trim).localRotation=Quaternion.Euler(90,0,0);
                cabDialNeedles[i]=needle;
                WorldLabel(desk,legend[i],new Vector3(x,1.353f,.064f),.023f).color=new Color(.69f,.79f,.79f);
            }
            WorldSolid(desk,"Recessed telemetry housing",new Vector3(-.69f,1.535f,-.075f),new Vector3(.66f,.285f,.16f),enamel);
            WorldSolid(desk,"Black telemetry screen",new Vector3(-.69f,1.539f,.010f),new Vector3(.605f,.230f,.021f),dark);
            WorldSolid(desk,"Screen divider",new Vector3(-.69f,1.528f,.028f),new Vector3(.52f,.005f,.004f),cabReadoutMint);
            cabTractionReadout=WorldLabel(desk,"TRACTION ONLINE",new Vector3(-.69f,1.582f,.027f),.032f);
            cabRouteReadout=WorldLabel(desk,"ROUTE / NIGHT SERVICE",new Vector3(-.69f,1.483f,.027f),.020f);
            cabRouteReadout.color=new Color(.56f,.71f,.72f);
            for(int i=0;i<6;i++)WorldSolid(desk,"Console floor vent",new Vector3(-.88f+i*.067f,.89f,.393f),new Vector3(.045f,.017f,.008f),dark);
            for(int side=-1;side<=1;side+=2)
            {
                var grip=WorldRound(desk,"Cab entry handrail",new Vector3(side*.982f,1.35f,3.015f),.037f,.63f,.037f,trim);
                grip.localRotation=Quaternion.Euler(0,0,side*10f);
                WorldSolid(desk,"Cab footwell glow",new Vector3(side*.84f,.67f,.395f),new Vector3(.49f,.011f,.006f),cabReadoutMint);
            }
            var control=WorldAnchor(desk,"Traction handle (display only)",new Vector3(.95f,1.285f,.26f));
            WorldSolid(control,"Lever gate",new Vector3(0,-.013f,0),new Vector3(.23f,.025f,.24f),dark);
            WorldRound(control,"Lever stem",new Vector3(0,.070f,0),.026f,.16f,.026f,trim).localRotation=Quaternion.Euler(-22f,0f,0f);
            WorldRound(control,"Enamel traction grip",new Vector3(0,.145f,-.029f),.054f,.14f,.054f,enamel,90f);
            UpdateCabInstruments(0f);
        }
        void UpdateCabInstruments(float dt)
        {
            if(!cabTractionReadout)return;
            for(int i=0;i<3;i++)
            {
                float value=i==0?integrity/100f:i==1?(cabOffline?.04f:.72f):((down[2])?.13f:.84f);
                float vibration=dt>0?Mathf.Sin(elapsed*8.2f+i*2f)*.018f:0f;
                var goal=Quaternion.Euler(0,0,Mathf.Lerp(122f,-122f,Mathf.Clamp01(value+vibration)));
                cabDialNeedles[i].localRotation=dt<=0?goal:Quaternion.Slerp(cabDialNeedles[i].localRotation,goal,1f-Mathf.Exp(-8f*dt));
            }
            cabDisplayRefresh-=dt;
            if(cabDisplayRefresh>0f&&dt>0)return;
            cabDisplayRefresh=.12f;
            cabTractionReadout.text=cabOffline?"TRACTION TRIPPED":"TRACTION ONLINE";
            cabTractionReadout.color=cabOffline?new Color(1f,.56f,.27f):new Color(.44f,.98f,.77f);
            cabRouteReadout.text=$"SHIFT {shiftLevel:00}   /   BUS {Mathf.CeilToInt(integrity):00}%";
        }
    }
}
