// Editor-only. This file is staged only by the recorded Unity job.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

public static partial class GodsPVZGameplayAuditR28
{
    static IEnumerator<double> paritySteps;
    static double parityDue, parityStarted;
    static int parityFrame = -1;
    static readonly Dictionary<int,string> parityLife = new Dictionary<int,string>();
    static readonly HashSet<int> parityShots = new HashSet<int>();
    static readonly HashSet<int> parityKinds = new HashSet<int>();
    static int parityLevel;
    static void ParityMark(string what, string detail) {
        Event(what,0,0,0,detail);
        Screenshot(what);
        Save();
    }
    static string ParityGrid(object o) => F(o,"gridX")+","+F(o,"gridY");
    static string ParityPos(object o) => F(o,"fX")+","+F(o,"fY")+","+F(o,"fZ");
    static void ParitySample() {
        foreach(var z in All("Zombie")) {
            int id=Instance(z);
            var state=F(z,"healthPoint")+"/"+F(z,"armor1Point")+"/"+F(z,"armor2Point");
            if(!parityLife.TryGetValue(id,out var old)||old!=state)
                Event(old==null?"ZOMBIE_INITIAL":"ZOMBIE_DELTA",id,0,0,"type="+F(z,"ID")+" pos="+ParityPos(z)+" hp/a1/a2 "+old+" -> "+state);
            parityLife[id]=state;
        }
        foreach(var p in All("Projectile")) {
            int type=Int(p,"ID");
            if(type!=24&&type!=25)continue;
            int id=Instance(p);
            parityKinds.Add(type);
            bool fresh=parityShots.Add(id);
            Event(fresh?"BOLT_START":"BOLT",id,Instance(Read(p,"origin_Plant")),0,
                "type="+type+" pos="+ParityPos(p)+" hit="+F(p,"hitNum")+" dmg="+F(Read(p,"damage"),"damagePoint"));
        }
        if(Time.frameCount%4!=0)return;
        foreach(var d in All("Device")) {
            int id=Instance(d);
            var state=F(d,"icePoint")+"/"+F(d,"healthPoint")+"/"+F(d,"broken")+"/"+F(d,"isOnField");
            if(!parityLife.TryGetValue(id,out var old)||old!=state)
                Event(old==null?"DEVICE_INITIAL":"DEVICE_DELTA",id,0,0,"type="+F(d,"ID")+" xy="+ParityGrid(d)+" ice/hp/broken/on "+old+" -> "+state);
            parityLife[id]=state;
        }
    }
    static partial void TickRecordedParity() {
        try {
            if(DateTime.UtcNow.Ticks<Int64.Parse(SessionState.GetString(Next,"0"))||parityFrame==Time.frameCount)return;
            parityFrame=Time.frameCount;
            double now=EditorApplication.timeSinceStartup;
            if(paritySteps==null) {
                parityStarted=now;
                parityLevel=Environment.GetEnvironmentVariable("GODSPVZ_PARITY_SCENE")=="R2"?2:1;
                report.level=parityLevel;
                report.level_name="Rescue "+parityLevel;
                report.scope="UNITY_EDITOR_R28_RESCUE_FIXTURE_SYNTHETIC_TOUCH_NO_DEVICE";
                report.entry_route="Copied R28Unlock, rescue menu callbacks, real bank/drag routines, controlled sun and charge";
                report.limits.Add("No physical touch, unlock or fair-play result. Bolt/HP timestamps alone do not establish causality.");
                paritySteps=ParityRun().GetEnumerator();
            }
            if(now-parityStarted>170)throw new TimeoutException("Parity scene exceeded 170s");
            if(report.board_started)ParitySample();
            if(InputPending()||now<parityDue)return;
            if(paritySteps.MoveNext())parityDue=now+paritySteps.Current;
            else {
                bool ok=report.runtime_errors.Count==0&&report.checks.All(c=>c.pass);
                Finish(ok,ok?"PARITY_CHECKS_COLLECTED":"PARITY_ISSUES_RETAINED");
            }
        } catch(Exception e) {
            Log("Recorded scene stopped "+e.GetBaseException().Message,e.ToString(),LogType.Error);
            Finish(false,"RECORDED_ROUTE_INCOMPLETE");
        }
    }
    static string ParityTeam(MonoBehaviour prep) {
        var cards=((IEnumerable)Read(prep,"card_ChooseList")).Cast<object>().ToArray();
        var prop=Read(prep,"propChooseSystem");
        int visible=((IEnumerable)Read(prop,"prop_s")).Cast<object>().Count(s=>((GameObject)Read(s,"gameObject")).activeSelf);
        return "team="+F(prep,"teamID")+" cards="+String.Join(",",cards.Select(c=>F(c,"plantID")))+
            " slots="+visible+"/"+F(CurrentSave(),"lenthOfPropBank")+" props="+All("Prop_Choose").Length;
    }
    static Vector2 ParityCell(Component board,int x,int y) {
        var world=(Vector3)Call(Read(board,"boardConfig"),"GetGridCenterPosition",x,y);
        ScreenPoint(world,out var pt);
        return pt;
    }
    static object ParityTouch(Component driver,string method,Vector2 point,TouchPhase phase) {
        var touch=new Touch{fingerId=41,phase=phase,position=point,rawPosition=point};
        return driver.GetType().GetMethod(method,BF).Invoke(driver,new object[]{touch});
    }
    static MonoBehaviour ParityCard(int id,bool device=false) =>
        All("Card").FirstOrDefault(c=>Bool(c,"isOnBank")&&Int(c,device?"cardDeviceType":"cardPlantType")==id);
    static MonoBehaviour ParityPlant(int id) =>
        All("Plant").FirstOrDefault(p=>Int(p,"ID")==id&&Bool(p,"isOnField"));
    static Component touchFrame;
    static IEnumerable<double> ParityDrag(Component board,Component driver,int id,int x,int y,bool device,bool cancel,bool blocked=false) {
        var card=ParityCard(id,device);
        string key=(device?"device":"plant")+id+(cancel?"_cancel":blocked?"_blocked":"_drop");
        string why="card absent";
        Vector2 point=default;
        bool ready=card!=null&&BankPoint(card,out point,out why);
        Event("CARD",Instance(card),0,0,key+" "+F(card,"cardState")+" "+point+" "+why);
        if(!ready||!(bool)ParityTouch(driver,"TryBegin",point,TouchPhase.Began)){
            CheckNow(key+"_begin",false,why+" "+F(card,"cardState"));yield break;
        }
        var mm=Read(board,"mouseManager");
        Vector2 end=ParityCell(board,x,y);
        bool shown=false,aligned=false;
        int samples=0;
        string actual="";
        for(int i=1;i<=10;i++){
            float progress=i/10f;
            FixtureSet(touchFrame,"Sample",(Action)(()=>{
                // The snowy board pans while the detail page closes. Keep
                // targeting the live object rather than its old screen pixel.
                end=ParityCell(board,x,y);
                var pt=Vector2.Lerp(point,end,progress);
                ParityTouch(driver,"Continue",pt,TouchPhase.Moved);
                var preview=Read(mm,device?"devicePrefabPreview":"plantPrefabPreview") as Component;
                shown=preview!=null&&preview.gameObject.activeSelf;
                aligned=Int(mm,"GridX")==x&&Int(mm,"GridY")==y;
                actual=F(mm,"GridX")+","+F(mm,"GridY");
                samples++;
            }));
            yield return .06;
        }
        yield return .45;
        ParityMark(key+"_preview","requested "+x+","+y+" actual "+actual+" visible="+shown+" samples="+samples+" end="+end);
        yield return .5;
        FixtureSet(touchFrame,"Sample",null);
        var release=ParityCell(board,x,y);
        ParityTouch(driver,"Continue",release,cancel?TouchPhase.Canceled:TouchPhase.Ended);
        yield return .6;
        bool placed=device?All("Device").Any(d=>Int(d,"ID")==id&&ParityGrid(d)==x+","+y):Int(ParityPlant(id),"GridX")==x&&Int(ParityPlant(id),"GridY")==y;
        bool clear=!Live(Read(mm,"cardOfBankOnHand"));
        CheckNow(key,aligned&&clear&&(blocked?!shown&&!placed:shown&&placed!=cancel),"shown="+shown+" cell="+aligned+" placed="+placed+" clear="+clear);
        ParityMark(key+"_after","placed="+placed+" clear="+clear+" release="+release+
            " actual devices="+String.Join(" ",All("Device").Where(d=>Int(d,"ID")==id).Select(d=>ParityGrid(d))));
    }
    static IEnumerable<double> ParityRun() {
        var save=CurrentSave();
        var main=Find("MainUIController");
        View();
        report.original_config_sha256=Sha(Path.Combine(Application.streamingAssetsPath,"jsons/BoardData/Config/Rescue",parityLevel+".json"));
        ParityMark("menu","save="+F(save,"playerName")+" level="+F(save,"adventureLevel"));
        yield return 1;
        Call(main,"AdventureButtonOnClick");
        yield return .7;
        Call(Find("AdventureScreen"),"RescueButtonOnClick");
        yield return .7;
        Call(All("LevelItem").Single(c=>Int(c,"level")==parityLevel),"Click");
        for(int n=0;n<80&&Find("PrepareUIController")==null;n++)yield return .25;
        yield return 1.3;
        var prep=Find("PrepareUIController");
        ParityMark("prepare_entry",ParityTeam(prep));
        var prop=Read(prep,"propChooseSystem");
        int expected=Int(save,"lenthOfPropBank");
        int count=((IEnumerable)Read(prop,"prop_s")).Cast<object>().Count(s=>((GameObject)Read(s,"gameObject")).activeSelf);
        CheckNow("prop_slots",count==expected,"active="+count+" expected="+expected);
        Call(prop,"Unfold_PropList",0);
        yield return .7;
        var choices=All("Prop_Choose");
        ParityMark("prop_choices","ids="+String.Join(",",choices.Select(c=>F(c,"ID"))));
        yield return 1;
        if(choices.Length>0)Call(choices[0],"Click");else Call(prop,"Cancle");
        yield return .8;
        var slot=((IList)Read(prop,"prop_s"))[0];
        CheckNow("prop_selected",choices.Length>0&&Instance(Read(slot,"propChoose"))==Instance(choices[0]),F(Read(slot,"propSave"),"ID"));
        Call(prep,"SeedChoose");
        yield return 1;
        var chooser=Find("SeedChooserScreen");
        foreach(int id in new[]{7,0,2,4}) {
            var card=All("Card_Choose").FirstOrDefault(c=>Int(c,"plantID")==id&&Read(c,"seedChooserScreen")!=null);
            if(card!=null&&!Bool(card,"isChosen"))Call(card,"ChooseThis");
            yield return .25;
        }
        ParityMark("confirm_label","chosen "+String.Join(",",All("Card_Choose").Where(c=>Bool(c,"isChosen")).Select(c=>F(c,"plantID"))));
        yield return .9;
        Call(chooser,"Determine");
        yield return .8;
        ParityMark("prepare_selected",ParityTeam(prep));
        Call(prep,"SelectTeam",2);
        yield return .8;
        ParityMark("second_team",ParityTeam(prep));
        Call(prep,"SelectTeam",1);
        yield return .8;
        ParityMark("restore_team",ParityTeam(prep)+" prop="+F(Read(slot,"propSave"),"ID"));
        CheckNow("team_restore",Int(prep,"teamID")==1&&((IEnumerable)Read(prep,"card_ChooseList")).Cast<object>().Any(c=>Int(c,"plantID")==7),ParityTeam(prep));
        Call(prep,"GameStart");
        yield return 1.5;
        MonoBehaviour board;
        do {
            board=Find("Board");
            var dialogue=Read(board,"dialogueManager");
            if(Bool(dialogue,"isRunning")){Call(dialogue,"NextDialogue");report.dialogue_clicks++;}
            yield return .55;
        } while(board==null||!Bool(board,"gameStart")||Bool(board,"gamePause")||Bool(board,"cardBankHidden"));
        report.board_started=true;
        var sun=Read(board,"sunManager");
        Event("CONTROLLED_SUN",0,0,0,F(sun,"sunPoint")+" -> 3800 for placement isolation");
        FixtureSet(sun,"sunPoint",3800);
        var host=new GameObject("Editor synthetic touch source");
        touchFrame=host.AddComponent(TypeNamed("GodsPVZTouchFrameR28"));
        var drag=(MonoBehaviour)host.AddComponent(TypeNamed("GodsPVZR28PlantDrag"));
        drag.enabled=false;
        yield return 1.8;
        for(int wait=0;wait<24&&Int(ParityCard(7),"cardState")!=2;wait++)yield return .3;
        ObserveBank();
        ParityMark("start_bank",String.Join(",",All("Card").Select(c=>F(c,"cardPlantType")+"/"+F(c,"cardDeviceType"))));
        int row=parityLevel==2?3:5;
        foreach(double wait in ParityDrag(board,drag,7,2,row,false,true))yield return wait;
        foreach(double wait in ParityDrag(board,drag,7,2,row,false,false))yield return wait;
        var heavy=ParityPlant(7);
        if(heavy==null&&ParityCard(7)!=null) {
            // Keep the failed drag observation. Probe combat independently
            // using the game's two-click route if the gesture failed.
            var mm=(Component)Read(board,"mouseManager");
            report.selected_plant_id=7;
            if(Live(Read(mm,"cardOfBankOnHand")))Call(mm,"DropDownAll");
            Call(ParityCard(7),"CardOnClick");
            yield return .35;
            if(CompletePlantHand(mm))Request(PlantingPoint(),"secondary two-click combat setup");
            yield return .8;
            heavy=ParityPlant(7);
            ParityMark("bank_click_fallback","plant="+Instance(heavy));
        }
        if(heavy!=null) {
            yield return 6;
            Call(board,"Unfold_DetailPage",heavy,true);
            yield return .85;
            ParityMark("heavy_normal","bolts="+parityShots.Count);
            // Stay outside the left panel, the plant's ring and right-side
            // controls. Wait for the floating GameView position to settle.
            Vector2 empty=new Vector2(Screen.width*.55f,Screen.height*.45f);
            for(int tries=0;tries<8&&Vector2.Distance(Input.mousePosition,empty)>3;tries++) {
                Request(empty,"align empty point",click:false);
                yield return .3;
            }
            Request(empty,"click empty tile to dismiss detail",keepCursor:true);
            yield return .7;
            CheckNow("empty_click_dismisses_detail",!Bool(board,"onDetailPage"),F(board,"onDetailPage"));
            if(!Bool(board,"onDetailPage"))Call(board,"Unfold_DetailPage",heavy,true);
            yield return .8;
            var skill=Read(heavy,"skill");
            if(Int(skill,"chargedLayer")==0) {
                float elapsed=Number(skill,"maxChargeTicking")-Number(skill,"chargeTicking")+.1f;
                Event("CONTROLLED_CHARGE",Instance(heavy),0,0,"elapsed="+elapsed);
                Call(heavy,"SkillTryCharging",elapsed);
            }
            yield return .7;
            Call(Find("Plant_DetaiPage"),"Trigger_PlantSkill");
            yield return .9;
            ParityMark("heavy_skill","ongoing="+F(heavy,"skillOngoing")+" uses="+F(heavy,"numOfSkillBeenUsed"));
            if(Bool(board,"onDetailPage"))Call(board,"Fold_DetailPage",true,true);
        }
        if(parityLevel==2) {
            yield return 2;
            var ice=All("Device").Where(d=>Number(d,"icePoint")>0&&Int(d,"gridX")>=4&&Int(d,"gridX")<=9&&Int(d,"gridY")>1&&Int(d,"gridY")<=7)
                .Where(d=>!Live(Read(Call(board,"GetGrid",Int(d,"gridX")-1,Int(d,"gridY")),"device_common")))
                .OrderBy(d=>Int(d,"gridY")==row).ThenBy(d=>Int(d,"gridX")).FirstOrDefault();
            if(ice!=null&&ParityCard(9,true)!=null) {
                int x=Int(ice,"gridX"),y=Int(ice,"gridY");
                var cell=Call(board,"GetGrid",x,y);
                var fireCard=ParityCard(9,true);
                int stock=Int(Read(fireCard,"deviceData"),"number");
                Event("ICE_BEFORE",Instance(ice),0,0,ParityGrid(ice)+" ice="+F(ice,"icePoint")+" type="+F(ice,"ID")+" common="+Instance(Read(cell,"device_common"))+" bottom="+Instance(Read(cell,"device_bottom")));
                foreach(double wait in ParityDrag(board,drag,9,x,y,true,false,true))yield return wait;
                CheckNow("blocked_drop_preserves_ice_and_card",Instance(Read(cell,"device_common"))==Instance(ice)&&
                    Int(fireCard,"cardState")==2&&Int(Read(fireCard,"deviceData"),"number")==stock,
                    "slot="+Instance(Read(cell,"device_common"))+" state="+F(fireCard,"cardState")+" stock="+stock);
                float initialIce=Number(ice,"icePoint");
                foreach(double wait in ParityDrag(board,drag,9,x-1,y,true,false))yield return wait;
                yield return 4;
                ParityMark("ice_after","ice="+F(ice,"icePoint")+" common="+Instance(Read(cell,"device_common"))+" bottom="+Instance(Read(cell,"device_bottom")));
                CheckNow("fire_reduces_ice",Number(ice,"icePoint")<initialIce,"before="+initialIce+" after="+F(ice,"icePoint"));
                for(int hit=1;hit<=2&&ice!=null&&Bool(ice,"isOnField");hit++) {
                    HitRescueDevice(ice);
                    yield return 1.8;
                    ParityMark("controlled_ice_hit_"+hit,"ice="+F(ice,"icePoint")+" health="+F(ice,"healthPoint")+" broken="+F(ice,"broken")+" field="+F(ice,"isOnField")+" common="+Instance(Read(cell,"device_common")));
                }
                yield return 2;
                CheckNow("broken_device_releases_its_grid",!Live(ice)||Instance(Read(cell,"device_common"))!=Instance(ice),
                    "common="+Instance(Read(cell,"device_common"))+" old="+Instance(ice));
                ParityMark("post_break","common="+Instance(Read(cell,"device_common"))+" bottom="+Instance(Read(cell,"device_bottom")));
            } else CheckNow("campfire_and_ice_present",false,"ice="+Instance(ice)+" card="+Instance(ParityCard(9,true)));
        }
        yield return 8;
        CheckNow("normal_bolt_observed",parityKinds.Contains(24),"ID 24");
        CheckNow("skill_bolt_observed",parityKinds.Contains(25),"ID 25");
        ParityMark("battle_end_sample","bolts="+parityShots.Count);
        yield return .7;
    }
}
