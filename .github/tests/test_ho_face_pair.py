"""Test diagnostic profiles separately from the user's calibrated profile."""
import importlib.util
import json
from pathlib import Path
import unittest


script = Path(__file__).resolve().parents[2]/'.agents/skills/ho-unity-character/scripts/face_pair.py'
spec = importlib.util.spec_from_file_location('face_pair', script)
pair = importlib.util.module_from_spec(spec)
spec.loader.exec_module(pair)


def data(x):
    return json.dumps(x).encode()


class DiagnosticFace(unittest.TestCase):
    def setUp(self):
        self.body=dict(format='ho-character-handoff', version=1,meshes=['Head','Eye'],
                       face=dict(meshes=['Head'],keys=['jawOpen','tongueOut']),correctiveTargets=[])

    def test_independent_uncalibrated(self):
        value,graph,routes=pair.convert(data(self.body),{'jawOpen':'Jaw','tongueOut':'Tongue'})
        self.assertEqual([r['expression'] for r in value['inputs']],['Jaw','Tongue'])
        self.assertEqual([r['id'] for r in graph['targets']],['jawOpen','tongueOut'])
        self.assertFalse(graph['nodes'][-1]['normalize'])
        self.assertEqual([r['weightParameter'] for r in graph['nodes'][-1]['children']],
                         [o['parameter'] for o in value['outputs']])
        self.assertEqual(len(routes['routes']),2)

    def test_no_collisions_or_expressions(self):
        for raw in ('Jaw','bad/input','eval()',''):
            with self.subTest(raw=raw), self.assertRaises(ValueError):
                pair.convert(data(self.body),{'jawOpen':'Jaw','tongueOut':raw})
        self.body['correctiveTargets']=[dict(mesh='Head',key='jawOpen')]
        with self.assertRaises(ValueError):
            pair.convert(data(self.body))

    def test_review(self):
        source=data(dict(ok=True,kind='rgb-face-review',version=1,person='A',time_unit='s',fps=30,
                         unsupported=['tongueOut'], frames=[
                             dict(state=s,tracked=s=='tracked',weights=dict(jawOpen=.7),frame=i+1,time_s=(i+1)/30)
                             for i,s in enumerate(('tracked','held','missing'))]))
        index=pair.convert(data(self.body))[2]
        test=pair.review(source,'A',index,0,3,False)
        self.assertEqual((test['direct'],test['held'],test['missing']),(1,1,1))
        self.assertEqual(len(test['samples']),1)
        self.assertEqual(test['samples'][0]['values'],[.7,0])
        self.assertEqual(len(pair.review(source,'A',index,0,3,True)['samples']),2)
        for actor,start,end in [('B',0,3),('A',1,3),('A',0,4)]:
            with self.assertRaises(ValueError):
                pair.review(source,actor,index,start,end,True)
