#!/usr/bin/env python3
"""
The input files of gen_bridges.py, from local downloads only (about 10 minutes): NVDB types 60, 825 and 640 (bake/download_nvdb.py, ~/rally-bake/raw/nvdb) and
the OSM GeoPackage (bake/bake_osm.py's norway.gpkg).   Usage: cd WORK && python3 -I …/bake/bridges_input.py
"""
import collections, glob, gzip, json, math, os, re, sqlite3, struct, sys
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bridges_utm import utm33, lonlat
RAW = os.path.expanduser("~/rally-bake/raw/nvdb"); GPKG = os.path.expanduser("~/rally-bake/work/osm/norway.gpkg")
os.makedirs("osm", exist_ok=True)

# ---- NVDB's bridges
B=[]
for f in sorted(glob.glob(RAW+'/60/*.gz')):
    for o in json.loads(gzip.open(f).read())['objekter']:
        p={e['navn']:e.get('verdi') for e in o['egenskaper']}
        g=o.get('geometri',{}).get('wkt','')
        pts=[tuple(map(float,q.split())) for q in re.findall(r'[-\d.]+ [-\d.]+ ?[-\d.]*',g)]
        b=dict(id=o['id'],name=p.get('Navn'),type=p.get('Byggverkstype',''),L=p.get('Lengde') or 0,span=p.get('Lengste spenn') or 0,year=p.get('Byggeår'),cat=p.get('Brukategori'),mat=p.get('Materialtype'),w=p.get('Bredde'),status=p.get('Status'),props=p,pts=pts)
        B.append(b)
json.dump(B,open('nvdb60.json','w'))
print(len(B))

# ---- OSM's bridge ways
c=sqlite3.connect('file:'+GPKG+'?mode=ro',uri=True)
def wkb(b):
    fl=b[3]; env=[0,32,48,48,64][(fl>>1)&7]; w=b[8+env:]
    n=struct.unpack('<I',w[5:9])[0]; return [struct.unpack('<dd',w[9+16*i:25+16*i]) for i in range(n)]
out=[]
for r in c.execute("select osm_id,highway,name,ref,lanes,bridge,layer,width,oneway,maxspeed,other_tags,geom from lines where bridge is not null and highway is not null"):
    out.append(dict(id=int(r[0]),hw=r[1],name=r[2],ref=r[3],lanes=r[4],bridge=r[5],layer=r[6],width=r[7],oneway=r[8],kmh=r[9],o=r[10],ll=wkb(r[11])))
json.dump(out,open('osm/bridges.json','w')); print(len(out))

