using System.Collections.Generic;
using UnityEngine;
namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        readonly List<GameObject> seatMarkerPieces=new List<GameObject>(24);
        SeatRepairStage seatMarkerStage=SeatRepairStage.Secured;
        Transform seatMarkerRig;
        int seatMarkerBolts;

        void ClearSeatRepairMarker()
        {
            foreach(var part in seatMarkerPieces) if(part) { part.SetActive(false); Destroy(part); }
            seatMarkerPieces.Clear();seatMarkerStage=SeatRepairStage.Secured;seatMarkerRig=null;seatMarkerBolts=0;
        }
        void SyncSeatRepairMarker()
        {
            if(crewSeatVisual||seatStage==SeatRepairStage.Secured||!seatFaultRig||!faultFill||!faultOutline)
            {
                if(seatMarkerPieces.Count!=0)ClearSeatRepairMarker();return;
            }
            int bolts=seatStage==SeatRepairStage.Rebolting?((boltProgress[0]<1f?1:0)|(boltProgress[1]<1f?2:0)):0;
            if(seatMarkerStage==seatStage&&seatMarkerRig==seatFaultRig&&seatMarkerBolts==bolts)return;
            ClearSeatRepairMarker();seatMarkerStage=seatStage;seatMarkerRig=seatFaultRig;seatMarkerBolts=bolts;
            if(seatStage==SeatRepairStage.Fallen)
            {
                foreach(var renderer in seatFaultRig.GetComponentsInChildren<MeshRenderer>())
                    if(renderer.enabled) AddSeatMarkerMesh(renderer.transform,.018f);
            }
            else if(seatStage==SeatRepairStage.Carrying && seatDock) AddSeatMarkerMesh(seatDock,.020f);
            else if(seatStage==SeatRepairStage.Rebolting)
                for(int i=0;i<2;i++)if((bolts&(1<<i))!=0&&seatBolts[i])AddSeatMarkerMesh(seatBolts[i],.017f);
        }
        void AddSeatMarkerMesh(Transform source,float border)
        {
            var filter=source.GetComponent<MeshFilter>();var mesh=filter?filter.sharedMesh:null;
            if(!mesh)return;
            var dimensions=Vector3.Scale(mesh.bounds.size,source.lossyScale);
            var ratio=new Vector3(1f+border/Mathf.Max(.035f,Mathf.Abs(dimensions.x)),1f+border/Mathf.Max(.035f,Mathf.Abs(dimensions.y)),1f+border/Mathf.Max(.035f,Mathf.Abs(dimensions.z)));
            CreateSeatMarkerMesh(source,mesh,ratio,faultOutline,"Seat repair white outline");
            CreateSeatMarkerMesh(source,mesh,Vector3.one*1.005f,faultFill,"Seat repair yellow face");
        }
        void CreateSeatMarkerMesh(Transform source,Mesh mesh,Vector3 scale,Material material,string title)
        {
            var piece=new GameObject(title);
            piece.transform.SetParent(source,false);piece.transform.localScale=scale;
            piece.transform.localPosition=mesh.bounds.center-Vector3.Scale(mesh.bounds.center,scale);
            piece.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=piece.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows=false;renderer.allowOcclusionWhenDynamic=false;
            seatMarkerPieces.Add(piece);
        }
    }
}
