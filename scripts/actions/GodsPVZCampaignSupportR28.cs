using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using UnityEngine;

public static partial class GodsPVZGameplayAuditR28
{
    static bool SupportCampaign => DesktopPlay &&
        (CampaignCase=="natural_campaign_support_3"||CampaignCase=="natural_campaign_support_4"||
            CampaignCase=="natural_campaign_support_5"||CampaignCase=="natural_campaign_support_6"||
            CampaignCase=="natural_campaign_support_7"||SupportCampaignSleet||RainSniperShortProbe||QuickWinGridProbe);
    static bool SupportCampaignSleet => DesktopPlay&&CampaignCase=="natural_campaign_support_8";
    static bool QuickWinGridProbe => DesktopPlay&&CampaignCase=="natural_campaign_support_6_grid";
    static bool SupportCampaignQuickWin => SupportCampaign&&CampaignLevel==6;
    static bool SupportCampaignLevelFour => SupportCampaign&&CampaignLevel==4;
    static bool SupportCampaignLongRoad => SupportCampaign&&CampaignLevel==5;
    static bool SupportCampaignWithCherry => SupportCampaign&&CampaignLevel>=4;

    static void RestoreSupportReplayReward(object save)
    {
        if(!SupportCampaignLevelFour||RescueHasPlant(save,2))return;
        // Adventure 3 gives the Cherry Blaster as a first-clear reward.
        ((IList)Read(save,"plantSaves")).Add(Call(MenuSaves(),"InitializeNewPlantSave",2,0,1,1));
        Event("SUPPORT_REPLAY_FIRST_CLEAR_REWARD",0,0,0,"Adventure 3 reward: Cherry Blaster, level 1, order 0, skill rank 1");
    }
    enum CampaignSupportStep { Pause, Help, Claim, Back, Resume, Done }
    static CampaignSupportStep campaignSupportStep;
    static int campaignSupportBoard;
    static readonly HashSet<int> campaignVerifiedSkills=new HashSet<int>();

    static void EnterSupportReplay()
    {
        var entry=TypeNamed("GlobalStaticVars").GetMethods(BF)
            .Single(m=>m.IsStatic&&m.Name=="EnterBoard"&&m.GetParameters().Length==3);
        entry.Invoke(null,new object[]{Enum.Parse(entry.GetParameters()[0].ParameterType,"Adventure"),CampaignLevel,null});
    }

    static bool ClaimCampaignSupport(MonoBehaviour board)
    {
        if(!SupportCampaign||QuickWinGridProbe)return false;
        if(campaignSupportBoard!=Instance(board)) {
            campaignSupportBoard=Instance(board);
            campaignSupportStep=CampaignSupportStep.Pause;
        }
        switch(campaignSupportStep) {
            case CampaignSupportStep.Pause:
                if(!Bool(board,"gameStart")||Bool(board,"gamePause"))return false;
                Click("ButtonDown_Menu","Board","pause to claim the game's Starfruit support");
                break;
            case CampaignSupportStep.Help:
                if(!Bool(board,"gamePause"))return true;
                Click("ChangePart","OptionsMenu_UIController","open Help in the paused live battle");
                break;
            case CampaignSupportStep.Claim:
                var options=Find("OptionsMenu_UIController");
                if(!Visible(Read(options,"helpPart")))return true;
                var preview=Read(options,"supportCard");
                RequireObserved("campaign_starfruit_support_available",Visible(Read(options,"supportPart"))&&
                    Int(preview,"plantID")==SwordSupportId,"progress="+report.save_level_before+" plant="+F(preview,"plantID"));
                Screenshot("campaign-support-in-help");
                Click("Support","OptionsMenu_UIController","claim the original Sword Immortal Starfruit");
                break;
            case CampaignSupportStep.Back:
                var card=SupportCardOnBank();
                RequireObserved("campaign_starfruit_awarded_once",Bool(board,"plantSupport")&&card!=null,
                    "original support card="+Instance(card)+" sun price="+F(card,"sunPrice"));
                Click("ChangePart","OptionsMenu_UIController","return from Help after claiming support");
                break;
            case CampaignSupportStep.Resume:
                if(Visible(Read(Find("OptionsMenu_UIController"),"helpPart")))return true;
                Click("GameContinue_menu","Board","resume the original level");
                break;
            case CampaignSupportStep.Done:
                return false;
        }
        campaignSupportStep++;
        return true;
    }

