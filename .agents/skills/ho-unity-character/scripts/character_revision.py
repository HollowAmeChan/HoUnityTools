"""Read-only Unity character inventory and three-way review. No Unity installation required."""
from __future__ import annotations

import argparse
from collections import Counter
import hashlib
import json
from pathlib import Path
import re
import sys


def require(ok, reason):
    if not ok:
        raise ValueError(reason)


def digest(path):
    h = hashlib.sha256()
    with path.open('rb') as f:
        for block in iter(lambda: f.read(1024*1024), b''):
            h.update(block)
    return h.hexdigest()


def canonical(obj):
    return json.dumps(obj, sort_keys=True, ensure_ascii=False, allow_nan=False,
                      separators=(',', ':')).encode('utf-8')


def stamp(obj):
    return hashlib.sha256(canonical(obj)).hexdigest()


def unique(items):
    result = dict(items)
    require(len(result) == len(items), "Duplicate JSON field")
    return result


def read(path):
    data = json.loads(Path(path).read_text('utf-8-sig'), object_pairs_hook=unique)
    canonical(data)
    return data


def save(path, obj):
    raw = json.dumps(obj, ensure_ascii=False, allow_nan=False, indent=2) + '\n'
    with Path(path).open('x', encoding='utf-8', newline='\n') as f:
        f.write(raw)


def project(folder):
    p = Path(folder).resolve(strict=True)
    require((p/'Assets').is_dir() and (p/'ProjectSettings/ProjectVersion.txt').is_file(),
            'Specify a Unity project with Assets and ProjectSettings')
    require((p/'Assets').resolve() == p/'Assets', 'Use a real Assets directory')
    return p


def asset(root, name, ext=''):
    name = str(name).replace('\\', '/')
    require(name.startswith('Assets/') and not any(part in ('', '.', '..') or ':' in part
            for part in name.split('/')), 'Use an Assets/... project path')
    p = root/name
    require(p.resolve(strict=True) == p and p.is_relative_to(root/'Assets'), 'Linked asset: '+name)
    require(p.is_file() and (not ext or p.suffix.lower() == ext), 'Wrong asset type: '+name)
    return p


def meta(p):
    path = p.with_name(p.name+'.meta')
    require(path.resolve(strict=True) == path, 'Linked meta: '+str(path))
    return path


def guid(path):
    with path.open('rb') as f:
        row = re.search(rb'(?m)^guid: ([a-f0-9]{32})\r?$', f.read(4096))
    require(row, 'Missing asset GUID: '+str(path))
    return row[1].decode()


def relative(root, p):
    return p.relative_to(root).as_posix()


def discover(root, scope):
    folder = root/scope
    require(folder.resolve(strict=True) == folder and folder.is_dir() and
            folder.is_relative_to(root/'Assets') and '..' not in folder.parts, 'Choose a folder under Assets')
    result = []
    for p in sorted(folder.rglob('*.prefab')):
        if p.resolve() != p:
            continue
        with p.open('rb') as f:
            yaml = f.read(16).startswith(b'%YAML')
        # File discovery is not a claim that the prefab is an actor.
        result.append(dict(asset=relative(root, p), guid=guid(meta(p)), text=yaml))
    return dict(prefabs=result, scope=relative(root, folder))


HEADER = re.compile(rb'^--- !u!(\d+) &(-?\d+)(?: stripped)?\r?\n?$')
REF = re.compile(r'\{fileID: (-?\d+)(?:, guid: ([a-f0-9]{32}), type: \d+)?\}')
SOURCE = re.compile(r'(?m)^  m_SourcePrefab: (.+)$')
MOD = re.compile(r'(?m)^    - target: (.+)\n      propertyPath: (.+)\n'
                 r'      value: *(.*?)\n      objectReference: (.+)$')
SLOT = re.compile(r'm_Materials\.Array\.data\[(\d+)\]')


def ref(text):
    match = REF.fullmatch(text.strip())
    require(match, 'Unsupported Unity object reference: '+text[:100])
    return (match[2] or '', match[1])


