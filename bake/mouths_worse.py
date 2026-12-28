"""mouths_worse.py BEFORE AFTER OUT: every place where the roads break a law more than before (scan out/BEFORE, out/AFTER) is added to OUT (lat,lon  what): its mouths keep the terrain's height. No choice by hand."""
import glob,sys,os,numpy as np; from scipy.spatial import cKDTree; sys.path[:0]=['/media/pc/SSD2/rally-build/bridges1t/bake']; from bridges_utm import lonlat
o,n,out=sys.argv[1:4]; R=lambda t:[v for f in glob.glob('out/%s/[0-9].txt'%t) for v in (l.split() for l in open(f)) if v and v[0] in('Slope','Break','Twin','Clearance','Under3m')]
A,B=R(o),R(n); print('faults',len(A),'->',len(B)); add=[]
for k in('Slope','Break','Twin','Clearance','Under3m'):
    a=[v for v in A if v[0]==k]; b=[v for v in B if v[0]==k]; P=lambda L:np.array([(float(v[5]),float(v[6])) for v in L]).reshape(-1,2)
    if not b: continue
    t=cKDTree(P(a)) if a else None
    for v,p in zip(b,P(b)):
        val,lim=float(v[7]),float(v[8]); near=t.query_ball_point(p,60) if t else []; was=(min if k in('Clearance','Under3m') else max)([float(a[i][7]) for i in near],default=lim)   # the worst within 60 m before, else the limit
        worse=val<was-0.3 if k in('Clearance','Under3m') else val>was+(0.015 if k=='Twin' else 0.1*lim)
        if worse or k in('Clearance','Under3m') and not near: add.append((p,'%s %s way %s %.3f, before %.3f'%(k,v[1],v[3],val,was)))
L=[]
if os.path.exists(out):
    for l in open(out):
        if l[0]!='#': v=l.split(None,2); L.append([*map(float,v[0].split(',')),int(v[1]),v[2]] if v[1].isdigit() else [*map(float,v[0].split(',')),150,l.split(None,1)[1]])
H='# Made by mouths_worse.py, not by hand: tunnel mouths within so many metres of these places keep the terrain\'s height. With the surveyed one a road there broke a law of slope, sudden change, twin carriageways or clearance more than before.\n'
new=wider=0
for p,w in add:
    lo,la=lonlat(*p); D=lambda e:np.hypot((la-e[0])*111e3,(lo-e[1])*111e3*np.cos(np.radians(la))); near=[e for e in L if D(e)<e[2]+60 and not e[3].startswith('+')]
    if not near: L.append([la,lo,150,'+'+w+'\n']); new+=1
    else:
        e=min(near,key=D)
        if e[2]<600: e[2]=min(600,e[2]*2); e[3]='+'+e[3]; wider+=1
open(out,'w').write(H+''.join('%.5f,%.5f %d %s'%(e[0],e[1],e[2],e[3].lstrip('+')) for e in L)); print('worse',len(add),'new in the list',new,'wider',wider,'in all',len(L))
