"""mouths_side.py OFF ON OUT: roads side by side (centre lines within 9 m, nearly parallel) that were nearly level without the surveyed mouths (under 0.7 m) and differ with them by over 0.7 m
and 0.4 m more than before go into OUT too (Økern 2026-12-28: the slip road 2 m over the main road beside it)."""
import os,sys,numpy as np; sys.path[:0]=[os.path.dirname(os.path.abspath(__file__)),os.getcwd()]
from scipy.spatial import cKDTree; from bridges_utm import lonlat; from rd import pieces
def load(t):
    X=[];H=[];W=[];D=[];T=[]
    for w,r,tu,a in pieces(t):
        if len(a)<2: continue
        x=np.c_[a['x'].astype(float)+5e5,a['y'].astype(float)+7e6]; d=np.gradient(x,axis=0); d/=np.maximum(np.hypot(d[:,0],d[:,1]),1e-6)[:,None]
        X.append(x);H.append(a['h'].astype(float));W.append(np.full(len(a),w,np.int64));D.append(d);T.append(np.full(len(a),tu>0))
    return map(np.concatenate,(X,H,W,D,T))
xa,ha,wa,da,ta=load(sys.argv[1]); xb,hb,wb,db,tb=load(sys.argv[2])
# a sample of ON has its partner in OFF: the same way, the same spot
A={}; ka=np.round(xa*2).astype(np.int64)
for i in range(len(xa)): A[(wa[i],ka[i,0],ka[i,1])]=ha[i]
kb=np.round(xb*2).astype(np.int64); was=np.array([A.get((wb[i],kb[i,0],kb[i,1]),np.nan) for i in range(len(xb))])
mv=np.where(np.abs(hb-was)>0.3)[0]; print('samples',len(xb),'without partner',int(np.isnan(was).sum()),'moved over 0.3 m',len(mv))
t=cKDTree(xb); bad=[]
for i,L in zip(mv,t.query_ball_point(xb[mv],9)):
    for j in L:
        if wb[j]==wb[i] or np.isnan(was[j]) or abs(float(db[i]@db[j]))<0.94 or np.hypot(*(xb[i]-xb[j]))<2: continue
        o=abs(was[i]-was[j]); n=abs(hb[i]-hb[j])
        if o<0.7 and n>0.7 and n>o+0.4: bad.append((n,o,i,j))
bad.sort(reverse=True); P=[]
for n,o,i,j in bad:
    if all(np.hypot(*(xb[i]-xb[k[2]]))>120 for k in P): P.append((n,o,i,j))
print('pairs of samples',len(bad),'places',len(P),'outside tubes',sum(not(tb[p[2]] and tb[p[3]]) for p in P))
with open(sys.argv[3],'a') as f:
    for n,o,i,j in P:
        lo,la=lonlat(*xb[i]); f.write('%.5f,%.5f 150 Side ways %d %d %.1f m, before %.1f\n'%(la,lo,wb[i],wb[j],n,o))
