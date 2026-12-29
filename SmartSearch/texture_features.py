"""Local pixel color measurements and optional English OCR.
No network access. The caller downloads and verifies the OCR engine.
"""
import os, sys, ctypes as C, ctypes.util, threading, re, base64
os.environ.setdefault("OMP_THREAD_LIMIT", "1")
import numpy as np
from PIL import Image, ImageOps

def open_image(source):
    if isinstance(source, dict):
        w,h=int(source["width"]),int(source["height"])
        if w<1 or h<1 or w*h>512*512:raise ValueError("Invalid archive image dimensions")
        raw=base64.b64decode(source["bgra"],validate=True)
        if len(raw)!=w*h*4:raise ValueError("Invalid archive pixel data")
        return Image.frombytes("RGBA",(w,h),raw,"raw","BGRA")
    return Image.open(source)

COLORS=("white","grey","black","red","orange","yellow","green","blue","purple","pink","brown","beige")
def colors(path):
    with open_image(path) as im:
        return colors_from_image(im)

def colors_from_image(im):
    if im.width*im.height>100_000_000: return None
    rgba=im.convert("RGBA")
    rgba.thumbnail((64,64),Image.Resampling.BOX)
    a=np.asarray(rgba,dtype=np.float32)
    rgb=a[:,:,:3][a[:,:,3]>=48]/255.
    if not len(rgb): return [0.]*len(COLORS)
    r,g,b=rgb.T
    mx=rgb.max(1);mn=rgb.min(1);delta=mx-mn
    sat=delta/np.maximum(mx,1.e-6)
    lum=.2126*r+.7152*g+.0722*b
    hue=np.zeros_like(mx)
    active=delta>1.e-6
    m=active&(r==mx);hue[m]=((g[m]-b[m])/delta[m])%6
    m=active&(g==mx);hue[m]=(b[m]-r[m])/delta[m]+2
    m=active&(b==mx);hue[m]=(r[m]-g[m])/delta[m]+4
    hue*=60
    white=(lum>=.66)&(sat<=.16)&(delta<=.115)
    grey=(lum>=.23)&(lum<.78)&(sat<=.18)
    black=lum<.23
    chroma=(sat>=.24)&(mx>=.27)
    red=chroma&((hue<18)|(hue>=345))&(lum>=.15)
    orange=chroma&(hue>=18)&(hue<43)&(lum>=.40)
    yellow=chroma&(hue>=43)&(hue<72)&(lum>=.37)
    green=chroma&(hue>=72)&(hue<170)
    blue=chroma&(hue>=170)&(hue<255)
    purple=chroma&(hue>=255)&(hue<310)
    pink=(sat>=.15)&(lum>=.52)&((hue>=310)|(hue<18))
    brown=(hue>=8)&(hue<58)&(sat>=.17)&(lum>=.11)&(lum<.60)
    beige=(hue>=18)&(hue<75)&(sat>=.12)&(sat<.55)&(lum>=.49)
    return [float(np.mean(z)) for z in (white,grey,black,red,orange,yellow,green,blue,purple,pink,brown,beige)]

_local=threading.local()
_library=None
_library_lock=threading.Lock()
def _api(folder):
    global _library
    with _library_lock:
        if _library is not None:return _library
        if os.name=="nt":
            # Use explicit trusted local DLL paths, not the current directory.
            _dir=os.add_dll_directory(folder)
            lep=C.CDLL(os.path.join(folder,"leptonica-1.82.0.dll"))
            lib=C.CDLL(os.path.join(folder,"tesseract50.dll"))
            lib._dll_dir=_dir;lib._leptonica=lep
        else:
            lib=C.CDLL(ctypes.util.find_library("tesseract") or "libtesseract.so.5")
        def fn(name,result,*args):
            f=getattr(lib,name);f.restype=result;f.argtypes=list(args)
        P=C.c_void_p;I=C.c_int;S=C.c_char_p
        fn("TessBaseAPICreate",P)
        fn("TessBaseAPIInit3",I,P,S,S)
        fn("TessBaseAPISetPageSegMode",None,P,I)
        fn("TessBaseAPISetVariable",I,P,S,S)
        fn("TessBaseAPISetImage",None,P,P,I,I,I,I)
        fn("TessBaseAPIRecognize",I,P,P)
        fn("TessBaseAPIGetIterator",P,P)
        fn("TessResultIteratorGetUTF8Text",P,P,I)
        fn("TessResultIteratorConfidence",C.c_float,P,I)
        fn("TessResultIteratorNext",I,P,I)
        fn("TessResultIteratorDelete",None,P)
        fn("TessDeleteText",None,P)
        fn("TessBaseAPIClear",None,P)
        fn("TessBaseAPIDelete",None,P)
        _library=lib
        return lib

