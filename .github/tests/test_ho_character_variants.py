"""Keep a local character edit inside the selected key or garment."""
import copy
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest

root = Path(__file__).resolve().parents[2]/'.agents/skills/ho-unity-character/scripts'
spec = importlib.util.spec_from_file_location('variants', root/'compare_variants.py')
v = importlib.util.module_from_spec(spec)
spec.loader.exec_module(v)


class VariantAudit(unittest.TestCase):
    def setUp(self):
        key = dict(relative='Basis', value=0, sha256='a', maxDelta=.01)
        shape = dict(key='Smile', maxFullMm=10, changedMeshes=1)
        second = dict(key='Jaw', maxFullMm=5, changedMeshes=1)
        self.driver = dict(mesh='Sleeve', key='Raise', bone='arm', enabled=True, listed=False, exact=True, ruleId='r')
        self.a = dict(plan=dict(armature='A'), hashes=dict(inventory='a'),
                      handoff=dict(sourceSha256='src', face=dict(keys=['Smile','Jaw'], meshes=['Face']),
                                   unlistedCorrectives=[self.driver], correctiveTargets=[]),
                      probe=dict(controls=[], channels=[shape,second], noMotion=[], unlistedDrivers=1),
                      reopened=dict(rigs=[dict(name='A',correctiveDrivers=[self.driver])],
                                    meshes=dict(Face=dict(keys=dict(Smile=key),topology='tri'))))

    def gain(self):
        b = copy.deepcopy(self.a)
        b['plan'].update(gains=[dict(mesh='Face',keys=['Smile'],scale=.9)])
        b['reopened']['meshes']['Face']['keys']['Smile'].update(sha256='b',maxDelta=.009)
        b['probe']['channels'][0]['maxFullMm']=9
        return b

    def test_single_gain(self):
        result = v.compare(self.a,self.gain(),gain=['Face','Smile'])
        self.assertEqual(result['change']['scales'],[1,.9])
        self.assertEqual(result['pendingDrivers'],1)

    def test_another_channel_or_shape(self):
        for kind in ('pose','topology','other','inventory','nochange'):
            b=self.gain()
            if kind=='pose':
                b['probe']['channels'][1]['maxFullMm']+=1
            if kind=='topology':
                b['reopened']['meshes']['Face']['topology']='new'
            if kind=='other':
                b['plan']['collections']=['Cloth']
            if kind=='inventory':
                b['hashes']['inventory']='b'
            if kind=='nochange':
                b['reopened']['meshes']['Face']['keys']['Smile']['sha256']='a'
            with self.subTest(kind=kind),self.assertRaises(ValueError):
                v.compare(self.a,b,gain=['Face','Smile'])

    def test_register(self):
        b=copy.deepcopy(self.a)
        b['plan']['correctiveScope']=[dict(mesh='Sleeve',ruleId='r',count=1)]
        b['handoff']['unlistedCorrectives']=[]
        b['reopened']['rigs'][0]['correctiveDrivers']=[dict(self.driver,listed=True)]
        b['probe']['controls']=[dict(mesh='Sleeve',key='Raise',bone='arm',maxDeltaMm=15,weight=100)]
        b['probe']['unlistedDrivers']=0
        self.assertEqual(v.compare(self.a,b,register='Sleeve')['change']['moved'],1)
        with self.assertRaises(ValueError):
            v.compare(self.a,b,register='Ribbon')
        b['probe']['controls'][0]['bone']='elbow'
        with self.assertRaises(ValueError):
            v.compare(self.a,b,register='Sleeve')

    def test_read_receipt_and_changed_fbx(self):
        with tempfile.TemporaryDirectory() as temp:
            base=Path(temp)
            m=base/'model'
            m.mkdir()
            for name in ('plan.json','inventory.json','reopened.json','export-only.json','Character.blend'):
                (base/name).write_text('{"sourceSha256":"src"}',encoding='utf-8')
            files=[]
            for name in ('c.fbx','h.json','g.json','a.json'):
                (m/name).write_text('{}',encoding='utf-8')
                files.append(dict(file=name,sha256=v.digest(m/name)))
            h=dict(format='ho-character-handoff',version=1,sourceSha256='src',files=files,fbx='c.fbx',
                   humanoid='h.json',collections='g.json',constraints='a.json',corrective='',
                   planSha256=v.digest(base/'plan.json'),blendSha256=v.digest(base/'Character.blend'),
                   omissionsSha256=v.digest(base/'export-only.json'),face=dict(keys=[],meshes=[]),
                   diagnostics=[],constraintReview=False,requiresReview=False,unlistedCorrectives=[],correctiveTargets=[])
            (m/'handoff.json').write_text(json.dumps(h),encoding='utf-8')
            report=dict(completed=True,avatar=True,reloaded=True,auxSkipped=False,error='',sourceDiagnostics=False,
                        handoffSha256=v.digest(m/'handoff.json'),unlistedDrivers=0,unlistedAnimated=0,
                        correctiveTargets=0,controls=[],faceBindings=0,channels=[])
            (base/'probe.json').write_text(json.dumps(report),encoding='utf-8')
            self.assertEqual(v.load(base,base/'probe.json')['handoff'],h)
            (m/'c.fbx').write_bytes(b'changed')
            with self.assertRaisesRegex(ValueError,'changed model'):
                v.load(base,base/'probe.json')


@unittest.skipUnless(importlib.util.find_spec('numpy') and importlib.util.find_spec('scipy'),
                     'Optional mesh analysis dependencies')
class SeamAnalysis(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        spec = importlib.util.spec_from_file_location('seam', root/'seam_metrics.py')
        cls.tool = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(cls.tool)

    def mesh(self):
        np = self.tool.np
        v = np.array([[0.,0,0], [1.,0,0], [1.,1,0], [0.,1,0], [0.,0,0]])
        return np.array([[0,1,2],[4,2,3]]),np.stack([v,v,v])

    def test_matching_closed_boundary(self):
        tri,v = self.mesh()
        a = self.tool.boundary(tri,v,v)
        b = self.tool.boundary(tri,v+.0001,v+.0001)
        x,y,sizes = self.tool.match(a,b,.001)
        self.assertEqual(sizes,[4])
        self.assertEqual(x.tolist(),y.tolist())
        with self.assertRaises(ValueError):
            self.tool.match(a,b,1)

    def test_open_chain_and_split_duplicates(self):
        tri,v = self.mesh()
        other = v.copy()
        other[:,1,2] = .5
        a = self.tool.boundary(tri,v,v)
        b = self.tool.boundary(tri,other,other)
        with self.assertRaises(ValueError):
            self.tool.match(a,b,.001)
        other[1,4,2] = .01
        with self.assertRaises(ValueError):
            self.tool.boundary(tri,v,other)

    def test_changed_or_truncated_stream(self):
        with tempfile.TemporaryDirectory() as folder:
            folder = Path(folder)
            (folder/'baseline.bin').write_bytes(b'abc')
            meta = dict(poses=['A'],roles=['a','b'],baselineSha256='wrong')
            with self.assertRaisesRegex(ValueError,'Different geometry'):
                self.tool.load(folder,'baseline',meta)
            meta['baselineSha256'] = v.digest(folder/'baseline.bin')
            with self.assertRaisesRegex(ValueError,'truncated'):
                self.tool.load(folder,'baseline',meta)


if __name__=='__main__':
    unittest.main()
