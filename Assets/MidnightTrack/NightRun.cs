using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

namespace MidnightTrack
{
    // Attach to an empty scene. The prototype builds its own temporary geometry on Play.
    public sealed partial class NightRun : MonoBehaviour
    {
        const float Duration = 340f;
        const float FaultCooldown = 60f;
        const string PrototypePath = "Assets/MidnightTrack/Prototype.unity";
        static readonly string[] Names = { "Junction", "Cabin lights", "Signal relay" };
        static readonly string[] CarNames = { "SERVICE", "PASSENGER", "RELAY" };
        static readonly Color[] CarColors = { new Color(.30f,.75f,.67f), new Color(.79f,.68f,.42f), new Color(.48f,.66f,.88f) };
        static readonly float[] RepairSeconds = { 2.3f,1.55f,2.65f };
        readonly Light[][] poweredFill=new Light[3][];
        readonly MeshRenderer[] guideLamps = new MeshRenderer[3];
        Material railRubber, placard;
        Material faultFill, faultOutline;
        readonly GameObject[] panelHighlights=new GameObject[3];
        AudioClip faultCue, restoredCue;
        static readonly int[] Cascades = { 1, 2, 0 };
        readonly bool[] down = new bool[3];
        readonly Light[] lamps = new Light[3];
        readonly Transform[] panels = new Transform[3];
        readonly MeshRenderer[] indicators = new MeshRenderer[3];
        readonly MeshRenderer[][] decorativeLamps = new MeshRenderer[3][];
        GameObject carriageKit;
        MaterialPropertyBlock lampProperties;
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        const int SeatFaultTimer=3, TractionFaultTimer=4, GhostFaultTimer=5, VentFaultTimer=6, LuggageFaultTimer=7;
        static readonly float[] FirstFaultOffsets={15f,0f,46f,30f,62f,83f,101f,49f};
        readonly float[] nextFaultDue=new float[LuggageFaultTimer+1];
        bool RookieShift=>!hardMode&&shiftLevel==1;
        float rookieGraceUntil;
        bool RookieFaultHold()=>RookieShift&&(LiveFaultCount()>0||elapsed<rookieGraceUntil);
        void ResetFaultTimers()
        {
            rookieGraceUntil=0f;
            for(int i=0;i<nextFaultDue.Length;i++)nextFaultDue[i]=FaultInterval+(hardMode?FirstFaultOffsets[i]*.72f:FirstFaultOffsets[i]);
        }
        void RestartFaultTimer(int fault){nextFaultDue[fault]=elapsed+(hardMode?HardFaultSeconds:FaultCooldown);if(RookieShift)rookieGraceUntil=elapsed+10f;}
        bool FaultUnlocked(int fault)
        {
            if(hardMode)return true;
            switch(fault)
            {
                case SeatFaultTimer: return shiftLevel>=2;
                case GhostFaultTimer: return shiftLevel>=3;
                case VentFaultTimer: return shiftLevel>=4;
                case LuggageFaultTimer: return shiftLevel>=5;
                case TractionFaultTimer: return shiftLevel>=6;
                default: return fault>=0&&fault<3;
            }
        }
        bool FaultAvailable(int fault)
        {
            if(!FaultUnlocked(fault))return false;
            if(fault<3)return !down[fault];
            if(fault==SeatFaultTimer)return seatStage==SeatRepairStage.Secured&&seatDismount<0&&seatHardware;
            if(fault==TractionFaultTimer)return !cabOffline&&cabResetButton;
            if(fault==GhostFaultTimer)return !GhostAnnouncementFault;
            if(fault==VentFaultTimer)return !OverheatingVentFault;
            return false; // Luggage is triggered by jolts, never by the clock alone.
        }
        int NextScheduledFault()
        {
            int best=-1;
            for(int i=0;i<nextFaultDue.Length;i++)
                if(i!=SeatFaultTimer&&(i<GhostFaultTimer||!HardAtFaultCapacity())
                    &&FaultAvailable(i)&&(best<0||nextFaultDue[i]<nextFaultDue[best]))best=i;
            return best;
        }
        void TickFaultTimers()
        {
            if(elapsed>=Duration||RookieFaultHold()||(hardMode&&HardAtFaultCapacity()))return;
            int fault=NextScheduledFault();
            if(fault<0||elapsed<nextFaultDue[fault])return;
            if(fault==TractionFaultTimer)TriggerCabIncident();
            else if(fault==GhostFaultTimer)TriggerGhostAnnouncement();
            else if(fault==VentFaultTimer)TriggerOverheatingVent();
            else
            {
                nextEvent++;
                SetFault(fault,true);PlaySystemCue(faultCue);
                message="CAR 0"+(fault+1)+"  /  "+Names[fault]+" offline";messageFor=5;
            }
        }
        Material steel, floor, red, green, seat, glass, neon;
        Camera eyes;
        CharacterController motor;
        const float StandingCapsule=1.6f, CrouchingCapsule=.98f;
        readonly RaycastHit[] stanceObstacles=new RaycastHit[12];
        float cameraStance;
        void SetStance(float height)
        {
            motor.height=height;
            motor.center=Vector3.up*((height-StandingCapsule)*.5f);
        }
        void TickPlayerStance(float dt)
        {
            bool duck=PlayerCrouchActive();
            float next=Mathf.MoveTowards(motor.height,duck?CrouchingCapsule:StandingCapsule,4.6f*dt);
            if(next>motor.height)
            {
                var upper=motor.transform.TransformPoint(motor.center+Vector3.up*(motor.height*.5f-motor.radius));
                int hits=Physics.SphereCastNonAlloc(upper,motor.radius-.012f,Vector3.up,stanceObstacles,next-motor.height+.015f,~0,QueryTriggerInteraction.Ignore);
                for(int n=0;n<hits;n++)if(stanceObstacles[n].collider!=motor){next=motor.height;break;}
            }
            if(Mathf.Abs(motor.height-next)>.0001f)SetStance(next);
            cameraStance=Mathf.Lerp(cameraStance,(motor.height-StandingCapsule)*.91f,1f-Mathf.Exp(-16f*dt));
        }
        Light torch, passingLight;
        const int PassengerCapacity=40;
        int shiftLevel=1, shiftPassengerCount;
        int stationCredits;
        readonly Transform[] passengerHeads=new Transform[PassengerCapacity];
        readonly Quaternion[] idleHeads=new Quaternion[PassengerCapacity];
        static float FaultIntervalForPassengers(int count) => Mathf.Max(20f,60f-5f*Mathf.Max(0,count-3));
        float FaultInterval => hardMode?HardFaultSeconds:FaultIntervalForPassengers(shiftPassengerCount);
        void AdvanceStation()
        {
            if(!complete)return;
            var stayAt=motor.transform.position;
            var stayFacing=motor.transform.rotation;
            float stayYaw=yaw,stayPitch=pitch,stayStance=motor.height,stayCamera=cameraStance;
            shiftLevel=Mathf.Min(99,shiftLevel+1);
            ResetRun();
            SaveDispatchCheckpoint();
            SpawnPassengers();
            ResetFaultTimers();
            SpawnStationCrew();
            BeginStationBoarding(0);
            motor.enabled=false;SetStance(stayStance);
            motor.transform.SetPositionAndRotation(stayAt,stayFacing);motor.enabled=true;
            yaw=stayYaw;pitch=stayPitch;cameraStance=stayCamera;
            eyes.transform.SetLocalPositionAndRotation(new Vector3(0,HeadHeight+cameraStance,0),Quaternion.Euler(pitch,0,0));
        }
        void StartOrResumeNightShift()
        {
            if(!tutorialActive&&!stationBoarding&&shiftPassengerCount<=0)
            {
                SpawnPassengers();
                ResetFaultTimers();
                SpawnStationCrew();
                BeginStationBoarding(0);
                if(stationBoarding)return;
            }
            SetPause(false);
        }
        void OnStationDepartureFinished()
        {
            if(FinishPlaytestSkip())return;
            if(complete)return;
            SaveDispatchArrival();complete=true;SetPause(true);
        }
        readonly PearlArmCurve[,] crewTrousers=new PearlArmCurve[CrewRoleCount,2], crewSleeves=new PearlArmCurve[CrewRoleCount,2];
        readonly Transform[,] crewBoots=new Transform[CrewRoleCount,2], crewHands=new Transform[CrewRoleCount,2];
        readonly float[] crewStride=new float[CrewRoleCount], crewGait=new float[CrewRoleCount];
        void PoseEngineerGait(int role,bool moving,float dt)
        {
            crewGait[role]=Mathf.MoveTowards(crewGait[role],moving?1f:0f,dt*7f);
            if(moving)crewStride[role]+=dt*12f;
            for(int i=0;i<2;i++){
                var leg=crewTrousers[role,i];var boot=crewBoots[role,i];
                 if(leg==null||!boot)continue;
                int side=i*2-1;
                float steer=crewStride[role]+i*Mathf.PI,gait=crewGait[role];
                float forward=Mathf.Cos(steer)*.145f*gait;
                float lift=Mathf.Max(0f,Mathf.Sin(steer))*.07f*gait;
                PoseCrewTrouser(leg,side,forward,lift,gait);
                boot.localPosition=new Vector3(side*.10f,.052f+lift,.055f+forward);
                boot.localRotation=Quaternion.Euler(Mathf.Sin(steer)*9f*gait,0,0);
                PoseCrewArms(role,i,forward*.60f);
            }
        }
        static void PoseCrewTrouser(PearlArmCurve leg,int side,float forward,float lift,float gait)
        {
            var hip=new Vector3(side*.052f,.779f,-.01f);
            var knee=new Vector3(side*.071f,.44f+lift*.27f,forward*.60f+.037f*gait);
            var ankle=new Vector3(side*.088f,.10f+lift,.015f+forward);
            FitPearlArm(leg,hip,knee,ankle,.067f,.048f);
        }
        Transform CrewEllipsoid(Transform parent,string label,Vector3 position,Vector3 size,Material material)
        {
            var part=SkinPart(parent,label,PrimitiveType.Sphere,material);
            part.localPosition=position;part.localScale=size;return part;
        }
        void PoseCrewArms(int role,int sideIndex,float movement)
        {
            int side=sideIndex*2-1;
             var sleeve=crewSleeves[role,sideIndex];var hand=crewHands[role,sideIndex];
             if(sleeve==null||!hand)return;
            var shoulder=new Vector3(side*.110f,1.145f,-.006f);
            var elbow=new Vector3(side*.150f,.946f,.003f-movement*.50f);
            var wrist=new Vector3(side*.145f,.793f,.066f-movement);
             FitPearlArm(sleeve,shoulder,elbow,wrist,.048f,.031f);
            hand.localPosition=wrist+new Vector3(side*.003f,-.030f,.007f);
            hand.localRotation=Quaternion.FromToRotation(Vector3.up,elbow-wrist);
        }
        void BuildCrewHardhat(Transform frame,Renderer headMesh,Material shell,Material liner)
        {
            var center=headMesh?frame.InverseTransformPoint(headMesh.bounds.center):new Vector3(0,1.346f,0);
            var ext=headMesh?headMesh.bounds.extents:new Vector3(.157f,.194f,.151f);
            float w=Mathf.Clamp(ext.x,.130f,.250f), h=Mathf.Clamp(ext.y,.138f,.245f), d=Mathf.Clamp(ext.z,.130f,.240f);
            var rim=center+Vector3.up*(h*.54f);
            WorldRound(frame,"Hardhat rubber suspension rim",rim-Vector3.up*.003f,w*2.15f,.015f,d*2.20f,liner);
            WorldRound(frame,"Hardhat protective brim",rim+new Vector3(0,.007f,.012f),w*2.23f,.016f,d*2.36f,shell);
            CrewEllipsoid(frame,"Rounded impact shell",rim+new Vector3(0,.021f,-.007f),new Vector3(w*1.98f,h*1.42f,d*1.98f),shell);
            CrewEllipsoid(frame,"Forward sun peak",rim+new Vector3(0,.003f,d*.62f),new Vector3(w*1.84f,.031f,d*1.58f),shell);
            CrewEllipsoid(frame,"Reinforced scalp rib",rim+new Vector3(0,h*.36f,-.009f),new Vector3(w*.39f,h*.89f,d*1.71f),shell);
        }
        void BuildTractionCrewCap(Transform frame,Renderer headMesh,Material navy,Material dark,Material accent)
        {
            var center=headMesh?frame.InverseTransformPoint(headMesh.bounds.center):new Vector3(0,1.346f,0);
            var ext=headMesh?headMesh.bounds.extents:new Vector3(.157f,.194f,.151f);
            float w=Mathf.Clamp(ext.x,.130f,.250f),h=Mathf.Clamp(ext.y,.138f,.245f),d=Mathf.Clamp(ext.z,.13f,.24f);
            var band=center+Vector3.up*(h*.55f);
            CrewEllipsoid(frame,"Tailored navy railway cap crown",band+new Vector3(0,.034f,-.020f),new Vector3(w*1.98f,h*.84f,d*1.97f),navy);
            WorldRound(frame,"Fitted railway cap headband",band+Vector3.up*.005f,w*1.90f,.043f,d*1.94f,dark);
            WorldRound(frame,"Fine cap piping",band+Vector3.up*.024f,w*1.94f,.007f,d*1.98f,accent);
            var brim=CrewEllipsoid(frame,"Curved dark peaked visor",band+new Vector3(0,-.013f,d*.68f),new Vector3(w*1.69f,.038f,d*1.59f),dark);
            brim.localRotation=Quaternion.Euler(10f,0,0);
            var badge=WorldRound(frame,"Round railway insignia",band+new Vector3(0,.036f,d*.94f),.041f,.012f,.041f,accent);
            badge.localRotation=Quaternion.Euler(90f,0,0);
        }
        void SpawnStationCrew()
        {
            var asset=Resources.Load<GameObject>("MT_PearlPassengerFinal")
                ??Resources.Load<GameObject>("MT_PearlPassengerPosed");
            if(!asset)return;
            for(int i=0;i<CrewRoleCount;i++){
                if(stationCrew[i]||!crewHired[i])continue;
                var crew=new GameObject();crew.transform.SetParent(transform,false);stationCrew[i]=crew;
                var avatar=Instantiate(asset,crew.transform,false);
                var parts=avatar.GetComponentsInChildren<Transform>(true);
                var skull=System.Array.Find(parts,c=>c.name.StartsWith("Oversized round head"));
                var pair=System.Array.FindAll(parts,c=>c.name.StartsWith("Dark eye"));
                if(skull&&pair.Length==2){
                    var front=Vector3.ProjectOnPlane((pair[0].position+pair[1].position)*.5f-skull.position,Vector3.up);
                    if(front.sqrMagnitude>.0001f)avatar.transform.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(front,Vector3.forward,Vector3.up),Vector3.up)*avatar.transform.rotation;
                }
                crew.name=CrewTitles[i]+" specialist";
                var jacket=Mat(steel.shader,CrewJacketColors[i]);
                var cuffs=Mat(steel.shader,Color.Lerp(CrewJacketColors[i],new Color(.018f,.024f,.026f),.61f));
                var trousers=Mat(steel.shader,new Color(.052f,.082f,.107f));
                var trim=Mat(steel.shader,CrewHelmetColors[i]);
                var reflector=Mat(steel.shader,new Color(.78f,.84f,.73f));
                var leather=Mat(steel.shader,new Color(.095f,.064f,.048f));
                var sole=Mat(steel.shader,new Color(.033f,.037f,.04f));
                var headMesh=skull?skull.GetComponentInChildren<Renderer>(true):null;
                var skin=headMesh&&headMesh.sharedMaterial?headMesh.sharedMaterial:Mat(steel.shader,new Color(.89f,.84f,.76f));
                trim.SetFloat("_Smoothness",.42f);reflector.SetFloat("_Smoothness",.55f);leather.SetFloat("_Smoothness",.24f);
                var frame=PassengerFrame(crew.transform,"Standing work uniform",crew.transform.position,Quaternion.identity);
                foreach(var renderer in avatar.GetComponentsInChildren<Renderer>(true)){
                    string n=renderer.name.ToLowerInvariant();
                    if(n.Contains("seated leg")||n.Contains("slate shoe")||n.Contains("body")||n.Contains("torso")||n.Contains("seated arm")||n.Contains("hip cap")||n.Contains("hand"))renderer.enabled=false;
                }
                CrewEllipsoid(frame,"Work jacket",new Vector3(0,.993f,-.004f),new Vector3(.272f,.468f,.191f),jacket);
                CrewEllipsoid(frame,"Jacket waist",new Vector3(0,.792f,-.005f),new Vector3(.225f,.114f,.172f),cuffs);
                CrewEllipsoid(frame,"High collar",new Vector3(0,1.190f,.003f),new Vector3(.132f,.091f,.116f),cuffs);
                PassengerPart(frame,"Recessed jacket placket",new Vector3(0,.980f,.092f),new Vector3(.014f,.302f,.012f),cuffs);
                for(int s=-1;s<=1;s+=2){
                    int leg=(s+1)/2;
                     var trouser=BuildPearlArm(frame,trousers,"Curved work trousers");
                     PoseCrewTrouser(trouser,s,0f,0f,0f);
                    var boot=PassengerFrame(frame,"Composite safety boot",frame.position,frame.rotation);
                    boot.localPosition=new Vector3(s*.10f,.052f,.055f);
                    CrewEllipsoid(boot,"Rounded rubber outsole",new Vector3(0,-.031f,.020f),new Vector3(.153f,.038f,.245f),sole);
                    CrewEllipsoid(boot,"Rounded steel-toe leather",new Vector3(0,-.003f,.047f),new Vector3(.146f,.079f,.188f),leather);
                    CrewEllipsoid(boot,"Laced ankle upper",new Vector3(0,.042f,-.037f),new Vector3(.124f,.144f,.127f),leather);
                    for(int lace=0;lace<3;lace++) PassengerPart(boot,"Inset boot lace",new Vector3(0,.071f-lace*.013f,.005f+lace*.009f),new Vector3(.065f,.003f,.008f),sole);
                    crewTrousers[i,leg]=trouser;crewBoots[i,leg]=boot;
                     crewSleeves[i,leg]=BuildPearlArm(frame,jacket,"Curved jacket sleeve");
                     crewHands[i,leg]=CrewEllipsoid(frame,"Relaxed hand",Vector3.zero,new Vector3(.059f,.097f,.058f),skin);
                    PoseCrewArms(i,leg,0f);
                    PassengerPart(frame,"Reflective chest strip",new Vector3(s*.068f,1.084f,.078f),new Vector3(.073f,.018f,.012f),reflector).localRotation=Quaternion.Euler(0,s*21f,0);
                    PassengerPart(frame,"Utility pocket flap",new Vector3(s*.064f,.953f,.093f),new Vector3(.069f,.023f,.009f),cuffs).localRotation=Quaternion.Euler(0,s*15f,0);
                }
                PassengerPart(frame,"Work ID tab",new Vector3(.062f,1.130f,.070f),new Vector3(.057f,.029f,.012f),trim);
                if(i==TractionFaultTimer){
                    BuildTractionCrewCap(frame,headMesh,jacket,cuffs,trim);
                    PassengerPart(frame,"Shoulder epaulette",new Vector3(.103f,1.206f,.023f),new Vector3(.076f,.018f,.085f),trim);
                }else BuildCrewHardhat(frame,headMesh,trim,cuffs);
                if(i==0){PassengerPart(frame,"Fuse pouch",new Vector3(-.119f,.845f,.065f),new Vector3(.093f,.104f,.044f),cuffs);WorldLabel(frame,"FUSES",new Vector3(-.119f,.845f,.089f),.012f).color=Color.white;}
                if(i==1){PassengerPart(frame,"Tool belt",new Vector3(0,.797f,.083f),new Vector3(.206f,.034f,.028f),cuffs);PassengerPart(frame,"Insulated tool holster",new Vector3(.123f,.78f,.045f),new Vector3(.057f,.132f,.062f),trim);}
                if(i==2){PassengerPart(frame,"Relay radio",new Vector3(-.101f,1.092f,.086f),new Vector3(.054f,.090f,.039f),cuffs);WorldRound(frame,"Radio antenna",new Vector3(-.111f,1.16f,.091f),.010f,.083f,.010f,trim);}
                if(i==3)for(int s=-1;s<=1;s+=2)CrewEllipsoid(frame,"Reinforced seat-technician knee guard",new Vector3(s*.078f,.463f,.047f),new Vector3(.087f,.105f,.041f),cuffs);
                foreach(var collider in crew.GetComponentsInChildren<Collider>())collider.enabled=false;
                crew.transform.SetPositionAndRotation(CrewHome(i),CrewHomeFacing(i));
            }
        }
        AudioSource railSfx;
        AudioClip[] railAccents;
        float nextRattle, nextPass, joltAge = 3f, passAge = 4f, joltSign, passSide;
        const float HeadHeight = .64f;
        float elapsed, integrity, repair, yaw, pitch, fall;
        int previousSystemFaults;
        static readonly float[] SystemFaultPoints={22f,18f,18f,12f,20f,10f,14f,8f};
        static float SystemFaultImpact(int mask)
        {
            float total=0f;
            for(int i=0;i<SystemFaultPoints.Length;i++)if((mask&(1<<i))!=0)total+=SystemFaultPoints[i];
            return total;
        }
        static float NextSystemIntegrity(float current,int previous,int active,int failures,float dt,float impactScale)
        {
            if(active==0)return 100f;
            float opened=SystemFaultImpact(active & ~previous)*impactScale;
            float repaired=SystemFaultImpact(previous & ~active)*impactScale;
            float drain=failures==1?.56f:failures==2?1.36f:2.6f;
            return Mathf.Clamp(current+repaired-opened-drain*dt,0f,Mathf.Max(0f,100f-SystemFaultImpact(active)*impactScale));
        }
        int nextEvent, cascades;
        bool paused = true, complete, lost;
        GUIStyle title, info, task, footer;
        string message = "Shift starts in Car 01.";
        float messageFor = 7;

