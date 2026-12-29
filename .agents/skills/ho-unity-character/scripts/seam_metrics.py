"""Measure corresponding open edges across two disposable Unity garment probes. Never edit the model."""
from collections import Counter, defaultdict
import argparse
from hashlib import sha256
import json
from pathlib import Path
import sys

import numpy as np
from scipy.spatial import cKDTree


def check(ok, message):
    if not ok:
        raise ValueError(message)


def load(folder, name, meta):
    raw = (folder/(name+'.bin')).read_bytes()
    check(sha256(raw).hexdigest()==meta[name+'Sha256'], 'Different geometry snapshot')
    cursor = 0
    poses = len(meta['poses'])
    parts = len(meta['roles'])
    def chunk(n, dtype='<f4'):
        nonlocal cursor
        check(0<n<100_000_000 and cursor+n*4<=len(raw), 'Invalid or truncated geometry')
        data = np.frombuffer(raw, dtype=dtype, count=n, offset=cursor)
        cursor += n*4
        return data
    def size():
        return int(chunk(1,'<i4')[0])
    geometry = [[] for _ in range(parts)]
    counts, faces, rotations, weights = [], [], [], []
    for i in range(poses+2):
        test = 0<i<poses+1
        if test:
            rotations.append(chunk(5))
        row = []
        for j in range(parts):
            if not i:
                counts.append(size())
                tri = chunk(size(),'<i4').reshape(-1,3)
                check(0<=tri.min() and tri.max()<counts[j], 'Face indices out of range')
                faces.append(tri)
            points = chunk(3*counts[j]).reshape(-1,3)
            check(np.isfinite(points).all(), 'Invalid vertex position')
            geometry[j].append(points)
            if test and j<2:
                row.append(float(chunk(1)[0]))
        if test:
            weights.append(row)
    check(cursor==len(raw), 'Unexpected trailing data')
    xyz = [np.stack(g).astype(float)*1000 for g in geometry]
    for part in xyz:
        check(np.max(np.abs(part[0]-part[-1]))<=.001, 'Mesh did not return to neutral')
    return xyz,faces,np.array(rotations),np.array(weights)


def boundary(triangles, before, after):
    # FBX can split a vertex at UVs and normals. Only group identical rest positions
    # when they remain together throughout both tests. Never weld by proximity.
    xyz, index, group = np.unique(before[0],axis=0,return_index=True,return_inverse=True)
    group = group.reshape(-1)
    for variant in (before,after):
        check(np.max(np.abs(variant-variant[:,index][:,group]))<=.001,
              'Coincident vertices split in motion. Supply an explicit seam correspondence.')
    tris = group[triangles]
    edges = Counter(tuple(sorted((i,j))) for a,b,c in tris for i,j in ((a,b),(b,c),(c,a)) if i!=j)
    border = {edge for edge,count in edges.items() if count==1}
    return xyz,index,border


def match(first, second, tolerance):
    check(0<tolerance<=.05, 'Use only nearly coincident open edges, up to 0.05 mm')
    x,xi,xe = first
    y,yi,ye = second
    near = cKDTree(y).query_ball_point(x,tolerance)
    reverse = cKDTree(x).query_ball_point(y,tolerance)
    targets = {i:row[0] for i,row in enumerate(near) if len(row)==1 and len(reverse[row[0]])==1}
    neighbors = defaultdict(set)
    for i,j in xe:
        if i in targets and j in targets and tuple(sorted((targets[i],targets[j]))) in ye:
            neighbors[i].add(j)
            neighbors[j].add(i)
    check(neighbors and all(len(v)==2 for v in neighbors.values()),
          'No unambiguous closed seam. Use explicit boundary pairs instead.')
    loops = []
    unseen = set(neighbors)
    while unseen:
        start = min(unseen)
        route = [start]
        unseen.remove(start)
        while True:
            options = sorted(neighbors[route[-1]] & unseen)
            if not options:
                break
            route.append(options[0])
            unseen.remove(route[-1])
        check(len(route)>=3 and start in neighbors[route[-1]], 'Incomplete loop')
        loops.append(route)
    left = np.array([k for loop in loops for k in loop])
    right = np.array([targets[k] for k in left])
    return xi[left],yi[right],list(map(len,loops))


