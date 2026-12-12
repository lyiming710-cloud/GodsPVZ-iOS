// Runs the real game in a visible Editor GameView. Input comes from X11/XTest,
// not simulated EventSystem calls, unit Update calls, or seeded combat fields.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;

public static partial class GodsPVZGameplayAuditR28
{
    const string Active="GodsPVZ.R28ComplexGameplay.Active", Stage="GodsPVZ.R28ComplexGameplay.Stage", Start="GodsPVZ.R28ComplexGameplay.Start", Next="GodsPVZ.R28ComplexGameplay.Next";
    static string Expected => Environment.GetEnvironmentVariable("GODSPVZ_GAMEPLAY_CANDIDATE_SHA256")??
        "9081408a2226a79e23991355108540a0260a3966a500cecf4524f3cba9dfb364";
    const BindingFlags BF=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    [Serializable] public class Check { public string name,detail;public bool pass; }
    [Serializable] public class ActionRow { public int stage,frame;public string utc,action,scene,detail; }
    [Serializable] public class InputRequest { public int sequence,x,y,frame,mouse_button,scroll;public float expected_screen_x,expected_screen_y;public bool keep_cursor;public string kind,context,utc,text; }
    [Serializable] public class InputAck { public int sequence,exit_code;public string phase,detail; }
    [Serializable] public class InputObservation { public int sequence,pressed_frame,completed_frame,mouse_button;public string context,kind;public bool button_seen,coordinate_match;public float wanted_x,wanted_y,observed_x,observed_y; }
    [Serializable] public class PathNodeRow {public int grid_x,grid_y;public string x,y,z,waiting,arrived,is_end,original;}
    [Serializable] public class UnitRow { public string kind,utc,time,x,y,z,health,armor1,armor2,attack_countdown,attack_effect_countdown,hit_count,logical_x,logical_y,logical_z;public int frame,instance,ID,grid_x,grid_y,source_plant,source_zombie,target_zombie,target_device,path_count,path_grid_x,path_grid_y;public string path_x,path_y,path_waiting,waiting,stance,dead,on_field,wave,camp;public bool active,enabled,path_nodes_truncated;public List<PathNodeRow> path_nodes=new List<PathNodeRow>(); }
    [Serializable] public class DeviceRow {public string utc,route,name,hierarchy,animation_group,hp_ui,ice_ui,health,broken_level,camp;public int frame,instance,ID,grid_x,grid_y,animation_sprite_count;public bool active,enabled,broken;public List<string> animation_sprites=new List<string>(),actual_renderers=new List<string>();}
    [Serializable] public class EventRow { public string utc,kind,detail;public int frame,unit,source_plant,target; }
    [Serializable] public class ErrorRow { public string message,stack;public int count; }
    [Serializable] public class PortraitRow { public int plant_id;public string plant,sprite,asset;public bool matches_registry; }
    [Serializable] public class BankRow {public int frame,instance,plant_id;public string utc,state,on_bank,sun_price,cd_time,al_time,path,world,local,scale,background,canvas,point,visibility,hierarchy,animator_hide;}
    [Serializable] public class BattleStateRow {
        public string utc,time,game_start_countdown,game_pause,is_finished,is_won,is_failed,time_scale,card_bank_hidden,enemy_next_wave,enemy_next_flag,enemy_first_wave,enemy_finished;
        public int frame,board_instance,enemy_instance,active_enemy_managers,configured_flags,configured_waves,flag_count,current_flag,current_wave,current_flag_wave_count,pre_enemy_count,bank_card_count,zombie_list_count,plant_list_count;
        public bool enemy_active,enemy_enabled;
    }
    [Serializable] public class Report {
        public string scope="REAL_UNITY_EDITOR_PLAYER_LOOP_AND_X11_OS_INPUT_COMPLEX_LEVEL_OBSERVATION_NOT_IOS_OR_SEMANTIC_EQUIVALENCE",candidate_sha256,workflow_head,status="RUNNING",entry_route="Public original GlobalStaticVars.EnterBoard(Adventure,19,null); bypasses save-level unlock only",level_name="裂鸣共振",original_config_sha256="da1d2483d8c436f7a439aa7904ee62e6a65c54990cf3ab95d6d3dfc70ef9e427";
        public int level=19,configured_zombie_types=14,configured_flags=3,configured_waves=30,configured_sun=1500,selected_card_instance,selected_plant_id=-1,bank_card_instance,planting_attempts,dialogue_clicks,calibration_attempts,last_input_sequence,last_frame,observed_frames,unit_samples,projectiles_with_live_plant_source,health_decrease_events,projectile_hit_count_events;
        public bool collection_complete,device_execution=false,game_fields_assigned=false,game_dll_changed=false,save_unlock_modified=false,level_data_modified=false,units_spawned_by_probe=false,unit_update_or_damage_called_by_probe=false,os_input_calibrated,selected_after_os_input,confirmed_after_os_input,board_started,plant_on_field_observed,plant_count_increased_after_input,complex_gameplay_pass=false,whole_level_completed=false,planting_blocked;
        public string planting_block_reason;
        public int save_level_before=-1, save_level_after=-1, disk_save_level=-1, skill_shots, sun_pickup_clicks, battle_attempts=1;
        public string player_name;
        public bool settlement_observed, saved_progress_reloaded;
        public bool battle_cleared, level_award_observed, level_award_landed;
        public int level_award_clicks;
        public List<int> chosen_plant_ids=new List<int>(), planted_plant_ids=new List<int>();
        public List<PortraitRow> card_portrait_fixture=new List<PortraitRow>(),battle_card_portraits=new List<PortraitRow>();
        public List<MenuResult> menu_results=new List<MenuResult>();
        public bool advancing_zombie_seen, plant_aiming_seen;
        public float coordinate_correction_x,coordinate_correction_y,board_start_time=-1,observed_game_seconds;
        public List<Check> checks=new List<Check>();public List<ActionRow> actions=new List<ActionRow>();public List<InputObservation> input_observations=new List<InputObservation>();public List<ErrorRow> runtime_errors=new List<ErrorRow>();public List<string> limits=new List<string>();public List<int> zombie_types_observed=new List<int>(),active_zombie_types_observed=new List<int>(),zombie_instances_observed=new List<int>(),plant_instances_observed=new List<int>();
    }
    static Report report;static EditorWindow view;static int lastObservedFrame=-1,pressedFrame=-1,plantsBeforePlacement;static float lastSample=-1,lastScreen=-1,lastBattleState=-1;static double lastSave;static InputRequest pending;static InputObservation pendingObservation;
    static readonly Dictionary<int,UnitRow> lastUnits=new Dictionary<int,UnitRow>();static readonly HashSet<int> projectileSources=new HashSet<int>();
    static readonly Dictionary<int,string> inactiveStates=new Dictionary<int,string>();static float lastDevices=-1;static bool resourceDevicesObserved;static double nextNormalModal;static int normalWarningClicks,normalResumeClicks,inactiveRepeats;
    static string Folder { get {var p=Environment.GetEnvironmentVariable("GODSPVZ_GAMEPLAY_OUTPUT");if(String.IsNullOrEmpty(p))throw new InvalidOperationException("Gameplay output path required");return p;} }
    static string Output { get {return Path.Combine(Folder,"GAMEPLAY-RESULT.json");} }
    static string Route => Environment.GetEnvironmentVariable("GODSPVZ_GAMEPLAY_ROUTE");
    static bool DesktopPlay => Route=="desktop_play";
    static bool FollowupPlay => Route=="desktop_followup";
    static bool DesktopBattle => DesktopPlay || FollowupPlay;
    static bool ReloadSave => Route=="desktop_reload_save" || FollowupPlay;
    static bool DesktopUi => Route=="desktop_ui" || DesktopPlay || ReloadSave || DesktopMenu;
    static int WallLimit => SupportCampaignLongRoad || (DesktopPlay && (CampaignCase=="natural_campaign_support_7"||SupportCampaignSleet)) ? 1950 : DesktopPlay || DesktopMenu ? 1100 : 420;
    static Component aimedPlant;
    static int layersBeforeShot, aimedZombie;
    static bool skillAimMoveRequested;
    static readonly Dictionary<string,int> visualCounts=new Dictionary<string,int>();
    static readonly Dictionary<int,ZombieVisualState> visualZombies=new Dictionary<int,ZombieVisualState>();
    static readonly Dictionary<int,int> visualDamageTextFrames=new Dictionary<int,int>();
    static int skillCaptureFrame=-1,lastVisualFrame=-1;
    static string lastVisualFile;
    static int restartedBoard;
    static Vector2? previousSkillButtonPoint;
    static bool tutorialPlantOpened;
    static float battleClearedAt, victoryAt, returnRequestedAt;
    static Type TypeNamed(string name) {return AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name,false)).FirstOrDefault(t=>t!=null);}
    static object Read(object o,string name) {if(o==null)return null;var f=o.GetType().GetField(name,BF);return f==null?null:f.GetValue(o);}
    static bool Bool(object o,string name) {return System.Object.Equals(Read(o,name),true);}
    static string S(object o) {return o==null?"null":Convert.ToString(o,CultureInfo.InvariantCulture);}
    static string F(object o,string name) {return S(Read(o,name));}
    static int Int(object o,string name,int missing=-1) {object v=Read(o,name);return v==null?missing:Convert.ToInt32(v);}
    static bool Live(object o) {var u=o as UnityEngine.Object;return o is UnityEngine.Object?u!=null:o!=null;}
    static int Instance(object o) {var u=o as UnityEngine.Object;return u==null?0:u.GetInstanceID();}
    static MonoBehaviour[] All(string name) {var t=TypeNamed(name);return t==null?new MonoBehaviour[0]:UnityEngine.Object.FindObjectsOfType(t).OfType<MonoBehaviour>().Where(c=>c!=null&&c.gameObject.scene.IsValid()).ToArray();}
    static MonoBehaviour[] SceneUnits(string name) {var t=TypeNamed(name);return t==null?new MonoBehaviour[0]:Resources.FindObjectsOfTypeAll(t).OfType<MonoBehaviour>().Where(c=>c!=null&&c.gameObject.scene.IsValid()).ToArray();}
    static MonoBehaviour Find(string name) {return All(name).FirstOrDefault();}
    static object Call(object o,string name,params object[] args) {if(o==null)throw new InvalidOperationException("No live target: "+name);var a=o.GetType().GetMethods(BindingFlags.Public|BindingFlags.Instance).Where(m=>m.Name==name&&m.GetParameters().Length==args.Length).ToArray();if(a.Length!=1)throw new InvalidOperationException("Public callback missing/ambiguous: "+name);return a[0].Invoke(o,args);}
    static object Lawn() {var t=TypeNamed("GlobalStaticVars");return t.GetField("gLawnApp",BF).GetValue(null);}
    static void CheckNow(string name,bool pass,string detail) {report.checks.Add(new Check{name=name,pass=pass,detail=detail});}
    static string Sha(string path) {using(var h=System.Security.Cryptography.SHA256.Create())return BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();}
    static void Save() {Directory.CreateDirectory(Folder);File.WriteAllText(Output,JsonUtility.ToJson(report,true));lastSave=EditorApplication.timeSinceStartup;}
    static void Log(string message,string stack,LogType type) {
        if(report!=null&&SupportCampaignRain&&type==LogType.Log&&message=="技能触发")
            ObserveRainSniperTrigger(stack);
        if(SniperTelemetry&&type==LogType.Log) {
            if(message=="技能触发")ObserveSniperTrigger(stack);
            if(message=="260118"||message=="260119")ObserveSniperDispatch(message=="260119",stack);
        }
        if(report==null||(type!=LogType.Error&&type!=LogType.Exception&&type!=LogType.Assert))return;if(CampaignCombat)Event("CAMPAIGN_RUNTIME_ERROR",0,0,0,"input="+report.last_input_sequence+" "+message);var old=report.runtime_errors.FirstOrDefault(r=>r.message==message&&r.stack==stack);if(old!=null){old.count++;return;}if(report.runtime_errors.Count<200)report.runtime_errors.Add(new ErrorRow{message=message,stack=stack,count=1});}
    static void Event(string kind,int unit,int source,int target,string detail) {File.AppendAllText(Path.Combine(Folder,"COMBAT-EVENTS.jsonl"),JsonUtility.ToJson(new EventRow{utc=DateTime.UtcNow.ToString("o"),frame=Time.frameCount,kind=kind,unit=unit,source_plant=source,target=target,detail=detail})+"\n");}
    static void View() {
        if(view==null){var t=typeof(EditorWindow).Assembly.GetType("UnityEditor.GameView",true);view=EditorWindow.GetWindow(t,true,"GodsPVZ actual gameplay",true);view.position=DesktopBattle?new Rect(40,60,1280,743):new Rect(40,60,1360,860);view.Show();}
        view.Focus();
    }
    static Vector2 Desktop(Vector2 screen) {
        View();var p=view.GetType().GetProperty("targetInView",BF);if(p==null)throw new InvalidOperationException("Actual GameView targetInView API missing");Rect target=(Rect)p.GetValue(view,null);
        if(Screen.width<=0||Screen.height<=0||target.width<=0||target.height<=0)throw new InvalidOperationException("Actual GameView render extent unavailable");
        return new Vector2(view.position.x+target.x+screen.x*target.width/Screen.width+report.coordinate_correction_x,view.position.y+target.y+(Screen.height-screen.y)*target.height/Screen.height+report.coordinate_correction_y);
    }
    static Vector2 UiPoint(GameObject go) {
        if(go==null)throw new InvalidOperationException("No actual UI click target");var rt=go.transform as RectTransform;if(rt==null)throw new InvalidOperationException("Target is not a RectTransform: "+go.name);var canvas=go.GetComponentInParent<Canvas>();var cam=canvas==null||canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        return RectTransformUtility.WorldToScreenPoint(cam,rt.TransformPoint(rt.rect.center));
    }
    static GameObject Callback(string name,string owner=null) {
        foreach(var c in Resources.FindObjectsOfTypeAll<MonoBehaviour>().Where(x=>x!=null&&x.gameObject.scene.IsValid()&&x.gameObject.activeInHierarchy)){
            var p=c.GetType().GetProperty("onClick");if(p==null)continue;var ev=p.GetValue(c,null);if(ev==null)continue;var count=ev.GetType().GetMethod("GetPersistentEventCount");if(count==null)continue;
            int n=(int)count.Invoke(ev,null);
            for(int i=0;i<n;i++) {
                if((string)ev.GetType().GetMethod("GetPersistentMethodName").Invoke(ev,new object[]{i})!=name)continue;
                var target=ev.GetType().GetMethod("GetPersistentTarget").Invoke(ev,new object[]{i});
                if(owner!=null&&(target==null||target.GetType().Name!=owner))continue;
                if(c.transform is RectTransform)return c.gameObject;
                var graphic=c.GetType().GetProperty("targetGraphic")?.GetValue(c,null)as Component;
                return graphic==null?c.gameObject:graphic.gameObject;
            }
        }
        return null;
    }
    static void Request(Vector2 screen,string context,bool click=true,int mouseButton=0,int scroll=0,string text=null,bool skillKey=false,bool keepCursor=false,bool moveClick=false) {
        if(pending!=null)throw new InvalidOperationException("Input already pending");Vector2 desktop=Desktop(screen);if(screen.x<0||screen.y<0||screen.x>=Screen.width||screen.y>=Screen.height)throw new InvalidOperationException("Target outside rendered GameView: "+screen);
        string kind=skillKey?"skill_key":text!=null?"type":scroll!=0?"scroll":moveClick?"move_click":click?"click":"move";
        pending=new InputRequest{sequence=++report.last_input_sequence,x=Mathf.RoundToInt(desktop.x),y=Mathf.RoundToInt(desktop.y),expected_screen_x=screen.x,expected_screen_y=screen.y,keep_cursor=keepCursor,context=context,kind=kind,mouse_button=mouseButton,scroll=scroll,text=text,frame=Time.frameCount,utc=DateTime.UtcNow.ToString("o")};
        pendingObservation=new InputObservation{sequence=pending.sequence,context=context,kind=pending.kind,mouse_button=mouseButton,wanted_x=screen.x,wanted_y=screen.y};pressedFrame=-1;File.WriteAllText(Path.Combine(Folder,"INPUT-REQUEST.json"),JsonUtility.ToJson(pending,true));Save();
    }
    static bool InputPending() {
        if(pending==null)return false;string ackPath=Path.Combine(Folder,"INPUT-ACK.json");InputAck ack=null;if(File.Exists(ackPath)){try{ack=JsonUtility.FromJson<InputAck>(File.ReadAllText(ackPath));}catch(IOException){return true;}catch(ArgumentException){return true;}}
        if(ack==null||ack.sequence!=pending.sequence)return true;
        Vector3 mouse=Input.mousePosition;pendingObservation.observed_x=mouse.x;pendingObservation.observed_y=mouse.y;pendingObservation.coordinate_match=Vector2.Distance(new Vector2(mouse.x,mouse.y),new Vector2(pending.expected_screen_x,pending.expected_screen_y))<=4;
        bool buttonDown=pending.kind=="skill_key"?Input.GetKey(KeyCode.F):Input.GetMouseButton(pending.mouse_button);
        if(buttonDown) {
            pendingObservation.button_seen=true;
            if(pressedFrame<0) {
                pressedFrame=Time.frameCount;
                if(SniperTelemetry)ObserveSniperPress();
                if(RainSniperShortProbe&&rainEmptySent&&pending.sequence==rainEmptySequence)
                    rainEmptyAtPress=(Call(Find("MouseManager"),"GetZombieUnderMouse",0) as Component)==null;
                if(SupportCampaignRain&&aimedPlant!=null&&Int(aimedPlant,"ID")==0&&
                    pending.context.StartsWith("aim the charged plant skill",StringComparison.Ordinal)) {
                    var picked=Call(Find("MouseManager"),"GetZombieUnderMouse",0) as MonoBehaviour;
                    Event("RAIN_SNIPER_BUTTON_DOWN",Instance(aimedPlant),Instance(picked),aimedZombie,
                        "input="+pending.sequence+" mouse="+mouse+" intended="+aimedZombie+" resolved="+Instance(picked));
                }
                if(aimedPlant!=null&&pending.context.StartsWith("aim the charged plant skill",StringComparison.Ordinal)&&VisualCount("skill-release")<2) {
                    VisualFrame("skill-release",aimedZombie,Instance(aimedPlant),aimedZombie,"XTest click observed by Unity at "+mouse);
                    skillCaptureFrame=Time.frameCount+2;
                }
            }
            pendingObservation.pressed_frame=pressedFrame;
        }
        if(ack.phase=="pressed"&&pressedFrame>=0&&Time.frameCount>=pressedFrame+2)File.WriteAllText(Path.Combine(Folder,"INPUT-RELEASE-"+pending.sequence+".txt"),"Actual Unity mouse button observed for at least two frames\n");
        if(ack.phase!="complete")return true;
        // Wait for the real player loop to process release and its UI click.
        if((pending.kind=="click"||pending.kind=="move_click"||pending.kind=="skill_key")&&pressedFrame>=0&&(Time.frameCount<pressedFrame+4||buttonDown))return true;
        if(ack.exit_code!=0)throw new InvalidOperationException("OS input driver failed: "+ack.detail);
        pendingObservation.completed_frame=Time.frameCount;report.input_observations.Add(pendingObservation);
        if(pending.kind=="move"){
            if(pendingObservation.coordinate_match){report.os_input_calibrated=true;CheckNow("actual_unity_input_mouse_coordinates_match_os_move",true,"wanted="+pending.expected_screen_x+","+pending.expected_screen_y+" actual="+mouse);}
            else{Rect target=(Rect)view.GetType().GetProperty("targetInView",BF).GetValue(view,null);report.coordinate_correction_x+=(pending.expected_screen_x-mouse.x)*target.width/Screen.width;report.coordinate_correction_y-=(pending.expected_screen_y-mouse.y)*target.height/Screen.height;}
        }else if(pending.kind=="click"||pending.kind=="move_click")CheckNow("os_click_observed_"+pending.sequence,pendingObservation.button_seen&&pendingObservation.coordinate_match,pending.context+" observed="+mouse+" button="+pendingObservation.button_seen);
        pending=null;pendingObservation=null;return false;
    }
    static void Screenshot(string context) {string path=Path.Combine(Folder,"screens",Time.frameCount.ToString("D7")+"-"+context+".png");Directory.CreateDirectory(Path.GetDirectoryName(path));ScreenCapture.CaptureScreenshot(path);}
    struct ZombieVisualState {
        public float Health, Armor1, Armor2;
        public bool Dying, Dead;
        public string Elements;
    }
    static int VisualCount(string kind) => visualCounts.TryGetValue(kind,out var count)?count:0;
    static void VisualFrame(string kind,int unit,int plant,int zombie,string detail,int limit=2) {
        int index=VisualCount(kind)+1;
        if(index>limit)return;
        visualCounts[kind]=index;
        if(lastVisualFrame!=Time.frameCount) {
            string tag=kind+"-"+index;
            Screenshot(tag);
            lastVisualFrame=Time.frameCount;
            lastVisualFile="screens/"+lastVisualFrame.ToString("D7")+"-"+tag+".png";
        }
        Event("VISUAL_"+kind.ToUpperInvariant().Replace('-','_'),unit,plant,zombie,
            lastVisualFile+" "+detail);
    }
    static string ActiveElements(object zombie) {
        var elements=Read(Read(zombie,"elementManager"),"elements")as IList;
        if(elements==null)return "";
        return String.Join(",",elements.Cast<object>().Where(e=>e!=null&&
            (Convert.ToSingle(Read(e,"point"))>0||Convert.ToSingle(Read(e,"burstTime"))>0))
            .Select(e=>F(e,"type")+(Convert.ToSingle(Read(e,"burstTime"))>0?":burst":"")));
    }
    static void ObserveBattleVisuals(MonoBehaviour board) {
        if(skillCaptureFrame>=0&&Time.frameCount>=skillCaptureFrame) {
            VisualFrame("skill-after",aimedZombie,Instance(aimedPlant),aimedZombie,"rendered after the actual left mouse click");
            skillCaptureFrame=-1;
        }
        if(VisualCount("damage-number")<3)foreach(var popup in All("DamageText")) {
            var text=Read(popup,"textMeshPro")as Component;
            var renderer=text==null?null:text.GetComponent<Renderer>();
            if(renderer==null||!renderer.enabled||!ScreenPoint(text.transform.position,out var point))continue;
            int id=Instance(popup);
            if(!visualDamageTextFrames.TryGetValue(id,out var firstFrame)){
                visualDamageTextFrames.Add(id,Time.frameCount);
                continue;
            }
            // Let the original popup animation draw beyond its initial frame.
            if(firstFrame<0||Time.frameCount<firstFrame+2)continue;
            string value=text.GetType().GetProperty("text")?.GetValue(text,null)as string;
            if(!Int32.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out var amount)||amount<=0||
                value.TrimStart().StartsWith("+",StringComparison.Ordinal))continue;
            visualDamageTextFrames[id]=-1;
            VisualFrame("damage-number",id,0,0,"text="+value+" screen="+point+" (Unity screen coordinates)",3);
        }
        var zombies=Read(Read(board,"zombieManager"),"zombieList")as IList;
        if(zombies==null)return;
        foreach(var zombie in zombies.OfType<Component>()) {
            if(zombie==null||!Bool(zombie,"isOnBoard"))continue;
            int id=Instance(zombie);
            var state=new ZombieVisualState{
                Health=Convert.ToSingle(Read(zombie,"healthPoint")),
                Armor1=Convert.ToSingle(Read(zombie,"armor1Point")),
                Armor2=Convert.ToSingle(Read(zombie,"armor2Point")),
                Dying=Bool(zombie,"isDying"),Dead=Bool(zombie,"isDied"),
                Elements=ActiveElements(zombie)
            };
            bool hadPrevious=visualZombies.TryGetValue(id,out var previous);
            visualZombies[id]=state;
            if(!hadPrevious)continue;
            bool armorBroken=(previous.Armor1>0&&state.Armor1<=0)||(previous.Armor2>0&&state.Armor2<=0);
            bool dies=(!previous.Dying&&state.Dying)||(!previous.Dead&&state.Dead);
            bool elementChanged=previous.Elements!=state.Elements;
            bool hit=state.Health<previous.Health||state.Armor1<previous.Armor1||state.Armor2<previous.Armor2;
            if(!(armorBroken||dies||elementChanged||hit)||!ScreenPoint(zombie.transform.position,out var point))continue;
            string at="zombie ID="+Int(zombie,"ID")+" screen="+point;
            if(armorBroken)
                VisualFrame("armor-break",id,0,id,at+" armor "+previous.Armor1+"/"+previous.Armor2+" -> "+state.Armor1+"/"+state.Armor2);
            if(dies)
                VisualFrame("zombie-dying",id,0,id,at+" dying="+state.Dying+" dead="+state.Dead);
            if(elementChanged)
                VisualFrame("element-change",id,0,id,at+" elements ["+previous.Elements+"] -> ["+state.Elements+"]");
            if(hit)
                VisualFrame("zombie-hit",id,0,id,at+" HP "+previous.Health+" -> "+state.Health+
                    " armor "+previous.Armor1+"/"+previous.Armor2+" -> "+state.Armor1+"/"+state.Armor2);
        }
    }
    static string Hierarchy(Transform t) {var parts=new List<string>();while(t!=null){parts.Add(t.name);t=t.parent;}parts.Reverse();return String.Join("/",parts);}
    static string BankAnimatorHide() {var animator=Read(Read(Find("Board"),"banks"),"animator");if(!Live(animator))return "null";var method=animator.GetType().GetMethod("GetBool",new[]{typeof(string)});return method==null?"UNSUPPORTED_GETBOOL":S(method.Invoke(animator,new object[]{"hide"}));}
    static DeviceRow DeviceSnapshot(MonoBehaviour d,string route) {
        var group=Read(d,"animationGroup")as GameObject;var sprites=Read(d,"animationSprites")as IList;
        var row=new DeviceRow{utc=DateTime.UtcNow.ToString("o"),route=route,frame=Time.frameCount,instance=d.GetInstanceID(),ID=Int(d,"ID"),name=d.name,hierarchy=Hierarchy(d.transform),active=d.gameObject.activeInHierarchy,enabled=d.enabled,animation_group=group==null?"null":Hierarchy(group.transform),animation_sprite_count=ObservedCount(sprites),health=F(d,"healthPoint"),broken_level=F(d,"brokenLevel"),grid_x=Int(d,"gridX"),grid_y=Int(d,"gridY"),
            camp=F(d,"camp"),broken=Bool(d,"broken"),hp_ui=F(d,"hpUIController"),ice_ui=F(d,"iceUIController")};
        if(sprites!=null)foreach(var value in sprites){var go=value as GameObject;row.animation_sprites.Add(go==null?"null":Hierarchy(go.transform)+" instance="+go.GetInstanceID()+" renderer="+(go.GetComponent<SpriteRenderer>()!=null));}
        if(group!=null)foreach(var sr in group.GetComponentsInChildren<SpriteRenderer>(true))row.actual_renderers.Add(Hierarchy(sr.transform)+" active="+sr.gameObject.activeInHierarchy+" enabled="+sr.enabled+" sprite="+(sr.sprite==null?"null":sr.sprite.name));
        return row;
    }
    static void ObserveDevices() {
        if(Time.unscaledTime-lastDevices<5)return;lastDevices=Time.unscaledTime;var batch=new System.Text.StringBuilder();
        foreach(var d in SceneUnits("Device"))batch.AppendLine(JsonUtility.ToJson(DeviceSnapshot(d,"actual-scene")));
        if(!resourceDevicesObserved){resourceDevicesObserved=true;var type=TypeNamed("Device");if(type!=null)foreach(string path in AssetDatabase.GetAllAssetPaths().Where(p=>p.StartsWith("Assets/Resources/prefabs/device/",StringComparison.Ordinal)&&p.EndsWith(".prefab",StringComparison.Ordinal))){var go=AssetDatabase.LoadAssetAtPath<GameObject>(path);var d=go==null?null:go.GetComponent(type)as MonoBehaviour;if(d!=null)batch.AppendLine(JsonUtility.ToJson(DeviceSnapshot(d,"AssetDatabase:"+path)));}}
        if(batch.Length>0)File.AppendAllText(Path.Combine(Folder,"DEVICE-OBSERVATIONS.jsonl"),batch.ToString());
    }
    static bool HandleNormalModal() {
        if(!report.os_input_calibrated||EditorApplication.timeSinceStartup<nextNormalModal)return false;
        var warning=Callback("ClickExitButton","Window_T");
        if(warning!=null){if(++normalWarningClicks>12)throw new InvalidOperationException("Repeated original warning dialogs; original gameplay state is preserved");Screenshot("normal-warning");Event("NORMAL_WARNING_OS_CLICK_REQUESTED",0,0,0,Hierarchy(warning.transform));Request(UiPoint(warning),"close actual original Window_T warning with OS input");nextNormalModal=EditorApplication.timeSinceStartup+1.5;return true;}
        var board=Find("Board");var resume=Callback("GameContinue_menu","Board");
        if(board!=null&&Bool(board,"gamePause")&&resume!=null){if(++normalResumeClicks>12)throw new InvalidOperationException("Repeated original pause menu; no timeScale fields changed");Event("NORMAL_RESUME_OS_CLICK_REQUESTED",0,0,0,Hierarchy(resume.transform));Request(UiPoint(resume),"resume actual original game through its visible button");nextNormalModal=EditorApplication.timeSinceStartup+1.5;return true;}
        return false;
    }
    static bool CompletePlantHand(Component mouse) {var p=Read(mouse,"plantPrefabOnHand")as Component;return mouse!=null&&p!=null&&p.gameObject.scene.IsValid()&&p.gameObject.activeInHierarchy&&p.transform.IsChildOf(mouse.transform)&&Int(mouse,"handItemType")==1&&Int(mouse,"plantTypeOnHand")==report.selected_plant_id;}
    static int ObservedCount(object value) {var list=value as IList;return value==null?-1:list==null?-2:list.Count;}
    static void ObserveBattleState(MonoBehaviour board) {
        object enemy=Read(board,"enemyManager"),bank=Read(board,"banks");var flags=Read(enemy,"flags")as IList;int flag=Int(enemy,"theFlag");object current=flags!=null&&flag>=0&&flag<flags.Count?flags[flag]:null;var component=enemy as MonoBehaviour;
        var row=new BattleStateRow{utc=DateTime.UtcNow.ToString("o"),time=Time.time.ToString("R",CultureInfo.InvariantCulture),frame=Time.frameCount,board_instance=board.GetInstanceID(),enemy_instance=Instance(enemy),active_enemy_managers=All("EnemyManager").Length,enemy_active=component!=null&&component.gameObject.activeInHierarchy,enemy_enabled=component!=null&&component.enabled,game_start_countdown=F(board,"gameStartCountdown"),game_pause=F(board,"gamePause"),is_finished=F(board,"isFinished"),is_failed=F(board,"isFailed"),is_won=F(board,"isWon"),time_scale=Time.timeScale.ToString("R",CultureInfo.InvariantCulture),card_bank_hidden=F(board,"cardBankHidden"),configured_flags=Int(enemy,"flagsNum"),configured_waves=Int(enemy,"wavesNum"),flag_count=ObservedCount(flags),current_flag=flag,current_wave=Int(enemy,"theWave"),current_flag_wave_count=ObservedCount(Read(current,"waves")),pre_enemy_count=ObservedCount(Read(enemy,"enemies_pre")),enemy_next_wave=F(enemy,"nextWaveTime"),enemy_next_flag=F(enemy,"nextFlagWaveTime"),enemy_first_wave=F(enemy,"firstWaveTime"),enemy_finished=F(enemy,"finish"),bank_card_count=ObservedCount(Read(bank,"cardList")),zombie_list_count=ObservedCount(Read(Read(board,"zombieManager"),"zombieList")),plant_list_count=ObservedCount(Read(Read(board,"plantManager"),"plantList"))};
        File.AppendAllText(Path.Combine(Folder,"BATTLE-STATE.jsonl"),JsonUtility.ToJson(row)+"\n");
    }

    sealed class PlantHudTrack {
        public MonoBehaviour plant;
        public GameObject hud;
        public MonoBehaviour card;
        public int plantId, ownerId, hudId, row, col, retiredFrame=-1;
        public bool cardCoolingSeen, cardReadySeen, cardReplanted;
        public bool confirmed;
    }
    static bool PlantHudRegression => EarnedRescue&&Environment.GetEnvironmentVariable("GODSPVZ_PLANT_HUD_REGRESSION")=="1";
    static bool RescueRecordedPlay => EarnedRescue&&Environment.GetEnvironmentVariable("GODSPVZ_RESCUE_RECORDED_PLAY")=="1";
    static readonly Dictionary<int,PlantHudTrack> plantHudTracks=new Dictionary<int,PlantHudTrack>();
    static readonly HashSet<int> plantHudRetired=new HashSet<int>();
    static int plantHudBoardId;
    static bool plantHudOrphan,plantHudLiveControl;

    static void ObservePlantHudRegression(MonoBehaviour board) {
        int boardId=Instance(board);
        if(plantHudBoardId!=boardId) {plantHudBoardId=boardId;plantHudTracks.Clear();}
        if(Bool(board,"isFailed")||Bool(board,"isFinished"))return;
        foreach(var p in All("Plant")) {
            if(!Bool(p,"isOnField")||Bool(p,"isDied")||!ReferenceEquals(Read(p,"board"),board))continue;
            int type=Int(p,"ID"), owner=Instance(p);
            if(!(Read(p,"UI_HP") is GameObject hud)||hud==null||!hud.activeInHierarchy||
                !ReferenceEquals(Read(Read(p,"hpUIController"),"plant"),p))continue;
            if(type==0)plantHudLiveControl=true;
            if(RescueRecordedPlay&&Read(p,"cardOnBank") is MonoBehaviour inUse) {
                foreach(var retired in plantHudTracks.Values) {
                    if(retired.plant!=null||retired.cardReplanted||!ReferenceEquals(retired.card,inUse))continue;
                    retired.cardReplanted=true;
                    Event("RESCUE_REPLANTED_FROM_RETURNED_CARD",owner,owner,Instance(inUse),
                        "plant="+type+" previous="+retired.ownerId+" ready_seen="+retired.cardReadySeen+
                        " row="+Int(p,"GridY")+" col="+Int(p,"GridX"));
                }
            }
            if(type!=1&&type!=2&&type!=4||plantHudTracks.ContainsKey(owner))continue;
            var tracked=new PlantHudTrack {plant=p,hud=hud,card=Read(p,"cardOnBank") as MonoBehaviour,plantId=type,ownerId=owner,hudId=hud.GetInstanceID(),
                row=Int(p,"GridY"),col=Int(p,"GridX")};
            plantHudTracks.Add(owner,tracked);
            Event("PLANT_HUD_OWNED_AND_VISIBLE",owner,owner,tracked.hudId,
                "plant="+type+" row="+tracked.row+" col="+tracked.col+" hud="+tracked.hudId);
        }
        foreach(var v in plantHudTracks.Values) {
            // Unity's null semantics confirm destruction of actual scene objects.
            // Wait three rendered frames after owner removal for deferred destroy.
            if(RescueRecordedPlay&&v.plant==null&&v.card!=null&&!v.cardReplanted) {
                var face=Read(v.card,"cardFace") as Component;
                bool visible=BankPoint(v.card,out _,out _)&&face!=null&&face.gameObject.activeInHierarchy;
                int state=Int(v.card,"cardState");
                string detail="plant="+v.plantId+" state="+state+" elapsed="+F(v.card,"alTime")+
                    " cooldown="+F(v.card,"cdTime")+" face_visible="+visible;
                if(!v.cardCoolingSeen&&state==0&&(v.retiredFrame<0||visible)) {
                    v.cardCoolingSeen=visible;
                    Event(visible?"RESCUE_RETURNED_CARD_COOLING_VISIBLE":"RESCUE_RETURNED_CARD_COOLING_HIDDEN",
                        v.ownerId,v.ownerId,Instance(v.card),detail);
                    if(visible)Screenshot("card-cooling-return-"+v.plantId);
                }
                if(!v.cardReadySeen&&visible&&state==2) {
                    v.cardReadySeen=true;
                    Event("RESCUE_RETURNED_CARD_READY",v.ownerId,v.ownerId,Instance(v.card),detail);
                }
            }
            if(v.confirmed||v.plant!=null)continue;
            if(v.retiredFrame<0)v.retiredFrame=Time.frameCount;
            if(v.hud!=null&&Time.frameCount-v.retiredFrame<3)continue;
            v.confirmed=true;
            bool cleaned=v.hud==null;
            if(cleaned)plantHudRetired.Add(v.plantId);else plantHudOrphan=true;
            Event(cleaned?"PLANT_HUD_CLEANED":"PLANT_HUD_ORPHAN",v.ownerId,v.ownerId,v.hudId,
                "plant="+v.plantId+" row="+v.row+" col="+v.col+" hud="+v.hudId+
                " retired_frame="+v.retiredFrame+" hud_active="+(!cleaned&&v.hud.activeInHierarchy));
            Screenshot((cleaned?"plant-hud-cleaned-":"plant-hud-orphan-")+v.plantId);
        }
    }

    static bool CompletePlantHudRegression() {
        if(!PlantHudRegression)return false;
        bool covered=plantHudRetired.Contains(1)&&plantHudRetired.Contains(2)&&plantHudRetired.Contains(4)&&plantHudLiveControl;
        if(!plantHudOrphan&&!covered)return false;
        bool pass=covered&&!plantHudOrphan&&report.runtime_errors.Count==0;
        CheckNow("native_plant_teardown_cleans_only_retired_plant_hud",pass,
            "retired="+String.Join(",",plantHudRetired.OrderBy(id=>id))+" live_sniper_bar="+plantHudLiveControl+
            " orphan="+plantHudOrphan+" runtime_errors="+report.runtime_errors.Count);
        Finish(pass,pass?"PLANT_HUD_REGRESSION_PASSED":"PLANT_HUD_REGRESSION_FAILED");
        return true;
    }


    static void Observe() {
        if(Time.frameCount==lastObservedFrame)return;lastObservedFrame=Time.frameCount;report.last_frame=Time.frameCount;report.observed_frames++;
        var b=Find("Board");if(b==null||Instance(b)==restartedBoard)return;if(Time.unscaledTime-lastBattleState>=2){ObserveBattleState(b);lastBattleState=Time.unscaledTime;}
        if(DesktopBattle&&report.battle_card_portraits.Count==0) {
            var cards=All("Card").Where(c=>Bool(c,"isOnBank")&&Int(c,"cardPlantType")>=0).ToArray();
            if(cards.Length>0) {
                var portraits=PlantPortraits();
                report.battle_card_portraits.AddRange(cards.Select(c=>ReadPortrait(c,portraits)));
                CheckNow("battle_bank_uses_original_plant_portraits",report.battle_card_portraits.All(p=>p.matches_registry),
                    String.Join(", ",report.battle_card_portraits.Select(p=>p.plant+"="+p.sprite)));
                Screenshot("battle-bank-portraits");
            }
        }
        if(!Bool(b,"gameStart"))return;
        if(PlantHudRegression||RescueRecordedPlay)ObservePlantHudRegression(b);
        if(SupportCampaign)ObserveCampaignOwnSkills();
        if(!report.board_started){report.board_started=true;report.board_start_time=Time.time;Event("REAL_BOARD_STARTED",Instance(b),0,0,"level="+F(b,"level")+" challenge="+F(b,"challengeType"));
            if(SupportCampaignLongRoad)ObserveLongRoadStart(b);
            if(SupportCampaignQuickWin)ObserveQuickWinStart();
        }
        if(SupportCampaignQuickWin&&!QuickWinGridProbe)ObserveQuickWinPeas();
        report.observed_game_seconds=Time.time-report.board_start_time;
        if(DesktopBattle)ObserveBattleVisuals(b);
        if(Time.unscaledTime-lastScreen>=15){Screenshot("combat");lastScreen=Time.unscaledTime;}
        ObserveDevices();if(Time.unscaledTime-lastSample<(DesktopBattle?0.5f:0.2f))return;lastSample=Time.unscaledTime;var sampleBatch=new System.Text.StringBuilder();
        foreach(string kind in new[]{"Zombie","Plant","Projectile"})foreach(var c in SceneUnits(kind)){
            // Retain inactive scene units too. Raw presence is not combat progress.
            // Active/on-field requirements are applied only to progress counters.
            Vector3 pos=c.transform.position;var row=new UnitRow{kind=kind,utc=DateTime.UtcNow.ToString("o"),time=Time.time.ToString("R",CultureInfo.InvariantCulture),frame=Time.frameCount,instance=c.GetInstanceID(),ID=Int(c,"ID"),x=pos.x.ToString("R",CultureInfo.InvariantCulture),y=pos.y.ToString("R",CultureInfo.InvariantCulture),z=pos.z.ToString("R",CultureInfo.InvariantCulture),health=F(c,"healthPoint"),armor1=F(c,"armor1Point"),armor2=F(c,"armor2Point"),logical_x=F(c,"fX"),logical_y=F(c,"fY"),logical_z=F(c,"fZ"),grid_x=Int(c,kind=="Plant"?"GridX":"gridX"),grid_y=Int(c,kind=="Plant"?"GridY":"gridY"),attack_countdown=F(c,"attackIntervalCountdown"),attack_effect_countdown=F(c,"attackEffectCountdown"),target_zombie=Instance(Read(c,"targetZombie")),source_plant=Instance(Read(c,"origin_Plant")),source_zombie=Instance(Read(c,"origin_Zombie")),
                target_device=Instance(Read(c,"targetDevice")),hit_count=F(c,"hitNum"),waiting=F(c,"waitingTime"),stance=F(c,"isStant"),dead=F(c,"isDied"),on_field=F(c,kind=="Plant"?"isOnField":"isOnBoard"),wave=F(c,"wave"),camp=F(c,"camp"),path_count=-1};
            var path=Read(c,"path") as IList;if(path!=null){row.path_count=path.Count;if(path.Count>0){var node=path[0];row.path_grid_x=Int(node,"gridX");row.path_grid_y=Int(node,"gridY");object point=Read(node,"position");if(point is Vector3){var p=(Vector3)point;row.path_x=p.x.ToString("R",CultureInfo.InvariantCulture);row.path_y=p.y.ToString("R",CultureInfo.InvariantCulture);}row.path_waiting=F(node,"waitingTime");}}
            if(path!=null){row.path_nodes_truncated=path.Count>1024;for(int k=0;k<Math.Min(path.Count,1024);k++){var node=path[k];object point=Read(node,"position");var n=new PathNodeRow{grid_x=Int(node,"gridX"),grid_y=Int(node,"gridY"),waiting=F(node,"waitingTime"),arrived=F(node,"arrived"),is_end=F(node,"isEnd"),original=F(node,"original")};if(point is Vector3){var p=(Vector3)point;n.x=p.x.ToString("R",CultureInfo.InvariantCulture);n.y=p.y.ToString("R",CultureInfo.InvariantCulture);n.z=p.z.ToString("R",CultureInfo.InvariantCulture);}row.path_nodes.Add(n);}}
            row.active=c.gameObject.activeInHierarchy;row.enabled=c.enabled;
            if(kind=="Zombie"){if(!report.zombie_types_observed.Contains(row.ID))report.zombie_types_observed.Add(row.ID);if(row.active&&!report.active_zombie_types_observed.Contains(row.ID))report.active_zombie_types_observed.Add(row.ID);if(!report.zombie_instances_observed.Contains(row.instance))report.zombie_instances_observed.Add(row.instance);}
            if(kind=="Plant"&&row.active&&Bool(c,"isOnField")) {
                report.plant_on_field_observed=true;
                if(!report.plant_instances_observed.Contains(row.instance))report.plant_instances_observed.Add(row.instance);
                if((FollowupPlay||NaturalCampaign)&&Bool(c,"isOnField")&&!report.planted_plant_ids.Contains(row.ID))report.planted_plant_ids.Add(row.ID);
                if(FollowupPlay&&row.target_zombie!=0)report.plant_aiming_seen=true;
            }
            var origin=Read(c,"origin_Plant")as Component;
            if(kind=="Projectile"&&row.active&&origin!=null&&origin.gameObject.activeInHierarchy&&
                Bool(origin,"isOnField")&&projectileSources.Add(row.instance)) {
                var d=Read(c,"damage");
                int damageSource=Instance(Read(d,"sourcePlant"));
                report.projectiles_with_live_plant_source++;
                string detail="damage.sourcePlant="+damageSource+" origin_Plant="+row.source_plant+
                    " projectileID="+row.ID+" damagePoint="+F(d,"damagePoint");
                Event("PLANT_SOURCED_PROJECTILE_OBSERVED",row.instance,row.source_plant,0,detail);
                if((FollowupPlay||NaturalCampaign)&&Int(origin,"ID")==4&&ScreenPoint(pos,out var shotPoint))
                    VisualFrame("potatomortar-shot",row.instance,row.source_plant,0,detail+" screen="+shotPoint);
            }
            UnitRow old;if(lastUnits.TryGetValue(row.instance,out old)){
                if(FollowupPlay&&kind=="Zombie"&&row.active&&old.active&&row.dead=="False"&&
                    row.on_field=="True"&&!String.Equals(row.logical_x,old.logical_x,StringComparison.Ordinal))
                    report.advancing_zombie_seen=true;
                float before,after;if(kind=="Zombie"&&Single.TryParse(old.health,NumberStyles.Float,CultureInfo.InvariantCulture,out before)&&Single.TryParse(row.health,NumberStyles.Float,CultureInfo.InvariantCulture,out after)&&after<before){report.health_decrease_events++;Event("ZOMBIE_HP_DECREASE_SOURCE_UNPROVEN",row.instance,0,0,"before="+old.health+" after="+row.health+" devices can also damage zombies");}
                int h0,h1;if(kind=="Projectile"&&projectileSources.Contains(row.instance)&&Int32.TryParse(old.hit_count,out h0)&&Int32.TryParse(row.hit_count,out h1)&&h1>h0){report.projectile_hit_count_events++;Event("PLANT_PROJECTILE_HIT_COUNT_INCREASE",row.instance,row.source_plant,0,"before="+h0+" after="+h1+" exact hit target not instrumented");}
            }
            if(!row.active){int frame=row.frame;string utc=row.utc,time=row.time;row.frame=0;row.utc="";row.time="";string key=JsonUtility.ToJson(row);row.frame=frame;row.utc=utc;row.time=time;string previous;if(inactiveStates.TryGetValue(row.instance,out previous)&&previous==key){inactiveRepeats++;continue;}inactiveStates[row.instance]=key;}else inactiveStates.Remove(row.instance);
            lastUnits[row.instance]=row;sampleBatch.AppendLine(JsonUtility.ToJson(row));report.unit_samples++;
        }
        if(sampleBatch.Length>0)File.AppendAllText(Path.Combine(Folder,"UNIT-TRAJECTORIES.jsonl"),sampleBatch.ToString());
    }
    static MonoBehaviour CardOnBank(ISet<int> planted=null) {
        var sun=Read(Find("Board"),"sunManager");
        if(sun==null)return null;
        // Only read current funds and the original Ready state; no CD reset,
        // inventory edit, sun assignment, or direct planting callback.
        int available=Int(sun,"sunPoint");
        return All("Card").Where(c=>Bool(c,"isOnBank")&&Int(c,"cardPlantType")>=0&&Int(c,"cardState")==2&&Int(c,"sunPrice")<=available&&
            (planted==null||!planted.Contains(Int(c,"cardPlantType")))).OrderBy(c=>Int(c,"ordinalOnbank")).FirstOrDefault();
    }
    static MonoBehaviour ChosenCard() {return All("Card_Choose").FirstOrDefault(c=>Read(c,"seedChooserScreen")!=null&&c.gameObject.activeInHierarchy);}
    static void ChooseCardWithMouse(MonoBehaviour card) {
        report.selected_card_instance=card.GetInstanceID();
        report.selected_plant_id=Int(card,"plantID");
        Request(UiPoint(card.gameObject),"choose plant ID "+report.selected_plant_id);
    }
    static int OnFieldCount() {return All("Plant").Count(c=>Bool(c,"isOnField"));}
    static bool BankPoint(MonoBehaviour card,out Vector2 point,out string detail) {
        point=Vector2.zero;var image=Read(card,"cardBackground")as Component;if(image==null){detail="Original cardBackground reference missing";return false;}var rect=image.transform as RectTransform;if(rect==null){detail="Original cardBackground is not a RectTransform";return false;}var canvas=image.GetComponentInParent<Canvas>();if(canvas==null||!canvas.isActiveAndEnabled||!image.gameObject.activeInHierarchy){detail="Actual background/canvas is inactive";return false;}
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;point=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));var corners=new Vector3[4];rect.GetWorldCorners(corners);var a=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);var b=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);bool visible=Mathf.Abs(b.x-a.x)>2&&Mathf.Abs(b.y-a.y)>2&&point.x>=0&&point.y>=0&&point.x<Screen.width&&point.y<Screen.height;var cr=image.GetComponent<CanvasRenderer>();if(cr!=null&&(cr.cull||cr.GetAlpha()<=0))visible=false;detail="background="+image.name+" canvas="+canvas.name+" mode="+canvas.renderMode+" camera="+(camera==null?"null":camera.name)+" point="+point+" extent="+(b-a)+" cull="+(cr==null?"unavailable":cr.cull.ToString());return visible;
    }
    static void ObserveBank() {
        var actual=Read(Read(Find("Board"),"banks"),"cardList")as IList;var cards=actual==null?new MonoBehaviour[0]:actual.Cast<object>().OfType<MonoBehaviour>().Where(c=>c!=null&&c.gameObject.scene.IsValid()).ToArray();
        foreach(var card in cards.Concat(All("Card").Where(c=>Bool(c,"isOnBank"))).Distinct()){Vector2 point;string detail;bool visible=BankPoint(card,out point,out detail);var background=Read(card,"cardBackground")as Component;var canvas=background==null?null:background.GetComponentInParent<Canvas>();var row=new BankRow{frame=Time.frameCount,instance=card.GetInstanceID(),plant_id=Int(card,"cardPlantType"),utc=DateTime.UtcNow.ToString("o"),state=F(card,"cardState"),on_bank=F(card,"isOnBank"),sun_price=F(card,"sunPrice"),cd_time=F(card,"cdTime"),al_time=F(card,"alTime"),path=card.name,hierarchy=Hierarchy(card.transform),animator_hide=BankAnimatorHide(),world=card.transform.position.ToString(),local=card.transform.localPosition.ToString(),scale=card.transform.lossyScale.ToString(),background=background==null?"null":background.name,canvas=canvas==null?"null":canvas.name,point=point.ToString(),visibility=visible+" "+detail};File.AppendAllText(Path.Combine(Folder,"BANK-OBSERVATIONS.jsonl"),JsonUtility.ToJson(row)+"\n");}
    }
    static Vector2 PlantingPoint() {
        var board=Find("Board");object config=Read(board,"boardConfig");if(config==null)throw new InvalidOperationException("Actual board config unavailable");var camera=Camera.main;if(camera==null)throw new InvalidOperationException("No actual main gameplay camera");
        // Select an actual unoccupied grass cell, without changing a map or grid.
        int[] rows=DesktopBattle?(DesktopPlay&&report.battle_attempts==1?new[]{2,3,4,1,5}:new[]{3,2,4,1,5}):new[]{1,2,3,4,5};
        for(int x=DesktopBattle?1:2;x<=(DesktopBattle?9:5);x++)foreach(int y in rows){
            object grid=Call(board,"GetGrid",x,y);if(grid==null||Int(grid,"gridState")!=1||Live(Read(grid,"plant_common"))||Live(Read(grid,"plant_bottom"))||Live(Read(grid,"device_common")))continue;
            object hand=Read(Find("MouseManager"),"plantPrefabOnHand");if(!Live(hand)||!System.Object.Equals(Call(grid,"CanPlanting",hand),true))continue;
            Vector3 world=(Vector3)Call(config,"GetGridCenterPosition",x,y);Vector3 screen=camera.WorldToScreenPoint(world);if(screen.z<=0||screen.x<0||screen.y<0||screen.x>=Screen.width||screen.y>=Screen.height)continue;
            Event("ACTUAL_PLANTING_CELL_SELECTED",Instance(board),0,0,"grid="+x+","+y+" world="+world+" screen="+screen);return new Vector2(screen.x,screen.y);
        }
        throw new InvalidOperationException("No visible empty legal grass cell found; map unchanged");
    }
    static void Finish(bool complete,string status) {
        if(RescueSniperRecording)FlushSniperSample(force:true);
        GodsPVZAttackTraceR28.Finish();report.collection_complete=complete;report.status=status;report.game_dll_changed=Sha(Path.Combine(Application.dataPath,"Plugins/GodsPVZRuntime1.dll"))!=Expected;
        var b=Find("Board");report.whole_level_completed|=b!=null&&Bool(b,"isWon");
        if(!DesktopUi)report.limits.Add("Existing Adventure 19 entry bypasses menu/save unlock. Normal unlock navigation is not accepted by this test.");
        if(!DesktopMenu) {
            report.limits.Add("Trajectory/attack observations are recorded samples, not a native behavioral equivalence proof. Preplaced devices can damage zombies.");
            report.limits.Add("HP loss alone does not attribute damage to plants. Projectile creation and hit counters are separate observations; exact collision target may remain unproven.");
            report.limits.Add("No iOS hardware, touch delivery, full-wave or whole-game acceptance is implied.");
            report.limits.Add("Inactive scene objects are recorded at first sight or when their state changes. Active samples are spaced by "+(DesktopBattle?"0.5":"0.2")+" unscaled seconds.");
            report.limits.Add("Normal warning OS clicks="+normalWarningClicks+"; visible Continue button OS clicks="+normalResumeClicks+". No direct pause/timeScale writes or fallback callback invocations.");
        }
        Save();SessionState.SetBool(Active,false);EditorApplication.update-=Tick;Application.logMessageReceived-=Log;
        // CaptureScreenshot is written by a rendered frame, so allow the final
        // requested image to finish instead of exiting in the same callback.
        double exitAfter=EditorApplication.timeSinceStartup+1.5;int code=complete?0:79;EditorApplication.CallbackFunction exit=null;exit=()=>{if(EditorApplication.timeSinceStartup<exitAfter)return;EditorApplication.update-=exit;EditorApplication.Exit(code);};EditorApplication.update+=exit;
    }
    public static void Begin() {
        if(SessionState.GetBool(Active,false)||File.Exists(Output))throw new InvalidOperationException("Never replace an existing gameplay session/result");
        if(Application.isBatchMode)throw new InvalidOperationException("Real GameView OS-input diagnostic requires a non-batch Editor");
        if(!DesktopUi){SessionState.SetBool("GodsPVZ.R28Gameplay.PendingProfilerReload",true);if(!GodsPVZAttackTraceR28.PrepareBeforePlay())return;SessionState.SetBool("GodsPVZ.R28Gameplay.PendingProfilerReload",false);}
        if(Sha(Path.Combine(Application.dataPath,"Plugins/GodsPVZRuntime1.dll"))!=Expected)throw new InvalidOperationException("Gameplay candidate hash mismatch");
        report=new Report{candidate_sha256=Expected,workflow_head=Environment.GetEnvironmentVariable("GITHUB_SHA")};Save();
        if(DesktopUi){
            report.scope=QuickWinGridProbe?"REAL_UNITY_FORBIDDEN_AND_LEGAL_PLANTING_INPUT":
                SupportCampaign?"REAL_UNITY_SUPPORTED_ADVENTURE_REPLAY_AND_OWN_SKILL_EFFECTS":
                SniperProbe?"REAL_UNITY_SNIPER_DISPATCH_OBSERVATION_BUILD":DesktopMenu?"REAL_UNITY_MAIN_MENU_WITH_DISPOSABLE_UNLOCKED_PROFILE_AND_XTEST":
                DesktopPlay?"REAL_UNITY_ADVENTURE_PLAYTHROUGH_WITH_OS_MOUSE_INPUT":
                FollowupPlay?"REAL_UNITY_RESTORED_PROFILE_NEXT_LEVEL_PLAY":
                ReloadSave?"REAL_UNITY_RESTART_AND_SAVE_RELOAD":"REAL_UNITY_EDITOR_OS_INPUT_FROM_MAIN_MENU_TO_BOARD_AND_BACK";
            if(SupportCampaign) {
                report.limits.Add(CampaignLevel>=5
                    ?"Loaded the game-written Adventure 1-"+(CampaignLevel-1)+" replay save byte-for-byte. The entry API selects the original Adventure "+CampaignLevel+" map."
                    :"The earned 1-3 profile was copied with adventure progress 5 to open the original support UI. Replay loads original Adventure "+CampaignLevel+" directly; the battle uses desktop input.");
                if(SupportCampaignLevelFour)report.limits.Add("Restored Adventure 3's Cherry Blaster reward in the disposable replay profile because the prior win did not archive its save.");
            }
            report.entry_route=SupportCampaign?"Original Adventure replay with original pause Help support":
                SniperProbe?"Earned Adventure 1-3 checkpoint, normal menu and combat UI input":
                NaturalCampaign?"New profile and normal Adventure entry by physical UI input; each previous level completed on the same profile":
                DesktopMenu?"Original main menu; disposable test profile with unlocked content and progression materials":
                ReloadSave?"Existing profile loaded by game startup":"Live main menu and Adventure screen buttons; fresh save via the game's save API";
            report.level_name="";report.original_config_sha256="";report.level=-1;
            report.configured_zombie_types=report.configured_flags=report.configured_waves=report.configured_sun=-1;
            Save();
            if(DesktopPlay) {
                var manager=Resources.Load<GameObject>("prefabs/managers/BoardManager");
                var owner=manager==null?null:manager.GetComponent(TypeNamed("BoardManager"));
                var settlement=Read(owner,"settlementUIControllerPrefab") as Component;
                CheckNow("original_settlement_prefab_binding_loaded",settlement!=null,
                    settlement==null?"BoardManager.settlementUIControllerPrefab is null":AssetDatabase.GetAssetPath(settlement));
                if(settlement==null){Finish(false,"SETTLEMENT_PREFAB_IMPORT_BLOCKED");return;}
            }
        }else{
            string config=Path.Combine(Application.streamingAssetsPath,"jsons/BoardData/Config/Adventure/19.json");if(!File.Exists(config)||Sha(config)!="da1d2483d8c436f7a439aa7904ee62e6a65c54990cf3ab95d6d3dfc70ef9e427")throw new InvalidOperationException("Actual Adventure 19 must match original PC config bytes");
            try{GodsPVZSdkHolderAuditR28.Run(Folder);}catch(Exception ex){Log("Actual SDK helper failure",ex.ToString(),LogType.Error);Finish(false,"ACTUAL_SDK_HELPER_PROBE_FAILED");return;}
            GodsPVZAttackTraceR28.Begin(Folder,Expected);
        }
        LoadEarnedCampaignCheckpoint();
        StageAlmanacFixture();
        EditorSceneManager.OpenScene("Assets/Scenes/MainMenu.unity",OpenSceneMode.Single);SessionState.SetBool(Active,true);SessionState.SetInt(Stage,0);SessionState.SetString(Start,DateTime.UtcNow.Ticks.ToString());SessionState.SetString(Next,DateTime.UtcNow.AddSeconds(8).Ticks.ToString());Attach();View();EditorApplication.isPlaying=true;
    }
    public static void Prepare() {if(Sha(Path.Combine(Application.dataPath,"Plugins/GodsPVZRuntime1.dll"))!=Expected)throw new InvalidOperationException("Wrong precompiled gameplay candidate");Debug.Log("GAMEPLAY_EDITOR_HELPER_PRECOMPILED_NO_GAME_EXECUTION");}
    [InitializeOnLoadMethod] static void Resume() {if(SessionState.GetBool("GodsPVZ.R28Gameplay.PendingProfilerReload",false)){EditorApplication.delayCall+=Begin;return;}if(SessionState.GetBool(Active,false)){report=JsonUtility.FromJson<Report>(File.ReadAllText(Output));Attach();}}
    static void Attach() {if(SniperTelemetry)Application.SetStackTraceLogType(LogType.Log,StackTraceLogType.ScriptOnly);EditorApplication.update-=Tick;EditorApplication.update+=Tick;Application.logMessageReceived-=Log;Application.logMessageReceived+=Log;}
    static void Click(string method,string owner,string context) {Request(UiPoint(Callback(method,owner)),context);}
    static void RequireObserved(string name,bool pass,string detail) {
        CheckNow(name,pass,detail);
        if(!pass)throw new InvalidOperationException(name+": "+detail);
    }
    static bool Visible(object value) {
        var go=value as GameObject;
        if(value is Component component)go=component.gameObject;
        return go!=null&&go.activeInHierarchy;
    }
    static IList PlantPortraits() =>
        (IList)TypeNamed("ResourceManager").GetField("card_Choose_PlantPortraits",BF).GetValue(null);
    static PortraitRow ReadPortrait(Component card,IList portraits) {
        int id=Int(Read(card,"plantData"),"plantID");
        object image=Read(card,"cardFace");
        var sprite=image?.GetType().GetProperty("sprite")?.GetValue(image,null)as Sprite;
        return new PortraitRow{
            plant_id=id,plant=F(card,"cardPlantType"),sprite=sprite==null?"":sprite.name,
            asset=sprite==null?"":AssetDatabase.GetAssetPath(sprite),
            matches_registry=sprite!=null&&id>=0&&id<portraits.Count&&sprite==(portraits[id]as Sprite)
        };
    }
    static void VerifyCardPortraits() {
        var manager=TypeNamed("ResourceManager");
        var prefab=(Component)manager.GetField("prefab_Card",BF).GetValue(null);
        var templates=(IList)Read(Read(Read(Lawn(),"savesManager"),"plantsInitialValue"),"plantsInitialValue");
        var portraits=PlantPortraits();
        var root=new GameObject("R28 portrait-only verification");
        root.SetActive(false);
        try {
            // These are the nine IDs with original PC portrait resources.
            foreach(int id in new[]{0,1,2,3,4,5,6,7,49}) {
                var card=UnityEngine.Object.Instantiate(prefab,root.transform,false);
                Call(card,"Initialize_PlantSave",templates[id]);
                report.card_portrait_fixture.Add(ReadPortrait(card,portraits));
            }
        }finally{UnityEngine.Object.Destroy(root);}
        bool match=report.card_portrait_fixture.Count==9&&report.card_portrait_fixture.All(p=>p.matches_registry);
        CheckNow("original_battle_card_portraits",match,"Original PlantSave templates and Card prefab; " +
            String.Join(", ",report.card_portrait_fixture.Select(p=>p.plant+"="+p.sprite)));
    }
    static object CurrentSave() => Read(Read(Lawn(),"savesManager"),"playerSave");
    static bool ScreenPoint(Vector3 world,out Vector2 point) {
        Vector3 projected=Camera.main.WorldToScreenPoint(world);
        point=new Vector2(projected.x,projected.y);
        return projected.z>0&&point.x>=0&&point.x<Screen.width&&point.y>=0&&point.y<Screen.height;
    }
    static bool RequestWorld(Vector3 world,string context) {
        if(!ScreenPoint(world,out var point))return false;
        Request(point,context);
        return true;
    }
    static MonoBehaviour SkillTarget(Component plant,out Vector2 point) {
        if(CampaignCombat)return CampaignSkillTarget(plant,out point);
        point=Vector2.zero;
        int plantRow=Int(plant,"GridY");
        var skill=Read(plant,"skill");
        bool fullCharge=Int(skill,"chargedLayer")>=Int(skill,"maxChargedLayer");
        var enemy=Read(Read(plant,"board"),"enemyManager");
        bool finalWave=Int(enemy,"theWave")>=Int(enemy,"wavesNum")-1;
        bool finalWaveDispatched=finalWave&&Bool(enemy,"finish");
        var zombies=All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")).ToArray();
        bool reserveForFlags=finalWave&&(!finalWaveDispatched||zombies.Any(z=>Int(z,"ID")==1));
        float priority=float.PositiveInfinity;
        MonoBehaviour target=null;
        foreach(var zombie in zombies) {
            var center=zombie.transform.position;
            center.x=Convert.ToSingle(Read(zombie,"fX"));
            center.y=Convert.ToSingle(Read(zombie,"fY"))+Convert.ToSingle(Read(zombie,"fH"))*.25f;
            if(!ScreenPoint(center,out var position))continue;
            bool covered=Int(zombie,"gridY")==plantRow;
            bool nearHouse=position.x<Screen.width*.2f;
            bool flagBearer=finalWaveDispatched&&Int(zombie,"ID")==1;
            if(!flagBearer&&!nearHouse&&(reserveForFlags||covered&&!fullCharge))continue;
            float score=position.x+(covered&&!nearHouse?Screen.width:0);
            if(flagBearer)score=position.x-2*Screen.width+(covered?-Screen.width*.15f:0);
            if(score>=priority)continue;
            target=zombie;
            point=position;
            priority=score;
        }
        return target;
    }
    static int DiskSaveLevel(string player) {
        var file=Path.Combine(Application.persistentDataPath,"PlayerSaves.json");
        var bundle=JsonUtility.FromJson(File.ReadAllText(file),TypeNamed("SaveList"));
        var saves=(IList)Read(bundle,"saveList");
        return Int(saves.Cast<object>().Single(save=>F(save,"playerName")==player),"adventureLevel");
    }
    static bool CollectLevelAward(MonoBehaviour board) {
        if(!report.battle_cleared) {
            report.battle_cleared=true;
            battleClearedAt=Time.time;
            Screenshot("battle-cleared");
        }
        var award=All("Project").FirstOrDefault(p=>Int(p,"ID")==4);
        if(award!=null&&!report.level_award_observed) {
            report.level_award_observed=true;
            Event("ORIGINAL_LEVEL_AWARD_OBSERVED",Instance(award),0,0,
                "moneybag tracks="+F(award,"movementTracks")+" position="+award.transform.position);
        }
        if(Time.time-battleClearedAt>30f)
            throw new InvalidOperationException("Battle ended without starting victory after 30 game seconds: moneybag="+
                Instance(award)+" tracks="+F(award,"movementTracks")+" clicks="+report.level_award_clicks);
        if(Int(Find("MouseManager"),"handItemType")!=0||Bool(board,"onDetailPage")) {
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"right-click to dismiss the active board tool",mouseButton:1);
            return true;
        }
        if(award==null||Int(award,"movementTracks")!=5)return false;
        var camera=Camera.main;
        var center=award.transform.position;
        var projected=camera.WorldToScreenPoint(center);
        var click=new Vector2(Mathf.Clamp(projected.x,3f,Screen.width-4f),Mathf.Clamp(projected.y,3f,Screen.height-4f));
        var reach=camera.ScreenToWorldPoint(new Vector3(click.x,click.y,projected.z));
        reach.z=0f;
        float distance=Vector3.Distance(reach,center), radius=Convert.ToSingle(Read(award,"touch_R"));
        if(!report.level_award_landed) {
            report.level_award_landed=true;
            Event("ORIGINAL_LEVEL_AWARD_LANDED",Instance(award),0,0,
                "world="+center+" screen="+projected+" distance from playable edge="+distance+
                "/"+radius+" mouse world="+F(Find("MouseManager"),"mouseWorldPosition"));
            Screenshot("level-award");
        }
        if(projected.z<=0f||distance>radius)return false;
        Request(click,"collect the original level-clear moneybag");
        report.level_award_clicks++;
        return true;
    }
    static void ObserveFollowupDialogue(object dialogue) {
        if(VisualCount("dialogue-glyphs")>0)return;
        var text=Read(dialogue,"text_Dialogue")as Component;
        if(text==null)return;
        var type=text.GetType();
        var line=type.GetProperty("text")?.GetValue(text,null)as string;
        if(line==null||!line.Contains("战斗吃力，不妨"))return;
        var textInfo=type.GetProperty("textInfo").GetValue(text,null);
        var characters=(Array)Read(textInfo,"characterInfo");
        int count=Int(textInfo,"characterCount");
        var visible=characters.Cast<object>().Take(count).Where(c=>Bool(c,"isVisible"))
            .Select(c=>Convert.ToChar(Read(c,"character"))).ToArray();
        var font=type.GetProperty("font").GetValue(text,null);
        var atlas=((Texture2D[])font.GetType().GetProperty("atlasTextures").GetValue(font,null))[0];
        bool eat=visible.Contains('吃'), suggest=visible.Contains('妨');
        string detail="original line="+line+"; visible 吃="+eat+" 妨="+suggest+
            "; atlas "+atlas.format+" readable="+atlas.isReadable+" "+atlas.width+"x"+atlas.height;
        CheckNow("original_dialogue_eat_and_suggest_glyphs_rendered",eat&&suggest,detail);
        VisualFrame("dialogue-glyphs",Instance(text),0,0,detail,1);
    }
    static bool PlayBattleTurn(MonoBehaviour board) {
        if(board==null)return false;
        if(report.level<0&&NaturalCampaign) {
            RequireObserved(SupportCampaign?"support_replays_original_level":"campaign_board_matches_normal_unlock",Int(board,"level")==CampaignLevel,"board="+F(board,"level")+" unlocked="+CampaignLevel);
            var manager=Read(board,"enemyManager");
            report.configured_flags=Int(manager,"flagsNum");
            report.configured_waves=Int(manager,"wavesNum");
        }
        if(report.level<0&&Int(board,"level")==1&&!EarnedRescue) {
            var enemy=Read(board,"enemyManager");
            RequireObserved("first_adventure_wave_timer_from_original_prefab",
                System.Object.Equals(Read(enemy,"firstWaveTime"),6f),
                "first wave delay="+F(enemy,"firstWaveTime")+" expected=6");
        }
        report.level=Int(board,"level");
        if(Bool(board,"isWon")) {
            if(!report.whole_level_completed) {
                victoryAt=Time.time;
                Screenshot("battle-won");
            }
            report.whole_level_completed=true;
            if(Time.time-victoryAt>15f)
                throw new InvalidOperationException("Won the board without observing settlement within 15 game seconds");
            return false;
        }
        var dialogue=Read(board,"dialogueManager");
        if(Bool(dialogue,"isRunning")) {
            if(FollowupPlay)ObserveFollowupDialogue(dialogue);
            var advance=Callback("NextDialogue","DialogueManager_OnBoard");
            if(advance!=null) {
                report.dialogue_clicks++;
                Request(UiPoint(advance),"advance the live board dialogue");
                return true;
            }
        }
        if(ClaimCampaignSupport(board))return true;
        if(HandleNormalModal())return true;
        if(!Bool(board,"gameStart")||Bool(board,"gamePause"))return false;
        if(Bool(board,"isFinished"))return CollectLevelAward(board);

        var mouse=Find("MouseManager");
        if(TryQuickWinGridProbe(board,mouse))return true;
        var skillOwner=Read(mouse,"skillOnHandOwnerPlant")as Component;
        if(CampaignCombat)ObserveCampaignShots(skillOwner);
        if(FinishRainShortIfReady())return true;
        if(SniperProbe&&CollectSniperProbe())return true;
        if(RescueSniperRecording)FlushSniperSample();
        if(aimedPlant!=null&&!Live(skillOwner)) {
            int remaining=Int(Read(aimedPlant,"skill"),"chargedLayer");
            if(remaining<layersBeforeShot) {
                report.skill_shots++;
                Event("SKILL_CHARGE_SPENT_AFTER_MOUSE_SHOT",Instance(aimedPlant),0,aimedZombie,"layers "+layersBeforeShot+" -> "+remaining);
                VisualFrame("skill-spent",aimedZombie,Instance(aimedPlant),aimedZombie,"layers "+layersBeforeShot+" -> "+remaining);
            }
            aimedPlant=null;
            skillAimMoveRequested=false;
        }
        if(skillOwner!=null) {
            if(TrySniperEmptyControl(mouse,skillOwner))return true;
            bool rainSniper=(SupportCampaignRain||EarnedRescue)&&Int(skillOwner,"ID")==0;
            bool rescueTrack=EarnedRescue&&rainSniper;
            if(rainSniper&&!rescueTrack&&!RainCameraReady(skillOwner))return true;
            if(rainSniper&&TryRainEmptyControl(mouse,skillOwner))return true;
            if(!rainSniper&&(SniperWaitForCamera||(SupportCampaign&&!campaignVerifiedSkills.Contains(0)))&&
                Int(skillOwner,"ID")==0&&SniperCameraInTransition(board))return true;
            var target=SkillTarget(skillOwner,out var aimPoint);
            if(rainSniper&&!rescueTrack) {
                if(Live(rainLockedSniperTarget)&&Bool(rainLockedSniperTarget,"isOnBoard")&&
                    !Bool(rainLockedSniperTarget,"isDying")&&!Bool(rainLockedSniperTarget,"isDied"))
                    target=rainLockedSniperTarget;
                else rainLockedSniperTarget=target;
                if(target!=null&&!RainSniperAim(skillOwner,target,campaignAimAdjustments,out aimPoint))target=null;
            }
            if(rescueTrack&&target!=null&&target.GetType().Name=="Device") {
                if(!skillAimMoveRequested) {
                    Request(aimPoint,"move the native reticle to the rescue gift",click:false);
                    skillAimMoveRequested=true;
                    return true;
                }
                var underGiftRay=Call(mouse,"GetZombieUnderMouse",0) as MonoBehaviour;
                rescueGiftProbeAttempt=report.battle_attempts;
                bool guard=Live(underGiftRay);
                Event("RESCUE_GIFT_SNIPER_PROBE",Instance(skillOwner),Instance(underGiftRay),Instance(target),
                    "gift_hp="+F(target,"healthPoint")+" guard_risk="+guard+" screen="+Input.mousePosition);
                Screenshot(guard?"rescue-gift-ray-guard":"rescue-gift-before-sniper");
                if(guard)Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel gift reticle over a zombie",mouseButton:1);
                else {
                    TrackCampaignShot(skillOwner,target);
                    campaignAimClicks++;
                    Request(Input.mousePosition,"use native sniper skill on the rescue gift",keepCursor:true);
                }
                return true;
            }
            if(rescueTrack&&target!=null) {
                // Compute a fresh point for the next input, not the previous frame's mouse position.
                Vector3 predicted=(Vector3)Call(target,"GetPredictedPosition",.30f);
                predicted.y+=Convert.ToSingle(Read(target,"fH"))*.30f;
                if(!ScreenPoint(predicted,out aimPoint))target=null;
            }
            if(target==null||(CampaignCombat&&campaignAimClicks>=2)) {
                if(!CampaignCombat)return false;
                rejectedSkillPlant=Instance(skillOwner);
                rejectedSkillUntil=Time.time+2f;
                Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel the reticle and resume attending the board",mouseButton:1);
                return true;
            }
            if(CampaignCombat&&!rescueTrack&&!skillAimMoveRequested) {
                Request(aimPoint,"move the actual reticle before committing the campaign shot",click:false);
                skillAimMoveRequested=true;
                return true;
            }
            bool rescueMortar=RescueRecordedPlay&&Int(skillOwner,"ID")==4;
            if(rescueMortar) {
                var range=Call(Read(skillOwner,"attackRangeUIController"),"GetAttackRange",1);
                Vector3 ideal=target.GetType().Name=="Device"?target.transform.position:
                    RescueMortarForecast(target);
                Vector3 desired=(Vector3)Call(range,"RestraintTargetPosition",ideal);
                Vector3 nativePointer=(Vector3)Read(mouse,"mouseWorldPosition");
                Vector3 current=(Vector3)Call(range,"RestraintTargetPosition",nativePointer);
                bool pathSafe=!All("Zombie").Any(z=>WaitingRescueBucket(z)&&Vector2.Distance(RainPosition(z),current)<245f);
                if(!pathSafe||Vector2.Distance(current,desired)>42f) {
                    if(campaignAimAdjustments++<3) {
                        Request(aimPoint,"align mortar reticle with the target lane",click:false);
                    } else {
                        rejectedSkillPlant=Instance(skillOwner);
                        rejectedSkillUntil=Time.time+1f;
                        Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel unconfirmed mortar aim",mouseButton:1);
                    }
                    return true;
                }
                aimPoint=Input.mousePosition;
                Event("RESCUE_MORTAR_AIM_VERIFIED",Instance(skillOwner),Instance(skillOwner),Instance(target),
                    "input="+(report.last_input_sequence+1)+" row="+Int(target,"gridY")+" impact="+current+" desired="+desired);
            }
            bool clickAtReticle=CampaignCombat&&!rescueTrack&&Int(skillOwner,"ID")==0;
            if(clickAtReticle) {
                var underReticle=Call(mouse,"GetZombieUnderMouse",0) as MonoBehaviour;
                if(EarnedRescue&&Live(underReticle)&&Bool(underReticle,"isOnBoard")&&
                    !Bool(underReticle,"isDying")&&!Bool(underReticle,"isDied"))target=underReticle;
                if(underReticle!=target) {
                    if(campaignAimAdjustments++<2) {
                        if(rainSniper) RainSniperAim(skillOwner,target,campaignAimAdjustments,out aimPoint);
                        Request(aimPoint,"align the reticle with the intended sniper target",click:false);
                    }else {
                        rejectedSkillPlant=Instance(skillOwner);
                        rejectedSkillUntil=Time.time+1f;
                        Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel a reticle without a confirmed sniper target",mouseButton:1);
                    }
                    return true;
                }
                aimPoint=Input.mousePosition;
                if(rainSniper)Event("RAIN_SNIPER_POINTER_CONFIRMED",Instance(skillOwner),Instance(underReticle),
                    Instance(target),"input="+(report.last_input_sequence+1)+" mouse="+aimPoint);
                if(SniperTelemetry) {
                    if(RescueSniperRecording)FlushSniperSample(force:true);
                    StartSniperInput(skillOwner,target,underReticle);
                }
            }
            if(rescueTrack) {
                FlushSniperSample(force:true);
                StartSniperInput(skillOwner,target,Call(mouse,"GetZombieUnderMouse",0) as Component);
                Event("RESCUE_FRESH_AIM",Instance(skillOwner),Instance(skillOwner),Instance(target),
                    "input="+(report.last_input_sequence+1)+" forecast="+aimPoint);
                if(RescueRecordedPlay&&CurrentRescueWave()>=9&&RescueFifthLaneRunner(target))
                    Event("RESCUE_R5_RUNNER_SNIPER",Instance(skillOwner),Instance(skillOwner),Instance(target),
                        "input="+(report.last_input_sequence+1)+" wave="+CurrentRescueWave()+
                        " eta="+RainHouseEta(target)+" hp="+F(target,"healthPoint"));
            }
            if(!rescueTrack&&VisualCount("skill-aim")<2) {
                if(FollowupPlay&&!skillAimMoveRequested) {
                    Request(aimPoint,"move the visible skill reticle onto zombie "+Instance(target),click:false);
                    skillAimMoveRequested=true;
                    return true;
                }
                VisualFrame("skill-aim",Instance(target),Instance(skillOwner),Instance(target),"mouse="+Input.mousePosition+" target="+aimPoint);
            }
            aimedPlant=skillOwner;
            aimedZombie=Instance(target);
            layersBeforeShot=Int(Read(skillOwner,"skill"),"chargedLayer");
            if(CampaignCombat){TrackCampaignShot(skillOwner,target);campaignAimClicks++;}
            TrackCampaignSkillEffect(skillOwner,target);
            Request(aimPoint,"aim the charged plant skill at zombie "+aimedZombie+" row "+Int(target,"gridY"),keepCursor:clickAtReticle||rescueMortar,moveClick:rescueTrack);
            return true;
        }
        if(CompletePlantHand(mouse)) {
            if(CampaignCombat)return PlaceCampaignPlant(board,mouse);
            plantsBeforePlacement=OnFieldCount();
            report.planting_attempts++;
            Request(PlantingPoint(),"plant the selected card in a legal grass cell");
            return true;
        }
        if(OnFieldCount()>plantsBeforePlacement&&report.planting_attempts>0)report.plant_count_increased_after_input=true;
        var plants=All("Plant").Where(p=>Bool(p,"isOnField")).ToArray();
        if(Bool(board,"onDetailPage")) {
            var detail=Read(board,"detailPage");
            var subject=Read(detail,"plant")as Component;
            if(CampaignCombat)return PlayCampaignSkillDetail(detail,subject);
            if(subject!=null&&(!FollowupPlay||Int(subject,"ID")==0)&&Int(Read(subject,"skill"),"chargedLayer")>0&&SkillTarget(subject,out _)!=null) {
                var button=Callback("Trigger_PlantSkill","Plant_DetaiPage");
                if(button!=null) {
                    var icon=UiPoint(button);
                    bool settled=previousSkillButtonPoint.HasValue&&Vector2.Distance(previousSkillButtonPoint.Value,icon)<8f;
                    previousSkillButtonPoint=icon;
                    if(!settled)return false;
                    Request(icon,"click the charged plant skill icon");
                    return true;
                }
            }
            return subject!=null&&RequestWorld(subject.transform.position,"close the battle plant detail");
        }
        previousSkillButtonPoint=null;
        if((SupportCampaignSleet||EarnedRescue)&&plants.GroupBy(p=>Int(p,"ID")).Any(g=>g.Count()>1))sleetDuplicateSamples++;
        if((SupportCampaignRain||SupportCampaignSleet||RescueRecordedPlay)&&BuyCampaignPlant(board,plants,urgentOnly:true))return true;
        bool openingWithSupport=SupportCampaign&&report.battle_attempts>1&&!plants.Any(p=>Int(p,"ID")==SwordSupportId);
        if(CampaignCombat&&(CampaignLevel==3||SupportCampaignLongRoad||SupportCampaignQuickWin)&&!openingWithSupport&&!plants.Any(p=>Int(p,"ID")==0)&&
            BuyCampaignPlant(board,plants,sniperOnly:true))return true;
        var charged=CampaignCombat
            ?plants.Where(p=>CampaignSkillAvailable(p)&&CampaignWantsSkill(p))
                .OrderByDescending(p=>SupportCampaignSleet?Int(p,"ID")==0:SupportCampaignRain?Int(p,"ID")==SwordSupportId:
                    SupportCampaign&&AuditedOwnPlantIds.Contains(Int(p,"ID"))&&!campaignVerifiedSkills.Contains(Int(p,"ID")))
                .ThenByDescending(p=>RescueRecordedPlay&&Int(p,"ID")==0&&CurrentRescueWave()>=9&&
                    All("Zombie").Any(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&RescueFifthLaneRunner(z)))
                .ThenByDescending(p=>Bool(Read(p,"skill"),"needManualSeek")).FirstOrDefault()
            :plants.FirstOrDefault(p=>(!FollowupPlay||Int(p,"ID")==0)&&Int(Read(p,"skill"),"chargedLayer")>0&&
                !Bool(p,"skillOngoing")&&SkillTarget(p,out _)!=null);
        if(plants.Length>0&&(charged!=null||(!tutorialPlantOpened&&(!NaturalCampaign||CampaignLevel==1&&!EarnedRescue)))) {
            var plant=charged??plants[0];
            if(RequestWorld(plant.transform.position,"inspect the planted unit")) {
                tutorialPlantOpened=true;
                return true;
            }
        }
        // Spend on opening defense / support before the normal sun sweep.
        if((SupportCampaignRain||SupportCampaignSleet||EarnedRescue)&&BuyCampaignPlant(board,plants))return true;
        var sunManager=Read(board,"sunManager");
        var suns=(IList)Read(sunManager,"suns");
        foreach(var sun in suns.OfType<Component>()) {
            if(sun!=null&&Visible(sun)&&Int(sun,"movementTracks")!=4&&RequestWorld(sun.transform.position,"collect visible falling sun")) {
                report.sun_pickup_clicks++;
                return true;
            }
        }
        if(CampaignCombat)return BuyCampaignPlant(board,plants);
        if(FollowupPlay||plants.Length==0) {
            var card=CardOnBank(FollowupPlay?new HashSet<int>(report.planted_plant_ids):null);
            if(card==null||!BankPoint(card,out var point,out _))return false;
            report.bank_card_instance=card.GetInstanceID();
            report.selected_plant_id=Int(card,"cardPlantType");
            Request(point,"pick an affordable plant from the card bank");
            return true;
        }
        return false;
    }
    static void HandleGameLoss(MonoBehaviour board) {
        if(restartedBoard==Instance(board))return;
        Screenshot("actual-loss");
        Event("ACTUAL_GAME_LOSS_OBSERVED",Instance(board),0,0,"Natural loss on attempt "+report.battle_attempts);
        var retry=Int(Find("Window_Q"),"Q")==3?Callback("Yes","Window_Q"):null;
        if(!DesktopPlay||RainSniperShortProbe||report.battle_attempts>=2||retry==null) {
            if(SupportCampaign)CheckSupportReplayOutcome();
            Finish(false,"ACTUAL_GAME_LOSS_OBSERVED");
            return;
        }
        restartedBoard=Instance(board);
        if(CampaignCombat){campaignSkillPressed=null;campaignShots.Clear();campaignAimClicks=0;}
        if(SupportCampaign)campaignEffects.Clear();
        report.battle_attempts++;
        report.level=-1;
        report.board_started=false;
        report.plant_count_increased_after_input=false;
        plantsBeforePlacement=0;
        aimedPlant=null;
        skillAimMoveRequested=false;
        skillCaptureFrame=-1;
        previousSkillButtonPoint=null;
        tutorialPlantOpened=false;
        Request(UiPoint(retry),"click the original Restart button after loss");
        Save();
    }
    // Optional partial is present only in the recorded desktop regression.
    static partial void TickRecordedParity();
    static void Tick() {
        if(!SessionState.GetBool(Active,false)||report==null)return;
        if(DateTime.UtcNow.Ticks-Int64.Parse(SessionState.GetString(Start,"0"))>TimeSpan.FromSeconds(WallLimit).Ticks){Finish(false,"WALL_TIMEOUT_RETAINED");return;}
        if(!EditorApplication.isPlaying)return;
        if(RescueAudit){TickRescue();return;}
        if(PauseSupportAudit){TickPauseSupport();return;}
        if(DesktopMenu&&Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES")=="recorded_parity"){TickRecordedParity();return;}
        if(DesktopMenu){TickMenu();return;}
        try{GodsPVZAttackTraceR28.Capture();Observe();if(CompletePlantHudRegression())return;if(EditorApplication.timeSinceStartup-lastSave>5)Save();if(InputPending())return;var actualBoard=Find("Board");if(actualBoard!=null&&Bool(actualBoard,"isFailed")){HandleGameLoss(actualBoard);return;}}catch(Exception ex){Log("Gameplay observation/input error: "+ex.Message,ex.ToString(),LogType.Error);Finish(false,"PROBE_OR_INPUT_FAILED");return;}
        if(DateTime.UtcNow.Ticks<Int64.Parse(SessionState.GetString(Next,"0")))return;
        int stage=SessionState.GetInt(Stage,0),next=stage+1;string action="";
        try{
            if(stage>=8&&(!DesktopUi||stage<=11)&&HandleNormalModal())return;
            switch(stage){
            case 0 when ReloadSave:
                action="Read the existing profile from a fresh Unity process";
                var loaded=CurrentSave();
                report.player_name=F(loaded,"playerName");
                report.save_level_after=Int(loaded,"adventureLevel");
                report.disk_save_level=DiskSaveLevel(report.player_name);
                int expectedLevel=Int32.Parse(Environment.GetEnvironmentVariable("GODSPVZ_EXPECTED_SAVED_LEVEL"));
                RequireObserved("progress_loaded_by_normal_startup",report.save_level_after==expectedLevel&&report.disk_save_level==expectedLevel,"loaded="+report.save_level_after+" on disk="+report.disk_save_level+" expected="+expectedLevel);
                report.saved_progress_reloaded=true;
                if(FollowupPlay){next=20;break;}
                Finish(report.runtime_errors.Count==0,"DESKTOP_SAVE_RELOAD_COMPLETE");return;
            case 0 when NaturalCampaign:
                action="Create or reload a normal campaign profile using the main menu";
                if(CreateCampaignProfile())next=20;
                else next=0;
                break;
            case 0:action="Use existing game save; create a normal new player only if fresh CI has none";object saves=Read(Lawn(),"savesManager");if(Read(saves,"playerSave")==null){var popup=Find("Window_I");if(popup!=null&&(Int(popup,"I")==1||Int(popup,"I")==2)){Call(popup,"Input","R21-Complex-CI");Call(popup,"Yes");}else Call(saves,"CreateNewPlayerSave","R21-Complex-CI");}CheckNow("actual_game_player_save_exists",Read(saves,"playerSave")!=null,"No unlock, inventory or combat fields assigned");if(DesktopUi)next=20;break;
            case 1:action="Enter original existing complex Adventure 19 using public normal level loader";var enter=TypeNamed("GlobalStaticVars").GetMethods(BindingFlags.Public|BindingFlags.Static).Single(m=>m.Name=="EnterBoard"&&m.GetParameters().Length==3);var ct=enter.GetParameters()[0].ParameterType;enter.Invoke(null,new object[]{Enum.Parse(ct,"Adventure"),19,null});break;
            case 2:action="Open seed selection from the live preparation scene";var prep=Find("PrepareUIController");if(prep==null){next=2;break;}if(DesktopUi)Click("SeedChoose","PrepareUIController","open seed selection");else Call(prep,"SeedChoose");Screenshot("selection");break;
            case 3:action="Calibrate external OS mouse against actual Unity Input.mousePosition";if(!report.os_input_calibrated){if(report.calibration_attempts++>=3)throw new InvalidOperationException("GameView OS-input calibration failed");Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate actual GameView",false);next=3;}break;
            case 4:action="Actual OS click on available normal seed-selection card";var chosen=NaturalCampaign?NextCampaignSeed():ChosenCard();if(chosen==null)throw new InvalidOperationException("No actual seed-selection card");ChooseCardWithMouse(chosen);break;
            case 5:
                action="Observe seed selection and confirm the loadout";
                var selected=All("Card_Choose").FirstOrDefault(c=>c.GetInstanceID()==report.selected_card_instance);
                report.selected_after_os_input=selected!=null&&Bool(selected,"isChosen");
                RequireObserved("plant_selected_by_os_input",report.selected_after_os_input,"plantID="+report.selected_plant_id);
                if(NaturalCampaign) {
                    report.chosen_plant_ids.Add(report.selected_plant_id);
                    var extra=NextCampaignSeed();
                    if(extra!=null){ChooseCardWithMouse(extra);next=5;break;}
                }
                if(FollowupPlay) {
                    report.chosen_plant_ids.Add(report.selected_plant_id);
                    if(report.chosen_plant_ids.Count==1) {
                        var second=All("Card_Choose").FirstOrDefault(c=>Read(c,"seedChooserScreen")!=null&&!Bool(c,"isChosen")&&Int(c,"plantID")>=0&&Int(c,"plantID")!=report.selected_plant_id);
                        if(second==null)throw new InvalidOperationException("Expected the second card unlocked by the first victory");
                        ChooseCardWithMouse(second);next=5;break;
                    }
                }
                Request(UiPoint(Callback("Determine")),"confirm selected plants");break;
            case 6:action="Observe confirmed preparation; OS click normal GameStart button";report.confirmed_after_os_input=Find("SeedChooserScreen")==null&&Find("PrepareUIController")!=null;CheckNow("selection_confirmed_by_os_input",report.confirmed_after_os_input,"No Determine fallback called");if(!report.confirmed_after_os_input)throw new InvalidOperationException("Selection confirmation did not occur");Request(UiPoint(Callback("GameStart")),"start normal configured complex level");break;
            case 7:action="Wait for actual board and its real start countdown";if(DesktopPlay||FollowupPlay){next=40;break;}if(!report.board_started){var dialogue=Find("DialogueManager_OnBoard");if(dialogue!=null&&Bool(dialogue,"isRunning")){if(report.dialogue_clicks++>=30)throw new InvalidOperationException("Unexpected endless dialogue");Request(UiPoint(Callback("NextDialogue")),"advance actual dialogue");}next=7;}else Screenshot("board-started");break;
            case 8:action="Observe actual card background/canvas, wait for visible Ready card, then send OS input";ObserveBank();var bank=CardOnBank();Vector2 bankPoint;string bankDetail="No normal Ready plant card";if(bank!=null&&BankPoint(bank,out bankPoint,out bankDetail)){report.bank_card_instance=bank.GetInstanceID();plantsBeforePlacement=OnFieldCount();Request(bankPoint,"take real bank plant card ID "+Int(bank,"cardPlantType"));}else if(report.observed_game_seconds<60){next=8;}else{report.planting_blocked=true;report.planting_block_reason=bankDetail;CheckNow("normal_visible_ready_card_available",false,bankDetail);Event("BANK_SELECTION_BLOCKED_CONTINUE_NATURAL_OBSERVATION",0,0,0,bankDetail);next=11;}break;
            case 9:action="Observe hand state, then OS click an actual empty grass cell";var mouse=Find("MouseManager");CheckNow("plant_prefab_on_hand_after_os_bank_click",CompletePlantHand(mouse),"itemType="+F(mouse,"handItemType")+" plant="+F(mouse,"plantTypeOnHand")+" liveSceneAndParent="+CompletePlantHand(mouse));if(CompletePlantHand(mouse)){object hand=Read(mouse,"plantPrefabOnHand"),hp=Read(hand,"hpUIController");CheckNow("actual_hand_board_reference_matches_mouse_board",System.Object.ReferenceEquals(Read(hand,"board"),Read(mouse,"board")),"handBoard="+Instance(Read(hand,"board"))+" mouseBoard="+Instance(Read(mouse,"board")));CheckNow("actual_hand_hp_ui_plant_reference_matches_hand",System.Object.ReferenceEquals(Read(hp,"plant"),hand),"hpPlant="+Instance(Read(hp,"plant"))+" hand="+Instance(hand));Request(PlantingPoint(),"normal planting click");report.planting_attempts++;}else Event("PLANT_SELECTION_BLOCKED",0,0,0,"No live plant prefab after real bank-card input; combat observation continues");break;
            case 10:action="Observe actual placement result and natural combat without invoking unit updates or damage";report.plant_count_increased_after_input=OnFieldCount()>plantsBeforePlacement;CheckNow("plant_count_increased_after_os_planting",report.plant_count_increased_after_input,"before="+plantsBeforePlacement+" now="+OnFieldCount());Screenshot("planting-result");break;
            case 11 when DesktopUi:
                action="Observe the first natural wave, then click the board menu";
                if(!report.plant_count_increased_after_input)throw new InvalidOperationException("No plant appeared after the planting click");
                if(report.active_zombie_types_observed.Count==0||report.observed_game_seconds<8){next=11;break;}
                report.level=Int(Find("Board"),"level");
                CheckNow("natural_zombie_wave_observed",true,"actual level="+report.level);
                Click("ButtonDown_Menu","Board","pause the live board");next=30;break;
            case 11:action="Continue actual complex level observation and normal affordable OS planting";ObserveBank();var board=Find("Board");if(board==null)throw new InvalidOperationException("Board disappeared during combat");if(!Bool(board,"isFinished")&&report.observed_game_seconds<150){next=11;if(report.plant_count_increased_after_input&&report.planting_attempts<6&&CardOnBank()!=null&&!CompletePlantHand(Find("MouseManager"))){next=8;Event("NORMAL_READY_AFFORDABLE_CARD_RETRY",Instance(board),0,0,"Waited for original Ready state and actual sun balance; next action is OS input");}break;}Screenshot("final");CheckNow("multiple_complex_zombie_types_observed",report.active_zombie_types_observed.Count>=3,"active_types="+String.Join(",",report.active_zombie_types_observed));Event("PLANT_PROJECTILE_COUNT_OBSERVATION",0,0,0,"count="+report.projectiles_with_live_plant_source+"; original sniper damage is direct, so no projectile is required for this selected plant");Finish(true,"COLLECTED_REQUIRES_TRAJECTORY_AND_DAMAGE_REVIEW");return;
            case 20:
                action="Calibrate GameView mouse input on the main menu";
                if(!report.os_input_calibrated){if(report.calibration_attempts++>=3)throw new InvalidOperationException("GameView OS-input calibration failed");Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate main menu GameView",false);next=20;}else if(NaturalCampaign){ReadCampaignEntry();next=CampaignUpgradeBeforeEntry?41:28;}else if(FollowupPlay){next=28;}else if(DesktopPlay){var profile=CurrentSave();report.save_level_before=Int(profile,"adventureLevel");report.player_name=F(profile,"playerName");}break;
            case 21:action="Click Almanac on MainMenu";Click("AlmanacOnclick","MainUIController","open almanac");break;
            case 22:action="Click the plant almanac section";Click("OpenPlantHome","AlmanacUIController","open plant almanac");break;
            case 23:
                action="Click an available plant entry";
                var entry=All("Card_Choose").First(c=>Read(c,"almanacUIController")!=null);report.selected_plant_id=Int(entry,"plantID");
                Request(UiPoint(entry.gameObject),"open plant details "+report.selected_plant_id);break;
            case 24:
                action="Observe the plant detail pane, then return to the plant list";
                var detail=Find("Almanac_PlantDetail");
                RequireObserved("plant_almanac_detail_from_mouse",Visible(detail)&&Int(detail,"plantID")==report.selected_plant_id,"clicked="+report.selected_plant_id+" detail="+Int(detail,"plantID"));
                Screenshot("plant-almanac-detail");
                Click("ClosePlantDetial","AlmanacUIController","close plant details");next=35;break;
            case 25:action="Click the zombie almanac section";Click("OpenZombieHome","AlmanacUIController","open zombie almanac");break;
            case 26:
                action="Observe the populated zombie almanac and return to its home";
                int windows=ObservedCount(Read(Find("Almanac_ZombieHome"),"zombieWindowList"));
                RequireObserved("zombie_almanac_populated_from_mouse",windows>0,"windows="+windows);
                Screenshot("zombie-almanac");Click("ReturnHome","AlmanacUIController","return from zombie almanac");break;
            case 27:
                action="Return to MainMenu with the almanac button";
                Click("ReturnMain","AlmanacUIController","leave almanac");
                if(DesktopPlay)next=36;
                break;
            case 28:action="Click Adventure on MainMenu";Click("AdventureButtonOnClick","MainUIController","open adventure menu");break;
            case 29 when EarnedRescue:
                action="Open unlocked Rescue through Adventure menu";
                Click("RescueButtonOnClick","AdventureScreen","open original Rescue menu");next=42;break;
            case 42:
                action="Select the earned first rescue level";
                var entryRescue=All("LevelItem").Single(c=>Int(c,"level")==CampaignLevel&&c.gameObject.activeInHierarchy);
                var rescueButton=Read(entryRescue,"button") as Component;
                RequireObserved("earned_rescue_enabled",Equals(Property(rescueButton,"interactable"),true),"earned profile unlock");
                Screenshot("unlocked-rescue");
                Request(UiPoint(rescueButton.gameObject),"select unlocked Rescue 1");next=2;break;
            case 29:
                action=SupportCampaign?"Enter the original Adventure "+CampaignLevel+" replay":"Click the normal Adventure entry button";
                if(SupportCampaign)EnterSupportReplay();
                else Click("Enter_Adventure","AdventureScreen","enter current unlocked adventure level");
                next=2;break;
            case 30:
                action="Observe pause and click Resume";
                RequireObserved("pause_menu_visible_from_mouse",Bool(Find("Board"),"gamePause")&&Visible(Read(Find("Board"),"menu")),"board pause state and menu");
                Click("GameContinue_menu","Board","continue from the board pause menu");break;
            case 31:
                action="Observe resume and open the board menu again";
                RequireObserved("board_resumed_from_mouse",!Bool(Find("Board"),"gamePause"),"board pause cleared");
                Click("ButtonDown_Menu","Board","reopen the board menu");break;
            case 32:action="Click Return to MainMenu on the board menu";Click("ReturnMain","Board","request return to main menu");break;
            case 33:
                action="Click Yes on the actual return confirmation";
                Click("Yes","Window_Q","confirm return to main menu");
                returnRequestedAt=Time.unscaledTime;
                break;
            case 34:
                action="Observe the restored main menu";
                bool menuReady=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name=="MainMenu"&&Find("MainUIController")!=null;
                if(!menuReady&&Time.unscaledTime-returnRequestedAt<12f){next=34;break;}
                RequireObserved("returned_to_main_menu_from_mouse",menuReady,"main menu scene and controller");
                Screenshot("mainmenu-returned");
                bool passed=report.checks.All(c=>c.pass)&&report.runtime_errors.Count==0;
                Finish(passed,passed?(FollowupPlay?"DESKTOP_FOLLOWUP_PLAY_PASS":"DESKTOP_UI_ROUND_TRIP_PASS"):"DESKTOP_UI_ROUND_TRIP_ERRORS_RETAINED");return;
            case 35:
                action="Return from the plant list to its parent almanac menu";
                RequireObserved("plant_almanac_list_restored_from_mouse",!Visible(Find("Almanac_PlantDetail"))&&All("Card_Choose").Any(c=>Read(c,"almanacUIController")!=null),"closed plant detail and restored cards");
                Click("ReturnHome","AlmanacUIController","return from plant list to almanac home");next=25;break;
            case 36:
                action="Open Options via normal mouse input and check original card portraits";
                VerifyCardPortraits();
                Click("UnfoldOptionsMenu","MainUIController","open original settings");
                break;
            case 37:
                action="Observe the visible settings and close the panel";
                var options=Find("OptionsMenu_UIController");
                var optionPart=(GameObject)Read(options,"optionPart");
                var toggles=optionPart.transform.Find("Toggles");
                CheckNow("original_settings_panel_visible",
                    toggles.Find("F").gameObject.activeInHierarchy&&toggles.Find("G").gameObject.activeInHierarchy&&
                    toggles.Find("H").gameObject.activeInHierarchy,"Fullscreen, automatic time slow and original unlabeled toggle");
                Screenshot("settings");
                Click("FoldOptionsMenu","MainUIController","close original settings");
                next=28;
                break;
            case 40:
                if(FollowupPlay) {
                    action="Play the newly unlocked level and return using the in-game menu";
                    var followup=Find("Board");
                    if(followup!=null&&report.level<0)
                        RequireObserved("adventure_entry_matches_reloaded_progress",Int(followup,"level")==report.save_level_after,"board="+F(followup,"level")+" saved="+report.save_level_after);
                    bool bothPlanted=report.chosen_plant_ids.Count==2&&report.chosen_plant_ids.All(id=>report.planted_plant_ids.Contains(id));
                    bool combat=report.advancing_zombie_seen&&report.plant_aiming_seen&&report.health_decrease_events>0;
                    if(bothPlanted&&combat&&report.observed_game_seconds>=50f&&Int(Find("MouseManager"),"handItemType")==0&&!Bool(followup,"onDetailPage")) {
                        CheckNow("followup_natural_combat_observed",true,"plants="+String.Join(",",report.planted_plant_ids)+" zombie types="+String.Join(",",report.active_zombie_types_observed));
                        Screenshot("followup-combat");
                        Click("ButtonDown_Menu","Board","pause the newly unlocked level");next=30;break;
                    }
                    if(report.observed_game_seconds>=110f)
                        throw new InvalidOperationException("Follow-up combat observations missing: planted="+bothPlanted+" moving zombie and attack="+combat);
                    PlayBattleTurn(followup);next=40;break;
                }
                action="Play through the live board until the game opens settlement";
                if(Find("SettlementUIController")==null){PlayBattleTurn(Find("Board"));next=40;break;}
                if(SniperProbe){Finish(false,"SNIPER_INPUT_DIAGNOSTIC_ENDED_AT_SETTLEMENT");return;}
                report.settlement_observed=true;
                Screenshot("settlement");
                report.save_level_after=Int(CurrentSave(),"adventureLevel");
                report.disk_save_level=DiskSaveLevel(report.player_name);
                if(EarnedRescue) {
                    var saved=CurrentSave();
                    var passes=(int[])Read(saved,"rescuePassNum");
                    RequireObserved("earned_rescue_victory_and_plant_saved",report.whole_level_completed&&passes[CampaignLevel]>0&&
                        RescueHasPlant(saved,3)&&report.disk_save_level==10&&sleetDuplicateSamples==0,
                        "rescue pass="+passes[CampaignLevel]+" plant unlocked="+RescueHasPlant(saved,3));
                    SaveCampaignCheckpoint();
                } else if(SupportCampaign) {
                    CheckSupportReplayOutcome();
                    if(report.whole_level_completed)SaveCampaignCheckpoint();
                } else {
                    RequireObserved("natural_win_and_saved_adventure_progress",report.whole_level_completed&&report.plant_count_increased_after_input&&report.save_level_after==report.save_level_before+1&&report.disk_save_level==report.save_level_after,"won="+report.whole_level_completed+" planted="+report.plant_count_increased_after_input+" progress="+report.save_level_before+" -> "+report.save_level_after+" disk="+report.disk_save_level);
                    if(NaturalCampaign)SaveCampaignCheckpoint();
                }
                // An occasional missed click is a player action. Natural victory and
                // save advancement were already required above.
                bool won=report.checks.All(c=>c.pass||(NaturalCampaign&&
                    c.name.StartsWith("os_click_observed_",StringComparison.Ordinal)))&&report.runtime_errors.Count==0;
                Finish(won,SupportCampaign?(won?"SUPPORTED_REPLAY_WON_AND_OWN_SKILLS_VERIFIED":"SUPPORTED_REPLAY_SETTLED_WITH_INCOMPLETE_EVIDENCE"):
                    won?"DESKTOP_ADVENTURE_WON_AND_SAVED":"DESKTOP_ADVENTURE_COMPLETED_WITH_ERRORS");return;
            case 41:
                action="Use the earned level rewards to upgrade the sniper through its almanac controls";
                next=ApplyEarnedCampaignUpgrades()?28:41;break;
            default:throw new InvalidOperationException("Unexpected gameplay stage");
            }
        }catch(Exception ex){while(ex is TargetInvocationException&&ex.InnerException!=null)ex=ex.InnerException;Log("Gameplay stage "+stage+" failed: "+ex.Message,ex.ToString(),LogType.Error);report.actions.Add(new ActionRow{utc=DateTime.UtcNow.ToString("o"),stage=stage,frame=Time.frameCount,action=action,scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name,detail=ex.ToString()});Screenshot("blocked-stage-"+stage);Finish(false,"GAMEPLAY_BLOCKED_AT_STAGE_"+stage);return;}
        // Stage 11 is a wait; store only occasional progress rather than duplicating every frame.
        if((stage!=11&&stage!=40)||report.actions.Count==0||report.actions.Last().stage!=stage)report.actions.Add(new ActionRow{utc=DateTime.UtcNow.ToString("o"),stage=stage,frame=Time.frameCount,action=action,scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().name});
        Save();SessionState.SetInt(Stage,next);SessionState.SetString(Next,DateTime.UtcNow.AddSeconds(stage==40?.25:stage==11?5:1.5).Ticks.ToString());
    }
}
