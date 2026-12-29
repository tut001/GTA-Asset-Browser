"""Fit developer-only contrast heads over frozen Normal SigLIP2 embeddings.
No external network, no image pixels required. Candidate outputs are not loaded by the app.
Labels CSV: hash,tag,label,group,split (label=0/1; split=train/validation/holdout).
Only explicitly reviewed positives/negatives count. Group related TXDs, LODs and near duplicates.
"""
import argparse,csv,json,zipfile
from collections import defaultdict
from pathlib import Path
import numpy as np
DIM=768; RECORD=64+4*DIM

def load_vectors(z):
    m=json.loads(z.read('manifest.json'))
    if (m['encoder'],m['dimension'])!=('SigLIP2-v1',DIM): raise ValueError('Wrong encoder')
    raw=z.read('vectors-v1.bin'); out={}
    if len(raw)%RECORD: raise ValueError('Truncated vector cache')
    for i in range(0,len(raw),RECORD):
        h=raw[i:i+64].decode('ascii'); v=np.frombuffer(raw[i+64:i+RECORD],dtype='<f4').astype(np.float64)
        n=np.linalg.norm(v)
        if not np.isfinite(n) or n<1e-8: raise ValueError('Invalid embedding')
        if h in out: raise ValueError('Duplicate embedding')
        out[h]=v/n
    if set(out)!={a['hash'] for a in m['assets']}: raise ValueError('Manifest mismatch')
    return out

def metrics(scores,y,t):
    order=np.argsort(-scores,kind='stable'); ysort=y[order]; scores_sorted=scores[order]
    # AP using tied score blocks, so ordering of identical scores cannot affect metric.
    boundaries=np.r_[np.flatnonzero(np.diff(scores_sorted)!=0),len(y)-1]
    tp=np.cumsum(ysort)[boundaries]; recall=tp/y.sum(); precision=tp/(boundaries+1)
    pred=scores>=t; hits=int((pred & (y==1)).sum()); fp=int((pred & (y==0)).sum())
    return {'ap':float(np.sum(np.diff(np.r_[0,recall])*precision)), 'precision':hits/max(1,hits+fp),'recall':hits/int(y.sum()),'tp':hits,'fp':fp,'positives':int(y.sum()),'negatives':int((y==0).sum())}

def train(vectors, rows):
    by_tag=defaultdict(list); group_split={}; hash_group={}; votes=set()
    for r in rows:
        h,tag,g,s=r['hash'],r['tag'].strip().lower(),r['group'].strip(),r['split'].strip(); y=int(r['label'])
        if not tag or not g or s not in ('train','validation','holdout') or y not in (0,1): raise ValueError('Invalid label row')
        if h not in vectors: raise ValueError('Missing vector: '+h)
        if g in group_split and group_split[g]!=s: raise ValueError('Group leakage: '+g)
        if h in hash_group and hash_group[h]!=(g,s): raise ValueError('Duplicate hash leakage: '+h)
        if (h,tag) in votes: raise ValueError('Duplicate label: '+h+' '+tag)
        group_split[g]=s;hash_group[h]=(g,s);votes.add((h,tag));by_tag[tag].append((h,y,g,s))
    results={}; heads={}
    for tag,items in by_tag.items():
        parts={s:[r for r in items if r[3]==s] for s in ('train','validation','holdout')}
        # Conservative minimum: each split contains distinct families on both sides.
        if any(len({r[2] for r in part if r[1]==y})<5 for part in parts.values() for y in (0,1)):
            results[tag]={'status':'insufficient: at least five distinct groups per class per split'}; continue
        x,y=lambda s: np.stack([vectors[r[0]] for r in parts[s]]),lambda s: np.array([r[1] for r in parts[s]])
        tr=x('train'); yt=y('train')
        # Group-balanced centroids prevent a large family from dominating.
        def center(label):
            groups=defaultdict(list)
            for i,r in enumerate(parts['train']):
                if r[1]==label: groups[r[2]].append(tr[i])
            a=np.mean([np.mean(v,axis=0) for v in groups.values()],axis=0);return a/max(np.linalg.norm(a),1e-10)
        w=center(1)-center(0); vs=x('validation')@w; vy=y('validation')
        eligible=[]
        for threshold in np.unique(vs):
            m=metrics(vs,vy,threshold)
            if m['precision']>=.90 and m['recall']>=.50: eligible.append((m['recall'],m['precision'],float(threshold),m))
        if not eligible: results[tag]={'status':'validation precision/recall target not met'};continue
        _,_,threshold,vm=max(eligible,key=lambda a:a[:3]); hm=metrics(x('holdout')@w,y('holdout'),threshold)
        heads[tag]={'weights':w.tolist(),'threshold':threshold}
        results[tag]={'status':'candidate only; compare independently against full current search before integration','validation':vm,'holdout':hm}
    return {'encoder':'SigLIP2-v1','candidate_only':True,'heads':heads,'metrics':results}

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('private_zip');p.add_argument('labels_csv');p.add_argument('output_json');a=p.parse_args()
    with zipfile.ZipFile(a.private_zip) as z: vectors=load_vectors(z)
    with open(a.labels_csv,encoding='utf-8-sig',newline='') as f: result=train(vectors,csv.DictReader(f))
    with open(a.output_json,'x',encoding='utf-8') as f: json.dump(result,f,indent=2)
    print(json.dumps(result['metrics'],indent=2))
