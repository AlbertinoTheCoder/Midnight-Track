using UnityEngine;

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        const int TrainingLights = 1;
        const string TrainingClipRoot = "MidnightTrackTutorial/";
        static readonly string[] TrainingLines = {
            "Control to rookie. I'm Captain Vale. Move around and watch your stamina. Running and jumping spend it. Up top, watch system integrity and the time until arrival.",
            "Cabin lights just went dark. Follow the yellow highlight to the power box in car two. Aim at it and use Interact.",
            "Click a screw. When the sweep crosses the green arc, click again to release it. Leave no screws in the cover.",
            "Match the cable colors to their sockets. Then pull the reset lever.",
            "Lights are back. Other boxes have different jobs. Match the fuse targets, or line up the relay traces. The rest? The train won't tell you. Good luck, rookie. Vale out."
        };
        bool tutorialActive;
        int trainingPhase;
        float trainingBeat;
        float trainingActivity;
        Vector3 trainingSpawn;
        AudioSource trainingVoice;
        bool trainingVoicePaused;

        const int TrainingArrowCount = 13;
        const float TrainingArrowStep = 1.16f;
        GameObject trainingRoute;
        Transform[] trainingArrows;
        Mesh trainingArrowMesh;
        Material trainingArrowMaterial;
        MaterialPropertyBlock trainingArrowTint;
        MeshRenderer[] trainingArrowRenderers;

        void CreateTrainingRoute()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (!shader) return;
            trainingRoute = new GameObject("Training route / Cabin Lights");
            trainingRoute.transform.SetParent(transform, false);
            trainingArrowMesh = new Mesh { name = "Training chevron" };
            trainingArrowMesh.vertices = new[] {
                new Vector3(-.25f,0f,-.21f), new Vector3(-.25f,0f,-.06f),
                new Vector3(0f,0f,.26f), new Vector3(.25f,0f,-.06f),
                new Vector3(.25f,0f,-.21f), new Vector3(0f,0f,.08f)
            };
            trainingArrowMesh.triangles = new[] { 0,1,2, 0,2,5, 5,2,3, 5,3,4 };
            trainingArrowMesh.RecalculateNormals();
            trainingArrowMesh.RecalculateBounds();
            trainingArrowMaterial = new Material(shader) { name = "Training arrow amber" };
            trainingArrowTint = new MaterialPropertyBlock();
            trainingArrows = new Transform[TrainingArrowCount];
            trainingArrowRenderers = new MeshRenderer[TrainingArrowCount];
            for (int i = 0; i < trainingArrows.Length; i++)
            {
                var arrow = new GameObject("Cabin Lights route arrow " + (i + 1));
                arrow.transform.SetParent(trainingRoute.transform, false);
                arrow.AddComponent<MeshFilter>().sharedMesh = trainingArrowMesh;
                var render = arrow.AddComponent<MeshRenderer>();
                render.sharedMaterial = trainingArrowMaterial;
                render.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                render.receiveShadows = false;
                trainingArrows[i] = arrow.transform;
                trainingArrowRenderers[i] = render;
            }
        }

        void ClearTrainingRoute()
        {
            if (trainingRoute)
            {
                trainingRoute.SetActive(false);
                Destroy(trainingRoute);
            }
            if (trainingArrowMaterial) Destroy(trainingArrowMaterial);
            if (trainingArrowMesh) Destroy(trainingArrowMesh);
            trainingRoute = null;
            trainingArrowMaterial = null;
            trainingArrowMesh = null;
            trainingArrows = null;
            trainingArrowRenderers = null;
        }

        void UpdateTrainingRoute()
        {
            bool visible = tutorialActive && !paused && !stationBoarding
                && trainingPhase > 0 && down[TrainingLights] && panelJob < 0 && panels[TrainingLights];
            if (!visible)
            {
                if (trainingRoute) trainingRoute.SetActive(false);
                return;
            }
            if (!trainingRoute) CreateTrainingRoute();
            if (!trainingRoute) return;
            trainingRoute.SetActive(true);
            var player = motor.transform.position;
            var panel = panels[TrainingLights].position;
            var start = new Vector3(Mathf.Clamp(player.x, -.68f, .68f), 0f, player.z);
            var bend = new Vector3(0f, 0f, panel.z);
            var goal = new Vector3(panel.x - .70f, 0f, panel.z);
            // Join the unobstructed center aisle first, then turn into the highlighted wall box.
            bool besideBox = Mathf.Abs(player.z - panel.z) < .58f && player.x > -.22f;
            if (besideBox) start = new Vector3(Mathf.Clamp(player.x, 0f, goal.x), 0f, panel.z);
            float joinDepth = Mathf.MoveTowards(start.z, bend.z, 1.0f);
            var join = besideBox ? start : new Vector3(0f, 0f, joinDepth);
            if (besideBox) bend = start;
            float a = Vector3.Distance(start, join), b = Vector3.Distance(join, bend), c = Vector3.Distance(bend, goal);
            float full = a + b + c;
            float time = Time.unscaledTime;
            for (int i = 0; i < TrainingArrowCount; i++)
            {
                float distance = .66f + i * TrainingArrowStep;
                var arrow = trainingArrows[i];
                bool on = distance < full + .04f;
                arrow.gameObject.SetActive(on);
                if (!on) continue;
                Vector3 p, dir;
                if (distance < a)
                {
                    p = Vector3.Lerp(start, join, distance / a);
                    dir = join - start;
                }
                else if (distance < a + b)
                {
                    p = Vector3.Lerp(join, bend, (distance - a) / b);
                    dir = bend - join;
                }
                else
                {
                    p = Vector3.Lerp(bend, goal, c > .01f ? (distance - a - b) / c : 1f);
                    dir = goal - bend;
                }
                // The two gangway thresholds sit above the runners.
                bool threshold = Mathf.Abs(p.z - 7f) < .93f || Mathf.Abs(p.z - 21f) < .93f;
                p.y = threshold ? .128f : .042f;
                arrow.SetPositionAndRotation(p, Quaternion.LookRotation(dir.sqrMagnitude > .0001f ? dir : Vector3.right));
                float glow = .5f + .5f * Mathf.Sin(time * 5.2f - i * .72f);
                var color = Color.Lerp(new Color(.96f,.55f,.09f), new Color(1f,.91f,.38f), glow);
                trainingArrowTint.SetColor("_BaseColor", color);
                trainingArrowTint.SetColor("_Color", color);
                trainingArrowRenderers[i].SetPropertyBlock(trainingArrowTint);
            }
        }


        void PauseTrainingVoice(bool pausedNow)
        {
            if (pausedNow && trainingRoute) trainingRoute.SetActive(false);
            if(!tutorialActive||!trainingVoice)return;
            if(pausedNow){if(trainingVoice.isPlaying){trainingVoice.Pause();trainingVoicePaused=true;}}
            else if(trainingVoicePaused){trainingVoice.UnPause();trainingVoicePaused=false;}
        }

        void BeginTutorial()
        {
            if (tutorialActive || !RuntimeReady()) return;
            tutorialActive = true;
            StartTutorialSandbox();
            trainingSpawn = motor.transform.position;
            trainingActivity = 0f;
            if (!trainingVoice)
            {
                trainingVoice = eyes.gameObject.AddComponent<AudioSource>();
                trainingVoice.playOnAwake = false;
                trainingVoice.spatialBlend = 0f;
                trainingVoice.priority = 12;
            }
            PlayTrainingLine(0);
        }

        void EndTutorial()
        {
            if (!tutorialActive) return;
            if (trainingVoice) trainingVoice.Stop();
            ClearTrainingRoute();
            trainingVoicePaused=false;
            ReturnFromTutorialSandbox();
            tutorialActive = false;
        }

        void PlayTrainingLine(int phase)
        {
            trainingPhase = phase;
            var clip = Resources.Load<AudioClip>(TrainingClipRoot + phase);
            trainingBeat = clip ? clip.length + .32f : Mathf.Max(3.2f, TrainingLines[phase].Length / 18f);
            if (!trainingVoice) return;
            trainingVoice.Stop();
            trainingVoice.clip = clip;
            trainingVoice.volume=PlayerSfx(1f); if (clip) trainingVoice.Play();
        }

        void TickTutorial(float dt)
        {
            if (!tutorialActive || paused || stationBoarding) return;
            trainingBeat -= dt;
            trainingActivity += dt;
            switch (trainingPhase)
            {
                case 0:
                    var delta = motor.transform.position - trainingSpawn;
                    if (trainingBeat <= 0f && (delta.x * delta.x + delta.z * delta.z >= .36f || trainingActivity >= 17f))
                    {
                        SetFault(TrainingLights, true);
                        PlaySystemCue(faultCue);
                        PlayTrainingLine(1);
                    }
                    break;
                case 1:
                    if (!down[TrainingLights]) PlayTrainingLine(4);
                    else if (trainingBeat <= 0f && panelJob == TrainingLights)
                        PlayTrainingLine(ScrewsLeft() > 0 ? 2 : 3);
                    break;
                case 2:
                    if (!down[TrainingLights]) PlayTrainingLine(4);
                    else if (trainingBeat <= 0f && panelJob == TrainingLights && ScrewsLeft() == 0) PlayTrainingLine(3);
                    break;
                case 3:
                    if (!down[TrainingLights]) PlayTrainingLine(4);
                    break;
                case 4:
                    if (trainingBeat <= 0f) EndTutorial();
                    break;
            }
            UpdateTrainingRoute();
        }

        string TrainingAction()
        {
            if (trainingPhase == 0) return $"MOVE  /  {PlayerKeyLabel(KeyCode.W)} {PlayerKeyLabel(KeyCode.A)} {PlayerKeyLabel(KeyCode.S)} {PlayerKeyLabel(KeyCode.D)}";
            if (!down[TrainingLights]) return "FAULT CLEARED  /  END OF TRAINING";
            if (panelJob != TrainingLights) return $"FOLLOW THE ARROWS  /  {PlayerKeyLabel(KeyCode.E)} AT CAR 02 POWER BOX";
            return ScrewsLeft() > 0 ? "LEFT PINS  /  CLICK AGAIN IN THE GREEN ARC" : "MATCH CABLE COLORS  /  PULL THE RESET LEVER";
        }

        void DrawTutorial(float sw,float sh)
        {
            if (!tutorialActive || paused || stationBoarding || footer == null) return;
            float w = Mathf.Min(534f, sw - 32f);
            float x = (sw - w) * .5f;
            float y = sw < 1230f ? 211f : 20f;
            bool showCaption = trainingBeat > 0f;
            float h = showCaption ? 110f : 56f;
            Color accent = down[TrainingLights] ? HudAmber : HudMint;
            HudPanel(new Rect(x, y, w, h), accent);
            GUI.Label(new Rect(x + 13, y + 6, w - 24, 19), "TRAINING  /  CAPTAIN VALE  /  RADIO LINK", footer);
            GUI.Label(new Rect(x + 13, y + 27, w - 24, 24), TrainingAction(), footer);
            if (!showCaption) return;
            var captions = new GUIStyle(footer) { fontSize = 14, fontStyle = FontStyle.Normal, wordWrap = true, alignment = TextAnchor.UpperLeft };
            captions.normal.textColor = Color.white;
            GUI.Label(new Rect(x + 13, y + 54, w - 24, h - 58), TrainingLines[trainingPhase], captions);
        }
    }
}