"""private.py: too steep private roads (out/live) against the 1 m national model at 2 m (raw/dtm2, near the main roads): is the road that steep, or only the coarse ground?"""
import glob,gzip,math,os,re,sqlite3,struct,sys,random,collections,statistics as S
sys.path[:0]=['/media/pc/SSD2/rally-build/bridges1t/bake','..']; import numpy as np; from utm import utm33; from bake_fine import read_nc
import rasterio; ds=rasterio.open(os.path.expanduser('~/rally-bake/work/dem/dtm10.vrt')); T={}
for f in glob.glob(os.path.expanduser('~/rally-bake/raw/dtm2/*.nc.gz')):
    i,j,w,h=map(int,re.match(r'(-?\d+)_(-?\d+)_(\d+)x(\d+)',os.path.basename(f)).groups())
    for a in range(w):
        for b in range(h): T[i+a,j+b]=(f,i,j,w,h)
F=[l.split() for k in range(4) for l in open('out/live/%d.txt'%k) if l.startswith('Slope ')]
rk=sys.argv[1] if len(sys.argv)>1 else 'Private'; F=[f for f in F if f[1]==rk and f[2] in('Plain','Joint') and (math.floor(float(f[5])/256),math.floor(float(f[6])/256)) in T]; print(rk,'with 2 m ground',len(F)); random.seed(1); random.shuffle(F); F=F[:1500]
want=collections.defaultdict(list)
for f in F: want[f[3]].append(f)
db=sqlite3.connect('file:'+os.path.expanduser('~/rally-bake/work/osm/norway.gpkg')+'?mode=ro',uri=True); geo={}; ids=list(want)
for k in range(0,len(ids),400):
    for i,g in db.execute('select osm_id,geom from lines where osm_id in (%s)'%','.join('?'*len(ids[k:k+400])),ids[k:k+400]):
        e=[0,32,48,48,64][(g[3]>>1)&7]; w=g[8+e:]; m=struct.unpack('<I',w[5:9])[0]; geo[str(i)]=[utm33(*struct.unpack('<dd',w[9+16*q:25+16*q]))[:2] for q in range(m)]
cache={}
def fine(x,y):
    t=T.get((math.floor(x/256),math.floor(y/256)))
    if not t: return float('nan')
    f,i,j,w,h=t
    if f not in cache:
        if len(cache)>300: cache.clear()
        cache[f]=np.asarray(read_nc(gzip.open(f).read(),w*128+1,h*128+1),float)
    a=cache[f]; u=(x-i*256)/2; v=(y-j*256)/2; p,q=min(int(u),a.shape[1]-2),min(int(v),a.shape[0]-2); du,dv=u-p,v-q
    return (a[q,p]*(1-du)+a[q,p+1]*du)*(1-dv)+(a[q+1,p]*(1-du)+a[q+1,p+1]*du)*dv
R=[]; chk=[]
for w,fs in want.items():
    if w not in geo: continue
    P=geo[w]; st=[0]
    for a,b in zip(P,P[1:]): st.append(st[-1]+math.dist(a,b))
    def at(s):
        s=min(max(s,0),st[-1]); k=max(0,min(len(P)-2,next((n for n,x in enumerate(st) if x>=s),len(P)-1)-1)); t=(s-st[k])/max(1e-9,st[k+1]-st[k]); return P[k][0]+(P[k+1][0]-P[k][0])*t,P[k][1]+(P[k+1][1]-P[k][1])*t
    for f in fs:
        q=(float(f[5]),float(f[6])); s=min(np.arange(0,st[-1]+1,2),key=lambda s:math.dist(at(s),q)); a,b=max(0,s-10),min(st[-1],s+10)
        if b-a<15: continue
        A,B=at(a),at(b); g=abs(fine(*A)-fine(*B))/(b-a); c=[float(v[0]) for v in ds.sample([A,B])]; chk.append(fine(*A)-c[0])
        if g==g: R.append((float(f[7]),g,abs(c[0]-c[1])/(b-a),float(f[10])))
print('measured',len(R),'2 m model against the 10 m one: median',round(S.median(chk),2),'m, 90 % within',round(float(np.nanpercentile(np.abs(chk),90)),1),'m'); 
for lo,hi in ((.2,.22),(.22,.25),(.25,.3),(.3,.4),(.4,9)):
    v=[r for r in R if lo<=r[0]<hi]
    if v: print('game %.0f-%.0f %%: %4d, the 2 m ground there: median %.0f %%, over 20 %%: %.0f %%, under 12 %%: %.0f %%'%(100*lo,100*min(hi,1),len(v),100*S.median(r[1] for r in v),100*sum(r[1]>.2 for r in v)/len(v),100*sum(r[1]<.12 for r in v)/len(v)))
print('all: game median %.1f %%, 2 m ground %.1f %%, over 20 %%: %.0f %%, over 16 %%: %.0f %%'%(100*S.median(r[0] for r in R),100*S.median(r[1] for r in R),100*sum(r[1]>.2 for r in R)/len(R),100*sum(r[1]>.16 for r in R)/len(R)))
