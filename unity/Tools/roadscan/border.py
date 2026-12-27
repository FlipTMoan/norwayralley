"""border.py TAG: a way cut at a region's border has one height in both regions; steps over 0.1 m -> out/TAG/border.txt"""
import sys,glob,collections
t=sys.argv[1]; C=collections.defaultdict(list); RK='Main County Local Private Ramp'.split()
for f in glob.glob('out/%s/[0-9].cuts'%t):
    for l in open(f): v=l.split(); C[int(v[0]),round(float(v[1]))].append((float(v[2]),int(v[3]),v[4],v[5]))
n=pairs=0
with open('out/%s/border.txt'%t,'w') as o:
    for (w,s),l in C.items():
        m=l+[x for d in (-1,1) for x in C.get((w,s+d),[])]
        if len(l)<2 and len(m)<2: continue
        pairs+=1; hs=[x[0] for x in l]
        if len(l)>1 and max(hs)-min(hs)>.1: n+=1; o.write('Border %s Joint %d 0 %s %s %.2f 0.1 0 nan\n'%(RK[l[0][1]],w,l[0][2],l[0][3],max(hs)-min(hs)))
print(t,'cuts',len(C),'pairs',pairs,'steps over 0.1 m',n)
