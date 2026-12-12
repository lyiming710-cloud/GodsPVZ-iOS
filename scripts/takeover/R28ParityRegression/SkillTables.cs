using System.Text.Json;
using System.Globalization;

partial class Skill {
    public float duration,chargeTicking,maxChargeTicking;
    public int maxChargedLayer;
    public float[] value_float=new float[9];
}
class SkillData {
    public float[] duration,chargeTickings,maxChargeTickings,floats;
    public int[] maxChargeLayer;
    public static Action<SkillData> fix;
    public void Fixes()=>fix(this);
}
class SkillDataList { public List<SkillData> skillData=new(); }
static class SkillManager { public static SkillDataList skillDataList=new(); }
static class SkillTables {
    delegate void Update(ref Skill skill,int index,int level);
    delegate void Copy(SkillData data,ref Skill skill,int level);
    public static void Run(string dll,string folder) {
        SkillData.fix=Replay.Load<Action<SkillData>>(dll,0x522);
        var update=Replay.Load<Update>(dll,0x4FE);
        var copy=Replay.Load<Copy>(dll,0x523);
        int rows=0;
        var json=new JsonSerializerOptions{IncludeFields=true};
        var list=SkillManager.skillDataList.skillData;
        foreach(var path in Directory.EnumerateFiles(folder,"*.json").OrderBy(p=>int.Parse(Path.GetFileNameWithoutExtension(p),CultureInfo.InvariantCulture))) {
            int id=list.Count;
            if(Path.GetFileNameWithoutExtension(path)!=id.ToString(CultureInfo.InvariantCulture))throw new Exception("skill files not consecutive");
            var text=File.ReadAllText(path);
            list.Add(JsonSerializer.Deserialize<SkillData>(text,json));
            // Independent expected data. A call that modifies its source must not change the oracle.
            var expected=JsonSerializer.Deserialize<SkillData>(text,json);
            for(int lv=1;lv<=9;lv++) {
                int k=lv-1;
                var updated=new Skill{value_float=Enumerable.Repeat(float.NaN,9).ToArray()};
                var cloned=new Skill{value_float=Enumerable.Repeat(float.NaN,9).ToArray()};
                update(ref updated,id,lv);
                copy(list[id],ref cloned,lv);
                foreach(var s in new[]{updated,cloned}) {
                    if(expected.duration[k]!=s.duration||expected.chargeTickings[k]!=s.chargeTicking||
                       expected.maxChargeTickings[k]!=s.maxChargeTicking||expected.maxChargeLayer[k]!=s.maxChargedLayer||
                       Enumerable.Range(0,9).Any(i=>s.value_float[i]!=expected.floats[9*i+k]))
                        throw new Exception($"skill {id}, level {lv}, route {(s==updated?"update":"clone")}");
                }
                rows++;
            }
        }
        if(list.Count!=512)throw new Exception($"expected 512 skill table entries, got {list.Count}");
        Console.WriteLine($"PASS {list.Count} skill files, {rows} level rows via both Update and Clone, 13 values per row per route");
    }
}
