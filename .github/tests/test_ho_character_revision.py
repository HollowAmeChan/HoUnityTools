"""Asset handoff behavior. Fixtures are synthetic and never launch an editor."""
from copy import deepcopy
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock
from types import SimpleNamespace

root = Path(__file__).resolve().parents[2] / '.agents/skills/ho-unity-character/scripts'
spec = importlib.util.spec_from_file_location("revision", root / 'character_revision.py')
r = importlib.util.module_from_spec(spec)
spec.loader.exec_module(r)
runner = importlib.util.spec_from_file_location("revision_trial", root / 'revision_trial.py')
trial = importlib.util.module_from_spec(runner)
with mock.patch.dict("sys.modules", {"character_revision": r}):
    runner.loader.exec_module(trial)

MODEL, ACTOR, FIRST, SECOND, THIRD, TEX = (str(i)*32 for i in range(1,7))


def obj(guid,number):
    return f'{{fileID: {number}, guid: {guid}, type: 3}}'


def override(source, item, material, index=0):
    return (
        '    - target: '+obj(source,item)+'\n'
        f"      propertyPath: 'm_Materials.Array.data[{index}]'\n"
        '      value: \n'
        '      objectReference: '+obj(material,2100000)+'\n')


def nested(source, item, data):
    return (f'--- !u!1001 &{item}\nPrefabInstance:\n  m_Modification:\n    m_Modifications:\n'
            +data+'  m_SourcePrefab: '+obj(source,100100000)+'\n')


