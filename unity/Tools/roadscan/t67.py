"""t67.py TAG WAY...: a tunnel way's generated floor against the register's tunnel lines (NVDB 67)"""
import sys,gzip,glob,json,os,math,numpy as np
from rd import pieces
from scipy.spatial import cKDTree
W=set(map(int,sys.argv[2:])); A=[(w,a) for w,r,t,a in pieces(sys.argv[1]) if t and w in W]; X=np.concatenate([np.column_stack([a['x']+5e5,a['y']+7e6]) for _,a in A]); lo,hi=X.min(0)-200,X.max(0)+200; Q=[]
for f in glob.glob(os.path.expanduser('~/rally-bake/raw/nvdb/67/*.gz')):
    for o in json.loads(gzip.open(f).read()).get('objekter',[]):
        w=o.get('geometri',{}).get('wkt','')
        if 'Z' not in w[:14]: continue
        P=np.array([tuple(map(float,p.split()[:3])) for p in w[w.index('(')+1:].replace('(','').replace(')','').split(',')])
        if ((P[:,:2]>lo)&(P[:,:2]<hi)).all(1).any():
            for a,b in zip(P,P[1:]):
                n=max(1,int(math.dist(a[:2],b[:2])//5)); Q+=[tuple(a+(b-a)*k/n) for k in range(n)]
Q=np.array(Q); T=cKDTree(Q[:,:2])
for w,a in A:
    i=np.linspace(0,len(a)-1,14).astype(int); D,I=T.query(np.column_stack([a['x'][i]+5e5,a['y'][i]+7e6])); print(w,len(a),'\n  game',[round(float(x)) for x in a['h'][i]],'\n  67  ',[round(float(x)) for x in Q[I,2]],'\n  dist',[round(float(x)) for x in D])