    sealed class CampaignSkillEffect
    {
        public Component Source, Target, Shell;
        public int Sequence, Uses, PreviousLayers;
        public float Requested, Fired, CallbackValue, Health, Armor;
        public bool CallbackMatches, ProductObserved, DamageObserved;
        public HashSet<int> ExistingProducts;
    }

    static readonly Dictionary<int,CampaignSkillEffect> campaignEffects=new Dictionary<int,CampaignSkillEffect>();
    static IDictionary campaignSkillFunctions;
    static readonly int[] AuditedOwnPlantIds={0,1,4};

    static void InstallCampaignSkillObservers()
    {
        var table=(IDictionary)TypeNamed("SkillManager").GetField("dictionary_Function",BF).GetValue(null);
        if(ReferenceEquals(table,campaignSkillFunctions))return;
        campaignSkillFunctions=table;
        var ids=SupportCampaignWithCherry?new[]{1,4,7,13}:new[]{1,4,13};
        foreach(int id in ids) {
            var original=(Delegate)table[id];
            var callbackType=original.GetType();
            var args=callbackType.GetMethod("Invoke").GetParameters().Select(p=>Expression.Parameter(p.ParameterType,p.Name)).ToArray();
            var observe=typeof(GodsPVZGameplayAuditR28).GetMethod(nameof(ObserveCampaignSkillCallback),BF);
            var measure=typeof(GodsPVZGameplayAuditR28).GetMethod(nameof(CampaignSkillValue),BF);
            var source=Expression.Convert(args[0],typeof(Component));
            var target=Expression.Convert(args[1],typeof(Component));
            var damage=Expression.Convert(args[3],typeof(object));
            var invoke=Expression.Invoke(Expression.Constant(original,callbackType),args);
            Expression body;
            if(id==7) {
                var before=Expression.Variable(typeof(HashSet<int>),"previousShots");
                var snapshot=typeof(GodsPVZGameplayAuditR28).GetMethod(nameof(CherrySkillProjectileIds),BF);
                var confirm=typeof(GodsPVZGameplayAuditR28).GetMethod(nameof(ObserveCherrySkillProjectiles),BF);
                body=Expression.Block(new[]{before},
                    Expression.Assign(before,Expression.Call(snapshot,source)),invoke,
                    Expression.Call(confirm,source,before));
            } else {
                var before=Expression.Variable(typeof(float),"before");
                body=Expression.Block(new[]{before},
                    Expression.Assign(before,Expression.Call(measure,source,damage)),invoke,
                    Expression.Call(observe,source,target,damage,before));
            }
            table[id]=Expression.Lambda(callbackType,body,args).Compile();
        }
    }

    static IEnumerable<MonoBehaviour> CherrySkillProjectiles(Component source) =>
        All("Projectile").Where(p=>Instance(Read(p,"origin_Plant"))==Instance(source)&&
            (Int(p,"ID")==10||Int(p,"ID")==11));

    static HashSet<int> CherrySkillProjectileIds(Component source) =>
        new HashSet<int>(CherrySkillProjectiles(source).Select(Instance));

    static void ObserveCherrySkillProjectiles(Component source,HashSet<int> previous)
    {
        var shots=CherrySkillProjectiles(source).Where(p=>!previous.Contains(Instance(p))).ToArray();
        bool left=false,right=false;
        foreach(var shot in shots) {
            int type=Int(shot,"ID");
            var speed=(Vector3)Read(shot,"speed");
            float damage=Number(Read(shot,"damage"),"damagePoint");
            left|=type==10&&speed.x<0&&damage>0;
            right|=type==11&&speed.x>0&&damage>0;
            Event("CAMPAIGN_CHERRY_SKILL_PROJECTILE",Instance(shot),Instance(source),0,
                "type="+type+" speed_x="+speed.x+" damage="+damage+" skill_factor="+
                ((float[])Read(Read(source,"skill"),"value_float"))[0]);
        }
        if(left&&right&&shots.Length==2&&campaignVerifiedSkills.Add(2))
            Screenshot("own-skill-2-verified");
    }

