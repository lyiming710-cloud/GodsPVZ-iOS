using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static partial class GodsPVZGameplayAuditR28
{
    const string FixtureName="R28Lab", RenamedFixture="R28Test", NewFixture="R28New";
    static readonly int[] MenuPlantIds={0,1,2,3,4,5,6,7,49};
    static readonly int[] MenuSupplyIds={0,1,2,3,4,5,6,7,8,10,11,16,17,18,21,22,23,24,25,26,28,29,30,31,32,33,34,35,37,38,39,40};
    static bool DesktopMenu => Route=="desktop_menu" || Route=="desktop_menu_reload";
    static bool PlantStatsOnly => Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES")=="plant_stats";
    static string AlmanacFixture => Environment.GetEnvironmentVariable("GODSPVZ_ALMANAC_FIXTURE");

    [Serializable] public class MenuResult {
        public string feature,status,detail,last_step;
        public int first_frame,last_frame,steps_completed;
    }
    sealed class MenuCase {
        public string Name;
        public Action[] Steps;
    }
    sealed class MenuRetry : Exception {}
    sealed class MenuPurchase {
        public int Coins,Price,Target;
        public Dictionary<int,int> Demand,Before;
    }
    static List<MenuCase> menuPlan;
    static MenuResult menuResult;
    static int menuIndex,menuStep,menuScrolls,menuMoves,menuErrorsBefore,menuResetFrame=-1,menuCalibrationFrame;
    static double nextMenuAt;
    static MenuPurchase menuPurchase;
    static int examinedId,initialLevel,initialSkill,initialOrder,initialUnlocked;
    static bool originalAutoSlow;
    static int originalResolution, selectedResolution;
    static bool originalFullscreen, filterBefore;
    static float originalMusic,originalEffects;
    static string expectedName;
    static long saveTimeBeforeQuit;

    static object MenuSaves() => Read(Lawn(),"savesManager");
    static IList MenuProfiles(object bundle) => (IList)Read(bundle,"saveList");
    static IList CurrentProfiles() => MenuProfiles(Read(MenuSaves(),"saveList"));
    static string MenuSavePath() => Path.Combine(Application.persistentDataPath,"PlayerSaves.json");

    static void StageAlmanacFixture() {
        string source=AlmanacFixture;
        if(String.IsNullOrEmpty(source))return;
        if(Route!="desktop_menu"||Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true")
            throw new InvalidOperationException("The almanac fixture requires an isolated Actions desktop menu");
        if(Sha(source)!="9a3d19e0abfc6cdfba5dc51f5bf2332aa0d9febba3be16ddce256106affa8a78")
            throw new InvalidOperationException("The almanac fixture does not match the PC test");
        Directory.CreateDirectory(Application.persistentDataPath);
        // Each recorded scene starts from the identical disposable fixture.
        if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("GODSPVZ_PARITY_SCENE"))&&File.Exists(MenuSavePath()))
            File.Move(MenuSavePath(),Path.Combine(Folder,"previous-test-save.json"));
        File.Copy(source,MenuSavePath());
    }
    static IList DiskProfiles() => MenuProfiles(JsonUtility.FromJson(File.ReadAllText(MenuSavePath()),TypeNamed("SaveList")));
    static object NamedProfile(IList profiles,string name) =>
        profiles.Cast<object>().SingleOrDefault(s=>F(s,"playerName")==name);
    static object SavedPlant(object save,int id) =>
        ((IList)Read(save,"plantSaves")).Cast<object>().Single(p=>Int(p,"ID")==id);
    static int SupplyQuantity(object save,int id) =>
        Int(((IList)Read(save,"supplies")).Cast<object>().SingleOrDefault(s=>Int(s,"ID")==id),"quantity",0);
    static void FixtureSet(object target,string name,object value) => target.GetType().GetField(name,BF).SetValue(target,value);

    static void CreateMenuFixture() {
        // Setup is restricted to a fresh disposable Actions profile. Every
        // action after this function uses the game's own screen controls.
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true" || CurrentSave()!=null)
            throw new InvalidOperationException("The unlocked profile requires a fresh Actions game save directory");
        var saves=MenuSaves();
        var initial=Find("Window_I");
        if(initial!=null) { Call(initial,"Input",FixtureName); Call(initial,"Yes"); }
        else Call(saves,"CreateNewPlayerSave",FixtureName);
        var save=CurrentSave();
        if(F(save,"playerName")!=FixtureName)throw new InvalidOperationException("Original save creation did not select the fixture");
        FixtureSet(save,"adventureLevel",41);
        foreach(string flag in new[]{"miniGameUnlock","puzzleUnlock","survivalUnlock"})FixtureSet(save,flag,true);
        foreach(string bits in new[]{"almanac_ZombieLock","almanac_DeviceLock","adventureHardPassed","key_Tutorial"}) {
            var array=(bool[])Read(save,bits);
            for(int i=0;i<array.Length;i++)array[i]=true;
        }
        foreach(string passes in new[]{"rescuePassNum","minigamePassNum","adventureHardMaxStarNum"}) {
            var array=(int[])Read(save,passes);
            for(int i=0;i<array.Length;i++)array[i]=1;
        }
        FixtureSet(save,"coins",5000000);
        var plants=(IList)Read(save,"plantSaves");
        plants.Clear();
        foreach(int id in MenuPlantIds) {
            // Independent examples allow rank and skill tests even if a
            // preceding upgrade feature fails.
            int order=id==0||id==1 ? 1 : 2;
            int level=id==0 ? 29 : id==1 ? 30 : 10;
            plants.Add(Call(saves,"InitializeNewPlantSave",id,order,level,1));
        }
        var supplies=(IList)Read(save,"supplies");
        supplies.Clear();
        var create=TypeNamed("ResourceManager").GetMethod("CreatNewSupplies",BF,null,new[]{typeof(int)},null);
        foreach(int id in MenuSupplyIds) {
            object item=create.Invoke(null,new object[]{id});
            FixtureSet(item,"quantity",10000);
            supplies.Add(item);
        }
        Call(saves,"SavePlayerSave");
        Call(Find("MainUIController"),"LoadData");
        File.Copy(MenuSavePath(),Path.Combine(Folder,"MENU-INITIAL-SAVE.json"));
        expectedName=FixtureName;
        report.game_fields_assigned=true;
        report.save_unlock_modified=true;
        report.player_name=FixtureName;
        report.limits.Add(PlantStatsOnly
            ? "Disposable test profile and original menu callbacks. This focused check does not use XTest."
            : "Only a disposable profile was populated during setup. All menu actions then used XTest mouse, wheel or keyboard events.");
        report.limits.Add("Unity's Editor ignores Application.Quit. The exit-button test observes the original save write. Reload uses a second editor process.");
        report.limits.Add("The sample covers menu flows, representative purchases and modeled original unavailable modes. No combat was started.");
    }

    static GameObject MenuAt(string suffix) =>
        Resources.FindObjectsOfTypeAll<Transform>().FirstOrDefault(t=>t!=null&&t.gameObject.scene.IsValid()&&
            t.gameObject.activeInHierarchy&&Hierarchy(t).EndsWith(suffix,StringComparison.Ordinal))?.gameObject;
    static GameObject GameObjectOf(object o) => o as GameObject ?? (o as Component)?.gameObject;
    static void Expect(string name,bool pass,string detail="") => RequireObserved("menu_"+name,pass,detail);
    static void MenuPoint(GameObject go,string action) {
        if(go==null)throw new InvalidOperationException("No active UI control for "+action);
        var point=UiPoint(go);
        for(Transform parent=go.transform.parent;parent!=null;parent=parent.parent) {
            if(parent.name!="Viewport" || !(parent is RectTransform viewport))continue;
            var canvas=parent.GetComponentInParent<Canvas>();
            var camera=canvas==null||canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            var corners=new Vector3[4];
            viewport.GetWorldCorners(corners);
            var low=RectTransformUtility.WorldToScreenPoint(camera,corners[0]);
            var high=RectTransformUtility.WorldToScreenPoint(camera,corners[2]);
            if(point.y<low.y+4f || point.y>high.y-4f) {
                if(++menuScrolls>8)throw new InvalidOperationException("Control remained outside its viewport: "+Hierarchy(go.transform));
                var scrollRect=viewport.parent.GetComponent(TypeNamed("UnityEngine.UI.ScrollRect"));
                var scrollbar=Property(scrollRect,"verticalScrollbar") as Component;
                var bar=scrollbar==null ? null : (RectTransform)scrollbar.transform;
                var y=bar==null ? 0f : point.y<low.y ? bar.rect.yMin+4f : bar.rect.yMax-4f;
                var trackPoint=bar==null ? Vector2.zero : RectTransformUtility.WorldToScreenPoint(
                    camera,bar.TransformPoint(new Vector3(bar.rect.center.x,y,0)));
                if(Visible(scrollbar)&&new Rect(0,0,Screen.width,Screen.height).Contains(trackPoint)) {
                    Request(trackPoint,"scrollbar track to "+action);
                } else {
                    var inside=new Vector2((Mathf.Max(0f,low.x)+Mathf.Min(Screen.width,high.x))*.5f,
                                           (Mathf.Max(0f,low.y)+Mathf.Min(Screen.height,high.y))*.5f);
                    Request(inside,"scroll to "+action,click:false,scroll:point.y<low.y ? -36 : 36);
                }
                throw new MenuRetry();
            }
        }
        if(String.IsNullOrEmpty(AlmanacFixture)) {
            Request(point,action);
            return;
        }
        // OS window re-decoration can move the viewport after the initial
        // calibration. Use the actual pointer position before each test click.
        if(Vector2.Distance(Input.mousePosition,point)>3f) {
            if(++menuMoves>8)throw new InvalidOperationException("Could not align the cursor with "+action);
            Request(point,"align pointer for "+action,click:false);
            throw new MenuRetry();
        }
        Request(point,action,keepCursor:true);
    }
    static Action Tap(string callback,string owner) => () => MenuPoint(Callback(callback,owner),callback);
    static Action PathTap(string path) => () => MenuPoint(MenuAt(path),path);
    static Action TextEntry(string text) => () => Request(UiPoint(MenuAt("/InputField (TMP)")),"type fixture profile name",click:false,text:text);
    static Action ObserveMenu(string name,Action action) => () => { action(); Screenshot(name); };
    static object PlantDetail() => Find("Almanac_PlantDetail");
    static object CurrentDetailPlant() => Read(PlantDetail(),"plantSave");
    static Component AlmanacCard(int id) => All("Card_Choose").Single(c=>Int(c,"plantID")==id&&Read(c,"almanacUIController")!=null);

    static void ReadPurchase(string targetField) {
        var detail=PlantDetail();
        var cost=(IList)Read(detail,"suppliesItemList");
        var demands=cost.Cast<object>().Where(r=>Int(r,"demand",0)>0).GroupBy(r=>Int(Read(r,"supplies"),"ID"))
            .ToDictionary(g=>g.Key,g=>g.Sum(r=>Int(r,"demand")));
        menuPurchase=new MenuPurchase{
            Coins=Int(CurrentSave(),"coins"),Price=Int(detail,"levelUpPrice"),Target=Int(detail,targetField),
            Demand=demands,Before=demands.Keys.ToDictionary(id=>id,id=>SupplyQuantity(CurrentSave(),id))
        };
        Expect("purchase_preview",menuPurchase.Target>=0&&(menuPurchase.Price>0||demands.Count>0),
            "target="+menuPurchase.Target+" coins="+menuPurchase.Price+
            " items="+String.Join(",",demands.Select(x=>x.Key+":"+x.Value)));
    }
    static void CheckPurchase() {
        var save=CurrentSave();
        int coins=Int(save,"coins");
        Expect("coins_charged",coins==menuPurchase.Coins-menuPurchase.Price,
            menuPurchase.Coins+" -> "+coins+" expected cost "+menuPurchase.Price);
        foreach(var demand in menuPurchase.Demand) {
            int after=SupplyQuantity(save,demand.Key);
            Expect("materials_charged_"+demand.Key,after==menuPurchase.Before[demand.Key]-demand.Value,
                menuPurchase.Before[demand.Key]+" -> "+after+" expected cost "+demand.Value);
        }
    }
    static Action[] OpenPlant(int id) => new Action[]{
        Tap("AlmanacOnclick","MainUIController"), Tap("OpenPlantHome","AlmanacUIController"),
        ()=>MenuPoint(AlmanacCard(id).gameObject,"open plant "+id),
        ()=> {
            Expect("plant_detail",Int(PlantDetail(),"plantID")==id,"expected "+id);
            var plant=CurrentDetailPlant();
            initialLevel=Int(plant,"level");initialOrder=Int(plant,"order");initialSkill=Int(plant,"skillLevel");
            initialUnlocked=Convert.ToInt32(Call(plant,"GetSkillNum_Unlocked"));
        }
    };
    static Action[] ClosePlant() => new[]{
        Tap("ClosePlantDetial","AlmanacUIController"),PathTap("/PlantHome/Return"),Tap("ReturnMain","AlmanacUIController")
    };
    static void AddPlantCase(List<MenuCase> plan,string name,int id,params Action[] actions) {
        plan.Add(new MenuCase{Name=name,Steps=OpenPlant(id).Concat(actions).Concat(ClosePlant())
            .Concat(new[]{Tap("QuitGame","MainUIController")}).ToArray()});
    }
    static GameObject Selectable(object owner,string field) => GameObjectOf(Read(owner,field));
    static object Property(object owner,string name) => owner?.GetType().GetProperty(name)?.GetValue(owner,null);
    static string RenderedText(object owner,string field) => Property(Read(owner,field),"text") as string;

    static void AddArmor2DisplayCase(List<MenuCase> plan) {
        var steps=new List<Action>{Tap("AlmanacOnclick","MainUIController"),Tap("OpenZombieHome","AlmanacUIController")};
        foreach(var row in new[]{
            (10,1,1100,30,110,"铁网门","无特殊效果"),(15,3,2200,40,400,"重型盾","无特殊效果"),
            (16,4,1440,30,120,"轻型越障梯","持有此防具时"),(0,0,0,0,0,"无","无")
        }) {
            var (zombieId,armorType,hp,toughness,defense,armorName,armorDescription)=row;
            steps.Add(()=>{
                var zombie=All("Almanac_ZombieWindow").Single(z=>Int(z,"zombieID")==zombieId);
                MenuPoint(Selectable(zombie,"button"),"inspect zombie "+zombieId);
            });
            if(armorType!=0)steps.Add(Tap("CheckArmor2","Almanac_ZombieDetailPage"));
            steps.Add(ObserveMenu("armor2-zombie-"+zombieId,()=>{
                var page=Find("Almanac_ZombieDetailPage");
                int actualType=Int(Read(page,"zombieInfo"),"armor2Type");
                string health=RenderedText(page,"text_Armor2Hp");
                string resist=RenderedText(page,"text_Armor2Toughness");
                string protection=RenderedText(page,"text_Armor2Defense");
                string heading=RenderedText(page,"armor2");
                string effect=RenderedText(page,"text_Armor2Description");
                bool hasArmor=armorType!=0;
                CheckNow("menu_armor2_zombie_"+zombieId,
                    Int(page,"zombieID")==zombieId&&actualType==armorType&&
                    Visible(Read(page,"button_armor2"))==hasArmor&&Visible(Read(page,"armor2InfoPart"))==hasArmor&&
                    health=="血量: "+hp&&resist=="韧度: "+toughness&&protection=="防御值: "+defense&&
                    heading=="二类防具:"+armorName&&effect.StartsWith(armorDescription,StringComparison.Ordinal),
                    "type="+actualType+" "+heading+" / "+health+" / "+resist+" / "+protection+" / "+effect);
            }));
        }
        plan.Add(new MenuCase{Name="r28_armor2_display",Steps=steps.ToArray()});
    }

    static Action OpenAlmanacPlant(int id) => () => MenuPoint(AlmanacCard(id).gameObject,"open plant "+id);

    static Action CheckAlmanacSkill(string label,int id,string title) => ObserveMenu(label,()=>{
        var detail=PlantDetail();
        var system=Read(detail,"skillSystem");
        var boundSave=Read(system,"plantSave");
        var buttons=((IList)Read(system,"skillButtonControllers")).Cast<object>().ToArray();
        string shown=RenderedText(system,"title");
        string description=RenderedText(system,"description");
        bool content=title.Length==0
            ? new[]{"title","description","duration","text_Charge","text_ChargeLayer","text_ChargeType","text_TriggerType"}
                .All(field=>RenderedText(system,field)=="") &&
                !Visible(Read(system,"hourglass"))&&!Visible(Read(system,"ammo"))
            : shown==title&&description.Contains("CT炸药");
        var savedLocks=Enumerable.Range(1,3).Select(slot=>!Bool(Read(boundSave,"skill"+slot),"unlock")).ToArray();
        var shownLocks=buttons.Select(button=>Visible(Read(button,"image_lock"))).ToArray();
        CheckNow("menu_"+label,Visible(detail)&&Int(detail,"plantID")==id&&Int(boundSave,"ID")==id&&
            content&&shownLocks.SequenceEqual(savedLocks)&&savedLocks.SequenceEqual(new[]{id==49,true,true}),
            "plant="+Int(detail,"plantID")+" binding="+Int(boundSave,"ID")+" title="+shown+
            " description="+description+" locks="+String.Join(",",shownLocks));
    });

    static void CheckLevelDigits(string field,int level) {
        var label=Read(PlantDetail(),field);
        var info=Property(label,"textInfo");
        var chars=(Array)Read(info,"characterInfo");
        var atlas=(Texture2D)Property(Property(label,"font"),"atlasTexture");
        string rendered=String.Concat(Enumerable.Range(0,Int(info,"characterCount"))
            .Select(i=>chars.GetValue(i)).Where(c=>Bool(c,"isVisible")).Select(c=>F(c,"character")));
        CheckNow("menu_"+field+"_"+level,Visible(label)&&rendered==level.ToString()&&
            Int(info,"lineCount")==1&&atlas.format==TextureFormat.Alpha8,
            field+" text="+Property(label,"text")+" glyphs="+rendered+" lines="+Int(info,"lineCount")+
            " atlas="+atlas.name+" "+atlas.format);
    }

    static void AddLevelDigitCase(List<MenuCase> plan) {
        // Modify only the in-memory plant in the isolated R28Unlock scene.
        // Reopen the same mortar card. Never press the purchase button.
        var steps=new List<Action>{Tap("AlmanacOnclick","MainUIController"),Tap("OpenPlantHome","AlmanacUIController")};
        foreach(int level in new[]{27,24,30}) {
            int preview=level==24?27:30;
            steps.Add(()=>{
                var saved=SavedPlant(CurrentSave(),4);
                FixtureSet(saved,"order",2);
                FixtureSet(saved,"level",level);
            });
            steps.Add(OpenAlmanacPlant(4));
            for(int value=level;value<preview;value++)
                steps.Add(PathTap("/LvUp/LevelSelector/NextLevel"));
            steps.Add(ObserveMenu("digits-"+level+"-to-"+preview,()=>{
                CheckLevelDigits("levelText",level);
                CheckLevelDigits("targetLevlText",preview);
            }));
            // 054A consumes Back to cancel the preview, then closes the page.
            if(level!=preview)steps.Add(Tap("ClosePlantDetial","AlmanacUIController"));
            steps.Add(Tap("ClosePlantDetial","AlmanacUIController"));
        }
        steps.Add(PathTap("/PlantHome/Return"));
        steps.Add(Tap("ReturnMain","AlmanacUIController"));
        plan.Add(new MenuCase{Name="r28_level_digits",Steps=steps.ToArray()});
    }

    static void AddSkillDisplayCase(List<MenuCase> plan) {
        var close=Tap("ClosePlantDetial","AlmanacUIController");
        plan.Add(new MenuCase{Name="r28_skill_display",Steps=new[]{
            Tap("AlmanacOnclick","MainUIController"),Tap("OpenPlantHome","AlmanacUIController"),
            OpenAlmanacPlant(2),CheckAlmanacSkill("cherry-before-switch",2,"烬灭派生"),
            PathTap("/SkillSystem/Skill2"),CheckAlmanacSkill("cherry-locked-slot",2,"烬灭派生"),close,
            OpenAlmanacPlant(49),CheckAlmanacSkill("starfruit-after-cherry",49,""),
            PathTap("/SkillSystem/Skill1"),CheckAlmanacSkill("starfruit-locked-first",49,""),
            PathTap("/SkillSystem/Skill2"),CheckAlmanacSkill("starfruit-locked-second",49,""),
            PathTap("/SkillSystem/Skill3"),CheckAlmanacSkill("starfruit-locked-third",49,""),close,
            OpenAlmanacPlant(2),CheckAlmanacSkill("cherry-after-starfruit",2,"烬灭派生"),close,
            OpenAlmanacPlant(49),CheckAlmanacSkill("starfruit-reopened",49,""),close,
            PathTap("/PlantHome/Return"),Tap("ReturnMain","AlmanacUIController"),
        }});
    }

    static void Volume(string field,float fraction) {
        var slider=(RectTransform)Selectable(Find("OptionsMenu_UIController"),field).transform;
        var canvas=slider.GetComponentInParent<Canvas>();
        var camera=canvas==null||canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        var rect=slider.rect;
        Request(RectTransformUtility.WorldToScreenPoint(camera,slider.TransformPoint(new Vector3(
            Mathf.Lerp(rect.xMin,rect.xMax,fraction),rect.center.y,0))),"adjust "+field);
    }
    static Action SaveClick(string name,bool delete=false) => () => {
        var profiles=CurrentProfiles();
        int id=-1;
        for(int i=0;i<profiles.Count;i++)if(F(profiles[i],"playerName")==name){id=i;break;}
        if(name!=null&&id<0)throw new InvalidOperationException("Missing profile "+name);
        var row=All("SavesUIController_PlayerSave").Single(c=>Int(c,"playerSaveID")==id);
        MenuPoint(Selectable(row,delete?"delete":"button"),(delete?"delete ":"load ")+(name??"new profile slot"));
    };
    static Action CheckInactive(string type) => () => Expect("original_no_entry_"+type,Find("Window_T")==null&&
        Find("MainUIController")!=null&&SceneManager.GetActiveScene().name=="MainMenu",type+" unlocked branch returns without opening a mode in original PC");
    static Action[] ZombieFilter(string path,string field) => new Action[]{
        ()=>{filterBefore=Bool(Find("Almanac_ZombieHome"),field);MenuPoint(MenuAt(path),field);},
        ()=>Expect(field+"_toggles",Bool(Find("Almanac_ZombieHome"),field)!=filterBefore,"original zombie filter"),
        PathTap(path)
    };

    static List<MenuCase> BuildMenuPlan() {
        var plan=new List<MenuCase>();
        if(!String.IsNullOrEmpty(AlmanacFixture)) {
            AddLevelDigitCase(plan);
            AddSkillDisplayCase(plan);
            AddArmor2DisplayCase(plan);
            return plan;
        }
        plan.Add(new MenuCase{Name="plant_catalogue_and_portrait_geometry",Steps=new Action[]{
            Tap("AlmanacOnclick","MainUIController"),Tap("OpenPlantHome","AlmanacUIController"),
            ObserveMenu("all-unlocked-plant-cards",()=>{
                Expect("all_nine_seed_cards",MenuPlantIds.All(id=>AlmanacCard(id)!=null));
                VerifyCardPortraits();
                var portraits=PlantPortraits();
                Expect("all_nine_original_portrait_rectangles",MenuPlantIds.All(id=> {
                    var sprite=(Sprite)portraits[id];
                    return sprite.rect.width==450f&&sprite.rect.height==750f&&sprite.textureRectOffset.y>0f;
                }));
            }),
            ()=>MenuPoint(AlmanacCard(4).gameObject,"open potato portrait and details"),
            ObserveMenu("potatomortar-almanac",()=>Expect("potato_detail",Int(PlantDetail(),"plantID")==4)),
            Tap("ClosePlantDetial","AlmanacUIController"),PathTap("/PlantHome/Return"),Tap("ReturnMain","AlmanacUIController")
        }});
        AddPlantCase(plan,"plant_level_upgrade",0,
            PathTap("/LvUp/LevelSelector/NextLevel"),
            ObserveMenu("level-up-preview",()=>{
                ReadPurchase("targetLevel");
                var detail=PlantDetail();
                var hp=((IList)Read(detail,"plantDataUIControllers"))[0];
                var preview=Convert.ToSingle(Read(Read(detail,"targetPlantSave"),"maxHealthPoint"));
                var shown=RenderedText(hp,"levelUpPreviewText");
                Expect("level_preview_displays_target_health",preview>0&&shown==preview.ToString("0",CultureInfo.InvariantCulture),
                    "model "+preview+" UI "+shown);
            }),
            Tap("Button_LevelUp","Almanac_PlantDetail"),
            ObserveMenu("level-up-result",()=>{
                int level=Int(SavedPlant(CurrentSave(),0),"level");
                Expect("plant_level_advanced",level==menuPurchase.Target&&level>initialLevel,initialLevel+" -> "+level);
                CheckPurchase();
            }));
        AddPlantCase(plan,"plant_rank_and_skill_unlock",1,
            ()=>MenuPoint(Selectable(PlantDetail(),"button_targetOrderUp"),"preview plant rank"),
            ObserveMenu("rank-preview",()=>ReadPurchase("targetOrder")),
            Tap("Button_OrderUp","Almanac_PlantDetail"),
            ObserveMenu("rank-and-unlock-result",()=>{
                var plant=SavedPlant(CurrentSave(),1);
                int unlocked=Convert.ToInt32(Call(plant,"GetSkillNum_Unlocked"));
                Expect("plant_rank_advanced",Int(plant,"order")==menuPurchase.Target&&menuPurchase.Target==initialOrder+1&&Int(plant,"level")==1,
                    "order "+initialOrder+" -> "+Int(plant,"order")+" level "+Int(plant,"level"));
                Expect("rank_unlocks_second_skill",unlocked==initialUnlocked+1&&Bool(Read(plant,"skill2"),"unlock"),initialUnlocked+" -> "+unlocked);
                CheckPurchase();
            }),
            PathTap("/SkillSystem/Skill2"),
            ObserveMenu("unlocked-second-skill",()=>Expect("second_skill_selects",Int(Read(PlantDetail(),"skillSystem"),"skillID")==2)));
        AddPlantCase(plan,"plant_talent_description",3,
            PathTap("/TalentSystem/Talent1"),
            ObserveMenu("plant-talent",()=>{
                var talent=Read(PlantDetail(),"talentSystem");
                var expected=((string[])Read(CurrentDetailPlant(),"talents"))[0];
                Expect("talent_description_matches_first_talent",
                    !String.IsNullOrWhiteSpace(expected)&&RenderedText(talent,"talentDescription")==expected);
            }));
        AddPlantCase(plan,"plant_skill_level_upgrade",2,
            Tap("Button_TargetSkillUp","Almanac_PlantDetail"),
            ObserveMenu("skill-up-preview",()=>ReadPurchase("targetSkillLevel")),
            Tap("Button_SkillUp","Almanac_PlantDetail"),
            ObserveMenu("skill-up-result",()=>{
                int level=Int(SavedPlant(CurrentSave(),2),"skillLevel");
                Expect("skill_level_advanced",level==menuPurchase.Target&&level==initialSkill+1,initialSkill+" -> "+level);
                CheckPurchase();
            }));
        plan.Add(new MenuCase{Name="warehouse_inventory_and_item_details",Steps=new Action[]{
            Tap("WarehouseOnclick","MainUIController"),
            ObserveMenu("warehouse",()=>{
                var warehouse=Find("WarehouseUIController");
                var items=All("SuppliesItem").Where(i=>System.Object.ReferenceEquals(Read(i,"warehouse"),warehouse)).ToArray();
                Expect("warehouse_stock",items.Length==MenuSupplyIds.Length,"items="+items.Length);
                var item=items.First(i=>Int(Read(i,"supplies"),"ID")==1);
                examinedId=Int(Read(item,"supplies"),"ID");
                Expect("warehouse_item_quantity",Int(Read(item,"supplies"),"quantity")==SupplyQuantity(CurrentSave(),examinedId));
                MenuPoint(item.gameObject,"inspect stocked item "+examinedId);
            }),
            ObserveMenu("warehouse-item-detail",()=>{
                var page=Find("Warehouse_SuppliesInfoPage");
                Expect("warehouse_detail_selects_item",Int(Read(page,"supplies"),"ID")==examinedId&&
                    !String.IsNullOrWhiteSpace(RenderedText(page,"text_suppliesName")));
            }),
            Tap("ReturnMain","WarehouseUIController")
        }});
        plan.Add(new MenuCase{Name="zombie_almanac_detail_and_filters",Steps=new Action[]{
            Tap("AlmanacOnclick","MainUIController"),Tap("OpenZombieHome","AlmanacUIController"),
            ObserveMenu("zombie-almanac",()=>{
                var windows=All("Almanac_ZombieWindow");Expect("zombie_cards_populated",windows.Length>1,"visible "+windows.Length);
                var zombie=windows.First(z=>Int(z,"zombieID")==2);
                MenuPoint(Selectable(zombie,"button"),"inspect armored zombie");
            }),
            ()=>Expect("zombie_detail_selection",Int(Find("Almanac_ZombieDetailPage"),"zombieID")==2),
            Tap("CheckArmor1","Almanac_ZombieDetailPage"),
            ObserveMenu("zombie-armor-details",()=>Expect("zombie_armor_detail_active",Visible(Read(Find("Almanac_ZombieDetailPage"),"armor1InfoPart")))),
            Tap("CheckOtherInfo","Almanac_ZombieDetailPage"),
            ()=>Expect("zombie_other_detail_active",Visible(Read(Find("Almanac_ZombieDetailPage"),"otherInfoPart")))
        }.Concat(ZombieFilter("/ZombieHome/Options/MToggle","mooksCheck"))
         .Concat(ZombieFilter("/ZombieHome/Options/EToggle","eliteCheck"))
         .Concat(ZombieFilter("/ZombieHome/Options/BToggle","bossCheck"))
         .Concat(new[]{PathTap("/ZombieHome/Return"),Tap("ReturnMain","AlmanacUIController")}).ToArray()});
        plan.Add(new MenuCase{Name="device_almanac",Steps=new Action[]{
            Tap("AlmanacOnclick","MainUIController"),Tap("CheckOtherAlmanac","AlmanacUIController"),
            Tap("OpenDeviceHome","AlmanacUIController"),
            ObserveMenu("device-catalogue",()=>{
                var windows=All("Almanac_DeviceWindow");Expect("device_cards_populated",windows.Length>1,"visible "+windows.Length);
                var device=windows.OrderBy(d=>Int(d,"deviceID")).Skip(1).First();
                examinedId=Int(device,"deviceID");
                MenuPoint(Selectable(device,"button"),"inspect device "+examinedId);
            }),
            ObserveMenu("device-detail",()=>Expect("device_detail_selection",Visible(Find("Almanac_DeviceDetailPage"))&&
                Int(Find("Almanac_DeviceDetailPage"),"deviceID")==examinedId,"expected "+examinedId)),
            PathTap("/DeviceHome/Canvas/Return"),Tap("ReturnMain","AlmanacUIController")
        }});
        plan.Add(new MenuCase{Name="settings_and_control_help",Steps=new Action[]{
            Tap("UnfoldOptionsMenu","MainUIController"),
            ObserveMenu("unlocked-settings",()=>{
                originalAutoSlow=Bool(Lawn(),"autoTimeSlow");
                originalFullscreen=Bool(Lawn(),"fullscreen");
                originalMusic=Convert.ToSingle(Read(Lawn(),"BGMVolume"));
                originalEffects=Convert.ToSingle(Read(Lawn(),"audioVolume"));
            }),
            PathTap("/Toggles/G/Toggle"),
            ()=>Expect("auto_time_slow_toggle",Bool(Lawn(),"autoTimeSlow")!=originalAutoSlow),
            PathTap("/Toggles/G/Toggle"),
            ()=>Volume("slider_BGMLoudness",.75f),
            ()=>Expect("music_slider",Mathf.Abs(Convert.ToSingle(Read(Lawn(),"BGMVolume"))-originalMusic)>.05f),
            ()=>Volume("Slider_audioLoudness",.67f),
            ()=>Expect("effects_slider",Mathf.Abs(Convert.ToSingle(Read(Lawn(),"audioVolume"))-originalEffects)>.05f),
            ()=>{if(originalFullscreen)MenuPoint(MenuAt("/Toggles/F/Toggle"),"switch to windowed resolution settings");},
            ()=>{
                Expect("fullscreen_setting_toggled",!Bool(Lawn(),"fullscreen"));
                var dropdown=Read(Find("OptionsMenu_UIController"),"DD_Resolution");
                originalResolution=Int(Lawn(),"resolutionScale");
                int count=((IList)Property(dropdown,"options")).Count;
                selectedResolution=originalResolution==count-1?count-2:count-1;
                MenuPoint(GameObjectOf(dropdown),"open original resolution dropdown");
            },
            ()=>{
                var item=Resources.FindObjectsOfTypeAll<RectTransform>().FirstOrDefault(t=>t!=null&&
                    t.gameObject.activeInHierarchy&&t.gameObject.scene.IsValid()&&t.name.StartsWith("Item "+selectedResolution+":",StringComparison.Ordinal));
                MenuPoint(item==null?null:item.gameObject,"select original resolution "+selectedResolution);
            },
            ()=>Expect("windowed_resolution_selection",Int(Lawn(),"resolutionScale")==selectedResolution,
                originalResolution+" -> "+Int(Lawn(),"resolutionScale")),
            ()=>{if(originalFullscreen)MenuPoint(MenuAt("/Toggles/F/Toggle"),"restore fullscreen");},
            PathTap("/OptionPart/Help"),
            ObserveMenu("settings-control-help",()=>Expect("settings_help_visible",Visible(Read(Find("OptionsMenu_UIController"),"helpPart")))),
            PathTap("/OptionsMenu/HelpPart/Return"),Tap("FoldOptionsMenu","MainUIController")
        }});
        plan.Add(new MenuCase{Name="help_and_credits",Steps=new Action[]{
            PathTap("/Grave/Help"),
            ObserveMenu("main-help",()=>Expect("main_help_visible",MenuAt("/Help/HelpPart")!=null)),
            Tap("CheckProducers","MainUIController"),
            ObserveMenu("main-credits",()=>Expect("credits_visible",MenuAt("/Help/ProducersPart")!=null)),
            PathTap("/ProducersPart/Return"),PathTap("/Help/HelpPart/Return")
        }});
        plan.Add(new MenuCase{Name="adventure_and_difficulty_previews",Steps=new Action[]{
            Tap("AdventureButtonOnClick","MainUIController"),
            ObserveMenu("adventure-menu",()=>Expect("adventure_panel_visible",Visible(Find("AdventureScreen")))),
            Tap("AdventureHardButtonOnClick","AdventureScreen"),
            ObserveMenu("hard-levels",()=>{
                var levels=All("LevelItem_HA");
                Expect("hard_level_list",levels.Length>=4,"visible "+levels.Length);
                MenuPoint(Selectable(levels.OrderBy(l=>Int(l,"level")).First(),"button"),"open difficulty modifiers");
            }),
            ObserveMenu("hard-modifiers",()=>Expect("hard_modifier_preview",Visible(Find("EntrySelecter")))),
            Tap("CancleEntrySelect","AdventureHardScreen"),PathTap("/Adventure_hard/Background/Return"),
            Tap("RescueButtonOnClick","AdventureScreen"),
            ObserveMenu("rescue-levels",()=>Expect("rescue_level_list",Visible(Find("RescueScreen"))&&All("LevelItem").Length>0)),
            Tap("ReturnAdventureScreen","AdventureScreen"),Tap("ReturnMainMenu","AdventureScreen")
        }});
        plan.Add(new MenuCase{Name="original_placeholder_modes",Steps=new Action[]{
            Tap("PuzzleButtonOnClick","MainUIController"),CheckInactive("puzzle"),
            Tap("SurvivalButtonOnClick","MainUIController"),CheckInactive("survival"),
            Tap("TrainingGroundButtonOnClick","MainUIController"),CheckInactive("training")
        }});
        plan.Add(new MenuCase{Name="mini_game_browser",Steps=new Action[]{
            Tap("MiniGameButtonOnClick","MainUIController"),
            ObserveMenu("mini-game-menu",()=>Expect("mini_game_board_list",Visible(Find("ChallengeScreen"))&&
                (GameObjectOf(Read(Find("ChallengeScreen"),"ViewContent"))?.transform.childCount??0)>0)),
            // The PC asset has no Return binding on this browser. Its screen
            // has been observed; reset only to start the independent save test.
            ()=>SceneManager.LoadScene("MainMenu")
        }});
        plan.Add(new MenuCase{Name="save_manager_rename",Steps=new Action[]{
            Tap("UnfoldManagerPage","SavesUIController"),Tap("RenamePlayer","SavesUIController"),
            PathTap("/InputField (TMP)"),TextEntry(RenamedFixture),Tap("Yes","Window_I"),
            ObserveMenu("save-rename",()=>{
                Expect("profile_renamed",F(CurrentSave(),"playerName")==RenamedFixture&&NamedProfile(DiskProfiles(),RenamedFixture)!=null);
                expectedName=RenamedFixture;
            }),
            Tap("FoldManagerPage","SavesUIController")
        }});
        plan.Add(new MenuCase{Name="save_manager_backup",Steps=new Action[]{
            Tap("UnfoldManagerPage","SavesUIController"),Tap("BackupPlayerSave","SavesUIController"),Tap("Yes","Window_Q"),
            ObserveMenu("save-backup",()=>{
                var disk=DiskProfiles();
                var copy=disk.Cast<object>().FirstOrDefault(p=>F(p,"playerName").StartsWith(expectedName+"-",StringComparison.Ordinal));
                Expect("backup_written",copy!=null&&Int(copy,"coins")==Int(CurrentSave(),"coins")&&
                    Int(SavedPlant(copy,0),"level")==Int(SavedPlant(CurrentSave(),0),"level"));
            }),
            Tap("FoldManagerPage","SavesUIController")
        }});
        plan.Add(new MenuCase{Name="save_manager_create_switch_delete",Steps=new Action[]{
            Tap("UnfoldManagerPage","SavesUIController"),SaveClick(null),PathTap("/InputField (TMP)"),TextEntry(NewFixture),Tap("Yes","Window_I"),
            ObserveMenu("save-created",()=>Expect("new_profile_created",F(CurrentSave(),"playerName")==NewFixture&&NamedProfile(DiskProfiles(),NewFixture)!=null)),
            Tap("UnfoldManagerPage","SavesUIController"),()=>SaveClick(expectedName)(),
            ()=>Expect("profile_switched",F(CurrentSave(),"playerName")==expectedName&&Int(CurrentSave(),"adventureLevel")==41),
            Tap("UnfoldManagerPage","SavesUIController"),SaveClick(NewFixture,true),Tap("No","Window_Q"),
            ()=>Expect("delete_cancel_keeps_profile",NamedProfile(CurrentProfiles(),NewFixture)!=null),
            SaveClick(NewFixture,true),Tap("Yes","Window_Q"),
            ObserveMenu("save-deleted",()=>Expect("test_profile_deleted",NamedProfile(DiskProfiles(),NewFixture)==null&&
                NamedProfile(DiskProfiles(),expectedName)!=null)),
            Tap("FoldManagerPage","SavesUIController")
        }});
        plan.Add(new MenuCase{Name="exit_button_saves_profile",Steps=new Action[]{
            Tap("UnfoldOptionsMenu","MainUIController"),
            ()=>originalAutoSlow=Bool(Lawn(),"autoTimeSlow"),
            PathTap("/Toggles/G/Toggle"),Tap("FoldOptionsMenu","MainUIController"),
            ()=> {
                Expect("exit_test_changed_setting",Bool(Lawn(),"autoTimeSlow")!=originalAutoSlow&&
                    Bool(NamedProfile(DiskProfiles(),expectedName),"autoTimeSlow")==originalAutoSlow);
                saveTimeBeforeQuit=File.GetLastWriteTimeUtc(MenuSavePath()).Ticks;
                MenuPoint(Callback("QuitGame","MainUIController"),"exit and save");
            },
            ()=> {
                var stored=NamedProfile(DiskProfiles(),expectedName);
                Expect("exit_writes_changed_setting",File.GetLastWriteTimeUtc(MenuSavePath()).Ticks>saveTimeBeforeQuit&&
                    Bool(stored,"autoTimeSlow")==!originalAutoSlow);
                File.Copy(MenuSavePath(),Path.Combine(Folder,"MENU-FINAL-SAVE.json"));
            }
        }});
        return plan;
    }

    static void VerifyPotatoStats(object profile,string check) {
        var plant=SavedPlant(profile,4);
        Expect(check,Int(plant,"order")==2&&Int(plant,"level")==10&&
            Convert.ToSingle(Read(plant,"maxHealthPoint"))==405&&Convert.ToSingle(Read(plant,"healthPoint"))==405&&
            Convert.ToSingle(Read(plant,"attackPoint"))==311&&Convert.ToSingle(Read(plant,"defensePoint"))==62,
            "HP "+F(plant,"maxHealthPoint")+", attack "+F(plant,"attackPoint")+", defense "+F(plant,"defensePoint"));
    }

    static void RunPlantStats() {
        report.scope="REAL_UNITY_PLANT_STATS_AND_ORIGINAL_PROFILE_STARTUP";
        var profiles=CurrentProfiles();
        if(Route=="desktop_menu_reload") {
            var active=CurrentSave();
            Expect("stats_save_selected",F(active,"playerName")==FixtureName);
            var stale=SavedPlant(NamedProfile(DiskProfiles(),FixtureName),4);
            Expect("old_save_really_had_stale_values",Int(stale,"maxHealthPoint")==315&&
                Int(stale,"attackPoint")==223&&Int(stale,"defensePoint")==52);
            VerifyPotatoStats(active,"active_old_profile_recalculated");
            VerifyPotatoStats(NamedProfile(profiles,"R28StatsBackup"),"inactive_old_profile_recalculated");
            report.player_name=F(active,"playerName");
            report.saved_progress_reloaded=true;
        } else {
            VerifyPotatoStats(CurrentSave(),"new_plant_uses_original_rank_offset");
        }

        Call(Find("MainUIController"),"AlmanacOnclick");
        Call(Find("AlmanacUIController"),"OpenPlantHome");
        Call(AlmanacCard(4),"ChooseThis");
        var detail=PlantDetail();
        var panels=(IList)Read(detail,"plantDataUIControllers");
        Expect("potato_almanac_view_shows_pc_values",Visible(detail)&&Int(detail,"plantID")==4&&
            RenderedText(panels[0],"textMeshProUGUI").EndsWith("405",StringComparison.Ordinal)&&
            RenderedText(panels[1],"textMeshProUGUI").EndsWith("311",StringComparison.Ordinal)&&
            RenderedText(panels[3],"textMeshProUGUI").EndsWith("62",StringComparison.Ordinal));
        Screenshot("potatomortar-original-rank-stats");

        if(Route=="desktop_menu") {
            // Materialize what an old recovery build wrote. The second
            // editor process must refresh both profiles during normal startup.
            var bundle=JsonUtility.FromJson(File.ReadAllText(MenuSavePath()),TypeNamed("SaveList"));
            var saved=MenuProfiles(bundle);
            var backup=JsonUtility.FromJson(JsonUtility.ToJson(saved[0]),TypeNamed("Save"));
            FixtureSet(backup,"playerName","R28StatsBackup");
            saved.Add(backup);
            foreach(var profile in saved) {
                var plant=SavedPlant(profile,4);
                FixtureSet(plant,"maxHealthPoint",315f);
                FixtureSet(plant,"healthPoint",315f);
                FixtureSet(plant,"attackPoint",223f);
                FixtureSet(plant,"defensePoint",52f);
            }
            File.WriteAllText(MenuSavePath(),JsonUtility.ToJson(bundle,true));
            File.Copy(MenuSavePath(),Path.Combine(Folder,"MENU-FINAL-SAVE.json"));
        }
        Finish(report.runtime_errors.Count==0,Route=="desktop_menu"?"PLANT_STATS_NEW_PROFILE":"PLANT_STATS_EXISTING_PROFILES");
    }

    static void TickMenu() {
        try {
            if(InputPending()||EditorApplication.timeSinceStartup<nextMenuAt||
                DateTime.UtcNow.Ticks<Int64.Parse(SessionState.GetString(Next,"0")))return;
            if(menuResetFrame>=0) {
                if(Time.frameCount<=menuResetFrame)return;
                menuResetFrame=-1;
                SceneManager.LoadScene("MainMenu");
                nextMenuAt=EditorApplication.timeSinceStartup+5;
                return;
            }
            if(PlantStatsOnly) {
                if(Route=="desktop_menu")CreateMenuFixture();
                RunPlantStats();
                return;
            }
            if(Route=="desktop_menu_reload") {
                var save=CurrentSave();
                Expect("fresh_process_profile_loaded",F(save,"playerName")==Environment.GetEnvironmentVariable("GODSPVZ_MENU_EXPECTED_NAME"));
                var disk=NamedProfile(DiskProfiles(),F(save,"playerName"));
                Expect("fresh_process_purchases_loaded",Int(save,"coins")==Int(disk,"coins")&&MenuPlantIds.All(id=>{
                    var live=SavedPlant(save,id);var stored=SavedPlant(disk,id);
                    return Int(live,"level")==Int(stored,"level")&&Int(live,"order")==Int(stored,"order")&&
                        Int(live,"skillLevel")==Int(stored,"skillLevel")&&Bool(Read(live,"skill2"),"unlock")==Bool(Read(stored,"skill2"),"unlock");
                }),"Original disk profile compared with normal startup");
                report.player_name=F(save,"playerName");report.saved_progress_reloaded=true;
                Screenshot("unlocked-profile-reloaded");
                Finish(report.runtime_errors.Count==0,"MENU_PROFILE_RELOAD_COMPLETE");return;
            }
            if(menuPlan==null) {
                if(String.IsNullOrEmpty(AlmanacFixture)) {
                    CreateMenuFixture();
                } else {
                    Expect("exact_almanac_fixture_loaded",F(CurrentSave(),"playerName")=="R28Unlock"&&
                        Int(CurrentSave(),"adventureLevel")==41);
                }
                menuPlan=BuildMenuPlan();
                var selected=(Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES")??"")
                    .Split(new[]{','},StringSplitOptions.RemoveEmptyEntries).Select(s=>s.Trim()).ToArray();
                if(selected.Length>0) {
                    if(selected.Any(s=>menuPlan.All(c=>c.Name!=s)))throw new InvalidOperationException("Unknown menu case");
                    menuPlan=menuPlan.Where(c=>selected.Contains(c.Name)).ToList();
                }
                // Play-mode domain reload can recreate the floating Game View.
                // Let its layout settle before translating X11 coordinates.
                View();
                menuCalibrationFrame=Time.frameCount+26;
                Save();return;
            }
            if(!report.os_input_calibrated) {
                if(Time.frameCount<menuCalibrationFrame)return;
                if(report.calibration_attempts++>=3)throw new InvalidOperationException("Menu XTest calibration failed");
                Request(new Vector2(Screen.width/2f,Screen.height/2f),"calibrate menu XTest input",click:false);
                return;
            }
            if(Find("Board")!=null)throw new InvalidOperationException("Unexpected combat entry in menu-only run");
            if(menuIndex==menuPlan.Count) {
                report.player_name=F(CurrentSave(),"playerName");
                bool pass=report.menu_results.All(r=>r.status=="PASS")&&report.checks.All(c=>c.pass)&&report.runtime_errors.Count==0;
                Finish(pass,pass?"DESKTOP_UNLOCKED_MENU_PASS":"DESKTOP_UNLOCKED_MENU_ISSUES_RETAINED");return;
            }
            var test=menuPlan[menuIndex];
            if(menuResult==null) {
                menuResult=new MenuResult{feature=test.Name,status="RUNNING",first_frame=Time.frameCount};
                menuErrorsBefore=report.runtime_errors.Sum(e=>e.count);
                report.menu_results.Add(menuResult);
            }
            if(menuStep==test.Steps.Length) {
                Expect("case_no_runtime_errors",report.runtime_errors.Sum(e=>e.count)==menuErrorsBefore,test.Name);
                menuResult.status="PASS";
                EndMenuCase();
                return;
            }
            menuResult.last_step=test.Name+" "+(menuStep+1)+"/"+test.Steps.Length;
            test.Steps[menuStep]();
            menuResult.steps_completed=++menuStep;
            menuScrolls=0;
            menuMoves=0;
            nextMenuAt=EditorApplication.timeSinceStartup+1.4;
            Save();
        }catch(MenuRetry) {
            nextMenuAt=EditorApplication.timeSinceStartup+.6;
        }catch(Exception ex) {
            while(ex is TargetInvocationException&&ex.InnerException!=null)ex=ex.InnerException;
            if(menuResult==null) {
                Log("Menu fixture/driver error: "+ex.Message,ex.ToString(),LogType.Error);
                Finish(false,"MENU_FIXTURE_OR_RELOAD_FAILED");return;
            }
            menuResult.status="ISSUE";
            menuResult.detail=ex.ToString();
            Screenshot("menu-issue-"+menuResult.feature);
            EndMenuCase();
            menuResetFrame=Time.frameCount;
        }
    }
    static void EndMenuCase() {
        menuResult.last_frame=Time.frameCount;
        menuResult=null;
        menuIndex++;menuStep=0;menuScrolls=0;menuMoves=0;
        nextMenuAt=EditorApplication.timeSinceStartup+1.2;
        Save();
    }
}
