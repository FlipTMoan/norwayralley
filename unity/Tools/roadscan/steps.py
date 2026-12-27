import sys,math,collections,glob; sys.path[:0]=['..','/media/pc/SSD2/rally-build/bridges1t/bake']; from bridges_utm import lonlat; from utm import utm33
S=[]; G=[]; km=0
for f in glob.glob('out/%s/[0-9].txt'%sys.argv[1]):
    for l in open(f):
        v=l.split()
        if v[0]=='Step': S.append(v)
        elif v[0]=='Ramp': G.append(v)
        elif v[0]=='KM': km+=float(v[1])
        else: print(l[:150].strip()) if '-v' in sys.argv else 0
print(sys.argv[1],'steps over 5 cm:',len(S),'on %.0f km'%km,'= %.1f per 100 km'%(100*len(S)/max(1,km)),'| over 10 cm',sum(abs(float(v[7]))>.1 for v in S),'over 20 cm',sum(abs(float(v[7]))>.2 for v in S))
print(' by class',collections.Counter(v[1] for v in S).most_common()); print(' by surfaces',collections.Counter(v[8] for v in S).most_common(10))
print(' steep ramps (over 20 % against the road, 25 cm):',len(G),collections.Counter(v[1] for v in G).most_common(),collections.Counter(v[8] for v in G).most_common(4))
for a in sys.argv[2:]:
    if ',' in a:
        la,lo=map(float,a.split(',')); q=utm33(lo,la)[:2]
        for v in sorted(S,key=lambda v:math.dist(q,(float(v[5]),float(v[6]))))[:9]: print('  %4.0f m'%math.dist(q,(float(v[5]),float(v[6]))),'%.5f,%.5f'%lonlat(float(v[5]),float(v[6]))[::-1],v[1:5],v[7:])
