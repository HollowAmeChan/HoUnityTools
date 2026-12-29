"""Build a diagnostic HoFace Value v1 + IR v2 pair for explicit baked shapes, offline."""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re


def check(ok, message):
    if not ok:
        raise ValueError(message)


def unique(pairs):
    row = dict(pairs)
    check(len(row)==len(pairs), 'Duplicate field')
    return row


def convert(body, map_rows=None):
    h = json.loads(body.decode('utf-8-sig'), object_pairs_hook=unique)
    check(h['format']=='ho-character-handoff' and h['version']==1, 'Expected a handoff v1 receipt')
    keys = h['face']['keys']
    meshes = h['face']['meshes']
    check(keys and meshes and len(set(keys))==len(keys) and len(set(meshes))==len(meshes)
          and set(meshes)<=set(h['meshes']), 'Missing or ambiguous face scope')
    for dst in h['correctiveTargets']:
        check(dst['mesh'] not in meshes or dst['key'] not in keys, 'Corrective owns this face key')
    routes = {k:k for k in keys} if map_rows is None else map_rows
    check(type(routes) is dict and set(routes)==set(keys), 'Specify one raw input for each planned face key')
    check(all(isinstance(v,str) and re.fullmatch('[A-Za-z_][A-Za-z_0-9]*',v) for v in routes.values()) and
          len(set(routes.values()))==len(keys), 'Expected distinct, simple raw identifiers')
    value = dict(format='ho-face-value',version=1,displayName='Baked face input check', inputs=[], outputs=[])
    direct = dict(id='mix',name='Independent shapes',type='direct',normalize=False, children=[])
    graph = dict(format='ho-face-ir',version=2,id='ho.baked.diagnostic',displayName='Baked shape check',
                 root='mix', parameters=[], targets=[], nodes=[])
    index = dict(handoffSha256=hashlib.sha256(body).hexdigest(),routes=[])
    for i,key in enumerate(keys):
        raw, alias, param, node = routes[key], f'in{i}', f'Face/{i}', f'p{i}'
        value['inputs'].append(dict(parameter=alias,expression=raw,defaultValue=0))
        value['outputs'].append(dict(parameter=param,expression=f'clamp({alias},0,1)',defaultValue=0))
        graph['parameters'].append(dict(name=param,defaultValue=0,min=0,max=1))
        graph['targets'].append(dict(id=key,min=0,max=1))
        graph['nodes'].append(dict(id=node,name=key,type='pose',weights=[dict(target=key,value=1)]))
        direct['children'].append(dict(node=node,weight=1,weightParameter=param))
        index['routes'].append(dict(raw=raw,key=key))
    graph['nodes'].append(direct)
    return value, graph, index


def review(body, person, index, start, stop, use_held):
    doc=json.loads(body.decode("utf-8-sig"), object_pairs_hook=unique)
    check(person and doc.get('person')==person and doc.get('ok') is True
          and doc.get('kind')=='rgb-face-review' and doc.get('version')==1, 'Wrong RGB actor or review file')
    check(doc.get("unsupported")==["tongueOut"] and doc.get("time_unit")=="s",
          "Unexpected observation contract")
    check(0 <= start < stop <= len(doc["frames"]) and stop-start<=600,
          'Use an explicit review slice of up to 600 rows [start,stop)')
    hz = doc["fps"]
    check(type(hz) in (float,int) and 0<hz<=1000, "Invalid export fps")
    sample = dict(reviewSha256=hashlib.sha256(body).hexdigest(), person=person, first=start, stop=stop,
                  heldUsed=use_held, missing=0, held=0, direct=0, clamped=0, samples=[])
    previous = None
    for row in doc['frames'][start:stop]:
        t,frame,state=row['time_s'],row['frame'],row['state']
        check(type(frame) is int and (previous is None or frame==previous+1)
              and abs(t-frame/hz)<1e-5, 'Non-contiguous export clock')
        previous=frame
        check(state in ('tracked','held','missing') and row['tracked'] is (state=='tracked'), 'Invalid sample state')
        if state=='missing':
            sample['missing']+=1
            continue
        if state=='held':
            sample['held']+=1
            if not use_held:
                continue
        else:
            sample['direct']+=1
        inputs=[]
        for r in index['routes']:
            # A zero on the unsupported channel is only a neutral diagnostic input.
            v=0 if r["key"]=="tongueOut" else row["weights"][r["key"]]
            check(type(v) in (float,int) and math.isfinite(v) and abs(v)<100, 'Invalid input coefficient')
            sample['clamped']+=int(not (0<=v<=1))
            inputs.append(v)
        sample['samples'].append(dict(frame=frame,seconds=t,state=state,values=inputs))
    check(sample['direct']>0,'Need at least one directly observed frame in this interval')
    return sample


def emit(out, filename, doc):
    raw = (json.dumps(doc, ensure_ascii=False, indent=2, allow_nan=False)+'\n').encode('utf-8')
    with (out/filename).open('xb') as f:
        f.write(raw)
    return hashlib.sha256(raw).hexdigest()


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__,allow_abbrev=False)
    parser.add_argument('handoff',type=Path)
    parser.add_argument('out',type=Path,help='New directory, outside Assets')
    parser.add_argument('--map',type=Path,help='Optional complete JSON object of exact shape key to raw signal')
    parser.add_argument('--rgb',type=Path,help='Optional offline motion_rgb.py face receipt')
    parser.add_argument('--person',help='Confirmed person name for --rgb')
    parser.add_argument('--rows',type=int,nargs=2,metavar=('START','STOP'),help='Explicit 0-based receipt rows [start,stop)')
    parser.add_argument('--use-held',action='store_true',help='Include the held samples, still reported separately')
    args=parser.parse_args()
    mapping=json.loads(args.map.read_text(encoding='utf-8-sig'),object_pairs_hook=unique) if args.map else None
    value, graph, index=convert(args.handoff.read_bytes(),mapping)
    if args.rgb:
        check(args.person and args.rows,'Specify --person and --rows for the RGB export')
        index["review"]=review(args.rgb.read_bytes(),args.person,index,*args.rows,args.use_held)
    else:
        check(not (args.person or args.rows or args.use_held), 'RGB options need --rgb')
    args.out.mkdir(parents=True)
    index['valueSha256']=emit(args.out,'Check.hoface.value.json',value)
    index['irSha256']=emit(args.out,'Check.hoface.ir.json',graph)
    emit(args.out,'routes.json',index)
    print(f"Diagnostic signals: {len(index['routes'])}. No device calibration or expression mixing inferred.")
