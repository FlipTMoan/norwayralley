"""lost.py NEW: places with 3 m of room live and less now; places under 3 m in both that lost over 0.5 m (Clearance: room under the slab over the road below; 4.7 m and more is not listed by the scan)"""
import os,sys,sqlite3,collections; sys.path.insert(0,'/media/pc/SSD2/rally-build/bridges1t/bake'); from bridges_utm import lonlat
t=sys.argv[1]
def C(t):
    d={}
    for k in range(4):
        if os.path.exists('out/%s/%d.txt'%(t,k)):
            for l in open('out/%s/%d.txt'%(t,k)):
                v=l.split()
                if v[0]=='Clearance' and ((v[3],v[4]) not in d or float(v[7])<d[v[3],v[4]][0]): d[v[3],v[4]]=(float(v[7]),float(v[5]),float(v[6]))
    return d
a,b=C('live'),C(t); ids={i for k in list(a)+list(b) for i in k}; db=sqlite3.connect('file:'+os.path.expanduser('~/rally-bake/work/osm/norway.gpkg')+'?mode=ro',uri=True); I={}; ids=sorted(ids)
for q in range(0,len(ids),400):
    for r in db.execute('select osm_id,highway,name,layer from lines where osm_id in (%s)'%','.join('?'*len(ids[q:q+400])),ids[q:q+400]): I[str(r[0])]=r[1:]
n=lambda i:'%s %s%s'%(I.get(i,('?',None,None))[0],I.get(i,('?',None,None))[1] or '',' layer '+I[i][2] if i in I and I[i][2] else '')
sv=lambda e,y: lonlat(e,y)[1]>72
def show(title,L):
    print(title,len(L),'(Svalbard: %d)'%sum(sv(*b[k][1:]) for _,k in L))
    for z,k in sorted(L):
        lo,la=lonlat(*b[k][1:]); print('  %.5f,%.5f live %s now %.1f | over: %s (%s) | under: %s (%s)'%(la,lo,'%.1f'%a[k][0] if k in a else '4.7 or more',z,n(k[0]),k[0],n(k[1]),k[1]))
show('A. 3 m or more live, under 3 m now:',[(v[0],k) for k,v in b.items() if v[0]<3 and (k not in a or a[k][0]>=3)])
show('B. under 3 m in both, over 0.5 m lost:',[(v[0],k) for k,v in b.items() if v[0]<3 and k in a and a[k][0]<3 and v[0]<a[k][0]-.5])
print('under 3 m: live',sum(v[0]<3 for v in a.values()),'now',sum(v[0]<3 for v in b.values()),'| under 1.6 m (a car does not fit): live',sum(v[0]<1.6 for v in a.values()),'now',sum(v[0]<1.6 for v in b.values()),'| of those fitting live',sum(v[0]<1.6 and (k not in a or a[k][0]>=1.6) for k,v in b.items()))
json={'x':1}
