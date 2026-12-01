using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// First-pass rescue on the authored maps, with a normal-combat route and
// a controlled gift-opening route for isolating the reward transition.
public static partial class GodsPVZGameplayAuditR28
{
    static bool RescueAudit => Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES") is
        "rescue_progression" or "rescue_progression_followup" or "rescue_progression_natural" or "rescue_progression_skills";
    static bool RescueNatural => Environment.GetEnvironmentVariable("GODSPVZ_RESCUE_MODE")=="natural";
    static bool RescueSkillDiagnostic => Environment.GetEnvironmentVariable("GODSPVZ_RESCUE_MODE")=="skill";
    static readonly int[] RescuePlant={3,5,6,7};
    static readonly int[] RescueBoxX={11,7,6,5};
    static readonly int[] RescueBoxY={4,5,3,3};
    enum RescueStep { Enter, Choose, Confirm, Start, AwaitBattle, Mechanism, BreakBox, PlayToGift, Award, TakeCard, Place, UseSkill, ObserveSkill, ObserveEffect }
    static RescueStep rescueStep;
    static int rescueLevel,rescuePlant,rescueInputRetries,rescueFrame;
    static double rescueNext,rescueDeadline;
    static MonoBehaviour rescueBox,rescuedUnit;
    static (Component Device,float Ice)[] rescueIce;
    static (Component Unit,float Health)[] rescueBlastTargets;
    static int rescueSunBefore,rescueCharge,rescueSkillUses,rescueSkillClicks;
    static int rescueStarterPlacements;
    static int rescueSunClicks;
    static bool rescueWasOngoing,rescueWasSuper,rescueStarterObserved;
    static float rescueBoardTime;

