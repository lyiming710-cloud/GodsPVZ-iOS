"""Compare the PC 1.0.2 plant animation sources with the unmodified R3 export."""
import argparse, json, re, tarfile, zipfile
from pathlib import Path
import UnityPy, yaml, zstandard

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('source', type=Path, help='PC 1.0.2 resources.assets')
parser.add_argument('bundle', type=Path, help='R3 artifact ZIP with the project tar.zst')
parser.add_argument('out', type=Path, help='Directory for plant-animation-deltas.json')
args = parser.parse_args()
source, bundle, out = args.source, args.bundle, args.out
# PC path IDs 1376/1377 are dormant mushroom controllers. Report them
# separately from the nine named cards in PlantsInitialValue.json.
env = UnityPy.load(str(source))
objects = {o.path_id:o for o in env.objects}
controllers = [objects[i].read_typetree() for i in range(1371,1382)]
names = {c['m_Name'] for c in controllers}


def export_index():
    """Read controller YAML, motion references and clip event blocks in one pass."""
    result = {'controllers':{},'guids':{},'clips':{}}
    with zipfile.ZipFile(bundle) as z, z.open(next(n for n in z.namelist() if n.endswith('.tar.zst'))) as f, \
         zstandard.ZstdDecompressor().stream_reader(f) as s, tarfile.open(fileobj=s,mode='r|') as archive:
        for file in archive:
            name = file.name
            if not file.isfile() or not name.endswith(('.anim.meta','.anim','.controller')):
                continue
            if name.endswith('.controller') and Path(name).stem not in names: continue
            text = archive.extractfile(file).read().decode('utf-8-sig')
            if name.endswith('.anim.meta'):
                result['guids'][re.search(r'(?m)^guid: (\w+)',text)[1]]=name[:-5]
            elif name.endswith('.anim'):
                def field(key):
                    item=re.search(r'(?m)^ +'+key+r': *(.*)$',text)
                    return item[1].strip() if item else None
                events = yaml.safe_load("m_Events:"+text.rsplit('\n  m_Events:',1)[1])['m_Events'] if '\n  m_Events:' in text else []
                result['clips'][name]=[field('m_Name'),field('m_StopTime'),field('m_LoopTime'),events]
            else:
                docs = re.split(r'(?m)^--- !u!\d+ &(-?\d+)\s*$',text)
                result['controllers'][Path(name).stem]={k:yaml.safe_load(body) for k,body in zip(docs[1::2],docs[2::2])}
    return result
out.mkdir(exist_ok=True, parents=True)
r3=export_index()


def real(v):
    return round(float(v),5)

def events(es,pc):
    # Match object presence only. PC asset IDs and R3 GUIDs use different spaces.
    return [(real(e['time']),e['functionName'],e['data'] or '',real(e['floatParameter']),e['intParameter'],
             bool(e['objectReferenceParameter']['m_PathID' if pc else 'fileID'])) for e in es]
def tx(t,destination,names=None):
    # Preserve authored edge priority and condition order on both sides.
    v = [destination]
    for k in ['m_HasExitTime','m_ExitTime','m_TransitionDuration','m_TransitionOffset','m_HasFixedDuration','m_InterruptionSource','m_OrderedInterruption','m_CanTransitionToSelf']:
        v.append(real(t[k]))
    if names is None:
        cond=[(c['m_ConditionMode'],c['m_ConditionEvent'],real(c['m_EventTreshold'])) for c in t['m_Conditions']]
    else:
        cond=[(q['m_ConditionMode'],names[q['m_EventID']],real(q['m_EventThreshold'])) for c in t['m_ConditionConstantArray'] for q in [c['data']]]
    return v+[cond]