def blocks(path, wanted):
    """Only retain requested text documents. Large binary scenes are never interpreted."""
    with path.open('rb') as f:
        require(f.readline(32).startswith(b'%YAML'), 'Binary or unsupported Unity asset')
        current, buf = None, []
        for line in f:
            if line.startswith(b'--- !u!'):
                if current:
                    yield current, b''.join(buf).decode('utf8').replace('\r\n', '\n')
                header = HEADER.fullmatch(line)
                require(header, 'Unsupported Unity document header')
                kind = int(header[1])
                current, buf = ((kind, header[2].decode()), []) if kind in wanted else (None, [])
            elif current:
                buf.append(line)
        if current:
            yield current, b''.join(buf).decode('utf8').replace('\r\n', '\n')


def modifications(text):
    for m in MOD.finditer(text):
        source, node = ref(m[1])
        yield source, node, m[2].strip("'\""), m[3], ref(m[4])


def put(items, key, value):
    require(key not in items, 'Ambiguous object or slot: '+str(key))
    items[key] = value


def prefab_slots(path, prefab_id):
    """Match explicit override slots by source, local object ID, and material index."""
    slots, sources, models, writers, unknown = {}, [], set(), {}, []
    counts = Counter()
    instances = []
    for (kind, local), text in blocks(path, {23, 33, 95, 114, 137, 1001}):
        counts[str(kind)] += 1
        if kind == 1001:
            src = SOURCE.search(text)
            if not src:
                unknown.append('unknown-prefab-source/'+local)
                continue
            sid, _ = ref(src[1])
            sources.append(sid)
            instances.append((local, sid, text))
            continue
        if kind == 114:
            script = re.search(r'(?m)^  m_Script: (.+)$', text)
            if script:
                writers[local] = list(ref(script[1]))
        if kind == 95:
            controller = re.search(r'(?m)^  m_Controller: (.+)$', text)
            if controller:
                writers[local] = list(ref(controller[1]))
        mesh = re.search(r'(?m)^  m_Mesh: (.+)$', text)
        if mesh and ref(mesh[1])[0]:
            models.add(ref(mesh[1])[0])
        if kind in (23, 137):
            values = re.search(r'(?m)^  m_Materials:\n((?:  - .+\n)+)', text)
            if values:
                for i, row in enumerate(values[1].splitlines()):
                    put(slots, f'direct/{prefab_id}/{local}/{i}', ref(row[4:]))
            elif '  m_Materials:' in text and '  m_Materials: []' not in text:
                unknown.append('unsupported-material-list/'+local)
    for local, sid, text in instances:
        if not sid or sources.count(sid) != 1:
            # No way to pair repeated nested instances across different prefabs by order.
            unknown.append('ambiguous-nested-source/'+local)
            continue
        rows = list(modifications(text))
        if len(rows) != text.count('    - target: '):
            unknown.append('partial-overrides/'+local)
        for source, node, prop, value, obj in rows:
            slot = SLOT.fullmatch(prop)
            if slot and source:
                put(slots, f'override/{sid}/{source}/{node}/{slot[1]}', obj)
            elif prop in ('m_Controller', 'm_Script', 'm_Materials.Array.size', 'm_Mesh'):
                put(writers, f'{sid}/{source}/{node}/{prop}', [value, *obj])
    require(counts, 'No supported serialized Unity objects. Use the editor probe.')
    return slots, set(sources) | models, writers, dict(counts), unknown


def scene_info(root, name, pid):
    p = asset(root, name, '.unity')
    item = dict(asset=name, sha256=digest(p), instances=[], status='noDirectInstance')
    with p.open('rb') as f:
        if not f.read(32).startswith(b'%YAML'):
            item['status'] = 'binaryRequiresUnity'
            return item
    for (_, instance), text in blocks(p, {1001}):
        src = SOURCE.search(text)
        if not src or ref(src[1])[0] != pid:
            continue
        rows = list(modifications(text))
        complete = len(rows) == text.count('    - target: ')
        item['instances'].append(dict(fileId=instance, complete=complete,
            modifications=[dict(source=s, node=n, property=k, value=v, reference=list(r))
                           for s,n,k,v,r in rows],
            documentSha256=hashlib.sha256(text.encode()).hexdigest()))
    if item['instances']:
        item['status'] = 'explicitInstances'
    return item

