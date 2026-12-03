using UnityEngine;

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        sealed class FaultWorldCue
        {
            public Transform root, solid, frame;
            public void SetVisible(bool visible,bool close)
            {
                if(!root)return;
                if(solid&&solid.gameObject.activeSelf!=(visible&&!close))solid.gameObject.SetActive(visible&&!close);
                if(frame&&frame.gameObject.activeSelf!=(visible&&close))frame.gameObject.SetActive(visible&&close);
                if(root.gameObject.activeSelf!=visible)root.gameObject.SetActive(visible);
            }
        }

        FaultWorldCue BuildFaultWorldCue(Transform owner,string title,Vector3 center,Vector3 size,bool closeFrame,PrimitiveType shape=PrimitiveType.Cube)
        {
            if(!owner||!faultFill||!faultOutline)return null;
            var cue=new FaultWorldCue();
            cue.root=WorldAnchor(owner,title,Vector3.zero);
            cue.solid=WorldAnchor(cue.root,"Through-wall fault face and rim",Vector3.zero);
            var extent=size+Vector3.one*.047f;
            AddFaultCueGeometry(cue.solid,"White outline",center,extent,faultOutline,shape);
            AddFaultCueGeometry(cue.solid,"Yellow fault face",center,size,faultFill,shape);

            // At inspection distance keep a bright frame, without hiding labels and the controls.
            if(closeFrame){
                cue.frame=WorldAnchor(cue.root,"Readable close-range fault frame",Vector3.zero);
                float horizontal=Mathf.Min(.115f,size.x*.26f);
                float vertical=Mathf.Min(.100f,size.y*.26f);
                const float weight=.017f;
                var origin=center+Vector3.forward*(size.z*.5f+.049f);
                for(int x=-1;x<=1;x+=2)for(int y=-1;y<=1;y+=2){
                    var corner=origin+new Vector3(x*(size.x*.5f+.011f),y*(size.y*.5f+.011f),0);
                    var whiteH=corner-Vector3.right*(x*(horizontal*.5f-.008f));
                    var whiteV=corner-Vector3.up*(y*(vertical*.5f-.008f));
                    AddFaultCueGeometry(cue.frame,"White horizontal bracket",whiteH,new Vector3(horizontal,weight,.010f),faultOutline,PrimitiveType.Cube);
                    AddFaultCueGeometry(cue.frame,"White vertical bracket",whiteV,new Vector3(weight,vertical,.010f),faultOutline,PrimitiveType.Cube);
                    var gold=corner-new Vector3(x*.033f,y*.033f,-.004f);
                    AddFaultCueGeometry(cue.frame,"Yellow fault corner",gold,new Vector3(.021f,.021f,.010f),faultFill,PrimitiveType.Cube);
                }
            }
            cue.SetVisible(false,false);
            return cue;
        }

        void AddFaultCueGeometry(Transform owner,string label,Vector3 at,Vector3 size,Material paint,PrimitiveType shape)
        {
            Collider ignored;
            var piece=WorldPart(owner,label,at,size,paint,out ignored,shape);
            if(ignored)Destroy(ignored);
            var rend=piece.GetComponent<MeshRenderer>();
            rend.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            rend.receiveShadows=false;rend.allowOcclusionWhenDynamic=false;
        }

        static Bounds GetFaultFocusBounds(Transform target,Bounds fallback)
        {
            bool has=false;var result=fallback;
            foreach(var r in target.GetComponentsInChildren<MeshRenderer>()){
                if(!r.enabled)continue;var mf=r.GetComponent<MeshFilter>();if(!mf||!mf.sharedMesh)continue;
                var box=mf.sharedMesh.bounds;
                for(int i=0;i<8;i++){
                    var local=box.center+Vector3.Scale(box.extents,new Vector3((i&1)==0?-1f:1f,(i&2)==0?-1f:1f,(i&4)==0?-1f:1f));
                    var p=target.InverseTransformPoint(r.transform.TransformPoint(local));
                    if(!has){result=new Bounds(p,Vector3.zero);has=true;}else result.Encapsulate(p);
                }
            }
            return result;
        }
    }
}