    static float CampaignSkillValue(Component source,object damage) =>
        Int(source,"ID")==1?Number(source,"attackIntervalCountdown"):Number(damage,"damagePoint");

    static void TrackCampaignSkillEffect(Component source,Component target)
    {
        if(!SupportCampaign||!AuditedOwnPlantIds.Contains(Int(source,"ID")))return;
        int id=Instance(source);
        if(campaignEffects.ContainsKey(id))return;
        campaignEffects[id]=new CampaignSkillEffect {
            Source=source, Target=target, Sequence=report.last_input_sequence+1,
            Uses=Int(source,"numOfSkillBeenUsed"), PreviousLayers=Int(Read(source,"skill"),"chargedLayer"),
            Requested=Time.time, Fired=-1,
            Health=Number(target,"healthPoint"), Armor=SupportArmor(target),
            ExistingProducts=new HashSet<int>(All(Int(source,"ID")==1?"Project":"Projectile").Select(Instance))
        };
    }

    static void ObserveCampaignSkillCallback(Component plant,Component zombie,object damage,float before)
    {
        if(!campaignEffects.TryGetValue(Instance(plant),out var effect))return;
        int id=Int(plant,"ID");
        var values=(float[])Read(Read(plant,"skill"),"value_float");
        float expected=id==1?2.4f/(values[0]-2f):before*values[0];
        float actual=CampaignSkillValue(plant,damage);
        bool matched=Mathf.Abs(expected-actual)<.01f&&(id==1||before>0f);
        effect.CallbackMatches|=matched;
        effect.CallbackValue=actual;
        if(id==0&&Live(zombie)) {
            effect.Target=zombie;
            effect.Health=Number(zombie,"healthPoint");
            effect.Armor=SupportArmor(zombie);
        }
        Event("CAMPAIGN_SKILL_ORIGINAL_CALLBACK",Instance(plant),Instance(plant),Instance(zombie),
            "input="+effect.Sequence+" plant="+id+" before="+before+" expected="+expected+" actual="+actual+" match="+matched);
    }