def recheck(root, report):
    """Refuse to seal a mixed snapshot when an editor or exporter is still saving."""
    files = {v['path']: v for v in report['files'].values()}
    files.update(report['sidecars'])
    for name, entry in files.items():
        p=asset(root,name)
        require(digest(p)==entry['sha256'] and ('meta' not in entry or digest(meta(p))==entry['meta']),
                'Asset changed during scan: '+name)
    for scene in report['scenes']:
        require(digest(asset(root,scene['asset'],'.unity'))==scene['sha256'],
                'Scene changed during scan: '+scene['asset'])


def scan(root, prefab, scenes=(), folders=()):
    p = asset(root, prefab, '.prefab')
    pid = guid(meta(p))
    start = digest(p)
    scope = [p.parent]
    for f in folders:
        q = root/f
        require(q.is_dir() and q.resolve() == q and q.is_relative_to(root/'Assets')
                and '..' not in q.parts, 'Search inside Assets')
        scope.append(q)
    index, catalog, incomplete = {}, {}, []
    for folder in scope:
        for m in folder.rglob('*.meta'):
            q = m.with_suffix('')
            if not q.is_file() or m.resolve() != m or q.resolve() != q:
                continue
            sid = guid(m)
            require(sid not in index or index[sid] == q, 'Duplicate GUID in search scope: '+sid)
            index[sid] = q

    def record(k):
        if k not in catalog and k in index:
            path = index[k]
            catalog[k] = dict(path=relative(root, path), sha256=digest(path), meta=digest(meta(path)))
        return catalog.get(k)

    def material(obj):
        k, local = obj
        if local == '0':
            return dict(state='null')
        row = dict(guid=k, fileId=local, state='unresolved')
        if k not in index or index[k].suffix.lower() != '.mat':
            return row
        path = index[k]
        mat = record(k)
        row.update(state='material', sha256=mat['sha256'], meta=mat['meta'])
        with path.open('rb') as f:
            if not f.read(32).startswith(b'%YAML'):
                row['details'] = 'binary'
                return row
        text = path.read_text('utf8')
        shader = re.search(r'(?m)^  m_Shader: (.+)$', text)
        color = re.search(r'(?m)^    - _BaseColor: (.+)$', text)
        row.update(shader=list(ref(shader[1])) if shader else None, baseColor=color[1] if color else '')
        refs = sorted(set(re.findall(r'm_Texture: \{fileID: -?\d+, guid: ([0-9a-f]{32}),', text)))
        row['textures'] = {v:stamp({x:r[x] for x in ('sha256','meta')}) if (r:=record(v)) else None
                           for v in refs}
        return row

    slots, sources, writers, counts, issues = prefab_slots(p, pid)
    incomplete.extend(issues)
    mats = {k:material(v) for k,v in sorted(slots.items())}
    for k, v in mats.items():
        if v.get('state') == 'unresolved':
            incomplete.append('unresolved-slot/'+k)
        for tex, h in v.get('textures', {}).items():
            if h is None:
                incomplete.append('unresolved-texture/'+tex)
    models, sidecars = {}, {}
    for k in sorted(sources):
        row = record(k)
        if row is None:
            incomplete.append('unresolved-source/'+k)
            continue
        q = index[k]
        if q.suffix.lower() != '.fbx':
            continue
        model = dict(sha256=row['sha256'], importer=row['meta'])
        settings = meta(q).read_text('utf-8-sig')
        ext = re.search(r'(?ms)^  externalObjects:(.*?)(?=^  [^ \-\n]|\Z)', settings)
        if ext:
            model['externalObjects'] = sorted(set(re.findall(r'guid: ([a-f0-9]{32})', ext[1])))
            for mat in model['externalObjects']:
                record(mat)
        models[k] = model
        for f in sorted((q.parent/'HoFBX').glob('*.json')):
            if not f.name.casefold().startswith(q.stem.casefold()+'_'):
                continue
            asset(root, relative(root, f), '.json')
            attr = dict(sha256=digest(f))
            if f.with_name(f.name+'.meta').exists():
                attr.update(guid=guid(meta(f)), meta=digest(meta(f)))
            sidecars[relative(root, f)] = attr
    record(pid)
    require(start == digest(p) == catalog[pid]['sha256'] and pid == guid(meta(p)), 'Prefab changed during scan')
    result = dict(format='ho-character-scan', version=1, asset=relative(root, p), guid=pid, prefabSha256=start,
                  scope=[relative(root, f) for f in scope], unity=(root/'ProjectSettings/ProjectVersion.txt')
                  .read_text('utf-8-sig').splitlines()[0], models=models, sidecars=sidecars, writers=writers,
                  counts=counts, slots=mats, files=catalog, issues=sorted(set(incomplete)),
                  scenes=[scene_info(root, s, pid) for s in scenes], runtime='notSampled')
    recheck(root,result)
    result['receipt'] = stamp(result)
    return result


