"""list33.py NEW OLD: every sudden change of NEW with none of OLD within 30 m: where, road, the profile's dip, the bridge over it and the room there"""
import sys,glob,collections,sqlite3,os,math,numpy as np; sys.path[:0]=['..','/media/pc/SSD2/rally-build/bridges1t/bake']; from bridges_utm import lonlat; from scipy.spatial import cKDTree
n,o=sys.argv[1:3]; R={tuple(map(int,x.split())) for x in open('clr.txt')}
F=lambda t,k:[v for f in glob.glob('out/%s/[0-9].txt'%t) for v in (x.split() for x in open(f)) if v[0]==k and (int(float(v[5])//6144),int(float(v[6])//6144)) in R]
P=lambda L:np.array([[float(v[5]),float(v[6])] for v in L]); A,B=F(n,'Break'),F(o,'Break'); d=cKDTree(P(B)).query(P(A))[0]; N=[v for v,y in zip(A,d) if y>30]
C=F('live','Clearance')+F(o,'Clearance')+F(n,'Clearance'); T=cKDTree(P(C)); ids=sorted({v[3] for v in N}|{v[k] for v in C for k in(3,4)}); I={}; db=sqlite3.connect('file:'+os.path.expanduser('~/rally-bake/work/osm/norway.gpkg')+'?mode=ro',uri=True)
for q in range(0,len(ids),400):
    for r in db.execute('select osm_id,highway,name from lines where osm_id in (%s)'%','.join('?'*len(ids[q:q+400])),ids[q:q+400]): I[str(r[0])]=(r[1],r[2] or '')
room=lambda t:{(v[3],v[4]):float(v[7]) for v in F(t,'Clearance')}; rl,ro,rn=room('live'),room(o),room(n); g=lambda D,k:'%.1f'%D[k] if k in D else 'ok'
rows=[]
for v in N:
    x=(float(v[5]),float(v[6])); q,j=T.query(x); k=(C[j][3],C[j][4]); rows.append((v[1],v,x,q,k))
print(len(rows),'new sudden changes at',len({r[4] for r in rows}),'crossings')
for rk,v,x,q,k in sorted(rows,key=lambda r:('Main','Ramp','County','Local','Private').index(r[0])):
    lo,la=lonlat(*x); print('%.5f,%.5f %-7s %-6s %s %s | %.0f points | %.0f m from: %s %s over %s %s | room live %s old %s new %s'%(la,lo,rk,v[2],*I.get(v[3],('?','')),100*float(v[7]),q,*I.get(k[0],('?','')),*I.get(k[1],('?','')),g(rl,k),g(ro,k),g(rn,k)))
