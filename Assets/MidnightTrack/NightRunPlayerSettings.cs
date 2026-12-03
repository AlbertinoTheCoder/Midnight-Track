using System;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace MidnightTrack
{
    public sealed partial class NightRun
    {
        const string SettingsPrefsKey="MidnightTrack.PlayerSettings.v1";
        static readonly KeyCode[] PlayerControlDefaults={
            KeyCode.W,KeyCode.S,KeyCode.A,KeyCode.D,KeyCode.E,
            KeyCode.Space,KeyCode.LeftShift,KeyCode.LeftControl,KeyCode.F
        };
        static readonly string[] PlayerControlNames={
            "Move forward","Move back","Move left","Move right","Interact / repair",
            "Jump / timing check","Sprint","Crouch","Flashlight"
        };
        [Serializable]
        sealed class RailPlayerSettings
        {
            public float master=1f,music=1f,effects=1f;
            public bool sprintToggle,crouchToggle;
            public int[] keys;
        }
        RailPlayerSettings railSettings;
        bool playerSettingsOpen, sprintSettingLatch,crouchSettingLatch;
        int sprintSettingFrame=-1,crouchSettingFrame=-1;
        int settingCapture=-1;
        string settingNotice="";
        Vector2 settingsScroll;

        RailPlayerSettings PlayerSettings()
        {
            if(railSettings!=null)return railSettings;
            try{
                var raw=PlayerPrefs.GetString(SettingsPrefsKey,"");
                if(!string.IsNullOrEmpty(raw))railSettings=JsonUtility.FromJson<RailPlayerSettings>(raw);
            }catch(ArgumentException){}
            if(railSettings==null)railSettings=new RailPlayerSettings();
            railSettings.master=SettingsVolume(railSettings.master);
            railSettings.music=SettingsVolume(railSettings.music);
            railSettings.effects=SettingsVolume(railSettings.effects);
            MigrateCursorBinding();
            if(!SettingsKeysValid(railSettings.keys))ResetSettingsBindings();
            return railSettings;
        }
        static float SettingsVolume(float v)=>float.IsNaN(v)||float.IsInfinity(v)?1f:Mathf.Clamp01(v);
        void MigrateCursorBinding()
        {
            var keys=railSettings.keys;
            if(keys==null||keys.Length!=PlayerControlDefaults.Length)return;
            for(int i=0;i<keys.Length;i++){
                if(keys[i]!=(int)KeyCode.V)continue;
                int fallback=(int)PlayerControlDefaults[i];
                if(Array.IndexOf(keys,fallback)<0){keys[i]=fallback;continue;}
                for(KeyCode k=KeyCode.A;k<=KeyCode.Z;k++){
                    if(k==KeyCode.C||!AllowedPlayerBinding(k)||Array.IndexOf(keys,(int)k)>=0)continue;
                    keys[i]=(int)k;break;
                }
            }
        }
        void ResetSettingsBindings()
        {
            railSettings.keys=new int[PlayerControlDefaults.Length];
            for(int i=0;i<railSettings.keys.Length;i++)railSettings.keys[i]=(int)PlayerControlDefaults[i];
        }
        static bool SettingsKeysValid(int[] values)
        {
            if(values==null||values.Length!=PlayerControlDefaults.Length)return false;
            for(int i=0;i<values.Length;i++){
                var k=(KeyCode)values[i];
                if(!AllowedPlayerBinding(k))return false;
                for(int j=0;j<i;j++)if(values[j]==values[i])return false;
                if(i!=7&&k==KeyCode.C&&values[7]==(int)KeyCode.LeftControl)return false;
            }
            return true;
        }
        void SavePlayerSettings()
        {
            PlayerPrefs.SetString(SettingsPrefsKey,JsonUtility.ToJson(PlayerSettings()));
            PlayerPrefs.Save();
        }
        static bool AllowedPlayerBinding(KeyCode k)
        {
            // Esc, Enter and the shift/retry/depot shortcuts stay fixed.
            if(k==KeyCode.P||k==KeyCode.R||k==KeyCode.V)return false;
            if(k>=KeyCode.A&&k<=KeyCode.Z)return true;
            if(k>=KeyCode.Alpha6&&k<=KeyCode.Alpha9||k==KeyCode.Alpha0)return true;
            return k==KeyCode.Space||k==KeyCode.UpArrow||k==KeyCode.DownArrow||k==KeyCode.LeftArrow||k==KeyCode.RightArrow
                ||k==KeyCode.LeftShift||k==KeyCode.RightShift||k==KeyCode.LeftControl||k==KeyCode.RightControl
                ||k==KeyCode.Home||k==KeyCode.End||k==KeyCode.PageUp||k==KeyCode.PageDown||k==KeyCode.Insert||k==KeyCode.Delete
                ||k==KeyCode.Comma||k==KeyCode.Period||k==KeyCode.Slash||k==KeyCode.Semicolon||k==KeyCode.Minus||k==KeyCode.Equals
                ||k==KeyCode.LeftBracket||k==KeyCode.RightBracket||k==KeyCode.Backslash||k==KeyCode.F1||k==KeyCode.F2
                ||k==KeyCode.F3||k==KeyCode.F4||k==KeyCode.F5||k==KeyCode.F6||k==KeyCode.F7||k==KeyCode.F8
                ||k==KeyCode.F9||k==KeyCode.F10||k==KeyCode.F11||k==KeyCode.F12;
        }
        #if ENABLE_INPUT_SYSTEM
        static readonly System.Collections.Generic.Dictionary<KeyCode,Key> SettingsInputKeys=new System.Collections.Generic.Dictionary<KeyCode,Key>();
        static Key SettingsInputKey(KeyCode k)
        {
            if(SettingsInputKeys.TryGetValue(k,out Key found))return found;
            switch(k){
                case KeyCode.LeftControl:found=Key.LeftCtrl;break;
                case KeyCode.RightControl:found=Key.RightCtrl;break;
                default:
                    string name=k.ToString();
                    if(name.StartsWith("Alpha",StringComparison.Ordinal))name="Digit"+name.Substring(5);
                    Enum.TryParse(name,true,out found);break;
            }
            SettingsInputKeys[k]=found;
            return found;
        }
        #endif
        static bool ReadPlayerSettingKey(KeyCode key,bool down)
        {
            #if ENABLE_INPUT_SYSTEM
            var keyboard=Keyboard.current;
            if(keyboard==null)return false;
            var mapped=SettingsInputKey(key);
            if(mapped==Key.None)return false;
            var control=keyboard[mapped];
            return down?control.wasPressedThisFrame:control.isPressed;
            #else
            return down?Input.GetKeyDown(key):Input.GetKey(key);
            #endif
        }
        bool TryPlayerBinding(KeyCode original,bool down,out bool value)
        {
            int ix=Array.IndexOf(PlayerControlDefaults,original);
            if(ix<0){value=false;return false;}
            var key=(KeyCode)PlayerSettings().keys[ix];
            value=ReadPlayerSettingKey(key,down)||(ix==7&&key==KeyCode.LeftControl&&ReadPlayerSettingKey(KeyCode.C,down));
            return true;
        }
        bool PlayerSprintActive()
        {
            if(!PlayerSettings().sprintToggle)return Held(KeyCode.LeftShift);
            if(sprintSettingFrame!=Time.frameCount&&Press(KeyCode.LeftShift)){
                sprintSettingFrame=Time.frameCount;sprintSettingLatch=!sprintSettingLatch;
            }
            return sprintSettingLatch;
        }
        bool PlayerCrouchActive()
        {
            if(!PlayerSettings().crouchToggle)return Held(KeyCode.LeftControl);
            if(crouchSettingFrame!=Time.frameCount&&Press(KeyCode.LeftControl)){
                crouchSettingFrame=Time.frameCount;crouchSettingLatch=!crouchSettingLatch;
            }
            return crouchSettingLatch;
        }
        void ResetPlayerInputToggles(){sprintSettingLatch=crouchSettingLatch=false;}
        string PlayerKeyLabel(KeyCode original)
        {
            int ix=Array.IndexOf(PlayerControlDefaults,original);
            var key=ix>=0?(KeyCode)PlayerSettings().keys[ix]:original;
            switch(key){
                case KeyCode.LeftShift:return "SHIFT";
                case KeyCode.RightShift:return "R SHIFT";
                case KeyCode.LeftControl:return "CTRL";
                case KeyCode.RightControl:return "R CTRL";
                case KeyCode.UpArrow:return "UP";
                case KeyCode.DownArrow:return "DOWN";
                case KeyCode.LeftArrow:return "LEFT";
                case KeyCode.RightArrow:return "RIGHT";
                case KeyCode.PageUp:return "PG UP";
                case KeyCode.PageDown:return "PG DOWN";
                default:
                    string label=key.ToString();
                    return key>=KeyCode.Alpha0&&key<=KeyCode.Alpha9?label.Substring(5):label.ToUpperInvariant();
            }
        }
        float PlayerSfx(float volume)=>volume*PlayerSettings().effects;
        void ApplyPlayerAudio()
        {
            var s=PlayerSettings();
            AudioListener.volume=s.master;
            if(nightScore)nightScore.volume=.31f*s.music;
            if(railSfx)railSfx.volume=s.effects;
            if(screwPanelAudio)screwPanelAudio.volume=s.effects;
            if(ghostSpeaker)ghostSpeaker.volume=.88f*s.effects;
            if(ventRattle)ventRattle.volume=.23f*s.effects;
        }
        bool TickPlayerSettingsInput()
        {
            if(!playerSettingsOpen)return false;
            if(Press(KeyCode.Escape)){
                if(settingCapture>=0){settingCapture=-1;settingNotice="Binding unchanged.";}
                else ClosePlayerSettings();
            }
            return true;
        }
        void ClosePlayerSettings()
        {
            playerSettingsOpen=false;settingCapture=-1;settingNotice="";
            SavePlayerSettings();
        }
        void ApplyCapturedPlayerKey()
        {
            var e=Event.current;
            if(settingCapture<0||e==null||e.type!=EventType.KeyDown||e.keyCode==KeyCode.None)return;
            var k=e.keyCode;e.Use();
            if(k==KeyCode.Escape){settingCapture=-1;settingNotice="Binding unchanged.";return;}
            var s=PlayerSettings();
            if(!AllowedPlayerBinding(k)){settingNotice="That key is reserved. Try another.";return;}
            for(int i=0;i<s.keys.Length;i++){
                if(i!=settingCapture&&s.keys[i]==(int)k){settingNotice="Already assigned to "+PlayerControlNames[i]+".";return;}
            }
            if(settingCapture!=7&&k==KeyCode.C&&s.keys[7]==(int)KeyCode.LeftControl){
                settingNotice="C is the default crouch alternate.";return;
            }
            if(settingCapture==7&&k==KeyCode.LeftControl){
                for(int i=0;i<s.keys.Length;i++)if(i!=7&&s.keys[i]==(int)KeyCode.C){
                    settingNotice="C is in use. Choose another crouch key.";return;
                }
            }
            s.keys[settingCapture]=(int)k;
            settingNotice=PlayerControlNames[settingCapture]+" updated.";
            settingCapture=-1;ResetPlayerInputToggles();SavePlayerSettings();
        }
        static readonly Color SettingsInk=new Color(.030f,.055f,.090f,.99f);
        static readonly Color SettingsCardFill=new Color(.054f,.079f,.115f,1f);
        static readonly Color SettingsSlot=new Color(.077f,.106f,.147f,1f);
        static readonly Color SettingsEdge=new Color(.17f,.22f,.28f,1f);
        static readonly Color SettingsPaper=new Color(.96f,.93f,.86f,1f);
        static readonly Color SettingsMuted=new Color(.68f,.73f,.76f,1f);
        static readonly Color SettingsBrass=new Color(.79f,.58f,.33f,1f);
        static readonly Color SettingsSignal=new Color(.52f,.87f,.73f,1f);
        GUIStyle settingsDisplay,settingsSection,settingsLabel,settingsFine,settingsRight,settingsPlateStyle,settingsTrack,settingsThumb;

        void PrepareSettingsStyles()
        {
            if(settingsDisplay!=null)return;
            settingsDisplay=new GUIStyle(title){fontSize=33,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(0,0,0,0)};
            settingsSection=new GUIStyle(info){fontSize=17,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(0,0,0,0)};
            settingsLabel=new GUIStyle(info){fontSize=14,fontStyle=FontStyle.Normal,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(0,0,0,0)};
            settingsFine=new GUIStyle(footer){fontSize=11,alignment=TextAnchor.MiddleLeft,padding=new RectOffset(0,0,0,0)};
            settingsRight=new GUIStyle(settingsFine){alignment=TextAnchor.MiddleRight};
            settingsPlateStyle=new GUIStyle(settingsFine){alignment=TextAnchor.MiddleCenter};
            settingsTrack=new GUIStyle(GUIStyle.none){fixedHeight=24};
            settingsThumb=new GUIStyle(GUIStyle.none){fixedWidth=12,fixedHeight=24};
        }
        void SettingsText(Rect bounds,string text,GUIStyle style,Color tint)
        {
            style.normal.textColor=tint;
            GUI.Label(bounds,text,style);
        }
        void SettingsRule(Rect bounds,Color tint){Draw(bounds,tint);}
        void SettingsCard(Rect r,string number,string name)
        {
            Draw(r,SettingsCardFill);
            Draw(new Rect(r.x,r.y,r.width,1),SettingsEdge);
            Draw(new Rect(r.x,r.y,2,r.height),SettingsEdge);
            Draw(new Rect(r.x,r.yMax-1,r.width,1),SettingsEdge);
            SettingsText(new Rect(r.x+14,r.y+10,27,23),number,settingsFine,SettingsBrass);
            Draw(new Rect(r.x+43,r.y+16,1,11),SettingsEdge);
            SettingsText(new Rect(r.x+52,r.y+8,r.width-65,26),name,settingsSection,SettingsPaper);
            SettingsRule(new Rect(r.x+14,r.y+40,r.width-28,1),SettingsEdge);
        }
        bool SettingPlate(Rect at,string label,Color accent,bool active=false)
        {
            bool hover=at.Contains(Event.current.mousePosition);
            Draw(at,hover?new Color(.14f,.19f,.24f):SettingsSlot);
            if(active)Draw(at,new Color(.11f,.23f,.22f));
            Draw(new Rect(at.x,at.y,at.width,1),hover||active?accent:SettingsEdge);
            Draw(new Rect(at.x,at.yMax-1,at.width,1),SettingsEdge);
            if(active)Draw(new Rect(at.x+3,at.y+at.height*.5f-2,4,4),accent);
            SettingsText(at,label,settingsPlateStyle,active||hover?accent:SettingsPaper);
            return GUI.Button(at,GUIContent.none,GUIStyle.none);
        }
        float DrawSettingVolume(Rect row,string label,float value)
        {
            SettingsText(new Rect(row.x,row.y,68,row.height),label,settingsLabel,SettingsPaper);
            var range=new Rect(row.x+75,row.y+3,row.width-119,row.height-6);
            float next=GUI.HorizontalSlider(range,value,0f,1f,settingsTrack,settingsThumb);
            float fill=range.x+6f+(range.width-12f)*next;
            float mid=row.y+row.height*.5f;
            Draw(new Rect(range.x+6f,mid-2f,range.width-12f,4f),SettingsEdge);
            Draw(new Rect(range.x+6f,mid-2f,Mathf.Max(0,fill-range.x-6f),4f),SettingsBrass);
            Draw(new Rect(fill-2.5f,mid-6f,5f,12f),SettingsPaper);
            SettingsText(new Rect(row.xMax-40f,row.y,40f,row.height),Mathf.RoundToInt(next*100f)+"%",settingsRight,SettingsMuted);
            return next;
        }
        void DrawSettingMovement(Rect row,string name,ref bool toggle)
        {
            SettingsText(new Rect(row.x,row.y,row.width-143f,row.height),name,settingsLabel,SettingsPaper);
            float splitX=row.xMax-140f;
            if(SettingPlate(new Rect(splitX,row.y+3,66,row.height-6),"HOLD",SettingsSignal,!toggle)&&toggle){
                toggle=false; ResetPlayerInputToggles();SavePlayerSettings();
            }
            if(SettingPlate(new Rect(splitX+70,row.y+3,70,row.height-6),"TOGGLE",SettingsSignal,toggle)&&!toggle){
                toggle=true; ResetPlayerInputToggles();SavePlayerSettings();
            }
        }
        void DrawPlayerSettings(float sw,float sh)
        {
            var s=PlayerSettings();
            ApplyCapturedPlayerKey();
            PrepareSettingsStyles();
            Draw(new Rect(0,0,sw,sh),new Color(.015f,.024f,.043f,.84f));
            float w=Mathf.Min(900f,sw-32f),h=Mathf.Min(650f,sh-28f);
            float x=(sw-w)*.5f,y=(sh-h)*.5f;
            Draw(new Rect(x+5,y+7,w,h),new Color(.008f,.014f,.025f,.72f));
            Draw(new Rect(x,y,w,h),SettingsInk);
            Draw(new Rect(x,y,w,1f),SettingsEdge);
            Draw(new Rect(x,y,2f,h),SettingsBrass);
            Draw(new Rect(x+w-1f,y,1f,h),SettingsEdge);
            Draw(new Rect(x,y+h-1f,w,1f),SettingsEdge);
            SettingsText(new Rect(x+26f,y+14f,w-152f,18f),"MIDNIGHT TRACK  /  RAIL OPERATIONS",settingsFine,SettingsBrass);
            SettingsText(new Rect(x+24f,y+29f,w-162f,46f),"Settings",settingsDisplay,SettingsPaper);
            SettingRailHeader(x+25f,y+85f,w-50f);
            if(DispatchAtMainMenu&&CanWriteDispatchSave&&SettingPlate(new Rect(x+w-285f,y+24f,152f,31f),"RESET PROGRESS",HudRed)){
                settingCapture=-1;dispatchPending=-5;
            }
            if(SettingPlate(new Rect(x+w-122f,y+24f,94f,31f),"BACK  /  ESC",SettingsBrass)){ClosePlayerSettings();return;}
            float left=x+24f, top=y+107f, viewH=h-174f, inside=w-68f;
            bool stacked=inside<635f;
            float sideW=stacked?inside:Mathf.Min(323f,(inside-16f)*.44f);
            float right=stacked?0:sideW+16f;
            float rightY=stacked?306f:0f,rightW=stacked?inside:inside-right;
            float viewContent=stacked?680f:366f;
            settingsScroll=GUI.BeginScrollView(new Rect(left,top,w-46f,viewH),settingsScroll,new Rect(0,0,inside,viewContent));
            try{
                SettingsCard(new Rect(0,0,sideW,158),"01","Sound");
                float master=DrawSettingVolume(new Rect(14,48,sideW-28,31),"Master",s.master);
                float music=DrawSettingVolume(new Rect(14,81,sideW-28,31),"Music",s.music);
                float effects=DrawSettingVolume(new Rect(14,114,sideW-28,31),"Effects",s.effects);
                if(!Mathf.Approximately(master,s.master)||!Mathf.Approximately(music,s.music)||!Mathf.Approximately(effects,s.effects)){
                    s.master=master;s.music=music;s.effects=effects;ApplyPlayerAudio();SavePlayerSettings();
                }
                SettingsCard(new Rect(0,173,sideW,119),"02","Movement mode");
                DrawSettingMovement(new Rect(14,221,sideW-28,30),"Sprint",ref s.sprintToggle);
                DrawSettingMovement(new Rect(14,254,sideW-28,30),"Crouch",ref s.crouchToggle);
                SettingsCard(new Rect(right,rightY,rightW,366),"03","Keybinds");
                SettingsText(new Rect(right+14,rightY+45,rightW-29,23),"SELECT A KEYCAP TO REBIND",settingsFine,SettingsMuted);
                for(int i=0;i<PlayerControlNames.Length;i++){
                    float row=rightY+71f+i*31f, rx=right+14f, rw=rightW-28f;
                    if((i&1)==0)Draw(new Rect(rx,row,rw,29),SettingsInk);
                    SettingsText(new Rect(rx+8,row,rw-140f,28),PlayerControlNames[i],settingsLabel,SettingsPaper);
                    string label=settingCapture==i?"PRESS A KEY":PlayerKeyLabel(PlayerControlDefaults[i]);
                    if(i==7&&s.keys[i]==(int)KeyCode.LeftControl&&settingCapture!=i)label+=" / C";
                    if(SettingPlate(new Rect(rx+rw-122,row+2f,116,24f),label,settingCapture==i?SettingsBrass:SettingsSignal,settingCapture==i)){
                        GUI.FocusControl(null);settingCapture=i;settingNotice="Press Esc to cancel.";
                    }
                }
            }finally{GUI.EndScrollView();}
            SettingsRule(new Rect(x+24f,y+h-58f,w-48f,1),SettingsEdge);
            if(SettingPlate(new Rect(left,y+h-45f,155f,29f),"RESTORE DEFAULTS",SettingsBrass)){
                railSettings=new RailPlayerSettings();ResetSettingsBindings();
                settingCapture=-1;settingNotice="Defaults restored.";
                ResetPlayerInputToggles();ApplyPlayerAudio();SavePlayerSettings();
            }
            string note=string.IsNullOrEmpty(settingNotice)?"CHANGES SAVE AUTOMATICALLY":settingNotice;
            SettingsText(new Rect(left+169f,y+h-44f,w-218f,29f),note,settingsRight,settingCapture>=0?SettingsBrass:SettingsMuted);
        }
        void SettingRailHeader(float x,float y,float width)
        {
            Draw(new Rect(x,y,width,1),SettingsBrass);
            Draw(new Rect(x,y-2,5,5),SettingsBrass);
            Draw(new Rect(x+width-5,y-2,5,5),SettingsEdge);
            Draw(new Rect(x+width-20,y-2,5,5),SettingsEdge);
            Draw(new Rect(x+width-35,y-2,5,5),SettingsSignal);
        }
    }
}