        void Start()
        {
            LoadDispatchSave();
            integrity = 100;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            steel = Mat(shader, new Color(.22f,.28f,.33f));
            floor = Mat(shader, new Color(.16f,.19f,.22f));
            seat = Mat(shader, new Color(.24f,.13f,.19f));
            glass = Mat(shader, new Color(.05f,.12f,.18f));
            red = Mat(shader, new Color(.7f,.06f,.085f), true);
            green = Mat(shader, new Color(.12f,.72f,.52f), true);
            neon = Mat(shader, new Color(.34f,.52f,.68f), true);
            railRubber=Mat(shader,new Color(.072f,.08f,.095f));railRubber.SetFloat("_Smoothness",.23f);
            placard=Mat(shader,new Color(.09f,.12f,.15f));placard.SetFloat("_Smoothness",.32f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = CabAmbient;
            RenderSettings.reflectionIntensity = .24f;
            RenderSettings.fog = true; RenderSettings.fogColor = new Color(.02f,.03f,.055f);
            RenderSettings.fogMode = FogMode.Exponential; RenderSettings.fogDensity = .018f;
            carriageKit = Resources.Load<GameObject>("MT_CarriageKit");
            lampProperties = new MaterialPropertyBlock();
            var marker=Resources.Load<Shader>("MT_PanelHighlight");
            if(marker)
            {
                faultOutline=new Material(marker){name="Fault panel white outline",renderQueue=4050};
                faultOutline.SetColor("_Tint",new Color(1f,1f,1f,.98f));
                faultFill=new Material(marker){name="Fault panel yellow face",renderQueue=4060};
                faultFill.SetColor("_Tint",new Color(1f,.76f,.055f,.99f));
            }
            for (int car=0; car<3; car++){BuildCar(car);BuildCarriageFinish(car);}
            BuildStationDoor();
            BuildExtraFaults();
            StyleCarriageSeats();
            BuildPassengerLuggageRacks();
            BuildGhostAnnouncement();
            BuildOverheatingVent();
            ResetFaultTimers();
            for (int c=0;c<2;c++) Cube("Gangway threshold", new Vector3(0,.01f,7+c*14),new Vector3(1.65f,.2f,1.3f),steel);
            var player = new GameObject("Night mechanic");
            player.transform.position = new Vector3(0,.82f,-4.8f);
            motor = player.AddComponent<CharacterController>(); motor.height=1.6f; motor.radius=.26f; motor.stepOffset=.23f;
            var head = new GameObject("First person camera"); head.transform.SetParent(player.transform,false);
            head.transform.localPosition = new Vector3(0,.64f,0); eyes=head.AddComponent<Camera>();
            eyes.fieldOfView=73; eyes.nearClipPlane=.04f; eyes.clearFlags=CameraClearFlags.SolidColor;
            eyes.backgroundColor = new Color(.015f,.025f,.055f); head.AddComponent<AudioListener>();
            BuildNightScore(head.transform);
            torch=head.AddComponent<Light>(); torch.type=LightType.Spot; torch.intensity=4; torch.range=14; torch.spotAngle=60;
            torch.color=new Color(.83f,.90f,1);
            railSfx=head.AddComponent<AudioSource>();railSfx.playOnAwake=false;railSfx.spatialBlend=0;
            railAccents=new[]{MakeRailAccent(0),MakeRailAccent(1),MakeRailAccent(2),MakeRailAccent(3)};
            faultCue=MakeSystemCue(false);restoredCue=MakeSystemCue(true);
            var sweep=new GameObject("Passing trackside light");sweep.transform.SetParent(transform,false);
            passingLight=sweep.AddComponent<Light>();passingLight.type=LightType.Point;passingLight.range=4.8f;
            passingLight.color=new Color(1f,.77f,.52f);passingLight.intensity=0;
            ResetAtmosphere();
            ApplyPlayerAudio();
            SetPause(true);
        }

        static Material Mat(Shader shader, Color c, bool emissive=false)
        {
            var m = new Material(shader); m.color=c;
            if(emissive){m.EnableKeyword("_EMISSION");m.SetColor("_EmissionColor",c*1.35f);}
            return m;
        }
        GameObject Cube(string n, Vector3 p, Vector3 s, Material m, bool solid=true)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name=n;g.transform.SetParent(transform);g.transform.position=p;g.transform.localScale=s;
            g.GetComponent<MeshRenderer>().sharedMaterial=m;
            if(!solid)g.GetComponent<Collider>().enabled=false;
            return g;
        }
        void BuildCar(int id)
        {
            float z=id*14;
            Cube("Car "+(id+1)+" floor",new Vector3(0,-.12f,z),new Vector3(4.5f,.24f,14),floor);
            var trim=Mat(placard.shader,CarColors[id]);
            for(int side=-1;side<=1;side+=2)
            {
                Cube("Aisle runner",new Vector3(side*.62f,.010f,z),new Vector3(.075f,.013f,12.7f),railRubber,false);
                Cube("Carriage waist trim",new Vector3(side*2.038f,.85f,z),new Vector3(.035f,.055f,13.2f),trim,false);
            }
            PaintSign(new Vector3(0,2.29f,z-6.64f),Quaternion.identity,"0"+(id+1)+"   /   "+CarNames[id],.79f,.15f,trim);
            PaintSign(new Vector3(0,2.29f,z+6.64f),Quaternion.Euler(0,180,0),"0"+(id+1)+"   /   "+CarNames[id],.79f,.15f,trim);
            PaintSign(new Vector3(1.70f,1.96f,z+5.68f),Quaternion.Euler(0,90,0),"SERVICE  0"+(id+1),.63f,.127f,trim);
            if(id==0||id==2)
            {
                float stationSide=id==0?-1:1;
                for(int n=0;n<3;n++)Cube(id==0?"Service cabinet vent":"Relay rack vent",new Vector3(-1.986f,1.00f+n*.19f,z+stationSide*5.82f),new Vector3(.065f,.092f,.59f),railRubber,false);
            }
            guideLamps[id]=Cube("Low emergency marker",new Vector3(1.996f,.34f,z+5.68f),new Vector3(.047f,.066f,.32f),red,false).GetComponent<MeshRenderer>();
            guideLamps[id].enabled=false;
            Cube("Ceiling",new Vector3(0,2.85f,z),new Vector3(4.5f,.2f,14),steel);
            for(int side=-1;side<=1;side+=2)
            {
                Cube("Lower wall",new Vector3(side*2.15f,.46f,z),new Vector3(.2f,.92f,14),steel);
                Cube("Upper wall",new Vector3(side*2.15f,2.48f,z),new Vector3(.2f,.67f,14),steel);
                Cube("Dark windows",new Vector3(side*2.17f,1.59f,z),new Vector3(.12f,1.36f,14),glass);
                for(int w=-2;w<=2;w++)
                {
                    Cube("Window post",new Vector3(side*2.06f,1.63f,z+w*2.5f),new Vector3(.16f,1.37f,.14f),steel);
                    if(!carriageKit&&w!=1)
                        Cube("Passenger bench",new Vector3(side*1.61f,.41f,z+w*2.32f),new Vector3(.84f,.45f,.86f),seat);
                }
                foreach(float end in new[]{-6.9f,6.9f})
                    Cube("Bulkhead",new Vector3(side*1.6f,1.37f,z+end),new Vector3(1.27f,2.73f,.22f),steel);
            }
            if(id==0||id==2)Cube("Sealed end",new Vector3(0,1.35f,z+(id==0?-6.9f:6.9f)),new Vector3(1.7f,2.7f,.24f),steel);
            if (carriageKit)
            {
                var detail = Instantiate(carriageKit, transform);
                detail.name = "Car " + (id + 1) + " Blender interior";
                detail.transform.localPosition = new Vector3(0,0,z);
                AttachSeatHardware(detail);
                foreach (var renderer in detail.GetComponentsInChildren<MeshRenderer>())
                    if (renderer.name.StartsWith("Lamp housing",System.StringComparison.OrdinalIgnoreCase) ||
                        renderer.name.StartsWith("Lamp diffuser",System.StringComparison.OrdinalIgnoreCase) ||
                        (renderer.sharedMaterial && renderer.sharedMaterial.name == "MT Warm strip"))
                        renderer.enabled = false;
            }
            var l=new GameObject("Car "+(id+1)+" lights");l.transform.SetParent(transform);l.transform.position=new Vector3(0,2.55f,z);
            var light=l.AddComponent<Light>();light.type=LightType.Point;light.range=8.5f;light.intensity=3.45f;
            light.color=id==1?new Color(.78f,.85f,1):new Color(1,.86f,.69f);lamps[id]=light;
            poweredFill[id] = new Light[4];
            decorativeLamps[id] = new MeshRenderer[4];
            for (int i = 0; i < poweredFill[id].Length; i++)
            {
                float x = (i % 2 == 0 ? -.66f : .66f);
                float lampZ = z + (i < 2 ? -3.15f : 3.15f);
                string suffix = " Car " + (id + 1) + (i % 2 == 0 ? " Left " : " Right ") + (i / 2 + 1);
                var fixture = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                fixture.name = "Round ceiling diffuser" + suffix;
                fixture.transform.SetParent(transform, false);
                 WorldRound(transform,"Flush ceiling mounting ring"+suffix,new Vector3(x,2.739f,lampZ),.425f,.035f,.425f,steel);
                 fixture.transform.position = new Vector3(x, 2.723f, lampZ);
                fixture.transform.localScale = new Vector3(.38f, .022f, .38f);
                fixture.GetComponent<Collider>().enabled = false;
                var renderer = fixture.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = neon;
                decorativeLamps[id][i] = renderer;

                var fill = new GameObject("Powered ceiling wash" + suffix).transform;
                fill.SetParent(transform, false);
                fill.position = new Vector3(x, 2.60f, lampZ);
                var wash = fill.gameObject.AddComponent<Light>();
                wash.type = LightType.Point;
                wash.range = 3.65f;
                wash.color = Color.Lerp(light.color, new Color(1f, .96f, .89f), .54f);
                wash.intensity = 2.4f;
                poweredFill[id][i] = wash;
            }
            SetDecorativeLights(id, false);
            panels[id]=Cube(Names[id],new Vector3(1.88f,1.43f,z+5.68f),new Vector3(.27f,.8f,.55f),steel).transform;
            indicators[id]=Cube("Recessed status pilot",new Vector3(1.727f,1.608f,z+5.84f),new Vector3(.012f,.026f,.035f),green,false).GetComponent<MeshRenderer>();
            BuildIdleCabinet(id);
            BuildPanelHighlight(id);
        }

