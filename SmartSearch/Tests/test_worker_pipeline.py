"""Tests the worker's scheduling and preprocessing without loading ONNX models."""
import base64
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import types
import unittest
from unittest.mock import patch
import numpy as np
from PIL import Image

class DummyTokenizer:
    @staticmethod
    def from_file(path): return DummyTokenizer()
    def token_to_id(self, token): return 0
    def enable_padding(self, **kw): pass
    def enable_truncation(self, **kw): pass

class PipelineTests(unittest.TestCase):
    def setUp(self):
        self.temp=tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root=Path(self.temp.name)
        (root/"preprocessor_config.json").write_text(json.dumps({"resample":3}))
        (root/"tokenizer_config.json").write_text(json.dumps({"pad_token":"<pad>"}))
        path=Path(__file__).resolve().parents[1]/"worker.py"
        spec=importlib.util.spec_from_file_location("worker_under_test",str(path))
        self.worker=importlib.util.module_from_spec(spec)
        with patch.dict(sys.modules,{"onnxruntime":types.ModuleType("onnxruntime"),"tokenizers":types.SimpleNamespace(Tokenizer=DummyTokenizer)}),patch.object(sys,"argv",["worker",str(root),"1"]),patch.object(sys,"stdin",io.StringIO()):
            spec.loader.exec_module(self.worker)
        self.addCleanup(self.worker.image_pool.shutdown)
        self.images=[]
        for i in range(35):
            p=root/f"{i}.png"
            Image.new("RGBA",(17,31),(i*7%256,80,170,255 if i%2 else 80)).save(p)
            self.images.append(str(p))

    def test_preprocessing(self):
        for path in self.images[:3]:
            with Image.open(path) as im:
                expected=np.asarray(im.convert("RGB").resize((224,224),resample=3),dtype=np.float32).transpose(2,0,1)/127.5-1.0
            pixels,colors=self.worker.prepare_image((path,True))
            np.testing.assert_array_equal(pixels,expected)
            self.assertEqual(colors,self.worker.features.colors(path))
            _,cached=self.worker.prepare_image((path,False))
            self.assertIsNone(cached)

    def test_archive_pixels_match_png(self):
        path=self.images[0]
        with Image.open(path) as im:
            w,h=im.size
            native={"width":w,"height":h,"bgra":base64.b64encode(im.tobytes("raw","BGRA")).decode("ascii")}
        expected=self.worker.prepare_image((path,True))
        actual=self.worker.prepare_image((native,True))
        np.testing.assert_array_equal(actual[0],expected[0])
        self.assertEqual(actual[1],expected[1])
        self.assertEqual(self.worker.features.colors(native),self.worker.features.colors(path))
        with self.assertRaises(ValueError):
            self.worker.features.open_image({"width":1,"height":1,"bgra":"YQ=="})

    def test_clip_normalization(self):
        self.worker.clip=True
        self.worker.pre["image_mean"]=[.48145466,.4578275,.40821073]
        self.worker.pre["image_std"]=[.26862954,.26130258,.27577711]
        arr=np.array([[[255,0,128]]],dtype=np.uint8)
        expected=(arr.astype(np.float32).reshape(3)/255-np.array(self.worker.pre["image_mean"],dtype=np.float32))/np.array(self.worker.pre["image_std"],dtype=np.float32)
        np.testing.assert_allclose(self.worker.normalize_pixels(arr)[:,0,0],expected,atol=1e-6)

    def test_model_views_use_actual_rgb_and_no_names(self):
        calls=[]
        def fake_run(kind, rows):
            self.assertEqual(kind,"vision")
            calls.extend(rows)
            self.worker.devices[kind]="test"
            return ["vector"]*len(rows)
        self.worker.run=fake_run
        red=bytes([255,0,0])*(224*224)
        green=bytes([0,255,0])*(224*224)
        result=self.worker.handle({"op":"model_views","rgb":[base64.b64encode(x).decode("ascii") for x in [red,green]]})
        self.assertEqual(result["vectors"],["vector","vector"])
        np.testing.assert_array_equal(calls[0][:,0,0],[1,-1,-1])
        np.testing.assert_array_equal(calls[1][:,0,0],[-1,1,-1])
        with self.assertRaises(ValueError):
            self.worker.handle({"op":"model_views","rgb":["aGVsbG8="]})

    def test_pipeline_preserves_order_and_bounds(self):
        worker=self.worker
        calls=[]
        def fake_run(kind, rows):
            self.assertEqual(kind,"vision")
            calls.append(len(rows))
            worker.devices[kind]="test"
            return [base64.b64encode(np.asarray([float(r[0,0,0])],dtype="<f4").tobytes()).decode("ascii") for r in rows]
        worker.run=fake_run
        paths=self.images[:17]+["missing.png"]+self.images[17:]
        flags=[i%2==0 for i in range(len(paths))]
        report=worker.handle({"op":"images","paths":paths,"want_colors":flags})
        self.assertEqual(calls,[16,15,4])
        self.assertEqual(len(report["vectors"]),len(paths))
        for i,path in enumerate(paths):
            if path=="missing.png":
                self.assertIsNone(report["vectors"][i])
                self.assertIsNone(report["colors"][i])
                continue
            with Image.open(path) as im:
                expected=worker.image_from_open(im)[0,0,0]
            actual=np.frombuffer(base64.b64decode(report["vectors"][i]),dtype="<f4")[0]
            self.assertEqual(actual,expected)
            self.assertEqual(report["colors"][i],worker.features.colors(path) if flags[i] else None)

if __name__=="__main__":
    unittest.main()
