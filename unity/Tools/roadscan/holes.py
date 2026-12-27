"""holes.py: the regions the bundle cannot answer: road kilometres of the map in them, and which of their 8 km cells are missing from `covered`."""
import glob,os,json,sqlite3,struct,math,collections,sys
sys.path[:0]=['/media/pc/SSD2/rally-build/bridges1t/bake','..']; from bridges_utm import lonlat; from utm import utm33
bad={tuple(map(int,l.split()[1:3])) for f in glob.glob('out/live/*.txt') for l in open(f) if 'FAILED' in l}
m=json.load(open(os.path.expanduser('~/rally-bake/work/rel11-data/manifest.json'))); cov=m['covered']; print(type(cov),str(cov)[:200])
D={'motorway','trunk','primary','secondary','tertiary','unclassified','residential','service','living_street','track','trunk_link','primary_link','secondary_link'}
box=[]
for i,j in bad: lo,la=lonlat(i*6144+3072,j*6144+3072); box.append((lo-.12,lo+.12,la-.04,la+.04))
g={(int(a*5),int(c*10)) for a,b,c,d in box}; G={(x+p,y+q) for x,y in g for p in (-1,0,1) for q in (-1,0,1)}
db=sqlite3.connect('file:'+os.path.expanduser('~/rally-bake/work/osm/norway.gpkg')+'?mode=ro',uri=True); km=collections.Counter(); names=collections.defaultdict(collections.Counter)
for hw,nm,b in db.execute("select highway,name,geom from lines where highway is not null"):
    if hw not in D: continue
    k=[0,32,48,48,64][(b[3]>>1)&7]
    if k:
        E=struct.unpack('<4d',b[8:40])
        if (int(E[0]*5),int(E[2]*10)) not in G and (int(E[1]*5),int(E[3]*10)) not in G: continue
    w=b[8+k:]; n=struct.unpack('<I',w[5:9])[0]; p=[utm33(*struct.unpack('<dd',w[9+16*q:25+16*q]))[:2] for q in range(n)]
    for a,c in zip(p,p[1:]):
        r=(math.floor((a[0]+c[0])/2/6144),math.floor((a[1]+c[1])/2/6144))
        if r in bad: l=math.dist(a,c)/1000; km[r]+=l; names[r][nm]+=l
print('regions',len(bad),'with roads',len(km),'km',round(sum(km.values()),1))
for r,v in km.most_common(25): lo,la=lonlat(r[0]*6144+3072,r[1]*6144+3072); print('%.3f,%.3f'%(la,lo),'%.1f km'%v,[x for x,_ in names[r].most_common(3)])
