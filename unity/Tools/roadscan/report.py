"""report.py TAG [OLD]: faults per law, rank and place; the worst places (one per 400 m), with links; OLD: side by side."""
import sys,glob,collections,math,os
sys.path.insert(0,'/media/pc/SSD2/rally-build/bridges1/bake')
try: from bridges_utm import lonlat
except Exception: sys.path.insert(0,'/media/pc/SSD2/rally-build/bridges1t/bake'); from bridges_utm import lonlat
RK='Main County Local Private Ramp'.split(); LW='Slope Break Step Twin OnePlane Level Clearance Under3m Height Border'.split()
def load(tag):
    F=[]; km=[0]*5; other=[0,0]; bad=[]
    for f in glob.glob('out/%s/[0-9].txt'%tag)+glob.glob('out/%s/height.txt'%tag)+glob.glob('out/%s/border.txt'%tag):
        for l in open(f):
            v=l.split()
            if v[0]=='KM':
                for i in range(5): km[i]+=float(v[1+i])
                other[0]+=float(v[7]); other[1]+=float(v[9])
            elif v[0] in('#','RAILS'): continue
            elif v[0]=='REGION': bad.append(l.strip()[:160])
            else: F.append((v[0],v[1],v[2],int(v[3]),int(v[4]),float(v[5]),float(v[6]),float(v[7]),float(v[8]),float(v[9]),float(v[10])))
    F+=[('Under3m',)+f[1:] for f in F if f[0]=='Clearance' and f[7]<3]   # so few that the total hides them
    return F,km,other,bad
def link(e,n): lo,la=lonlat(e,n); return '%.5f,%.5f'%(la,lo)
def table(F,km):
    C=collections.Counter((f[0],f[1]) for f in F); P=collections.Counter((f[0],f[2]) for f in F); return C,P
F,km,oth,bad=load(sys.argv[1]); C,P=table(F,km); print(sys.argv[1],'km',dict(zip(RK,map(round,km))),'decks %.0f tubes %.0f km'%tuple(oth),'regions with a remark',len(bad),collections.Counter(' '.join(b.split()[3:6]) for b in bad).most_common(4))
old=None
if len(sys.argv)>2: G,km2,_,_=load(sys.argv[2]); old=table(G,km2); print('against',sys.argv[2],'(old -> new)')
c=lambda k,i:('%d -> %d'%(old[i][k],(C,P)[i][k]) if old else str((C,P)[i][k]))
print('| law | '+' | '.join(RK)+' | all |'); 
for w in LW: print('| '+w+' | '+' | '.join(c((w,r),0) for r in RK)+' | '+(('%d -> %d'%(sum(v for k,v in old[0].items() if k[0]==w),sum(v for k,v in C.items() if k[0]==w))) if old else str(sum(v for k,v in C.items() if k[0]==w)))+' |')
print('| law | Plain | Joint | Bridge | Tunnel |')
for w in LW: print('| '+w+' | '+' | '.join(c((w,p),1) for p in ('Plain','Joint','Bridge','Tunnel'))+' |')
def score(f):
    W={'Main':3,'Ramp':2,'County':2,'Local':1,'Private':.3}[f[1]]
    if f[0]=='Clearance': return W*(f[8]-f[7])/2.5
    if f[0] in('Level','Under3m'): return 0
    if f[0]=='Height': return W*abs(f[7])/4
    return W*min(6,f[7]/f[8])
S=collections.defaultdict(float); best={}; laws=collections.defaultdict(dict)
for f in F:
    if f[0]=='Slope' and f[1] in('Local','Private','County') and f[10]==f[10] and f[10]>0.8*f[7]: continue   # the hill itself is that steep
    k=(round(f[5]/400),round(f[6]/400)); s=score(f); L=laws[k]
    if f[0] not in L or abs(f[7])>abs(L[f[0]][7]): L[f[0]]=f
for k,L in laws.items(): S[k]=sum(score(f) for f in L.values())
print('worst places (all laws together, main roads count 3, slip and county 2, local 1, private 0.3)')
for k in sorted(S,key=lambda k:-S[k])[:int(os.environ.get('TOP',20))]:
    L=laws[k]; f=max(L.values(),key=score); print('  %5.1f %s %s way %d: '%(S[k],link(f[5],f[6]),f[1],f[3])+', '.join('%s %s (%s)'%(w,('%.0f %%'%(100*L[w][7]) if w in('Slope','Break','Twin','Level') else '%.1f m'%L[w][7]),L[w][2]) for w in LW if w in L))
