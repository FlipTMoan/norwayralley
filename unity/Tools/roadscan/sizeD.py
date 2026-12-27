"""sizeD.py: what the surveyed heights of tunnels and bridges cost as data: per way (s, z) points, simplified to 0.25 m, varints, gzip/brotli."""
import numpy as np,struct,zlib,sys
from scipy.spatial import cKDTree
from rd import pieces
R=np.load('reg.npy'); T=cKDTree(R[:,:2])
def dp(s,z,tol):
    keep={0,len(s)-1}; st=[(0,len(s)-1)]
    while st:
        a,b=st.pop()
        if b-a<2: continue
        l=z[a]+(z[b]-z[a])*(s[a+1:b]-s[a])/max(1e-6,s[b]-s[a]); d=np.abs(z[a+1:b]-l); k=int(np.argmax(d))
        if d[k]>tol: k+=a+1; keep.add(k); st+=[(a,k),(k,b)]
    return sorted(keep)
def vi(n): 
    o=bytearray()
    while n>127: o.append(n&127|128); n>>=7
    o.append(n); return bytes(o)
zz=lambda n:(n<<1)^(n>>31) if n>=0 else ((-n)<<1)-1
W={}
for way,rank,tun,a in pieces('live'):
    if tun: W.setdefault(('tunnel',way),[]).append(a)
    else:
        f=(a['f']&1)>0
        if f.any(): W.setdefault(('bridge',way),[]).append(a[f])
for kind in ('tunnel','bridge'):
    for reach in (4,8,15):
        S={}; km=ok=0; pts=0
        for (k,way),L in W.items():
            if k!=kind: continue
            a=max(L,key=len); p=np.column_stack([a['x'],a['y']]).astype(float)
            if len(p)<2: continue
            s=np.concatenate([[0],np.cumsum(np.hypot(*np.diff(p,axis=0).T))]); km+=s[-1]/1000
            D,I=T.query(p,k=1,distance_upper_bound=reach); h=np.isfinite(D)
            if h.mean()<.6: continue
            ok+=s[-1]/1000; z=np.interp(s,s[h],R[I[h],2]); q=dp(s,z,.25); pts+=len(q); S[way]=[(int(round(s[i]/2)),int(round(z[i]*10))) for i in q]
        b=bytearray(); last=0
        for w in sorted(S):
            b+=vi(w-last); last=w; v=S[w]; b+=vi(len(v)); ps=pz=0
            for x,y in v: b+=vi(max(0,x-ps)); b+=vi(zz(y-pz)); ps,pz=x,y
        print(kind,'reach',reach,'m: ways',len(S),'km %.0f of %.0f'%(ok,km),'points',pts,'raw %.0f KB'%(len(b)/1024),'deflated %.0f KB'%(len(zlib.compress(bytes(b),9))/1024))