    static void ObserveCampaignOwnSkills()
    {
        InstallCampaignSkillObservers();
        foreach(var item in campaignEffects.ToArray()) {
            var effect=item.Value;
            var source=effect.Source;
            int id=Int(source,"ID");
            if(effect.Fired<0&&Int(source,"numOfSkillBeenUsed")>effect.Uses) {
                effect.Fired=Time.time;
                Event("CAMPAIGN_OWN_SKILL_CAST",item.Key,item.Key,Instance(effect.Target),
                    "input="+effect.Sequence+" plant="+id+" uses="+effect.Uses+"->"+Int(source,"numOfSkillBeenUsed")+
                    " layers="+effect.PreviousLayers+"->"+Int(Read(source,"skill"),"chargedLayer"));
            }
            if(effect.Fired>=0) {
                if(id==1&&effect.CallbackMatches&&!effect.ProductObserved) {
                    var sun=All("Project").FirstOrDefault(p=>F(p,"projectType")=="Sun"&&Int(p,"ID")==0&&
                        Int(p,"value")==Mathf.FloorToInt(Number(source,"attackPoint"))&&
                        Vector2.Distance(source.transform.position,p.transform.position)<150f&&
                        !effect.ExistingProducts.Contains(Instance(p)));
                    if(sun!=null) {
                        effect.ProductObserved=true;
                        Event("CAMPAIGN_SKILL_SUN_PRODUCED",Instance(sun),item.Key,0,
                            "input="+effect.Sequence+" value="+F(sun,"value")+" active_interval="+effect.CallbackValue);
                    }
                }
                if(id==4&&effect.CallbackMatches&&!effect.ProductObserved) {
                    var shell=All("Projectile").FirstOrDefault(p=>Int(p,"ID")==15&&Instance(Read(p,"origin_Plant"))==item.Key&&
                        !effect.ExistingProducts.Contains(Instance(p))&&
                        Mathf.Abs(Number(Read(p,"damage"),"damagePoint")-effect.CallbackValue)<.01f);
                    if(shell!=null) {
                        effect.Shell=shell;
                        effect.ProductObserved=true;
                        Event("CAMPAIGN_SKILL_MORTAR_SHELL",Instance(shell),item.Key,Instance(effect.Target),
                            "input="+effect.Sequence+" damage="+effect.CallbackValue+" destination="+F(source,"targetPosition"));
                    }
                }
                if(effect.CallbackMatches&&!ReferenceEquals(effect.Target,null)&&
                    (!Live(effect.Target)||Number(effect.Target,"healthPoint")<effect.Health||SupportArmor(effect.Target)<effect.Armor)) {
                    if(!effect.DamageObserved)
                        Event("CAMPAIGN_SKILL_TARGET_HEALTH_CHANGE",Instance(effect.Target),item.Key,Instance(effect.Target),
                            "input="+effect.Sequence+" plant="+id+" hp before="+effect.Health+" armor before="+effect.Armor+
                            " after "+CombatHealth(effect.Target));
                    effect.DamageObserved=true;
                }
                bool verified=effect.CallbackMatches&&(id==0?effect.DamageObserved:id==1?effect.ProductObserved:
                    effect.ProductObserved&&effect.DamageObserved&&!Visible(effect.Shell));
                if(verified) {
                    if(campaignVerifiedSkills.Add(id))Screenshot("own-skill-"+id+"-verified");
                    campaignEffects.Remove(item.Key);
                    continue;
                }
            }
            if((effect.Fired<0&&Time.time-effect.Requested>2f)||(effect.Fired>=0&&Time.time-effect.Fired>8f))
                campaignEffects.Remove(item.Key);
        }
    }

    static void ObserveLongRoadStart(MonoBehaviour board)
    {
        var roadblocks=All("Device").Where(d=>Int(d,"ID")==4&&Int(d,"gridX")==3).ToArray();
        bool authoredRows=new[]{1,2}.All(row=>roadblocks.Any(d=>Int(d,"gridY")==row&&F(d,"camp")=="plant"));
        CheckNow("long_road_original_plant_roadblocks",authoredRows&&roadblocks.Length==2,
            String.Join(", ",roadblocks.Select(d=>"("+Int(d,"gridX")+","+Int(d,"gridY")+") health="+
                F(d,"healthPoint")+" armor="+F(d,"defensePoint")+" camp="+F(d,"camp"))));
        var manager=Read(board,"enemyManager");
        CheckNow("long_road_original_wave_plan",Int(manager,"flagsNum")==2&&Int(manager,"wavesNum")==20,
            "flags="+F(manager,"flagsNum")+" waves="+F(manager,"wavesNum"));
        Screenshot("long-road-start");
    }

    static int quickWinPlantingBoard;
    static bool quickWinPlantingRule, quickWinPairedPeas;
    static Dictionary<int,(int Source,float X)> quickWinPeas=new Dictionary<int,(int,float)>();
    static readonly Dictionary<int,(int Projectile,float Seconds)> quickWinLastPea=
        new Dictionary<int,(int,float)>();

    static void ObserveQuickWinStart()
    {
        var devices=All("Device");
        var bans=devices.Where(d=>Int(d,"ID")==7).ToArray();
        var roadblocks=devices.Where(d=>Int(d,"ID")==4).ToArray();
        bool pairedRows=new[]{1,5}.All(row=>Enumerable.Range(1,6).All(column=>
            bans.Any(d=>Int(d,"gridX")==column&&Int(d,"gridY")==row&&
                F(d,"camp")== (row==1?"none":"plant"))));
        bool originalRoadblocks= new[]{1,5}.All(row=>roadblocks.Any(d=>
            Int(d,"gridX")==7&&Int(d,"gridY")==row&&F(d,"camp")=="plant"));
        CheckNow("quick_win_authored_outer_lanes",
            pairedRows&&originalRoadblocks&&bans.Length==12&&roadblocks.Length==2,
            "no-plant devices="+bans.Length+" roadblocks="+roadblocks.Length);
        Screenshot("quick-win-map");
    }

