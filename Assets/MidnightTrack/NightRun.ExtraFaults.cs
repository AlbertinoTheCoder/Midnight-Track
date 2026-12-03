using UnityEngine;
using System.Collections.Generic;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        const float BoltSeconds = .72f;
        enum SeatRepairStage { Secured, Fallen, Carrying, Rebolting, Docking }
        const float SeatPickupGlide=.30f, SeatDockGlide=.37f;
        float seatGlideAge;
        Vector3 seatGlideStart;
        Quaternion seatGlideRotation;
        enum ExtraTarget { None, FallenSeat, SeatBracket, LeftBolt, RightBolt, CabReset }
        SeatRepairStage seatStage;
        bool cabOffline;
        Transform seatFaultRig, seatDock, cabResetButton;
        Transform[] seatBolts = new Transform[2];
        MeshRenderer[] boltHeads = new MeshRenderer[2];
        readonly float[] boltProgress = new float[2];
        MeshRenderer seatDockLamp, cabStatusLamp, cabResetLamp;
        Light cabAlertLight;
        Material extraSafety, extraDead;
        Vector3 seatMountPoint;
        const float SeatFlightDuration=1.30f;
        Vector3 seatFlightFirst,seatFlightEnd;
        Bounds seatFlightBounds;
        float seatFlightHeading;
        void PrepareSeatFlight()
        {
            var root=seatFaultRig;
            seatFlightBounds=new Bounds(Vector3.zero,Vector3.zero);
            foreach(var m in root.GetComponentsInChildren<MeshRenderer>())
            {
                if(!m.enabled)continue;var b=m.bounds;
                for(int bit=0;bit<8;bit++){
                    var p=b.center+Vector3.Scale(b.extents,new Vector3((bit&1)==0?-1f:1f,(bit&2)==0?-1f:1f,(bit&4)==0?-1f:1f));
                    seatFlightBounds.Encapsulate(root.InverseTransformPoint(p));
                }
            }
            float zCenter=(seatCar-1)*14f;
            float direction=Random.value<.5f?-1f:1f;
            float z=seatMountPoint.z+direction*Random.Range(2.0f,3.0f);
            if(Mathf.Abs(z-zCenter)>6.05f){direction=-direction;z=seatMountPoint.z+direction*Random.Range(1.95f,2.85f);}
            z=Mathf.Clamp(z,zCenter-6.05f,zCenter+6.05f);
            seatFlightEnd=new Vector3(Random.Range(-.28f,.28f),0f,z);
            seatFlightFirst=Vector3.Lerp(seatMountPoint,seatFlightEnd,.68f);

            seatFlightHeading=direction*Random.Range(16f,38f);
        }
        void TickSeatFlight(float dt)
        {
            const float touch=.65f, second=1.02f;
            float old=seatFallAge;
            seatFallAge=Mathf.Min(SeatFlightDuration,seatFallAge+dt);
            float a=seatFallAge;
            float first=Mathf.Clamp01(a/touch),bounce=Mathf.InverseLerp(touch,second,a),slide=Mathf.InverseLerp(second,SeatFlightDuration,a);
            Vector3 p=a<touch?Vector3.Lerp(seatMountPoint,seatFlightFirst,first):
                Vector3.Lerp(seatFlightFirst,seatFlightEnd,.77f*bounce+.23f*(1f-(1f-slide)*(1f-slide)));
            float roll=a<touch?Mathf.Lerp(0f,-104f,first):Mathf.Lerp(-104f,-79f,Mathf.SmoothStep(0f,1f,slide));
            var rotation=seatMountFacing*Quaternion.Euler(12f*first,seatFlightHeading*(.66f*first+.34f*bounce),roll);
            var b=seatFlightBounds;
            float bottom=(rotation*b.center).y-(Mathf.Abs((rotation*Vector3.right).y)*b.extents.x+
                Mathf.Abs((rotation*Vector3.up).y)*b.extents.y+Mathf.Abs((rotation*Vector3.forward).y)*b.extents.z);
            float lift=a<touch?4f*.66f*first*(1f-first):4f*.22f*bounce*(1f-bounce);
            p.y=Mathf.Max(.022f,.027f-bottom)+lift;
            seatFaultRig.SetPositionAndRotation(p,rotation);
            if(old<touch&&a>=touch||old<second&&a>=second){
                if(!screwFloorCue)screwFloorCue=MakeScrewCue(2);
                AudioSource.PlayClipAtPoint(screwFloorCue,p,PlayerSfx(a<second?.62f:.29f));
            }
        }
        float seatFallAge, cabButtonAge;
        ExtraTarget tightening, lastExtraTarget;
        Transform fallbackSeatRig, seatHardware;
        Vector3 fallbackSeatMount;
        Quaternion seatMountFacing=Quaternion.identity;
        int seatCar=3, extraActedFrame=-1;
        float lastExtraAim;
        bool extraUseHeld;
        readonly List<ExtraSeatPiece> movedSeatPieces=new List<ExtraSeatPiece>();
        sealed class ExtraSeatPiece
        {
            public Transform item,parent;
            public Vector3 pos,scale;
            public Quaternion rotation;
            public Collider collider;
            public bool hadCollision;
        }

        void BuildExtraFaults()
        {
            extraSafety=Mat(steel.shader,new Color(1f,.57f,.10f),true);
            extraDead=Mat(steel.shader,new Color(.085f,.115f,.135f));
            var seatRoot=new GameObject("Relay vestibule / folding seat");
            seatFaultRig=seatRoot.transform;
            seatFaultRig.SetParent(transform,false);
            seatMountPoint=new Vector3(-1.61f,.02f,33.85f);
            seatFaultRig.position=seatMountPoint;
            ExtraSeatPart("Shell",new Vector3(-.25f,.73f,0),new Vector3(.13f,.61f,.58f),steel);
            ExtraSeatPart("Back cushion",new Vector3(-.169f,.74f,0),new Vector3(.11f,.50f,.49f),seat);
            ExtraSeatPart("Folding cushion",new Vector3(.004f,.455f,0),new Vector3(.60f,.135f,.58f),seat);
            ExtraSeatPart("Folding hinge",new Vector3(-.235f,.424f,0),new Vector3(.144f,.087f,.56f),steel);
            for(int i=-1;i<=1;i+=2){
                ExtraSeatPart("Frame support",new Vector3(.18f,.215f,i*.195f),new Vector3(.045f,.401f,.045f),steel);
                ExtraSeatPart("Floor foot",new Vector3(.18f,.022f,i*.195f),new Vector3(.17f,.042f,.13f),railRubber);
            }
            seatDock=Cube("Floor seat bracket",seatMountPoint+new Vector3(.22f,.055f,0),new Vector3(.31f,.032f,.64f),steel,false).transform;
            seatDockLamp=Cube("Seat bracket status",seatMountPoint+new Vector3(.38f,.085f,0),new Vector3(.04f,.035f,.15f),green,false).GetComponent<MeshRenderer>();
            for(int i=0;i<2;i++){
                float side=i==0?-1f:1f;
                seatBolts[i]=Cube(i==0?"Seat mounting bolt left":"Seat mounting bolt right",seatMountPoint+new Vector3(.32f,.107f,side*.267f),new Vector3(.083f,.06f,.083f),steel,false).transform;
                boltHeads[i]=seatBolts[i].GetComponent<MeshRenderer>();
                var slot=Cube("Screwdriver slot",seatBolts[i].position+Vector3.up*.03f,new Vector3(.052f,.004f,.014f),extraDead,false);
                slot.transform.SetParent(seatBolts[i],true);
            }
            PaintSign(new Vector3(-2.01f,1.31f,33.86f),Quaternion.Euler(0,90,0),"FOLDING SEAT  /  R4",.54f,.115f,placard);

            fallbackSeatRig=seatFaultRig;fallbackSeatMount=seatMountPoint;
            seatHardware=new GameObject("Seat repair hardware").transform;
            seatHardware.SetParent(transform,false);seatHardware.position=seatMountPoint;
            seatDock.SetParent(seatHardware,true);seatDockLamp.transform.SetParent(seatHardware,true);
            foreach(var bolt in seatBolts)bolt.SetParent(seatHardware,true);

            // The lead car already has an end bulkhead; opening its central insert connects a short new compartment.
            foreach(Transform child in transform)
                if(child.name=="Sealed end" && child.position.z<0f)
                    child.gameObject.SetActive(false);
            Cube("Driver cab floor",new Vector3(0,-.12f,-8.73f),new Vector3(4.5f,.24f,3.54f),floor);
            Cube("Driver cab ceiling",new Vector3(0,2.85f,-8.73f),new Vector3(4.5f,.2f,3.54f),steel);
            Cube("Cab threshold",new Vector3(0,.01f,-6.9f),new Vector3(1.7f,.06f,.34f),railRubber,false);
            for(int i=-1;i<=1;i+=2){
                Cube("Cab outer side",new Vector3(i*2.15f,1.38f,-8.73f),new Vector3(.2f,2.76f,3.54f),steel);
                Cube("Cab doorway jamb",new Vector3(i*.87f,1.275f,-6.91f),new Vector3(.075f,2.55f,.13f),steel,false);
                Cube("Cab window trim",new Vector3(i*.86f,1.88f,-10.405f),new Vector3(1.60f,.90f,.14f),railRubber,false);
                Cube("Cab windshield",new Vector3(i*.86f,1.88f,-10.32f),new Vector3(1.45f,.73f,.045f),glass,false);
                Cube("Windshield reflection",new Vector3(i*.86f,2.15f,-10.289f),new Vector3(1.35f,.026f,.008f),steel,false);
            }
            Cube("Cab end wall",new Vector3(0,1.38f,-10.49f),new Vector3(4.5f,2.76f,.19f),steel);
            PaintSign(new Vector3(0,2.56f,-6.82f),Quaternion.identity,"DRIVER CAB",.82f,.16f,placard);
            Cube("Cab dash housing",new Vector3(.06f,.82f,-9.99f),new Vector3(2.58f,.78f,.77f),steel);
            Cube("Cab console fascia",new Vector3(.06f,1.23f,-9.96f),new Vector3(2.51f,.065f,.83f),placard);
            Cube("Cab breaker housing",new Vector3(-.25f,1.295f,-9.73f),new Vector3(.41f,.07f,.31f),railRubber,false);
            cabResetButton=Cube("Traction reset button",new Vector3(-.25f,1.355f,-9.70f),new Vector3(.22f,.063f,.15f),red,false).transform;
            cabResetLamp=cabResetButton.GetComponent<MeshRenderer>();
            cabStatusLamp=Cube("Traction status lamp",new Vector3(-.25f,1.345f,-9.84f),new Vector3(.29f,.026f,.055f),green,false).GetComponent<MeshRenderer>();
            PaintSign(new Vector3(-.25f,1.305f,-9.542f),Quaternion.Euler(0,180,0),"TRACTION RESET",.44f,.083f,placard);
            BuildCabInstruments();
            Cube("Cab seat post",new Vector3(1.37f,.28f,-8.92f),new Vector3(.17f,.5f,.17f),steel,false);
            Cube("Cab seat cushion",new Vector3(1.37f,.58f,-8.92f),new Vector3(.61f,.15f,.60f),seat,false);
            Cube("Cab seat back",new Vector3(1.37f,.92f,-8.66f),new Vector3(.61f,.67f,.12f),seat,false);
            var ceiling=new GameObject("Driver cab ceiling lamp");
            ceiling.transform.SetParent(transform,false);ceiling.transform.position=new Vector3(0,2.54f,-8.69f);
            var normal=ceiling.AddComponent<Light>();normal.type=LightType.Point;normal.range=4.5f;normal.intensity=2.35f;normal.color=new Color(.68f,.84f,.99f);
            var ceilingTrim=WorldAnchor(transform,"Cab instrument lighting",new Vector3(0,2.695f,-8.69f));
            WorldRound(ceilingTrim,"Cab ceiling bezel",Vector3.zero,.36f,.063f,.36f,railRubber);
            WorldRound(ceilingTrim,"Frosted cab ceiling diffuser",new Vector3(0,-.035f,0),.296f,.016f,.296f,neon);
            var alert=new GameObject("Traction fault alarm");
            alert.transform.SetParent(transform,false);alert.transform.position=new Vector3(-.29f,1.60f,-9.72f);
            cabAlertLight=alert.AddComponent<Light>();cabAlertLight.type=LightType.Point;cabAlertLight.range=1.76f;cabAlertLight.color=new Color(1f,.26f,.12f);cabAlertLight.enabled=false;
            ResetExtraFaults();
        }
        void ExtraSeatPart(string label,Vector3 position,Vector3 scale,Material material)
        {
            GameObject piece=GameObject.CreatePrimitive(PrimitiveType.Cube);
            piece.name=label;piece.transform.SetParent(seatFaultRig,false);
            piece.transform.localPosition=position;piece.transform.localScale=scale;
            piece.GetComponent<MeshRenderer>().sharedMaterial=material;
            piece.GetComponent<Collider>().enabled=false;
        }
        void ResetExtraFaults()
        {
            ClearSeatPassenger();ClearHardSeatJobs();seatLookUntil=0;seatLookCar=-1;
            RestoreExtraSeat();
            seatStage=SeatRepairStage.Secured;cabOffline=false;
            lastExtraTarget=ExtraTarget.None;extraActedFrame=-1;extraUseHeld=false;
            if(seatHardware)seatHardware.gameObject.SetActive(false);
            tightening=ExtraTarget.None;seatGlideAge=seatFallAge=cabButtonAge=0;
            for(int i=0;i<2;i++){boltProgress[i]=1; if(boltHeads[i])boltHeads[i].sharedMaterial=steel; if(seatBolts[i])seatBolts[i].localRotation=Quaternion.identity;}
            if(seatFaultRig)seatFaultRig.SetPositionAndRotation(seatMountPoint,seatMountFacing);
            if(seatDockLamp)seatDockLamp.sharedMaterial=green;
            if(cabStatusLamp)cabStatusLamp.sharedMaterial=green;
            if(cabResetLamp)cabResetLamp.sharedMaterial=extraDead;
            if(cabResetButton){var p=cabResetButton.position;p.y=1.355f;cabResetButton.position=p;}
            if(cabAlertLight)cabAlertLight.enabled=false;
        }
        int ExtraFaultCount() => (seatStage==SeatRepairStage.Secured?0:1)+(cabOffline?1:0)+Mathf.Min(3,hardSeatJobs.Count);
        void ExtraNotice(string words, bool restored)
        {
            message=words;messageFor=5.1f;
            if(railSfx)PlaySystemCue(restored?restoredCue:faultCue);
        }
        string SeatCarText=>"CAR 0"+seatCar;
        bool ExtraClickPressed()
        {
            if(manualCursorFree)return false;
#if ENABLE_INPUT_SYSTEM
            return Mouse.current!=null&&Mouse.current.leftButton.wasPressedThisFrame;
#else
            return Input.GetMouseButtonDown(0);
#endif
        }
        const float OccupiedSeatChance=.10f, SeatLookSeconds=5f;
        int seatDismount=-1, seatLookCar=-1;
        float seatLookUntil, seatMotionAge;
        bool seatReturning;
        Vector3 seatLookPoint, seatPassengerHome;
        sealed class SeatPassengerPose
        {
             public Transform frame,palm,otherPalm;
             public PearlArmCurve waveSleeve,braceSleeve;
            public Vector3 hipAnchor;
            public float waveSide;
            public readonly PearlArmCurve[] legs=new PearlArmCurve[2];
            public readonly Transform[] shoes=new Transform[2];
            public Renderer[] hidden;
            public bool[] wasVisible;
        }
        readonly SeatPassengerPose[] seatPassengerPoses=new SeatPassengerPose[PassengerCapacity];
        static bool RollOccupiedSeat(float roll) => roll<OccupiedSeatChance;
        void TryOccupiedSeatIncident()
        {
            if(!FaultAvailable(SeatFaultTimer)||elapsed<nextFaultDue[SeatFaultTimer]||elapsed>=Duration||!RollOccupiedSeat(Random.value))return;
            var renderers=GetComponentsInChildren<MeshRenderer>();
            MeshRenderer selected=null;
            int rider=-1, matches=0;
            for(int i=0;i<passengerRigs.Length;i++){
                if(!passengerRigs[i]||!passengerHeads[i])continue;
                var pos=passengerRigs[i].transform.position;
                MeshRenderer closest=null;float best=.65f;
                foreach(var candidate in renderers){
                    if(!candidate.enabled||candidate.transform.IsChildOf(fallbackSeatRig)||
                        !(candidate.name.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase)||candidate.name=="Passenger bench"))continue;
                    var c=candidate.bounds.center;float distance=Mathf.Abs(c.z-pos.z);
                    if(Mathf.Sign(c.x)==Mathf.Sign(pos.x)&&distance<best){best=distance;closest=candidate;}
                }
                if(closest&&Random.Range(0,++matches)==0){rider=i;selected=closest;}
            }
            if(rider>=0)TriggerSeatIncident(rider,selected);
        }
        void ClearSeatPassenger(bool reveal=false)
        {
            if(seatDismount>=0&&passengerRigs[seatDismount]){
                passengerRigs[seatDismount].transform.position=seatPassengerHome;
                var p=seatPassengerPoses[seatDismount];
                if(p!=null){
                    p.frame.gameObject.SetActive(false);
                    for(int i=0;i<p.hidden.Length;i++)if(p.hidden[i])p.hidden[i].enabled=p.wasVisible[i];
                }
                if(passengerProps[seatDismount])passengerProps[seatDismount].gameObject.SetActive(true);
                if(phonePoses[seatDismount]!=null)phonePoses[seatDismount].frame.gameObject.SetActive(true);
                if(reveal)BeginPassengerPocket(seatDismount,.08f);
            }
            seatDismount=-1;seatReturning=false;seatMotionAge=0;
        }
        void BeginSeatPassenger(int i)
        {
            EndPassengerPage(i);
            EndPassengerPocket(i);
            seatDismount=i;seatReturning=false;seatMotionAge=0;
            var rig=passengerRigs[i].transform;seatPassengerHome=rig.position;seatPassengerHome.y=SeatedPassengerY;
            var p=seatPassengerPoses[i];
            if(p==null){
                p=new SeatPassengerPose();seatPassengerPoses[i]=p;
                var front=rig.position.x<0?Vector3.right:Vector3.left;
                p.frame=PassengerFrame(rig,"Seat evacuation pose",rig.position,Quaternion.LookRotation(front,Vector3.up));
                Renderer[] all=rig.GetComponentsInChildren<Renderer>(true);
                var legs=System.Array.FindAll(all,r=>r.name.StartsWith("Seated leg")||r.name.StartsWith("Slate shoe"));
                 var wavingHand=System.Array.Find(all,r=>r.name.StartsWith("Rounded hand")&&r.enabled)
                     ??System.Array.Find(all,r=>r.name.StartsWith("Rounded hand")&&r.sharedMaterial);
                var hipCap=System.Array.Find(all,r=>r.name=="Hip cap");
                p.hipAnchor=hipCap?p.frame.InverseTransformPoint(hipCap.bounds.center):new Vector3(0,.76f,.015f);
                p.waveSide=wavingHand?(p.frame.InverseTransformPoint(wavingHand.bounds.center).x<0?-1f:1f):1f;
                p.hidden=System.Array.FindAll(all,r=>r.name.StartsWith("Seated leg")||r.name.StartsWith("Slate shoe")||r.name.StartsWith("Soft seated arm")||r.name.StartsWith("Rounded hand"));
                p.wasVisible=new bool[p.hidden.Length];
                var leg=System.Array.Find(legs,r=>r.name.StartsWith("Seated leg"));
                var shoe=System.Array.Find(legs,r=>r.name.StartsWith("Slate shoe"));
                var legMat=leg?leg.sharedMaterial:steel;var sole=shoe?shoe.sharedMaterial:steel;
                 var faceSkin=System.Array.Find(all,r=>r.name.StartsWith("Oversized round head")&&r.sharedMaterial);
                 var skin=wavingHand&&wavingHand.sharedMaterial?wavingHand.sharedMaterial:faceSkin?faceSkin.sharedMaterial:steel;
                for(int s=0;s<2;s++){
                    p.legs[s]=BuildPearlArm(p.frame,legMat,"Seamless seat reaction leg");
                    p.shoes[s]=SkinPart(p.frame,"Standing shoe",PrimitiveType.Sphere,sole);
                    p.shoes[s].localScale=new Vector3(.127f,.090f,.205f);
                }
                 p.waveSleeve=BuildPearlArm(p.frame,skin,"Curved waving arm");
                p.palm=SkinPart(p.frame,"Calling hand",PrimitiveType.Sphere,skin);
                p.palm.localScale=new Vector3(.086f,.11f,.058f);
                 p.braceSleeve=BuildPearlArm(p.frame,skin,"Curved bracing arm");
                p.otherPalm=SkinPart(p.frame,"Bracing hand",PrimitiveType.Sphere,skin);
                p.otherPalm.localScale=new Vector3(.080f,.102f,.063f);
            }
            p.frame.SetPositionAndRotation(rig.position,Quaternion.LookRotation(rig.position.x<0?Vector3.right:Vector3.left,Vector3.up));
            p.frame.gameObject.SetActive(true);
            for(int k=0;k<p.hidden.Length;k++)if(p.hidden[k]){p.wasVisible[k]=p.hidden[k].enabled;p.hidden[k].enabled=false;}
            if(passengerProps[i])passengerProps[i].gameObject.SetActive(false);
            if(phonePoses[i]!=null)phonePoses[i].frame.gameObject.SetActive(false);
        }
        bool TickSeatPassenger(int i,float dt)
        {
            if(i!=seatDismount)return false;
            seatMotionAge+=dt;
            float t=Mathf.Clamp01(seatMotionAge/(seatReturning?.86f:.63f));
            var p=seatPassengerPoses[i];var rig=passengerRigs[i].transform;
            if(seatReturning&&t>=1f){ClearSeatPassenger(true);return false;}
            float stand=seatReturning?1f-Mathf.SmoothStep(0f,1f,t):Mathf.SmoothStep(0f,1f,t);
            float leap=seatReturning?0f:Mathf.Sin(Mathf.PI*t)*.19f;
            float settle=seatReturning?Mathf.Sin(Mathf.PI*t)*.05f:0f;
            rig.position=seatPassengerHome+p.frame.forward*(stand*.52f+settle)+Vector3.up*(stand*.42f+leap);
            for(int s=0;s<2;s++){
                float x=(s==0?-1f:1f)*.099f;
                var hip=p.hipAnchor+new Vector3(x*.48f,.012f,0);
                var knee=new Vector3(x,Mathf.Lerp(.66f,.23f,stand),Mathf.Lerp(.37f,.10f,stand));
                var ankle=new Vector3(x,.065f-stand*.42f,Mathf.Lerp(.30f,.065f,stand));
                knee.y=Mathf.Lerp(knee.y,(hip.y+ankle.y)*.5f,.82f*stand);
                FitPearlArm(p.legs[s],hip,knee,ankle,.066f,.047f);
                p.shoes[s].localPosition=ankle+new Vector3(0,-.013f,.058f);
            }
            float beckon=seatReturning?1f-Mathf.SmoothStep(0f,1f,t):Mathf.SmoothStep(0f,1f,t);
            float curl=Mathf.Sin(seatMotionAge*7.7f)*.067f*beckon;
            var shoulder=new Vector3(.115f,1.077f,-.020f);
            var elbow=Vector3.Lerp(new Vector3(.19f,.89f,.13f),new Vector3(.29f,1.04f,.16f),beckon);
            var wrist=Vector3.Lerp(new Vector3(.18f,.76f,.19f),new Vector3(.26f,1.25f,.31f+curl),beckon);
            shoulder.x*=p.waveSide;elbow.x*=p.waveSide;wrist.x*=p.waveSide;
             FitPearlArm(p.waveSleeve,shoulder,elbow,wrist);
            p.palm.localPosition=wrist+Vector3.up*.034f;
            p.palm.localRotation=Quaternion.Euler(23f+curl*390f,0f,-15f*p.waveSide);
            float side=-p.waveSide;
            var otherShoulder=new Vector3(side*.109f,1.077f,-.020f);
            var otherElbow=Vector3.Lerp(new Vector3(side*.171f,.902f,.086f),new Vector3(side*.210f,.918f,.095f),stand);
            var otherWrist=Vector3.Lerp(new Vector3(side*.144f,.802f,.255f),new Vector3(side*.236f,.787f,.155f+curl*.21f),stand);
             FitPearlArm(p.braceSleeve,otherShoulder,otherElbow,otherWrist);
            var palmDirection=(otherWrist-otherElbow).normalized;
            p.otherPalm.localPosition=otherWrist+palmDirection*.024f;
            p.otherPalm.localRotation=Quaternion.FromToRotation(Vector3.up,palmDirection);
            return true;
        }
        bool IsOccupiedExtraSeat(Vector3 pos)
        {
            foreach(var rig in passengerRigs){
                if(!rig)continue;
                var p=rig.transform.position;
                if(Mathf.Abs(p.z-pos.z)<.65f&&Mathf.Sign(p.x)==Mathf.Sign(pos.x))return true;
            }
            // The seat-switch scare uses both sides of this row; reserve its destination too.
            return passengerRigs[2]&&Mathf.Abs(passengerRigs[2].transform.position.z-pos.z)<.65f;
        }
        void ChooseExtraSeat(MeshRenderer occupied=null,bool preserveCurrent=false,Transform exclude=null)
        {
            if(!preserveCurrent)RestoreExtraSeat();else movedSeatPieces.Clear();
            var renderers=GetComponentsInChildren<MeshRenderer>();
            var candidates=new List<MeshRenderer>();
            foreach(var r in renderers){
                if(!r.enabled||!(r.name.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase)||r.name=="Passenger bench"))continue;
                if(occupied&&r!=occupied)continue;
                if(r.transform.IsChildOf(fallbackSeatRig)||(!occupied&&IsOccupiedExtraSeat(r.bounds.center)))continue;
                candidates.Add(r);
            }
            int pick=occupied?0:Random.Range(0,candidates.Count+1);
            if(pick==candidates.Count){seatCar=3;return;}
            var cushion=candidates[pick];
            var c=cushion.bounds.center;
            seatMountPoint=new Vector3(c.x,.02f,c.z);
            seatMountFacing=Quaternion.Euler(0,c.x<0?0:180,0);
            seatCar=CurrentCar(c.z)+1;
            seatFaultRig=new GameObject("Detached carriage seat "+seatCar).transform;
            seatFaultRig.SetParent(transform,false);
            seatFaultRig.SetPositionAndRotation(seatMountPoint,seatMountFacing);
            foreach(var r in renderers){
                 if((exclude&&r.transform.IsChildOf(exclude))||(IsLooseHardSeat(r.transform)&&!r.transform.IsChildOf(seatFaultRig)))continue;
                var p=r.bounds.center;
                if(Mathf.Sign(p.x)!=Mathf.Sign(c.x)||Mathf.Abs(p.z-c.z)>.65f)continue;
                bool mesh=r==cushion || r.name.StartsWith("Seat back",System.StringComparison.OrdinalIgnoreCase);
                bool attached=r.name=="Seat collision"||r.name=="Seat pedestal"||r.name=="Under-seat metal frame"||r.name=="Armrest upright"||r.name=="Padded side armrest";
                if(!mesh&&!attached)continue;
                var item=r.transform;var collider=item.GetComponent<Collider>();
                movedSeatPieces.Add(new ExtraSeatPiece{item=item,parent=item.parent,pos=item.localPosition,rotation=item.localRotation,scale=item.localScale,collider=collider,hadCollision=collider&&collider.enabled});
                if(collider)collider.enabled=false;
                item.SetParent(seatFaultRig,true);
            }
        }
        void RestoreExtraSeat()
        {
            ClearSeatRepairMarker();
            if(fallbackSeatRig&&seatFaultRig&&seatFaultRig!=fallbackSeatRig){
                foreach(var piece in movedSeatPieces){
                    if(!piece.item)continue;
                    piece.item.SetParent(piece.parent,false);piece.item.localPosition=piece.pos;
                    piece.item.localRotation=piece.rotation;piece.item.localScale=piece.scale;
                    if(piece.collider)piece.collider.enabled=piece.hadCollision;
                }
                Destroy(seatFaultRig.gameObject);movedSeatPieces.Clear();
            }
            if(fallbackSeatRig){seatFaultRig=fallbackSeatRig;seatMountPoint=fallbackSeatMount;seatMountFacing=Quaternion.identity;}
        }
        void TriggerSeatIncident(int passenger=-1,MeshRenderer occupied=null,bool playAccent=true)
        {
            ChooseExtraSeat(occupied);
            seatLookCar=seatCar-1;seatLookPoint=seatMountPoint+Vector3.up*.39f;seatLookUntil=elapsed+SeatLookSeconds;
            if(passenger>=0)BeginSeatPassenger(passenger);
            seatHardware.SetPositionAndRotation(seatMountPoint,seatMountFacing);seatHardware.gameObject.SetActive(true);
            seatStage=SeatRepairStage.Fallen;seatFallAge=0;PrepareSeatFlight();boltProgress[0]=boltProgress[1]=0;
            SyncSeatRepairMarker();
            seatDockLamp.sharedMaterial=extraSafety;
            for(int i=0;i<2;i++)boltHeads[i].sharedMaterial=extraSafety;
            if(playAccent&&passenger<0&&!hardMode&&railSfx&&railAccents!=null&&railAccents.Length>0)FireRailAccent(3,false);
            message=SeatCarText+(passenger>=0?" / A passenger needs help with their seat.":" / A jolt tore a seat loose.");messageFor=5.1f;
        }
        void TriggerCabIncident()
        {
            cabOffline=true;
            cabStatusLamp.sharedMaterial=red;cabResetLamp.sharedMaterial=extraSafety;cabAlertLight.enabled=true;
            ExtraNotice("DRIVER CAB / Traction cut out. Reset required.",false);
        }
        void TickExtraFaults(float dt)
        {
            if(!seatFaultRig||!cabResetButton||!eyes)return;
            TickHardSeatJobs(dt);
            UpdateCabInstruments(dt);
            if(seatStage==SeatRepairStage.Fallen&&!crewSeatVisual){
                if(seatFallAge<SeatFlightDuration)TickSeatFlight(dt);
            }else if(seatStage==SeatRepairStage.Carrying||seatStage==SeatRepairStage.Docking){
                TickPlayerSeatGlide(dt);
            }
            if(cabOffline)cabAlertLight.intensity=.80f+.61f*Mathf.Sin(elapsed*8f);
            if(cabButtonAge>0){
                cabButtonAge=Mathf.Max(0,cabButtonAge-dt);
                var p=cabResetButton.position;p.y=1.355f-.026f*Mathf.Clamp01(cabButtonAge/.12f);
                cabResetButton.position=p;
            }
            bool held=Held(KeyCode.E);
            if(panelJob<0&&((held&&!extraUseHeld)||ExtraClickPressed()))TryExtraFaultInteraction();
            extraUseHeld=held;
            if(tightening==ExtraTarget.LeftBolt||tightening==ExtraTarget.RightBolt){
                if(panelJob>=0||!Held(KeyCode.E)||FindExtraTarget()!=tightening){tightening=ExtraTarget.None;return;}
                AdvanceSeatBolt(tightening==ExtraTarget.LeftBolt?0:1,dt);
            }
        }
        void BeginPlayerSeatGlide(SeatRepairStage stage)
        {
            seatGlideStart=seatFaultRig.position;seatGlideRotation=seatFaultRig.rotation;
            seatGlideAge=0f;seatStage=stage;SyncSeatRepairMarker();
        }
        void TickPlayerSeatGlide(float dt)
        {
            bool docking=seatStage==SeatRepairStage.Docking;
            float duration=docking?SeatDockGlide:SeatPickupGlide;
            seatGlideAge=Mathf.Min(duration,seatGlideAge+dt);
            float progress=seatGlideAge/duration,ease=Mathf.SmoothStep(0f,1f,progress);
            // Follow moving hands during pickup; placement has a fixed world-space target.
            Vector3 destination=docking?seatMountPoint:eyes.transform.TransformPoint(new Vector3(.43f,-.89f,.91f));
            var rotation=docking?seatMountFacing:Quaternion.Euler(0,eyes.transform.eulerAngles.y,0);
            float arc=Mathf.Sin(progress*Mathf.PI)*(docking?.045f:.09f);
            seatFaultRig.SetPositionAndRotation(Vector3.Lerp(seatGlideStart,destination,ease)+Vector3.up*arc,
                Quaternion.Slerp(seatGlideRotation,rotation,ease));
            if(docking&&seatGlideAge>=duration){
                seatFaultRig.SetPositionAndRotation(seatMountPoint,seatMountFacing);
                seatStage=SeatRepairStage.Rebolting;SyncSeatRepairMarker();
            }
        }
        void AdvanceSeatBolt(int i,float dt)
        {
                float old=boltProgress[i];
                boltProgress[i]=Mathf.Min(1,old+dt/BoltSeconds);
                seatBolts[i].Rotate(Vector3.up,520f*(boltProgress[i]-old),Space.Self);
                if(boltProgress[i]>=1){
                    boltHeads[i].sharedMaterial=steel;tightening=ExtraTarget.None;
                     SyncSeatRepairMarker();
                    if(boltProgress[0]>=1&&boltProgress[1]>=1){
                         CompleteSeatRepair("Seat secured.");
                    }
                }
        }
        ExtraTarget FindExtraTarget()
        {
            if(!eyes||!seatFaultRig)return ExtraTarget.None;
            if(cabOffline&&ExtraAim(cabResetButton.position,2.50f,.74f))return ExtraTarget.CabReset;
            if(seatStage==SeatRepairStage.Fallen&&seatFallAge>=SeatFlightDuration&&ExtraAim(seatFaultRig.TransformPoint(new Vector3(-.05f,.60f,0)),2.62f,.70f))return ExtraTarget.FallenSeat;
            if(seatStage==SeatRepairStage.Carrying&&seatGlideAge>=SeatPickupGlide&&ExtraAim(seatDock.position,2.45f,.77f))return ExtraTarget.SeatBracket;
            if(seatStage==SeatRepairStage.Rebolting){
                float best=.925f;
                ExtraTarget target=ExtraTarget.None;
                for(int i=0;i<2;i++){
                    if(boltProgress[i]>=1)continue;
                    var d=seatBolts[i].position-eyes.transform.position;float dot=Vector3.Dot(eyes.transform.forward,d.normalized);
                    if(d.sqrMagnitude<=2.25f*2.25f&&dot>best){best=dot;target=i==0?ExtraTarget.LeftBolt:ExtraTarget.RightBolt;}
                }
                return target;
            }
            return ExtraTarget.None;
        }
        bool ExtraAim(Vector3 point,float reach,float dot)
        {
            var d=point-eyes.transform.position;
            return d.sqrMagnitude<=reach*reach&&Vector3.Dot(eyes.transform.forward,d.normalized)>=dot;
        }
        bool TryExtraFaultInteraction()
        {
            if(panelJob>=0||ghostPanelActive||CanReachOverheatingVent())return false;
            if(extraActedFrame==Time.frameCount)return true;
            if(TryPassengerLuggageInteraction()){extraActedFrame=Time.frameCount;return true;}
            var target=FindExtraTarget();
            if(target==ExtraTarget.None&&Time.unscaledTime-lastExtraAim<.24f){
                if(lastExtraTarget==ExtraTarget.FallenSeat&&seatStage==SeatRepairStage.Fallen&&Vector3.Distance(eyes.transform.position,seatFaultRig.position)<2.78f)target=lastExtraTarget;
                else if(lastExtraTarget==ExtraTarget.CabReset&&cabOffline&&Vector3.Distance(eyes.transform.position,cabResetButton.position)<2.70f)target=lastExtraTarget;
            }
            if(target!=ExtraTarget.None)extraActedFrame=Time.frameCount;
            switch(target){
                case ExtraTarget.FallenSeat:
                    if(PlayerHasLuggageInHands())return false;
                    BeginPlayerSeatGlide(SeatRepairStage.Carrying);
                    ExtraNotice(SeatCarText+" / Seat picked up. Return it to the bracket.",true);
                    return true;
                case ExtraTarget.SeatBracket:
                    BeginPlayerSeatGlide(SeatRepairStage.Docking);
                    return true;
                case ExtraTarget.LeftBolt:
                    tightening=ExtraTarget.LeftBolt;return true;
                case ExtraTarget.RightBolt:
                    tightening=ExtraTarget.RightBolt;return true;
                case ExtraTarget.CabReset:
                     CompleteTractionRepair("DRIVER CAB / Traction restored.");
                    return true;
                default:return false;
            }
        }
        void DrawExtraFaultHud(float sw,float sh)
        {
            if(paused||ExtraFaultCount()==0)return;
            var target=FindExtraTarget();
            if(target!=ExtraTarget.None){lastExtraTarget=target;lastExtraAim=Time.unscaledTime;}
            string direction=SeatCarText+(seatStage==SeatRepairStage.Carrying?"  /  RETURN SEAT TO BRACKET":seatStage==SeatRepairStage.Rebolting?"  /  TIGHTEN BOTH BOLTS":seatStage==SeatRepairStage.Docking?"  /  SEAT ALIGNING":"  /  LOOSE SEAT");
            float sx=sw-267;
            if(seatStage!=SeatRepairStage.Secured || cabOffline){
                // On narrow layouts put extra alerts below the standard top-left HUD.
                float sy=sw<640?214:18;
                float aw=249f;
                if(sw<640)sx=18;
                float height=(seatStage!=SeatRepairStage.Secured&&cabOffline)?59:39;
                HudPanel(new Rect(sx,sy,aw,height),HudAmber);
                if(seatStage!=SeatRepairStage.Secured){GUI.Label(new Rect(sx+12,sy+8,aw-22,22),direction,footer);sy+=22;}
                if(cabOffline)GUI.Label(new Rect(sx+12,sy+8,aw-22,22),"DRIVER CAB  /  RESET TRACTION",footer);
            }
            string prompt=target==ExtraTarget.FallenSeat?"PICK UP SEAT":target==ExtraTarget.SeatBracket?"SEAT IT ON THE FLOOR BRACKET":target==ExtraTarget.LeftBolt?"TIGHTEN LEFT BOLT":target==ExtraTarget.RightBolt?"TIGHTEN RIGHT BOLT":target==ExtraTarget.CabReset?"PRESS TRACTION RESET":null;
            if(prompt==null)return;
            float w=286,x=(sw-w)*.5f,y=sh*.75f;
            bool bolt=target==ExtraTarget.LeftBolt||target==ExtraTarget.RightBolt;
            HudPanel(new Rect(x,y,w,bolt?65f:54f),HudAmber);
            Draw(new Rect(x+12,y+11,27,29),HudAmber);
            GUI.Label(new Rect(x+12,y+11,27,29),"E",hudButton);
            GUI.Label(new Rect(x+48,y+6,w-58,19),bolt?$"HOLD {PlayerKeyLabel(KeyCode.E)} TO TIGHTEN":$"PRESS {PlayerKeyLabel(KeyCode.E)} OR CLICK",footer);
            GUI.Label(new Rect(x+48,y+23,w-58,23),prompt,info);
            if(bolt){
                Draw(new Rect(x+13,y+52,w-26,4),HudEdge);
                Draw(new Rect(x+13,y+52,(w-26)*boltProgress[target==ExtraTarget.LeftBolt?0:1],4),HudMint);
            }
        }
    }
}
