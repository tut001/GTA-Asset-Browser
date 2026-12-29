"""Local-only SigLIP / CLIP inference worker. No network operations."""
import os, sys, json, base64, time, importlib.util
from concurrent.futures import ThreadPoolExecutor
os.environ["OMP_THREAD_LIMIT"]="1"
os.environ["HF_HUB_OFFLINE"] = "1"
os.environ["TRANSFORMERS_OFFLINE"] = "1"
import numpy as np
from PIL import Image
from tokenizers import Tokenizer
import onnxruntime as ort

root, gpu = sys.argv[1:3]
clip = os.path.basename(root).startswith("CLIP-")
max_tokens=77 if clip else 64
embedding_size=512 if clip else 768
spec=importlib.util.spec_from_file_location("texture_features",os.path.join(os.path.dirname(__file__),"texture_features.py"))
features=importlib.util.module_from_spec(spec);spec.loader.exec_module(features)
ocr_root=os.path.join(os.path.dirname(root),"OCR-v1")
with open(os.path.join(root, "preprocessor_config.json"), encoding="utf-8") as f:
    pre = json.load(f)
with open(os.path.join(root, "tokenizer_config.json"), encoding="utf-8") as f:
    tc = json.load(f)
tok = Tokenizer.from_file(os.path.join(root, "tokenizer.json"))
pad = tc["pad_token"]
if isinstance(pad,dict): pad=pad["content"]
tok.enable_padding(length=max_tokens, pad_id=tok.token_to_id(pad), pad_token=pad)
tok.enable_truncation(max_length=max_tokens)
VISION_BATCH = 16
image_pool = ThreadPoolExecutor(max_workers=min(4,os.cpu_count() or 2))
sessions = {}
devices = {}
def session(kind, force_cpu=False, dynamic=False):
    if kind in sessions and not force_cpu and not dynamic:
        return sessions[kind]
    opts = ort.SessionOptions()
    opts.intra_op_num_threads = max(1,min(4,(os.cpu_count() or 2)//2))
    opts.inter_op_num_threads = 1
    opts.log_severity_level = 3
    opts.enable_mem_pattern = False
    opts.execution_mode = ort.ExecutionMode.ORT_SEQUENTIAL
    providers = ["CPUExecutionProvider"]
    if not force_cpu and gpu == "1" and "DmlExecutionProvider" in ort.get_available_providers():
        providers.insert(0,"DmlExecutionProvider")
        if kind=="vision" and not dynamic:
            opts.add_free_dimension_override_by_name("batch_size", VISION_BATCH)
    path = os.path.join(root, kind+"_model.onnx")
    try:
        s = ort.InferenceSession(path, sess_options=opts, providers=providers)
    except Exception:
        if len(providers)==1: raise
        if kind=="vision" and not dynamic:
            return session(kind, dynamic=True)
        return session(kind, force_cpu=True)
    sessions[kind] = s
    devices[kind] = "GPU (DirectML)" if "DmlExecutionProvider" in s.get_providers() else "CPU"
    return s
def normalize_pixels(arr):
    pixels=np.asarray(arr,dtype=np.float32).transpose(2,0,1)
    if clip:
        return (pixels/255.0-np.asarray(pre["image_mean"],dtype=np.float32)[:,None,None])/np.asarray(pre["image_std"],dtype=np.float32)[:,None,None]
    return pixels/127.5-1.0

def image_from_open(im):
    if im.width*im.height > 100_000_000: raise ValueError("Image too large")
    rgb = im.convert("RGB").resize((224,224),resample=pre["resample"])
    return normalize_pixels(rgb)

def prepare_image(item):
    path,want_color=item
    try:
        with features.open_image(path) as im:
            pixels=image_from_open(im)
            try: color=features.colors_from_image(im) if want_color else None
            except Exception: color=None
            return pixels,color
    except Exception:
        return None,None

def run(kind, rows):
    s=session(kind)
    def infer(s, rows):
        values=np.stack(rows)
        inp=s.get_inputs()[0]
        if isinstance(inp.shape[0],int):
            n=inp.shape[0]
            if n>0 and len(rows)>n:
                return np.concatenate([infer(s,rows[i:i+n]) for i in range(0,len(rows),n)],axis=0)
            if n>0 and len(rows)<n:
                values=np.concatenate((values,np.repeat(values[-1:],n-len(rows),axis=0)),axis=0)
        feed={inp.name:values}
        for extra in s.get_inputs()[1:]:
            if extra.name=="attention_mask":
                mask=(values!=tok.token_to_id(pad)).astype(np.int64)
                if clip:
                    # CLIP may use the end-of-text token for padding as well.
                    eos=tok.token_to_id(tc.get("eos_token","<|endoftext|>") if isinstance(tc.get("eos_token"),str) else tc.get("eos_token",{}).get("content","<|endoftext|>"))
                    for i,row in enumerate(values):
                        end=np.flatnonzero(row==eos)
                        if len(end): mask[i,:end[0]+1]=1;mask[i,end[0]+1:]=0
                feed[extra.name]=mask
            elif extra.name=="position_ids":feed[extra.name]=np.broadcast_to(np.arange(values.shape[1],dtype=np.int64),values.shape).copy()
            else: raise ValueError("Unexpected ONNX input: "+extra.name)
        outputs=s.run(None,feed)
        for out,val in zip(s.get_outputs(),outputs):
            if out.name in ("image_embeds","text_embeds","pooler_output") and val.ndim==2: return val[:len(rows)]
        candidates=[v for v in outputs if v.ndim==2 and v.shape[-1]==embedding_size]
        if len(candidates)!=1: raise ValueError("Unexpected model embedding outputs")
        return candidates[0][:len(rows)]
    try:
        result=infer(s,rows)
    except Exception:
        if devices[kind]=="CPU": raise
        # First retry without the fixed-batch optimization, then smaller GPU
        # batches before switching providers. Never invalidate cached vectors.
        sessions.pop(kind,None)
        try:
            s=session(kind,dynamic=True)
            def smaller(part):
                try: return infer(s,part)
                except Exception:
                    if len(part)<2: raise
                    mid=len(part)//2
                    return np.concatenate((smaller(part[:mid]),smaller(part[mid:])),axis=0)
            result=smaller(rows)
        except Exception:
            sessions.pop(kind,None)
            result=infer(session(kind,True),rows)
    result=result.astype("<f4")
    result/=np.maximum(np.linalg.norm(result,axis=1,keepdims=True),1e-12)
    if result.shape!=(len(rows),embedding_size) or not np.isfinite(result).all(): raise ValueError("Invalid embedding")
    # Keep the existing 768-float cache format; zero-padding a 512-D
    # unit vector preserves cosine similarity. Engines use separate directories.
    if embedding_size<768:result=np.pad(result,((0,0),(0,768-embedding_size)))
    return [base64.b64encode(r.tobytes()).decode("ascii") for r in result]
def handle(msg):
    kind=msg["op"]
    if kind in ("text","texts"):
        texts=[msg["text"]] if kind=="text" else msg["texts"]
        rows=[np.asarray(tok.encode(" ".join(text.lower().split())).ids,dtype=np.int64) for text in texts]
        return {"vectors":run("text",rows),"device":devices["text"]}
    if kind in ("colors","ocr"):
        if kind=="ocr":features._api(ocr_root) # fail visibly if engine cannot load
        def analyze(path):
            try:
                return features.colors(path) if kind=="colors" else features.text(path,ocr_root)
            except (OSError,ValueError,Image.DecompressionBombError):return None
        values=[analyze(p) for p in msg["paths"]] if kind=="ocr" else list(image_pool.map(analyze,msg["paths"]))
        return {"colors":values} if kind=="colors" else {"recognized":values}
    if kind=="model_views":
        # Views are rendered by the local DFF renderer. No filenames or tags
        # are passed to the vision encoder.
        size=224
        frames=msg["rgb"]
        if not 1<=len(frames)<=16: raise ValueError("Invalid model view batch")
        rows=[]
        for frame in frames:
            pixels=base64.b64decode(frame,validate=True)
            if len(pixels)!=size*size*3: raise ValueError("Invalid rendered view")
            rows.append(normalize_pixels(np.frombuffer(pixels,dtype=np.uint8).reshape(size,size,3)))
        size_batch=VISION_BATCH if gpu=="1" else 8
        vectors=[]
        for i in range(0,len(rows),size_batch): vectors.extend(run("vision",rows[i:i+size_batch]))
        return {"vectors":vectors,"device":devices["vision"]}
    if kind=="images":
        paths=msg["paths"]
        flags=msg.get("want_colors",[False]*len(paths))
        if len(flags)!=len(paths): raise ValueError("Invalid color flags")
        result=[None]*len(paths)
        colors=[None]*len(paths)
        # Keep one small batch being decoded while the current batch runs.
        # The GPU allocation remains bounded to VISION_BATCH.
        size=VISION_BATCH if gpu=="1" else 8
        def submit(offset):
            return [image_pool.submit(prepare_image,item) for item in zip(paths[offset:offset+size],flags[offset:offset+size])]
        future=submit(0) if paths else []
        wait_ms=0.;infer_ms=0.
        for offset in range(0,len(paths),size):
            start=time.perf_counter()
            prepared=[f.result() for f in future]
            wait_ms+=(time.perf_counter()-start)*1000
            next_offset=offset+size
            future=submit(next_offset) if next_offset<len(paths) else []
            rows=[];good=[]
            for i,(pixels,color) in enumerate(prepared,offset):
                colors[i]=color
                if pixels is not None:rows.append(pixels);good.append(i)
            if rows:
                start=time.perf_counter()
                vectors=run("vision",rows)
                infer_ms+=(time.perf_counter()-start)*1000
                for i,v in zip(good,vectors):result[i]=v
        return {"vectors":result,"colors":colors,"device":devices.get("vision",""),"decode_ms":wait_ms,"inference_ms":infer_ms}
    raise ValueError("Unknown operation")
for line in sys.stdin:
    try: print(json.dumps(handle(json.loads(line))),flush=True)
    except Exception as e:
        print(json.dumps({"error":str(e)}),flush=True)