    static float Number(object value,string field) => Convert.ToSingle(Read(value,field),CultureInfo.InvariantCulture);
    static bool RescueHasPlant(object save,int id) =>
        ((IList)Read(save,"plantSaves")).Cast<object>().Any(p=>Int(p,"ID")==id);
    static MonoBehaviour RescueDevice(int id,int x,int y) =>
        All("Device").Single(d=>Int(d,"ID")==id&&Int(d,"gridX")==x&&Int(d,"gridY")==y);
    static bool RescueReward(MonoBehaviour board) =>
        (Read(Read(board,"reward"),"newPlants") as IList)?.Cast<object>().Any(p=>Int(p,"ID")==rescuePlant)==true;
    static MonoBehaviour RescueCard(int id) =>
        All("Card").SingleOrDefault(c=>Bool(c,"isOnBank")&&Int(c,"cardPlantType")==id);
    static void RescueAdvance(RescueStep next,double seconds=0) {
        rescueStep=next;
        rescueNext=EditorApplication.timeSinceStartup+seconds;
        rescueDeadline=rescueNext+100;
        Save();
    }
    static string RescueDetail() {
        var board=Find("Board");var card=RescueCard(rescuePlant);var skill=Read(rescuedUnit,"skill");
        return "step="+rescueStep+" board="+F(board,"level")+" start="+F(board,"gameStart")+
            " pause="+F(board,"gamePause")+" box health="+F(rescueBox,"healthPoint")+" ice="+F(rescueBox,"icePoint")+
            " card state="+F(card,"cardState")+" sun="+F(Read(board,"sunManager"),"sunPoint")+
            " skill="+F(skill,"ID")+" charge type="+F(skill,"ChargeType")+" layer="+F(skill,"chargedLayer")+
            " ticking="+F(skill,"chargeTicking")+"/"+F(skill,"maxChargeTicking")+" ongoing="+F(rescuedUnit,"skillOngoing");
    }
    static void StartRescueProfile() {
        if(Environment.GetEnvironmentVariable("GITHUB_ACTIONS")!="true"||CurrentSave()!=null)
            throw new InvalidOperationException("Expected an isolated first-play profile");
        File.WriteAllText(Path.Combine(Folder,"RESCUE-SAVE-PATH.txt"),MenuSavePath());
        rescueLevel=Int32.Parse(Environment.GetEnvironmentVariable("GODSPVZ_RESCUE_LEVEL"),CultureInfo.InvariantCulture);
        rescuePlant=RescuePlant[rescueLevel-1];
        report.level=rescueLevel;
        report.player_name="R28Rescue";
        report.scope=RescueNatural?"REAL_UNITY_FIRST_RESCUE_BOARD_WITH_NORMAL_COMBAT":
            "REAL_UNITY_FIRST_RESCUE_BOARD_WITH_DECLARED_BOX_DAMAGE_STIMULUS";
        report.entry_route="Original Adventure > Rescue menu > LevelItem.Click > selection > GameStart";
        report.limits.Add("A disposable profile starts just after the authored adventure prerequisite. The chosen rescue stage has never been cleared and its plant is absent from the save.");
        if(!RescueNatural)
            report.limits.Add("A controlled Damage input can open the actual gift. The player loop, animation events, reward, card state and skills run in the game.");
        if(RescueSkillDiagnostic)
            report.limits.Add("For skill isolation, the test can supply one elapsed interval to the existing charge method or invoke the pickup callback on live sun. Both stimuli are reported.");
        var prompt=Find("Window_I");
        if(prompt!=null) { Call(prompt,"Input",report.player_name);Call(prompt,"Yes"); }
        else Call(MenuSaves(),"CreateNewPlayerSave",report.player_name);
        var save=CurrentSave();
        FixtureSet(save,"adventureLevel",4*rescueLevel+1);
        var plants=(IList)Read(save,"plantSaves");
        if(!RescueHasPlant(save,4))plants.Add(Call(MenuSaves(),"InitializeNewPlantSave",4,0,1,1));
        Call(MenuSaves(),"SavePlayerSave");
        var main=Find("MainUIController");
        Call(main,"LoadData");
        RequireObserved("first_rescue_play_with_plant_locked",
            ((int[])Read(save,"rescuePassNum"))[rescueLevel]==0&&!RescueHasPlant(save,rescuePlant), "target plant ID "+rescuePlant);
        report.game_fields_assigned=true;
        Call(main,"AdventureButtonOnClick");
        Call(Find("AdventureScreen"),"RescueButtonOnClick");
        var entry=All("LevelItem").Single(c=>Int(c,"level")==rescueLevel);
        RequireObserved("rescue_entry_is_interactable_with_prerequisite",
            System.Object.Equals(Property(Read(entry,"button"),"interactable"),true),
            "Adventure progress "+F(save,"adventureLevel"));
        Call(entry,"Click");
        RescueAdvance(RescueStep.Choose);
    }
    static void HitRescueDevice(Component device) {
        var damage=Activator.CreateInstance(TypeNamed("Damage"),true);
        FixtureSet(damage,"damagePoint",50000f);
        report.unit_update_or_damage_called_by_probe=true;
        Event("CONTROLLED_DAMAGE_INPUT",Instance(device),0,0,"device "+F(device,"ID")+" grid "+F(device,"gridX")+","+F(device,"gridY"));
        Call(device,"TakeDamage",damage,null);
    }
    static void PlayToRescueGift(MonoBehaviour board) {
        rescueStarterObserved|=All("Plant").Any(p=>Bool(p,"isOnField")&&Int(p,"ID")==0);
        if(RescueReward(board)) {
            RequireObserved("plant_reward_arrived_through_battle_without_injected_damage",
                !report.unit_update_or_damage_called_by_probe&&rescueStarterObserved,
                "normal starter planting clicks="+rescueStarterPlacements);
            RescueAdvance(RescueStep.Award);
            return;
        }
        if(!report.os_input_calibrated) {
            if(report.calibration_attempts++>=6)throw new InvalidOperationException("Rescue GameView calibration failed");
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate rescue GameView",false);
            return;
        }
        var mouse=Find("MouseManager");
        int row=rescueStarterPlacements==1?3:4;
        if(CompletePlantHand(mouse)) {
            var config=Read(board,"boardConfig");
            var hand=Read(mouse,"plantPrefabOnHand");
            for(int x=5;x>=1;--x) {
                var grid=Call(board,"GetGrid",x,row);
                if(Live(Read(grid,"plant_common")))continue;
                if(!System.Object.Equals(Call(grid,"CanPlanting",hand),true))continue;
                if(RequestWorld((Vector3)Call(config,"GetGridCenterPosition",x,row),"plant a starter sniper in row "+row)) {
                    rescueStarterPlacements++;
                    return;
                }
            }
            return;
        }
        if(rescueStarterPlacements<3) {
            var sniper=RescueCard(0);
            if(Int(sniper,"cardState")==2&&BankPoint(sniper,out var point,out _)) {
                report.selected_plant_id=0;
                Request(point,"select the starter sniper to fight toward the gift");
                return;
            }
        }
        foreach(var sun in ((IList)Read(Read(board,"sunManager"),"suns")).OfType<Component>())
            if(Visible(sun)&&Int(sun,"movementTracks")!=4&&RequestWorld(sun.transform.position,"collect sun while fighting toward the gift"))return;
    }
    static void BeginRescueMechanism(MonoBehaviour board) {
        var map=Read(board,"map");
        int expectedScenario=rescueLevel==2?8:rescueLevel==1?0:9;
        RequireObserved("original_rescue_board_initialized",Int(board,"level")==rescueLevel&&
            Int(board,"challengeType")==1&&Int(map,"senarioState")==expectedScenario,
            "level "+F(board,"level")+" scenario "+F(map,"senarioState"));
        int slot=rescueLevel-1;
        rescueBox=RescueDevice(3,RescueBoxX[slot],RescueBoxY[slot]);
        var content=Read(rescueBox,"content");
        RequireObserved("original_box_contains_locked_plant",Int(content,"contentType")==5&&
            Int(content,"contenID")==rescuePlant&&RescueCard(rescuePlant)==null&&!RescueReward(board),
            "box "+RescueBoxX[slot]+","+RescueBoxY[slot]+" contains ID "+F(content,"contenID"));
        rescueBoardTime=Time.time;
        if(rescueLevel==2) {
            var fire=RescueDevice(9,6,8);
            rescueIce=All("Device").Where(d=>Number(d,"icePoint")>0f)
                .Select(d=>((Component)d,Number(d,"icePoint"))).ToArray();
            CheckNow("snow_stage_boots_with_campfire_and_frozen_plant",Number(rescueBox,"icePoint")>0&&
                Number(fire,"healthPoint")>0,"box ice="+F(rescueBox,"icePoint")+" campfire="+Instance(fire));
        }
        if(rescueLevel==3) {
            var tnt=RescueDevice(6,8,4);
            rescueBlastTargets=All("Device").Cast<Component>().Concat(All("Zombie"))
                .Where(t=>t!=tnt&&Number(t,"healthPoint")>0&&Vector2.Distance(t.transform.position,tnt.transform.position)<500f)
                .Select(t=>(t,Number(t,"healthPoint"))).ToArray();
            HitRescueDevice(tnt);
        }
        if(rescueLevel==2||rescueLevel==4) {
            var devices=((IList)Read(Read(board,"banks"),"cardList")).Cast<object>()
                .Select(c=>Int(c,"cardDeviceType")).ToArray();
            var expected=rescueLevel==2?new[]{5,9}:new[]{4,2};
            CheckNow("original_special_device_cards_in_bank",expected.All(devices.Contains),String.Join(",",devices));
        }
        Screenshot("rescue-"+rescueLevel+"-first-battle");
        RescueAdvance(RescueStep.Mechanism);
    }
    static void TickRescue() {
        try {
            if(InputPending()||DateTime.UtcNow.Ticks<Int64.Parse(SessionState.GetString(Next,"0"))||
                EditorApplication.timeSinceStartup<rescueNext)return;
            if(rescueStep!=RescueStep.Enter&&EditorApplication.timeSinceStartup>rescueDeadline)
                throw new TimeoutException(RescueDetail());
            if(rescueStep==RescueStep.Enter) { StartRescueProfile();return; }
            var prep=Find("PrepareUIController");
            var board=Find("Board");
            if(Bool(board,"isFailed"))throw new InvalidOperationException("A normal battle loss interrupted "+RescueDetail());
            switch(rescueStep) {
                case RescueStep.Choose:
                    if(prep==null)return;
                    Call(prep,"SeedChoose");
                    RescueAdvance(RescueStep.Confirm,.5);
                    break;
                case RescueStep.Confirm:
                    var chooser=Find("SeedChooserScreen");
                    if(chooser==null)return;
                    foreach(int id in new[]{0,4}) {
                        var card=All("Card_Choose").FirstOrDefault(c=>Int(c,"plantID")==id&&Read(c,"seedChooserScreen")!=null);
                        if(card!=null&&!Bool(card,"isChosen"))Call(card,"ChooseThis");
                    }
                    Call(chooser,"Determine");
                    RescueAdvance(RescueStep.Start,.5);
                    break;
                case RescueStep.Start:
                    Call(prep,"GameStart");
                    // Finish floating GameView layout before requesting OS input.
                    View();
                    rescueFrame=Time.frameCount+18;
                    RescueAdvance(RescueStep.AwaitBattle);
                    break;
                case RescueStep.AwaitBattle:
                    if(board==null)return;
                    var dialogue=Read(board,"dialogueManager");
                    if(Bool(dialogue,"isRunning")) {
                        Call(dialogue,"NextDialogue");
                        report.dialogue_clicks++;
                        rescueNext=EditorApplication.timeSinceStartup+.55;
                        return;
                    }
                    if(!Bool(board,"gameStart")||Bool(board,"gamePause"))return;
                    report.board_started=true;
                    BeginRescueMechanism(board);
                    break;
                case RescueStep.Mechanism:
                    if(rescueLevel==2) {
                        if(Time.time-rescueBoardTime<3f)return;
                        var melted=rescueIce.Where(t=>Live(t.Device)&&Number(t.Device,"icePoint")<t.Ice).ToArray();
                        CheckNow("active_campfire_actually_melts_nearby_ice",melted.Length>0,
                            String.Join(";",melted.Select(t=>F(t.Device,"gridX")+","+F(t.Device,"gridY")+" "+t.Ice+" -> "+F(t.Device,"icePoint"))));
                    }
                    if(rescueLevel==3) {
                        if(Time.time-rescueBoardTime<1f)return;
                        var struck=rescueBlastTargets.Where(t=>!Live(t.Unit)||Number(t.Unit,"healthPoint")<t.Health).ToArray();
                        CheckNow("tnt_blast_affects_nearby_units",struck.Length>0,
                            String.Join(";",struck.Select(t=>Instance(t.Unit)+" "+t.Health+" -> "+F(t.Unit,"healthPoint"))));
                    }
                    RescueAdvance(RescueStep.BreakBox);
                    break;
                case RescueStep.BreakBox:
                    if(RescueNatural) { RescueAdvance(RescueStep.PlayToGift);return; }
                    if(Live(rescueBox)&&!Bool(rescueBox,"broken"))HitRescueDevice(rescueBox);
                    Screenshot("rescue-"+rescueLevel+"-gift-hit");
                    RescueAdvance(RescueStep.Award);
                    break;
                case RescueStep.PlayToGift:
                    PlayToRescueGift(board);
                    break;
                case RescueStep.Award:
                    if(!RescueReward(board)||RescueCard(rescuePlant)==null)return;
                    RequireObserved("rescue_reward_reaches_live_card_bank_mid_level",
                        !Bool(board,"isFinished")&&!RescueHasPlant(CurrentSave(),rescuePlant),"ID "+rescuePlant);
                    report.bank_card_instance=Instance(RescueCard(rescuePlant));
                    ObserveBank();
                    Screenshot("rescue-"+rescueLevel+"-new-card");
                    RescueAdvance(RescueStep.TakeCard);
                    break;
                case RescueStep.TakeCard:
                    if(Time.frameCount<rescueFrame)return;
                    if(!report.os_input_calibrated) {
                        if(report.calibration_attempts++>=6)throw new InvalidOperationException("Rescue GameView calibration failed");
                        Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate rescue GameView",false);
                        return;
                    }
                    var awarded=RescueCard(rescuePlant);
                    if(Int(awarded,"cardState")!=2) {
                        var sun=Read(Read(board,"sunManager"),"suns") as IList;
                        if(sun!=null)foreach(var s in sun.OfType<Component>()) {
                            if(!Visible(s)||Int(s,"movementTracks")==4)continue;
                            if(RescueSkillDiagnostic&&rescueSunClicks>=2) {
                                Event("CONTROLLED_LIVE_SUN_PICKUP_CALLBACK",Instance(s),0,0,"value="+F(s,"value"));
                                Call(s,"Click",Find("MouseManager"));
                                return;
                            }
                            if(RequestWorld(s.transform.position,"collect live sun for rescued plant")) {
                                rescueSunClicks++;
                                return;
                            }
                        }
                        return;
                    }
                    if(!BankPoint(awarded,out var cardPoint,out var cardDetail))
                        throw new InvalidOperationException(cardDetail);
                    report.selected_plant_id=rescuePlant;
                    rescueSunBefore=Int(Read(board,"sunManager"),"sunPoint");
                    Request(cardPoint,"take rescued plant ID "+rescuePlant+" from the live card bank");
                    RescueAdvance(RescueStep.Place,.3);
                    break;
                case RescueStep.Place:
                    var mouse=Find("MouseManager");
                    if(!CompletePlantHand(mouse)) {
                        if(++rescueInputRetries>2)throw new InvalidOperationException("Rescued card did not enter the hand");
                        RescueAdvance(RescueStep.TakeCard);
                        return;
                    }
                    if(rescueLevel==4) {
                        var noPlant=All("Device").First(d=>Int(d,"ID")==8);
                        var grid=Call(board,"GetGrid",Int(noPlant,"gridX"),Int(noPlant,"gridY"));
                        CheckNow("prohibition_tile_refuses_the_rescued_plant",
                            System.Object.Equals(Call(grid,"CanPlanting",Read(mouse,"plantPrefabOnHand")),false),
                            "grid "+F(noPlant,"gridX")+","+F(noPlant,"gridY"));
                    }
                    report.planting_attempts++;
                    Request(PlantingPoint(),"place the rescued plant in a legal grass cell");
                    RescueAdvance(RescueStep.UseSkill,.4);
                    break;
                case RescueStep.UseSkill:
                    rescuedUnit=All("Plant").FirstOrDefault(p=>Bool(p,"isOnField")&&Int(p,"ID")==rescuePlant);
                    if(rescuedUnit==null)return;
                    if(!report.plant_on_field_observed) {
                        report.plant_on_field_observed=true;
                        int balance=Int(Read(board,"sunManager"),"sunPoint");
                        RequireObserved("rescued_plant_is_placed_and_sun_is_charged",balance<rescueSunBefore,
                            "ID "+rescuePlant+" sun "+rescueSunBefore+" -> "+balance);
                        Screenshot("rescue-"+rescueLevel+"-planted");
                    }
                    var skill=Read(rescuedUnit,"skill");
                    if(skill==null||!Bool(skill,"unlock"))return;
                    if(Int(skill,"ChargeType")==3) {
                        var buffs=Read(rescuedUnit,"buffManager");
                        // The armor/defense labels are stat keys, not buff names.
                        float armor=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"Arm"),CultureInfo.InvariantCulture);
                        float defense=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"Def"),CultureInfo.InvariantCulture);
                        if(armor<=0||defense<=0||!Bool(rescuedUnit,"skillOngoing"))return;
                        RequireObserved("rescued_plant_passive_skill_applies_armor_and_defense",true,
                            "ID "+rescuePlant+" armor increment="+armor+" defense increment="+defense);
                        FinishRescue();
                        return;
                    }
                    if(Bool(rescuedUnit,"skillOngoing"))return;
                    if(RescueSkillDiagnostic&&rescueLevel==3&&Int(skill,"chargedLayer")==0) {
                        float elapsed=Number(skill,"maxChargeTicking")-Number(skill,"chargeTicking")+.1f;
                        Call(rescuedUnit,"SkillTryCharging",elapsed);
                        RequireObserved("controlled_elapsed_interval_reaches_normal_charge_transition",
                            Int(skill,"chargedLayer")>0,"elapsed input="+elapsed);
                    }
                    rescueCharge=Int(skill,"chargedLayer");
                    if(rescueCharge<1&&Int(skill,"ChargeType")!=3)return;
                    rescueWasOngoing=Bool(rescuedUnit,"skillOngoing");
                    rescueSkillUses=Int(rescuedUnit,"numOfSkillBeenUsed");
                    rescueWasSuper=Bool(rescuedUnit,"supperHit");
                    if(!Bool(board,"onDetailPage")) {
                        Call(board,"Unfold_DetailPage",rescuedUnit,true);
                        rescueNext=EditorApplication.timeSinceStartup+.75;
                        return;
                    }
                    var button=Callback("Trigger_PlantSkill","Plant_DetaiPage");
                    if(button==null)return;
                    var icon=UiPoint(button);
                    bool settled=previousSkillButtonPoint.HasValue&&Vector2.Distance(icon,previousSkillButtonPoint.Value)<2f;
                    previousSkillButtonPoint=icon;
                    if(!settled)return;
                    rescueSkillClicks++;
                    bool key=RescueSkillDiagnostic&&rescueSkillClicks==3;
                    Request(icon,key?"press the original F skill shortcut":"press the rescued plant's skill button",skillKey:key);
                    RescueAdvance(RescueStep.ObserveSkill,rescueLevel==3?.25:1.0);
                    break;
                case RescueStep.ObserveSkill:
                    var activeSkill=Read(rescuedUnit,"skill");
                    var mouseNow=Find("MouseManager");
                    if(Instance(Read(mouseNow,"skillOnHandOwnerPlant"))==Instance(rescuedUnit)) {
                        var target=SkillTarget(rescuedUnit,out var targetPoint);
                        if(target==null)return;
                        Request(targetPoint,"aim the rescued plant's skill at a live target");
                        return;
                    }
                    int layers=Int(activeSkill,"chargedLayer");
                    bool ongoing=Bool(rescuedUnit,"skillOngoing"),super=Bool(rescuedUnit,"supperHit");
                    int uses=Int(rescuedUnit,"numOfSkillBeenUsed");
                    if(uses<=rescueSkillUses&&layers>=rescueCharge&&ongoing==rescueWasOngoing&&super==rescueWasSuper) {
                        if(rescueSkillClicks<3) { RescueAdvance(RescueStep.UseSkill);return; }
                        throw new InvalidOperationException("The charged skill did not commit after three inputs on the settled detail page");
                    }
                    CheckNow("rescued_plant_skill_commits_after_actual_input",true,
                        "ID "+rescuePlant+" skill="+F(activeSkill,"ID")+" layers "+rescueCharge+" -> "+layers+
                        " uses "+rescueSkillUses+" -> "+uses+" ongoing="+ongoing+" super="+super);
                    report.skill_shots++;
                    if(RescueSkillDiagnostic) { RescueAdvance(RescueStep.ObserveEffect);return; }
                    FinishRescue();
                    break;
                case RescueStep.ObserveEffect:
                    if(rescueLevel==3) {
                        var buffs=Read(rescuedUnit,"buffManager");
                        float attack=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"Atk"),CultureInfo.InvariantCulture);
                        float speed=Convert.ToSingle(Call(buffs,"GetIncrement",1f,"As"),CultureInfo.InvariantCulture);
                        if(attack<=0||speed<=0)return;
                        CheckNow("chomper_skill_changes_attack_and_speed",true,"attack increment="+attack+" speed increment="+speed);
                    } else {
                        var arrows=All("Projectile").Where(p=>Int(p,"ID")==25&&
                            ReferenceEquals(Read(p,"origin_Plant"),rescuedUnit)&&Read(p,"damage")!=null&&
                            Number(Read(p,"damage"),"penetrationVigour")>=40f).ToArray();
                        if(arrows.Length<2)return;
                        CheckNow("crossbow_skill_fires_two_powered_bolts",true,"powered arrows="+arrows.Length);
                    }
                    FinishRescue();
                    break;
            }
        } catch(Exception ex) {
            while(ex is System.Reflection.TargetInvocationException&&ex.InnerException!=null)ex=ex.InnerException;
            Log("Rescue audit stopped: "+ex.Message,ex.ToString(),LogType.Error);
            CheckNow("rescue_audit_state_at_stop",false,RescueDetail());
            Screenshot("rescue-"+rescueLevel+"-stopped");
            Finish(false,"RESCUE_ISSUES_RETAINED");
        }
    }
    static void FinishRescue() {
        Screenshot("rescue-"+rescueLevel+"-skill");
        bool pass=report.runtime_errors.Count==0&&report.checks.Where(c=>!c.name.StartsWith("os_click_observed_")).All(c=>c.pass);
        Finish(pass,pass?"RESCUE_MID_LEVEL_CHAIN_OBSERVED":"RESCUE_MECHANISM_ISSUES_RETAINED");
    }
}
