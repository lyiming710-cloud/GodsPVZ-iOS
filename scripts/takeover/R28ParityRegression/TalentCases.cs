// Method replay only. Capture calls at the boundary with the Unity scene.
class PlantManager { public List<Plant> plants=new(); }
class PlantAnimationEvent:Component {public Plant plant;}
class ParticlesManager {
    public static ParticlesManager instance{get;}=new();
    public List<GameObject> particles=new();
    public GameObject CreatNewParticle(int state){
        if(state!=11)throw new Exception("ice circle type");
        var g=new GameObject();particles.Add(g);return g;
    }
}
class ProjectileManager {
    public List<Projectile> projectiles=new();
    public List<Projectile> spawned=new();
    public Projectile CrateNewProjectile(int id) {
        var p=new Projectile{ID=id};
        spawned.Add(p);
        return p;
    }
}
class Grid { public Plant plant_bottom,plant_common,plant_sheath,plant_top; }
partial class Skill { public int ID=1; public void Awake(Plant p,Zombie z,Projectile shot,Damage d){} }
class Buff {
    public string name;
    public int buffType;
    public float duration;
    public bool original;
    public Plant originalPlant;
    public List<Buff> childBuffs=new();
    public float ComputingIncrement(float n,string stat)=>VikingCases.Increment(this,n,stat);
}
class StatsIncreased(string stat,float value,bool relative):Buff {
    public string valueName=stat;
    public bool multi=relative;
    public float value=value;
    public float ComputingIncrementS(float n,string stat)=>VikingCases.Child(this,n,stat);
}
class BuffManager {
    public StatsIncreased FindStatsIncreased(string key)=>added.OfType<StatsIncreased>().SingleOrDefault(b=>b.name==key);
    public List<Buff> buffs=new();
    public List<Buff> added=>buffs;
    public void AddBuff(Buff b)=>added.Add(b);
    public float GetIncrement(float n,string stat)=>0;
}
partial class Plant {
    public float pT_SSI_SwordFormationTime;
    public int order,plantType,elementLv,clique,GridX=3,GridY=3,camp=1;
    public bool skillOngoing,pC_chomperviking_devour,isDied;
    public float healthPoint=1000,maxHealthPoint=1000,attackIntervalCountdown=10,defensePoint,flash_Time,flash_Brightness;
    public float pT_chomperviking_barrelsPoint,pT_chomperviking_devourPoint;
    public Skill skill=new();
    public PlantManager plantManager=new();
    public BuffManager buffManager=new();
    public ElementManager elementManager;
    public int taunts;
    public float GetATK()=>100;
    public void GetDamageRange(Damage d,Projectile p,int id,int special){}
    public Damage GetDamage(Projectile p,int id,int special)=>TalentCases.hit(this,p,id,special);
    public void PC_NutknightTaunt()=>taunts++;
    public void PC_SSI_KillEvent(Zombie target)=>throw new InvalidOperationException("unexpected sword dispatch");
    public void PC_ChompervikingUpdateBarrels()=>refreshBarrel?.Invoke(this);
    public void Healed(float amount,Plant source) {
        if(healCallback==null)healthPoint+=amount;
        else healCallback(this,amount,source);
    }
}
static class TalentCases {
    public static Func<Plant,Projectile,int,int,Damage> hit;
    static int checks;
    static void Test(bool b,string key){if(!b)throw new Exception(key);checks++;}
    static bool Near(float a,float b)=>Math.Abs(a-b)<.001f;
    public static void Run(string oldDll,string dll) {
        hit=Replay.Load<Func<Plant,Projectile,int,int,Damage>>(dll,0x36D);
        var kill=Replay.Load<Action<Plant,Zombie>>(dll,0x37C);
        var pea=new Plant{plantType=0,ID=0};
        Test(hit(pea,null,-1,0).acrossArmor2,"sniper armor bypass");
        kill(pea,new Zombie());
        Test(pea.attackIntervalCountdown==10,"unpromoted kill");
        pea.order=1;kill(pea,new Zombie());
        Test(pea.attackIntervalCountdown==6,"sniper next shot");
        var heal=Replay.Load<Action<Plant>>(dll,0x394);
        var sun=new Plant{ID=1,order=1};
        var cells=sun.board.cells;
        for(int x=1;x<=5;x++)for(int y=1;y<=5;y++)
            cells[(x,y)]=new Grid{plant_common=new Plant(),plant_top=new Plant(),plant_bottom=new Plant(),plant_sheath=new Plant()};
        heal(sun);
        foreach(var ((x,y),cell) in cells)
            foreach(var receiver in new[]{cell.plant_bottom,cell.plant_common,cell.plant_sheath,cell.plant_top})
                Test(Near(receiver.healthPoint,Math.Abs(x-3)<=1&&Math.Abs(y-3)<=1?1120:1000),"sunflower heal bounds");
        var cherry=new Plant{ID=2,plantType=2};
        var ash=new Zombie{ashes=true,fX=11,fY=18};
        var bombs=cherry.board.projectileManager.spawned;
        kill(cherry,ash);cherry.order=1;kill(cherry,new Zombie());
        Test(bombs.Count==0,"cherry requires rank and ashes");
        kill(cherry,ash);
        var bomb=bombs.Single();
        Test(bomb.ID==28&&bomb.start.x==11&&bomb.start.y==38&&Near(bomb.payload.damagePoint,20)&&bomb.payload.damageAttribute==3,"cherry secondary damage");
        var start=Replay.Load<Action<Plant>>(dll,0x39A);
        var nut=new Plant{ID=3};
        start(nut);Test(nut.taunts==0,"unpromoted taunt");
        nut.order=1;start(nut);Test(nut.taunts==1,"planting taunt");
        var shot=new Projectile();
        var potato=new Plant{ID=4};
        Test(hit(potato,shot,0,0).stiffnessTime==0,"unpromoted mortar");
        potato.order=1;
        Test(hit(potato,shot,0,0).stiffnessTime==1,"mortar shell");
        var boom=hit(potato,null,-1,0);
        Test(boom.stiffnessTime==5&&Near(boom.damagePoint,800),"mortar explosion");
        var ice=new Plant{ID=5,elementLv=1};
        Test(Near(hit(ice,shot,1,0).elements.Last().point,250),"ice baseline");
        ice.order=1;
        Test(Near(hit(ice,shot,1,0).elements.Last().point,350),"ice promoted");
        ice.elementLv=2;
        var icicle=hit(ice,shot,20,0);
        Test(Near(icicle.elements.Last().point,630)&&Near(icicle.damagePoint,120)&&icicle.penetrationVigour==15,"icicle");
        var classify=Replay.Load<Action<Plant,List<Zombie>,List<Zombie>,Zombie,Damage>>(dll,0x3AA);
        var eater=new Plant{ID=6,order=1};
        var bites=new List<Zombie>();var meals=new List<Zombie>();
        foreach(var z in new[]{new Zombie{healthPoint=700},new Zombie{healthPoint=699},new Zombie{healthPoint=200,armor2Type=1}})
            classify(eater,bites,meals,z,new Damage());
        Test(bites.Count==2&&meals.Single().healthPoint==699,"devour boundary");
        eater.pT_chomperviking_barrelsPoint=1900;eater.pT_chomperviking_devourPoint=250;
        Replay.Load<Action<Plant>>(dll,0x381)(eater);
        Test(eater.pT_chomperviking_barrelsPoint==2000&&eater.pT_chomperviking_devourPoint==0,"barrel cap");
        var dies=Replay.Load<Func<Plant,bool>>(dll,0x35D);
        eater.healthPoint=-50;
        Test(!dies(eater)&&eater.healthPoint==1950&&eater.pT_chomperviking_barrelsPoint==0,"barrel release to healing boundary");
        var trigger=Replay.Load<Action<Plant>>(dll,0x3B8);
        var bow=new Plant{ID=7,order=1};
        var other=new Plant{ID=7};
        pea.plantManager.plants.AddRange(new[]{bow,other,pea});
        pea.clique=2;trigger(pea);
        Test(bow.buffManager.added.Count==0,"other faction");
        pea.clique=1;trigger(pea);
        var buff=(StatsIncreased)bow.buffManager.added.Single();
        Test(other.buffManager.added.Count==0&&pea.buffManager.added.Count==0&&buff.valueName=="As"&&buff.value==.15f&&buff.duration==10&&buff.multi,"crossbow buff");
        Test(hit(bow,shot,24,0).penetrationVigour==20&&hit(bow,shot,25,0).penetrationVigour==20,"crossbow");
        var old=Replay.Load<Func<Plant,float,float>>(oldDll,0x379);
        var reduction=Replay.Load<Func<Plant,float,float>>(dll,0x379);
        var hurt=Replay.Load<Action<Plant,Damage,Projectile>>(dll,0x3B3);
        foreach(int id in new[]{49,7})foreach(int rank in new[]{0,1,3})foreach(bool active in new[]{false,true}) {
            var plant=new Plant{ID=id,order=rank,skillOngoing=active,elementManager=new()};
            float expected=id==49&&rank>0&&!active?70:100;
            Test(old(plant,100)==0,"old reduction control");
            Test(reduction(plant,100)==expected,"standalone reduction");
            hurt(plant,new Damage(),null);
            Test(plant.healthPoint==1000-expected,"inlined reduction once");
        }
        Console.WriteLine($"PASS {checks} talent checks including 100 sunflower layer/cell checks and 12 old reduction controls");
        CheckSpecials(dll);
    }
    static void CheckSpecials(string dll) {
        int start=checks;
        var circle=Replay.Load<Action<PlantAnimationEvent,int>>(dll,0xB9);
        foreach(var (rank,lv,n) in new[]{(0,3,0),(1,1,0),(1,2,3),(1,3,6)}) {
            var mage=new Plant{ID=5,order=rank,elementLv=lv};
            var emitter=new PlantAnimationEvent{plant=mage};
            var pool=ParticlesManager.instance.particles;
            pool.Clear();
            // Supply all six possible animation callbacks. Count only actual particles.
            for(int index=0;index<6;index++)circle(emitter,index);
            Test(pool.Count==n&&pool.All(g=>g.animationEvent?.plant==mage),"ice circle count/owner");
        }
        var kill=Replay.Load<Action<Plant,Zombie>>(dll,0x38F);
        var summon=Replay.Load<Action<Plant>>(dll,0x392);
        foreach(int rank in new[]{0,1,2,3,4}) {
            var p=new Plant{ID=49,order=rank};
            var b=new StatsIncreased("Atk",1.9f,true){name="SSI_Characteristic_Atk"};
            p.buffManager.added.Add(b);
            var manager=p.board.projectileManager;
            kill(p,new Zombie());
            Test(Near(b.value,rank<1?1.9f:2f),"starfruit characteristic ceiling");
            Test(rank<3?manager.spawned.Count==0:manager.spawned.Single() is {ID:21,maxLivingTime:7} blade&&blade.origin_Plant==p,"sword rank");
            b.value=1;
            kill(p,new Zombie());
            Test(Near(b.value,rank<1?1f:1.15f),"starfruit characteristic increment");
        }
        foreach(var (rank,n) in new[]{(3,8),(4,6),(4,7),(4,9)}) {
            var p=new Plant{ID=49,order=rank};
            var blades=p.board.projectileManager.projectiles;
            for(int i=0;i<n;i++)blades.Add(new Projectile{ID=21,livingTime=1,origin_Plant=p});
            blades.Add(new Projectile{ID=21,livingTime=.99f,origin_Plant=p});
            blades.Add(new Projectile{ID=21,livingTime=1,origin_Plant=new Plant()});
            blades.Add(new Projectile{ID=21,livingTime=1,origin_Plant=p});
            blades.Last().gameObject.SetActive(false);
            summon(p);
            bool enabled=rank==4&&n>=7;
            Test(Near(p.pT_SSI_SwordFormationTime,enabled?5+(n-7)*.5f:0),"formation time");
            Test(blades.Count(q=>q.formationIndex>=0)==(enabled?7:0)&&blades.Count(q=>q.exploded)==(enabled?n-7:0),"formation split");
            Test(blades.Skip(n).All(q=>q.formationIndex<0&&!q.exploded),"sword eligibility");
        }
        Console.WriteLine($"PASS {checks-start} ice event, sword count, duration and eligibility checks");
    }
}
