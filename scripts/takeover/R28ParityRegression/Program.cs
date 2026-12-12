using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using C = Mono.Cecil;

// Re-scope the candidate's method bytes to small observable collaborators.
// Do not translate branches, float arithmetic, exception clauses or locals.
static class Replay {
    static Type Scope(C.TypeReference t) => t.FullName switch {
        "System.String"=>typeof(string), "System.Single[]"=>typeof(float[]), "System.Object[]"=>typeof(object[]),
        "System.Collections.Generic.List`1<System.Object>"=>typeof(List<object>),
        "System.Collections.Generic.List`1<Buff>"=>typeof(List<Buff>),
        "System.Collections.Generic.List`1/Enumerator<Buff>"=>typeof(List<Buff>.Enumerator),
        "System.IntPtr"=>typeof(IntPtr), "System.Object"=>typeof(object), "Zombie[]"=>typeof(Zombie[]),
        "System.Collections.Generic.List`1<SkillData>"=>typeof(List<SkillData>),
        "UnityEngine.Vector3[]"=>typeof(Vector3[]),
        "System.Collections.Generic.List`1<Projectile>"=>typeof(List<Projectile>),
        "System.Collections.Generic.List`1/Enumerator<Projectile>"=>typeof(List<Projectile>.Enumerator),
        "System.NullReferenceException"=>typeof(NullReferenceException),
        "System.Collections.Generic.List`1<Plant>"=>typeof(List<Plant>),
        "System.Collections.Generic.List`1/Enumerator<Plant>"=>typeof(List<Plant>.Enumerator),
        "System.Single"=>typeof(float), "System.Int32"=>typeof(int), "System.Boolean"=>typeof(bool),
        "UnityEngine.Object"=>typeof(EngineObject), "UnityEngine.Component"=>typeof(Component),
        "System.IDisposable"=>typeof(IDisposable), "System.MathF"=>typeof(MathF),
        "System.Collections.Generic.List`1<Element>"=>typeof(List<Element>),
        "System.Collections.Generic.List`1<Team>"=>typeof(List<Team>),
        "System.Collections.Generic.List`1<UnityEngine.GameObject>"=>typeof(List<GameObject>),
        "System.Collections.Generic.List`1<UnityEngine.Sprite>"=>typeof(List<Sprite>),
        "System.Collections.Generic.List`1<Zombie>"=>typeof(List<Zombie>),
        "System.Collections.Generic.List`1/Enumerator<Element>"=>typeof(List<Element>.Enumerator),
        "System.Collections.Generic.List`1/Enumerator<Zombie>"=>typeof(List<Zombie>.Enumerator),
        _ => typeof(Replay).Assembly.GetType(t.Name,true)
    };
    static int Remap(DynamicILInfo info,object op) {
        if(op is C.TypeReference t)return info.GetTokenFor(Scope(t).TypeHandle);
        var m=(C.MemberReference)op;
        if(m.DeclaringType.FullName is "System.Math" or "System.MathF") {
            var arg=((C.MethodReference)m).Parameters.Select(p=>Scope(p.ParameterType)).ToArray();
            var math=m.DeclaringType.Name=="Math"?typeof(Math):typeof(MathF);
            return info.GetTokenFor(math.GetMethod(m.Name,arg).MethodHandle);
        }
        var type=Scope(m.DeclaringType);
        if(op is C.FieldReference)return info.GetTokenFor(type.GetField(m.Name).FieldHandle,type.TypeHandle);
        MethodBase method=m.Name==".ctor"?type.GetConstructors().Single(c=>c.GetParameters().Length==((C.MethodReference)m).Parameters.Count):type.GetMethod(m.Name);
        return info.GetTokenFor(method.MethodHandle,type.TypeHandle);
    }
    public static T Load<T>(string dll,int rid) where T:Delegate {
        using var file=File.OpenRead(dll);
        using var pe=new PEReader(file);
        using var module=C.ModuleDefinition.ReadModule(dll);
        var m=(C.MethodDefinition)module.LookupToken(0x06000000+rid);
        var sig=typeof(T).GetMethod("Invoke");
        var dm=new DynamicMethod(m.Name,sig.ReturnType,sig.GetParameters().Select(p=>p.ParameterType).ToArray(),typeof(Replay),true);
        var info=dm.GetDynamicILInfo();
        var locals=SignatureHelper.GetLocalVarSigHelper();
        foreach(var v in m.Body.Variables)locals.AddArgument(Scope(v.VariableType));
        info.SetLocalSignature(locals.GetSignature());
        var bytes=pe.GetMethodBody(m.RVA).GetILBytes();
        foreach(var i in m.Body.Instructions) {
            if(i.OpCode==C.Cil.OpCodes.Ldstr)
                BitConverter.GetBytes(info.GetTokenFor((string)i.Operand)).CopyTo(bytes,i.Offset+i.OpCode.Size);
            if(i.Operand is C.MemberReference)
                BitConverter.GetBytes(Remap(info,i.Operand)).CopyTo(bytes,i.Offset+i.OpCode.Size);
        }
        if(m.Body.HasExceptionHandlers) {
            var raw=pe.GetSectionData(m.RVA);
            int eh=(12+bytes.Length+3)&~3;
            var header=raw.GetContent(eh,4);
            int size=header[1]+(header[2]<<8)+(header[3]<<16);
            info.SetExceptions(raw.GetContent(eh,size).ToArray());
        }
        info.SetCode(bytes,m.Body.MaxStackSize);
        return dm.CreateDelegate<T>();
    }
}