def validated(data):
    require(data.get('format')=='ho-character-scan' and data.get('version')==1 and
            data.get('receipt')==stamp({k:v for k,v in data.items() if k!='receipt'}),
            'Not an intact character scan')
    for name in ('slots', 'models', 'writers', 'sidecars', 'files'):
        require(isinstance(data.get(name), dict), 'Missing '+name)
    return data


def classify(base_known, base, incoming, current):
    if incoming == current:
        return 'equal' if not base_known or base == current else 'converged'
    if not base_known:
        return 'unknown'
    if incoming == base:
        return 'local'
    if current == base:
        return 'source'
    return 'conflict'


def locate(scan, inventory, keys=None):
    """Resolve IDs to exact renderer paths in the corresponding saved asset, never by display name."""
    sources=unique([(x['guid'],x) for x in inventory['sources']])
    def matches(key):
        info=scan['files'].get(key)
        observed=sources.get(key)
        return (info and observed and info['sha256']==observed['fileHash'] and info['meta']==observed['metaHash'])
    require(inventory['phase']=='asset' and inventory['actor'].split('/')[0]==scan['guid'] and
            matches(scan['guid']), 'Inventory does not match the scanned prefab and meta')
    renderers=inventory['renderers']
    require(len(renderers)==len(inventory['origins']), 'Incomplete renderer origins')
    routes=Counter((v['path'],v['type']) for v in renderers)
    lookup={}
    for row,source in zip(renderers,inventory['origins']):
        route=(row['path'],row['type'])
        require(route==(source['path'],source['type']), 'Mismatched renderer origin')
        if routes[route]!=1:
            continue
        for identity in source['chain']:
            lookup.setdefault(identity,[]).append((row,source['chain']))
    mapped={}
    keys=scan['slots'].keys() if keys is None else keys
    for key in sorted(keys):
        material=scan['slots'].get(key)
        fields=key.split('/')
        identity='/'.join(fields[-3:-1])
        slot=int(fields[-1])
        candidates=lookup.get(identity,[])
        if len(candidates)!=1 or not matches(fields[-3]):
            continue
        view,chain=candidates[0]
        if fields[0]=='override' and (not matches(fields[1]) or
                not any(x.startswith(fields[1]+'/') for x in chain)):
            continue
        if slot>=len(view['slots']):
            continue
        value=view['slots'][slot]
        if material:
            expected='null' if material['state']=='null' else material['guid']+'/'+material['fileId']
            if expected!=value['asset']:
                continue
        mapped[key]=dict(renderer=view['path'],type=view['type'],slot=slot,explicit=bool(material),
                         observed=value['asset'],name=value.get('name'),shader=value.get('shader'))
    return dict(receipt=stamp(inventory),mapped=mapped,unresolved=sorted(set(keys)-mapped.keys()))


