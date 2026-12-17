"""Makes wildlife_routes.txt for WildlifeRateTests (2026-12-17, tasks/plan_20261217_animal_rates.md): five real routes sampled
every 25 m, with the NVDB 291 wildlife danger stretches within 40 m (as GameController.WildlifeAlong), the Dovrefjell muskox range
(SpawnRules.MuskoxArea) and DTM10 heights. Three steps, two interpreters (shapely/pyproj, then rasterio):
  python3 -I make_wildlife_routes.py routes  routes.json                 # ~/rally-bake/work/osm/norway.gpkg, raw/nvdb/291
  ~/rally-bake/venv-s2/bin/python -I make_wildlife_routes.py heights routes.json routes_h.json   # raw/dtm10/zip
  python3 -I make_wildlife_routes.py write   routes_h.json wildlife_routes.txt
"""
import sys

def step_routes():
    # Build ordered route samples (every 25 m) on real roads from the OSM GeoPackage, mark NVDB 291 wildlife stretches
    # within 40 m (as GameController.WildlifeAlong) and the Dovrefjell muskox range (SpawnRules.MuskoxArea).
    import sqlite3, struct, gzip, json, glob, heapq, sys, math
    import numpy as np
    from shapely import wkb, wkt
    from shapely.geometry import LineString, Point, Polygon
    from shapely.strtree import STRtree
    from pyproj import Transformer
    GPKG = '/home/pc/rally-bake/work/osm/norway.gpkg'
    T = Transformer.from_crs(4326, 25833, always_xy=True)
    TI = Transformer.from_crs(25833, 4326, always_xy=True)
    ROUTES = {
      'dovre':      (['E 6'], (62.0745, 9.1240), (62.5945, 9.6915)),
      'gudbrand':   (['E 6'], (61.1150, 10.4660), (62.0745, 9.1240)),
      'vidda':      (['7'],   (60.7000, 8.9500), (60.4670, 7.0720)),
      'finnmark':   (['E 6','E6'], (69.9680, 23.2700), (69.4700, 25.5100)),
      'trysil':     (['25','Rv25','RV25'],  (60.8800, 11.5600), (61.3100, 12.2600)),
    }
    def geom(blob):
        flags = blob[3]; env = (flags >> 1) & 7
        n = {0:0,1:32,2:48,3:48,4:64}[env]
        return wkb.loads(bytes(blob[8+n:]))
    def load(refs, box):
        con = sqlite3.connect(GPKG)
        q = 'select geom, oneway from lines where ' + ' or '.join("(ref = ? or ref like ? or ref like ?)" for _ in refs)
        args = [x for r in refs for x in (r, r + ';%', '%;' + r)]
        out = []
        for g, ow in con.execute(q, args):
            ls = geom(g)
            x0,y0,x1,y1 = ls.bounds
            if x1 < box[0] or x0 > box[2] or y1 < box[1] or y0 > box[3]: continue
            out.append(list(ls.coords))
        return out
    def route(refs, a, b):
        box = (min(a[1],b[1])-0.3, min(a[0],b[0])-0.2, max(a[1],b[1])+0.3, max(a[0],b[0])+0.6)
        ways = load(refs, box)
        adj = {}
        def key(c): return (round(c[0],4), round(c[1],4))
        for w in ways:
            for p, q in zip(w, w[1:]):
                P, Q = key(p), key(q)
                x0,y0 = T.transform(*P); x1,y1 = T.transform(*Q)
                d = math.hypot(x1-x0, y1-y0)
                adj.setdefault(P, []).append((Q, d)); adj.setdefault(Q, []).append((P, d))
        nodes = list(adj)
        arr = np.array(nodes)
        def near(ll):
            i = np.argmin((arr[:,0]-ll[1])**2 + ((arr[:,1]-ll[0])*2)**2); return nodes[i]
        s, t = near(a), near(b)
        dist = {s: 0}; prev = {}; pq = [(0, s)]
        while pq:
            d, u = heapq.heappop(pq)
            if u == t: break
            if d > dist[u]: continue
            for v, w in adj[u]:
                nd = d + w
                if nd < dist.get(v, 1e18): dist[v] = nd; prev[v] = u; heapq.heappush(pq, (nd, v))
        if t not in prev:
            tx, ty = T.transform(*t)
            t = min(dist, key=lambda v: math.hypot(T.transform(*v)[0]-tx, T.transform(*v)[1]-ty))
            print('  end not reached; nearest reached node', t, file=sys.stderr)
        print('  from', s, 'to', t, f'{dist[t]/1000:.1f} km', file=sys.stderr)
        path = [t]
        while path[-1] != s: path.append(prev[path[-1]])
        path.reverse()
        return LineString([T.transform(*p) for p in path])
    MUSKOX = Polygon([(200794,6906412),(226769,6904200),(237857,6912264),(239162,6928938),(229754,6940876),(206632,6942842),(197414,6926872),(196104,6912432)])
    stretches = []; species = []
    for f in sorted(glob.glob('/home/pc/rally-bake/raw/nvdb/291/*.json.gz')):
        for o in json.load(gzip.open(f))['objekter']:
            g = o.get('geometri', {}).get('wkt')
            if not g: continue
            try: ln = wkt.loads(g)
            except Exception: continue
            stretches.append(ln)
            species.append(next((e['verdi'] for e in o.get('egenskaper', []) if e['id'] == 2221), '?'))
    tree = STRtree(stretches)
    res = {}
    for name, (refs, a, b) in ROUTES.items():
        line = route(refs, a, b)
        n = int(line.length // 25) + 1
        rows = []
        for i in range(n):
            p = line.interpolate(i * 25.0)
            idx = tree.query(p.buffer(40))
            zone = any(stretches[j].distance(p) < 40 for j in idx)
            sp = sorted({species[j] for j in idx if stretches[j].distance(p) < 40})
            lon, lat = TI.transform(p.x, p.y)
            rows.append((round(lat,5), round(lon,5), p.x, p.y, int(zone), int(MUSKOX.contains(p)), '/'.join(sp)))
        res[name] = rows
        z = sum(r[4] for r in rows); m = sum(r[5] for r in rows)
        print(f'{name}: {line.length/1000:.1f} km, stretch {z*25/1000:.1f} km ({100*z/n:.0f}%), muskox range {m*25/1000:.1f} km', flush=True)
    json.dump(res, open(sys.argv[2], 'w'))

def step_heights():
    import json, sys, glob, zipfile, rasterio
    from rasterio.windows import Window
    res = json.load(open(sys.argv[2]))
    idx = []
    for z in glob.glob('/home/pc/rally-bake/raw/dtm10/zip/*.zip'):
        name = [n for n in zipfile.ZipFile(z).namelist() if n.endswith('.tif')][0]
        src = rasterio.open(f'zip://{z}!{name}')
        idx.append((src.bounds, src))
    for rname, rows in res.items():
        miss = 0
        for r in rows:
            x, y = r[2], r[3]; h = None
            for b, src in idx:
                if b.left <= x < b.right and b.bottom <= y < b.top:
                    row, col = src.index(x, y)
                    v = src.read(1, window=Window(col, row, 1, 1))[0, 0]
                    if v > -100: h = float(v); break
            if h is None: miss += 1; h = -9999
            r.append(round(h, 1))
        hs = [r[-1] for r in rows if r[-1] > -9999]
        print(rname, 'missing', miss, 'of', len(rows), 'max', max(hs) if hs else None, flush=True)
    json.dump(res, open(sys.argv[3], 'w'))

def step_write():
    import json, sys
    r = json.load(open(sys.argv[2]))
    desc = {
     'dovre': 'E6 Dombås - Hjerkinn - Kongsvoll - Oppdal (Dovrefjell)',
     'gudbrand': 'E6 Lillehammer - Otta - Dombås (Gudbrandsdalen)',
     'vidda': 'Rv7 Gol - Geilo - Haugastøl - Eidfjord (Hardangervidda)',
     'finnmark': 'E6 Alta - Skaidi - Lakselv - Karasjok (Finnmark)',
     'trysil': 'Rv25 Elverum - Trysil (bear region, wolf zone)',
    }
    out = ['# Real routes for the wildlife rate tests (WildlifeRateTests), made 2026-12-17 by make_wildlife_routes.py:',
           '# OSM roads (Geofabrik norway-latest, ODbL) by ref, shortest path; NVDB 291 Viltfare stretches (NLOD) within 40 m of each',
           '# 25 m sample (as GameController.WildlifeAlong); SpawnRules.MuskoxArea; heights from Kartverket DTM10 (terrain, so tunnels read high).',
           '# "flags": one char per 25 m sample, bit 0 = on a wildlife stretch, bit 1 = in the muskox range. "pts": lat,lon,height every 250 m.']
    for name, rows in r.items():
        out.append(f'route {name} {desc[name]}')
        out.append('flags ' + ''.join(str(x[4] | (x[5] << 1)) for x in rows))
        out.append('pts ' + ' '.join(f'{x[0]:.4f},{x[1]:.4f},{x[7]:.0f}' for x in rows[::10]))
    open(sys.argv[3], 'w').write('\n'.join(out) + '\n')

if __name__ == '__main__':
    {'routes': step_routes, 'heights': step_heights, 'write': step_write}[sys.argv[1]]()
