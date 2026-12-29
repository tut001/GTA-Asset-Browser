"""Private export of existing Normal embeddings and small review images; no network."""
import argparse, csv, hashlib, io, json, os, re, struct, zipfile
from pathlib import Path
from PIL import Image

DIM=768
RECORD=64+4*DIM

def records(path):
    with path.open('rb') as f:
        while True:
            r=f.read(RECORD)
            if not r: return
            if len(r)!=RECORD: raise ValueError('Index is incomplete. Close the browser and retry.')
            h=r[:64].decode('ascii').lower()
            if not re.fullmatch('[0-9a-f]{64}',h): raise ValueError('Invalid Normal vector cache')
            yield h,r[64:]

def export(app, folder, output):
    app,folder,output=map(Path,(app,folder,output)); folder=folder.resolve()
    data=json.loads((app/'Data/library.json').read_text(encoding='utf-8-sig'))
    vectors=dict(records(app/'Data/SmartSearch/SigLIP2-v1/vectors-v1.bin'))
    manifest=[]; seen=set(); skipped=0
    temp=output.with_suffix(output.suffix+'.partial')
    if output.exists() or temp.exists(): raise FileExistsError('Choose a new ZIP filename.')
    try:
        with zipfile.ZipFile(temp,'x',zipfile.ZIP_DEFLATED,compresslevel=5) as z:
            for a in data['Assets']:
                h=(a.get('Hash') or '').lower()
                if h in seen or h not in vectors: continue
                path=Path(a['Path']).resolve()
                if not path.is_relative_to(folder): continue
                try:
                    if hashlib.sha256(path.read_bytes()).hexdigest()!=h: skipped+=1; continue
                    with Image.open(path) as im:
                        if im.width*im.height>100_000_000: skipped+=1; continue
                        im=im.convert('RGBA'); im.thumbnail((128,128),Image.Resampling.LANCZOS)
                        b=io.BytesIO(); im.save(b,'PNG')
                except (OSError,ValueError): skipped+=1; continue
                # Hash identity and path relative to the selected GTA folder only.
                relative=path.relative_to(folder).as_posix()
                z.writestr('thumbs/'+h+'.png',b.getvalue())
                manifest.append({'hash':h,'relative_path':relative,'width':a.get('Width'),'height':a.get('Height'),'lod':bool(a.get('LodSource'))})
                seen.add(h)
                if len(manifest)%250==0: print(f'{len(manifest)} textures exported',flush=True)
            if not manifest: raise ValueError('No indexed Normal textures in the chosen folder. Check the folder and AI index.')
            z.writestr('manifest.json',json.dumps({'schema':1,'encoder':'SigLIP2-v1','dimension':DIM,'count':len(manifest),'skipped_changed_or_unreadable':skipped,'assets':manifest},indent=2))
            with z.open('vectors-v1.bin','w') as f:
                for a in manifest: f.write(a['hash'].encode('ascii')+vectors[a['hash']])
        temp.rename(output)
    except BaseException:
        if temp.exists(): temp.unlink()
        raise
    print(f'Done: {len(manifest)} unique textures; {skipped} changed/unreadable skipped.\n{output}',flush=True)

if __name__=='__main__':
    p=argparse.ArgumentParser(); p.add_argument('app'); p.add_argument('folder'); p.add_argument('output'); a=p.parse_args(); export(a.app,a.folder,a.output)
