"""law7.py TAG: the generated heights of main, county and slip roads against the register's: over 1 m on bridges and in tunnels, over 2 m elsewhere (runs of 20 m and more) -> out/TAG/height.txt"""
import sys,numpy as np
from scipy.spatial import cKDTree
from rd import pieces
tag=sys.argv[1]; W=[];RK='Main County Local Private Ramp'.split(); N=[];A=[]
for way,rank,tun,a in pieces(tag): W.append((way,rank,tun)); N.append(len(a)); A.append(a)
A=np.concatenate(A); N=np.array(N); st=np.concatenate([[0],np.cumsum(N)]); pid=np.repeat(np.arange(len(N)),N); W=np.array(W)
R=np.load('reg.npy'); T=cKDTree(R[:,:2]); xy=np.column_stack([A['x'],A['y']]); v=np.full(len(A),np.nan,'f4')
for i in range(0,len(A),500000):
    D,I=T.query(xy[i:i+500000],k=5,distance_upper_bound=4,workers=1); ok=np.isfinite(D); z=R[np.minimum(I,len(R)-1),2]; dz=np.where(ok,A['h'][i:i+500000,None]-z,np.inf); j=np.argmin(np.abs(dz),1); w=dz[np.arange(len(dz)),j]; w[~ok.any(1)]=np.nan; v[i:i+500000]=w
seg=np.append(np.hypot(np.diff(xy[:,0]),np.diff(xy[:,1])),0); seg[st[1:]-1]=0; tun=W[pid,2]>0; rk=W[pid,1]; br=((A['f']&1)>0)&~tun; has=~np.isnan(v)&((A['f']&2)==0); av=np.abs(v)
pl=np.where(tun,2,np.where(br,1,0)); lim=np.where(pl==0,2,1); bad=has&(av>lim)
print(tag); 
for r in (0,1,4):
    for p,n in enumerate(('Plain','Bridge','Tunnel')):
        q=has&(rk==r)&(pl==p); t=seg[q].sum()/1000; al=seg[(rk==r)&(pl==p)].sum()/1000
        if t>0: print('%-7s %-7s %7.0f km, %6.0f with a register height; over the law (%d m) %.1f %%, over 3 m %.1f %%, over 5 m %.2f %%; median %.2f m, 95 %% under %.1f m'%(RK[r],n,al,t,1 if p else 2,100*seg[q&bad].sum()/1000/t,100*seg[q&(av>3)].sum()/1000/t,100*seg[q&(av>5)].sum()/1000/t,np.median(av[q]),np.percentile(av[q],95)))
# runs over the law
key=bad; e=np.flatnonzero(np.diff(np.concatenate([[0],key.astype('i1'),[0]]))); out=open('out/%s/height.txt'%tag,'w'); n=0
for a,b in zip(e[::2],e[1::2]):
    if pid[a]!=pid[b-1]:   # over the end of a piece: cut there
        cut=[a]+list(st[np.searchsorted(st,a,'right'):np.searchsorted(st,b,'left')])+[b]
    else: cut=[a,b]
    for i,j in zip(cut,cut[1:]):
        L=seg[i:j].sum()
        if L<20: continue
        w=i+int(np.argmax(av[i:j])); p=W[pid[w]]; n+=1; out.write('Height %s %s %d 0 %.1f %.1f %.2f %d %.0f nan\n'%(RK[p[1]],('Plain','Bridge','Tunnel')[pl[w]],p[0],xy[w,0]+500000,xy[w,1]+7000000,v[w],lim[w],L))
print('stretches of 20 m and more over the law',n)