def compare(incoming, current, base=None, incoming_inventory=None, current_inventory=None):
    scans = [validated(s) for s in (incoming,current,base) if s is not None]
    require(len({s['guid'] for s in scans})==1, 'Different prefab identities. Resolve the mapping in Unity.')
    slot_keys=incoming['slots'].keys() | current['slots'].keys()
    locations={role:locate(scan,inventory,slot_keys) for role,scan,inventory in
               (('incoming',incoming,incoming_inventory),('current',current,current_inventory))
               if inventory is not None}
    changed, counts = [], {}
    unsafe = sorted({k for s in scans for k in s['issues']})
    # File IDs inside FBX overrides can be reassigned by both re-export and re-import.
    models = {k:{stamp(s['models'][k]) if k in s['models'] else None for s in scans}
              for k in set().union(*(s['models'] for s in scans))}
    uncertain = any(t.startswith(('partial-overrides/', 'ambiguous-nested-source/',
                    'unsupported-material-list/', 'unknown-prefab-source/')) for t in unsafe)
    for part in ('models','sidecars','writers','slots'):
        total = Counter()
        for k in sorted(set().union(*(s[part] for s in scans))):
            inc, cur = incoming[part].get(k), current[part].get(k)
            old = base[part].get(k) if base is not None else None
            status = classify(base is not None, old, inc, cur)
            details = {}
            if part == 'slots':
                values = [s[part].get(k) for s in scans]
                if (uncertain or any(v and (v['state']=='unresolved' or
                        None in v.get('textures',{}).values()) for v in values)):
                    status = 'incomplete'
                if k.startswith('override/'):
                    model = k.split('/')[2]
                    if model not in models or len(models[model])!=1 or None in models[model]:
                        status = 'checkIdentity'
                details['paths'] = [s['files'].get((v or {}).get('guid'),{}).get('path')
                                    for v,s in zip(values,scans)]
                details['differentFields'] = sorted(field for field in (inc or {}).keys() | (cur or {}).keys()
                    if (inc or {}).get(field)!=(cur or {}).get(field))
                if locations:
                    details['locations']={role:v['mapped'][k] for role,v in locations.items() if k in v['mapped']}
                    if len({(v['renderer'],v['type'],v['slot']) for v in details['locations'].values()})>1:
                        status='checkIdentity'
            total[status] += 1
            if status != 'equal':
                changed.append(dict(part=part, field=k, status=status, incoming=inc, current=cur,
                                    **({'base':old} if base is not None else {}), **details))
        counts[part] = dict(total)
    observed=None
    if len(locations)==2:
        u,v=locations['incoming']['mapped'],locations['current']['mapped']
        uncertain_ids={item['field'] for item in changed if item['part']=='slots' and
                       item['status'] in ('checkIdentity','incomplete')}
        paired={k for k in (u.keys() & v.keys())-uncertain_ids
                if (u[k]['renderer'],u[k]['type'])==(v[k]['renderer'],v[k]['type'])}
        observed=dict(paired=len(paired),changedReferences=sum(u[k]['observed']!=v[k]['observed'] for k in paired),
                      unmappedOrAmbiguous=len(slot_keys)-len(paired))
    a,b = incoming['slots'],current['slots']
    both = a.keys() & b.keys()
    diffs = sum((a[k].get('guid'),a[k].get('fileId')) !=
                (b[k].get('guid'),b[k].get('fileId')) for k in both)
    def scene_summary(scene):
        instances=scene['instances']
        def summarize(i):
            counts=Counter(m['property'].split('.')[0] for m in i['modifications'])
            return dict(fileId=i['fileId'],complete=i['complete'],overrides=dict(sorted(counts.items())),
                        documentSha256=i['documentSha256'])
        fields=dict(asset=scene['asset'],status=scene['status'],sha256=scene['sha256'])
        if scene['status']=='binaryRequiresUnity':
            return dict(**fields,instances=None,overrides=None,byInstance=[])
        return dict(**fields,instances=len(instances),
                    overrides=sum(len(i['modifications']) for i in instances),byInstance=[summarize(i) for i in instances])
    scenes = {role:[scene_summary(x) for x in s['scenes']]
              for role,s in zip(('incoming','current','base'),scans)}
    return dict(format='ho-character-diff', version=1, guid=incoming['guid'], hasBase=base is not None,
                receipts=[s['receipt'] for s in scans], counts=counts, differences=changed,
                currentAsBase=base is not None and current['receipt']==base['receipt'],locations=locations,
                observedSlots=observed,
                explicitSlots=dict(common=len(both), changedReferences=diffs,
                                   onlyIncoming=len(a.keys()-b.keys()), onlyCurrent=len(b.keys()-a.keys())),
                prefabBytesMatch=incoming['prefabSha256']==current['prefabSha256'], issues=unsafe, scenes=scenes,
                scope='Explicit records and optional saved Unity bindings only. Slot counts do not establish ownership.',
                runtime='notSampled', writable=False)


def validate_id(run):
    require(re.fullmatch(r'[A-Za-z][A-Za-z0-9_-]{0,39}',run)
            and not re.fullmatch(r'CON|AUX|PRN|NUL|LPT\d|COM\d',run,re.I), 'Use a short, unique trial ID')


