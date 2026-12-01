using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static partial class GodsPVZGameplayAuditR28
{
    const int SwordSupportId=49;
    static bool PauseSupportAudit => Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES") is
        "pause_sword_support" or "pause_sword_support_variants";
    enum SupportStep { Enter, Choose, Confirm, Start, Battle, Pause, Help, SelectSkill, Claim, Claimed, Resume, TakeCard, Plant, Inspect, Aim, Target, Effect }
    static SupportStep supportStep;
    static double supportNext,supportDeadline;
    static int supportSun,supportUses,supportSkillId=1,supportPreviewSkill=1;
    static MonoBehaviour supportPlant,supportTarget;
    static float supportTargetHealth,supportTargetArmor;
    static bool supportSkillUsed,supportSkillVisible,supportStunSeen;
    static Vector2? supportSkillPoint;
    static (MonoBehaviour Zombie,float Health,float Armor)[] supportTargets;
    static readonly HashSet<int> supportBlades=new HashSet<int>();

    static void SupportAdvance(SupportStep step,double delay=.4) {
        supportStep=step;
        supportNext=EditorApplication.timeSinceStartup+delay;
        supportDeadline=supportNext+120;
        Save();
    }

    static void StartSupportBoard() {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||CurrentSave()!=null)
            throw new InvalidOperationException("Expected a fresh disposable Actions game save");
        if(Int32.TryParse(Environment.GetEnvironmentVariable("GODSPVZ_SUPPORT_SKILL"),out int skillId))
            supportSkillId=skillId;
        File.WriteAllText(Path.Combine(Folder,"SUPPORT-SAVE-PATH.txt"),MenuSavePath());
        report.scope="REAL_UNITY_PAUSE_HELP_SWORDFRUIT_SUPPORT";
        report.player_name="R28PauseSupport";
        report.entry_route="Original Adventure 2 preparation with saved adventure progress 5";
        report.limits.Add("The disposable profile sets adventure progress to 5. Pause, Help, claim, resume, planting and skill use are driven by desktop mouse input.");
        if(supportSkillId>1)
            report.limits.Add("The alternative skill tests may supply elapsed charge time to SkillTryCharging. Their final state check invokes the original skill End callback after observing live attacks.");
        var initial=Find("Window_I");
        if(initial!=null) { Call(initial,"Input",report.player_name);Call(initial,"Yes"); }
        else Call(MenuSaves(),"CreateNewPlayerSave",report.player_name);
        var save=CurrentSave();
        FixtureSet(save,"adventureLevel",5);
        Call(MenuSaves(),"SavePlayerSave");
        report.game_fields_assigned=true;
        RequireObserved("support_eligible_but_not_owned",!RescueHasPlant(save,SwordSupportId),"adventure progress 5");
        var enter=TypeNamed("GlobalStaticVars").GetMethods(BF).Single(m=>m.IsStatic&&m.Name=="EnterBoard"&&m.GetParameters().Length==3);
        enter.Invoke(null,new object[]{Enum.Parse(enter.GetParameters()[0].ParameterType,"Adventure"),2,null});
        SupportAdvance(SupportStep.Choose);
    }

    static MonoBehaviour SupportCardOnBank() =>
        All("Card").SingleOrDefault(c=>Bool(c,"isOnBank")&&Int(c,"cardPlantType")==SwordSupportId);

    static IEnumerable<MonoBehaviour> SupportBattleTargets() =>
        All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied"));

    static float SupportArmor(object z) => Number(z,"armor1Point")+Number(z,"armor2Point");

    static void ObserveSupportVariant(object skill) {
        if(!supportSkillUsed) {
            supportSkillUsed=true;
            RequireObserved("support_variant_enables_original_blocking",Bool(supportPlant,"blockable")&&
                (supportSkillId!=3||Bool(supportPlant,"attackable")),
                "skill="+supportSkillId+" attackable="+F(supportPlant,"attackable")+" blockable="+F(supportPlant,"blockable"));
            Screenshot("support-variant-active");
        }
        if(supportSkillId==3)foreach(var p in All("Projectile"))
            if(Int(p,"ID")==23&&ReferenceEquals(Read(p,"origin_Plant"),supportPlant))supportBlades.Add(Instance(p));

        var hit=supportTargets.FirstOrDefault(t=>!Live(t.Zombie)||Number(t.Zombie,"healthPoint")<t.Health||SupportArmor(t.Zombie)<t.Armor);
        if(hit.Zombie==null&&hit.Health==0f||supportSkillId==3&&supportBlades.Count<5)return;
        CheckNow("support_variant_damages_live_zombie",true,"skill="+supportSkillId+" health="+hit.Health+
            " -> "+F(hit.Zombie,"healthPoint")+" sourced sword projectiles="+supportBlades.Count);
        Screenshot("support-variant-hit");
        Call(skill,"End",supportPlant,null,null,null);
        RequireObserved("original_end_callback_releases_blocking_and_attacking",
            !Bool(supportPlant,"attackable")&&!Bool(supportPlant,"blockable"),
            "skill="+supportSkillId+" attackable="+F(supportPlant,"attackable")+" blockable="+F(supportPlant,"blockable"));
        report.skill_shots++;
        Finish(report.runtime_errors.Count==0,"PAUSE_SUPPORT_VARIANT_USED_IN_LIVE_BATTLE");
    }

    static void TickPauseSupport() {
        try {
            double now=EditorApplication.timeSinceStartup;
            if(InputPending()||now<supportNext)return;
            if(supportStep==SupportStep.Enter) {
                if(Find("MainUIController")!=null)StartSupportBoard();
                return;
            }
            var board=Find("Board");
            var prep=Find("PrepareUIController");
            var options=Find("OptionsMenu_UIController");
            var mouse=Find("MouseManager");
            if(now>supportDeadline||Bool(board,"isFailed"))
                throw new InvalidOperationException("Stopped at "+supportStep+" pause="+F(board,"gamePause")+
                    " sun="+F(Read(board,"sunManager"),"sunPoint")+" support="+F(board,"plantSupport")+
                    " card="+F(SupportCardOnBank(),"cardState")+" skill="+F(Read(supportPlant,"skill"),"chargedLayer"));
            switch(supportStep) {
                case SupportStep.Choose:
                    if(prep==null)return;
                    Call(prep,"SeedChoose");
                    SupportAdvance(SupportStep.Confirm);
                    break;
                case SupportStep.Confirm:
                    var chooser=Find("SeedChooserScreen");
                    var starter=All("Card_Choose").FirstOrDefault(c=>Int(c,"plantID")==0&&Read(c,"seedChooserScreen")!=null);
                    if(chooser==null||starter==null)return;
                    Call(starter,"ChooseThis");
                    Call(chooser,"Determine");
                    SupportAdvance(SupportStep.Start);
                    break;
                case SupportStep.Start:
                    Call(prep,"GameStart");
                    View();
                    SupportAdvance(SupportStep.Battle);
                    break;
                case SupportStep.Battle:
                    var dialogue=Read(board,"dialogueManager");
                    if(Bool(dialogue,"isRunning")) {
                        Call(dialogue,"NextDialogue");
                        supportNext=now+.45;
                        return;
                    }
                    if(!Bool(board,"gameStart")||Bool(board,"gamePause"))return;
                    report.board_started=true;
                    report.level=Int(board,"level");
                    if(!report.os_input_calibrated) {
                        if(report.calibration_attempts++>=6)throw new InvalidOperationException("Support GameView calibration failed");
                        Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate pause support GameView",false);
                        return;
                    }
                    Click("ButtonDown_Menu","Board","pause the actual battle");
                    SupportAdvance(SupportStep.Pause);
                    break;
                case SupportStep.Pause:
                    var help=Callback("ChangePart","OptionsMenu_UIController");
                    if(help==null)return;
                    RequireObserved("live_board_paused",Bool(board,"gamePause")&&Visible(Read(board,"menu")),"pause menu visible");
                    Request(UiPoint(help),"open Help from the battle pause menu");
                    SupportAdvance(SupportStep.Help);
                    break;
                case SupportStep.Help:
                    if(!Visible(Read(options,"helpPart")))return;
                    var panel=Read(options,"supportPart");
                    var content=Read(options,"supportPlantSave");
                    var preview=Read(options,"supportCard");
                    var portrait=Property(Read(preview,"plantPortrait"),"sprite") as Sprite;
                    RequireObserved("sword_support_visible_in_pause_help",Visible(panel)&&Visible(preview)&&
                        Int(preview,"plantID")==SwordSupportId&&portrait!=null,
                        "plant="+F(preview,"plantID")+" portrait="+(portrait==null?"null":portrait.name));
                    RequireObserved("support_card_has_original_progression_values",
                        Int(content,"order")==4&&Int(content,"level")==60&&Int(content,"skillLevel")==9,
                        "order="+F(content,"order")+" level="+F(content,"level")+" skill rank="+F(content,"skillLevel"));
                    Screenshot("support-card-in-pause-help");
                    SupportAdvance(SupportStep.SelectSkill);
                    break;
                case SupportStep.SelectSkill:
                    var previewSkill=Read(Read(options,"supportCard"),"skill");
                    RequireObserved("support_skill_selection_"+supportPreviewSkill,Int(previewSkill,"ID")==supportPreviewSkill&&
                        Bool(previewSkill,"unlock"),"ID="+F(previewSkill,"ID")+" name="+F(previewSkill,"name"));
                    if(supportPreviewSkill<supportSkillId) {
                        var cycle=Callback("ChangeSupportCardSkill","OptionsMenu_UIController");
                        var face=cycle.transform.Find("Image").gameObject;
                        Request(UiPoint(face),"cycle the original support skill");
                        supportPreviewSkill++;
                        supportNext=now+.55;
                        return;
                    }
                    Screenshot("support-skill-selected");
                    SupportAdvance(SupportStep.Claim);
                    break;
                case SupportStep.Claim:
                    Click("Support","OptionsMenu_UIController","claim Sword Immortal Starfruit through the original support button");
                    SupportAdvance(SupportStep.Claimed);
                    break;
                case SupportStep.Claimed:
                    var supportCard=SupportCardOnBank();
                    RequireObserved("support_claim_enters_live_bank_once",
                        Bool(board,"plantSupport")&&!Visible(Read(options,"supportPart"))&&supportCard!=null,
                        "board.used="+F(board,"plantSupport")+" support card="+Instance(supportCard));
                    report.bank_card_instance=Instance(supportCard);
                    Click("ChangePart","OptionsMenu_UIController","return from pause Help");
                    SupportAdvance(SupportStep.Resume);
                    break;
                case SupportStep.Resume:
                    var resume=Callback("GameContinue_menu","Board");
                    if(resume==null)return;
                    Request(UiPoint(resume),"resume the battle with the support card");
                    SupportAdvance(SupportStep.TakeCard);
                    break;
                case SupportStep.TakeCard:
                    var awarded=SupportCardOnBank();
                    if(Bool(board,"gamePause")||awarded==null)return;
                    if(Int(awarded,"cardState")!=2) {
                        foreach(var s in ((IList)Read(Read(board,"sunManager"),"suns")).OfType<Component>())
                            if(Visible(s)&&Int(s,"movementTracks")!=4&&RequestWorld(s.transform.position,"collect sun for the support cost"))return;
                        return;
                    }
                    if(!BankPoint(awarded,out var cardPoint,out _))return;
                    report.selected_plant_id=SwordSupportId;
                    supportSun=Int(Read(board,"sunManager"),"sunPoint");
                    Request(cardPoint,"take the support card from the battle bank");
                    SupportAdvance(SupportStep.Plant);
                    break;
                case SupportStep.Plant:
                    RequireObserved("support_card_enters_hand",CompletePlantHand(mouse),"plant ID "+SwordSupportId);
                    var config=Read(board,"boardConfig");
                    if(supportSkillId>1) {
                        if(!RequestWorld((Vector3)Call(config,"GetGridCenterPosition",4,3),"plant support in the center of the actual grass"))return;
                    } else Request(PlantingPoint(),"plant the support Sword Immortal Starfruit");
                    SupportAdvance(SupportStep.Inspect);
                    break;
                case SupportStep.Inspect:
                    supportPlant=All("Plant").FirstOrDefault(p=>Int(p,"ID")==SwordSupportId&&Bool(p,"isOnField"));
                    if(supportPlant==null)return;
                    var skill=Read(supportPlant,"skill");
                    if(!report.plant_on_field_observed) {
                        report.plant_on_field_observed=true;
                        RequireObserved("support_plant_placed_on_real_board",Int(supportPlant,"level")==60&&Bool(skill,"unlock")&&
                            Int(skill,"ID")==supportSkillId,
                            "sun "+supportSun+" -> "+F(Read(board,"sunManager"),"sunPoint")+
                            " level="+F(supportPlant,"level")+" skill="+F(skill,"name")+" unlocked="+F(skill,"unlock"));
                        Screenshot("support-planted");
                    }
                    if(supportSkillId>1) {
                        supportTargets=SupportBattleTargets().Where(z=>
                            ScreenPoint(z.transform.position,out var p)&&p.x>Screen.width*.35f&&p.x<Screen.width*.85f)
                            .Select(z=>(z,Number(z,"healthPoint"),SupportArmor(z))).ToArray();
                        if(supportTargets.Length==0)return;
                        if(Int(skill,"chargedLayer")==0) {
                            float elapsed=Number(skill,"maxChargeTicking")-Number(skill,"chargeTicking")+.1f;
                            Call(supportPlant,"SkillTryCharging",elapsed);
                            RequireObserved("support_variant_reaches_normal_charge_transition",Int(skill,"chargedLayer")>0,
                                "controlled elapsed input="+elapsed);
                        }
                    }
                    if(Int(skill,"chargedLayer")==0)return;
                    if(RequestWorld(supportPlant.transform.position,"open the support plant's in-battle skill panel")) {
                        supportUses=Int(supportPlant,"numOfSkillBeenUsed");
                        SupportAdvance(SupportStep.Aim,.8);
                    }
                    break;
                case SupportStep.Aim:
                    if(!Bool(board,"onDetailPage"))return;
                    var button=Callback("Trigger_PlantSkill","Plant_DetaiPage");
                    if(button==null)return;
                    var icon=UiPoint(button);
                    bool settled=supportSkillPoint.HasValue&&Vector2.Distance(icon,supportSkillPoint.Value)<2f;
                    supportSkillPoint=icon;
                    if(!settled)return;
                    Request(icon,"select the support plant's charged skill");
                    SupportAdvance(supportSkillId>1?SupportStep.Effect:SupportStep.Target);
                    break;
                case SupportStep.Target:
                    if(!ReferenceEquals(Read(mouse,"skillOnHandOwnerPlant"),supportPlant))return;
                    foreach(var z in SupportBattleTargets()) {
                        var aim=z.transform.position;
                        aim.x=Number(z,"fX");
                        aim.y=Number(z,"fY")+Number(z,"fH")*.2f;
                        if(!ScreenPoint(aim,out var targetPoint)||targetPoint.x<Screen.width*.15f||targetPoint.x>Screen.width*.9f)continue;
                        supportTarget=z;
                        supportTargetHealth=Number(z,"healthPoint");
                        supportTargetArmor=Number(z,"armor1Point")+Number(z,"armor2Point");
                        Request(targetPoint,"aim the support sword at a real zombie");
                        SupportAdvance(SupportStep.Effect,0);
                        return;
                    }
                    break;
                case SupportStep.Effect:
                    if(Int(supportPlant,"numOfSkillBeenUsed")<=supportUses)return;
                    if(supportSkillId>1) { ObserveSupportVariant(Read(supportPlant,"skill"));return; }
                    if(!supportSkillUsed) {
                        supportSkillUsed=true;
                        CheckNow("support_skill_activated_from_mouse",true,"casts "+supportUses+" -> "+F(supportPlant,"numOfSkillBeenUsed"));
                    }
                    var sword=All("PlantAnimationEvent").FirstOrDefault(c=>ReferenceEquals(Read(c,"plant"),supportPlant)&&
                        !c.transform.IsChildOf(supportPlant.transform));
                    if(!supportSkillVisible&&sword!=null) {
                        supportSkillVisible=true;
                        CheckNow("support_sword_vfx_created",true,sword.gameObject.name);
                        Screenshot("support-sword-effect");
                    }
                    if(!supportStunSeen&&Live(supportTarget)&&Number(supportTarget,"stiffnessTime")>0) {
                        supportStunSeen=true;
                        CheckNow("support_sword_stuns_aimed_zombie",true,"stiffness="+F(supportTarget,"stiffnessTime"));
                    }
                    float armor=Live(supportTarget)?Number(supportTarget,"armor1Point")+Number(supportTarget,"armor2Point"):0f;
                    bool damaged=!Live(supportTarget)||Number(supportTarget,"healthPoint")<supportTargetHealth||armor<supportTargetArmor;
                    if(!supportSkillVisible||!supportStunSeen||!damaged)return;
                    CheckNow("support_sword_has_vfx_stun_and_damage",true,
                        "target health "+supportTargetHealth+" -> "+F(supportTarget,"healthPoint")+
                        " armor "+supportTargetArmor+" -> "+armor);
                    report.skill_shots++;
                    Screenshot("support-sword-hit");
                    Finish(report.runtime_errors.Count==0,"PAUSE_SUPPORT_USED_IN_LIVE_BATTLE");
                    break;
            }
        } catch(Exception ex) {
            while(ex is System.Reflection.TargetInvocationException&&ex.InnerException!=null)ex=ex.InnerException;
            Log("Pause support stopped: "+ex.Message,ex.ToString(),LogType.Error);
            Screenshot("pause-support-stopped-"+supportStep);
            Finish(false,"PAUSE_SUPPORT_ISSUE_RETAINED");
        }
    }
}
