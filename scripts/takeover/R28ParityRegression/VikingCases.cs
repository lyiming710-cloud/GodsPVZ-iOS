using System.Text.Json;

// Keep clocks, rendering and target removal at the boundary. Execute the game
// bodies for consumption, the end callback, healing, cold and both buff levels.
class DamageText {
    public static float? shown;
    public static DamageText CreatDamageText(float amount,int type,Vector3 position) {
        if(type!=1)throw new Exception("unexpected heal indicator");
        shown=amount;
        return new DamageText();
    }
}
class ResourceManager {
    public static List<Sprite> plantSprites=Enumerable.Range(0,22).Select(_=>new Sprite()).ToList();
}
class GlobalStaticVars {
    public static (List<GameObject> targets,string part,Sprite sprite) change;
    public static bool ChangeSprite(List<GameObject> objects,string part,Sprite sprite) {
        change=(objects,part,sprite);
        return true;
    }
}
class Animator:EngineObject {
    public string trigger;
    public float GetFloat(int id)=>1;
    public void SetFloat(int id,float value){}
    public void SetTrigger(string s)=>trigger=s;
}
partial class Plant {
    public Animator animator=new();
    public static int Ani_SpeedHash=1,Ani_AttackSpeedHash=2;
    public float fZ,fY,fH,updateRate=1;
    public Action<Plant,float,Plant> healCallback;
    public List<GameObject> UI_Characteristic=[new()],animationSprites=new();
    public Action<Plant> refreshBarrel,finishDevour;
    public void PC_ChompervikingDevourEnd()=>finishDevour(this);
    public void ResetUpdateRate(float rate) {} // animator notifications
    public float GetAS()=>updateRate;
}

