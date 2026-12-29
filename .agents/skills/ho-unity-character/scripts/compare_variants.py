"""Compare two sealed HoTools builds and their Unity probes. Offline diagnostics only."""

import argparse
from collections import Counter
from copy import deepcopy
from hashlib import sha256
import json
import math
from pathlib import Path
import sys


def require(ok, message):
    if not ok:
        raise ValueError(message)


def unique(items):
    result = dict(items)
    require(len(result) == len(items), 'Duplicate JSON key')
    return result


def finite(value):
    n = float(value)
    require(math.isfinite(n), 'Invalid number')
    return n


def read(path):
    return json.loads(path.read_text('utf-8-sig'), object_pairs_hook=unique,
                      parse_constant=finite, parse_float=finite)


def digest(path):
    with path.open('rb') as fp:
        h = sha256()
        for chunk in iter(lambda: fp.read(1024 * 1024), b''):
            h.update(chunk)
        return h.hexdigest()


def indexed(rows, *fields):
    values = {tuple(row[k] for k in fields): row for row in rows}
    require(len(values) == len(rows), 'Non-unique entry for ' + ', '.join(fields))
    return values


def except_keys(row, *names):
    return {k:v for k,v in row.items() if k not in names}


def load(build, report):
    root = Path(build).resolve(strict=True)
    model = (root/'model').resolve(strict=True)
    receipt = model/'handoff.json'
    h, p, u = read(receipt), read(root/'plan.json'), read(Path(report))
    stamp = digest(receipt)
    require(h['format']=='ho-character-handoff' and h['version']==1 and u['handoffSha256']==stamp,
            'Wrong handoff or Unity probe')
    require(p['sourceSha256']==h['sourceSha256'] and digest(root/'plan.json')==h['planSha256']
            and digest(root/'Character.blend')==h['blendSha256']
            and digest(root/'export-only.json')==h['omissionsSha256'], 'Archive or plan changed')
    require(read(root/'inventory.json')['sourceSha256']==h['sourceSha256'], 'Wrong source inventory')
    entries = indexed(h['files'], 'file')
    require((h['fbx'],) in entries and (h['humanoid'],) in entries and (h['collections'],) in entries
            and (h['constraints'],) in entries and (not h['corrective'] or (h['corrective'],) in entries),
            'Missing sealed artifact')
    for entry in h['files']:
        path = (model/entry['file']).resolve(strict=True)
        require(path.is_relative_to(model) and path.is_file() and digest(path)==entry['sha256'],
                'Missing or changed model file')
    require(u['completed'] and u['avatar'] and u['reloaded'] and not u['auxSkipped'] and not u['error']
            and not h['diagnostics'] and not h['constraintReview'], 'Incomplete probe or constraint diagnostics')
    require(h['requiresReview']==u['sourceDiagnostics']==bool(h['unlistedCorrectives'])
            and len(h['unlistedCorrectives'])==u['unlistedDrivers'] and not u['unlistedAnimated']
            and len(h['correctiveTargets'])==u['correctiveTargets']==len(u['controls'])
            and set(indexed(u['controls'],'mesh','key'))==set(indexed(h['correctiveTargets'],'mesh','key')),
            'Probe must measure every control')
    require(u['faceBindings']==len(h['face']['keys'])*len(h['face']['meshes'])
            and (not u['faceBindings'] or u['weightsRestored'])
            and {k[0] for k in indexed(u['channels'],'key')}==set(h['face']['keys']), 'Incomplete face probe')
    hashes = dict(handoff=stamp, probe=digest(Path(report)), plan=h['planSha256'], blend=h['blendSha256'],
                  inventory=digest(root/'inventory.json'), reopened=digest(root/'reopened.json'))
    return dict(handoff=h, plan=p, probe=u, hashes=hashes, reopened=read(root/'reopened.json'))


def check_gain(a, b, mesh, key):
    x,y = a['plan'],b['plan']
    require(except_keys(x,'gains')==except_keys(y,'gains'), 'Unrelated plan edits')
    def gains(plan):
        rows = [(r['mesh'],k,r['scale']) for r in plan.get('gains',[]) for k in r['keys']]
        result = {(m,k):v for m,k,v in rows}
        require(len(rows)==len(result), 'Overlapping gain entries')
        return result
    left,right = gains(x),gains(y)
    old,new = left.pop((mesh,key),1),right.pop((mesh,key),1)
    require(left==right and old!=new and 0<=old<=2 and 0<=new<=2, 'Expected exactly one changed gain')
    face = a['handoff']['face']
    require(mesh in face['meshes'] and key in face['keys'], 'Include the changed key in the face probe')
    before,after = [v['reopened']['meshes'][mesh]['keys'][key] for v in (a,b)]
    require(before['sha256']!=after['sha256'] and max(before['maxDelta'],after['maxDelta'])>0 and
            except_keys(before,'sha256','maxDelta')==except_keys(after,'sha256','maxDelta')
            and math.isclose(before['maxDelta']*new,after['maxDelta']*old,rel_tol=1e-4,abs_tol=1e-6),
            'Key delta missing, unexpectedly scaled or changed in another way')
    u,v = [indexed(t['probe']['channels'],'key') for t in (a,b)]
    first,last = u.pop((key,)),v.pop((key,))
    require(u==v and sorted(set(a['probe']['noMotion'])-{key})==sorted(set(b['probe']['noMotion'])-{key}),
            'Other Unity channels changed')
    b['reopened']['meshes'][mesh]['keys'][key]=before
    return dict(kind='gain', mesh=mesh, key=key, scales=[old,new], channelBefore=first, channelAfter=last,
                unchangedChannelCount=len(u), keyHashes=[before['sha256'],after['sha256']])