results={}
for pc in controllers:
    name=pc['m_Name']
    docs=r3['controllers'][name]
    result={'layers':0,'states':0,'events':0,'edges':0,'diffs':[]}
    results[name]=result
    def compare(k,l,r):
        if l!=r:result['diffs'].append((k,l,r))
    def obj(ref,kind):return docs[str(ref['fileID'])][kind]
    imp=next(d['AnimatorController'] for d in docs.values() if 'AnimatorController' in d)
    c=pc['m_Controller']
    tos=dict(pc['m_TOS'])
    params={tos[val['m_ID']]:val['m_Type'] for val in c['m_Values']['data']['m_ValueArray']}
    compare('params',params,{e['m_Name']:e['m_Type'] for e in imp['m_AnimatorParameters']})
    result['skill_param']='skill' in params
    compare('layer count',len(c['m_LayerArray']),len(imp['m_AnimatorLayers']))
    for lay,export in zip(c['m_LayerArray'],imp['m_AnimatorLayers']):
        result['layers']+=1
        layer=lay['data']
        label=tos[layer['m_Binding']]
        compare('layer',label,export['m_Name'])
        states=c['m_StateMachineArray'][layer['m_StateMachineIndex']]['data']
        rows=[x['data'] for x in states['m_StateConstantArray']]
        state_names=[tos[q['m_NameID']] for q in rows]
        machine=obj(export['m_StateMachine'],'AnimatorStateMachine')
        def state_name(link):
            return obj(link,'AnimatorState')['m_Name'] if link['fileID'] else None
        lookup={state_name(q['m_State']):obj(q['m_State'],'AnimatorState') for q in machine['m_ChildStates']}
        compare(label+' state list',sorted(state_names),sorted(lookup))
        compare(label+' default',state_names[states['m_DefaultState']],state_name(machine['m_DefaultState']))
        def compare_edges(tag,edges,links):
            def edge(e):
                dest=e['m_DestinationState']
                # The CherryBlaster exit points to a selector. Its PC name
                # explicitly ends in ' -> Exit' and R3 serializes m_IsExit.
                if tos[e['m_FullPathID']].endswith(' -> Exit'):
                    return tx(e,'Exit',tos)
                return tx(e,state_names[dest] if dest<len(state_names) else dest,tos)
            def link(t):return tx(t,'Exit' if t['m_IsExit'] else state_name(t['m_DstState']))
            compare(tag+' transitions',[edge(e['data']) for e in edges],[link(obj(q,'AnimatorStateTransition')) for q in links])
            result['edges']+=len(edges)
        compare_edges(label+' AnyState',states['m_AnyStateTransitionConstantArray'],machine['m_AnyStateTransitions'])
        for original,st in zip(rows,state_names):
            tag=label+'/'+st
            if st not in lookup: continue
            result['states']+=1
            target=lookup[st]
            compare(tag+' speed',(real(original['m_Speed']),tos.get(original['m_SpeedParamID']) or ''),(real(target['m_Speed']),target.get('m_SpeedParameter') or '' if target.get('m_SpeedParameterActive') else ''))
            compare_edges(tag,original['m_TransitionConstantArray'],target['m_Transitions'])
            ids=[v['data']['m_ClipID'] for tree in original['m_BlendTreeConstantArray'] for v in tree['data']['m_NodeArray'] if v['data']['m_ClipID']<len(pc['m_AnimationClips'])]
            if not ids:
                compare(tag+' no clip',0,target['m_Motion']['fileID'])
                continue
            compare(tag+' single clip',1,len(ids))
            path=pc['m_AnimationClips'][ids[0]]['m_PathID']
            clip=objects[path].read_typetree()
            exported=r3['clips'][r3['guids'][target['m_Motion']['guid']]]
            compare(tag+' motion',clip['m_Name'],exported[0])
            compare(tag+' length and loop',(real(clip['m_MuscleClip']['m_StopTime']),clip['m_MuscleClip']['m_LoopTime']),(real(exported[1]),bool(int(exported[2]))))
            result['events']+=len(clip['m_Events'])
            compare(tag+' events',events(clip['m_Events'],True),events(exported[3],False))
    print(name, 'differences', len(result['diffs']))

named = [v for k,v in results.items() if k not in ('PuffShroom','PuffShroomProducer')]
print('Named controllers',len(named),{k:sum(row[k] for row in named)
                                      for k in ('layers','states','edges','events')})
(out/'plant-animation-deltas.json').write_text(json.dumps(results,ensure_ascii=False,indent=2),encoding='utf8')
if any(r['diffs'] for r in results.values()):
    raise SystemExit(1)