static class VikingCases {
    public static Func<Buff,float,string,float> Increment;
    public static Func<StatsIncreased,float,string,float> Child;
    static int passed;
    static void Assert(bool rule,string name) {
        if(!rule)throw new Exception(name);
        passed++;
    }
    static bool Near(float a,float b)=>Math.Abs(a-b)<.0001f;
    public static void Run(string dll,string skills) {
        var classify=Replay.Load<Action<Plant,List<Zombie>,List<Zombie>,Zombie,Damage>>(dll,0x3AA);
        var swallow=Replay.Load<Action<Plant,Zombie>>(dll,0x380);
        var end=Replay.Load<Action<Plant>>(dll,0x381);
        var heal=Replay.Load<Action<Plant,float,Plant>>(dll,0x378);
        var die=Replay.Load<Func<Plant,bool>>(dll,0x35D);
        var animationEnd=Replay.Load<Action<PlantAnimationEvent>>(dll,0xB5);
        var refresh=Replay.Load<Action<Plant>>(dll,0x382);
        var p=new Plant{ID=6,order=1,healCallback=heal,refreshBarrel=refresh,finishDevour=end};
        var listener=new PlantAnimationEvent{plant=p};
        var image=p.UI_Characteristic[0].transform.image;
        foreach(var (points,index) in new[]{(0,19),(1499,19),(1500,20),(1999,20),(2000,21)}) {
            p.pT_chomperviking_barrelsPoint=points;
            GlobalStaticVars.change=default;
            image.fillAmount=-1;
            refresh(p);
            Assert(Near(image.fillAmount,points/2000f)&&
                GlobalStaticVars.change==(p.animationSprites,"VikingChomper_Barrels",ResourceManager.plantSprites[index]),"barrel fill and sprite");
        }
        foreach(var (hp,a1,a2,edible) in new[]{(699f,0,0,true),(700f,0,0,false),(701f,0,0,false),
            (1f,1,0,false),(1f,0,2,false),(1f,1,2,false)}) {
            var z=new Zombie{healthPoint=hp,armor1Type=a1,armor2Type=a2};
            var hits=new List<Zombie>();
            var food=new List<Zombie>();
            classify(p,hits,food,z,new Damage{damagePoint=100});
            Assert(food.Contains(z)==edible&&hits.Contains(z)!=edible,"armor / strict threshold");
        }
        foreach(int rank in new[]{0,1,2}) {
            p.order=rank;
            p.pT_chomperviking_barrelsPoint=0;
            foreach(int hp in new[]{270,720}) {
                var z=new Zombie{healthPoint=hp};
                swallow(p,z);
                Assert(z.destroyed&&p.animator.trigger=="DevourTrigger"&&p.pC_chomperviking_devour,"devour");
            }
            float expected=rank>0?396:0;
            Assert(Near(p.pT_chomperviking_devourPoint,expected)&&p.pT_chomperviking_barrelsPoint==0,"pending");
            image.fillAmount=-1;
            animationEnd(listener);
            Assert(rank==0?image.fillAmount==-1:Near(image.fillAmount,expected/2000f),"animation event to gauge");
            Assert(!p.pC_chomperviking_devour&&p.pT_chomperviking_devourPoint==0&&Near(p.pT_chomperviking_barrelsPoint,expected),"commit");
            Console.WriteLine($"rank={rank} devoured=270+720 stored={p.pT_chomperviking_barrelsPoint}");
        }
        foreach(var (hp,wine,shouldDie,after,spent) in new[]{
                 (-30f,100f,false,70f,true),(-100f,100f,false,0f,true),
                 (-101f,100f,true,-101f,false),(0f,100f,false,0f,false),
                 (-10f,0f,true,-10f,false),(-50f,2000f,false,1000f,true)}) {
            p.healthPoint=hp;
            p.pT_chomperviking_barrelsPoint=wine;
            DamageText.shown=null;
            image.fillAmount=-1;
            bool dead=die(p);
            Assert(image.fillAmount==(spent?0f:-1f),"barrel gauge after fatal check");
            Console.WriteLine($"hp={hp} wine={wine} -> hp={p.healthPoint} wine={p.pT_chomperviking_barrelsPoint} dies={dead} indicator={DamageText.shown}");
            Assert(dead==shouldDie&&p.healthPoint==after&&p.pT_chomperviking_barrelsPoint==(spent?0:wine),"fatal threshold and clamp");
            Assert(spent?DamageText.shown==wine:DamageText.shown==null,"heal indicator");
        }
        var cold=Replay.Load<Action<Plant>>(dll,0x3A7);
        foreach(int id in new[]{6,5,7}) {
            var q=new Plant{ID=id,elementManager=new()};
            var e=q.elementManager.element;
            e.point=1500;
            cold(q);
            float chill=q.updateRate;
            e.burstTime=1;
            cold(q);
            float frozen=q.updateRate;
            e.burstTime=0;e.point=0;
            cold(q);
            Console.WriteLine($"ID={id} chill={chill} burst={frozen} cleared={q.updateRate}");
            Assert(Near(chill,id==7?.9f:1)&&frozen==(id==5?1:0)&&q.updateRate==1,"cold immunity vs burst");
        }

        var awake=Replay.Load<Action<Plant,Zombie,Projectile,Damage>>(dll,0x511);
        Increment=Replay.Load<Func<Buff,float,string,float>>(dll,0xF3);
        Child=Replay.Load<Func<StatsIncreased,float,string,float>>(dll,0xF8);
        var increase=Replay.Load<Func<BuffManager,float,string,float>>(dll,0x104);
        var data=JsonSerializer.Deserialize<SkillData>(File.ReadAllText(Path.Combine(skills,"19.json")),new JsonSerializerOptions{IncludeFields=true});
        for(int i=0;i<9;i++) {
            var q=new Plant{ID=6,skillOngoing=true};
            for(int k=0;k<9;k++)q.skill.value_float[k]=data.floats[k*9+i];
            awake(q,null,null,null);
            var buff=q.buffManager.buffs.Single();
            var addAtk=increase(q.buffManager,100,"Atk");
            var addRate=increase(q.buffManager,1,"As");
            Console.WriteLine($"skill lv={i+1} atk+={addAtk} rate+={addRate} duration(table)={data.duration[i]}");
            Assert(buff.originalPlant==q&&buff.buffType==2&&buff.childBuffs.Single().originalPlant==q,"ownership");
            Assert(Near(addAtk,100*data.floats[i])&&Near(addRate,data.floats[9+i])&&increase(q.buffManager,100,"Def")==0,"paired skill increments");
        }
        Console.WriteLine($"PASS Viking assertions={passed}");
    }
}
