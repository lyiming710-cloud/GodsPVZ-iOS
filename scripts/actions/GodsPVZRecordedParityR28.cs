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
    static bool ExtraControls => Environment.GetEnvironmentVariable("GODSPVZ_PARITY_SCENE")=="controls";
    static bool Garden => Environment.GetEnvironmentVariable("GODSPVZ_PARITY_SCENE")=="garden";
    static MonoBehaviour plantedCherry;
    static GameObject cherryHud;
    static bool cherryOwned;
    static int cherryX,cherryY;
    static void ParityMark(string what, string detail) {
        Event(what,0,0,0,detail);
        Screenshot(what);
        Save();
    }
    static string ParityGrid(object o) => F(o,"gridX")+","+F(o,"gridY");
    static string ParityPos(object o) => F(o,"fX")+","+F(o,"fY")+","+F(o,"fZ");
    static void ParitySample() {
        if(Viking)SampleViking();
        if(ExtraControls&&!cherryOwned) {
            var live=ParityPlant(2);
            var hp=Read(live,"UI_HP") as GameObject;
            if(live!=null&&Visible(hp)&&ReferenceEquals(Read(Read(live,"hpUIController"),"plant"),live)) {
                plantedCherry=live;
                cherryHud=hp;
                cherryOwned=true;
                cherryX=Int(live,"GridX");cherryY=Int(live,"GridY");
                ParityMark("cherry_live","plant="+Instance(live)+" hud="+Instance(hp)+" cell="+cherryX+","+cherryY);
            }
        }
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
            if(now-parityStarted>(Viking?520:225))throw new TimeoutException("Parity scene exceeded recording budget");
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
        if(id==2&&!device&&cherryOwned)placed=cherryX==x&&cherryY==y;
        bool clear=!Live(Read(mm,"cardOfBankOnHand"));
        CheckNow(key,aligned&&clear&&(blocked?!shown&&!placed:shown&&placed!=cancel),"shown="+shown+" cell="+aligned+" placed="+placed+" clear="+clear);
        ParityMark(key+"_after","placed="+placed+" clear="+clear+" release="+release+
            " actual devices="+String.Join(" ",All("Device").Where(d=>Int(d,"ID")==id).Select(d=>ParityGrid(d))));
    }
    static Vector2 ControlAim(Component z) {
        var world=z.transform.position;
        world.x=Number(z,"fX");
        world.y=Number(z,"fY")+Number(z,"fH")*.30f;
        ScreenPoint(world,out var pt);
        return pt;
    }
    static bool Viking => Environment.GetEnvironmentVariable("GODSPVZ_PARITY_SCENE")=="viking";
    const string Wine="pT_chomperviking_barrelsPoint",PendingWine="pT_chomperviking_devourPoint";
    static string lastBite="";
    static float maxPending;
    static void SampleViking() {
        var p=ParityPlant(6);
        if(p==null)return;
        float pending=Number(p,PendingWine);
        maxPending=Math.Max(maxPending,pending);
        var animator=(Animator)Read(p,"animator");
        if(animator!=null&&animator.isActiveAndEnabled) {
            var s=animator.GetCurrentAnimatorStateInfo(0);
            string tag=s.IsName("devour")?"devour":s.IsName("attack")?"attack":s.IsName("idle")?"idle":s.shortNameHash.ToString();
            Event("CHEW_ANIMATION",Instance(p),0,0,tag+" normalized="+s.normalizedTime+" dt="+Time.deltaTime+
                " elapsed="+Time.time+" active="+F(p,"active")+" remaining="+F(p,"skillRemainTime"));
        }
        var state="hp="+F(p,"healthPoint")+" pending="+pending+" wine="+F(p,Wine)+" devour="+F(p,"pC_chomperviking_devour")+
            " skill="+F(p,"skillOngoing")+" uses="+F(p,"numOfSkillBeenUsed");
        if(state!=lastBite) {
            Event("VIKING",Instance(p),0,0,state);
            lastBite=state;
        }
    }
    static string VikingBuff(MonoBehaviour p,out float attack,out float speed) {
        var buffs=Read(p,"buffManager");
        attack=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"Atk"));
        speed=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"As"));
        return "atk="+attack+" as="+speed+" base="+F(p,"attackPoint")+" effective="+
            p.GetType().GetMethod("GetATK",BF).Invoke(p,null)+" rate="+p.GetType().GetMethod("GetAS",BF).Invoke(p,null);
    }
    static IEnumerable<double> VikingRun(MonoBehaviour board,MonoBehaviour drag) {
        // The two original attack transitions are at .90 and 1.00. Avoid
        // crossing both in a single software-rendered frame during this probe.
        float original=Time.maximumDeltaTime;
        Event("CONTROLLED_STEP",0,0,0,"max step "+original+" -> 0.05 in the recording only");
        Time.maximumDeltaTime=.05f;
        try {
            foreach(double wait in ObserveViking(board,drag))yield return wait;
        } finally { Time.maximumDeltaTime=original; }
    }
    // Isolate just the two exit times on the actual imported controller.
    // The temporary Animator has no Plant, no renderers and no game events.
    static void ProbeVikingExits(Animator source) {
        foreach(bool trigger in new[]{false,true})foreach(float delta in new[]{.12f,.32f}) {
            var go=new GameObject("Viking transition timing sample");
            var a=go.AddComponent<Animator>();
            a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
            a.fireEvents=false;
            a.runtimeAnimatorController=source.runtimeAnimatorController;
            a.Update(0);
            a.Play("Base Layer.attack",0,.84f);
            a.Update(0);
            var from=a.GetCurrentAnimatorStateInfo(0);
            if(trigger)a.SetTrigger("DevourTrigger");
            a.Update(delta);
            var current=a.GetCurrentAnimatorStateInfo(0);
            var to=a.IsInTransition(0)?a.GetNextAnimatorStateInfo(0):current;
            string destination=to.IsName("devour")?"devour":to.IsName("idle")?"idle":to.IsName("attack")?"attack":to.shortNameHash.ToString();
            Event("EXIT_SAMPLE",0,0,0,"attack="+from.IsName("attack")+" from="+from.normalizedTime+" delta="+delta+
                " trigger="+trigger+" normalized="+current.normalizedTime+" to="+destination);
            UnityEngine.Object.Destroy(go);
        }
    }
    static IEnumerable<double> ObserveViking(MonoBehaviour board,MonoBehaviour drag) {
        // R-1 column 9 contains an unarmored flag zombie next to the peas.
        // Use real attack acquisition and animation events; never supply a target or set wine.
        foreach(double w in WaitForParityCard(6))yield return w;
        foreach(var z in All("Zombie").Where(z=>Int(z,"gridY")==2))
            Event("VIKING_ROW",Instance(z),0,0,"id="+F(z,"ID")+" cell="+ParityGrid(z)+" hp="+F(z,"healthPoint")+" armor="+F(z,"armor1Type")+"/"+F(z,"armor2Type"));
        foreach(double w in ParityDrag(board,drag,6,9,2,false,false))yield return w;
        var p=ParityPlant(6);
        if(p==null){CheckNow("viking_on_board",false,"no Viking after drag");yield break;}
        var skill=Read(p,"skill");
        var tuning=(float[])Read(skill,"value_float");
        string baseline=VikingBuff(p,out float a0,out float s0);
        ParityMark("viking_spawn",baseline+" order="+F(p,"order")+" skill="+F(skill,"name")+" duration="+F(skill,"duration")+
            " expected="+tuning[0]+"/"+tuning[1]);
        ProbeVikingExits((Animator)Read(p,"animator"));
        // Start the skill at placement so the 15 s effect fits before a lane leak.
        if(Int(skill,"chargedLayer")==0) {
            float elapsed=Number(skill,"maxChargeTicking")-Number(skill,"chargeTicking")+.1f;
            Event("CONTROLLED_CHARGE",Instance(p),0,0,"elapsed="+elapsed);
            Call(p,"SkillTryCharging",elapsed);
        }
        Call(board,"Unfold_DetailPage",p,true);
        yield return .85;
        int before=Int(p,"numOfSkillBeenUsed");
        Call(Find("Plant_DetaiPage"),"Trigger_PlantSkill");
        yield return 1;
        if(p==null){CheckNow("viking_skill",false,"plant removed");yield break;}
        string effect=VikingBuff(p,out float a1,out float s1);
        ParityMark("viking_active",effect+" uses="+F(p,"numOfSkillBeenUsed"));
        CheckNow("viking_both_buffs",Int(p,"numOfSkillBeenUsed")==before+1&&Bool(p,"skillOngoing")&&
            Math.Abs(a1-a0-tuning[0])<.0001f&&Math.Abs(s1-s0-tuning[1])<.0001f,effect);
        if(Bool(board,"onDetailPage"))Call(board,"Fold_DetailPage",true,true);
        float limit=Time.time+10f;
        while(p!=null&&Number(p,Wine)<=0&&Time.time<limit&&!Bool(board,"isFinished"))yield return .05;
        if(p==null){CheckNow("viking_wait_for_barrel",false,"plant died before storage");yield break;}
        float stored=Number(p,Wine);
        string result="peak pending="+maxPending+" stored="+stored+" remaining pending="+Number(p,PendingWine);
        ParityMark("first_drink",result);
        CheckNow("swallow_stores_wine",maxPending>0&&Math.Abs(stored-Math.Min(maxPending,2*Number(p,"maxHealthPoint")))<.02f&&Number(p,PendingWine)==0,result);
        if(stored>20) {
            var damage=Activator.CreateInstance(TypeNamed("Damage"),true);
            FixtureSet(damage,"damagePoint",Math.Min(stored*.5f,100f));
            Event("CONTROLLED_FATAL_HIT",Instance(p),0,0,"hp="+F(p,"healthPoint")+" -> 1, input="+F(damage,"damagePoint")+" wine="+stored);
            report.unit_update_or_damage_called_by_probe=true;
            FixtureSet(p,"healthPoint",1f);
            Call(p,"TakeDamage",damage,null);
            float hp=Number(p,"healthPoint");
            Event("VIKING_BEFORE_UPDATE",Instance(p),0,0,"hp="+hp+" expected after="+Math.Min(Number(p,"maxHealthPoint"),hp+stored));
            for(int frame=0;frame<8&&p!=null&&Number(p,Wine)>0;frame++)yield return .01;
            var live=ParityPlant(6);
            string outcome="same="+ReferenceEquals(p,live)+" hp="+F(live,"healthPoint")+" remaining="+F(live,Wine);
            CheckNow("wine_saves_same_plant",hp<0&&live!=null&&ReferenceEquals(live,p)&&Number(live,Wine)==0&&Number(live,"healthPoint")>0,outcome);
            ParityMark("viking_recovered",outcome);
        } else CheckNow("fatal_setup",false,"not enough wine, no injected barrel");
        if(p==null)yield break;
        limit=Time.time+Number(skill,"duration")+1;
        while(p!=null&&Bool(p,"skillOngoing")&&Time.time<limit&&!Bool(board,"isFinished")&&!Bool(board,"isFailed"))yield return .25;
        if((Bool(board,"isFinished")||Bool(board,"isFailed"))&&p!=null&&Bool(p,"skillOngoing")){
            CheckNow("uninterrupted_skill_window",false,"level finished with "+F(p,"skillRemainTime")+" skill seconds remaining");
            yield break;
        }
        yield return .9;
        if(p==null){CheckNow("viking_skill_expiry",false,"died before expiry");yield break;}
        string ended=VikingBuff(p,out float a2,out float s2);
        CheckNow("viking_skill_expiry",!Bool(p,"skillOngoing")&&Math.Abs(a2-a0)<.0001f&&Math.Abs(s2-s0)<.0001f,ended);
        ParityMark("viking_expired",ended);
        yield return 1;
    }
    static IEnumerable<double> WaitForParityCard(int id) {
        var card=ParityCard(id);
        if(Int(card,"cardState")==0) {
            Event("CONTROLLED_INITIAL_TIMER",Instance(card),0,0,"plant="+id+" elapsed="+F(card,"alTime")+" cd="+F(card,"cdTime"));
            FixtureSet(card,"alTime",Number(card,"cdTime")-.20f);
        }
        for(int i=0;i<32&&Int(card,"cardState")!=2;i++)yield return .25;
    }
    static IEnumerable<double> GardenRun(MonoBehaviour board,MonoBehaviour drag) {
        foreach(var pos in new[]{(4,2,5),(1,2,3),(3,3,3),(5,2,2),(6,2,4),(7,1,3)}) {
            foreach(double w in WaitForParityCard(pos.Item1))yield return w;
            foreach(double w in ParityDrag(board,drag,pos.Item1,pos.Item2,pos.Item3,false,false))yield return w;
            var p=ParityPlant(pos.Item1);
            if(p!=null)ParityMark("garden_"+pos.Item1,"order="+F(p,"order")+" hp="+F(p,"healthPoint")+" state="+F(p,"state")+" attack="+F(p,"attackPoint"));
        }
        var mage=ParityPlant(5);
        if(mage!=null) {
            var level=mage.GetType().GetMethod("ElementLevelUp",BF);
            var cold=Enum.ToObject(level.GetParameters()[0].ParameterType,0);
            Event("CONTROLLED_ELEMENT",Instance(mage),0,0,"invoke cold level callbacks to stage 2");
            for(int i=0;i<2&&Int(mage,"elementLv")<2;i++)level.Invoke(mage,new object[]{cold,1});
            yield return .65;
            ParityMark("mage_2","lv="+F(mage,"elementLv")+" interval="+F(mage,"talentMaxTicking"));
            CheckNow("mage_2_interval",Int(mage,"elementLv")==2&&Number(mage,"talentMaxTicking")==8,F(mage,"talentMaxTicking"));
        }
        var sun=ParityPlant(1);
        var nut=ParityPlant(3);
        if(nut!=null&&sun!=null) {
            float hp=Number(nut,"maxHealthPoint");
            FixtureSet(nut,"healthPoint",hp*.5f);
            float before=Number(nut,"healthPoint");
            Event("CONTROLLED_HEAL",Instance(sun),0,Instance(nut),"half-health nut, invoke production event");
            float atk=Convert.ToSingle(sun.GetType().GetMethod("GetATK",BF).Invoke(sun,null));
            sun.GetType().GetMethod("PlantProduct",BF).Invoke(sun,null);
            float delta=Number(nut,"healthPoint")-before;
            string info="order="+F(sun,"order")+" atk="+atk+" hp="+before+" delta="+delta;
            ParityMark("sunflower_production",info);
            CheckNow("production_heal",Int(sun,"order")>0&&Math.Abs(delta-Math.Min(atk*1.2f,hp-before))<.01f,info);
        }
        yield return 3;
        var mortar=ParityPlant(4);
        if(mortar!=null)ParityMark("mortar_later","state="+F(mortar,"state")+" elapsed="+F(mortar,"characteristicTicking")+" attackable="+F(mortar,"attackable"));
        for(int tick=0;tick<22;tick++) {
            if(mage!=null)Event("MAGE_TICK",Instance(mage),0,0,F(mage,"talentTicking")+" icicles="+All("Projectile").Count(p=>Int(p,"ID")==20));
            yield return .65;
        }
        ParityMark("garden_end","plants="+String.Join(",",All("Plant").Where(p=>Bool(p,"isOnField")).Select(p=>F(p,"ID"))));
        yield return 1;
    }
    static IEnumerable<double> ExtraControlRun(MonoBehaviour board,MonoBehaviour drag,GameObject host) {
        foreach(double wait in ParityDrag(board,drag,0,2,3,false,false))yield return wait;
        var sniper=ParityPlant(0);
        var mm=Read(board,"mouseManager");
        if(sniper!=null) {
            yield return 1;
            Call(board,"Unfold_DetailPage",sniper,true);
            yield return .9;
            var skill=Read(sniper,"skill");
            int before=Int(sniper,"numOfSkillBeenUsed");
            if(Int(skill,"chargedLayer")==0) {
                float elapsed=Number(skill,"maxChargeTicking")-Number(skill,"chargeTicking")+.1f;
                Event("CONTROLLED_CHARGE",Instance(sniper),0,0,"elapsed="+elapsed);
                Call(sniper,"SkillTryCharging",elapsed);
            }
            yield return .9;
            var driver=(MonoBehaviour)host.AddComponent(TypeNamed("GodsPVZR28SkillDrag"));
            driver.enabled=false;
            var button=Read(Find("Plant_DetaiPage"),"skillButton") as Component;
            var target=All("Zombie").Where(z=>Int(z,"ID")==10&&Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied"))
                .OrderBy(z=>Math.Abs(Number(z,"fX")-399)+Math.Abs(Number(z,"fY")+106)).FirstOrDefault();
            var start=button==null?Vector2.zero:UiPoint(button.gameObject);
            string setup="button="+start+" charge="+F(skill,"chargedLayer")+" seek="+F(skill,"needManualSeek")+" target="+Instance(target);
            ParityMark("sniper_button",setup);
            bool begun=target!=null&&button!=null&&(bool)ParityTouch(driver,"TryBegin",start,TouchPhase.Began);
            CheckNow("skill_button_arms_drag",begun,setup+" hand="+F(mm,"handItemType"));
            if(begun) {
                float progress=0;
                var end=ControlAim(target);
                FixtureSet(touchFrame,"Sample",(Action)(()=>{
                    if(target!=null)end=ControlAim(target);
                    ParityTouch(driver,"Aim",Vector2.Lerp(start,end,progress),TouchPhase.Moved);
                }));
                for(int i=1;i<=12;i++){progress=i/12f;yield return .08;}
                yield return .5;
                var cursor=Read(mm,"plantSkillCrosshairs") as GameObject;
                Vector2 observed=default;
                bool shown=Visible(cursor)&&ScreenPoint(cursor.transform.position,out observed);
                CheckNow("sniper_reticle_tracks",shown&&Vector2.Distance(end,observed)<3,"aim="+end+" actual="+observed);
                ParityMark("sniper_reticle","target="+Instance(target)+" pos="+ParityPos(target)+" highlighted="+F(target,"selected_Bright"));
                yield return .55;
                FixtureSet(touchFrame,"Sample",null);
                ParityTouch(driver,"Aim",end,TouchPhase.Ended);
                bool bound=target!=null&&ReferenceEquals(Read(sniper,"targetZombie"),target);
                Event("SNIPER_BIND",Instance(sniper),0,Instance(target),"matched="+bound+" actual="+Instance(Read(sniper,"targetZombie")));
                yield return 1.6;
                string info="target="+bound+" uses="+before+" -> "+F(sniper,"numOfSkillBeenUsed")+" hand="+F(mm,"handItemType");
                CheckNow("sniper_release_uses_skill",bound&&Int(sniper,"numOfSkillBeenUsed")==before+1&&!Live(cursor),info);
                ParityMark("sniper_release",info);
                yield return 2;
            }
            if(Live(Read(mm,"skillOnHandOwnerPlant")))Call(mm,"DropDownAll");
            if(Bool(board,"onDetailPage"))Call(board,"Fold_DetailPage",true,true);
        }
        yield return 1;
        var card=ParityCard(2);
        foreach(double w in WaitForParityCard(2))yield return w;
        foreach(double wait in ParityDrag(board,drag,2,2,4,false,false))yield return wait;
        yield return .35;
        var cherry=plantedCherry;
        CheckNow("cherry_hud_was_visible",cherryOwned,"linked health bar observed="+cherryOwned);
        if(cherryOwned) {
            var hud=cherryHud;
            yield return 2;
            if(cherry!=null&&Bool(cherry,"isOnField")) {
                Event("CONTROLLED_EXPLOSION",Instance(cherry),0,0,"Invoke the original explosion callback directly");
                Call(cherry,"Explode");
            }
            yield return 3;
            ObserveBank();
            bool visible=BankPoint(card,out _,out _)&&Visible(Read(card,"cardFace"));
            string info="plant="+Live(cherry)+" hud="+Live(hud)+" face="+visible+" state="+F(card,"cardState")+" cd="+F(card,"alTime")+"/"+F(card,"cdTime");
            CheckNow("cherry_hud_destroyed",!Live(cherry)&&!Live(hud),info);
            CheckNow("cherry_card_returned",ReferenceEquals(card,ParityCard(2))&&visible&&(Int(card,"cardState")==0||Int(card,"cardState")==2),info);
            ParityMark("cherry_retired",info);
            yield return 2;
        }
    }
    static IEnumerable<double> OpenParityPreparation() {
        for(int n=0;n<80&&Find("MainUIController")==null;n++)yield return .25;
        yield return 1;
        Call(Find("MainUIController"),"AdventureButtonOnClick");
        yield return .7;
        Call(Find("AdventureScreen"),"RescueButtonOnClick");
        yield return .7;
        Call(All("LevelItem").Single(c=>Int(c,"level")==parityLevel),"Click");
        for(int n=0;n<80&&Find("PrepareUIController")==null;n++)yield return .25;
        yield return 1.3;
    }
    static IEnumerable<double> ParityRun() {
        var save=CurrentSave();
        View();
        report.original_config_sha256=Sha(Path.Combine(Application.streamingAssetsPath,"jsons/BoardData/Config/Rescue",parityLevel+".json"));
        ParityMark("menu","save="+F(save,"playerName")+" level="+F(save,"adventureLevel"));
        foreach(double wait in OpenParityPreparation())yield return wait;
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
        foreach(int id in Viking?new[]{7,6}:Garden?new[]{7,1,3,4,5,6}:new[]{7,0,2,4}) {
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
        if(ExtraControls) {
            int old=Instance(prep);
            Call(prep,"ReturnMain");
            yield return 1;
            foreach(double wait in OpenParityPreparation())yield return wait;
            prep=Find("PrepareUIController");
            slot=((IList)Read(Read(prep,"propChooseSystem"),"prop_s"))[0];
            var ids=((IEnumerable)Read(prep,"card_ChooseList")).Cast<object>().Select(c=>Int(c,"plantID")).Where(id=>id>=0);
            string detail=ParityTeam(prep)+" prop="+F(Read(slot,"propSave"),"ID")+" old="+old+" new="+Instance(prep);
            ParityMark("reopen",detail);
            CheckNow("new_preparation_restores_selection",old!=Instance(prep)&&Int(prep,"teamID")==1&&
                ids.SequenceEqual(new[]{7,0,2,4})&&Int(Read(slot,"propSave"),"ID")==0,detail);
            yield return 1;
            if(!ids.SequenceEqual(new[]{7,0,2,4})) {
                // Retain the failed re-entry. Select the cards again only for independent combat checks.
                Call(prep,"SeedChoose");
                yield return 1;
                foreach(var card in All("Card_Choose").Where(c=>Read(c,"seedChooserScreen")!=null&&new[]{7,0,2,4}.Contains(Int(c,"plantID"))&&!Bool(c,"isChosen")))
                    Call(card,"ChooseThis");
                Call(Find("SeedChooserScreen"),"Determine");
                yield return 1;
            }
        }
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
        if(Viking) {
            // waitingTime only gates stationary zombies. Keep the other lanes
            // still in this recording, including units that have begun walking.
            foreach(var z in All("Zombie").Where(z=>Int(z,"gridY")!=2)) {
                Event("CONTROLLED_LANE_HOLD",Instance(z),0,0,"outside target row, stiffness="+F(z,"stiffnessTime")+" -> 60");
                FixtureSet(z,"stiffnessTime",60f);
            }
        }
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
        if(Viking) {
            foreach(double wait in VikingRun(board,drag))yield return wait;
            yield break;
        }
        if(Garden||ExtraControls) {
            var scene=Garden?GardenRun(board,drag):ExtraControlRun(board,drag,host);
            foreach(double wait in scene)yield return wait;
            yield break;
        }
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
            // Confirm which sprite actually won the Resources lookup. The R3
            // export includes both a standalone asset and an imported PNG.
            var fieldRenderer=(SpriteRenderer)Read(board,"background");
            var snow=fieldRenderer.sprite;
            Vector2 pivot=snow.pivot;
            CheckNow("r2_original_backdrop",snow.name=="Snowfield"&&
                Mathf.Abs(pivot.x-1024)<.01f&&Mathf.Abs(pivot.y-413.5f)<.01f&&
                Mathf.Abs(snow.pixelsPerUnit-.4338983f)<.00001f,
                snow.name+" pivot="+pivot.ToString("F3")+" ppu="+snow.pixelsPerUnit+
                " origin="+fieldRenderer.transform.position+" camera="+Camera.main.transform.position);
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