# ---- which ways carry which bridge (bridges with a structure of their own only)
B=json.load(open('nvdb60.json')); W=json.load(open('osm/bridges.json'))
DRIVE={'motorway','trunk','primary','secondary','tertiary','unclassified','residential','service','living_street','motorway_link','trunk_link','primary_link','secondary_link','tertiary_link','track','road','pedestrian','busway'}
for w in W: w['p']=[utm33(*q) for q in w['ll']]
grid={}
for i,w in enumerate(W):
    if w['hw'] not in DRIVE: continue
    seen=set()
    for q in w['p']: seen.add((int(q[0]//500),int(q[1]//500)))
    for a,b in zip(w['p'],w['p'][1:]):
        n=int(math.dist(a,b)//250)+1
        for k in range(n+1): seen.add((int((a[0]+(b[0]-a[0])*k/n)//500),int((a[1]+(b[1]-a[1])*k/n)//500)))
    for s in seen: grid.setdefault(s,[]).append(i)
def segd(p,a,b):
    dx,dy=b[0]-a[0],b[1]-a[1]; l=dx*dx+dy*dy; t=0 if l==0 else max(0,min(1,((p[0]-a[0])*dx+(p[1]-a[1])*dy)/l))
    return math.hypot(p[0]-a[0]-t*dx,p[1]-a[1]-t*dy),t
def pd(p,L):
    best=(1e9,0); s=0
    for a,b in zip(L,L[1:]):
        d,t=segd(p,a,b); l=math.dist(a,b)
        if d<best[0]: best=(d,s+t*l)
        s+=l
    return best
def length(L): return sum(math.dist(a,b) for a,b in zip(L,L[1:]))
def code(b):
    m=re.search(r'\((\d+)\)',b['type'] or ''); return int(m[1]) if m else 0
EXTRA={'Skodjebrua','Gamle Bybro','Gamle Svinesundsbrua','Minnesund','Tromsøbrua'}
def want(b):
    if (b['status'] or '').startswith(('Nybygd','Planlagt','Nedlagt')): return False
    if b['name'] in EXTRA and b['L']>60: return True
    if b['cat']!='Vegbru': return False
    c=code(b); s=b['span']; L=b['L']; f=str(c)[0]
    if c>=700 and c<800: return s>=60
    if f=='6' and 600<=c<700: return s>=40 and c not in(664,)
    if 500<=c<560: return s>=40 
    if 430<=c<460: return s>=100
    if 400<=c<430: return s>=100
    return False
out=[]
for b in B:
    if not want(b): continue
    P=[q[:2] for q in b['pts']]
    if not P: print('nogeom',b['name']); continue
    cand=set()
    for q in P:
        gx,gy=int(q[0]//500),int(q[1]//500)
        for i in range(-1,2):
            for j in range(-1,2): cand|=set(grid.get((gx+i,gy+j),[]))
    ways=[]
    for i in cand:
        w=W[i]; pts=w['p']
        # share of the way's length near the NVDB line
        n=0;ok=0
        for a,c in zip(pts,pts[1:]):
            m=max(1,int(math.dist(a,c)//5))
            for k in range(m):
                q=(a[0]+(c[0]-a[0])*(k+.5)/m,a[1]+(c[1]-a[1])*(k+.5)/m); n+=1
                # the end parts may reach past; polygons: distance to outline <= w/2+4
                if pd(q,P)[0] < max(8,(b['w'] or 8)/2+4): ok+=1
        if n and ok/n>0.6: ways.append((i,ok/n))
    out.append((b,[i for i,_ in ways]))
json.dump([(b['id'],[W[i]['id'] for i in w]) for b,w in out],open('match.json','w'))

# ---- road heights near them (NVDB 825 Stigning, 640 Kurvatur)
M=json.load(open('match.json')); B={b['id']:b for b in json.load(open('nvdb60.json'))}
cells=set()
for i,_ in M:
    for q in B[i]['pts']:
        for a in range(-1,2):
            for b in range(-1,2): cells.add((int(q[0]//100)+a,int(q[1]//100)+b))
rx=re.compile(r'([\d.]+|-[\d.]+) ([\d.]+) ([-\d.]+)')
def f(fn):
    out=set()
    for w in re.findall(r'"wkt":"([^"]*)"',gzip.open(fn).read().decode()):
        for e,n,z in rx.findall(w):
            e=float(e);n=float(n)
            if (int(e//100),int(n//100)) in cells and float(z)>-50: out.add((round(e,1),round(n,1),float(z)))
    return out
s=set()
for fn in glob.glob(RAW+'/825/*.gz')+glob.glob(RAW+'/640/*.gz'): s|=f(fn)
json.dump(sorted(s),open('zpts.json','w')); print('heights',len(s))

# ---- what lies under them: roads, railways, paths, buildings
M=json.load(open('match.json')); B={b['id']:b for b in json.load(open('nvdb60.json'))}
cells=set()
for i,_ in M:
    for q in B[i]['pts']:
        lo,la=lonlat(q[0],q[1])
        for a in range(-1,2):
            for b in range(-1,2): cells.add((int(lo*250)+a,int(la*500)+b))
c=sqlite3.connect('file:'+GPKG+'?mode=ro',uri=True)
def body(b): 
    e=[0,32,48,48,64][(b[3]>>1)&7]; return (struct.unpack('<4d',b[8:40]) if e else None), b[8+e:]
def near(env): return any((x,y) in cells for x in range(int(env[0]*250),int(env[1]*250)+1) for y in range(int(env[2]*500),int(env[3]*500)+1)) if (env[1]-env[0])<.3 and (env[3]-env[2])<.3 else True
lines=[];n=0
for hw,rw,br,tn,g in c.execute("select highway,case when other_tags like '%\"railway\"=>%' then other_tags end,bridge,tunnel,geom from lines where (highway is not null or other_tags like '%\"railway\"=>%')"):
    if (br and br!='no') or (tn and tn!='no'): continue
    env,w=body(g)
    k=struct.unpack('<I',w[5:9])[0]; pts=[struct.unpack('<dd',w[9+16*i:25+16*i]) for i in range(k)]
    if not any((int(x*250),int(y*500)) in cells for x,y in pts): continue
    lines.append((hw or 'rail',[tuple(round(v,1) for v in utm33(*q)) for q in pts]))
json.dump(lines,open('obst_lines.json','w')); print('lines',len(lines),flush=True)
bl=[]
for (g,) in c.execute("select geom from multipolygons where building is not null"):
    env,w=body(g)
    if env and not near(env): continue
    try:
        o=9; k=struct.unpack('<I',w[o+5+4:o+13])[0]   # multipolygon -> first polygon -> first ring
        o=o+13; pts=[struct.unpack('<dd',w[o+16*i:o+16+16*i]) for i in range(k)]
    except struct.error: continue
    if not any((int(x*250),int(y*500)) in cells for x,y in pts): continue
    bl.append([tuple(round(v,1) for v in utm33(*q)) for q in pts])
json.dump(bl,open('obst_houses.json','w')); print('houses',len(bl))
