using UnityEngine;

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        static readonly Color[] CarSeatCloth={
            new Color(.135f,.315f,.286f),  // deep malachite
            new Color(.389f,.168f,.229f),  // wine velvet
            new Color(.166f,.238f,.394f)   // storm indigo
        };
        static readonly Color[] CarSeatWelt={
            new Color(.36f,.51f,.44f),
            new Color(.56f,.31f,.364f),
            new Color(.359f,.449f,.592f)
        };
        Material[] carriageSeatCloth,carriageSeatWelt,carriageSeatStitch;
        bool upholsteryInstalled;

        void StyleCarriageSeats()
        {
            if(upholsteryInstalled||!steel)return;
            upholsteryInstalled=true;
            var weave=BuildSeatClothSwatch();
            carriageSeatCloth=new Material[3];
            carriageSeatWelt=new Material[3];
            carriageSeatStitch=new Material[3];
            for(int car=0;car<3;car++){
                var soft=Mat(steel.shader,CarSeatCloth[car]);soft.name="Car "+(car+1)+" woven upholstery";
                soft.mainTexture=weave;soft.mainTextureScale=new Vector2(1.7f,1.7f);soft.SetFloat("_Smoothness",.13f);
                carriageSeatCloth[car]=soft;
                carriageSeatWelt[car]=Mat(steel.shader,CarSeatWelt[car]);carriageSeatWelt[car].SetFloat("_Smoothness",.22f);
                carriageSeatStitch[car]=Mat(steel.shader,Color.Lerp(CarSeatCloth[car],new Color(.013f,.018f,.024f),.52f));
                carriageSeatStitch[car].SetFloat("_Smoothness",.15f);
            }

            // Snapshot the original renderers. Welts are LineRenderers with no colliders or seat names.
            foreach(var mesh in GetComponentsInChildren<MeshRenderer>()){
                if(!mesh.enabled)continue;
                string n=mesh.name;
                bool cushion=n.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase)||n=="Passenger bench"||n=="Folding cushion";
                bool back=n.StartsWith("Seat back",System.StringComparison.OrdinalIgnoreCase)||n=="Back cushion";
                if(!cushion&&!back)continue;
                var b=mesh.bounds;
                int car=CurrentCar(b.center.z);
                var originals=mesh.sharedMaterials;
                for(int s=0;s<originals.Length;s++)originals[s]=carriageSeatCloth[car];
                mesh.sharedMaterials=originals;

                if(cushion){
                    float hx=b.extents.x-.055f,hz=b.extents.z-.050f;
                    if(hx>.05f&&hz>.05f){
                        var top=new Vector3(b.center.x,b.max.y+.0018f,b.center.z);
                        MakeUpholsteryWelt(mesh.transform,"Top cushion French welt",top,Vector3.right,Vector3.forward,hx,hz,.045f,carriageSeatWelt[car],.005f);
                        var a=top+Vector3.right*(-hx*.38f)-Vector3.forward*(hz*.82f);
                        var e=top+Vector3.right*(-hx*.38f)+Vector3.forward*(hz*.82f);
                        MakeUpholsterySeam(mesh.transform,"Recessed cushion panel seam",a,e,carriageSeatStitch[car],.0042f);
                    }
                }
                if(back){
                    float hz=b.extents.z-.052f,hy=b.extents.y-.054f;
                    if(hz>.05f&&hy>.06f){
                        float faceX=b.center.x<0f?b.max.x+.0024f:b.min.x-.0024f;
                        var front=new Vector3(faceX,b.center.y,b.center.z);
                        MakeUpholsteryWelt(mesh.transform,"Padded back piping",front,Vector3.forward,Vector3.up,hz,hy,.051f,carriageSeatWelt[car],.006f);
                        var lineCenter=front+Vector3.up*(hy*.54f);
                        MakeUpholsterySeam(mesh.transform,"Stitched headrest divider",lineCenter-Vector3.forward*(hz*.79f),lineCenter+Vector3.forward*(hz*.79f),carriageSeatStitch[car],.005f);
                    }
                }
            }
        }

        static Texture2D BuildSeatClothSwatch()
        {
            const int edge=96;
            var tex=new Texture2D(edge,edge,TextureFormat.RGBA32,true);
            tex.name="Dark railway wool micro-weave";
            tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.anisoLevel=4;
            var pixels=new Color32[edge*edge];
            for(int y=0;y<edge;y++)for(int x=0;x<edge;x++){
                float warp=(x%4==1||x%4==2)?1f:0f;
                float weft=(y%4==1||y%4==2)?1f:0f;
                bool over=((x/4+y/4)&1)==0;
                float nap=Mathf.PerlinNoise(x*.24f+.77f,y*.19f+3.54f)-.5f;
                byte v=(byte)Mathf.Clamp(Mathf.RoundToInt(218f+14f*(over?warp:weft)+7f*(over?weft:warp)+nap*19f),0,255);
                pixels[y*edge+x]=new Color32(v,v,v,255);
            }
            tex.SetPixels32(pixels);tex.Apply(true,true);return tex;
        }

        LineRenderer MakeUpholsteryLine(Transform anchor,string label,Material seam,float width,int count)
        {
            // Preserve a unit world basis despite differently scaled/oriented imported seat parts.
            var obj=new GameObject(label);obj.transform.SetPositionAndRotation(anchor.position,Quaternion.identity);
            obj.transform.SetParent(anchor,true);
            var line=obj.AddComponent<LineRenderer>();line.useWorldSpace=false;
            line.sharedMaterial=seam;line.positionCount=count;line.startWidth=line.endWidth=width;
            line.numCornerVertices=2;line.numCapVertices=2;
            line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;line.receiveShadows=false;
            return line;
        }
        void MakeUpholsteryWelt(Transform owner,string label,Vector3 center,Vector3 right,Vector3 up,float halfW,float halfH,float corner,Material seam,float width)
        {
            const int samples=20;
            var line=MakeUpholsteryLine(owner,label,seam,width,samples);line.loop=true;
            float radius=Mathf.Min(corner,Mathf.Min(halfW,halfH)*.55f);
            for(int c=0;c<4;c++){
                float sx=c==0||c==3?1f:-1f,sy=c<2?1f:-1f;
                var inner=center+right*(sx*(halfW-radius))+up*(sy*(halfH-radius));
                for(int s=0;s<5;s++){
                    float a=(c*90f+s*22.5f)*Mathf.Deg2Rad;
                    var point=inner+right*(Mathf.Cos(a)*radius)+up*(Mathf.Sin(a)*radius);
                    line.SetPosition(c*5+s,line.transform.InverseTransformPoint(point));
                }
            }
        }
        void MakeUpholsterySeam(Transform owner,string label,Vector3 from,Vector3 to,Material seam,float width)
        {
            var line=MakeUpholsteryLine(owner,label,seam,width,2);
            line.SetPosition(0,line.transform.InverseTransformPoint(from));
            line.SetPosition(1,line.transform.InverseTransformPoint(to));
        }
    }
}