def selection(root, run, basis, incoming, current, renderer, key=None, slot=None, mesh=False, watch=()):
    validate_id(run)
    require(sum((key is not None,slot is not None,bool(mesh)))==1, 'Choose one key, mesh or slot')
    require(key is None or key.strip(), 'Empty shape name')
    require(slot is None or type(slot) is int and slot>=0, 'Invalid material slot')
    require(renderer=='.' or ('\\' not in renderer and all(t not in ('','.','..') for t in renderer.split('/'))),
            'Use an exact, actor-relative renderer path')
    paths=[]
    for f in (basis,incoming,current):
        obj=asset(root,f)
        require(obj.suffix.casefold() in ('.fbx','.prefab') and meta(obj).is_file(), 'Import each version first')
        paths.append(relative(root,obj))
    require(paths[2].lower().endswith('.prefab'), 'Current actor must be a prefab')
    require(paths[1]!=paths[0], 'Use an independent incoming version')
    ids={}
    for path in paths:
        identity=guid(meta(root/path))
        require(identity not in ids or ids[identity]==path, 'Duplicate project GUID. Import distinct trial versions.')
        ids[identity]=path
    require(len(watch)==len(set(watch))<=64 and all(x.strip() for x in watch), 'Invalid watched fields')
    return dict(version=1, project=root.as_posix(),id=run,basis=paths[0],incoming=paths[1],current=paths[2],
                renderer=renderer, key=key or '',slot=slot if slot is not None else -1,
                operation='mesh' if mesh else 'key' if key else 'slot', watch=list(watch))


def request(root, run, basis, incoming, current, renderer, key=None, slot=None, mesh=False, watch=()):
    result = selection(root,run,basis,incoming,current,renderer,key,slot,mesh,watch)
    require(not any((root/f/run).exists() for f in ('Library/HoRevisions','Assets/HoRevisionChecks')),
            'Trial already exists')
    return result


def read_selection(root, job):
    cfg=read(job)
    kind=cfg['operation']
    args=selection(root,cfg['id'],cfg['basis'],cfg['incoming'],cfg['current'],cfg['renderer'],
                   cfg['key'] if kind=='key' else None,cfg['slot'] if kind=='slot' else None,
                   kind=='mesh',cfg['watch'])
    require(canonical(cfg)==canonical(args), 'Wrong project or selection')
    return cfg


def receipt(root, job, approved):
    """Read back the frozen Unity trial. Never invent a successful check from a candidate alone."""
    require(re.fullmatch('[a-f0-9]{64}',approved), 'Supply the reviewed plan SHA-256')
    cfg=read_selection(root,job)
    kind=cfg['operation']
    directory=root/'Library/HoRevisions'/cfg['id']
    def audit(filename):
        p=directory/filename
        require(p.resolve(strict=True)==p, 'Linked trial file')
        return p
    plan_path=audit('plan.json')
    plan=read(plan_path)
    require(digest(plan_path)==approved and plan['requestHash']==digest(Path(job)),
            'Frozen request or plan changed')
    require(plan['ready'] is True and not plan['blocked'] and plan['disposition']=='source' and
            plan['basis']['focus']==plan['current']['focus']!=plan['incoming']['focus'],
            'Unapproved or incomplete proposal')
    candidate,verified=audit('candidate.json'),audit('verified.json')
    first=read(candidate)
    last=read(verified)
    require(first['coldReload'] is False and last['coldReload'] is True
            and canonical(dict(first,coldReload=True))==canonical(last), 'Reopen result differs')
    require(last['planHash']==approved and last['sourceUnchanged'] is True and last['returnedToOriginal'] is True
            and last['before']==last['restored']!=last['after'] and last['baseAsset']==plan['current']['assembly']
            and last['baseAsset']!=last['candidateAsset'], 'Trial or restoration check failed')
    def inspect(name, fingerprint, metadata):
        p=asset(root,name)
        require(digest(p)==fingerprint and digest(meta(p))==metadata, 'Changed since trial: '+name)
    for role in ('basis','incoming','current'):
        item=plan[role]
        require(item['path']==cfg[role], 'Wrong input: '+role)
        inspect(item['path'],item['fileHash'],item['metaHash'])
    prefix='Assets/HoRevisionChecks/'+cfg['id']+'/'
    require(last['variant']==prefix+Path(cfg['current']).name, 'Unexpected variant path')
    inspect(last['variant'],last['variantHash'],last['variantMetaHash'])
    expected=dict(plan['incoming' if kind=='mesh' else 'current']['data'])
    if kind=='key':
        require(last['mesh']==prefix+'Delta.asset', 'Unexpected mesh path')
        inspect(last['mesh'],last['meshHash'],last['meshMetaHash'])
        for field in ('selected','maxLocalDisplacement'):
            expected[field]=plan['incoming']['data'][field]
    else:
        require(not last['mesh'], 'Unexpected embedded mesh')
    require(expected==last['measured'], 'Geometry differs from the proposal')
    return dict(format='ho-character-trial',version=1,trial=cfg['id'],operation=kind,renderer=cfg['renderer'],
                target=cfg['key'] if kind=='key' else cfg['slot'] if kind=='slot' else 'entire mesh',
                unity=plan['unity'],plan=approved,verified=digest(verified),coldReload=True,
                candidate=last['variant'],isolatedMesh=last['mesh'] or None,
                referencesDonor=kind in ('mesh','slot'),restore=cfg['current'],restorationTested=True,
                inputFilesIntact=True,currentAsBase=cfg['basis']==cfg['current'],counts={k:last[k] for k in ('objects','components','renderers','slots')},
                structure=last['structure'],instantiationChanges=last['differentAfterInstantiation'],
                geometry=expected,watch=cfg['watch'],runtime='notSampled',writable=False,
                scope='Only the primary files and their meta were rehashed offline. Unity checked dependencies at '
                      'verification time. Keep the current parent and referenced assets. Check actual scene drivers and camera.')


