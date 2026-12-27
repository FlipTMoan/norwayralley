"""sub.py NEW OLD LIST: the fault table of the regions of a list only (faults by where they lie)"""
import sys,collections,glob
new,old,lst=sys.argv[1:4]; R={tuple(map(int,l.split())) for l in open(lst)}; RK='Main County Local Private Ramp'.split(); LW='Slope Break Twin OnePlane Clearance Under3m'.split()
def C(t):
    c=collections.Counter()
    for f in glob.glob('out/%s/[0-9].txt'%t):
        for l in open(f):
            v=l.split()
            if v[0] in LW and (int(float(v[5])//6144),int(float(v[6])//6144)) in R:
                c[v[0],v[1]]+=1
                if v[0]=='Clearance' and float(v[7])<3: c['Under3m',v[1]]+=1
    return c
a,b=C(old),C(new); print('%d regions, %s -> %s'%(len(R),old,new)); print('| law | '+' | '.join(RK)+' | all |')
for w in LW: print('| '+w+' | '+' | '.join('%d -> %d'%(a[w,r],b[w,r]) for r in RK)+' | %d -> %d |'%(sum(a[w,r] for r in RK),sum(b[w,r] for r in RK)))
