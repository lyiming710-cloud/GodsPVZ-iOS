using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static partial class GodsPVZGameplayAuditR28
{
    const string CampaignName="R28-Natural-Campaign";
    static bool NaturalCampaign => DesktopPlay &&
        (CampaignCase=="natural_campaign_1_4"||CampaignCase=="natural_campaign_resume_2"||CampaignCase=="natural_campaign_resume_3"||SniperProbe||SupportCampaign||EarnedRescue);
    static bool EarnedRescue => DesktopPlay&&CampaignCase=="natural_campaign_earned_rescue";
    static bool EarnedRescueResume => EarnedRescue && Int(SavedPlant(CurrentSave(),0),"level")==18 && Int(SavedPlant(CurrentSave(),4),"level")==10 && Int(SavedPlant(CurrentSave(),2),"level")==8;
    static bool RescueSniperRecording => EarnedRescue&&Environment.GetEnvironmentVariable("GODSPVZ_RECORD_SNIPER")=="1";
    static bool SniperTelemetry => SniperProbe||RescueSniperRecording;
    static bool SniperProbe => DesktopPlay && CampaignCase=="natural_campaign_sniper_probe";
    static string CampaignCase => Environment.GetEnvironmentVariable("GODSPVZ_MENU_CASES");
    static int CampaignLevel => int.Parse(Environment.GetEnvironmentVariable("GODSPVZ_CAMPAIGN_LEVEL"));
    static int campaignNameStep, campaignPlantColumn, campaignPlantRow, campaignUpgradeStep;
    static int rejectedSkillPlant;
    static float rejectedSkillUntil;
    static GameObject campaignSaveInput;

    static bool CreateCampaignProfile()
    {
        // The detached GameView finishes resizing after the first Play Mode frames.
        if(Time.frameCount<20)return false;
        if(!report.os_input_calibrated) {
            if(report.calibration_attempts++>=3)
                throw new InvalidOperationException("GameView OS-input calibration failed before profile creation");
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"calibrate GameView before entering the profile name",click:false);
            return false;
        }
        if(CurrentSave()!=null)return true;
        // Reuse the normal new-profile prompt, including the user's text input.
        if(campaignNameStep==0) {
            campaignSaveInput=MenuAt("/InputField (TMP)");
            if(campaignSaveInput==null)return false;
            Request(UiPoint(campaignSaveInput),"focus the normal new profile name field");
        }else if(campaignNameStep==1) {
            Request(UiPoint(campaignSaveInput),"type the new profile name",click:false,text:CampaignName);
        }else if(campaignNameStep==2) {
            Click("Yes","Window_I","create the named profile using the visible confirmation");
        }else return false;
        campaignNameStep++;
        return false;
    }

    static void ReadCampaignEntry()
    {
        var save=CurrentSave();
        report.player_name=F(save,"playerName");
        report.save_level_before=Int(save,"adventureLevel");
        int expectedProgress=EarnedRescue?10:SupportCampaign?(CampaignLevel>=5?CampaignLevel+1:5):CampaignLevel;
        RequireObserved(SupportCampaign?"support_replay_profile_loaded":"normal_campaign_progression",
            report.player_name==CampaignName&&report.save_level_before==expectedProgress,
            "player="+report.player_name+" unlocked="+report.save_level_before+" expected="+expectedProgress);
        RestoreSupportReplayReward(save);
        var config=Path.Combine(Application.streamingAssetsPath,EarnedRescue?"jsons/BoardData/Config/Rescue":"jsons/BoardData/Config/Adventure",CampaignLevel+".json");
        report.original_config_sha256=Sha(config);
    }

    static void LoadEarnedCampaignCheckpoint()
    {
        string checkpoint=Environment.GetEnvironmentVariable("GODSPVZ_CAMPAIGN_EARNED_CHECKPOINT");
        if(!NaturalCampaign||String.IsNullOrEmpty(checkpoint))return;
        Directory.CreateDirectory(Application.persistentDataPath);
        File.Copy(checkpoint,Path.Combine(Application.persistentDataPath,"PlayerSaves.json"));
    }

    static bool CampaignUpgradeBeforeEntry => (EarnedRescue&&!EarnedRescueResume)||CampaignLevel==2||
        (CampaignLevel==3&&(CampaignCase=="natural_campaign_resume_3"||SniperProbe||SupportCampaign))||
        SupportCampaignLevelFour;

    static Action[] CampaignUpgrades()
    {
        var actions=new List<Action> {
            Tap("AlmanacOnclick","MainUIController"), Tap("OpenPlantHome","AlmanacUIController"),
            ()=>MenuPoint(AlmanacCard(0).gameObject,"open the saved sniper in the plant almanac")
        };
        int upgrades=CampaignLevel==2?2:1;
        int expected=CampaignLevel==2?3:4;
        for(int i=0;i<upgrades;i++) {
            actions.Add(PathTap("/LvUp/LevelSelector/NextLevel"));
            actions.Add(Tap("Button_LevelUp","Almanac_PlantDetail"));
        }
        actions.Add(()=> {
            int level=Int(SavedPlant(CurrentSave(),0),"level");
            RequireObserved("sniper_upgraded_with_earned_rewards",level==expected,
                "sniper level="+level+" coins left="+F(CurrentSave(),"coins"));
            Screenshot("earned-sniper-upgrades");
        });
        actions.AddRange(new[] {
            Tap("ClosePlantDetial","AlmanacUIController"),
            PathTap("/PlantHome/Return"), Tap("ReturnMain","AlmanacUIController")
        });
        return actions.ToArray();
    }

    static Action[] earnedActions;
    static Action[] EarnedUpgradeActions() {
        var steps=new List<Action>{Tap("AlmanacOnclick","MainUIController"),Tap("OpenPlantHome","AlmanacUIController")};
        void Level(int id,int start,int goal,int cost,int materials) {
            steps.Add(()=>MenuPoint(AlmanacCard(id).gameObject,"open upgrade plant "+id));
            steps.Add(()=>RequireObserved("earned_original_level_"+id,Int(SavedPlant(CurrentSave(),id),"level")==start,"plant="+id));
            for(int i=start;i<goal;i++)steps.Add(PathTap("/LvUp/LevelSelector/NextLevel"));
            steps.Add(()=>{
                ReadPurchase("targetLevel");
                RequireObserved("earned_level_price_"+id,menuPurchase.Target==goal&&menuPurchase.Price==cost&&
                    menuPurchase.Demand.Count==1&&menuPurchase.Demand.TryGetValue(0,out int qty)&&qty==materials,"goal="+goal+" coins="+menuPurchase.Price);
                Screenshot("earned-level-price-"+id);
            });
            steps.Add(Tap("Button_LevelUp","Almanac_PlantDetail"));
            steps.Add(()=>{CheckPurchase();RequireObserved("earned_level_applied_"+id,Int(SavedPlant(CurrentSave(),id),"level")==goal,"plant="+id+" level="+goal);});
            if(id==0)steps.Add(()=>{
                RequireObserved("earned_skill_kept_at_one",Int(SavedPlant(CurrentSave(),0),"skillLevel")==1&&
                    SupplyQuantity(CurrentSave(),28)==3,"original UI locks skill upgrades until deification; no rank purchase in this plan");
                Screenshot("earned-skill-locked");
            });
            steps.Add(()=>File.Copy(Path.Combine(Application.persistentDataPath,"PlayerSaves.json"),
                Path.Combine(Folder,"EARNED-UPGRADES-PARTIAL-"+id+".json")));
            steps.Add(Tap("ClosePlantDetial","AlmanacUIController"));
        }
        Level(0,4,18,1458,46); Level(4,1,10,610,27); Level(2,1,8,449,21);
        steps.Add(()=>{
            var save=CurrentSave();
            RequireObserved("earned_remaining_budget",Int(save,"coins")==303&&SupplyQuantity(save,0)==87&&SupplyQuantity(save,28)==3,"coins="+F(save,"coins"));

        });
        steps.Add(PathTap("/PlantHome/Return"));steps.Add(Tap("ReturnMain","AlmanacUIController"));
        steps.Add(Tap("QuitGame","MainUIController"));
        steps.Add(()=>{
            // The native quit button flushes the profile. Unity Editor stays open.
            var disk=NamedProfile(DiskProfiles(),CampaignName);
            RequireObserved("earned_upgrade_readback_from_disk",disk!=null&&Int(disk,"coins")==303&&
                SupplyQuantity(disk,0)==87&&SupplyQuantity(disk,28)==3&&Int(SavedPlant(disk,0),"level")==18&&
                Int(SavedPlant(disk,4),"level")==10&&Int(SavedPlant(disk,2),"level")==8,"native exit wrote the upgraded profile");
            File.Copy(MenuSavePath(),Path.Combine(Folder,"EARNED-UPGRADES-SAVE.json"));
        });
        return steps.ToArray();
    }
    static bool ApplyEarnedCampaignUpgrades()
    {
        var actions=EarnedRescue?(earnedActions??=EarnedUpgradeActions()):CampaignUpgrades();
        if(campaignUpgradeStep==actions.Length)return true;
        actions[campaignUpgradeStep++]();
        return false;
    }

    static bool CampaignCombat => NaturalCampaign&&(CampaignLevel>1||EarnedRescue);
    static bool SupportCampaignRain => SupportCampaign&&CampaignLevel==7;
    static int sleetDuplicateSamples;
    static MonoBehaviour rainLockedSniperTarget;
    static Component rainLockedSniperOwner;
    static bool RainSniperShortProbe => DesktopPlay&&CampaignCase=="natural_campaign_support_7_sniper_short";
    static float rainCameraWaitSince=-1f, rainLastSize;
    static Vector3 rainLastCameraPos;
    static int rainLastCameraFrame=-1, rainStableTransitions, rainConfirmedHits;
    static bool rainCameraDecisionLogged, rainEmptyMoved, rainEmptySent, rainEmptyPass, rainEmptyAtPress;
    static int rainEmptySequence;
    static Component rainEmptyPlant;
    static int rainEmptyUses, rainEmptyCharges;

    // Compare rendered camera samples, not a guess at the map's final pan/zoom.
    static bool RainCameraReady(Component owner)
    {
        var cam=Camera.main;
        if(cam==null)return false;
        var pos=cam.transform.position;
        float size=cam.orthographicSize;
        if(rainCameraWaitSince<0f)rainCameraWaitSince=Time.unscaledTime;
        if(rainLastCameraFrame!=Time.frameCount) {
            if(rainLastCameraFrame>=0&&(pos-rainLastCameraPos).sqrMagnitude<=.25f&&
                Mathf.Abs(size-rainLastSize)<=.5f)rainStableTransitions++;
            else rainStableTransitions=0;
            rainLastCameraFrame=Time.frameCount;
            rainLastCameraPos=pos;
            rainLastSize=size;
        }
        bool stable=rainStableTransitions>=2;
        if(!stable&&Time.unscaledTime-rainCameraWaitSince<2f)return false;
        if(!rainCameraDecisionLogged) {
            rainCameraDecisionLogged=true;
            Event(stable?"RAIN_SNIPER_CAMERA_STABLE":"RAIN_SNIPER_CAMERA_BOUNDED_FALLBACK",
                Instance(owner),0,0,"samples="+rainStableTransitions+" pan="+pos+" size="+size);
        }
        // On timeout, proceed only to the existing exact reticle-target comparison.
        return true;
    }

    static bool TryRainEmptyControl(Component mouse,Component source)
    {
        if(!RainSniperShortProbe||rainEmptySent)return false;
        if(!rainEmptyMoved) {
            Request(new Vector2(Screen.width*.68f,Screen.height*.50f),"move sniper reticle to empty lawn for the short probe",click:false);
            rainEmptyMoved=true;
            return true;
        }
        if((Call(mouse,"GetZombieUnderMouse",0) as Component)!=null)return false;
        rainEmptyPlant=source;
        rainEmptyUses=Int(source,"numOfSkillBeenUsed");
        rainEmptyCharges=Int(Read(source,"skill"),"chargedLayer");
        rainEmptySequence=report.last_input_sequence+1;
        rainEmptySent=true;
        Request(Input.mousePosition,"click empty lawn with sniper reticle for control",keepCursor:true);
        return true;
    }

    static bool FinishRainShortIfReady()
    {
        if(!RainSniperShortProbe)return false;
        if(rainEmptyPlant!=null) {
            var observed=report.input_observations.LastOrDefault(x=>x.sequence==rainEmptySequence);
            if(observed!=null) {
                int uses=Int(rainEmptyPlant,"numOfSkillBeenUsed")-rainEmptyUses;
                int charges=Int(Read(rainEmptyPlant,"skill"),"chargedLayer")-rainEmptyCharges;
                rainEmptyPass=observed.button_seen&&observed.coordinate_match&&rainEmptyAtPress&&uses==0&&charges==0;
                Event("RAIN_SNIPER_EMPTY_CONTROL",Instance(rainEmptyPlant),0,0,"input="+rainEmptySequence+
                    " button="+observed.button_seen+" coordinate="+observed.coordinate_match+" uses_delta="+uses+
                    " empty_at_press="+rainEmptyAtPress+" charge_delta="+charges+" pass="+rainEmptyPass);
                rainEmptyPlant=null;
            }
        }
        bool coverage=rainEmptyPass&&rainConfirmedHits>=3;
        if(!coverage&&report.observed_game_seconds<90f)return false;
        CheckNow("rain_short_empty_click_charge_unchanged",rainEmptyPass,"empty control="+rainEmptyPass);
        CheckNow("rain_short_three_target_hits",rainConfirmedHits>=3,"confirmed hits="+rainConfirmedHits);
        Screenshot("rain-sniper-short-result");
        Finish(coverage,coverage?"RAIN_SNIPER_SHORT_OBSERVED":"RAIN_SNIPER_SHORT_INCOMPLETE");
        return true;
    }

    static bool RainSniperAim(Component owner,MonoBehaviour target,int correction,out Vector2 point)
    {
        point=Vector2.zero;
        if(!Live(target))return false;
        var aim=(Vector3)Call(target,"GetPredictedPosition",.20f);
        float w=Convert.ToSingle(Read(target,"fW")), h=Convert.ToSingle(Read(target,"fH"));
        aim.x+=correction==1?-w*.21f:correction==2?w*.19f:0f;
        aim.y+=h*(correction==2?.40f:.30f);
        return ScreenPoint(aim,out point);
    }

    static Vector2 RainPosition(Component zombie) => new Vector2(
        Convert.ToSingle(Read(zombie,"fX")),Convert.ToSingle(Read(zombie,"fY")));

    // Path length to the house, not current lane or horizontal coordinate.
    // The live forecast estimates speed; a stationary unit gets a conservative
    // fallback rather than an effectively infinite arrival time.
    static float RainHouseEta(Component zombie)
    {
        Vector2 at=RainPosition(zombie), from=at;
        float distance=0f, wait=0f;
        bool endsAtHouse=false;
        if(Read(zombie,"path") is System.Collections.IList nodes) foreach(var node in nodes) {
            if(Bool(node,"arrived")||!(Read(node,"position") is Vector3 pos))continue;
            distance+=Vector2.Distance(from,pos);
            from=pos;
            wait+=Math.Max(0f,Convert.ToSingle(Read(node,"waitingTime")));
            if(Int(node,"gridX")==0||Bool(node,"isEnd")){endsAtHouse=true;break;}
        }
        if(!endsAtHouse)distance+=Math.Max(0f,from.x+741f);
        // use the original path-following forecast (also handles lane changes)
        Vector3 next=(Vector3)Call(zombie,"GetPredictedPosition",1f);
        float speed=Vector2.Distance(at,next);
        float fallback=Int(zombie,"ID")==1?67f:23f;
        if(speed<5f||speed>fallback*2f)speed=fallback;
        return distance/speed+Math.Min(10f,wait);
    }

    static bool CampaignSkillAvailable(Component plant)
    {
        var skill=Read(plant,"skill");
        return Bool(skill,"unlock")&&Int(skill,"chargedLayer")>0&&!Bool(plant,"skillOngoing")&&
            // The original mortar's detail page locks the skill during its emergence states.
            (Int(plant,"ID")!=4||Int(plant,"state")==0)&&
            (Instance(plant)!=rejectedSkillPlant||Time.time>=rejectedSkillUntil);
    }

    static bool WaitingRescueBucket(Component zombie) =>
        Int(zombie,"ID")==10&&Bool(zombie,"isOnBoard")&&!Bool(zombie,"isDying")&&!Bool(zombie,"isDied")&&
        Bool(zombie,"isStant")&&Convert.ToSingle(Read(zombie,"waitingTime"))>2f;
    static int lastRescueWaitingBuckets=-1;
    static int videoOpeningAttempt=-1;
    static float videoOpeningAt=-1f;

    // R1/R2 sentries have native 70-second paths; the lower seven are the 9999s group.
    static bool VideoUpperSentry(Component z) =>
        Int(z,"ID")==10&&Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&
        Int(z,"gridY")<=2&&Int(z,"gridY")>=1;

    static bool VideoCherryWindow() => EarnedRescue&&videoOpeningAttempt!=report.battle_attempts&&
        All("Zombie").Any(z=>VideoUpperSentry(z)&&!Bool(z,"isStant"));


    static bool CampaignWantsSkill(Component plant)
    {
        // Cherry Blaster's first skill fires through its normal attack sequence.
        if((SupportCampaignWithCherry||EarnedRescue)&&Int(plant,"ID")==2)return false;
        if(VideoCherryWindow()&&(Int(plant,"ID")==1||Int(plant,"ID")==4))return false;
        if(Bool(Read(plant,"skill"),"needManualSeek"))return CampaignSkillTarget(plant,out _)!=null;
        if(Int(plant,"ID")!=1)return CampaignSkillTarget(plant,out _)!=null;
        if(EarnedRescue && All("Zombie").Any(WaitingRescueBucket)) return Int(Read(Find("Board"),"sunManager"),"sunPoint")<1600;
        return Int(Read(Find("Board"),"sunManager"),"sunPoint")<900&&
            !All("Zombie").Any(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&Int(z,"gridX")<=2);
    }

    static int rescueGiftProbeAttempt, rescueGiftDamagedAttempt;
    static float rescueGiftShotAt = -100f;
    static bool RescueHouseEmergency(MonoBehaviour z) =>
        !Bool(z,"isStant")&&(RainPosition(z).x<=-560f||RainHouseEta(z)<=8f);
    static int CurrentRescueWave() => Int(Read(Find("Board"),"enemyManager"),"theWave");
    static bool RescueFifthLaneRunner(Component z) => Int(z,"ID")==1&&Int(z,"gridY")==5&&
        !Bool(z,"isStant")&&(RainPosition(z).x<=65f||RainHouseEta(z)<=19f);

    static bool RescueEarlyMortarTrial => RescueRecordedPlay&&report.battle_attempts==1;
    // Include the native launch animation before the 1.05-second flight on
    // the first attempt. Keep the proven earlier opening on the retry.
    // The prior recording had six to eight frames from click to projectile.
    static Vector3 RescueMortarForecast(Component z) =>
        (Vector3)Call(z,"GetPredictedPosition",RescueEarlyMortarTrial?1.90f:1.05f);

    static string lastGiftMortarGate;
    static MonoBehaviour RescueGift() => All("Device").FirstOrDefault(q=>Int(q,"ID")==3&&q.gameObject.activeInHierarchy&&
        Convert.ToSingle(Read(q,"healthPoint"))>0f);

    static MonoBehaviour CampaignSkillTarget(Component plant,out Vector2 point)
    {
        point=Vector2.zero;
        var enemies=All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&
            ScreenPoint(z.transform.position,out _)).OrderByDescending(IsSupportReplayLaneThreat)
            .ThenBy(z=>z.transform.position.x).ToArray();
        var heldBuckets=EarnedRescue?All("Zombie").Where(WaitingRescueBucket).ToArray():Array.Empty<MonoBehaviour>();
        int wave=RescueRecordedPlay?CurrentRescueWave():-1;
        bool rescueSniper=RescueRecordedPlay&&Int(plant,"ID")==0;
        if(EarnedRescue) {
            // ID 10 is Armored Flag, not the wave bucket (ID 4). Even a walking
            // Armored Flag can wake the other sentries if hit and not killed.
            enemies=enemies.Where(z=>!heldBuckets.Contains(z)&&
                    (heldBuckets.Length==0||Int(z,"ID")!=10&&
                        (!Bool(z,"isStant")||Int(z,"ID")==6)&&
                        (Int(z,"ID")==6||RainPosition(z).x<=-145f||RainHouseEta(z)<=17f||
                            rescueSniper&&wave>=9&&RescueFifthLaneRunner(z))))
                // First protect the actual home edge. A farther bucket must not override
                // a roadblock or any other unit on the last tile.
                .OrderBy(z=>rescueSniper&&wave>=9&&RescueFifthLaneRunner(z)?-3:
                    RescueRecordedPlay&&RescueHouseEmergency(z)?-2:
                    RainPosition(z).x<=-435f&&!Bool(z,"isStant")?0:
                    RescueRecordedPlay&&Int(z,"ID")==4&&RainHouseEta(z)<=24f?1:
                    Int(plant,"ID")==0&&Int(z,"ID")==6?2:Int(z,"ID")==1?3:4)
                .ThenBy(RainHouseEta).ToArray();
        }

        if(SupportCampaignSleet) {
            // Clear the approaching ice shooters before they can repeatedly freeze the field.
            enemies=enemies.OrderBy(z=>RainHouseEta(z)<=8f?0:Int(z,"ID")==7?1:2)
                .ThenBy(RainHouseEta).ToArray();
            if(Int(plant,"ID")==SwordSupportId) {
                foreach(var z in enemies.Where(z=>RainHouseEta(z)<=12f||Int(z,"ID")==7&&Int(z,"gridX")<=8))
                    if(ScreenPoint((Vector3)Call(z,"GetPredictedPosition",.7f),out point))return z;
                return null;
            }
        }
        if(SupportCampaignRain) {
            enemies=enemies.OrderBy(RainHouseEta).ToArray();
            if(Int(plant,"ID")==SwordSupportId) {
                var threats=enemies.Select(z=>new {
                    Zombie=z, Pos=(Vector3)Call(z,"GetPredictedPosition",.7f), Eta=RainHouseEta(z)
                }).ToArray();
                var urgent=threats.FirstOrDefault(z=>z.Eta<=9f);
                if(urgent!=null&&ScreenPoint(urgent.Pos,out point))return urgent.Zombie;
                // Flag units converge through the middle. Hold the sword for
                // that group instead of spending it on an isolated pea zombie.
                foreach(var z in threats.Where(z=>Int(z.Zombie,"ID")==1&&
                    Int(z.Zombie,"gridX")<=8).OrderByDescending(z=>threats.Count(other=>
                        Vector2.Distance(other.Pos,z.Pos)<170f)).ThenBy(z=>z.Eta))
                    if(ScreenPoint(z.Pos,out point))return z.Zombie;
                return null;
            }
        }
        if(Int(plant,"ID")==4) {
            if(VideoCherryWindow())return null;
            // The original flight time is 1.05 seconds and its aim is clamped to range 1.
            var range=Call(Read(plant,"attackRangeUIController"),"GetAttackRange",1);
            var forecasts=enemies.Select(z=>new {Zombie=z, Position=RescueMortarForecast(z)})
                .OrderByDescending(z=>IsSupportReplayLaneThreat(z.Zombie))
                .ThenByDescending(z=>Int(z.Zombie,"gridX")<=2).ToArray();
            if(EarnedRescue)forecasts=forecasts
                .OrderByDescending(z=>RainHouseEta(z.Zombie)<=10f)
                .ThenByDescending(z=>RescueEarlyMortarTrial&&wave<=2&&Int(z.Zombie,"gridY")==2&&Int(z.Zombie,"ID")==2)
                .ThenByDescending(z=>forecasts.Count(other=>Vector2.Distance(other.Position,z.Position)<=105f&&RainHouseEta(other.Zombie)<=16f))
                .ThenBy(z=>RainHouseEta(z.Zombie)).ToArray();

            if(EarnedRescue && videoOpeningAttempt==report.battle_attempts && !All("Zombie").Any(VideoUpperSentry)) {
                var gift=RescueGift();
                if(gift!=null) {
                    var center=gift.transform.position;
                    var giftAim=(Vector3)Call(range,"RestraintTargetPosition",center);
                    float clamp=Vector2.Distance(giftAim,center);
                    float guard=heldBuckets.Select(z=>Vector2.Distance(RainPosition(z),giftAim)).DefaultIfEmpty(9999f).Min();
                    float eta=forecasts.Select(z=>RainHouseEta(z.Zombie)).DefaultIfEmpty(9999f).Min();
                    bool visible=ScreenPoint(giftAim,out point);
                    string gate="attempt="+report.battle_attempts+" range="+(clamp<=2f)+" guard="+(guard<110f)+" urgent="+(eta<8f)+" visible="+visible;
                    if(RescueRecordedPlay&&gate!=lastGiftMortarGate) {
                        lastGiftMortarGate=gate;
                        Event("RESCUE_GIFT_MORTAR_GATE",Instance(plant),Instance(plant),Instance(gift),
                            gate+" clamp="+clamp+" guard_distance="+guard+" eta="+eta+" hp="+F(gift,"healthPoint"));
                    }
                    if(clamp<=2f&&guard>=110f&&eta>=8f&&visible)return gift;
                }
            }
            foreach(var forecast in forecasts) {
                var allowed=(Vector3)Call(range,"RestraintTargetPosition",forecast.Position);
                if(EarnedRescue&&heldBuckets.Any(z=>Vector2.Distance(RainPosition(z),allowed)<245f))continue;
                if(Vector2.Distance(allowed,forecast.Position)>2f||!ScreenPoint(allowed,out point))continue;
                return forecast.Zombie;
            }
            return null;
        }

        if(rescueSniper&&wave<8&&videoOpeningAttempt==report.battle_attempts&&
            rescueGiftProbeAttempt!=report.battle_attempts&&!All("Zombie").Any(VideoUpperSentry)&&
            Time.time-rescueGiftShotAt>1.6f&&
            !enemies.Any(z=>RescueHouseEmergency(z)||RainHouseEta(z)<(rescueGiftDamagedAttempt==report.battle_attempts?9f:14f))) {
            var gift=RescueGift();
            if(gift!=null&&ScreenPoint(gift.transform.position+new Vector3(0,22f,0),out point))return gift;
        }
        var skill=Read(plant,"skill");
        int row=Int(plant,"GridY");
        bool full=Int(skill,"chargedLayer")>=Int(skill,"maxChargedLayer");
        foreach(var target in enemies) {
            bool fifthLaneRunner=rescueSniper&&wave>=9&&RescueFifthLaneRunner(target);
            // Preserve one charge from wave 8 on unless another lane is about to fall.
            if(rescueSniper&&wave>=8&&wave<=9&&Int(skill,"chargedLayer")<=1&&
                !fifthLaneRunner&&RainHouseEta(target)>3.5f)continue;
            if(Int(plant,"ID")==0&&!fifthLaneRunner&&!full&&Int(target,"gridY")==row&&Int(target,"gridX")>4&&
                !IsSupportReplayLaneThreat(target)&&(!SupportCampaignRain||RainHouseEta(target)>6f))continue;
            var aim=target.transform.position;
            aim.x=Convert.ToSingle(Read(target,"fX"));
            aim.y=Convert.ToSingle(Read(target,"fY"));
            if(Int(plant,"ID")==0) {
                // Try the visible forward edge first when two bodies overlap.
                float width=Convert.ToSingle(Read(target,"fW"));
                if(!SniperProbe&&!SupportCampaign) {
                    if(campaignAimAdjustments==0)aim.x-=width*.29f;
                    if(campaignAimAdjustments>1)aim.x+=width*.29f;
                }
                aim.y+=Convert.ToSingle(Read(target,"fH"))*.25f;
            }
            if(ScreenPoint(aim,out point))return target;
        }
        return null;
    }

    // These runners ended the recorded replays despite the other lanes holding.
    static bool IsSupportReplayLaneThreat(MonoBehaviour zombie)
    {
        if(!SupportCampaign||Int(zombie,"ID")!=1)return false;
        int row=Int(zombie,"gridY");
        if(CampaignLevel==3)return Int(zombie,"wave")==9&&row==1;
        return SupportCampaignLevelFour&&(row==1||row==3)&&Int(zombie,"gridX")<=8;
    }

    static Component campaignSkillPressed, observedAimOwner;
    static int observedAimOwnerInstance;
    static int campaignSkillPressLayer, campaignSkillPressUses, campaignAimClicks, campaignAimAdjustments;
    static int observedMortar, observedMortarState;
    static readonly List<CampaignShot> campaignShots=new List<CampaignShot>();

    sealed class CampaignShot
    {
        public Component Plant, Target;
        public int PlantInstance, TargetInstance, Sequence, Charges, Uses;
        public float EndAt;
        public bool RainSniper, UseLogged, TriggerLogged;
        public string Before;
        public float HealthBefore, ArmorBefore;
        public int Chosen;
    }

    static string CombatHealth(Component enemy) => enemy==null?"absent":
        "hp="+F(enemy,"healthPoint")+", armor="+F(enemy,"armor1Point")+"/"+F(enemy,"armor2Point")+
        ", dying="+Bool(enemy,"isDying")+", dead="+Bool(enemy,"isDied");

    static void ObserveCampaignShots(Component owner)
    {
        if(!ReferenceEquals(observedAimOwner,null)&&!Live(observedAimOwner))
            Event("CAMPAIGN_AIM_OWNER_DESTROYED",observedAimOwnerInstance,0,0,
                "hand="+F(Find("MouseManager"),"handItemType")+" ownerCleared="+ReferenceEquals(owner,null));
        if((SupportCampaignRain||EarnedRescue)&&owner!=rainLockedSniperOwner) {
            rainLockedSniperOwner=owner;
            rainLockedSniperTarget=null;
            rainCameraWaitSince=-1f;
            rainLastCameraFrame=-1;
            rainStableTransitions=0;
            rainCameraDecisionLogged=false;
        }
        observedAimOwner=Live(owner)?owner:null;
        observedAimOwnerInstance=Instance(observedAimOwner);

        if(campaignSkillPressed!=null) {
            bool activated=Int(campaignSkillPressed,"numOfSkillBeenUsed")>campaignSkillPressUses||
                Int(Read(campaignSkillPressed,"skill"),"chargedLayer")<campaignSkillPressLayer;
            string kind=owner==campaignSkillPressed?"CAMPAIGN_SKILL_AIM_ENTERED":
                activated?
                "CAMPAIGN_SKILL_ACTIVATED_WITHOUT_AIM":"CAMPAIGN_SKILL_NO_AIM_OR_CHARGE_CHANGE";
            Event(kind,Instance(campaignSkillPressed),0,0,"plant="+F(campaignSkillPressed,"ID")+
                " state="+F(campaignSkillPressed,"state")+" input="+report.last_input_sequence);
            if(owner!=campaignSkillPressed&&kind=="CAMPAIGN_SKILL_NO_AIM_OR_CHARGE_CHANGE") {
                rejectedSkillPlant=Instance(campaignSkillPressed);
                rejectedSkillUntil=Time.time+3f;
            }
            campaignSkillPressed=null;
        }
        for(int i=campaignShots.Count-1;i>=0;i--) {
            var shot=campaignShots[i];
            if(shot.RainSniper&&!shot.UseLogged&&Live(shot.Plant)&&
                Int(shot.Plant,"numOfSkillBeenUsed")>shot.Uses) {
                shot.UseLogged=true;
                int chosen=Instance(Read(shot.Plant,"targetZombie"));
                if(chosen!=0&&shot.Chosen==0)shot.Chosen=chosen;
                Event("RAIN_SNIPER_USE_OBSERVED",shot.PlantInstance,chosen,shot.TargetInstance,
                    "input="+shot.Sequence+" intended="+shot.TargetInstance+" selected="+chosen);
            }
            if(owner==shot.Plant&&Time.time<shot.EndAt)continue;
            bool spent=shot.Plant!=null&&(Int(Read(shot.Plant,"skill"),"chargedLayer")<shot.Charges||
                Int(shot.Plant,"numOfSkillBeenUsed")>shot.Uses);
            if(spent&&Time.time<shot.EndAt)continue;
            Event("CAMPAIGN_SKILL_SHOT_OBSERVED",shot.PlantInstance,shot.PlantInstance,shot.TargetInstance,
                "input="+shot.Sequence+" plant="+F(shot.Plant,"ID")+" spent="+spent+
                " target before ["+shot.Before+"] after ["+CombatHealth(shot.Target)+"]"+
                " impact="+F(shot.Plant,"targetPosition"));
            if(RainSniperShortProbe&&shot.RainSniper&&shot.UseLogged&&shot.Chosen==shot.TargetInstance&&
                Live(shot.Target)&&(Convert.ToSingle(Read(shot.Target,"healthPoint"))<shot.HealthBefore||
                   Convert.ToSingle(Read(shot.Target,"armor1Point"))+Convert.ToSingle(Read(shot.Target,"armor2Point"))<shot.ArmorBefore)) {
                rainConfirmedHits++;
                Event("RAIN_SNIPER_CONFIRMED_HIT",shot.PlantInstance,shot.Chosen,shot.TargetInstance,
                    "input="+shot.Sequence+" total="+rainConfirmedHits+" target_removed="+!Live(shot.Target));
            }
            if(RescueRecordedPlay&&shot.Target is Component gift&&gift.GetType().Name=="Device") {
                Event("RESCUE_GIFT_SHOT_RESULT",shot.PlantInstance,shot.PlantInstance,shot.TargetInstance,
                    "input="+shot.Sequence+" spent="+spent+" before="+shot.HealthBefore+
                    " after="+(Live(gift)?F(gift,"healthPoint"):"removed"));
                if(Int(shot.Plant,"ID")==0&&spent&&Live(gift)&&
                    Convert.ToSingle(Read(gift,"healthPoint"))<shot.HealthBefore&&
                    rescueGiftDamagedAttempt!=report.battle_attempts) {
                    // Only an observed hit earns one follow-up attempt this battle.
                    rescueGiftDamagedAttempt=report.battle_attempts;
                    rescueGiftProbeAttempt=0;
                    rescueGiftShotAt=Time.time;
                }
                Screenshot("rescue-gift-after-shot");
            }
            campaignShots.RemoveAt(i);
        }
        if(!Live(owner)) {
            campaignAimClicks=0;
            campaignAimAdjustments=0;
            skillAimMoveRequested=false;
        }
        var mortar=All("Plant").FirstOrDefault(p=>Int(p,"ID")==4&&Bool(p,"isOnField"));
        if(mortar==null)return;
        int instance=Instance(mortar), state=Int(mortar,"state");
        if(instance==observedMortar&&state==observedMortarState)return;
        observedMortar=instance;
        observedMortarState=state;
        Event("CAMPAIGN_MORTAR_STATE",instance,0,0,"state="+state+
            " timer="+F(mortar,"characteristicTicking")+"/"+F(mortar,"characteristicMaxTicking")+
            " charge="+F(Read(mortar,"skill"),"chargedLayer"));
    }

    [Serializable]
    sealed class SniperInputSample
    {
        public int sequence, source, intended, target_at_request, target_at_press, target_at_trigger;
        public int request_frame, press_frame=-1, dispatch_frame=-1, trigger_frame=-1, trigger_count;
        public int dispatch_count, target_at_dispatch;
        public bool dispatch_found_target;
        public int aim_adjustments, observed_uses_delta, observed_charge_delta, hand_after_click;
        public bool empty_control, press_coordinate_match;
        public string aim, health_before, health_after, trigger_stack;
        public SniperAimSnapshot at_request, at_press, at_dispatch;
    }

    [Serializable]
    sealed class SniperAimSnapshot
    {
        public float seconds, screen_x, screen_y, mouse_x, mouse_y, left, right, bottom, top;
        public float camera_x, resting_camera_x, camera_size, aiming_camera_size;
        public int hand;
        public bool within_bounds, can_be_attacked;
    }

    static readonly List<SniperInputSample> sniperSamples=new List<SniperInputSample>();
    static SniperInputSample sniperSample;
    static Component sniperSource, sniperTarget;
    static int sniperUses, sniperCharge;
    static float sniperObserveUntil, sniperFirstAttempt=-1;
    static bool sniperEmptyObserved;
    static bool SniperWaitForCamera => SniperProbe && sniperSamples.Count(s=>!s.empty_control)%2==1;

    static float AimingCameraSize(object board) => Convert.ToSingle(Read(Read(board,"map"),"cameraSize"))*1.1f;

    // The unmodified game already logs activation. Observe it without changing the DLL.
    static void ObserveRainSniperTrigger(string stack)
    {
        if(stack==null||!stack.Contains("MouseDown_PlantSkillCrosshairs"))return;
        var shot=campaignShots.LastOrDefault(x=>x.RainSniper&&x.Sequence==report.last_input_sequence);
        if(shot==null||shot.TriggerLogged||!Live(shot.Plant))return;
        shot.TriggerLogged=true;
        int chosen=Instance(Read(shot.Plant,"targetZombie"));
        if(chosen!=0)shot.Chosen=chosen;
        Event("RAIN_SNIPER_GAME_TRIGGER",shot.PlantInstance,chosen,shot.TargetInstance,
            "input="+shot.Sequence+" intended="+shot.TargetInstance+" selected="+chosen);
    }

    static bool SniperCameraInTransition(Component board)
    {
        var camera=Camera.main;
        var resting=(Vector3)Read(board,"cameraPosition");
        return Mathf.Abs(camera.transform.position.x-resting.x)>2f||
            Mathf.Abs(camera.orthographicSize-AimingCameraSize(board))>2f;
    }

    static SniperAimSnapshot SampleSniperAim(Component target)
    {
        var mouse=Find("MouseManager");
        var world=(Vector3)Read(mouse,"mouseWorldPosition");
        var board=Read(mouse,"board");
        var camera=Camera.main;
        var sample=new SniperAimSnapshot {
            seconds=Time.time, screen_x=Input.mousePosition.x, screen_y=Input.mousePosition.y,
            mouse_x=world.x, mouse_y=world.y, hand=Int(mouse,"handItemType"),
            camera_x=camera.transform.position.x, camera_size=camera.orthographicSize,
            resting_camera_x=((Vector3)Read(board,"cameraPosition")).x, aiming_camera_size=AimingCameraSize(board)
        };
        if(target==null)return sample;

        float x=Convert.ToSingle(Read(target,"fX")), y=Convert.ToSingle(Read(target,"fY"));
        float halfWidth=Convert.ToSingle(Read(target,"fW"))*.5f;
        sample.left=x-halfWidth;
        sample.right=x+halfWidth;
        sample.bottom=y-Convert.ToSingle(Read(target,"fD"))*.5f;
        sample.top=y+Convert.ToSingle(Read(target,"fH"));
        sample.within_bounds=world.x>=sample.left&&world.x<=sample.right&&
            world.y>=sample.bottom&&world.y<=sample.top;
        sample.can_be_attacked=Equals(Call(target,"CanAttacked"),true);
        return sample;
    }

    static void StartSniperInput(Component source,Component target,Component resolved)
    {
        sniperSource=source;
        sniperTarget=target;
        sniperUses=Int(source,"numOfSkillBeenUsed");
        sniperCharge=Int(Read(source,"skill"),"chargedLayer");
        sniperObserveUntil=Time.time+1.25f;
        if(sniperFirstAttempt<0)sniperFirstAttempt=Time.time;
        sniperSample=new SniperInputSample {
            sequence=report.last_input_sequence+1, source=Instance(source), intended=Instance(target),
            target_at_request=Instance(resolved), empty_control=target==null, health_before=CombatHealth(target),
            aim=target==null?"empty":SniperWaitForCamera?"settled":"immediate",
            request_frame=Time.frameCount, aim_adjustments=campaignAimAdjustments, at_request=SampleSniperAim(target)
        };
    }

    static bool TrySniperEmptyControl(Component mouse,Component source)
    {
        if(!SniperProbe||Int(source,"ID")!=0||sniperEmptyObserved)return false;
        var point=new Vector2(Screen.width*.67f,Screen.height*.49f);
        if(!skillAimMoveRequested) {
            Request(point,"move sniper reticle to an empty area of the lawn",click:false);
            skillAimMoveRequested=true;
            return true;
        }
        var resolved=Call(mouse,"GetZombieUnderMouse",0) as Component;
        if(resolved!=null)return false;
        StartSniperInput(source,null,resolved);
        Request(Input.mousePosition,"click the lawn with an armed sniper and no zombie under the reticle",keepCursor:true);
        return true;
    }

    static void ObserveSniperPress()
    {
        if(sniperSample==null||pending.sequence!=sniperSample.sequence)return;
        sniperSample.press_frame=Time.frameCount;
        sniperSample.press_coordinate_match=pendingObservation.coordinate_match;
        sniperSample.target_at_press=Instance(Call(Find("MouseManager"),"GetZombieUnderMouse",0));
        sniperSample.at_press=SampleSniperAim(sniperTarget);
    }

    static void ObserveSniperDispatch(bool foundTarget,string stack)
    {
        if(sniperSample==null||report.last_input_sequence!=sniperSample.sequence||
            !stack.Contains("MouseDown_PlantSkillCrosshairs"))return;
        sniperSample.dispatch_count++;
        sniperSample.dispatch_frame=Time.frameCount;
        sniperSample.dispatch_found_target=foundTarget;
        // The marker reports the actual local. Re-read the pure selector in the
        // same synchronous log callback to recover the target instance ID.
        sniperSample.target_at_dispatch=Instance(Call(Find("MouseManager"),"GetZombieUnderMouse",0));
        sniperSample.at_dispatch=SampleSniperAim(sniperTarget);
    }

    static void ObserveSniperTrigger(string stack)
    {
        if(sniperSample==null||report.last_input_sequence!=sniperSample.sequence||
            !stack.Contains("MouseDown_PlantSkillCrosshairs"))return;
        sniperSample.trigger_count++;
        sniperSample.trigger_frame=Time.frameCount;
        sniperSample.target_at_trigger=Instance(Read(sniperSource,"targetZombie"));
        sniperSample.trigger_stack=stack;
    }

    static bool CollectSniperProbe()
    {
        FlushSniperSample();
        if(sniperSample!=null)return true;
        var pressed=sniperSamples.Where(s=>s.press_frame>=0&&s.press_coordinate_match);
        bool coverage=sniperEmptyObserved&&pressed.Count(s=>s.aim=="immediate")>=4&&pressed.Count(s=>s.aim=="settled")>=4;
        if(!coverage&&report.observed_game_seconds<180f&&(sniperFirstAttempt<0||Time.time-sniperFirstAttempt<135f))
            return false;
        Finish(coverage,coverage?"SNIPER_INPUT_DIAGNOSTIC_COMPLETE":"SNIPER_INPUT_DIAGNOSTIC_INCOMPLETE");
        return true;
    }

    static void FlushSniperSample(bool force=false)
    {
        if(sniperSample!=null) {
            if(!force&&Time.time<sniperObserveUntil)return;
            sniperSample.health_after=CombatHealth(sniperTarget);
            sniperSample.hand_after_click=Int(Find("MouseManager"),"handItemType");
            sniperSample.observed_uses_delta=Int(sniperSource,"numOfSkillBeenUsed")-sniperUses;
            sniperSample.observed_charge_delta=Int(Read(sniperSource,"skill"),"chargedLayer")-sniperCharge;
            sniperSamples.Add(sniperSample);
            Event("SNIPER_INPUT_SAMPLE",sniperSample.source,sniperSample.source,sniperSample.intended,JsonUtility.ToJson(sniperSample));
            sniperEmptyObserved|=sniperSample.empty_control&&sniperSample.press_frame>=0&&
                sniperSample.press_coordinate_match&&sniperSample.dispatch_count==1&&!sniperSample.dispatch_found_target;
            sniperSample=null;
        }
    }

    static void TrackCampaignShot(Component plant,Component target)
    {
        campaignShots.Add(new CampaignShot {
            Plant=plant,Target=target,PlantInstance=Instance(plant),TargetInstance=Instance(target),
            RainSniper=SupportCampaignRain&&Int(plant,"ID")==0,
            HealthBefore=Convert.ToSingle(Read(target,"healthPoint")),
            ArmorBefore=Convert.ToSingle(Read(target,"armor1Point"))+Convert.ToSingle(Read(target,"armor2Point")),
            Sequence=report.last_input_sequence+1,Charges=Int(Read(plant,"skill"),"chargedLayer"),
            Uses=Int(plant,"numOfSkillBeenUsed"),EndAt=Time.time+(Int(plant,"ID")==4?4.8f:1f),
            Before=CombatHealth(target)
        });
    }

    static bool PlayCampaignSkillDetail(object page,Component plant)
    {
        var button=Read(page,"skillButton") as Behaviour;
        if(CampaignSkillAvailable(plant)&&!Visible(Read(page,"skillLock"))&&button!=null&&button.isActiveAndEnabled&&Equals(Call(button,"IsInteractable"),true)&&
            CampaignWantsSkill(plant)) {
            var point=UiPoint(button.gameObject);
            // A low combat wheel can overlap the progress bar at its center.
            // Use the exposed upper area of the same UI button in that case.
            if(point.y<Screen.height*.075f&&button.transform is RectTransform rect) {
                var canvas=button.GetComponentInParent<Canvas>();
                var camera=canvas==null||canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
                var area=rect.rect;
                var upper=rect.TransformPoint(new Vector3(area.center.x,Mathf.Lerp(area.center.y,area.yMax,.72f),0));
                point=RectTransformUtility.WorldToScreenPoint(camera,upper);
            }
            bool settled=previousSkillButtonPoint.HasValue&&Vector2.Distance(previousSkillButtonPoint.Value,point)<8f;
            previousSkillButtonPoint=point;
            if(!settled)return false;
            campaignSkillPressed=plant;
            campaignSkillPressLayer=Int(Read(plant,"skill"),"chargedLayer");
            campaignSkillPressUses=Int(plant,"numOfSkillBeenUsed");
            if(!Bool(Read(plant,"skill"),"needManualSeek"))TrackCampaignSkillEffect(plant,null);
            Request(point,"activate ready campaign skill for plant "+F(plant,"ID"));
            return true;
        }
        return plant!=null&&RequestWorld(plant.transform.position,"close detail and resume attending the board");
    }

    static MonoBehaviour NextCampaignSeed()
    {
        // One slot for each plant naturally unlocked by the preceding victories.
        int[] available=EarnedRescue?new[]{0,1,4,2}:CampaignLevel==1?new[]{0}:CampaignLevel==2?new[]{0,4}:
            CampaignLevel==3?new[]{0,1,4}:new[]{0,1,4,2};
        if(report.chosen_plant_ids.Count==available.Length)return null;
        int plant=available[report.chosen_plant_ids.Count];
        return All("Card_Choose").First(c=>Read(c,"seedChooserScreen")!=null&&
            c.gameObject.activeInHierarchy&&Int(c,"plantID")==plant&&!Bool(c,"isChosen"));
    }

    static bool CampaignTargetCell(MonoBehaviour board,object hand,int x,int row,out Vector2 point)
    {
        point=Vector2.zero;
        var grid=Call(board,"GetGrid",x,row);
        if(grid==null||Int(grid,"gridState")!=1||Live(Read(grid,"plant_common"))||
            Live(Read(grid,"plant_bottom"))||Live(Read(grid,"device_common")))return false;
        if(hand!=null&&!Equals(Call(grid,"CanPlanting",hand),true))return false;
        return ScreenPoint((Vector3)Call(Read(board,"boardConfig"),"GetGridCenterPosition",x,row),out point);
    }

    static bool PlaceCampaignPlant(MonoBehaviour board,MonoBehaviour mouse)
    {
        plantsBeforePlacement=OnFieldCount();
        report.planting_attempts++;
        var hand=Read(mouse,"plantPrefabOnHand");
        if((SupportCampaignSleet||EarnedRescue)&&All("Plant").Any(p=>Bool(p,"isOnField")&&Int(p,"ID")==report.selected_plant_id)) {
            Event("SLEET_DUPLICATE_PLACEMENT_CANCELLED",0,0,0,"plant="+report.selected_plant_id);
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel duplicate plant in hand",mouseButton:1);
            return true;
        }
        if(SupportCampaignQuickWin)ObserveQuickWinPlantingRule(board,hand,campaignPlantColumn,campaignPlantRow);
        if(CampaignTargetCell(board,hand,campaignPlantColumn,campaignPlantRow,out var point)) {
            Request(point,"plant "+report.selected_plant_id+" at column "+campaignPlantColumn+" lane "+campaignPlantRow);
        }else {
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel planting on a newly occupied or unavailable cell",mouseButton:1);
        }
        return true;
    }

    static bool BuyCampaignPlant(MonoBehaviour board,MonoBehaviour[] plants,bool sniperOnly=false,bool urgentOnly=false)
    {
        var enemyManager=Read(board,"enemyManager");
        int wave=Int(enemyManager,"theWave");
        var enemies=All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&
            Int(z,"gridY")>=1&&Int(z,"gridY")<=5&&ScreenPoint(z.transform.position,out _))
            .OrderBy(z=>z.transform.position.x).ToArray();
        int Defense(int row) => plants.Count(p=>Int(p,"GridY")==row&&(Int(p,"ID")==0||Int(p,"ID")==4));
        int Threat(int row) => enemies.Count(z=>Int(z,"gridY")==row);
        int[] opening=CampaignLevel==4&&wave<4?new[]{1,2,3,4,5}:
            CampaignLevel==4?new[]{4,5,3,1,2}:new[]{3,2,4,1,5};
        int[] lanes=opening.OrderBy(row=>Array.FindIndex(enemies,z=>Int(z,"gridY")==row)<0?1:0)
            .ThenBy(Defense).ThenBy(row=>Array.FindIndex(enemies,z=>Int(z,"gridY")==row)).ToArray();

        var cards=All("Card").Where(c=>Bool(c,"isOnBank")&&Int(c,"cardState")==2&&
            Int(c,"sunPrice")<=Int(Read(board,"sunManager"),"sunPoint")).ToArray();
        bool Buy(int id,int row,params int[] columns)
        {
            if((SupportCampaignSleet||EarnedRescue)&&plants.Any(p=>Int(p,"ID")==id))return false;
            var card=cards.FirstOrDefault(c=>Int(c,"cardPlantType")==id);
            if(card==null||!BankPoint(card,out var click,out _))return false;
            foreach(int x in columns) {
                if(!CampaignTargetCell(board,null,x,row,out _))continue;
                report.selected_plant_id=id;
                report.bank_card_instance=card.GetInstanceID();
                campaignPlantColumn=x;
                campaignPlantRow=row;
                Request(click,"buy ready plant "+id+" for lane "+row+" at wave "+wave);
                return true;
            }
            return false;
        }

        if(EarnedRescue) {
            var allZombies=All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")).ToArray();
            var held=allZombies.Where(WaitingRescueBucket).ToArray();
            var upper=allZombies.Where(VideoUpperSentry).ToArray();
            var moving=upper.Where(z=>!Bool(z,"isStant")).ToArray();
            if(lastRescueWaitingBuckets!=held.Length) {
                lastRescueWaitingBuckets=held.Length;
                Event("RESCUE_WAITING_BUCKET_COUNT",Instance(board),0,0,
                    "count="+held.Length+" upper="+upper.Length+" moving="+moving.Length);
            }
            var config=Read(board,"boardConfig");
            if(!urgentOnly&&videoOpeningAttempt!=report.battle_attempts&&moving.Length>0) {
                var predicted=moving.Select(z=>(Vector3)Call(z,"GetPredictedPosition",1.65f)).ToArray();
                var cells=from col in Enumerable.Range(2,6)
                          where CampaignTargetCell(board,null,col,2,out _)
                          let pos=(Vector3)Call(config,"GetGridCenterPosition",col,2)
                          let dx=predicted.Max(p=>Mathf.Abs(p.x-pos.x))
                          where dx<=65f
                          orderby dx
                          select new {Col=col,Pos=pos};
                foreach(var cell in cells) if(Buy(2,2,cell.Col)) {
                    videoOpeningAttempt=report.battle_attempts;
                    videoOpeningAt=report.observed_game_seconds;
                    Event("RESCUE_VIDEO_UPPER_CHERRY",Instance(board),0,0,
                        "wave="+wave+" t="+videoOpeningAt+" cell=R2C"+cell.Col+
                        " armor="+String.Join(";",moving.Select(z=>Instance(z)+":"+CombatHealth(z)))+
                        " forecast="+String.Join(";",predicted.Select(p=>p.ToString())));
                    return true;
                }
            }

            if(!urgentOnly&&RescueRewardForEarned(board)&&Buy(3,4,6,5,4,3)) {
                Event("RESCUE_VIDEO_KNIGHT",Instance(board),0,0,"real reward card at wave="+wave);
                return true;
            }
            if(!urgentOnly&&videoOpeningAttempt!=report.battle_attempts&&held.Length>0) {
                if(!RescueEarlyMortarTrial&&Buy(1,5,1,2))return true;
                int mortarCol=report.battle_attempts>1?4:3;
                int mortarRow=3;
                if(Buy(4,mortarRow,mortarCol,3,2,1)) {
                    Event("RESCUE_VIDEO_OPENING",Instance(board),0,0,
                        "manual mortar R"+mortarRow+"C"+mortarCol+"; hold sniper until upper guards are dealt with");
                    return true;
                }
                // When affordable, plant the mortar before tending the sunflower so
                // its emergence and the first three shots have more time.
                if(RescueEarlyMortarTrial&&Buy(1,5,1,2))return true;
                return false;
            }

            // Give the native cherry its fuse, then observe whether a follow-up is needed.
            if(videoOpeningAttempt==report.battle_attempts&&report.observed_game_seconds<videoOpeningAt+4f) return false;
            if(urgentOnly&&videoOpeningAttempt!=report.battle_attempts)return false;
            if(!urgentOnly&&held.Length<=7&&(upper.Length==0||held.Length==0)) {
                int sniperLane=RescueRecordedPlay&&report.battle_attempts==1?2:1;
                if(Buy(0,sniperLane,2,1)||Buy(1,1,1,2))return true;
            }
            if(!urgentOnly&&Buy(4,3,3,2,4))return true;
            if(!urgentOnly&&!RescueRecordedPlay&&held.Length>0&&wave>=7&&plants.Any(p=>Int(p,"ID")==3)&&upper.Length==0) {
                if(Buy(2,4,7,8))return true;
            }
            if(held.Length>0&&!RescueRecordedPlay)return false;
            var immediate=enemies.Where(z=>!Bool(z,"isStant")&&(!RescueRecordedPlay||Int(z,"ID")!=10)&&RainPosition(z).x<-295f)
                .Select(z=>new { Zombie=z, Eta=RainHouseEta(z), Pos=(Vector3)Call(z,"GetPredictedPosition",1.60f) })
                .Where(z=>z.Eta<=12f||(RescueRecordedPlay&&RescueHouseEmergency(z.Zombie))).OrderBy(z=>z.Eta).ToArray();
            foreach(var target in immediate) {
                var cells=from row in Enumerable.Range(1,5)
                          from col in Enumerable.Range(1,7)
                          let pos=(Vector3)Call(config,"GetGridCenterPosition",col,row)
                          let dist=Vector2.Distance(pos,target.Pos)
                          where dist<=125f && (!RescueRecordedPlay || !held.Any(z=>Vector2.Distance(RainPosition(z),pos)<245f))
                          orderby dist
                          select new {Row=row,Col=col};
                foreach(var cell in cells)if(Buy(2,cell.Row,cell.Col)) {
                    if(RescueRecordedPlay)Event("RESCUE_HOME_CHERRY",Instance(board),0,Instance(target.Zombie),
                        "wave="+wave+" eta="+target.Eta+" row="+cell.Row+" col="+cell.Col);
                    return true;
                }
            }
            if(!urgentOnly&&RescueRecordedPlay&&wave>=9&&held.Length>0&&allZombies.All(z=>Int(z,"ID")==10)&&
                plants.Any(p=>Int(p,"ID")==3)&&upper.Length==0) {
                // Stock CherryBlaster uses a 225-unit circle. Only attempt
                // the compact back six with conservative center distance,
                // and only at the same health/armor already killed up top.
                Vector3 clusterCenter=(Vector3)Call(config,"GetGridCenterPosition",11,4);
                var back=held.Where(z=>Int(z,"gridX")>=10).ToArray();
                if(back.Length==6&&back.All(z=>Vector2.Distance(RainPosition(z),clusterCenter)<=200f&&
                    Convert.ToSingle(Read(z,"healthPoint"))<=1350f&&
                    Convert.ToSingle(Read(z,"armor1Point"))<=1100f&&
                    Convert.ToSingle(Read(z,"armor2Point"))<=1100f)&&Buy(2,4,11)) {
                    Event("RESCUE_REAR_CLUSTER_CHERRY",Instance(board),0,0,"wave="+wave+" six targets within 200 of R4C11");
                    return true;
                }
                if(held.Any(z=>Int(z,"gridX")==7)&&Buy(2,4,7,8))return true;
            }
            return false;
        }
        if(SupportCampaignSleet) {
            var approaching=enemies.Where(z=>RainHouseEta(z)<=9f&&RainHouseEta(z)>=2f).ToArray();
            foreach(var target in approaching.OrderBy(RainHouseEta)) {
                var pos=(Vector3)Call(target,"GetPredictedPosition",1.5f);
                var cells=from row in Enumerable.Range(1,5)
                          from col in Enumerable.Range(1,7)
                          where CampaignTargetCell(board,null,col,row,out _)
                          let center=(Vector3)Call(Read(board,"boardConfig"),"GetGridCenterPosition",col,row)
                          let dist=Vector2.Distance(center,pos)
                          where dist<=100f
                          orderby dist
                          select new {Row=row,Col=col};
                foreach(var cell in cells)if(Buy(2,cell.Row,cell.Col))return true;
            }
            if(!plants.Any(p=>Int(p,"ID")==0)) {
                // Opening budget buys one sniper. The central lanes receive scripted shooters later.
                foreach(int row in report.battle_attempts==1?new[]{3,2,4,1,5}:new[]{2,3,4,1,5})
                    if(Buy(0,row,1,2,3,4))return true;
            }
            if(urgentOnly)return false;
            if(Buy(1,5,1,2)||Buy(1,4,1,2))return true;
            if(Buy(SwordSupportId,3,2,4,1)||Buy(SwordSupportId,2,1,3,4))return true;
            int availableSun=Int(Read(board,"sunManager"),"sunPoint");
            if(availableSun>=600+(wave>=7?300:0))
                if(Buy(4,2,3,4,1)||Buy(4,4,2,4))return true;
            return false;
        }
        if(SupportCampaignRain) {
            var snipers=plants.Where(p=>Int(p,"ID")==0).ToArray();
            bool hasSniper=snipers.Length>0;
            if(RainSniperShortProbe)return !hasSniper&&Buy(0,1,3,4,2);
            bool hasSupport=plants.Any(p=>Int(p,"ID")==SwordSupportId);
            int openingRow=report.battle_attempts==1?4:1;
            int oppositeRow=openingRow==4?1:4;
            if(!hasSniper&&wave<2)return Buy(0,openingRow,3,4,5,2);
            if(sniperOnly)return false;
            // Use the next position at the time the cherry actually explodes.
            var forecasts=enemies.Select(z=>new {
                Zombie=z, Eta=RainHouseEta(z), Pos=(Vector3)Call(z,"GetPredictedPosition",2.2f)
            }).ToArray();
            var target=forecasts.Where(x=>x.Eta<=8f&&x.Eta>=2f).OrderBy(x=>x.Eta).FirstOrDefault();
            if(target!=null) {
                var cells=from row in Enumerable.Range(1,5)
                          from col in Enumerable.Range(1,7)
                          where CampaignTargetCell(board,null,col,row,out _)
                          let pos=(Vector3)Call(Read(board,"boardConfig"),"GetGridCenterPosition",col,row)
                          let dist=Vector2.Distance(pos,target.Pos)
                          where dist<=100f
                          orderby dist
                          select new {Row=row,Col=col};
                foreach(var cell in cells)if(Buy(2,cell.Row,cell.Col))return true;
            }
            if(urgentOnly)return false;
            if(!hasSniper&&Buy(0,openingRow,3,4,5,2))return true;
            if(!plants.Any(p=>Int(p,"ID")==1)&&wave<8&&
                (Buy(1,openingRow==4?1:5,1,2)||Buy(1,openingRow==4?5:1,1,2)))return true;
            // Both loss-prone flanks need independent passive fire and skill charges.
            // The support remains central but cannot substitute for a missing lane.
            if(snipers.Length<2&&Defense(oppositeRow)==0&&Buy(0,oppositeRow,3,4,5,2))return true;
            if(!hasSupport&&(Buy(SwordSupportId,3,3,4)||Buy(SwordSupportId,5,2,3)))return true;
            int sun=Int(Read(board,"sunManager"),"sunPoint");
            // Preserve a 300-sun emergency cherry once the first flag approaches.
            if(sun>=400+(wave>=6?300:0)) {
                foreach(int row in new[]{1,4,5,3,2}.OrderByDescending(row=>
                    enemies.Count(z=>Int(z,"gridY")==row&&RainHouseEta(z)<=18f)))
                    if(Defense(row)==0&&Buy(0,row,3,4,2))return true;
            }
            if(wave>=12&&sun>=925&&plants.Count(p=>Int(p,"ID")==0)>=2&&!plants.Any(p=>Int(p,"ID")==4))
                return Buy(4,4,3,4)||Buy(4,5,2,3);
            return false;
        }
        int supportLane=SupportCampaignLongRoad||SupportCampaignQuickWin?4:1;
        if(SupportCampaign&&report.battle_attempts>1&&!plants.Any(p=>Int(p,"ID")==SwordSupportId)&&
            Buy(SwordSupportId,supportLane,3,2,4))return true;
        if(sniperOnly) {
            // Buy the first affordable defense before spending another input on sun.
            // Follow the lane of the nearest active threat, including the opening wave.
            int[] sniperLanes=SupportCampaignQuickWin?new[]{3,2,4}:
                SupportCampaignLongRoad?new[]{3,5,4,2,1}:lanes;
            foreach(int row in sniperLanes)
                if(Buy(0,row,1,2,3))return true;
            return false;
        }

        if(!SupportCampaignWithCherry) {
            foreach(int row in lanes) {
                if(Threat(row)<3||!enemies.Any(z=>Int(z,"gridY")==row&&Int(z,"gridX")<=6))continue;
                if(Buy(2,row,3,4,2,5))return true;
            }
        }
        // Fund the economy from the starting budget. Keep sun producers behind
        // defenders and away from the currently most threatened lanes.
        int sunflowers=plants.Count(p=>Int(p,"ID")==1);
        bool supportPlaced=plants.Any(p=>Int(p,"ID")==SwordSupportId);
        bool saveForSniper=(CampaignLevel==3||SupportCampaignLongRoad||SupportCampaignQuickWin)&&report.battle_attempts==1&&
            !plants.Any(p=>Int(p,"ID")==0);
        int producerLimit=SupportCampaign&&!(SupportCampaignLongRoad&&supportPlaced)?1:2;
        if(!saveForSniper&&sunflowers<producerLimit&&enemies.All(z=>Int(z,"gridX")>3)) {
            var economyLanes=SupportCampaignLongRoad?new[]{1,2,5,4,3}:CampaignLevel==3?new[]{4,2,3,1,5}:opening;
            foreach(int row in economyLanes.OrderBy(Threat).ThenByDescending(Defense))
                if(!plants.Any(p=>Int(p,"ID")==1&&Int(p,"GridY")==row)&&Buy(1,row,1,2))return true;
        }
        if(SupportCampaignWithCherry) {
            if(!plants.Any(p=>Int(p,"ID")==0))
                foreach(int row in new[]{3,1,5,4,2}) if(Buy(0,row,2,1,3))return true;
            if(!supportPlaced&&Buy(SwordSupportId,supportLane,3,2,4))return true;
            if(!campaignVerifiedSkills.Contains(2)&&!plants.Any(p=>Int(p,"ID")==2))
                foreach(int row in lanes) if(Buy(2,row,4,3,5,2))return true;
            if(!plants.Any(p=>Int(p,"ID")==4))
                foreach(int row in new[]{5,3,4,2,1}) if(Buy(4,row,2,1,3))return true;
            if(supportPlaced)
                foreach(int row in lanes) if(Defense(row)==0&&Buy(0,row,2,1,3))return true;
            return false;
        }
        if(CampaignLevel==3) {
            if(!plants.Any(p=>Int(p,"ID")==0)) {
                foreach(int row in lanes)
                    if(Buy(0,row,1,2,3))return true;
            }
            if(SupportCampaign&&!plants.Any(p=>Int(p,"ID")==SwordSupportId)&&
                (wave>=4||plants.Any(p=>Int(p,"ID")==4))&&Buy(SwordSupportId,1,3,2,4))return true;
            foreach(int row in new[]{3,2,4,1})
                if(Buy(4,row,2,1,3))return true;
            return false;
        }
        foreach(int row in lanes) {
            if(Defense(row)==0&&Buy(0,row,2,1,3))return true;
        }
        foreach(int row in lanes) {
            // Spread the sniper and the mortar across lanes. The original
            // sniper can manually cover an off-lane threat from anywhere.
            if(Defense(row)==0&&Buy(4,row,3,2,4,1))return true;
        }
        return false;
    }

    static bool RescueRewardForEarned(MonoBehaviour board) => ((Read(Read(board,"reward"),"newPlants") as System.Collections.IList)?.Cast<object>().Any(p=>Int(p,"ID")==3)==true);

    static void SaveCampaignCheckpoint()
    {
        // This file is a readback of the game's own successful save.
        File.Copy(Path.Combine(Application.persistentDataPath,"PlayerSaves.json"),
            Path.Combine(Folder,SupportCampaign?"SUPPORTED-CAMPAIGN-SAVE.json":"NATURAL-CAMPAIGN-SAVE.json"));
    }
}