class Element {
    public float burstTime;
    public float point=10; public int type=0;
    public Element(){}
    public Element(int t,float n,Damage source,bool active){type=t;point=n;}
}
class Damage {
    public bool anti_air_able,anti_submarine_able,noResidue;
    public int camp,damageAttribute;
    public Plant sourcePlant;
    public Board board;
    public float penetrationVigour,stiffnessTime;
    public void AddElement(Element e)=>elements.Add(e);
    public float damagePoint=100;
    public bool acrossArmor1,acrossArmor2;
    public List<Element> elements=new(){new Element()};
}
class ElementManager {
    public Plant plant=new();
    public Zombie zombie=null;
    public Element element=new();
    public Element GetElement(int type)=>element;
    public int calls;
    public void ToEffect(Element e)=>calls++;
}
class EngineObject {
    public bool destroyed;
    public static bool op_Implicit(EngineObject value)=>value!=null&&!value.destroyed;
    public static bool op_Equality(EngineObject a,EngineObject b)=>!op_Inequality(a,b);
    public static bool op_Inequality(EngineObject a,EngineObject b)=>a!=b&&(op_Implicit(a)||op_Implicit(b));
}
class Component:EngineObject {
    private GameObject owner;
    public GameObject gameObject=>owner??=new();
    public Transform transform=>gameObject.transform;
    public Image GetComponent()=>((Transform)this).image;
}
class GameObject:EngineObject {
    public PlantAnimationEvent GetComponent()=>animationEvent??=new();
    public PlantAnimationEvent animationEvent;
    public bool activeSelf{get;private set;}=true;
    public void SetActive(bool visible)=>activeSelf=visible;
    public Transform transform{get;}=new();
}
struct Vector3(float x,float y,float z) {public float x=x,y=y,z=z;public static Vector3 zero=>default;}
struct Color(float r,float g,float b,float a) {public float r=r,g=g,b=b,a=a;}
record struct Vector2(float x,float y);
class Sprite {}
class Image { public Sprite sprite{get;set;} public float fillAmount{get;set;} }
class Transform:Component {
    public Vector3 position{get;set;}
    public Image image=new();
    public Transform GetChild(int i)=>i==1?this:throw new Exception("wrong marker child");
}
class RectTransform {
    public Vector2 pivot{get;set;}
    public Vector2 anchoredPosition{get;set;}
    public Vector2 anchorMin{get;set;}
    public Vector2 anchorMax{get;set;}
}
class TMP_Text {public int alignment{get;set;}}
class TMP_UiFrameRateCounter {
    public TMP_Text m_TextMeshPro=new();
    public RectTransform m_frameCounter_transform=new();
}
class BoardConfig {public Vector3 GetGridPosition(int x,int y)=>new(x*114,y*88,7);}
class Board:EngineObject {
    public ProjectileManager projectileManager=new();
    public Dictionary<(int,int),Grid> cells=new();
    public Grid GetGrid(int x,int y)=>cells.GetValueOrDefault((x,y));
    public ZombieManager zombieManager=new();
    public BoardConfig boardConfig=new();
    public bool gameStart=true,gamePause=false;
}
class MouseManager {
    public Board board=new();
    public Plant plantPrefabOnHand=new(),plantPrefabPreview=new();
    public int GridX=3,GridY=2;
}
partial class Plant:Component {
    public Board board=new();
    public bool isOnField=true,active=true,isSleep=false,legal=true;
    public int ID=2,state=1,updated=0;
    public float animation=0;
    public bool TestPlanting(int x,int y)=>legal&&x==3&&y==2;
    public void Update_Color()=>updated++;
    public void Dithering_Animation(float amount)=>animation+=amount;
    public byte GetElementPreference(int type)=>0;
}
class ZombieManager {public List<Zombie> zombieList=new();}
class Projectile:Component {
    public Plant origin_Plant;
    public float livingTime,maxLivingTime,formationDuration;
    public int formationIndex=-1;
    public bool exploded;
    public void PC_LightSaber_TurnToSwordFormation(int index,float duration){formationIndex=index;formationDuration=duration;}
    public void PC_LightSaber_Explosion()=>exploded=true;
    public Vector3 start;
    public Damage payload;
    public void Initial(Vector3 origin,Vector3 v,Vector3 a,float h,int index,Plant owner){start=origin;origin_Plant=owner;}
    public void SetDamage(Damage d,int side)=>payload=d;
    public int ID,camp=1;
    public float fW=10,fD=10,fX=0,fY=0,fZ=70,fH=20;
    public Vector3 previousPosition=default;
    public Board board=new();
    public Zombie victim;
    public void Collision_Zombie(Zombie z)=>victim=z;
}
class Zombie:Component {
    public void DestroyZombie()=>destroyed=true;
    public float healthPoint;
    public int armor2Type;
    public bool ashes;
    public int camp=2;
    public float fW=50,fD=30,fX=0,fY=0,fZ=0,fH=90;
    public bool allowed=true;
    public bool CanAttacked()=>allowed;
    public Vector3 PreviousPosition()=>default;
    public Vector3 GetPredictedPosition(float delay)=>default;
    public float remaining=35, firstInput=-1, bodyInput=-1;
    public int armor1Type=0;
    public float armor1Point=20;
    public ElementManager elementManager=new();
    public float Hurt_Armor2(Damage damage,Projectile p)=>remaining;
    public float Hurt_Armor1(Damage damage,Projectile p) {
        firstInput=damage.damagePoint;
        return Math.Max(0,firstInput-armor1Point);
    }
    public bool Hurt_Body(Damage damage,Projectile p) {
        bodyInput=damage.damagePoint;
        return true;
    }
}
struct Team {public int id,marker;}
class Save { public int defaultTeamID=1; public List<Team> teams=new(){new(){id=1,marker=10},new(){id=2,marker=20}};}
class SeedChooserScreen {
    public int calls,loaded;
    public void Determine()=>calls++;
    public void LoadTeam_Card(Team t)=>loaded=t.marker;
}
class PropChooseSystem {
    public int loaded;
    public void LoadTeam_Prop(Team t,Save s)=>loaded=t.marker;
}
class PrepareUIController {
    public PropChooseSystem propChooseSystem=new();
    public List<GameObject> teamButton=new(){new(),new()};
    public Sprite spriteSelect0=new(),spriteSelect1=new();
    public bool folded=false;
    public void Fold_TeamList()=>folded=true;
    public Save playerSave=new();
    public int teamID=0;
    public Team currentTeam=default,loaded;
    public SeedChooserScreen seedChooserScreen=new();
    public void LoadTeam(Team t)=>loaded=t;
}
static class Program {
    static void Must(bool b,string name) {if(!b)throw new Exception(name);}
    static void Main(string[] args) {
        if(args.Length==3&&args[0]=="--viking") {
            VikingCases.Run(args[1],args[2]);
            return;
        }
        var (baseline,current)=(args[0],args[1]);
        TalentCases.Run(baseline,current);
        if(args.Length==3) SkillTables.Run(current,args[2]);
        foreach(var rid in new[]{0x45C,0x45E}) {
            var old=Replay.Load<Func<Zombie,Damage,Projectile,bool>>(baseline,rid);
            var apply=Replay.Load<Func<Zombie,Damage,Projectile,bool>>(current,rid);
            foreach(float left in new[]{0f,10f,35f,100f}) {
                var z=new Zombie{remaining=left};
                var d=new Damage();
                bool result=apply(z,d,new());
                Must(result==(left>20)&&z.firstInput==(left==0?-1:left)&&z.bodyInput==(left<=20?-1:left-20),"layer propagation");
                Must(z.elementManager.calls==(left==0?0:1),"element iteration");
                Must(d.damagePoint==(left==0||rid==0x45E&&result?100:result?left-20:left),"damage after call");
                if(left==0||left==35) {
                    var prior=new Zombie{remaining=left};
                    old(prior,new(),new());
                    Must(prior.firstInput==100&&prior.bodyInput==80,"old mismatch not detected");
                    Console.WriteLine($"{rid:X} armor2 remaining={left} old a1/body={prior.firstInput}/{prior.bodyInput} new={z.firstInput}/{z.bodyInput} (-1=not called)");
                }
            }
            foreach(bool skip1 in new[]{true,false})foreach(bool skip2 in new[]{true,false}) {
                var z=new Zombie{armor1Type=4};
                apply(z,new(){acrossArmor1=skip1,acrossArmor2=skip2},new());
                Must(z.bodyInput==(skip2?100:35)-(skip1?0:20)&&z.elementManager.calls==0,"skip or ice shield");
            }
        }
        var collide=Replay.Load<Func<Projectile,bool,bool>>(current,0x3E4);
        foreach(int id in new[]{24,25})foreach(string test in new[]{"inside","x edge","y edge","high","low","friendly","untargetable","next"}) {
            var p=new Projectile{ID=id};
            var z=new Zombie();
            p.board.zombieManager.zombieList.Add(z);
            switch(test) {
                case "x edge":p.fX=30;break;
                case "y edge":p.fY=20;break;
                case "high":p.fZ=100;break;
                case "low":p.fZ=-10;break;
                case "friendly":z.camp=1;break;
                case "untargetable":z.allowed=false;break;
                case "next":p.board.zombieManager.zombieList.Insert(0,new(){allowed=false});break;
            }
            bool hit=test is "inside" or "next";
            Must(collide(p,false)==hit&&p.victim==(hit?z:null),$"bolt {id} {test}");
        }
        var pick=Replay.Load<Action<PrepareUIController,int>>(current,0x688);
        var restore=Replay.Load<Action<PrepareUIController>>(current,0x689);
        var ui=new PrepareUIController();
        pick(ui,2);
        Must(ui.loaded.marker==20&&ui.playerSave.defaultTeamID==2,"select team two");
        ui.currentTeam=default;
        restore(ui);
        Must(ui.loaded.marker==20&&ui.seedChooserScreen.calls==2,"restore team");
        ui.playerSave.defaultTeamID=0;
        restore(ui);
        Must(ui.playerSave.defaultTeamID==0&&ui.teamID==0,"do not normalize on load");
        var show=Replay.Load<Action<PrepareUIController,Team>>(current,0x680);
        show(ui,ui.playerSave.teams[1]);
        Must(ui.seedChooserScreen.loaded==20&&ui.propChooseSystem.loaded==20&&ui.folded,"loaded team");
        Must(ui.teamButton[0].transform.image.sprite==ui.spriteSelect0&&ui.teamButton[1].transform.image.sprite==ui.spriteSelect1,"team highlight");
        Console.WriteLine("PASS 16 armor paths with 4 old-build controls, 16 bolt box/camp cases and team transitions (controlled collaborators)");
        var preview=Replay.Load<Action<MouseManager>>(current,0x1C5);
        var mouse=new MouseManager();
        preview(mouse);
        var at=mouse.plantPrefabPreview.transform.position;
        Must(at.x==399&&at.y==220&&at.z==0,"cell center");
        mouse.plantPrefabOnHand.legal=false;
        preview(mouse);
        Must(!mouse.plantPrefabPreview.gameObject.activeSelf,"forbidden placement");
        mouse.plantPrefabPreview.destroyed=true;
        mouse.plantPrefabOnHand=null;
        preview(mouse);
        var tick=Replay.Load<Action<Plant>>(current,0x34D);
        var plant=new Plant();
        tick(plant);
        Must(plant.updated==1&&plant.animation==2,"fixed step");
        plant.board.destroyed=true;
        plant.active=false;
        tick(plant);
        Must(plant.updated==1&&plant.animation==2,"destroyed board");
        var tint=Replay.Load<Func<ElementManager,Color>>(current,0x128);
        var manager=new ElementManager();
        manager.element.point=20000;
        Must(tint(manager).r==.3f,"full strength tint");
        manager.zombie=new();
        manager.element.point=0;
        var white=tint(manager);
        Must(white.r==1&&white.g==1&&white.b==1&&white.a==1,"no tint");
        var corner=Replay.Load<Action<TMP_UiFrameRateCounter,int>>(current,0x7D3);
        for(int i=0;i<4;i++) {
            var counter=new TMP_UiFrameRateCounter();
            corner(counter,i);
            var rt=counter.m_frameCounter_transform;
            Must(rt.pivot==new Vector2(i/2,1-i%2)&&rt.pivot==rt.anchoredPosition&&rt.anchorMin==rt.anchorMax
                 &&rt.anchorMin==new Vector2(i<2?.01f:.99f,i%2==0?.99f:.01f)
                 &&counter.m_TextMeshPro.alignment==new[]{257,1025,260,1028}[i],"corner "+i);
        }
        Console.WriteLine("PASS cell center, forbidden and destroyed previews, plant tick, freeze tint and four TMP corners");
    }
}
