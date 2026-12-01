using System;
using System.IO;
using System.Linq;
using UnityEngine;

public static partial class GodsPVZGameplayAuditR28
{
    const string CampaignName="R28-Natural-Campaign";
    static bool NaturalCampaign => DesktopPlay &&
        (CampaignCase=="natural_campaign_1_4"||CampaignCase=="natural_campaign_resume_2");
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
        RequireObserved("normal_campaign_progression",
            report.player_name==CampaignName&&report.save_level_before==CampaignLevel,
            "player="+report.player_name+" unlocked="+report.save_level_before+" expected="+CampaignLevel);
        var config=Path.Combine(Application.streamingAssetsPath,"jsons/BoardData/Config/Adventure",CampaignLevel+".json");
        report.original_config_sha256=Sha(config);
    }

    static void LoadEarnedCampaignCheckpoint()
    {
        string checkpoint=Environment.GetEnvironmentVariable("GODSPVZ_CAMPAIGN_EARNED_CHECKPOINT");
        if(!NaturalCampaign||String.IsNullOrEmpty(checkpoint))return;
        Directory.CreateDirectory(Application.persistentDataPath);
        File.Copy(checkpoint,Path.Combine(Application.persistentDataPath,"PlayerSaves.json"));
    }

    static Action[] CampaignUpgrades() => new Action[] {
        Tap("AlmanacOnclick","MainUIController"), Tap("OpenPlantHome","AlmanacUIController"),
        ()=>MenuPoint(AlmanacCard(0).gameObject,"open the saved sniper in the plant almanac"),
        PathTap("/LvUp/LevelSelector/NextLevel"), Tap("Button_LevelUp","Almanac_PlantDetail"),
        PathTap("/LvUp/LevelSelector/NextLevel"), Tap("Button_LevelUp","Almanac_PlantDetail"),
        ()=> {
            int level=Int(SavedPlant(CurrentSave(),0),"level");
            RequireObserved("sniper_upgraded_with_earned_rewards",level==3,
                "sniper level="+level+" coins left="+F(CurrentSave(),"coins"));
            Screenshot("earned-sniper-upgrades");
        },
        Tap("ClosePlantDetial","AlmanacUIController"),
        PathTap("/PlantHome/Return"), Tap("ReturnMain","AlmanacUIController")
    };

    static bool ApplyEarnedCampaignUpgrades()
    {
        var actions=CampaignUpgrades();
        if(campaignUpgradeStep==actions.Length)return true;
        actions[campaignUpgradeStep++]();
        return false;
    }

    static bool CampaignSkillAvailable(MonoBehaviour plant) => Instance(plant)!=rejectedSkillPlant||Time.time>=rejectedSkillUntil;

    static MonoBehaviour CampaignSkillTarget(Component plant,out Vector2 point)
    {
        point=Vector2.zero;
        int homeRow=Int(plant,"GridY");
        int plantId=Int(plant,"ID");
        var visible=All("Zombie").Where(z=>Bool(z,"isOnBoard")&&!Bool(z,"isDying")&&!Bool(z,"isDied")&&
            ScreenPoint(z.transform.position,out _)).ToArray();
        bool full=Int(Read(plant,"skill"),"chargedLayer")>=Int(Read(plant,"skill"),"maxChargedLayer");
        var threat=visible.Where(z=>Int(z,"gridY")!=homeRow||Int(z,"gridX")<=4||full)
            .OrderBy(z=>z.transform.position.x).FirstOrDefault();
        if(threat==null)return null;
        var aim=threat.transform.position;
        aim.x=Convert.ToSingle(Read(threat,"fX"));
        aim.y=Convert.ToSingle(Read(threat,"fY"));
        if(plantId==0)aim.y+=Convert.ToSingle(Read(threat,"fH"))*.25f;
        // Mortar shells take time to arrive. Aim the impact at the lawn,
        // slightly ahead of the visible zombie rather than at its head.
        if(plantId==4)aim.x=Math.Max(aim.x-.35f,Camera.main.ViewportToWorldPoint(new Vector3(.035f,0,10)).x);
        return ScreenPoint(aim,out point)?threat:null;
    }

    static MonoBehaviour NextCampaignSeed()
    {
        // One slot for each plant naturally unlocked by the preceding victories.
        int[] available=CampaignLevel==1?new[]{0}:CampaignLevel==2?new[]{0,4}:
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
        if(CampaignTargetCell(board,Read(mouse,"plantPrefabOnHand"),campaignPlantColumn,campaignPlantRow,out var point)) {
            Request(point,"plant "+report.selected_plant_id+" at column "+campaignPlantColumn+" lane "+campaignPlantRow);
        }else {
            Request(new Vector2(Screen.width*.5f,Screen.height*.5f),"cancel planting on a newly occupied or unavailable cell",mouseButton:1);
        }
        return true;
    }

    static bool BuyCampaignPlant(MonoBehaviour board,MonoBehaviour[] plants)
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

        // A cherry is an emergency response. Spend on it when several visible
        // zombies share a lane and its regular defenders are getting overrun.
        foreach(int row in lanes) {
            if(Threat(row)<3||!enemies.Any(z=>Int(z,"gridY")==row&&Int(z,"gridX")<=6))continue;
            if(Buy(2,row,3,4,2,5))return true;
        }
        // Fund the economy from the starting budget. Keep sun producers behind
        // defenders and away from the currently most threatened lanes.
        int sunflowers=plants.Count(p=>Int(p,"ID")==1);
        if(sunflowers<2&&enemies.All(z=>Int(z,"gridX")>3)) {
            foreach(int row in opening.OrderBy(Threat).ThenByDescending(Defense))
                if(!plants.Any(p=>Int(p,"ID")==1&&Int(p,"GridY")==row)&&Buy(1,row,1,2))return true;
        }
        foreach(int row in lanes) {
            if(Defense(row)==0&&Buy(0,row,2,1,3))return true;
        }
        foreach(int row in lanes) {
            // Spread the sniper and the mortar across lanes. The original
            // sniper can manually cover an off-lane threat from anywhere.
            if(Defense(row)==0&&Buy(4,row,2,1,3))return true;
        }
        return false;
    }

    static void SaveCampaignCheckpoint()
    {
        // This file is a readback of the game's own successful save.
        File.Copy(Path.Combine(Application.persistentDataPath,"PlayerSaves.json"),
            Path.Combine(Folder,"NATURAL-CAMPAIGN-SAVE.json"));
    }
}