def _engine(folder):
    lib=_api(folder)
    if not hasattr(_local,"engine"):
        p=lib.TessBaseAPICreate()
        if lib.TessBaseAPIInit3(p,os.fsencode(folder),b"eng"):
            lib.TessBaseAPIDelete(p);raise RuntimeError("Could not initialize English text recognition.")
        lib.TessBaseAPISetPageSegMode(p,11) # sparse text
        lib.TessBaseAPISetVariable(p,b"debug_file",b"NUL" if os.name=="nt" else b"/dev/null")
        _local.engine=p
    return lib,_local.engine

def text(path,folder):
    lib,engine=_engine(folder)
    with open_image(path) as im:
        if im.width*im.height>100_000_000:return None
        rgba=im.convert("RGBA")
        sample=rgba.copy();sample.thumbnail((128,128))
        arr=np.asarray(sample)
        visible=arr[:,:,:3][arr[:,:,3]>=64]
        if not len(visible):return ""
        foreground=float(np.median(visible@np.asarray([.2126,.7152,.0722])))
        # Choose contrast for white or dark text on a transparent texture.
        bg=Image.new("RGBA",rgba.size,"black" if foreground>145 else "white")
        bg.alpha_composite(rgba)
        gray=bg.convert("L")
        # Small game textures benefit from modest enlargement. Avoid huge OCR inputs.
        scale=min(3.,max(1.,320/max(gray.size)),768/max(gray.size))
        if abs(scale-1)>0.01:gray=gray.resize(tuple(max(1,round(n*scale)) for n in gray.size),Image.Resampling.BICUBIC)
        gray=ImageOps.autocontrast(gray,cutoff=1)
        if np.asarray(gray).mean()<110:gray=ImageOps.invert(gray)
        gray=ImageOps.expand(gray,border=8,fill=255)
        data=np.ascontiguousarray(gray)
    lib.TessBaseAPISetImage(engine,data.ctypes.data,gray.width,gray.height,1,gray.width)
    words=[]
    try:
        if lib.TessBaseAPIRecognize(engine,None)!=0: return None
        it=lib.TessBaseAPIGetIterator(engine)
        if it:
            try:
                while True:
                    ptr=lib.TessResultIteratorGetUTF8Text(it,3) # RIL_WORD
                    if ptr:
                        try:
                            word=C.string_at(ptr).decode("utf-8","replace").strip()
                            conf=float(lib.TessResultIteratorConfidence(it,3))
                            clean="".join(ch for ch in word if ch.isalnum())
                            if len(clean)>=2 and conf>=55:words.append((word,clean,conf))
                        finally:lib.TessDeleteText(ptr)
                    if not lib.TessResultIteratorNext(it,3):break
            finally:lib.TessResultIteratorDelete(it)
    finally:lib.TessBaseAPIClear(engine)
    reliable=[(w,c,k) for w,c,k in words if (len(c)>=3 and k>=78) or (len(c)==2 and k>=88)]
    if not reliable and not (len(words)>=2 and sum(len(c) for _,c,k in words if k>=68)>=5):return ""
    return " ".join(w for w,_,_ in words)[:512]
