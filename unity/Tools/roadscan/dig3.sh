# dig.sh TAG: digging without the exception list, heights off, on the 409 regions with low places
cd /media/pc/SSD2/rally-build/bridges1-runs/scan; t=$1
PATCH=$PWD/on2.py ./build.sh $t ../../bridges1/unity/Assets/_Rally 2>&1 | grep "error\|assert"
ls bin/$t/RallyRuntime.dll || exit 1
./run.sh $t $PWD/clr.txt 4; tail -qn2 out/$t/*.log | grep min; grep -h RAILS out/$t/*.txt | grep -o "blocked.*"
python3 sub.py $t live clr.txt; python3 sub.py $t r1 clr.txt; python3 lost.py $t | cut -c1-170; python3 newbreaks.py $t r1 clr.txt
sed "s/'k15'/'$t'/g; s/load('r16')/load('$t')/" k15cmp.py | sed -n '/^ids=set/,/^print(.per bridge/p' > /dev/null
python3 - $t <<'P'
import sys,json,math,os,numpy as np; from scipy.spatial import cKDTree
G=json.load(open('k16.json')); K=np.array([p for L in G.values() for a,b in zip(L,L[1:]) for p in np.linspace(a,b,max(2,int(math.dist(a,b)//5)+1))]); T=cKDTree(K); t=sys.argv[1]
def F(t): return [v for k in range(4) if os.path.exists('out/%s/%d.txt'%(t,k)) for v in (l.split() for l in open('out/%s/%d.txt'%(t,k))) if v[0] in('Slope','Break','Twin','OnePlane') and T.query([float(v[5]),float(v[6])])[0]<150]
X=[F(q) for q in('live','r1','k15',t)]; print('within 150 m of the 15 bridges: live | 9ef75bdc | stopgap | now')
for w in('Slope','Break','Twin','OnePlane'): n=[[abs(float(v[7])) for v in x if v[0]==w] for x in X]; print('  %-9s'%w,[len(v) for v in n],'worst',['%.2f'%max(v or [0]) for v in n])
V=[v for v in F(t) if v[3] in('75361241','75361243')]; print('Vesterveien, faults on the trunk road now:',[(v[0],v[7]) for v in V],'live:',[(v[0],v[7]) for v in X[0] if v[3] in('75361241','75361243')])
P
