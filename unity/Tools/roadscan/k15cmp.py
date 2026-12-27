import sys,json,math,os,collections,numpy as np; sys.path.insert(0,'/media/pc/SSD2/rally-build/bridges1t/bake'); from bridges_utm import lonlat
from rd import pieces
from scipy.spatial import cKDTree
G=json.load(open('k16.json')); K=np.array([p for L in G.values() for a,b in zip(L,L[1:]) for p in np.linspace(a,b,max(2,int(math.dist(a,b)//5)+1))]); T=cKDTree(K)
def load(t):
    P={}
    for w,r,tu,a in pieces(t): P[w,len(a),round(float(a['x'][0]),1),round(float(a['y'][0]),1),round(float(a['x'][-1]),1)]=(r,a)
    return P
a,b=load('r16'),load('k15'); print('pieces',len(a),len(b),'the same set' if a.keys()==b.keys() else 'NOT THE SAME'); tot=0; D=[]
for k in a.keys()&b.keys():
    r,x=a[k]; y=b[k][1]; d=np.abs(x['h']-y['h']); tot+=len(d); m=d>0.005
    if m.any():
        q=np.column_stack([x['x'][m]+5e5,x['y'][m]+7e6]); D+=[(k[0],v,z) for v,z in zip(d[m],T.query(q)[0])]
D.sort(key=lambda v:-v[2]); print('samples',tot,'changed by more than 5 mm',len(D),'| of these within 100 m of a listed bridge',sum(z<=100 for _,_,z in D),'100-300 m',sum(100<z<=300 for _,_,z in D),'beyond 300 m',sum(z>300 for _,_,z in D))
print('  the farthest %.0f m; beyond 300 m the largest change %.3f m'%(D[0][2],max([v for _,v,z in D if z>300] or [0])),'| over 5 cm beyond 300 m',sum(z>300 and v>.05 for _,v,z in D))
ids=set(G)
def F(t):
    o=[]
    for k in range(4):
        f='out/%s/%d.txt'%(t,k)
        if os.path.exists(f): o+=[l.split() for l in open(f) if l.split()[0] in('Slope','Break','Clearance','Twin','OnePlane')]
    return o
fl,fr,fk=F('live'),F('r1'),F('k15')
print('faults within 150 m of the 16 bridges (live | 9ef75bdc | with the list):')
for law in('Slope','Break','Twin','OnePlane'):
    n=lambda L:[v for v in L if v[0]==law and T.query([float(v[5]),float(v[6])])[0]<150]; x=[n(L) for L in(fl,fr,fk)]; print('  %-9s'%law,[len(v) for v in x],'worst',['%.0f %%'%(100*max([abs(float(q[7])) for q in v] or [0])) if law!='OnePlane' else '%.1f m'%max([abs(float(q[7])) for q in v] or [0]) for v in x])
c=lambda L:{(v[3],v[4]):float(v[7]) for v in L if v[0]=='Clearance'}
cl,ck=c(fl),c(fk); print('new under 1.6 m against live:',[(k,cl.get(k,'ok'),v) for k,v in ck.items() if v<1.6 and cl.get(k,9)>=1.6],'| from 3 m or more to under 3 m:',[(k,cl.get(k,'ok'),v) for k,v in ck.items() if v<3 and cl.get(k,9)>=3],'| lost over 0.5 m under 3 m:',[(k,cl[k],v) for k,v in ck.items() if v<3 and k in cl and cl[k]<3 and v<cl[k]-.5])
print('per bridge: worst slope of the bridge itself, live and now')
def S(t,w):
    m=0
    for ww,r,tu,q in pieces(t):
        if ww==w and len(q)>1:
            d=np.hypot(np.diff(q['x']),np.diff(q['y'])); m=max(m,float((np.abs(np.diff(q['h']))/np.maximum(d,1))[d>1].max(initial=0)))
    return m