def measure(folder, comparison, tolerance=.001):
    meta = json.loads((folder/'samples.json').read_text('utf-8-sig'))
    raw = comparison.read_bytes()
    doc = json.loads(raw.decode('utf-8-sig'))
    check(doc.get('ok') is True and doc['change']['kind']=='register' and meta['version']==1 and
          sha256(raw).hexdigest()==meta['comparisonSha256'], 'Wrong registration audit')
    targets = doc['change']['added']
    check(1<=len(targets)<=128 and 2<=len(meta['roles'])<=3 and meta['roles'][0]==doc['change']['mesh']
          and meta['poses']==[r['key'] for r in targets] and meta['bones']==[r['bone'] for r in targets],
          'Inconsistent selected garment or control order')
    a,ta,ra,wa = load(folder,'baseline',meta)
    b,tb,rb,wb = load(folder,'candidate',meta)
    check(np.isfinite(ra).all() and np.allclose(ra,rb,rtol=0,atol=1e-6), 'Different rotations')
    check(np.allclose(wa[:,1],wb[:,1],rtol=0,atol=.005) and
          np.allclose(wb[:,0],[r['weight'] for r in targets],rtol=0,atol=.05) and
          np.max(np.abs(wa[:,0]))<.005, 'Unexpected active shape weights')
    for i,(x,y) in enumerate(zip(a,b)):
        check(np.array_equal(ta[i],tb[i]) and x.shape==y.shape and np.max(abs(x[0]-y[0]))<=.001,
              'Different rest mesh or topology')
    extra = {role:float(np.max(np.linalg.norm(x-y,axis=-1))) for role,x,y in zip(meta['roles'][1:],a[1:],b[1:])}
    check(max(extra.values())<=.001, 'Another garment moved. Inspect both assemblies.')
    surfaces = [boundary(ta[i],a[i],b[i]) for i in (0,1)]
    x,y,sizes = match(*surfaces,tolerance)
    def gaps(parts):
        return np.linalg.norm(parts[0][:,x]-parts[1][:,y],axis=-1)
    old,new = gaps(a),gaps(b)
    def stats(values):
        return dict(maxMm=float(values.max()),p95Mm=float(np.percentile(values,95)),
                    over1mm=int(np.sum(values>1)))
    rows = [dict(key=target['key'],bone=target['bone'],degrees=float(ra[i,0]),
                 directEffectMm=target['maxDeltaMm'],before=stats(old[i+1]),after=stats(new[i+1]))
            for i,target in enumerate(targets)]
    return dict(version=1,comparisonSha256=meta['comparisonSha256'],roles=meta['roles'],
                baselineSha256=meta['baselineSha256'],candidateSha256=meta['candidateSha256'],
                loopSizes=sizes,toleranceMm=tolerance,otherPeakChangesMm=extra,
                matchedIndices=list(zip(x.tolist(),y.tolist())),rest=stats(old[0]),
                before=stats(old[1:-1]),after=stats(new[1:-1]),poses=rows,
                scope='Matched closed boundaries under static control poses only. No cloth or motion.')


def main():
    p=argparse.ArgumentParser(description=__doc__,allow_abbrev=False)
    p.add_argument('samples',type=Path,help='Directory emitted by HoSeamProbe')
    p.add_argument('comparison',type=Path,help='Verified registration diff')
    p.add_argument('--tolerance-mm',type=float,default=.001)
    p.add_argument('--out',required=True,type=Path)
    args=p.parse_args()
    try:
        result=measure(args.samples,args.comparison,args.tolerance_mm)
        text=json.dumps(result,ensure_ascii=False,indent=2,allow_nan=False)
        with args.out.open('x',encoding='utf-8')as f:
            f.write(text+'\n')
        print('Loops:',result['loopSizes'],'peak gap mm:',result['before']['maxMm'],'->',result['after']['maxMm'])
        return 0
    except (ValueError,KeyError,TypeError,OSError,AttributeError,OverflowError) as error:
        print('Review required:',error,file=sys.stderr)
        return 1


if __name__=='__main__':
    sys.exit(main())