        void AttachSeatHardware(GameObject detail)
        {
            foreach(var renderer in detail.GetComponentsInChildren<MeshRenderer>())
            {
                if(renderer.name.StartsWith("Aisle armrest",System.StringComparison.OrdinalIgnoreCase))
                {
                    renderer.enabled=false;
                    continue;
                }
                if(!renderer.name.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase))continue;
                var b=renderer.bounds;var c=b.center;
                float floorToSeat=b.min.y;
                float blockHeight=Mathf.Max(.35f,b.max.y);
                var collision=Cube("Seat collision",new Vector3(c.x,blockHeight*.5f,c.z),new Vector3(b.size.x,blockHeight,b.size.z),seat);
                collision.GetComponent<MeshRenderer>().enabled=false;
                Cube("Under-seat metal frame",new Vector3(c.x,floorToSeat-.032f,c.z),new Vector3(b.size.x*.87f,.068f,b.size.z*.85f),steel,false);
                float supportHeight=floorToSeat-.053f;
                for(int s=-1;s<=1;s+=2)
                {
                    Cube("Seat pedestal",new Vector3(c.x,supportHeight*.5f,c.z+s*b.extents.z*.59f),new Vector3(.095f,supportHeight+.004f,.103f),steel,false);
                    float armZ=c.z+s*(b.extents.z-.053f);
                    float postX=c.x+Mathf.Sign(c.x)*.075f,armHeight=b.max.y+.129f;
                    Cube("Armrest upright",new Vector3(postX,b.max.y+.063f,armZ),new Vector3(.052f,.151f,.051f),steel,false);
                    Cube("Padded side armrest",new Vector3(c.x,armHeight,armZ),new Vector3(b.size.x*.70f,.050f,.057f),railRubber,false);
                }
            }
        }
        readonly Transform[] idleCabinets=new Transform[3];
        void BuildIdleCabinet(int id)
        {
            EnsureWorldMaterials();
            var cabinet=WorldAnchor(transform,"Service enclosure detail "+Names[id],transform.InverseTransformPoint(panels[id].position));
            idleCabinets[id]=cabinet;
            cabinet.rotation=Quaternion.LookRotation(Vector3.left,Vector3.up);
            WorldSolid(cabinet,"Graphite cover",new Vector3(0,0,.115f),new Vector3(.50f,.74f,.042f),worldBody);
            WorldSolid(cabinet,"Recessed service tag",new Vector3(0,.27f,.137f),new Vector3(.332f,.079f,.007f),worldDark);
            WorldLabel(cabinet,Names[id].ToUpperInvariant(),new Vector3(0,.271f,.143f),.027f);
            foreach(float edge in new[]{-.216f,.216f})
            {
                WorldSolid(cabinet,"Rolled enclosure edge",new Vector3(edge,0,.139f),new Vector3(.017f,.66f,.014f),worldMetal);
                for(int n=0;n<3;n++) WorldSolid(cabinet,"Stamped ventilation slot",new Vector3(edge*.52f,-.176f-n*.038f,.140f),new Vector3(.146f,.015f,.008f),worldDark);
            }
            WorldSolid(cabinet,"Amber service warning",new Vector3(0,-.31f,.139f),new Vector3(.28f,.020f,.010f),worldAmber);
        }
        void BuildPanelHighlight(int id)
        {
            if(!faultFill||!faultOutline)return;
            var panel=panels[id];var size=panel.localScale;
            var marker=new GameObject("Fault highlight car "+(id+1));marker.transform.SetParent(transform,false);
            var border=Cube("White fault outline",panel.position,size+new Vector3(.045f,.055f,.055f),faultOutline,false);
            var fill=Cube("Yellow fault panel",panel.position,size*1.01f,faultFill,false);
            foreach(var item in new[]{border,fill})
            {
                item.transform.SetParent(marker.transform,true);
                var mr=item.GetComponent<MeshRenderer>();mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows=false;mr.allowOcclusionWhenDynamic=false;
            }
            marker.SetActive(false);panelHighlights[id]=marker;
        }

        // Opaque enamel print: each side has its own correctly oriented face.
        static readonly string GlyphChars = "0123/ABCEGHIJLNOPRSTUVYDF4";
        static readonly string[] GlyphRows = {
            "EHHHHHE","4C4444E","EH1248V","U1211HE","112488G",
            "EHHVHHH","UHHUHHU","FGGGGGF","VGGUGGV","FGGNHHF",
            "HHHVHHH","E44444E","72222IC","GGGGGGV","HPLJHHH",
            "EHHHHHE","UHHUGGG","UHHUKIH","FGGE11U","V444444",
            "HHHHHHE","HHHHHA4","HHA4444","UHHHHHU","VGGUGGG","26AIV22"
        };
        void PaintSign(Vector3 pos, Quaternion facing, string words, float width, float height, Material trim)
        {
            var backing=Cube("Carriage placard",pos,new Vector3(width,height,.027f),trim,false);
            backing.transform.rotation=facing;
            const int w=256,h=64,p=2;
            var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
            tex.name="Enamel ink "+words;tex.wrapMode=TextureWrapMode.Clamp;tex.filterMode=FilterMode.Bilinear;
            var pixels=new Color32[w*h];
            Color32 face=Color.Lerp(trim.color,new Color(.82f,.81f,.72f),.25f);
            Color32 edge=Color.Lerp(trim.color,Color.black,.30f);
            Color32 ink=new Color32(20,29,33,255);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
                pixels[y*w+x]=x<4||x>=w-4||y<5||y>=h-5?edge:face;
            int first=(w-words.Length*6*p+p)/2;
            for(int c=0;c<words.Length;c++)
            {
                int g=GlyphChars.IndexOf(words[c]);
                if(g<0)continue;
                for(int row=0;row<7;row++)
                {
                    char a=GlyphRows[g][row];
                    int bits=a<='9'?a-'0':a-'A'+10;
                    for(int col=0;col<5;col++)if((bits&(1<<(4-col)))!=0)
                        for(int dy=0;dy<3;dy++)for(int dx=0;dx<p;dx++)
                            pixels[(21+(6-row)*3+dy)*w+first+(c*6+col)*p+dx]=ink;
                }
            }
            tex.SetPixels32(pixels);tex.Apply(false,true);
            var shader=Shader.Find("Universal Render Pipeline/Unlit")??Shader.Find("Unlit/Texture");
            var print=new Material(shader){name="Opaque print "+words};
            if(print.HasProperty("_BaseMap"))print.SetTexture("_BaseMap",tex);
            else print.mainTexture=tex;
            if(print.HasProperty("_Cull"))print.SetFloat("_Cull",2);
            var mesh=new Mesh{name="Opaque placard face"};
            float aW=width*.497f,aH=height*.497f;
            mesh.vertices=new[]{new Vector3(-aW,-aH,0),new Vector3(-aW,aH,0),new Vector3(aW,aH,0),new Vector3(aW,-aH,0)};
            mesh.uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right};
            mesh.triangles=new[]{0,1,2,0,2,3};mesh.RecalculateNormals();
            for(int side=0;side<2;side++)
            {
                var plane=new GameObject("Plaque face "+words+" / "+side);
                plane.transform.SetParent(transform,false);
                var rotation=facing*Quaternion.Euler(0,side*180,0);
                plane.transform.SetPositionAndRotation(pos+rotation*Vector3.back*.0146f,rotation);
                plane.AddComponent<MeshFilter>().sharedMesh=mesh;
                plane.AddComponent<MeshRenderer>().sharedMaterial=print;
            }
        }
        readonly GameObject[] passengerRigs=new GameObject[PassengerCapacity];
        bool passengerCarSeen, passengerMoved;
        readonly Transform[][] passengerEyes=new Transform[PassengerCapacity][];
        readonly Vector3[][] eyeRestScale=new Vector3[PassengerCapacity][];
        readonly Vector3[][] eyeUpAxis=new Vector3[PassengerCapacity][];
        readonly MeshRenderer[] passengerSmiles=new MeshRenderer[PassengerCapacity];
        readonly GameObject[] passengerSurprised=new GameObject[PassengerCapacity];
        readonly Transform[] passengerProps=new Transform[PassengerCapacity], passengerPages=new Transform[PassengerCapacity];
        sealed class PhonePose
        {
            public Transform frame,palm,finger,middle,swipeThumb,holdingPalm;
            public PearlArmCurve swipeSleeve,holdingSleeve;
            public Vector3 shoulder, wristRest, side, gripPoint;
            public Quaternion phoneRotation;
            public float gripEdge,upperLength,lowerLength;
        }
        readonly PhonePose[] phonePoses=new PhonePose[PassengerCapacity];
        readonly Transform[] passengerScreens=new Transform[PassengerCapacity];
        readonly Transform[][] passengerBrows=new Transform[PassengerCapacity][];
        readonly GameObject[] passengerFrowns=new GameObject[PassengerCapacity];
        const float SeatedPassengerY=.025f;
        float passengerStress;
        Transform PassengerPart(Transform parent,string label,Vector3 position,Vector3 size,Material mat)
        {
            var item=GameObject.CreatePrimitive(PrimitiveType.Cube);
            item.name=label;
            Destroy(item.GetComponent<Collider>());
            item.GetComponent<MeshRenderer>().sharedMaterial=mat;
            var part=item.transform;
            part.SetParent(parent,false);part.localPosition=position;part.localScale=size;
            return part;
        }
        Transform PassengerFrame(Transform parent,string label,Vector3 position,Quaternion rotation)
        {
            var part=new GameObject(label).transform;
            part.SetPositionAndRotation(position,rotation);
            part.SetParent(parent,true);
            return part;
        }
        void BuildPassengerActivity(int i,Transform rig,Transform head,Transform[] hands,Transform[] eyePair,Vector3 front,Material phone,Material screen,Material cover,Material paper,Material ink,bool reading)
        {
            if(hands.Length==2){
                var a=hands[0].GetComponent<Renderer>().bounds.center;
                var b=hands[1].GetComponent<Renderer>().bounds.center;
                var gripSide=Vector3.ProjectOnPlane(b-a,Vector3.up).normalized;
                var center=reading?(a+b)*.5f+Vector3.up*.154f+front*.016f:a+gripSide*.034f+Vector3.up*.133f+front*.041f;
                var prop=PassengerFrame(rig,reading?"Open paperback":"Handheld phone",center,Quaternion.LookRotation(front,Vector3.up)*Quaternion.Euler(reading?-17:-29,0,0));
                if(!reading)BuildPhonePose(i,rig,prop,hands[0],hands[1],a,b,front);
                passengerProps[i]=prop;
                if(reading){
                    PassengerPart(prop,"Burgundy cover",Vector3.zero,new Vector3(.343f,.018f,.225f),cover);
                    for(int side=-1;side<=1;side+=2){
                        PassengerPart(prop,"Paper stack",new Vector3(side*.081f,.012f,0),new Vector3(.157f,.014f,.205f),paper);
                        for(int row=0;row<5;row++)
                            PassengerPart(prop,"Printed line",new Vector3(side*.081f,.020f,.055f-row*.024f),new Vector3(row==4?.078f:.108f,.002f,.003f),ink);
                    }
                    var leaf=new GameObject("Turning page hinge").transform;
                    leaf.SetParent(prop,false);leaf.localPosition=new Vector3(0,.026f,0);
                    passengerPages[i]=leaf;
                    PassengerPart(leaf,"Turning sheet",new Vector3(.077f,0,0),new Vector3(.154f,.004f,.200f),paper);
                     PrintTurningSheet(leaf);
                    leaf.gameObject.SetActive(false);
                }else{
                    PassengerPart(prop,"Phone body",Vector3.zero,new Vector3(.078f,.012f,.142f),phone);
                    PassengerPart(prop,"Lit phone display",new Vector3(0,.007f,0),new Vector3(.064f,.003f,.117f),screen);
                    passengerScreens[i]=PassengerPart(prop,"Scrolling phone content",new Vector3(0,.010f,0),new Vector3(.044f,.002f,.032f),paper);
                    var glow=new GameObject("Phone screen glow").AddComponent<Light>();
                    glow.transform.SetParent(prop,false);
                    glow.transform.localPosition=new Vector3(0,.026f,0);
                    glow.type=LightType.Point;glow.range=.76f;glow.intensity=.72f;
                    glow.color=new Color(.32f,.69f,1f);glow.shadows=LightShadows.None;
                }
            }
            if(eyePair.Length==2){
                var mat=eyePair[0].GetComponent<Renderer>().sharedMaterial;
                var frame=PassengerFrame(head,"Expression frame",(eyePair[0].position+eyePair[1].position)*.5f,Quaternion.LookRotation(front,Vector3.up));
                passengerBrows[i]=new Transform[2];
                for(int e=0;e<2;e++){
                    var eye=eyePair[e].GetComponent<Renderer>();
                    Vector3 pos=frame.InverseTransformPoint(eye.bounds.center+Vector3.up*.060f+front*.013f);
                    passengerBrows[i][e]=PassengerPart(frame,"Expressive brow",pos,new Vector3(.055f,.012f,.016f),mat);
                    passengerBrows[i][e].gameObject.SetActive(false);
                }
                if(passengerSmiles[i]){
                    var p=PassengerFrame(head,"Passenger frown",passengerSmiles[i].bounds.center+front*.010f,Quaternion.LookRotation(front,Vector3.up));
                    passengerFrowns[i]=p.gameObject;
                    PassengerPart(p,"Left frown",new Vector3(-.017f,0,0),new Vector3(.039f,.011f,.013f),mat).localRotation=Quaternion.Euler(0,0,22);
                    PassengerPart(p,"Right frown",new Vector3(.017f,0,0),new Vector3(.039f,.011f,.013f),mat).localRotation=Quaternion.Euler(0,0,-22);
                    p.gameObject.SetActive(false);
                }
            }
        }
        Transform SkinPart(Transform parent,string label,PrimitiveType shape,Material skin)
        {
            var a=GameObject.CreatePrimitive(shape);a.name=label;
            Destroy(a.GetComponent<Collider>());
            a.GetComponent<Renderer>().sharedMaterial=skin;
            a.transform.SetParent(parent,false);return a.transform;
        }
        void BuildPhonePose(int i,Transform rig,Transform phone,Transform originalGrip,Transform originalHand,Vector3 grip,Vector3 free,Vector3 front)
        {
            var handMesh=originalHand.GetComponent<Renderer>();
            var skin=handMesh.sharedMaterial;
            var suffix=originalHand.name.Substring("Rounded hand".Length);
            var oldArm=System.Array.Find(rig.GetComponentsInChildren<Renderer>(true),r=>r.name=="Soft seated arm"+suffix);
            if(oldArm)oldArm.enabled=false;
            handMesh.enabled=false;
            var frame=PassengerFrame(rig,"Phone arm skeleton",rig.position,Quaternion.LookRotation(front,Vector3.up));
            var p=new PhonePose();phonePoses[i]=p;p.frame=frame;
            var localHand=frame.InverseTransformPoint(free);
            var holderSuffix=originalGrip.name.Substring("Rounded hand".Length);
            var heldArm=System.Array.Find(rig.GetComponentsInChildren<Renderer>(true),r=>r.name=="Soft seated arm"+holderSuffix);
            if(heldArm)heldArm.enabled=false;
            var oldGrip=originalGrip.GetComponent<Renderer>();if(oldGrip)oldGrip.enabled=false;
            p.holdingSleeve=BuildPearlArm(frame,skin,"Curved phone-holding arm");
            p.holdingPalm=SkinPart(frame,"Phone holding palm",PrimitiveType.Sphere,skin);
            p.holdingPalm.localScale=new Vector3(.067f,.048f,.079f);
            float direction=Mathf.Sign(localHand.x);
            p.side=new Vector3(direction,0,0);
            p.shoulder=new Vector3(direction*.107f,1.077f,-.020f);
            p.wristRest=localHand+new Vector3(direction*.007f,.014f,-.024f);
            p.upperLength=.233f;p.lowerLength=.222f;
             p.swipeSleeve=BuildPearlArm(frame,skin,"Curved swiping arm");
            p.palm=SkinPart(frame,"Swiping palm",PrimitiveType.Sphere,skin);
            p.palm.localScale=new Vector3(.050f,.028f,.068f);
            p.finger=SkinPart(frame,"Touchscreen index finger",PrimitiveType.Capsule,skin);
            p.middle=SkinPart(frame,"Swiping hand middle finger",PrimitiveType.Capsule,skin);
            p.swipeThumb=SkinPart(frame,"Swiping hand thumb",PrimitiveType.Capsule,skin);
            p.gripEdge=Mathf.Sign(phone.InverseTransformPoint(grip).x)*.036f;
            p.gripPoint=frame.InverseTransformPoint(phone.TransformPoint(new Vector3(p.gripEdge,0,0)));
            p.phoneRotation=Quaternion.Inverse(frame.rotation)*phone.rotation;
            var thumb=SkinPart(phone,"Holding thumb",PrimitiveType.Sphere,skin);
            thumb.localPosition=new Vector3(p.gripEdge*.95f,.010f,-.016f);
            thumb.localScale=new Vector3(.021f,.020f,.038f);
            float gripSign=Mathf.Sign(p.gripEdge);
            var gripIndex=SkinPart(phone,"Holding index finger",PrimitiveType.Capsule,skin);
            var gripMiddle=SkinPart(phone,"Holding middle finger",PrimitiveType.Capsule,skin);
            PoseSkinSegment(gripIndex,new Vector3(gripSign*.045f,-.020f,.017f),new Vector3(gripSign*.025f,-.008f,.025f),.015f);
            PoseSkinSegment(gripMiddle,new Vector3(gripSign*.046f,-.022f,.036f),new Vector3(gripSign*.027f,-.010f,.042f),.014f);
            TickPhonePose(i,phone,1,0f);
        }
        static void PoseSkinSegment(Transform mesh,Vector3 start,Vector3 end,float thickness)
        {
            var delta=end-start;float length=delta.magnitude;
            mesh.localPosition=(start+end)*.5f;
            if(length>.0001f)mesh.localRotation=Quaternion.FromToRotation(Vector3.up,delta/length);
            mesh.localScale=new Vector3(thickness,(length+thickness*.64f)*.5f,thickness);
        }
        void TickPhonePose(int i,Transform phone,float focus,float now)
        {
            var p=phonePoses[i];if(p==null)return;
            var rotation=p.phoneRotation*Quaternion.Euler(Mathf.Sin(now*1.12f+i)*1.6f,0f,Mathf.Sin(now*.73f+i)*1.25f);
            phone.rotation=p.frame.rotation*rotation;
            phone.position=p.frame.TransformPoint(p.gripPoint-rotation*new Vector3(p.gripEdge,0,0));
            var grip=p.frame.InverseTransformPoint(phone.TransformPoint(new Vector3(p.gripEdge*1.16f,-.020f,-.011f)));
            float gripSide=-Mathf.Sign(p.side.x);
            var holdShoulder=new Vector3(gripSide*.107f,1.077f,-.020f);
            var holdElbow=Vector3.Lerp(holdShoulder,grip,.54f)+new Vector3(gripSide*.059f,-.092f,-.019f);
            var holdWrist=Vector3.Lerp(grip,holdElbow,.115f);
            FitPearlArm(p.holdingSleeve,holdShoulder,holdElbow,holdWrist,.039f,.026f);
            p.holdingPalm.localPosition=grip;
            p.holdingPalm.rotation=phone.rotation;
            float cycle=Mathf.Repeat(now+i*1.61f,5.25f+i*.41f);
            float engage=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.48f,1.31f,cycle))*(1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(2.40f,3.10f,cycle)))*focus;
            float swipe=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.48f,2.01f,cycle));
            float lift=.009f+.012f*(1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.31f,1.49f,cycle)));
            var target=p.frame.InverseTransformPoint(phone.TransformPoint(new Vector3(-p.gripEdge*.32f,lift,Mathf.Lerp(-.032f,.037f,swipe))));
            // Let the index finger make the stroke; the wrist only follows by a few millimetres.
            var wristTarget=p.frame.InverseTransformPoint(phone.TransformPoint(new Vector3(-p.gripEdge*1.12f,.045f,-.027f)));
            wristTarget+=p.side*.024f+Vector3.forward*(swipe-.5f)*.017f;
            var wrist=Vector3.Lerp(p.wristRest,wristTarget,engage);
            var axis=wrist-p.shoulder;float distance=Mathf.Max(.001f,axis.magnitude);axis/=distance;
            distance=Mathf.Min(distance,p.upperLength+p.lowerLength-.008f);
            wrist=p.shoulder+axis*distance;
            float along=(p.upperLength*p.upperLength-p.lowerLength*p.lowerLength+distance*distance)/(2*distance);
            float bend=Mathf.Sqrt(Mathf.Max(0,p.upperLength*p.upperLength-along*along));
            var hint=Vector3.ProjectOnPlane(p.side*.58f+Vector3.down*.68f+Vector3.back*.32f,axis).normalized;
            var elbow=p.shoulder+axis*along+hint*bend;
             FitPearlArm(p.swipeSleeve,p.shoulder,elbow,wrist,.035f,.023f);
            var handDirection=Vector3.Slerp((wrist-elbow).normalized,(target-wrist).normalized,engage*.92f);
            var palm=wrist+handDirection*.024f;
            p.palm.localPosition=palm;
            p.palm.localRotation=Quaternion.LookRotation(handDirection,Vector3.up);
            var toe=palm+handDirection*.023f;
            var natural=toe+handDirection*.022f+Vector3.down*.006f;
            var tip=Vector3.MoveTowards(toe,Vector3.Lerp(natural,target,engage),.066f);
            PoseSkinSegment(p.finger,toe,tip,.019f);
            // Keep the index on its original swipe track; the other two fingers follow the palm.
            var outer=Vector3.ProjectOnPlane(p.side,handDirection).normalized;
            if(outer.sqrMagnitude<.01f)outer=Vector3.Cross(Vector3.up,handDirection).normalized;
            var handUp=Vector3.ProjectOnPlane(Vector3.up,handDirection).normalized;
            var middleBase=palm+handDirection*.017f+outer*.017f;
            var middleTip=middleBase+handDirection*(.024f+.008f*engage)+outer*.004f-handUp*.013f;
            PoseSkinSegment(p.middle,middleBase,middleTip,.016f);
            var thumbBase=palm-handDirection*.001f-outer*.016f;
            var thumbTip=thumbBase+handDirection*.019f-outer*.016f-handUp*.006f;
            PoseSkinSegment(p.swipeThumb,thumbBase,thumbTip,.019f);
            var feed=passengerScreens[i];if(feed)feed.localPosition=new Vector3(0f,.010f,Mathf.Lerp(.022f,-.031f,swipe)*engage);
        }
        System.Collections.Generic.List<Vector3> BuildStationSeats()
        {
            var byCar=new System.Collections.Generic.List<Vector3>[3];
            for(int car=0;car<3;car++)byCar[car]=new System.Collections.Generic.List<Vector3>();
            foreach(var r in GetComponentsInChildren<MeshRenderer>()){
                if(!r.enabled||r.transform.IsChildOf(fallbackSeatRig)||
                    !(r.name.StartsWith("Seat cushion",System.StringComparison.OrdinalIgnoreCase)||r.name=="Passenger bench"))continue;
                var c=r.bounds.center;var car=CurrentCar(c.z);
                byCar[car].Add(new Vector3(c.x,SeatedPassengerY,c.z));
            }
            for(int car=0;car<3;car++){
                int k=car;
                byCar[car].Sort((a,b)=>{
                    float dx=Mathf.Abs(a.z-k*14f+.04f)-Mathf.Abs(b.z-k*14f+.04f);
                    if(Mathf.Abs(dx)>.01f)return dx<0?-1:1;
                    return a.x.CompareTo(b.x);
                });
            }
            var ordered=new System.Collections.Generic.List<Vector3>();
            var order=new[]{0,2,1};var row=new int[3];
            while(ordered.Count<PassengerCapacity){
                bool found=false;
                foreach(int car in order){
                    while(row[car]<byCar[car].Count){
                        var pick=byCar[car][row[car]++];
                        if(ordered.Exists(p=>Mathf.Abs(p.z-pick.z)<.64f&&(Mathf.Sign(p.x)==Mathf.Sign(pick.x)||(!hardMode&&car==1&&ordered.Count>=3&&Mathf.Abs(ordered[2].z-pick.z)<.64f))))continue;
                        ordered.Add(pick);found=true;break;
                    }
                    if(ordered.Count>=PassengerCapacity)break;
                }
                if(!found)break;
            }
            return ordered;
        }
        void SpawnPassengers()
        {
            var seats=BuildStationSeats();
            shiftPassengerCount=Mathf.Min(seats.Count,Mathf.Min(PassengerCapacity,hardMode?PassengerCapacity:1+2*shiftLevel));
            if(shiftPassengerCount<=0||passengerRigs[shiftPassengerCount-1])return;
            var asset=Resources.Load<GameObject>("MT_PearlPassengerFinal")
                ??Resources.Load<GameObject>("MT_PearlPassengerPosed");
            if(!asset)return;
            var shader=steel.shader;
            var phone=Mat(shader,new Color(.035f,.055f,.067f));
            var screen=Mat(shader,new Color(.10f,.41f,.59f),true);
            var cover=Mat(shader,new Color(.33f,.065f,.08f));
            var paper=Mat(shader,new Color(.91f,.86f,.69f));
            var ink=Mat(shader,new Color(.21f,.19f,.17f));
            var carSeatOrder=new int[3];
            for(int i=0;i<shiftPassengerCount;i++)
            {
                int car=CurrentCar(seats[i].z), localSeat=carSeatOrder[car]++;
                bool reading=(localSeat&1)==((car+shiftLevel+(localSeat>>1))&1);
                if(passengerRigs[i])continue;
                var rig=Instantiate(asset,transform);
                passengerRigs[i]=rig;
                rig.name="Pearl Passenger "+(i+1);
                var children=rig.GetComponentsInChildren<Transform>(true);
                var skull=System.Array.Find(children,c=>c.name.StartsWith("Oversized round head"));
                var eyes=System.Array.FindAll(children,c=>c.name.StartsWith("Dark eye"));
                var mouth=System.Array.Find(children,c=>c.name.StartsWith("Small curved mouth"));
                if(skull&&eyes.Length==2)
                {
                    var eyeMid=(eyes[0].position+eyes[1].position)*.5f;
                    var face=Vector3.ProjectOnPlane(eyeMid-skull.position,Vector3.up).normalized;
                    var towardAisle=seats[i].x<0?Vector3.right:Vector3.left;
                    if(face.sqrMagnitude>.5f)
                        rig.transform.rotation=Quaternion.AngleAxis(Vector3.SignedAngle(face,towardAisle,Vector3.up),Vector3.up)*rig.transform.rotation;
                    var head=new GameObject("Passenger head rig").transform;
                    head.SetParent(rig.transform,false);
                    head.position=skull.position;head.rotation=rig.transform.rotation;
                    skull.SetParent(head,true);
                    foreach(var eye in eyes)eye.SetParent(head,true);
                    passengerEyes[i]=eyes;
                    eyeRestScale[i]=new Vector3[2];eyeUpAxis[i]=new Vector3[2];
                    for(int e=0;e<2;e++){eyeRestScale[i][e]=eyes[e].localScale;eyeUpAxis[i][e]=eyes[e].InverseTransformDirection(Vector3.up);}
                    if(mouth)
                    {
                        mouth.SetParent(head,true);
                        passengerSmiles[i]=mouth.GetComponent<MeshRenderer>();
                        if(passengerSmiles[i])
                        {
                            var oval=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                            oval.name="Passenger startled mouth";oval.GetComponent<Collider>().enabled=false;
                            // Set the mouth's world size before parenting under the FBX rig.
                            oval.transform.SetPositionAndRotation(passengerSmiles[i].bounds.center+towardAisle*.010f,Quaternion.LookRotation(towardAisle,Vector3.up));
                            oval.transform.localScale=new Vector3(.057f,.079f,.026f);
                            oval.transform.SetParent(head,true);
                            oval.GetComponent<MeshRenderer>().sharedMaterial=passengerSmiles[i].sharedMaterial;
                            oval.SetActive(false);passengerSurprised[i]=oval;
                        }
                    }
                    passengerHeads[i]=head;
                    var tilt=Quaternion.AngleAxis(i==0?4:i==1?-8:10,Vector3.up);
                    idleHeads[i]=tilt*head.rotation;head.rotation=idleHeads[i];
                if(passengerHeads[i]){
                    var hands=System.Array.FindAll(children,c=>c.name.StartsWith("Rounded hand"));
                    BuildPassengerActivity(i,rig.transform,passengerHeads[i],hands,eyes,seats[i].x<0?Vector3.right:Vector3.left,phone,screen,cover,paper,ink,reading);
                }
                }
                rig.transform.position=seats[i];
                foreach(var collider in rig.GetComponentsInChildren<Collider>())collider.enabled=false;
            }
        }
        void SwitchPassengerSeat(float side)
        {
            var rig=passengerRigs[2];if(!rig)return;
            if(Mathf.Sign(rig.transform.position.x)==side)return;
            var p=rig.transform.position;rig.transform.position=new Vector3(side*Mathf.Abs(p.x),p.y,p.z);
            var turn=Quaternion.AngleAxis(180,Vector3.up);rig.transform.rotation=turn*rig.transform.rotation;
            idleHeads[2]=turn*idleHeads[2];
        }
        void TickPassengers(float dt)
        {
            float z=motor.transform.position.z;
            if(z>=7&&z<=21)passengerCarSeen=true;
            if(!hardMode&&passengerCarSeen&&!passengerMoved&&seatDismount!=2&&down[1]&&(z<5.7f||z>22.3f))
            {
                SwitchPassengerSeat(1);passengerMoved=true;
            }
            int failures=(down[0]?1:0)+(down[1]?1:0)+(down[2]?1:0);
            float sharedPressure=failures*.13f+(100-integrity)*.0034f+passengerStress;
            passengerStress=Mathf.Max(0,passengerStress-dt*.043f);
            for(int i=0;i<passengerHeads.Length;i++)
            {
                if(BoardingPassenger(i)||IsHardWaitingRider(i))continue;
                var head=passengerHeads[i];if(!head)continue;
                bool dismounted=TickSeatPassenger(i,dt);
                bool pocket=!dismounted&&TickPassengerPocket(i,dt);
                float bounceT=joltAge-i*.018f;
                float hop=bounceT<0?0:bounceT<.37f?Mathf.Sin(Mathf.PI*bounceT/.37f)*.135f:
                    bounceT<.52f?Mathf.Sin(Mathf.PI*(bounceT-.37f)/.15f)*.027f:0f;
                var passengerRig=passengerRigs[i].transform;
                int riderCar=CurrentCar(passengerRig.position.z);
                float pressure=Mathf.Clamp01(sharedPressure+(down[riderCar]?.28f:0f)
                    +(riderCar==seatLookCar&&seatStage!=SeatRepairStage.Secured?.16f:0f));
                if(!dismounted){var seatPosition=passengerRig.position;seatPosition.y=SeatedPassengerY+hop;passengerRig.position=seatPosition;}
                float shock=bounceT<0?0:1-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.47f,2.13f,bounceT));
                bool rattleFace=shock>.18f;
                var toPlayer=motor.transform.position-head.position;toPlayer.y=0;
                var neutral=head.position.x<0?Vector3.right:Vector3.left;
                float distance=toPlayer.magnitude;
                float gap=Mathf.Clamp(Vector3.SignedAngle(neutral,toPlayer,Vector3.up),-24,24);
                float watch=distance<3.1f&&Vector3.Dot(neutral,toPlayer)>.15f?Mathf.Lerp(.30f,1f,pressure):0;
                float angle=gap*watch+Mathf.Sin(elapsed*.67f+i*2.7f)*(1.5f+pressure*2.5f);
                float focus=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.30f,.65f,pressure));
                float nod=(passengerPages[i]?11f:15f)*focus*(1-watch*.7f)-pressure*4f;
                var pose=Quaternion.AngleAxis(nod,Vector3.Cross(Vector3.up,neutral))*Quaternion.AngleAxis(angle,Vector3.up)*idleHeads[i];
                var activity=passengerProps[i];
                var eyePair=passengerEyes[i];
                if(!pocket&&activity&&eyePair!=null&&eyePair.Length==2){
                    var eyeCenter=(eyePair[0].position+eyePair[1].position)*.5f;
                    var towardProp=activity.position-eyeCenter;
                    if(towardProp.sqrMagnitude>.0001f){
                        if(!passengerPages[i]){
                            var horizontal=Vector3.ProjectOnPlane(towardProp,Vector3.up);
                            towardProp.y=Mathf.Max(towardProp.y,-horizontal.magnitude*.46f);
                        }
                        var readingPose=Quaternion.FromToRotation(neutral,towardProp.normalized)*idleHeads[i];
                        pose=Quaternion.Slerp(pose,readingPose,(1f-shock)*(1f-watch*.2f));
                    }
                }
                bool watchingSeat=elapsed<seatLookUntil&&riderCar==seatLookCar;
                var displacedSeat=seatStage==SeatRepairStage.Fallen&&seatFaultRig?seatFaultRig.position+Vector3.up*.39f:seatLookPoint;
                var glance=dismounted?(motor.transform.position+Vector3.up*.54f-head.position):(displacedSeat-head.position);
                if((watchingSeat||dismounted)&&glance.sqrMagnitude>.0001f)
                    pose=Quaternion.FromToRotation(neutral,glance.normalized)*idleHeads[i];
                var headTarget=Quaternion.AngleAxis(-12f*shock,Vector3.Cross(Vector3.up,neutral))*pose;
                head.rotation=Quaternion.Slerp(head.rotation,headTarget,dt<=0?1f:1-Mathf.Exp(-(rattleFace?10f:4.5f)*dt));
                float phase=Mathf.Repeat(elapsed+.32f+i*1.71f,4.3f+i*.71f);
                float blink=phase<.15f?1-.91f*Mathf.Sin(phase*Mathf.PI/.15f):1;
                bool reacting=rattleFace||watchingSeat||pressure>(i%3==2?.39f:.46f);
                bool afraid=rattleFace||watchingSeat||reacting&&i%3==2&&pressure>.58f;
                bool annoyed=reacting&&!afraid;
                for(int e=0;e<2;e++)
                {
                    var eye=passengerEyes[i][e];var scale=eyeRestScale[i][e];var axis=eyeUpAxis[i][e];
                    if(Mathf.Abs(axis.x)>=Mathf.Abs(axis.y)&&Mathf.Abs(axis.x)>=Mathf.Abs(axis.z))scale.x*=blink*(afraid?1.18f:annoyed?.72f:1f);
                    else if(Mathf.Abs(axis.y)>=Mathf.Abs(axis.z))scale.y*=blink*(afraid?1.18f:annoyed?.72f:1f);
                    else scale.z*=blink*(afraid?1.18f:annoyed?.72f:1f);
                    eye.localScale=scale;
                }
                bool open=rattleFace||afraid&&pressure>.58f;
                if(passengerSurprised[i])passengerSurprised[i].SetActive(open);
                if(passengerFrowns[i])passengerFrowns[i].SetActive(annoyed);
                if(passengerSmiles[i])passengerSmiles[i].enabled=!open&&!annoyed;
                if(passengerBrows[i]!=null)foreach(var brow in passengerBrows[i]){
                    brow.gameObject.SetActive(reacting);
                    brow.localRotation=Quaternion.Euler(0,0,Mathf.Sign(brow.localPosition.x)*(afraid?Mathf.Lerp(-8f,-23f,pressure):Mathf.Lerp(14f,36f,pressure)));
                }
                 TickPassengerPage(i,dt,!pocket&&!dismounted,!watchingSeat&&!rattleFace&&!stationBoarding&&focus>.32f);
                if(!dismounted&&!pocket&&phonePoses[i]!=null)TickPhonePose(i,passengerProps[i],watchingSeat?0f:focus,elapsed);
            }
        }
        bool Held(KeyCode k)
        {
            if(TryPlayerBinding(k,false,out bool bound))return bound;
#if ENABLE_INPUT_SYSTEM
            var b=Keyboard.current;if(b==null)return false;
            switch(k){
                case KeyCode.W:return b.wKey.isPressed;
                case KeyCode.S:return b.sKey.isPressed;
                case KeyCode.A:return b.aKey.isPressed;
                case KeyCode.D:return b.dKey.isPressed;
                case KeyCode.E:return b.eKey.isPressed;
                case KeyCode.LeftShift:return b.leftShiftKey.isPressed;
                case KeyCode.LeftControl:return b.leftCtrlKey.isPressed;
                case KeyCode.C:return b.cKey.isPressed;
                 case KeyCode.Space:return b.spaceKey.isPressed;
            }
            return false;
#else
            return Input.GetKey(k);
#endif
        }
        bool Press(KeyCode k)
        {
            if(TryPlayerBinding(k,true,out bool bound))return bound;
#if ENABLE_INPUT_SYSTEM
            var b=Keyboard.current;if(b==null)return false;
            switch(k){
                case KeyCode.E:return b.eKey.wasPressedThisFrame;
                case KeyCode.Escape:return b.escapeKey.wasPressedThisFrame;
                case KeyCode.F:return b.fKey.wasPressedThisFrame;
                 case KeyCode.P:return b.pKey.wasPressedThisFrame;
                case KeyCode.R:return b.rKey.wasPressedThisFrame;
                 case KeyCode.Alpha1:return b.digit1Key.wasPressedThisFrame||b.numpad1Key.wasPressedThisFrame;
                 case KeyCode.Alpha2:return b.digit2Key.wasPressedThisFrame||b.numpad2Key.wasPressedThisFrame;
                 case KeyCode.Alpha3:return b.digit3Key.wasPressedThisFrame||b.numpad3Key.wasPressedThisFrame;
                 case KeyCode.Alpha4:return b.digit4Key.wasPressedThisFrame||b.numpad4Key.wasPressedThisFrame;
                 case KeyCode.Alpha5:return b.digit5Key.wasPressedThisFrame||b.numpad5Key.wasPressedThisFrame;
                case KeyCode.Return:return b.enterKey.wasPressedThisFrame;
                case KeyCode.Space:return b.spaceKey.wasPressedThisFrame;
            }
            return false;
#else
            return Input.GetKeyDown(k);
#endif
        }
        static Vector2 Look()
        {
#if ENABLE_INPUT_SYSTEM
            return Mouse.current==null?Vector2.zero:Mouse.current.delta.ReadValue()*.105f;
#else
            return new Vector2(Input.GetAxisRaw("Mouse X"),Input.GetAxisRaw("Mouse Y"))*2.1f;
#endif
        }
        AudioSource nightScore;
        bool nightScoreStarted;
        void BuildNightScore(Transform listener)
        {
            var node=new GameObject("Quiet midnight score");
            node.transform.SetParent(listener,false);
            nightScore=node.AddComponent<AudioSource>();nightScore.playOnAwake=false;
            nightScore.loop=true;nightScore.spatialBlend=0f;nightScore.volume=.31f;
            const int rate=22050, seconds=24;
            int samples=rate*seconds;
            var data=new float[samples*2];
            float tau=2f*Mathf.PI;
            float[] bellNotes={146.83f,155.56f,116.54f,130.81f,110f,123.47f};
            float[] bellTimes={1.0f,3.8f,7.3f,11.8f,15.2f,19.5f};
            for(int i=0;i<samples;i++){
                float t=i/(float)rate;
                float loop=tau*t/seconds;
                float breath=.68f+.16f*Mathf.Sin(loop*2f)+.10f*Mathf.Sin(loop*3f);
                float low=breath*(.15f*Mathf.Sin(loop*1320f)+.078f*Mathf.Sin(loop*1978f+.20f*Mathf.Sin(loop)));
                float shadow=.041f*(.65f+.35f*Mathf.Cos(loop*2f))*Mathf.Sin(loop*3328f+.30f*Mathf.Sin(loop*3f));
                float line=0f,side=0f;
                for(int note=0;note<bellNotes.Length;note++){
                    float a=t-bellTimes[note];if(a<=0f||a>=4.2f)continue;
                    float env=(1f-Mathf.Exp(-7f*a))*Mathf.Exp(-1.48f*a)*Mathf.Clamp01((4.2f-a)/.86f);
                    float phase=tau*bellNotes[note]*a;
                    float tone=(Mathf.Sin(phase)+.35f*Mathf.Sin(2.01f*phase)+.125f*Mathf.Sin(3.88f*phase))*.095f*env;
                    line+=tone;side+=(note%2==0?1f:-1f)*tone*.20f;
                }
                data[i*2]=low+shadow+line+side;data[i*2+1]=low+shadow*.86f+line-side;
            }
            var clip=AudioClip.Create("Midnight Track - fog overture",samples,2,rate,false);
            clip.SetData(data,0);nightScore.clip=clip;
        }
        void PauseNightScore(bool value)
        {
            if(!nightScore)return;
            if(value){if(nightScoreStarted)nightScore.Pause();return;}
            if(nightScoreStarted)nightScore.UnPause();
            else{nightScore.Play();nightScoreStarted=true;}
        }
        bool manualCursorFree;
        int cursorToggleFrame=-1;
        void SyncPlayerCursor()
        {
            bool free=manualCursorFree||paused||complete||lost||playtestOpen||panelJob>=0||ghostPanelActive;
            Cursor.lockState=free?CursorLockMode.None:CursorLockMode.Locked;Cursor.visible=free;
        }
        void TickPlayerCursorToggle()
        {
            if(panelJob>=0||ghostPanelActive||playtestOpen||paused||complete||lost)return;
            if(!ReadPlayerSettingKey(KeyCode.V,true)&&!ReadPlayerSettingKey(KeyCode.LeftAlt,true)&&!ReadPlayerSettingKey(KeyCode.RightAlt,true))return;
            if(cursorToggleFrame==Time.frameCount)return;
            cursorToggleFrame=Time.frameCount;
            manualCursorFree=!manualCursorFree;SyncPlayerCursor();
        }
        void SetPause(bool value)
        {
            paused=value;
            SyncPlayerCursor();
            PauseNightScore(value);PauseTrainingVoice(value);
            SetOverheatingVentPaused(value||ghostPanelActive||playtestOpen);
            if(value)
            {
                if(railSfx)railSfx.Stop();
                if(passingLight)passingLight.intensity=0;
                if(eyes&&panelJob<0&&!ghostPanelActive){eyes.transform.localPosition=new Vector3(0,HeadHeight+cameraStance,0);eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);}
                joltAge=3;passAge=4;
            }
        }
        void ResetAtmosphere()
        {
            nextRattle=hardMode?UnityEngine.Random.Range(21f,27f):UnityEngine.Random.Range(6f,11f);
            nextPass=UnityEngine.Random.Range(1.6f,2.8f);
            passSide=0;
            joltAge=3;passAge=4;
            if(passingLight)passingLight.intensity=0;
            if(railSfx)railSfx.Stop();
        }
        void FireRailAccent(int variant,bool realJolt=true)
        {
            variant=Mathf.Clamp(variant,0,railAccents.Length-1);
            passengerStress=Mathf.Min(.49f,passengerStress+.105f);
            joltAge=0;joltSign=UnityEngine.Random.value<.5f?-1:1;
            railSfx.panStereo=.21f*joltSign;
            railSfx.pitch=UnityEngine.Random.Range(.94f,1.05f);
            railSfx.PlayOneShot(railAccents[variant],variant==2?.43f:.52f);
            PlaySharpRailCrack();
            if(realJolt)ResolveJoltFault();
        }
        void ResolveJoltFault()
        {
            if(elapsed>=Duration||stationBoarding||complete||lost||RookieFaultHold()||HardAtFaultCapacity())return;
            bool luggageReady=elapsed>=nextFaultDue[LuggageFaultTimer]&&PassengerLuggageAvailable()&&PassengerLuggageFaultCount()==0;
            bool seatReady=hardMode||elapsed>=nextFaultDue[SeatFaultTimer]&&FaultAvailable(SeatFaultTimer);
            if(luggageReady&&(!seatReady||UnityEngine.Random.value<.52f))TriggerLuggageFault();
            else if(hardMode)BreakHardSeatOnJolt();
            else if(seatReady){
                TryOccupiedSeatIncident();
                if(FaultAvailable(SeatFaultTimer))TriggerSeatIncident(-1,null,false);
            }
        }
        static readonly Color CabAmbient=new Color(.18f,.19f,.22f);
        static readonly Color BlackoutAmbient=new Color(.022f,.027f,.035f);
        float blackoutBlend;
        int CurrentCar(float z){return Mathf.Clamp(Mathf.FloorToInt((z+7f)/14f),0,2);}
        void TickBlackout(float dt)
        {
            float target=down[CurrentCar(motor.transform.position.z)]?1f:0f;
            blackoutBlend=Mathf.MoveTowards(blackoutBlend,target,dt*(target>blackoutBlend?9f:4f));
            RenderSettings.ambientLight=Color.Lerp(hardMode?new Color(.23f,.053f,.050f):CabAmbient,BlackoutAmbient,blackoutBlend);
            RenderSettings.reflectionIntensity=Mathf.Lerp(.24f,.025f,blackoutBlend);
        }
        void TickAtmosphere(float dt)
        {
            nextRattle-=dt;nextPass-=dt;joltAge+=dt;passAge+=dt;
            if(nextRattle<=0&&(!hardMode||!HardAtFaultCapacity()))
            {
                 FireRailAccent(UnityEngine.Random.Range(0,railAccents.Length));
                nextRattle=hardMode?UnityEngine.Random.Range(29f,39f):UnityEngine.Random.Range(12f,25f);
            }
            if(nextPass<=0)
            {
                passAge=0;passSide=passSide==0?(UnityEngine.Random.value<.5f?-1:1):-passSide;
                nextPass=UnityEngine.Random.Range(3.1f,5.3f);
            }
            float envelope=joltAge<.62f?Mathf.Exp(-7*joltAge)*(1-Mathf.Clamp01(joltAge/.62f)):0;
            float kick=Mathf.Sin(joltAge*27)*envelope*joltSign;
            eyes.transform.localPosition=new Vector3(.011f*kick,HeadHeight+cameraStance+.023f*kick,0);
            eyes.transform.localRotation=Quaternion.Euler(pitch+.63f*kick,0,.92f*kick);
            if(passAge<1.6f)
            {
                float u=passAge/1.6f;
                passingLight.transform.position=new Vector3(passSide*1.87f,1.78f,motor.transform.position.z+Mathf.Lerp(5f,-5f,u));
                float glow=Mathf.Sin(u*Mathf.PI);
                passingLight.intensity=(down[CurrentCar(passingLight.transform.position.z)]?.055f:.82f)*glow*glow;
            }
            else passingLight.intensity=0;
        }
        static AudioClip MakeSystemCue(bool restored)
        {
            const int rate=24000;const int length=6000;
            var data=new float[length];
            for(int i=0;i<length;i++)
            {
                float t=(float)i/rate,p=t<.09f?t:t-.09f;
                float frequency=restored?(t<.09f?426:634):(t<.09f?302:176);
                float e=Mathf.Clamp01(p/.009f)*Mathf.Exp(-p*28f);
                data[i]=(Mathf.Sin(p*frequency*2*Mathf.PI)+.18f*Mathf.Sin(p*frequency*4*Mathf.PI))*e*.40f;
            }
            var clip=AudioClip.Create(restored?"System restored":"System fault",length,1,rate,false);
            clip.SetData(data,0);return clip;
        }
        void PlaySystemCue(AudioClip clip)
        {
            railSfx.panStereo=0;railSfx.pitch=1;railSfx.PlayOneShot(clip,.40f);
        }
        static AudioClip MakeRailAccent(int style)
        {
            const int rate=24000;float duration=style==2?.88f:.61f;
            int samples=(int)(duration*rate);
            var buffer=new float[samples];
            var random=new System.Random(2719+style*37);
            float low=0;
            for(int i=0;i<samples;i++)
            {
                float t=(float)i/rate,n=(float)(random.NextDouble()*2-1);
                low=Mathf.Lerp(low,n,.12f);
                float body=Mathf.Sin(2*Mathf.PI*(66*t-21*t*t))*Mathf.Exp(-t*16)*.43f;
                float high=(n-low)*Mathf.Exp(-t*42)*.24f;
                float metal=(Mathf.Sin(t*(4340+style*900))+.31f*Mathf.Sin(t*7294))*Mathf.Exp(-t*(style==2?7:19))*.122f;
                float echo=Mathf.Max(0,t-.11f);
                float second=style==1&&t>.11f?Mathf.Sin(echo*1400)*Mathf.Exp(-echo*24)*.27f:0;
                float flange=style==2?Mathf.Sin((0.55f*t*t+t)*1860)*Mathf.Sin(t/duration*Mathf.PI)*Mathf.Exp(-t*4)*.20f:0;
                float gain=Mathf.Clamp01(t/.007f)*Mathf.Clamp01((duration-t)/.045f);
                buffer[i]=Mathf.Clamp((body+high+metal+second+flange)*gain,-.82f,.82f);
            }
            var clip=AudioClip.Create(new[]{"Rail joint","Coupler double-knock","Flange scrape","Loose panel clack"}[style],samples,1,rate,false);
            clip.SetData(buffer,0);return clip;
        }
        bool CanFault(int car){return elapsed<Duration&&FaultAvailable(car)&&elapsed>=nextFaultDue[car];}
        void SetFault(int i,bool value)
        {
            if(!value&&down[i])RestartFaultTimer(i);
            if(value&&!down[i])passengerStress=Mathf.Min(.49f,passengerStress+(i==1?.25f:.17f));
            down[i]=value;lamps[i].enabled=!value;
            if(poweredFill[i]!=null)foreach(var wash in poweredFill[i])if(wash)wash.enabled=!value;
            indicators[i].sharedMaterial=value?red:green;
            if(guideLamps[i])guideLamps[i].enabled=value;
            if(panelHighlights[i])panelHighlights[i].SetActive(value&&panelJob!=i&&crewPanelVisual[i]==null);
            SetDecorativeLights(i,value);
        }
        void SetDecorativeLights(int i, bool faulted)
        {
            if (decorativeLamps[i] == null) return;
            foreach (var renderer in decorativeLamps[i])
            {
                renderer.GetPropertyBlock(lampProperties);
                lampProperties.SetColor(EmissionColor,faulted?Color.black:hardMode?HardGlow:new Color(1.05f,.82f,.54f));
                renderer.SetPropertyBlock(lampProperties);
            }
        }
        bool restartLoading;
        bool RuntimeReady()
        {
            return motor&&eyes&&torch&&passingLight&&lampProperties!=null&&panels[0]&&panels[1]&&panels[2]&&lamps[0]&&lamps[1]&&lamps[2];
        }
        void ReloadIncompleteEditorRun()
        {
#if UNITY_EDITOR
            if(Application.isPlaying&&!restartLoading){
                restartLoading=true;
                EditorSceneManager.LoadSceneAsyncInPlayMode(PrototypePath,new UnityEngine.SceneManagement.LoadSceneParameters(UnityEngine.SceneManagement.LoadSceneMode.Single));
            }
#endif
        }
        const float SprintDrain=.19f, SprintRecharge=.195f, SprintRecoveryDelay=.68f, JumpStaminaCost=.10f;
        const float StaminaTankWidth=176f, StaminaTankHeight=13f;
        float stamina=1f, staminaDisplayed=1f, staminaDelay, staminaSpray;
        bool sprintExhausted, sprinting;
        int staminaDropIndex;
        struct StaminaDrop { public Vector2 pos,velocity; public float age,lifetime,size; }
        readonly StaminaDrop[] staminaDrops=new StaminaDrop[24];
        void ResetStamina()
        {
            stamina=staminaDisplayed=1f;staminaDelay=staminaSpray=0f;
            sprinting=sprintExhausted=false;staminaDropIndex=0;
            System.Array.Clear(staminaDrops,0,staminaDrops.Length);
        }
        bool TickSprint(float dt,bool wantsSprint)
        {
            if(sprintExhausted&&stamina>=.24f&&!wantsSprint)sprintExhausted=false;
            sprinting=wantsSprint&&!sprintExhausted&&stamina>0;
            if(sprinting){
                stamina=Mathf.Max(0,stamina-SprintDrain*dt);staminaDelay=SprintRecoveryDelay;
                if(stamina==0)sprintExhausted=true;
                staminaSpray+=dt*Mathf.Lerp(18f,9f,stamina);
                while(staminaSpray>=1f){staminaSpray-=1f;SpawnStaminaDrop();}
            }else{
                staminaDelay=Mathf.Max(0f,staminaDelay-dt);
                 if(staminaDelay<=0)stamina=Mathf.Min(1f,stamina+SprintRecharge*dt);
            }
            staminaDisplayed=Mathf.Lerp(staminaDisplayed,stamina,1f-Mathf.Exp(-15f*dt));
            for(int i=0;i<staminaDrops.Length;i++){
                var d=staminaDrops[i];if(d.age>=d.lifetime)continue;
                d.age+=dt;d.pos+=d.velocity*dt;d.velocity.y+=100f*dt;staminaDrops[i]=d;
            }
            return sprinting;
        }
        void SpawnStaminaDrop()
        {
            int id=staminaDropIndex++;
            float r=Mathf.Repeat(id*.618034f,1f),q=Mathf.Repeat(id*.414214f,1f);
            staminaDrops[id%staminaDrops.Length]=new StaminaDrop{
                pos=new Vector2(Mathf.Clamp(staminaDisplayed*StaminaTankWidth,3f,StaminaTankWidth),2f+q*7f),
                velocity=new Vector2(13f+r*26f,-23f-q*41f),age=0f,lifetime=.27f+r*.22f,size=1.5f+q*2.7f};
        }
        void DrawStaminaHud(float sh)
        {
            float x=18f,y=sh-66f;
            float bx=x+12f,by=y+26f,w=StaminaTankWidth,h=StaminaTankHeight;
            var middle=Color.Lerp(new Color(1f,.49f,.31f),new Color(.31f,.94f,.87f),Mathf.SmoothStep(0f,1f,staminaDisplayed/.60f));
            var top=Color.Lerp(middle,Color.white,.20f);
            var low=Color.Lerp(middle,new Color(.02f,.15f,.19f),.65f);
            var edge=new Color(.20f,.38f,.43f,.90f);
            HudPanel(new Rect(x,y,202f,47f),middle);
            GUI.Label(new Rect(x+12f,y+4f,118f,20f),sprintExhausted?"STAMINA  /  REST":"STAMINA",footer);
            GUI.Label(new Rect(x+153f,y+4f,45f,20f),$"{Mathf.CeilToInt(stamina*100f):00}%",footer);
            Draw(new Rect(bx,by,w,h),new Color(.027f,.080f,.092f,.96f));
            for(int row=0;row<8;row++){
                float depth=row/7f;
                float ripple=staminaDisplayed>.005f?Mathf.Sin(Time.unscaledTime*7f+row*.72f)*(sprinting?2.8f:1.55f):0f;
                float length=Mathf.Clamp(staminaDisplayed*w+ripple,0f,w);
                if(length<.5f)continue;
                Color fill=depth<.43f?Color.Lerp(top,middle,depth/.43f):Color.Lerp(middle,low,(depth-.43f)/.57f);
                Draw(new Rect(bx,by+row*h/8f,length,h/8f+.05f),fill);
            }
            Draw(new Rect(bx-1f,by-1f,w+2f,1f),edge);Draw(new Rect(bx-1f,by+h,w+2f,1f),edge);
            Draw(new Rect(bx-1f,by,1f,h),edge);Draw(new Rect(bx+w,by,1f,h),edge);
            foreach(var d in staminaDrops){
                if(d.age>=d.lifetime)continue;
                float fade=1f-d.age/d.lifetime,s=d.size*fade;
                Draw(new Rect(bx+d.pos.x,by+d.pos.y,s,s*1.32f),new Color(.55f,.96f,1f,fade*.9f));
            }
        }
        void ResetRun()
        {
            if(!RuntimeReady()){ReloadIncompleteEditorRun();return;}
            EndStationBoarding();EndPassengerPockets();EndPassengerPages();
            ClosePanelJob();jobRound=0;jobZoom=panelFinishAge=0f;
            System.Array.Clear(screwTurns,0,screwTurns.Length);
            for(int i=0;i<4;i++)linkedWires[i]=false;
            worldSliderDragging=false;screwHeld=wireHeld=-1;jobFeedback="";
            elapsed=repair=yaw=pitch=fall=0;integrity=100;nextEvent=cascades=0;complete=lost=false;
            ResetStamina();ResetPlayerInputToggles();manualCursorFree=false;cursorToggleFrame=-1;
            previousSystemFaults=0;
            motor.enabled=false;SetStance(StandingCapsule);cameraStance=0;
            motor.transform.SetPositionAndRotation(new Vector3(0,.82f,-4.8f),Quaternion.identity);motor.enabled=true;
            eyes.transform.SetLocalPositionAndRotation(new Vector3(0,HeadHeight,0),Quaternion.identity);
            ResetCrewStations();
            eyes.fieldOfView=73f;torch.enabled=true;
            for(int i=0;i<down.Length;i++)SetFault(i,false);
            ResetFaultTimers();
            ResetExtraFaults();
            ResetPassengerLuggage();
            ResetGhostAnnouncement();
            ResetOverheatingVent();
            SwitchPassengerSeat(-1);passengerCarSeen=passengerMoved=false;
            for(int i=0;i<passengerHeads.Length;i++)if(passengerHeads[i])passengerHeads[i].rotation=idleHeads[i];
            passengerStress=0;joltAge=3f;TickPassengers(0);passengerCarSeen=false;
            TickBlackout(1f);
            message="Shift starts in Car 01.";messageFor=7;ResetAtmosphere();SetPause(true);
        }
        int FindPanel()
        {
            int best=-1;float min=2.05f;
            for(int i=0;i<panels.Length;i++){
                var d=panels[i].position-eyes.transform.position;float length=d.magnitude;
                if(length<min&&Vector3.Dot(d.normalized,eyes.transform.forward)>.62f){best=i;min=length;}
            }
            return best;
        }
        void Update()
        {
            if(!RuntimeReady()){
                Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
                if(Press(KeyCode.R))ReloadIncompleteEditorRun();
                return;
            }
            if(!tutorialActive&&!playerSettingsOpen&&TickPlaytestPanelInput())return;
            if(TickDispatchInput())return;
            if(complete){
                if(Press(KeyCode.Alpha1))HireTech(0);
                if(Press(KeyCode.Alpha2))HireTech(1);
                 if(Press(KeyCode.Alpha3))HireTech(2);
                 if(Press(KeyCode.Alpha4))HireTech(3);
                 if(Press(KeyCode.Alpha5))HireTech(4);
                if(Press(KeyCode.Return))AdvanceStation();
                return;
            }
            if(lost||paused)return;
            TickPlayerCursorToggle();
            float dt=Time.deltaTime;
            float simDt=PlaytestClockDelta(dt);
            if(!stationBoarding){if(!tutorialActive)elapsed+=simDt;messageFor-=dt;}
            if(panelJob<0&&!ghostPanelActive)
            {
                if(Press(KeyCode.F))torch.enabled=!torch.enabled;
                var look=manualCursorFree||cursorToggleFrame==Time.frameCount?Vector2.zero:Look();yaw+=look.x;pitch=Mathf.Clamp(pitch-look.y,-82,82);
                motor.transform.rotation=Quaternion.Euler(0,yaw,0);eyes.transform.localRotation=Quaternion.Euler(pitch,0,0);
                var move=new Vector3((Held(KeyCode.D)?1:0)-(Held(KeyCode.A)?1:0),0,(Held(KeyCode.W)?1:0)-(Held(KeyCode.S)?1:0)).normalized;
                bool sprintRequested=PlayerSprintActive();
                bool grounded=motor.isGrounded;
                TickPlayerStance(dt);
                bool crouched=motor.height<StandingCapsule-.035f;
                 bool jump=grounded&&!crouched&&Held(KeyCode.Space)&&stamina>=JumpStaminaCost-.00001f;
                 if(jump){stamina=Mathf.Max(0f,stamina-JumpStaminaCost);staminaDelay=SprintRecoveryDelay;}
                 fall=grounded?(jump?4.05f:-2f):Mathf.Max(-26f,fall-19f*dt);
                bool sprint=TickSprint(dt,!crouched&&move.sqrMagnitude>.01f&&sprintRequested);
                var collision=motor.Move((motor.transform.TransformDirection(move)*(sprint?5.3f:crouched?1.85f:3.25f)+Vector3.up*fall)*dt);
                if((collision&CollisionFlags.Above)!=0&&fall>0)fall=0;
            }
            else TickSprint(dt,false);
            if(stationBoarding){
                eyes.transform.localPosition=new Vector3(0,HeadHeight+cameraStance,0);
                TickStationBoarding(dt);TickPassengers(dt);return;
            }
            TickBlackout(dt);if(!tutorialActive)TickAtmosphere(dt);TickPassengers(dt);
            if(!tutorialActive)TickFaultTimers();
            TickPassengerLuggage(dt);
            TickGhostAnnouncement(dt);
            TickOverheatingVent(dt);
            TickExtraFaults(dt);
            if(ghostPanelActive)TickGhostAnnouncementPanel(dt);
            else if(panelJob>=0)TickPanelJob(dt);
            else if(Press(KeyCode.E)){
                int near=FindPanel();
                if(!TryGhostAnnouncementInteraction()&&!TryOverheatingVentStart()
                   &&!TryExtraFaultInteraction()&&near>=0&&down[near])OpenPanelJob(near);
            }
            if(tutorialActive){TickTutorial(dt);return;}
            TickStationCrew(simDt);
            int failures=(down[0]?1:0)+(down[1]?1:0)+(down[2]?1:0)+ExtraFaultCount()+NewFaultCount();
            int activeFaults=(down[0]?1:0)|(down[1]?2:0)|(down[2]?4:0)
                |(seatStage!=SeatRepairStage.Secured?8:0)|(cabOffline?16:0)
                |(GhostAnnouncementFault?1<<GhostFaultTimer:0)|(OverheatingVentFault?1<<VentFaultTimer:0)
                |(PassengerLuggageFaultCount()>0?1<<LuggageFaultTimer:0);
            integrity=NextSystemIntegrity(integrity,previousSystemFaults,activeFaults,failures,simDt*(RookieShift?.50f:hardMode?.70f:1f),hardMode?.70f:1f);
            previousSystemFaults=activeFaults;
            if(integrity<=0){CloseGhostAnnouncementPanel();ClosePanelJob();lost=true;SetPause(true);}
             else if(elapsed>=Duration&&failures==0&&panelJob<0&&seatDismount<0)BeginStationDeparture();
        }
        void OnApplicationFocus(bool value){if(!value&&!complete&&!lost&&RuntimeReady()){if(!tutorialActive){CloseGhostAnnouncementPanel();ClosePanelJob();}SetPause(true);}}
        void OnDisable(){Cursor.lockState=CursorLockMode.None;Cursor.visible=true;}

        int panelJob=-1, screwHeld=-1, wireHeld=-1, jobRound;
        const int CabinetPinCount=2;
        const float CabinLightsCoverDepth=.278f; // The closed cover sits in front of the sockets, plugs and wire loops.
        const float CabinetSwingStart=.13f,CabinetSwingEnd=.56f,CabinetPullbackStart=.63f,CabinetPullbackEnd=.91f;
        float jobZoom,panelFinishAge,panelCloseFrom;
        bool panelWorkComplete;
        Vector3 jobCameraAt;
        Quaternion jobCameraFacing;
        bool jobTorchWasOn,jobStatusWasOn;
        float jobFov;
        readonly float[] screwTurns=new float[CabinetPinCount];
        readonly bool[] linkedWires=new bool[4];
        readonly int[] sockets={2,0,3,1};
        readonly int[] fusePositions=new int[3], fuseTarget=new int[3];
        int relayDial, relayTarget;
        string jobFeedback="";
        static readonly string[] WireCodes={"R","Y","B","G"};
        static readonly Color[] WireColors={new Color(.82f,.027f,.045f),new Color(1f,.66f,.007f),new Color(.022f,.22f,.88f),new Color(.025f,.62f,.19f)};
        static readonly string[] FuseLabels={"LOW","MID","HIGH"};

        void OpenPanelJob(int car)
        {
            if(panelJob>=0||!down[car])return;
            panelJob=car; ++jobRound; jobZoom=0; panelFinishAge=0; panelWorkComplete=false; screwHeld=wireHeld=-1; jobFeedback="";
            ClearCrewGesture(car);
            System.Array.Clear(screwTurns,0,screwTurns.Length);
            for(int i=0;i<4;i++){linkedWires[i]=false;sockets[i]=(i+jobRound)%4;}
            for(int i=3;i>0;i--){int j=UnityEngine.Random.Range(0,i+1);int v=sockets[i];sockets[i]=sockets[j];sockets[j]=v;}
            if(sockets[0]==0&&sockets[1]==1&&sockets[2]==2){sockets[0]=1;sockets[1]=0;}
            for(int i=0;i<3;i++){fuseTarget[i]=(i+jobRound)%3;fusePositions[i]=(fuseTarget[i]+1+(i%2))%3;}
            relayTarget=UnityEngine.Random.Range(3,10);relayDial=0;
            jobCameraAt=eyes.transform.position;jobCameraFacing=eyes.transform.rotation;jobFov=eyes.fieldOfView;
            jobTorchWasOn=torch&&torch.enabled;if(torch)torch.enabled=false;
            if(panelHighlights[car])panelHighlights[car].SetActive(false);
            if(indicators[car]){jobStatusWasOn=indicators[car].enabled;indicators[car].enabled=false;}
            if(idleCabinets[car])idleCabinets[car].gameObject.SetActive(false);
            System.Array.Clear(wireReturning,0,wireReturning.Length);
            BuildWorldPanel();
            repair=0;
            Cursor.lockState=CursorLockMode.None;Cursor.visible=true;
        }
        void ClosePanelJob()
        {
            if(panelJob<0)return;
            int car=panelJob;panelJob=-1;screwHeld=wireHeld=-1;panelWorkComplete=false;
            for(int i=0;i<looseScrews.Length;i++)looseScrews[i]=null;
            System.Array.Clear(wireReturning,0,wireReturning.Length);
            ReleaseRoundCables();
            if(worldPanel){worldPanel.gameObject.SetActive(false);Destroy(worldPanel.gameObject);worldPanel=null;}
            if(idleCabinets[car])idleCabinets[car].gameObject.SetActive(true);
            if(panelHighlights[car])panelHighlights[car].SetActive(down[car]);
            eyes.transform.SetPositionAndRotation(jobCameraAt,jobCameraFacing);eyes.fieldOfView=jobFov;
            if(indicators[car])indicators[car].enabled=jobStatusWasOn;
            if(torch)torch.enabled=jobTorchWasOn;
            SyncPlayerCursor();
        }
        void TickPanelJob(float dt)
        {
            if(panelWorkComplete){TickClosedPanelExit(dt);return;}
            jobZoom=Mathf.MoveTowards(jobZoom,1f,dt*4.2f);
            PosePanelCamera(Mathf.SmoothStep(0f,1f,jobZoom));
            Cursor.visible=jobZoom<.72f||ScrewsLeft()==0;
            if(worldPanel&&jobZoom>=.72f)TickWorldPanel(dt);
        }
        void PosePanelCamera(float e)
        {
            var target=panels[panelJob].position;
            var at=target+new Vector3(-1.07f,.035f,0f);
            eyes.transform.SetPositionAndRotation(Vector3.Lerp(jobCameraAt,at,e),Quaternion.Slerp(jobCameraFacing,Quaternion.LookRotation(target-at),e));
            eyes.fieldOfView=Mathf.Lerp(jobFov,49f,e);
        }
        void TickClosedPanelExit(float dt)
        {
            if(!worldPanel||!worldDoor){ClosePanelJob();return;}
            TickLooseCabinScrews(dt);
            float prior=panelFinishAge;panelFinishAge+=dt;
            var p=worldLever.localPosition;p.y=Mathf.MoveTowards(p.y,-.132f,dt*1.8f);worldLever.localPosition=p;
            float swing=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(CabinetSwingStart,CabinetSwingEnd,panelFinishAge));
            worldDoorAngle=Mathf.Lerp(panelCloseFrom,0,swing);
            worldDoor.localRotation=Quaternion.Euler(0,-worldDoorAngle,0);
            if(prior<CabinetSwingEnd&&panelFinishAge>=CabinetSwingEnd&&screwPanelAudio&&screwFloorCue)
                screwPanelAudio.PlayOneShot(screwFloorCue,.24f);
            float pullback=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(CabinetPullbackStart,CabinetPullbackEnd,panelFinishAge));
            PosePanelCamera(1f-pullback);
            Cursor.visible=false;
            if(panelFinishAge>=CabinetPullbackEnd)ClosePanelJob();
        }
        int ScrewsLeft()
        {
            int n=0;for(int i=0;i<screwTurns.Length;i++)if(screwTurns[i]<1)n++;
            return n;
        }
        bool LinkWire(int source,int slot)
        {
            if(panelJob!=1||panelWorkComplete||ScrewsLeft()!=0||source<0||source>3||slot<0||slot>3||sockets[slot]!=source)return false;
            linkedWires[source]=true;return true;
        }
        bool PanelReady()
        {
            if(panelJob<0||ScrewsLeft()!=0||worldDoorAngle<92f)return false;
            if(panelJob==1)return linkedWires[0]&&linkedWires[1]&&linkedWires[2]&&linkedWires[3];
            if(panelJob==0)return fusePositions[0]==fuseTarget[0]&&fusePositions[1]==fuseTarget[1]&&fusePositions[2]==fuseTarget[2];
            return panelJob==2&&relayDial==relayTarget;
        }
        bool ThrowPanelLever()
        {
            if(panelWorkComplete||!PanelReady())return false;
            int done=panelJob;
            SetFault(done,false);PlaySystemCue(restoredCue);message=Names[done]+" restored.";messageFor=5;
            if(!RookieShift&&(!hardMode||!HardAtFaultCapacity())&&nextEvent>=2&&cascades<2&&integrity+SystemFaultImpact(1<<done)<95&&CanFault(Cascades[done])){
                int trouble=Cascades[done];SetFault(trouble,true);message+=" Feed tripped in car 0"+(trouble+1)+".";
                cascades++;
            }
            panelWorkComplete=true;panelFinishAge=0f;panelCloseFrom=worldDoorAngle;jobFeedback="RESTORED";return true;
        }
        void PanelText(Rect r,string value,GUIStyle style,Color tint)
        {
            Color old=GUI.contentColor;GUI.contentColor=tint;GUI.Label(r,value,style);GUI.contentColor=old;
        }
        Transform worldPanel, worldDoor, worldDriver, worldLever, worldWiring, wireHandle;
        Collider worldLeverHit;
        readonly Transform[] worldScrews=new Transform[CabinetPinCount], worldSockets=new Transform[4], worldWireTips=new Transform[4], worldFuseKnobs=new Transform[3];
        readonly Collider[] worldScrewHits=new Collider[CabinetPinCount], worldSocketHits=new Collider[4], worldWireHits=new Collider[4], worldFuseHits=new Collider[3];
        const int CableRings=25, CableSides=8;
        readonly Mesh[] worldWires=new Mesh[4];
        readonly Vector3[][] cableVertices=new Vector3[4][], cableNormals=new Vector3[4][];
        readonly Transform[] worldPlugVisual=new Transform[4];
        readonly TextMesh[] worldFuseRead=new TextMesh[3];
        readonly MeshRenderer[] worldFusePilot=new MeshRenderer[3];
        readonly Vector3[] worldWireStarts=new Vector3[4], worldWireRest=new Vector3[4];
        const float WireReturnSeconds=.50f;
        readonly bool[] wireReturning=new bool[4];
        readonly float[] wireReturnAge=new float[4];
        readonly Vector3[] wireReturnFrom=new Vector3[4];
        Vector3 wireGrabOffset;float wireGrabAge;
        LineRenderer worldRefWave,worldLiveWave;
        Transform worldSlider;
        Collider worldSliderHit;
        Light worldInspectionLamp;
        Material worldBody,worldDark,worldMetal,worldAmber,worldMint;
        Material[] worldWireMats;
        bool worldSliderDragging;
        float worldDoorAngle;
        readonly Transform[] looseScrews=new Transform[CabinetPinCount];
        readonly Vector3[] looseOrigin=new Vector3[CabinetPinCount];
        readonly Quaternion[] looseRotation=new Quaternion[CabinetPinCount];
        readonly float[] looseAge=new float[CabinetPinCount];
        AudioSource screwPanelAudio;
        AudioClip screwTurnCue,screwReleaseCue,screwFloorCue;

        Transform WorldPart(Transform parent,string label,Vector3 p,Vector3 size,Material mat,out Collider hit,PrimitiveType shape=PrimitiveType.Cube,bool clickable=false)
        {
            var obj=GameObject.CreatePrimitive(shape);obj.name=label;
            var t=obj.transform;t.SetParent(parent,false);t.localPosition=p;t.localScale=size;
            obj.GetComponent<MeshRenderer>().sharedMaterial=mat;hit=obj.GetComponent<Collider>();
            if(!clickable)hit.enabled=false;else hit.isTrigger=true;
            return t;
        }
        Transform WorldSolid(Transform parent,string label,Vector3 p,Vector3 size,Material mat)
        { Collider ignored;return WorldPart(parent,label,p,size,mat,out ignored); }
        Transform WorldRound(Transform parent,string label,Vector3 p,float dx,float height,float dz,Material material,float roll=0f)
        {
            Collider ignored;
            var part=WorldPart(parent,label,p,new Vector3(dx,height*.5f,dz),material,out ignored,PrimitiveType.Cylinder);
            part.localRotation=Quaternion.Euler(0,0,roll);return part;
        }
        Transform WorldAnchor(Transform parent,string label,Vector3 p)
        {var t=new GameObject(label).transform;t.SetParent(parent,false);t.localPosition=p;return t;}
        Material worldLabelInk;
        TextMesh WorldLabel(Transform parent,string value,Vector3 p,float size)
        {
            var t=WorldAnchor(parent,value,p);t.localRotation=Quaternion.Euler(0,180,0);
            var label=t.gameObject.AddComponent<TextMesh>();label.text=value;label.anchor=TextAnchor.MiddleCenter;
            label.fontSize=72;label.characterSize=size*.17f;label.color=new Color(.91f,.96f,.99f);
            var shader=Resources.Load<Shader>("MT_PanelText");
            if(shader&&label.font){
                if(!worldLabelInk)worldLabelInk=new Material(shader){name="Depth-tested panel lettering"};
                worldLabelInk.mainTexture=label.font.material.mainTexture;
                var mr=t.GetComponent<MeshRenderer>();
                mr.sharedMaterial=worldLabelInk;mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mr.receiveShadows=false;
            }
            return label;
        }
        LineRenderer WorldLine(Transform parent,string label,Material mat,float width,int count)
        {
            var o=WorldAnchor(parent,label,Vector3.zero);var line=o.gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace=false;line.sharedMaterial=mat;line.startWidth=line.endWidth=width;line.positionCount=count;
            line.numCornerVertices=2;line.numCapVertices=2;line.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;return line;
        }
        void EnsureWorldMaterials()
        {
            if(worldBody)return;
            worldBody=Mat(steel.shader,new Color(.18f,.21f,.23f));worldMetal=Mat(steel.shader,new Color(.57f,.62f,.65f));
            worldBody.SetFloat("_Smoothness",.07f);worldMetal.SetFloat("_Smoothness",.12f);
            worldDark=Mat(steel.shader,new Color(.035f,.055f,.065f));
            worldAmber=Mat(steel.shader,new Color(.98f,.54f,.12f),true);worldMint=Mat(steel.shader,new Color(.23f,.84f,.67f),true);
            worldWireMats=new Material[4];for(int i=0;i<4;i++){worldWireMats[i]=Mat(steel.shader,WireColors[i]);worldWireMats[i].SetFloat("_Smoothness",.25f);}
        }
        void BuildWorldPanel()
        {
            EnsureWorldMaterials();worldSliderDragging=false;worldDoorAngle=0;
            worldPanel=WorldAnchor(transform,"Physical repair: "+Names[panelJob],transform.InverseTransformPoint(panels[panelJob].position));
            worldPanel.rotation=Quaternion.LookRotation(Vector3.left,Vector3.up);
            var lamp=WorldAnchor(worldPanel,"Portable inspection lamp",panelJob==1?new Vector3(-.25f,.31f,.70f):panelJob==0?new Vector3(-.29f,.30f,.58f):new Vector3(.02f,.38f,.46f)).gameObject.AddComponent<Light>();
            lamp.type=LightType.Point;lamp.range=1.5f;lamp.intensity=panelJob==1?.76f:panelJob==0?.79f:.82f;lamp.color=new Color(.89f,.94f,1f);
            worldInspectionLamp=lamp;
            WorldSolid(worldPanel,"Recessed face plate",new Vector3(0,0,.146f),new Vector3(.54f,.79f,.028f),worldBody);
            WorldSolid(worldPanel,"Rail equipment badge",new Vector3(0,.307f,.163f),new Vector3(.46f,.09f,.012f),worldDark);
            WorldLabel(worldPanel,Names[panelJob].ToUpperInvariant(),new Vector3(0,.308f,.174f),.037f);
            WorldSolid(worldPanel,"Breaker surround",new Vector3(.201f,-.061f,.177f),new Vector3(.100f,.239f,.029f),worldDark);
            worldLever=WorldPart(worldPanel,"Physical reset lever",new Vector3(.201f,.012f,.211f),new Vector3(.067f,.068f,.063f),worldAmber,out worldLeverHit,PrimitiveType.Cube,true);
            WorldLabel(worldPanel,"RESET",new Vector3(.201f,-.212f,.183f),.022f);
            if(panelJob==1)BuildWorldLights();
            else if(panelJob==0)BuildWorldFuses();
            else BuildWorldRelay();
            BuildWorldScrewCover(panelJob!=1);
        }
        void BuildWorldLights()
        {
            worldWiring=WorldAnchor(worldPanel,"Wiring bay",new Vector3(-.052f,-.041f,.163f));
            WorldSolid(worldWiring,"Cable well",Vector3.zero,new Vector3(.381f,.520f,.013f),worldDark);
            for(int i=0;i<4;i++){
                float y=.17f-i*.108f;
                worldWireStarts[i]=new Vector3(-.15f,y,.049f);worldWireRest[i]=new Vector3(-.085f,y-.012f,.074f);
                BuildRoundCable(i);
                worldWireTips[i]=WorldPart(worldWiring,"Plug "+WireCodes[i],worldWireRest[i],new Vector3(.045f,.058f,.044f),worldWireMats[i],out worldWireHits[i],PrimitiveType.Cube,true);
                var plug=worldWireTips[i]; plug.GetComponent<MeshRenderer>().enabled=false;
                var plugShape=WorldAnchor(plug,"Molded connector",Vector3.zero);
                var hitScale=plug.localScale;
                plugShape.localScale=new Vector3(1f/hitScale.x,1f/hitScale.y,1f/hitScale.z);
                worldPlugVisual[i]=plugShape;
                WorldRound(plugShape,"Color-coded grip",Vector3.zero,.032f,.037f,.031f,worldWireMats[i],-90f);
                WorldRound(plugShape,"Cable strain relief",new Vector3(-.022f,0,0),.018f,.016f,.018f,worldDark,-90f);
                WorldRound(plugShape,"Keyed contact nose",new Vector3(.018f,0,0),.023f,.012f,.023f,worldMetal,-90f);
                WorldRound(worldWiring,"Cable feed-through",worldWireStarts[i]-Vector3.right*.006f,.026f,.023f,.026f,worldMetal,-90f);
                WorldLabel(worldWiring,WireCodes[i],new Vector3(-.153f,y+.020f,.066f),.024f);
                worldSockets[i]=WorldPart(worldWiring,"Socket "+WireCodes[sockets[i]],new Vector3(.135f,y,.057f),new Vector3(.061f,.063f,.043f),worldWireMats[sockets[i]],out worldSocketHits[i],PrimitiveType.Cube,true);
                worldSockets[i].GetComponent<MeshRenderer>().enabled=false;
                var socketBezel=WorldRound(worldWiring,"Round socket bezel",new Vector3(.135f,y,.065f),.058f,.030f,.058f,worldWireMats[sockets[i]]);
                socketBezel.localRotation=Quaternion.Euler(90f,0f,0f);
                var socketInset=WorldRound(worldWiring,"Recessed socket code ring",new Vector3(.135f,y,.081f),.038f,.006f,.038f,worldDark);
                socketInset.localRotation=Quaternion.Euler(90f,0f,0f);
                WorldLabel(worldWiring,WireCodes[sockets[i]],new Vector3(.135f,y,.086f),.026f);
                SetWorldCable(i,worldWireRest[i]);
            }
            worldWiring.gameObject.SetActive(false);
        }
        void BuildWorldScrewCover(bool broad)
        {
            if(!screwTurnCue){screwTurnCue=MakeScrewCue(0);screwReleaseCue=MakeScrewCue(1);screwFloorCue=MakeScrewCue(2);}
            screwPanelAudio=WorldAnchor(worldPanel,"Cabinet mechanical sound",new Vector3(0,0,.24f)).gameObject.AddComponent<AudioSource>();
            screwPanelAudio.playOnAwake=false;screwPanelAudio.spatialBlend=.8f;screwPanelAudio.minDistance=.40f;screwPanelAudio.maxDistance=5f;screwPanelAudio.volume=PlayerSfx(1f);
            float width=broad?.482f:.389f;
            float mid=width*.5f;
            worldDoor=WorldAnchor(worldPanel,"Hinged cover",new Vector3(broad?-.241f:-.247f,broad?-.028f:-.041f,broad?.269f:CabinLightsCoverDepth));
            if(broad)WorldSolid(worldDoor,"Inset gasket frame",new Vector3(mid,0f,-.009f),new Vector3(width+.018f,.535f,.009f),worldDark);
            WorldSolid(worldDoor,"Steel access cover",new Vector3(mid,0,0),new Vector3(width,broad?.501f:.536f,.020f),broad?worldBody:worldMetal);
            WorldSolid(worldDoor,"Embossed warning plate",new Vector3(mid,.023f,.015f),new Vector3(.245f,.105f,.012f),worldDark);
            WorldLabel(worldDoor,"ACCESS COVER",new Vector3(mid,.023f,.025f),.021f);
            BuildCabinetHingeBarrels(worldDoor,broad?.180f:.193f);
            for(int i=0;i<CabinetPinCount;i++){
                float screwY=broad?.207f:.225f;
                var p=new Vector3(width-.036f,i==0?screwY:-screwY,.022f);
                worldScrews[i]=WorldPart(worldDoor,"Captive screw "+(i+1),p,new Vector3(.052f,.052f,.018f),worldMetal,out worldScrewHits[i],PrimitiveType.Sphere,true);
                WorldSolid(worldScrews[i],"Slotted head",new Vector3(0,0,.47f),new Vector3(.70f,.16f,.18f),worldDark);
            }
            worldDriver=WorldAnchor(worldPanel,"Hand screwdriver",Vector3.zero);
            WorldRound(worldDriver,"Satin driver shaft",new Vector3(.033f,0,.012f),.012f,.071f,.012f,worldMetal,-90f);
            WorldSolid(worldDriver,"Flat hardened driver tip",new Vector3(-.004f,0,.012f),new Vector3(.013f,.0035f,.010f),worldMetal);
            WorldRound(worldDriver,"Steel collar",new Vector3(.072f,0,.012f),.021f,.017f,.021f,worldMetal,-90f);
            WorldRound(worldDriver,"Amber insulated handle",new Vector3(.122f,0,.012f),.033f,.093f,.033f,worldAmber,-90f);
            for(int rib=0;rib<6;rib++)WorldRound(worldDriver,"Rubber grip rib",new Vector3(.089f+rib*.013f,0,.012f),.036f,.004f,.036f,worldDark,-90f);
            WorldRound(worldDriver,"Handle end cap",new Vector3(.170f,0,.012f),.027f,.009f,.027f,worldMetal,-90f);
            worldDriver.gameObject.SetActive(false);
        }
        void BuildCabinetHingeBarrels(Transform door,float spacing)
        {
            foreach(float y in new[]{-spacing,spacing}){
                WorldSolid(door,"Fixed hinge tab",new Vector3(.016f,y,-.002f),new Vector3(.037f,.068f,.026f),worldDark);
                WorldRound(door,"Right-side hinge barrel",new Vector3(0,y,.003f),.039f,.078f,.039f,worldMetal);
                WorldRound(door,"Hinge cap",new Vector3(0,y+.038f,.003f),.025f,.008f,.025f,worldDark);
            }
        }
        void BuildWorldFuses()
        {
            WorldSolid(worldPanel,"Junction inset service bay",new Vector3(-.052f,-.025f,.17f),new Vector3(.40f,.48f,.026f),worldDark);
            WorldSolid(worldPanel,"Junction header rail",new Vector3(-.052f,.192f,.188f),new Vector3(.384f,.053f,.012f),worldBody);
            foreach(float railX in new[]{-.245f,.140f})
            {
                WorldSolid(worldPanel,"Rolled junction rail",new Vector3(railX,-.027f,.196f),new Vector3(.011f,.438f,.025f),worldMetal);
                for(int s=-1;s<=1;s+=2){Collider unused;WorldPart(worldPanel,"Junction cover rivet",new Vector3(railX,s*.211f,.211f),new Vector3(.016f,.016f,.012f),worldMetal,out unused,PrimitiveType.Sphere);}
            }
            WorldSolid(worldPanel,"High-voltage enamel plate",new Vector3(-.050f,-.265f,.189f),new Vector3(.370f,.033f,.015f),worldMetal);
            WorldLabel(worldPanel,"TRACTION BUS  /  HV",new Vector3(-.05f,-.265f,.199f),.015f).color=new Color(.08f,.055f,.018f);
            WorldLabel(worldPanel,"MT-03   /   SERVICE ISOLATOR",new Vector3(0,.247f,.181f),.014f).color=new Color(.58f,.72f,.81f);
            WorldLabel(worldPanel,"TARGET",new Vector3(-.156f,.190f,.200f),.021f).color=new Color(.67f,.82f,.9f);
            WorldLabel(worldPanel,"SELECTOR",new Vector3(.049f,.190f,.200f),.021f).color=new Color(.67f,.82f,.9f);
            for(int i=0;i<3;i++){
                float y=.105f-i*.138f;
                WorldSolid(worldPanel,"Fuse channel "+(i+1),new Vector3(-.052f,y,.187f),new Vector3(.372f,.105f,.008f),worldBody);
                WorldSolid(worldPanel,"Target meter inset",new Vector3(-.142f,y,.194f),new Vector3(.115f,.060f,.011f),worldDark);
                WorldSolid(worldPanel,"Fuse carrier top lip",new Vector3(.037f,y+.051f,.209f),new Vector3(.183f,.008f,.025f),worldMetal);
                WorldSolid(worldPanel,"Fuse carrier lower lip",new Vector3(.037f,y-.051f,.209f),new Vector3(.183f,.008f,.025f),worldDark);
                var pilot=WorldRound(worldPanel,"Channel match pilot "+(i+1),new Vector3(-.058f,y,.207f),.019f,.011f,.019f,worldAmber);
                pilot.localRotation=Quaternion.Euler(90f,0f,0f);worldFusePilot[i]=pilot.GetComponent<MeshRenderer>();
                WorldLabel(worldPanel,"0"+(i+1),new Vector3(-.218f,y,.202f),.019f).color=new Color(.58f,.72f,.81f);
                WorldLabel(worldPanel,FuseLabels[fuseTarget[i]],new Vector3(-.141f,y,.202f),.031f);
                worldFuseKnobs[i]=WorldPart(worldPanel,"Fuse selector "+(i+1),new Vector3(.037f,y,.213f),new Vector3(.155f,.078f,.057f),worldMetal,out worldFuseHits[i],PrimitiveType.Cube,true);
                WorldSolid(worldPanel,"Selector dark inset",new Vector3(.037f,y,.243f),new Vector3(.126f,.060f,.004f),worldDark);
                worldFuseRead[i]=WorldLabel(worldPanel,"",new Vector3(.037f,y,.251f),.030f);
                UpdateWorldFuse(i);
            }
            WorldLabel(worldPanel,"MATCH CODES   /   PULL RESET",new Vector3(-.049f,-.226f,.196f),.019f);
        }
        void UpdateWorldFuse(int i)
        {
            worldFuseRead[i].text=FuseLabels[fusePositions[i]];
            bool matched=fusePositions[i]==fuseTarget[i];
            worldFuseKnobs[i].GetComponent<Renderer>().sharedMaterial=worldDark;
            if(worldFusePilot[i])worldFusePilot[i].sharedMaterial=matched?worldMint:worldAmber;
            worldFuseRead[i].color=matched?new Color(.44f,1f,.77f):new Color(1f,.78f,.36f);
        }
        void BuildWorldRelay()
        {
            WorldSolid(worldPanel,"Oscilloscope glass",new Vector3(-.054f,.062f,.175f),new Vector3(.38f,.282f,.027f),worldDark);
            for(int i=0;i<4;i++)WorldSolid(worldPanel,"Scope graticule",new Vector3(-.054f,-.05f+i*.074f,.191f),new Vector3(.358f,.002f,.002f),worldMetal);
            worldRefWave=WorldLine(worldPanel,"Reference trace",worldMint,.008f,37);
            worldLiveWave=WorldLine(worldPanel,"Live trace",worldAmber,.005f,37);
            WorldSolid(worldPanel,"Phase fader track",new Vector3(-.055f,-.188f,.173f),new Vector3(.36f,.044f,.017f),worldDark);
            worldSlider=WorldPart(worldPanel,"Phase fader",new Vector3(-.225f,-.188f,.195f),new Vector3(.044f,.073f,.041f),worldMetal,out worldSliderHit,PrimitiveType.Cube,true);
            WorldLabel(worldPanel,"PHASE",new Vector3(-.055f,-.252f,.192f),.026f);UpdateWorldTrace();
        }
        void UpdateWorldTrace()
        {
            for(int i=0;i<37;i++){
                float u=i/36f;
                float x=Mathf.Lerp(-.225f,.112f,u);float phase=u*19f;
                worldRefWave.SetPosition(i,new Vector3(x,.064f+Mathf.Sin(phase)*.078f,.199f));
                worldLiveWave.SetPosition(i,new Vector3(x,.064f+Mathf.Sin(phase+(relayDial-relayTarget)*.34f)*.078f,.204f));
            }
            worldLiveWave.sharedMaterial=PanelReady()?worldMint:worldAmber;
            worldSlider.localPosition=new Vector3(Mathf.Lerp(-.225f,.112f,relayDial/12f),-.188f,.198f);
        }
        static bool WorldHit(Collider c,Ray ray)
        {return c&&c.enabled&&c.gameObject.activeInHierarchy&&c.Raycast(ray,out RaycastHit hit,4f);}
        bool WorldPoint(Ray ray,Transform space,float depth,out Vector3 local)
        {
            var plane=new Plane(space.forward,space.TransformPoint(new Vector3(0,0,depth)));
            if(plane.Raycast(ray,out float d)){local=space.InverseTransformPoint(ray.GetPoint(d));return true;}
            local=Vector3.zero;return false;
        }
        void ReleaseRoundCables()
        {
            for(int i=0;i<worldWires.Length;i++) if(worldWires[i]) { Destroy(worldWires[i]); worldWires[i]=null; }
        }
        void BuildRoundCable(int i)
        {
            var wire=WorldAnchor(worldWiring,"Round insulated lead "+WireCodes[i],Vector3.zero);
            var mesh=new Mesh { name="Flexible cable "+WireCodes[i] }; mesh.MarkDynamic();
            worldWires[i]=mesh;
            wire.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var mr=wire.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial=worldWireMats[i]; mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            cableVertices[i]=new Vector3[CableRings*CableSides]; cableNormals[i]=new Vector3[CableRings*CableSides];
            mesh.vertices=cableVertices[i];
            var triangles=new int[(CableRings-1)*CableSides*6]; int k=0;
            for(int ring=0;ring<CableRings-1;ring++) for(int side=0;side<CableSides;side++)
            {
                int a=ring*CableSides+side, b=ring*CableSides+(side+1)%CableSides;
                triangles[k++]=a;triangles[k++]=b;triangles[k++]=a+CableSides;
                triangles[k++]=b;triangles[k++]=b+CableSides;triangles[k++]=a+CableSides;
            }
            mesh.triangles=triangles;
        }
        static Vector3 CableBezier(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float t)
        {
            float s=1f-t;return s*s*s*a+3f*s*s*t*b+3f*s*t*t*c+t*t*t*d;
        }
        void SetWorldCable(int i,Vector3 end)
        {
            var start=worldWireStarts[i];var mesh=worldWires[i];
            bool linked=linkedWires[i];
            var tip=end+(linked?Vector3.forward*.026f:Vector3.left*.026f);
            float slack=Mathf.Lerp(.095f,.028f,Mathf.InverseLerp(.05f,.38f,Vector3.Distance(start,end)));
            var c1=start+new Vector3(.028f,-slack,.037f);
            var c2=linked?tip+Vector3.forward*.042f:tip+new Vector3(-.033f,-slack*.65f,.033f);
            for(int ring=0;ring<CableRings;ring++)
            {
                float u=ring/(float)(CableRings-1);
                var center=CableBezier(start,c1,c2,tip,u);
                var tangent=(CableBezier(start,c1,c2,tip,Mathf.Min(1f,u+.004f))-CableBezier(start,c1,c2,tip,Mathf.Max(0f,u-.004f))).normalized;
                if(tangent.sqrMagnitude<.5f)tangent=Vector3.right;
                var side=Vector3.Cross(Vector3.up,tangent);
                if(side.sqrMagnitude<.0001f)side=Vector3.Cross(Vector3.forward,tangent);
                side.Normalize();var up=Vector3.Cross(tangent,side);
                for(int s=0;s<CableSides;s++)
                {
                    float angle=s*(2f*Mathf.PI/CableSides);int index=ring*CableSides+s;
                    var n=side*Mathf.Cos(angle)+up*Mathf.Sin(angle);
                    cableVertices[i][index]=center+n*.0075f;cableNormals[i][index]=n;
                }
            }
            mesh.vertices=cableVertices[i];mesh.normals=cableNormals[i];mesh.RecalculateBounds();
            worldWireTips[i].localPosition=end;
            if(worldPlugVisual[i])worldPlugVisual[i].localRotation=linked?Quaternion.Euler(0,90f,0):Quaternion.identity;
        }
        void TickWorldPanel(float dt)
        {
#if ENABLE_INPUT_SYSTEM
            var mouse=Mouse.current;if(mouse==null)return;
            Vector2 point=mouse.position.ReadValue();bool press=mouse.leftButton.wasPressedThisFrame,hold=mouse.leftButton.isPressed,release=mouse.leftButton.wasReleasedThisFrame;
#else
            Vector2 point=Input.mousePosition;bool press=Input.GetMouseButtonDown(0),hold=Input.GetMouseButton(0),release=Input.GetMouseButtonUp(0);
#endif
            var ray=eyes.ScreenPointToRay(point);
            TickWorldPanelInput(dt,ray,press,hold,release);
        }
        void TickWorldPanelInput(float dt,Ray ray,bool press,bool hold,bool release)
        {
            TickLooseCabinScrews(dt);
            if(panelWorkComplete)return;
            Physics.SyncTransforms();
            if(ScrewsLeft()>0){TickScrewCheck(dt,ray,press);return;}
            worldDriver.gameObject.SetActive(false);
            worldDoorAngle=Mathf.MoveTowards(worldDoorAngle,111f,dt*455f);
            worldDoor.localRotation=Quaternion.Euler(0,-worldDoorAngle,0);
            if(worldDoorAngle<92f)return;
            if(press&&WorldHit(worldLeverHit,ray)){
                worldSliderDragging=false;
                if(!ThrowPanelLever())jobFeedback="COMPLETE THE CIRCUIT FIRST";
                return;
            }
            if(panelJob==1){
                TickWorldLights(dt,ray,press,hold,release);
            }else if(panelJob==0){
                if(press)for(int i=0;i<3;i++)if(WorldHit(worldFuseHits[i],ray)){
                    fusePositions[i]=(fusePositions[i]+1)%3;UpdateWorldFuse(i);return;
                }
            }else if(WorldPoint(ray,worldPanel,.200f,out Vector3 phasePoint)){
                if(press&&(WorldHit(worldSliderHit,ray)||Mathf.Abs(phasePoint.y+.188f)<.034f&&phasePoint.x>-.248f&&phasePoint.x<.140f))worldSliderDragging=true;
                if(worldSliderDragging&&(hold||release)){
                    int next=Mathf.RoundToInt(Mathf.InverseLerp(-.225f,.112f,phasePoint.x)*12f);
                    if(next!=relayDial){relayDial=next;UpdateWorldTrace();}
                }
                if(!hold)worldSliderDragging=false;
            }
            worldLever.GetComponent<Renderer>().sharedMaterial=PanelReady()?worldMint:worldAmber;
        }
        static AudioClip MakeScrewCue(int kind)
        {
            const int rate=24000;
            float duration=kind==0?.076f:kind==1?.115f:.275f;
            int count=Mathf.RoundToInt(rate*duration);
            var samples=new float[count];var r=new System.Random(893+kind*293);float low=0f;
            for(int i=0;i<count;i++){
                float t=i/(float)rate;float noise=(float)(r.NextDouble()*2.0-1.0);low=Mathf.Lerp(low,noise,.22f);
                float attack=Mathf.Clamp01(t/.0013f)*Mathf.Clamp01((duration-t)/.014f);
                float transient=(noise-low)*Mathf.Exp(-t*(kind==2?125f:98f));
                float ring=Mathf.Sin(t*(kind==2?7006f:10102f))*Mathf.Exp(-t*(kind==2?22f:85f));
                float partial=Mathf.Sin(t*(kind==2?17740f:15921f))*Mathf.Exp(-t*(kind==2?35f:138f));
                float steelBody=Mathf.Sin(t*(kind==2?2501f:4065f))*Mathf.Exp(-t*(kind==2?45f:94f));
                samples[i]=Mathf.Clamp(attack*(transient*.37f+ring*.30f+partial*.16f+steelBody*.22f),-.94f,.94f);
            }
            var clip=AudioClip.Create(kind==0?"Driver thread tick":kind==1?"Screw breaks free":"Loose screw hits carriage floor",count,1,rate,false);
            clip.SetData(samples,0);return clip;
        }
        void PopCabinScrew(int i)
        {
            var screw=worldScrews[i];worldScrewHits[i].enabled=false;
            screw.SetParent(worldPanel,true);screw.name="Loose cabinet screw "+(i+1);
            looseScrews[i]=screw;looseOrigin[i]=screw.position;looseRotation[i]=screw.rotation;looseAge[i]=0f;
            if(screwPanelAudio)screwPanelAudio.PlayOneShot(screwReleaseCue,.60f);
            WorldRound(screw,"Screw threaded shank",new Vector3(0,0,-.52f),.40f,1.08f,.82f,worldMetal).localRotation=Quaternion.Euler(90f,0f,0f);
        }
        void TickLooseCabinScrews(float dt)
        {
            const float floorY=.027f, gravity=9.81f, kick=1.3f;
            for(int i=0;i<looseScrews.Length;i++)
            {
                var screw=looseScrews[i];if(!screw)continue;
                 var origin=looseOrigin[i];float prior=looseAge[i];float t=looseAge[i]+=dt;
                float land=(kick+Mathf.Sqrt(kick*kick+2f*gravity*Mathf.Max(0f,origin.y-floorY)))/gravity;
                float after=Mathf.Max(0f,t-land);
                float bounceT=Mathf.Min(after,.18f);
                float y=t<land?origin.y+kick*t-.5f*gravity*t*t:floorY+.04f*Mathf.Sin(Mathf.PI*bounceT/.18f);
                var position=origin+worldPanel.forward*(.42f*(1f-Mathf.Exp(-6f*Mathf.Min(t,land+.18f))))+worldPanel.right*((i%2==0?-.105f:.105f)*Mathf.Min(t,land+.18f));
                position.y=Mathf.Max(floorY,y);screw.position=position;
                 if(prior<land&&t>=land&&screwFloorCue)AudioSource.PlayClipAtPoint(screwFloorCue,new Vector3(position.x,floorY,position.z),PlayerSfx(.56f));
                var spin=looseRotation[i]*Quaternion.Euler(600f*Mathf.Min(t,land+.18f),350f*Mathf.Min(t,land+.18f),150f*Mathf.Min(t,land+.18f));
                screw.rotation=after>0?Quaternion.Slerp(spin,Quaternion.Euler(90f,0f,35f*i),Mathf.Clamp01(after/.18f)):spin;
                if(after>=.18f)looseScrews[i]=null;
            }
        }
        void TickWorldLights(float dt,Ray ray,bool press,bool hold,bool release)
        {
            if(!worldWiring.gameObject.activeSelf){
                worldWiring.gameObject.SetActive(true);
                if(worldInspectionLamp)worldInspectionLamp.intensity=.32f;
            }
            if(press&&wireHeld<0)for(int i=0;i<4;i++)if(!linkedWires[i]&&WorldHit(worldWireHits[i],ray)){
                wireHeld=i;wireReturning[i]=false;jobFeedback="";wireGrabAge=0f;
                wireGrabOffset=TryWirePointer(ray,out Vector3 pointer)?worldWireTips[i].localPosition-pointer:Vector3.zero;break;
            }
            TickReturningWires(dt);
            if(wireHeld<0)return;
            if(hold&&TryWirePointer(ray,out Vector3 end)){
                if(!press)wireGrabAge+=dt;
                SetWorldCable(wireHeld,end+wireGrabOffset*(1f-Mathf.SmoothStep(0f,1f,Mathf.Clamp01(wireGrabAge/.14f))));
            }
            if(!hold||release){
                int slot=-1;for(int j=0;j<4;j++)if(WorldHit(worldSocketHits[j],ray)){slot=j;break;}
                if(LinkWire(wireHeld,slot)){
                    SetWorldCable(wireHeld,worldSockets[slot].localPosition+Vector3.forward*.018f);jobFeedback="TERMINAL LOCKED";
                }else {
                    wireReturnFrom[wireHeld]=worldWireTips[wireHeld].localPosition;
                    wireReturnAge[wireHeld]=0f;wireReturning[wireHeld]=true;
                    if(slot>=0)jobFeedback="WRONG TERMINAL";
                }
                wireHeld=-1;
            }
        }
        bool TryWirePointer(Ray ray,out Vector3 pointer)
        {
            if(!WorldPoint(ray,worldWiring,.084f,out pointer))return false;
            pointer=new Vector3(Mathf.Clamp(pointer.x,-.194f,.181f),Mathf.Clamp(pointer.y,-.24f,.24f),.084f);return true;
        }
        void TickReturningWires(float dt)
        {
            for(int i=0;i<wireReturning.Length;i++){
                if(!wireReturning[i]||i==wireHeld||linkedWires[i])continue;
                wireReturnAge[i]=Mathf.Min(WireReturnSeconds,wireReturnAge[i]+dt);
                float u=wireReturnAge[i]/WireReturnSeconds;
                var point=Vector3.Lerp(wireReturnFrom[i],worldWireRest[i],Mathf.SmoothStep(0f,1f,u));
                point.z+=.016f*Mathf.Sin(u*Mathf.PI);
                SetWorldCable(i,point);
                if(u>=1f)wireReturning[i]=false;
            }
        }
        void DrawWorldHelp(float sw,float sh)
        {
            if(jobZoom<.40f)return;
            if(screwHeld>=0)DrawScrewCheck(sw,sh);
            string command=panelWorkComplete?(worldDoorAngle>.1f?"RESTORED  /  CLOSING COVER":"RESTORED"):ScrewsLeft()>0?
                (screwHeld>=0?$"CLICK OR PRESS {PlayerKeyLabel(KeyCode.Space)} IN THE MARKED ARC":"REMOVE THE TWO LEFT-SIDE PINS"):
                worldDoorAngle<92f?"OPENING ACCESS COVER":PanelReady()?"CLICK THE GREEN RESET LEVER":
                panelJob==1?"DRAG THE PLUGS TO MATCHING SOCKETS":
                panelJob==0?"CLICK EACH SELECTOR TO MATCH ITS TARGET":"DRAG THE PHASE FADER TO ALIGN THE TRACES";
            float w=Mathf.Min(sw-30,480);var r=new Rect((sw-w)*.5f,sh-68,w,49);
            HudPanel(r,panelWorkComplete||PanelReady()?HudMint:HudAmber);
            GUI.Label(new Rect(r.x+12,r.y+4,w-24,20),command,footer);
            GUI.Label(new Rect(r.x+12,r.y+23,w-24,20),string.IsNullOrEmpty(jobFeedback)?"ESC  /  BACK":jobFeedback,footer);
        }

        static readonly Color HudSteel = new Color(.075f,.125f,.15f,.96f);
        static readonly Color HudEdge = new Color(.23f,.39f,.41f,.9f);
        static readonly Color HudMint = new Color(.42f,1f,.81f);
        static readonly Color HudAmber = new Color(1f,.74f,.34f);
        static readonly Color HudRed = new Color(1f,.42f,.39f);
        GUIStyle hudClock, hudButton, hudCrewPrice;
        void OnGUI()
        {
            if(!RuntimeReady()){
                var box=new Rect((Screen.width-312)*.5f,(Screen.height-90)*.5f,312,90);
                GUI.Box(box,"The scene was reloaded by Unity");
                if(GUI.Button(new Rect(box.x+34,box.y+36,244,36),"Reload clean shift  /  R"))ReloadIncompleteEditorRun();
                return;
            }
            if(title==null){
                title=new GUIStyle(GUI.skin.label){fontSize=34,fontStyle=FontStyle.Bold};title.normal.textColor=new Color(.91f,.98f,1);
                info=new GUIStyle(GUI.skin.label){fontSize=16,fontStyle=FontStyle.Bold};info.normal.textColor=Color.white;
                task=new GUIStyle(info){alignment=TextAnchor.MiddleCenter};
                footer=new GUIStyle(GUI.skin.label){fontSize=12,fontStyle=FontStyle.Bold};footer.normal.textColor=new Color(.75f,.86f,.88f);
                hudClock=new GUIStyle(title){fontSize=25};
                hudButton=new GUIStyle(task); hudButton.normal.textColor=hudButton.hover.textColor=hudButton.active.textColor=new Color(.025f,.09f,.085f);
                 hudCrewPrice=new GUIStyle(hudButton){fontSize=12,wordWrap=false,padding=new RectOffset(0,0,0,0)};
            }
            float scale=Mathf.Min(Mathf.Clamp(Screen.height/780f,.76f,1.35f),Screen.width/520f);
            if(paused||complete)scale=Mathf.Min(scale,Screen.height/460f);
            if(playtestOpen)scale=Mathf.Min(scale,Mathf.Min(Screen.height/450f,Screen.width/645f));
            if(scale<=0)return;
            Matrix4x4 oldMatrix=GUI.matrix;
            GUI.matrix=oldMatrix*Matrix4x4.Scale(new Vector3(scale,scale,1));
            try { DrawNightHUD(Screen.width/scale,Screen.height/scale); DrawTutorial(Screen.width/scale,Screen.height/scale); }
            finally { GUI.matrix=oldMatrix; }
        }
        void DrawNightHUD(float sw,float sh)
        {
            if(DrawPlaytestPanel(sw,sh))return;
            if(paused&&(!complete||dispatchOpen||playerSettingsOpen)){DrawDispatchMenu(sw,sh);return;}
            int seconds=Mathf.CeilToInt(Mathf.Max(0,Duration-elapsed));
            Color status=integrity<38?HudRed:integrity<72?HudAmber:HudMint;
            HudPanel(new Rect(18,18,318,119),status);
            GUI.Label(new Rect(32,23,278,20),$"SHIFT {shiftLevel:00}   /   {shiftPassengerCount} PASSENGERS",footer);
            GUI.Label(new Rect(32,46,99,36),$"{seconds/60:00}:{seconds%60:00}",hudClock);
            GUI.Label(new Rect(31,77,102,18),"UNTIL ARRIVAL",footer);
            GUI.Label(new Rect(149,49,163,22),$"SYSTEMS  {Mathf.CeilToInt(integrity)}%",info);
            for(int i=0;i<16;i++){
                Color c=(i+.5f)/16f<=Mathf.Clamp01(integrity/100f)?status:new Color(.19f,.26f,.30f);
                Draw(new Rect(151+i*10,77,7,5),c);
            }
            for(int i=0;i<3;i++){
                float x=32+i*96;
                Color c=down[i]?HudAmber:HudMint;
                Draw(new Rect(x,102,92,24),new Color(.035f,.07f,.09f,.91f));
                Draw(new Rect(x+6,111,5,5),c);
                GUI.Label(new Rect(x+15,103,76,21),down[i]?$"0{i+1} FAULT":$"0{i+1} ONLINE",footer);
            }
            if(paused)
            {
                Draw(new Rect(0,0,sw,sh),new Color(.02f,.045f,.055f,.48f));
                 float w=474,x=(sw-w)*.5f,y=(sh-(complete?430f:244f))*.5f;
                Color accent=lost?HudRed:HudMint;
                 HudPanel(new Rect(x,y,w,complete?430:244),accent);
                for(int i=0;i<6;i++)Draw(new Rect(x+w-80+i*9,y+19,5,16),i<3?accent:HudEdge);
                GUI.Label(new Rect(x+23,y+17,w-104,22),complete?"TERMINAL / SHIFT COMPLETE":lost?"CONTROL / CRITICAL FAILURE":"RAIL OPERATIONS / SHIFT 03",footer);
                GUI.Label(new Rect(x+22,y+41,w-43,53),complete?"STATION REACHED":lost?"SIGNAL LOST":elapsed>0?"SHIFT PAUSED":"MIDNIGHT TRACK",title);
                GUI.Label(new Rect(x+23,y+96,w-45,25),complete?$"Available balance: {stationCredits} CR":lost?"The train's systems failed.":"Keep three cars online until arrival.",info);
                Draw(new Rect(x+23,y+131,w-46,1),HudEdge);
                if(!complete){
                    GUI.Label(new Rect(x+23,y+137,w-46,20),"WASD MOVE   /   SHIFT SPRINT   /   SPACE JUMP",footer);
                    GUI.Label(new Rect(x+23,y+156,w-46,20),"CTRL / C CROUCH   /   E REPAIR   /   F LIGHT",footer);
                }
                if(complete){
                     int hiredCount=0;
                     for(int i=0;i<CrewRoleCount;i++)if(crewHired[i])hiredCount++;
                     GUI.Label(new Rect(x+24,y+132,w-48,20),$"DEPOT / SPECIALIST OPERATORS  /  {hiredCount}/{CrewRoleCount} HIRED",footer);
                     for(int i=0;i<CrewRoleCount;i++)DrawDepotHireCard(new Rect(x+24,y+154+i*40f,w-48,36),i);
                     GUI.Label(new Rect(x+24,y+353,w-48,22),"1–5 HIRE  /  CREW JOINS NEXT SHIFT",footer);
                     var button=new Rect(x+24,y+380,208,34);
                    Draw(button,button.Contains(Event.current.mousePosition)?Color.white:HudMint);
                    if(GUI.Button(button,"Next shift  /  Enter",hudButton))AdvanceStation();
                    if(DispatchButton(new Rect(x+w-216,y+380,192,34),"Return to Main Menu",HudMint))RequestDispatchMainMenu();
                }else if(!lost){
                    var button=new Rect(x+24,y+193,208,34);
                    Draw(button,button.Contains(Event.current.mousePosition)?Color.white:HudMint);
                    Draw(new Rect(button.x,button.yMax-3,button.width,3),new Color(.19f,.54f,.45f));
                     if(GUI.Button(button,elapsed>0||stationBoarding?"Resume shift   >":"Start shift   >",hudButton))StartOrResumeNightShift();
                }else {
                    var button=new Rect(x+24,y+193,208,34);
                    Draw(button,button.Contains(Event.current.mousePosition)?Color.white:HudMint);
                    if(GUI.Button(button,"Restart shift  /  R",hudButton))ResetRun();
                }
                return;
            }
            if(stationBoarding)
            {
                float width=Mathf.Min(440f,sw-32f);
                var platformBanner=new Rect((sw-width)*.5f,sh*.68f,width,32f);
                HudPanel(platformBanner,HudMint);
                GUI.Label(platformBanner,stationDeparting?"STATION  /  PASSENGERS EXITING":"STATION  /  BOARDING",task);
                return;
            }
            int nearest=-1;
            for(int j=0;j<down.Length;j++)
                if(down[j]&&(nearest<0||Mathf.Abs(panels[j].position.z-motor.transform.position.z)<Mathf.Abs(panels[nearest].position.z-motor.transform.position.z)))nearest=j;
            if(nearest>=0||messageFor>0)
            {
                float w=Mathf.Min(sw-36,409);
                HudPanel(new Rect(18,146,w,56),nearest>=0?HudAmber:HudMint);
                string fix=nearest>=0?$"FAULT  /  CAR 0{nearest+1}  {CarNames[nearest].ToUpperInvariant()}":"SYSTEMS ONLINE";
                GUI.Label(new Rect(32,150,w-22,25),fix,info);
                GUI.Label(new Rect(32,173,w-22,21),messageFor>0?message:"Follow the yellow panel marker.",footer);
            }
            DrawStaminaHud(sh);
            if(manualCursorFree&&panelJob<0&&!ghostPanelActive){
                var cursorNote=new Rect(sw-231f,18f,213f,31f);
                HudPanel(cursorNote,HudAmber);
                GUI.Label(new Rect(cursorNote.x+11f,cursorNote.y+5f,194f,21f),"CURSOR FREE  /  V OR ALT TO LOCK",footer);
            }
            if(panelJob>=0){DrawWorldHelp(sw,sh);return;}
            DrawExtraFaultHud(sw,sh);
            DrawPassengerLuggageHud(sw,sh);
            DrawGhostAnnouncementHud(sw,sh);
            if(ghostPanelActive)return;
            DrawOverheatingVentHud(sw,sh);
            float cx=sw*.5f,cy=sh*.5f;
            Draw(new Rect(cx-5,cy-1,3,2),Color.white);
            Draw(new Rect(cx+2,cy-1,3,2),Color.white);
            int p=FindPanel();
            if(p>=0&&down[p]){
                float x=cx-171,y=sh*.68f;
                HudPanel(new Rect(x,y,342,70),HudAmber);
                Draw(new Rect(x+13,y+15,28,30),HudAmber);
                GUI.Label(new Rect(x+12,y+15,32,30),PlayerKeyLabel(KeyCode.E),hudCrewPrice);
                GUI.Label(new Rect(x+50,y+7,280,19),"PRESS TO OPEN PANEL",footer);
                GUI.Label(new Rect(x+50,y+25,280,24),Names[p].ToUpperInvariant(),info);
            }else if(seconds==0)GUI.Label(new Rect(0,sh*.68f,sw,30),"STATION AHEAD  /  RESTORE ALL SYSTEMS",task);
        }
        static readonly string[] DepotTitles={"Junction","Cabin Lights","Signal Relay","Seats","Traction"};
        static readonly string[] DepotDuties={"MATCHES THE JUNCTION FUSES","RESTORES CABIN POWER","REALIGNS THE SIGNAL WAVES","RESEATS AND BOLTS CHAIRS","RESETS TRACTION IN THE CAB"};
        void DrawDepotHireCard(Rect r,int role)
        {
            bool hired=crewHired[role];
            int price=CrewPrices[role], missing=Mathf.Max(0,price-stationCredits);
            bool available=!hired&&missing==0;
            Color accent=hired||role<3?HudMint:HudAmber;
            var evt=Event.current;
            bool hover=available && r.Contains(evt.mousePosition);
            Draw(r,hover?new Color(.14f,.235f,.25f):new Color(.051f,.096f,.12f));
            Draw(new Rect(r.x,r.y,r.width,1f),hover?accent:HudEdge);
            Draw(new Rect(r.x,r.yMax-1f,r.width,1f),HudEdge);
            Draw(new Rect(r.x,r.y,2f,r.height),available||hired?accent:HudEdge);
            Draw(new Rect(r.x+10f,r.y+8f,20f,20f),available||hired?accent:new Color(.37f,.47f,.49f));
            GUI.Label(new Rect(r.x+10f,r.y+8f,20f,20f),(role+1).ToString(),hudButton);
            GUI.Label(new Rect(r.x+40f,r.y,r.width-172f,21f),DepotTitles[role],info);
            GUI.Label(new Rect(r.x+41f,r.y+17f,r.width-172f,17f),DepotDuties[role],footer);
            var plate=new Rect(r.xMax-118f,r.y+5f,109f,26f);
            if(available)
            {
                Draw(plate,hover?Color.white:accent);
                Draw(new Rect(plate.x,plate.yMax-2f,plate.width,2f),new Color(.13f,.30f,.29f));
                 GUI.Label(plate,$"HIRE {price} CR",hudCrewPrice);
                if(GUI.Button(r,GUIContent.none,GUIStyle.none))HireTech(role);
            }
            else
            {
                Color marker=hired?HudMint:HudAmber;
                Draw(plate,new Color(.075f,.15f,.17f));
                Draw(new Rect(plate.x,plate.y,2f,plate.height),marker);
                var old=GUI.contentColor; GUI.contentColor=marker;
                GUI.Label(plate,hired?"ON ROSTER":$"NEED {missing} CR",task);
                GUI.contentColor=old;
            }
        }
        void HudPanel(Rect r,Color accent)
        {
            Draw(new Rect(r.x+3,r.y+4,r.width,r.height),new Color(.01f,.025f,.03f,.67f));
            Draw(r,HudSteel);
            Draw(new Rect(r.x,r.y,r.width,1),HudEdge);
            Draw(new Rect(r.xMax-1,r.y,1,r.height),HudEdge);
            Draw(new Rect(r.x,r.yMax-1,r.width,1),HudEdge);
            Draw(new Rect(r.x,r.y,3,r.height),accent);
        }

        void Draw(Rect r,Color color){var old=GUI.color;GUI.color=color;GUI.DrawTexture(r,Texture2D.whiteTexture);GUI.color=old;}

#if UNITY_EDITOR
        [MenuItem("Midnight Track/Open Prototype")]
        static void OpenPrototype()
        {
            if(EditorApplication.isPlaying||!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return;
            if(AssetDatabase.LoadAssetAtPath<SceneAsset>(PrototypePath)==null){
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                new GameObject("Midnight Track Prototype").AddComponent<NightRun>();
                EditorSceneManager.SaveScene(scene,PrototypePath);
            }else EditorSceneManager.OpenScene(PrototypePath,OpenSceneMode.Single);
        }
#endif
    }
}