def runtime(before, after, mesh_at=None):
    """Compare the same actor around a named operation. Does not infer who wrote a property."""
    require(before.get('watch') == after.get('watch'), 'Use the same watched properties for both samples')
    def index(s):
        require(s.get('phase') and isinstance(s.get('renderers'),list) and s['renderers'], 'Need two nonempty captures')
        result={}
        for row in s['renderers']:
            require(isinstance(row.get('slots'),list) and row['path'] and row['type'], 'Malformed actor row')
            put(result,(row['path'],row['type']),row)
        return result
    a,b=index(before),index(after)
    require(a.keys()==b.keys(), 'Actor hierarchy changed or a different cast was selected')
    changed=[]
    if mesh_at is not None:
        key=(mesh_at,'SkinnedMeshRenderer')
        require(key in a and a[key]['mesh']!=b[key]['mesh'] and
                all(row['mesh'] not in ('','null') for row in (a[key],b[key])),
                'Expected a changed mesh at the selected renderer')
    for path,kind in sorted(a):
        ar,br=a[(path,kind)],b[(path,kind)]
        require(ar['vertices']==br['vertices'] and ar['keys']==br['keys'],
                'Different vertex count or shape channels: '+path)
        if ar['mesh']!=br['mesh']:
            require(mesh_at==path and kind=='SkinnedMeshRenderer', 'Different mesh: '+path)
            changed.append(dict(path=path,type=kind,field='mesh',before=ar['mesh'],after=br['mesh']))
        require(len(ar['slots'])==len(br['slots']), 'Slot count changed: '+path)
        row=dict(path=path, type=kind)
        for field in ('active','enabled','layer','unityLayer','block','weights'):
            require(field=='unityLayer' or (field in ar and field in br), 'Missing '+field)
            if ar.get(field)!=br.get(field):
                changed.append(dict(row,field=field,before=ar.get(field),after=br.get(field)))
        for i,(one,two) in enumerate(zip(ar['slots'],br['slots'])):
            for field in ('asset','name','shader','queue','keywords','block'):
                if one[field]!=two[field]:
                    changed.append(dict(row,slot=i,field=field,before=one[field],after=two[field]))
            va=unique([(v['property'],v) for v in one['values']])
            vb=unique([(v['property'],v) for v in two['values']])
            for k in sorted(va.keys()|vb.keys()):
                for source in ('material','perRenderer','perSlot'):
                    x,y=va.get(k,{}).get(source),vb.get(k,{}).get(source)
                    if x!=y:
                        changed.append(dict(row,slot=i,field=k,layer=source,before=x,after=y))
    return dict(format='ho-character-observation',version=1,before=before['phase'],after=after['phase'],
                receipts=[stamp(before),stamp(after)],renderers=len(a),changes=changed,watch=before.get('watch'),
                counts=dict(Counter(d['field'] for d in changed)),meshComparison=mesh_at,
                scope='Only recorded values. A write between samples does not identify a writer.',writable=False)