    static void ObserveQuickWinPlantingRule(MonoBehaviour board,object hand,int x,int row)
    {
        if(quickWinPlantingBoard==Instance(board))return;
        quickWinPlantingBoard=Instance(board);
        var bans=All("Device").Where(d=>Int(d,"ID")==7);
        var blocked=bans.Count(d=>Equals(Call(Call(board,"GetGrid",Int(d,"gridX"),Int(d,"gridY")),
            "CanPlanting",hand),false));
        bool allowed=Equals(Call(Call(board,"GetGrid",x,row),"CanPlanting",hand),true);
        quickWinPlantingRule|=blocked==12&&allowed;
        Event("QUICK_WIN_PLANTING_RULE_OBSERVED",Instance(board),Instance(hand),0,
            "blocked="+blocked+" valid control ("+x+","+row+")="+allowed);
    }

    enum QuickWinGridStep { TakeCard, ObserveBlockedClick, ObserveLegalPlant }
    static QuickWinGridStep quickWinGridStep;
    static int quickWinSunBeforeClick,quickWinBlockedSequence;

    static bool TryQuickWinGridProbe(MonoBehaviour board,MonoBehaviour mouse)
    {
        if(!QuickWinGridProbe)return false;
        int sun=Int(Read(board,"sunManager"),"sunPoint");
        if(quickWinGridStep==QuickWinGridStep.TakeCard) {
            if(!CompletePlantHand(mouse))return false;
            var hand=Read(mouse,"plantPrefabOnHand");
            ObserveQuickWinPlantingRule(board,hand,campaignPlantColumn,campaignPlantRow);
            var config=Read(board,"boardConfig");
            var forbidden=(Vector3)Call(config,"GetGridCenterPosition",2,1);
            if(!ScreenPoint(forbidden,out var point))throw new InvalidOperationException("Forbidden cell is outside the battle viewport");
            quickWinSunBeforeClick=sun;
            quickWinBlockedSequence=report.last_input_sequence+1;
            quickWinGridStep=QuickWinGridStep.ObserveBlockedClick;
            Request(point,"try to plant in the original forbidden cell (2,1)");
            return true;
        }
        if(quickWinGridStep==QuickWinGridStep.ObserveBlockedClick) {
            var click=report.input_observations.Single(o=>o.sequence==quickWinBlockedSequence);
            var banned=Call(board,"GetGrid",2,1);
            bool untouched=Int(mouse,"GridX")==2&&Int(mouse,"GridY")==1&&
                !Live(Read(banned,"plant_common"))&&sun==quickWinSunBeforeClick;
            CheckNow("quick_win_forbidden_click_rejected",
                click.coordinate_match&&click.button_seen&&untouched,"grid=(2,1) sun="+quickWinSunBeforeClick+" -> "+sun);
            Screenshot("quick-win-forbidden-click");
            quickWinGridStep=QuickWinGridStep.ObserveLegalPlant;
            return false;
        }
        var planted=All("Plant").FirstOrDefault(p=>Bool(p,"isOnField"));
        if(planted==null)return false;
        CheckNow("quick_win_legal_grass_click_accepted",Int(planted,"GridX")==campaignPlantColumn&&
            Int(planted,"GridY")==campaignPlantRow&&sun<quickWinSunBeforeClick,
            "grid=("+Int(planted,"GridX")+","+Int(planted,"GridY")+") sun="+quickWinSunBeforeClick+" -> "+sun);
        CheckNow("quick_win_all_twelve_forbidden_cells_rejected",quickWinPlantingRule,
            "original eligibility check with the live plant from the card bank");
        Screenshot("quick-win-legal-plant");
        bool passed=report.checks.All(c=>c.pass||c.name.StartsWith("os_click_observed_",StringComparison.Ordinal))
            &&report.runtime_errors.Count==0;
        Finish(passed,passed?"QUICK_WIN_GRID_DEVICE_FIX_VERIFIED":"QUICK_WIN_GRID_DEVICE_FIX_FAILED");
        return true;
    }