class CharacterReview(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.home=Path(temp.name)
        self.project=self.home/'Project'
        (self.project/'ProjectSettings').mkdir(parents=True)
        (self.project/'ProjectSettings/ProjectVersion.txt').write_text('Unity test\n')
        self.folder=self.project/'Assets'/'演员'
        self.folder.mkdir(parents=True)
        self.asset='Assets/演员/Actor.prefab'
        self.prefab=self.project/self.asset
        self.model=self.folder/'A.fbx'
        self.model.write_bytes(b'fbx')
        self.meta(self.model,MODEL)
        self.meta(self.prefab,ACTOR)
        for name,g in [('one',FIRST),('two',SECOND),('three',THIRD)]:
            path=self.folder/(name+'.mat')
            path.write_text('%YAML 1.1\n  m_Shader: '+obj('e'*32,4800000)+'\n'
                '    - _BaseColor: {r: 1, g: 1, b: 1, a: 1}\n'
                '        m_Texture: '+obj(TEX,2800000)+'\n')
            self.meta(path,g)
        tex=self.folder/'x.png'
        tex.write_bytes(b'bytes')
        self.meta(tex,TEX)
        self.direct=('--- !u!137 &81\nSkinnedMeshRenderer:\n  m_Mesh: '+obj(MODEL,1)+'\n'
                     '  m_Materials:\n  - '+obj(FIRST,2100000)+'\n')
        self.setup_prefab()

    @staticmethod
    def meta(path,key):
        path.with_name(path.name+'.meta').write_text('fileFormatVersion: 2\nguid: '+key+'\n')

    def setup_prefab(self, material=FIRST, more=''):
        self.prefab.write_text('%YAML 1.1\n'+self.direct+nested(MODEL,9,override(MODEL,-7,material))+more)

    def scan(self,*scenes):
        return r.scan(r.project(self.project), self.asset, scenes)

    def test_compare_separate_provenance(self):
        a=self.scan()
        self.setup_prefab(SECOND)
        b=self.scan()
        self.setup_prefab(THIRD)
        c=self.scan()
        for base,inc,cur,state in [(a,b,c,'conflict'),(a,b,a,'source'),(a,a,c,'local'),
                                    (a,b,b,'converged'),(None,b,c,'unknown')]:
            with self.subTest(state=state):
                result=r.compare(inc,cur,base)
                self.assertFalse(result['writable'])
                self.assertEqual(result['counts']['slots'],{'equal':1,state:1})
        self.assertEqual(r.compare(b,a)['explicitSlots']['changedReferences'],1)

    def test_same_guid_asset_change(self):
        a=self.scan()
        (self.folder/'x.png').write_bytes(b'different texture')
        b=self.scan()
        self.assertEqual(r.compare(b,a,a)['counts']['slots'],{'source':2})
        self.assertEqual(r.compare(b,a)['explicitSlots']['changedReferences'],0)
        self.assertTrue(r.compare(b,a)['prefabBytesMatch'])
        (self.folder/'one.mat').write_text('%YAML 1.1\n  m_Name: Other\n')
        self.assertEqual(r.compare(self.scan(),a,b)['counts']['slots'],{'conflict':2})

    def test_missing_is_unknown_not_delete(self):
        a=self.scan()
        self.prefab.write_text('%YAML 1.1\n'+self.direct)
        row=r.compare(a,self.scan())
        self.assertEqual(row['explicitSlots']['onlyIncoming'],1)
        self.assertEqual(row['counts']['slots']['unknown'],1)
        self.setup_prefab('b'*32)
        self.assertEqual(r.compare(self.scan(),a,a)['counts']['slots']['incomplete'],1)

    def test_new_model_may_renumber_objects(self):
        a=self.scan()
        self.model.write_bytes(b'changed')
        self.setup_prefab(SECOND)
        report=r.compare(self.scan(),a,a)
        self.assertEqual(report['counts']['models'],{'source':1})
        self.assertEqual(report['counts']['slots']['checkIdentity'],1)

    def test_importer_alone_can_invalidate_nested_ids(self):
        a=self.scan()
        with r.meta(self.model).open('a') as f:
            f.write('ModelImporter:\n  fileIdsGeneration: 2\n')
        b=self.scan()
        report=r.compare(b,a,a)
        self.assertEqual(report['counts']['slots'],{'equal':1,'checkIdentity':1})
        self.assertTrue(report['currentAsBase'])
        self.assertEqual(report['explicitSlots']['changedReferences'],0)

    def test_ambiguous_nested_prefab_and_duplicate_slot(self):
        a=self.scan()
        self.setup_prefab(more=nested(MODEL,10,override(MODEL,-7,SECOND)))
        report=r.compare(self.scan(),a,a)
        self.assertTrue(report['issues'])
        self.assertNotIn('source',report['counts']['slots'])
        self.prefab.write_text('%YAML 1.1\n'+nested(MODEL,2,override(MODEL,7,FIRST)*2))
        with self.assertRaises(ValueError):
            self.scan()

    def test_duplicates_and_wrong_identity(self):
        a=self.scan()
        self.meta(self.prefab,'c'*32)
        with self.assertRaises(ValueError):
            r.compare(self.scan(),a)
        self.meta(self.prefab,MODEL)
        with self.assertRaises(ValueError):
            self.scan()

    def test_only_selected_scene_instances(self):
        path=self.project/'Assets/show.unity'
        path.write_text('%YAML 1.1\n'+nested(ACTOR,10,override(ACTOR,24,SECOND))+
                        nested(ACTOR,11,override(ACTOR,24,FIRST))+nested(MODEL,12,override(MODEL,24,FIRST)))
        scene=self.scan('Assets/show.unity')['scenes'][0]
        self.assertEqual([i['fileId'] for i in scene['instances']],['10','11'])
        self.assertTrue(all(i['complete'] for i in scene['instances']))
        diff=r.compare(self.scan(),self.scan('Assets/show.unity'))
        self.assertEqual(diff['scenes']['current'][0]['byInstance'][0],
                         dict(fileId='10',complete=True,overrides={'m_Materials':1},
                              documentSha256=scene['instances'][0]['documentSha256']))
        path.write_bytes(b'\x00scene')
        self.assertEqual(self.scan('Assets/show.unity')['scenes'][0]['status'],'binaryRequiresUnity')

    def test_renderer_paths_are_bound_to_identity_and_slot(self):
        a=self.scan()
        def identity(k):
            return dict(guid=k,fileHash=a['files'][k]['sha256'],metaHash=a['files'][k]['meta'])
        def entry(name):
            return dict(path=name,type='SkinnedMeshRenderer')
        inventory=dict(phase='asset',actor=ACTOR+'/1',sources=[identity(k) for k in (ACTOR,MODEL)],
            origins=[dict(entry('Brows'),chain=[ACTOR+'/81']),dict(entry('Eyes'),chain=[ACTOR+'/503',MODEL+'/-7'])],
            renderers=[dict(entry(n),slots=[dict(asset=FIRST+'/2100000')]) for n in ('Brows','Eyes')])
        self.setup_prefab(SECOND)
        diff=r.compare(a,self.scan(),incoming_inventory=inventory)
        self.assertEqual(len(diff['locations']['incoming']['mapped']),2)
        self.assertEqual(diff['differences'][0]['locations']['incoming']['renderer'],'Eyes')
        with self.assertRaisesRegex(ValueError,'match the scanned'):
            r.compare(a,self.scan(),current_inventory=inventory)
        one=deepcopy(inventory)
        one['sources'][1]['metaHash']='wrong importer'
        self.assertEqual(len(r.locate(a,one)['mapped']),1)
        two=deepcopy(inventory)
        two['renderers'][1]['slots'][0]['asset']=SECOND+'/2100000'
        self.assertEqual(len(r.locate(a,two)['mapped']),1)
        three=deepcopy(inventory)
        three['origins'][1]['path']=three['renderers'][1]['path']='Brows'
        self.assertFalse(r.locate(a,three)['mapped'])
        self.prefab.write_text('%YAML 1.1\n'+self.direct+nested(MODEL,9,''))
        inherited=self.scan()
        view=deepcopy(inventory)
        view['sources'][0]['fileHash']=inherited['prefabSha256']
        view['renderers'][1]['slots'][0]['asset']=SECOND+'/2100000'
        diff=r.compare(a,inherited,incoming_inventory=inventory,current_inventory=view)
        self.assertEqual(diff['observedSlots'],dict(paired=2,changedReferences=1,unmappedOrAmbiguous=0))
        entry=diff['differences'][0]
        self.assertIsNone(entry['current'])
        self.assertFalse(entry['locations']['current']['explicit'])
        self.assertEqual(entry['locations']['current']['observed'],SECOND+'/2100000')
        self.assertEqual(entry['status'],'unknown')

    def test_cannot_seal_mixed_scan(self):
        f=self.project/'Assets/show.unity'
        f.write_bytes(b'binary')
        s=self.scan('Assets/show.unity')
        self.assertIsNone(r.compare(self.scan(),s)['scenes']['current'][0]['instances'])
        f.write_bytes(b'later')
        with self.assertRaisesRegex(ValueError,'Scene changed'):
            r.recheck(self.project,s)
        s=self.scan()
        (self.folder/'x.png').write_bytes(b'updated')
        with self.assertRaisesRegex(ValueError,'Asset changed'):
            r.recheck(self.project,s)

    def test_request_is_narrow(self):
        other=self.folder/'New.prefab'
        other.write_bytes(self.prefab.read_bytes())
        self.meta(other,'7'*32)
        args=self.project,'Face2',self.asset,'Assets/演员/New.prefab',self.asset,'Rig/Body'
        self.assertEqual(r.request(*args,key='jawOpen')['operation'],'key')
        self.assertEqual(r.request(*args,slot=0)['slot'],0)
        self.assertEqual(r.request(*args,mesh=True)['operation'],'mesh')
        for config in (dict(key=''),dict(slot=-1),dict(key='a',mesh=True),dict(),dict(slot=0,key='x')):
            with self.assertRaises(ValueError):
                r.request(*args,**config)
        (self.project/'Library/HoRevisions/Face2').mkdir(parents=True)
        with self.assertRaises(ValueError):
            r.request(*args,slot=1)

    def test_job_requires_independent_imports(self):
        other=self.folder/'Incoming.prefab'
        other.write_bytes(self.prefab.read_bytes())
        self.meta(other,ACTOR)
        args=self.project,'Face2',self.asset,'Assets/演员/Incoming.prefab',self.asset,'Rig/Body'
        with self.assertRaisesRegex(ValueError,'Duplicate project GUID'):
            r.request(*args,mesh=True)
        self.meta(other,'7'*32)
        for field,value in [(1,'CON'),(1,'../bad'),(4,'Assets/演员/A.fbx'),(5,'Face//Body')]:
            bad=list(args)
            bad[field]=value
            with self.assertRaises(ValueError):
                r.request(*bad,mesh=True)

    def test_receipt_needs_reopen_and_reports_changes_afterward(self):
        cfg=r.request(self.project,'Take3',self.asset,'Assets/演员/A.fbx',self.asset,'Face',key='Open')
        job=self.home/'job.json'
        r.save(job,cfg)
        directory=self.project/'Library/HoRevisions/Take3'
        directory.mkdir(parents=True)
        def version(p,value):
            return dict(path=r.relative(self.project,p),fileHash=r.digest(p),metaHash=r.digest(r.meta(p)),
                        focus=value,assembly='original',data=dict(selected=value,maxLocalDisplacement=value,others=44))
        base=version(self.prefab,1)
        donor=version(self.model,2)
        file=directory/'plan.json'
        r.save(file,dict(unity='test',ready=True,blocked='',requestHash=r.digest(job),disposition='source',
                         current=base,basis=base,incoming=donor))
        approved=r.digest(file)
        folder=self.project/'Assets/HoRevisionChecks/Take3'
        folder.mkdir(parents=True)
        row=dict(planHash=approved,coldReload=False,before='a',after='b',restored='a',
                 baseAsset='original',candidateAsset='modified',differentAfterInstantiation=True,
                 sourceUnchanged=True,returnedToOriginal=True,measured=donor['data'],structure='known',
                 objects=12,components=25,slots=4,renderers=2)
        for name,label,g in [('Actor.prefab','variant','b'),('Delta.asset','mesh','c')]:
            p=folder/name
            p.write_bytes(b'trial')
            self.meta(p,g*32)
            row.update({label:r.relative(self.project,p),label+'Hash':r.digest(p),
                        label+'MetaHash':r.digest(r.meta(p))})
        r.save(directory/'candidate.json',row)
        def load():
            return r.receipt(self.project,job,approved)
        with self.assertRaises(FileNotFoundError):
            load()
        saved=directory/'verified.json'
        r.save(saved,dict(row,coldReload=True))
        result=load()
        self.assertEqual(result['restore'],self.asset)
        self.assertTrue(result['instantiationChanges'])
        self.assertFalse(result['referencesDonor'] or result['writable'])
        with self.assertRaisesRegex(ValueError,'plan changed'):
            r.receipt(self.project,job,'0'*64)
        saved.write_text(json.dumps(dict(row,coldReload=True,after='c')))
        with self.assertRaisesRegex(ValueError,'Reopen'):
            load()
        saved.write_text(json.dumps(dict(row,coldReload=True)))
        self.meta(folder/'Delta.asset','8'*32)
        with self.assertRaisesRegex(ValueError,'Changed since trial'):
            load()
        self.meta(folder/'Delta.asset','c'*32)
        self.model.write_bytes(b'drift')
        with self.assertRaisesRegex(ValueError,'Changed since trial'):
            load()

    def test_templates_do_not_replace_local_code(self):
        trial.templates(self.project,True)
        editor=self.project/'Assets/Editor'
        self.assertEqual(len(list(editor.glob('HoRevision*.cs'))),3)
        trial.templates(self.project,False)
        custom=editor/'HoRevisionProbe.cs'
        custom.write_text('// Local change')
        with self.assertRaisesRegex(ValueError,'different probe'):
            trial.templates(self.project,True)
        self.assertEqual(custom.read_text(),'// Local change')

    def test_runner_refuses_production_mixups_before_adding_files(self):
        exe=self.home/'Unity.exe'
        exe.touch()
        job=self.home/'request.json'
        cfg=r.request(self.project,'Job2',self.asset,'Assets/演员/A.fbx',self.asset,'Face',key='Open')
        r.save(job,dict(cfg,project=self.home.as_posix()))
        args=SimpleNamespace(sandbox=self.project,unity=exe,out=self.home/'run',command='plan',request=job)
        with mock.patch.object(trial.subprocess,'run') as launch:
            with self.assertRaisesRegex(ValueError,'Wrong project'):
                trial.run(args)
            args.out=self.project/'reports'
            with self.assertRaisesRegex(ValueError,'outside'):
                trial.run(args)
            args.out=self.home/'ok'
            (self.project/'Temp').mkdir()
            (self.project/'Temp/UnityLockfile').touch()
            with self.assertRaisesRegex(ValueError,'open'):
                trial.run(args)
            launch.assert_not_called()
        self.assertFalse((self.project/'Assets/Editor').exists())

    def test_tamper_and_unsafe_paths(self):
        a=self.scan()
        b=deepcopy(a)
        b['slots'].clear()
        with self.assertRaises(ValueError):
            r.compare(b,a)
        for bad in ('../Actor.prefab','C:/Assets/a.prefab','Assets/../ProjectSettings/ProjectVersion.txt'):
            with self.assertRaises(ValueError):
                r.asset(self.project,bad)
        f=self.home/'data.json'
        r.save(f,a)
        self.assertEqual(r.read(f)['receipt'],a['receipt'])
        with self.assertRaises(FileExistsError):
            r.save(f,{'a':0})
        f.write_text('{"a":1,"a":1}')
        with self.assertRaises(ValueError):
            r.read(f)

    def test_runtime_allows_one_declared_mesh_and_still_detects_weight_drift(self):
        skin=dict(type='SkinnedMeshRenderer',active=True,enabled=True,layer=1,block=False,
                  mesh='ref1',vertices=4,keys=['Smile'],weights=[20],slots=[])
        a=dict(phase='before',renderers=[dict(skin,path='Eyes'),dict(skin,path='Face')])
        b=deepcopy(a)
        b['renderers'][1]['mesh']='ref2'
        b['renderers'][0]['weights']=[0]
        for selector in (None,'Eyes','Missing'):
            with self.assertRaises(ValueError):
                r.runtime(a,b,selector)
        self.assertEqual(r.runtime(a,b,'Face')['counts'],{'mesh':1,'weights':1})
        for k,v in (('keys',['Closed']),('mesh','null'),('vertices',5)):
            c=deepcopy(b)
            c['renderers'][1][k]=v
            with self.assertRaises(ValueError):
                r.runtime(a,c,'Face')
        b['renderers'][0]['mesh']='ref3'
        with self.assertRaises(ValueError):
            r.runtime(a,b,'Face')

    def test_runtime_uses_per_slot_and_shared_properties(self):
        m=dict(name="Eye",asset="asset",shader="Skin",queue=2000,keywords="",block=False,
               values=[dict(property='_Light',material="1",perRenderer="",perSlot="")])
        a=dict(phase='before',renderers=[dict(path='Eyes',type='Skin',active=True,enabled=True,
            layer=1,block=False,mesh='ref1',vertices=4,keys=['Smile'],weights=[20],slots=[m])])
        b=deepcopy(a)
        b['phase']='after'
        x=b['renderers'][0]['slots'][0]
        x['asset']='instance'
        x['values'][0].update(material='2',perSlot='3')
        rows=r.runtime(a,b)['changes']
        self.assertEqual([(row['field'],row.get('layer')) for row in rows],
                         [('asset',None),('_Light','material'),('_Light','perSlot')])
        b['watch']=['_Other']
        with self.assertRaisesRegex(ValueError,'watched'):
            r.runtime(a,b)
        del b['watch']
        b['renderers']*=2
        with self.assertRaises(ValueError):
            r.runtime(a,b)


if __name__=='__main__':
    unittest.main()