def parser():
    cmd = argparse.ArgumentParser(description=__doc__, allow_abbrev=False)
    subs = cmd.add_subparsers(dest='command', required=True)
    def sub(name):
        s = subs.add_parser(name, allow_abbrev=False)
        s.add_argument('--out', required=True, type=Path)
        return s
    candidates = sub('list')
    candidates.add_argument('project')
    candidates.add_argument('--scope', default='Assets')
    inventory = sub('scan')
    inventory.add_argument('project')
    inventory.add_argument('--prefab', required=True)
    inventory.add_argument('--scene', action='append', default=[])
    inventory.add_argument('--search', action='append', default=[], help='Extra Assets/... GUID search root')
    diff = sub('compare')
    diff.add_argument('--incoming', required=True)
    diff.add_argument('--current', required=True)
    diff.add_argument('--base', help='Confirmed common source, never inferred')
    diff.add_argument('--incoming-inventory', help='Matching Inspect inventory for the incoming prefab')
    diff.add_argument('--current-inventory', help='Matching Inspect inventory for the current prefab')
    trial = sub('request')
    trial.add_argument('project', help='A disposable project containing all three versions')
    for key in ('id','base','incoming','current','renderer'):
        trial.add_argument('--'+key,required=True)
    op = trial.add_mutually_exclusive_group(required=True)
    op.add_argument('--key')
    op.add_argument('--slot',type=int)
    op.add_argument('--mesh',action='store_true')
    trial.add_argument('--watch',action='append',default=[])
    proof = sub('receipt')
    proof.add_argument('project')
    proof.add_argument('--request',type=Path,required=True)
    proof.add_argument('--plan-sha256',required=True)
    review = sub('runtime')
    review.add_argument('before')
    review.add_argument('after')
    review.add_argument('--mesh-at', help='Report an intentional mesh ID change at this one exact skinned path')
    return cmd


def main(argv=None):
    a = parser().parse_args(argv)
    try:
        require(not a.out.exists(), 'Use a fresh report path')
        if a.command in ('list','scan','request','receipt'):
            root = project(a.project)
            require(not a.out.resolve().is_relative_to(root), 'Keep reports outside the project')
        if a.command == 'list':
            r = discover(root, a.scope)
            stats = dict(prefabs=len(r['prefabs']))
        elif a.command == 'scan':
            r = scan(root, a.prefab, a.scene, a.search)
            stats = dict(models=len(r['models']), slots=len(r['slots']), issues=len(r['issues']),
                         scenes=[s['status'] for s in r['scenes']])
        elif a.command == 'compare':
            r = compare(read(a.incoming),read(a.current),read(a.base) if a.base else None,
                        read(a.incoming_inventory) if a.incoming_inventory else None,
                        read(a.current_inventory) if a.current_inventory else None)
            stats = dict(counts=r['counts'],slots=r['explicitSlots'],observed=r['observedSlots'],issues=len(r['issues']),scenes=r['scenes'],
                         mapped={k:len(v['mapped']) for k,v in r['locations'].items()})
        elif a.command == 'request':
            r = request(root,a.id,a.base,a.incoming,a.current,a.renderer,a.key,a.slot,a.mesh,a.watch)
            stats = dict(id=a.id,operation=r['operation'])
        elif a.command == 'receipt':
            r = receipt(root,a.request,a.plan_sha256)
            stats = dict(trial=r['trial'],candidate=r['candidate'],restore=r['restore'],counts=r['counts'])
        elif a.command == 'runtime':
            r = runtime(read(a.before),read(a.after),a.mesh_at)
            stats = dict(renderers=r['renderers'],changes=len(r['changes']),counts=r['counts'])
        save(a.out, r)
        print(json.dumps(dict(ok=True, file=str(a.out), sha256=digest(a.out), **stats), ensure_ascii=False))
        return 0
    except (OSError, ValueError, TypeError, KeyError, IndexError, AttributeError, OverflowError) as exc:
        print(json.dumps(dict(ok=False, error=str(exc)), ensure_ascii=False))
        return 1


if __name__=='__main__':
    sys.exit(main())