    static void ObserveQuickWinPeas()
    {
        var active=new Dictionary<int,(int Source,float X)>();
        foreach(var projectile in All("Projectile")) {
            var shooter=Read(projectile,"origin_Zombie")as Component;
            if(Int(projectile,"ID")!=0||Int(shooter,"ID")!=8)continue;
            var speed=(Vector3)Read(projectile,"speed");
            if(speed.x>=0)continue;
            int shot=Instance(projectile),source=Instance(shooter);
            float x=Number(projectile,"fX");
            active[shot]=(source,x);
            if(quickWinPeas.TryGetValue(shot,out var old)&&old.Source==source&&x<=old.X)continue;
            Event("QUICK_WIN_DOUBLE_PEA_LAUNCH",shot,0,source,
                "shooter="+source+" seconds="+Time.time+" speed_x="+speed.x+
                " damage="+F(Read(projectile,"damage"),"damagePoint"));
            if(quickWinLastPea.TryGetValue(source,out var previous)&&previous.Projectile!=shot&&
                Time.time-previous.Seconds<=.9f) {
                Event("QUICK_WIN_DOUBLE_PEA_PAIR",shot,0,source,
                    "first="+previous.Projectile+" second="+shot+" gap_seconds="+(Time.time-previous.Seconds));
                if(!quickWinPairedPeas)Screenshot("quick-win-double-pea-pair");
                quickWinPairedPeas=true;
            }
            quickWinLastPea[source]=(shot,Time.time);
        }
        quickWinPeas=active;
    }

    static void CheckSupportReplayOutcome()
    {
        CheckNow("support_replay_won",report.whole_level_completed&&report.settlement_observed&&
            report.level==CampaignLevel,"original level="+report.level+" won="+report.whole_level_completed);
        CheckNow("support_used_on_live_board",report.planted_plant_ids.Contains(SwordSupportId),
            "planted="+String.Join(",",report.planted_plant_ids));
        foreach(int id in AuditedOwnPlantIds)
            CheckNow("own_skill_effect_observed_"+id,campaignVerifiedSkills.Contains(id),
                "plant="+id+" cast and original callback effect observed");
        if(SupportCampaignWithCherry)
            CheckNow("cherry_blaster_skill_emitted_both_directions",campaignVerifiedSkills.Contains(2),
                "original skill callback emitted a new left and right projectile owned by the live Cherry Blaster");
        if(CampaignCase=="natural_campaign_support_7") {
            CheckNow("support_7_earned_progress_persisted",
                report.save_level_before==8&&report.save_level_after==9&&report.disk_save_level==9,
                "original checkpoint="+report.save_level_before+" live progress="+report.save_level_after+
                " disk progress="+report.disk_save_level);
        }
        if(SupportCampaignSleet) {
            CheckNow("support_8_earned_progress_persisted",report.save_level_before==9&&report.save_level_after==10&&report.disk_save_level==10,
                "input="+report.save_level_before+" live="+report.save_level_after+" disk="+report.disk_save_level);
            CheckNow("sleet_distinct_live_plant_types",sleetDuplicateSamples==0,"duplicate live type samples="+sleetDuplicateSamples);
        }
        if(SupportCampaignQuickWin) {
            CheckNow("quick_win_forbidden_cells_reject_planting",quickWinPlantingRule,
                "live plant in hand: all 12 forbidden cells denied; a legal cell allowed");
            CheckNow("quick_win_double_peashooter_emits_two_peas",quickWinPairedPeas,
                "two distinct left-moving peas from one double peashooter in the same burst");
        }
    }
}
