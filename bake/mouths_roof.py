"""roof_worse.py BEFORE AFTER OUT: mouths where ground comes to stand over the tube's roof within 10.5 m of the portal (MouthRun counts mouths_*.txt) and did not before, or 0.3 m higher than before, go into OUT too."""
import sys,numpy as np; sys.path[:0]=['/media/pc/SSD2/rally-build/bridges1t/bake']; from bridges_utm import lonlat
R={}
for t in(0,1):
    for l in open(sys.argv[1+t]): v=l.split(); R.setdefault((v[1],round(float(v[2])),round(float(v[3]))),{})[t]=(float(v[9]),float(v[11]),float(v[5]),v[16])
L=[l for l in open(sys.argv[3])]; P=[(*map(float,l.split()[0].split(',')),int(l.split()[1])) for l in L if l[0]!='#']; n=0
for k,v in R.items():
    if len(v)<2: continue
    b,a=v[0],v[1]; w=[max(0,a[i])-max(0,b[i]) for i in(0,1)]
    if max(w)<=0.3 or abs(a[2]-b[2])<0.3: continue
    lo,la=lonlat(k[1],k[2])
    if any(np.hypot((la-p[0])*111e3,(lo-p[1])*111e3*np.cos(np.radians(la)))<p[2]-60 for p in P): continue
    P.append((la,lo,150)); L.append('%.5f,%.5f 150 Roof %s way %s %.1f m of ground over it, before %.1f\n'%(la,lo,a[3],k[0],max(a[:2]),max(b[:2]))); n+=1
open(sys.argv[3],'w').writelines(L); print('ground over the roof: new in the list',n,'in all',len(P))