def check_registration(a,b,mesh):
    x,y = a['plan'],b['plan']
    require(except_keys(x,'correctiveScope')==except_keys(y,'correctiveScope'), 'Unrelated plan edits')
    first = indexed(x.get('correctiveScope',[]),'mesh','ruleId')
    last = indexed(y.get('correctiveScope',[]),'mesh','ruleId')
    require(first.items()<=last.items(), 'Previously registered rules changed')
    added = {k:last[k]['count'] for k in last.keys()-first.keys()}
    require(added and all(m==mesh for m,k in added), 'Unexpected target mesh')
    left,right = [indexed(t['handoff']['unlistedCorrectives'],'mesh','key') for t in (a,b)]
    require(right.items()<=left.items(), 'An unrelated unlisted driver changed')
    new = {k:left[k] for k in left.keys()-right.keys()}
    require(Counter((r['mesh'],r['ruleId']) for r in new.values())==added and
            all(r['exact'] and r['enabled'] and not r['listed'] and r['mesh']==mesh for r in new.values()),
            'Expected newly registered, verified existing drivers')
    for group in (b['reopened']['rigs'],a['reopened']['rigs']):
        require(sum(r['name']==x['armature'] for r in group)==1, 'Expected one matching rig')
    rig = next(r for r in b['reopened']['rigs'] if r['name']==x['armature'])
    drivers = indexed(rig['correctiveDrivers'],'mesh','key')
    before,after = [indexed(t['probe']['controls'],'mesh','key') for t in (a,b)]
    require(after.keys()-before.keys()==new.keys() and before.items()<=after.items(),
            'Unexpected Unity control changes')
    added_controls = []
    for k,driver in sorted(new.items()):
        require(drivers[k]==dict(driver,listed=True) and driver['bone']==after[k]['bone'],
                'The new binding changed its source')
        drivers[k]['listed']=False
        added_controls.append(after[k])
    return dict(kind='register',mesh=mesh,added=added_controls,unchangedControlCount=len(before),
                moved=sum(r['maxDeltaMm']>.001 for r in added_controls))


def compare(base, candidate, *, gain=None, register=None):
    a,b = deepcopy(base),deepcopy(candidate)
    require(bool(gain)!=bool(register),'Choose a single change type')
    require(a['hashes']['inventory']==b['hashes']['inventory'], 'Source snapshots differ')
    receipt_ignore = ['files','blendSha256','planSha256']
    probe_ignore = ['handoffSha256','prefab']
    if gain:
        change = check_gain(a,b,*gain)
        probe_ignore += ['channels','noMotion']
    else:
        change = check_registration(a,b,register)
        receipt_ignore += ['unlistedCorrectives','correctiveTargets','requiresReview']
        probe_ignore += ['controls','correctiveTargets','unlistedDrivers','sourceDiagnostics']
    require(a['reopened']==b['reopened'], 'Unexpected Blender rig, mesh, action or key difference')
    require(except_keys(a['handoff'],*receipt_ignore)==except_keys(b['handoff'],*receipt_ignore),
            'Other handoff properties changed')
    require(except_keys(a['probe'],*probe_ignore)==except_keys(b['probe'],*probe_ignore),
            'Other Unity measurements changed')
    return dict(version=1,ok=True,sourceSha256=a['handoff']['sourceSha256'],
                baseline=a['hashes'],candidate=b['hashes'],change=change,
                pendingDrivers=b['probe']['unlistedDrivers'],
                scope='Recorded Blender properties and Unity probe values only. No stage or artistic approval.')


def main(argv=None):
    p=argparse.ArgumentParser(description=__doc__,allow_abbrev=False)
    for key in ('baseline','before','candidate','after'):
        p.add_argument(key,type=Path)
    g=p.add_mutually_exclusive_group(required=True)
    g.add_argument('--gain',nargs=2,metavar=('MESH','KEY'),help='One changed shape gain')
    g.add_argument('--register',metavar='MESH',help='New registrations for one garment')
    p.add_argument('--out',required=True,type=Path,help='New JSON file')
    args=p.parse_args(argv)
    try:
        result=compare(load(args.baseline,args.before),load(args.candidate,args.after),
                       gain=args.gain,register=args.register)
        text=json.dumps(result,ensure_ascii=False,indent=2,allow_nan=False)
        with args.out.open('x',encoding='utf-8') as f:
            f.write(text+'\n')
        print('Verified measured change. Pending unlisted drivers:', result['pendingDrivers'])
        return 0
    except (AttributeError,KeyError,TypeError,ValueError,OSError,OverflowError) as exc:
        print('Review required:',exc,file=sys.stderr)
        return 1


if __name__=='__main__':
    sys.exit(main())
