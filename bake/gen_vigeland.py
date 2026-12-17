#!/usr/bin/env python3
"""Vigeland installation (Frognerparken, Oslo) from the OSM extract of 2026-12-08 -> VigelandPark.Data.g.cs (one-off, reviewed).

Inputs (run with python3 -I; GeoJSON in EPSG:25833 cut round the park):
  lines.geojson  polys.geojson : ogr2ogr -spat 259500 6650300 260900 6651400 -spat_srs EPSG:25833 -t_srs EPSG:25833 from norway.gpkg (lines, multipolygons)
  points.geojson               : OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -spat 10.690 59.922 10.712 59.932 -t_srs EPSG:25833 from norway-latest.osm.pbf (points)
Output: C# arrays in metres east/north of the anchor (the owner's point 59.92497 N 10.70788 E, the main gate on Kirkeveien).
"""
import json, math, re, sys

AX, AY = 260165.376, 6650834.585   # 59.92497 N 10.70788 E (owner 2026-12-17) in EPSG:25833
src, out = sys.argv[1], sys.argv[2]
L = json.load(open(src + '/lines.geojson'))['features']
P = json.load(open(src + '/polys.geojson'))['features']
N = json.load(open(src + '/points.geojson'))['features']

def tag(o, k):
    m = re.search('"%s"=>"([^"]*)"' % re.escape(k), o or '')
    return m.group(1) if m else None

def rel(c): return (c[0] - AX, c[1] - AY)

# Gate: the 7 barrier=gate nodes in the main gate's line (all within 25 m of the anchor).
gates = sorted([rel(f['geometry']['coordinates']) for f in N
                if tag(f['properties'].get('other_tags'), 'barrier') == 'gate' and math.hypot(*rel(f["geometry"]["coordinates"])) < 50])
assert len(gates) == 7, gates
G = (sum(p[0] for p in gates) / 7, sum(p[1] for p in gates) / 7)
mono = None
for f in P:
    if f['properties'].get('osm_way_id') == '807822129':
        r = f['geometry']['coordinates'][0][0]; mono = (sum(rel(c)[0] for c in r) / len(r), sum(rel(c)[1] for c in r) / len(r))
d = (mono[0] - G[0], mono[1] - G[1]); Lm = math.hypot(*d); U = (d[0] / Lm, d[1] / Lm); V = (-U[1], U[0])
def st(p): x, y = p[0] - G[0], p[1] - G[1]; return x * U[0] + y * U[1], x * V[0] + y * V[1]
def inside(p): s, t = st(p); return -8 <= s <= 800 and abs(t) <= 72

def ring_of(pred):
    for f in P:
        if pred(f['properties']): return [rel(c) for c in f['geometry']['coordinates'][0][0][:-1]]
    raise SystemExit('missing ring')

def pip(p, ring):
    x, y = p; c = False
    for i in range(len(ring)):
        x1, y1 = ring[i]; x2, y2 = ring[i - 1]
        if (y1 > y) != (y2 > y) and x < (x2 - x1) * (y - y1) / (y2 - y1) + x1: c = not c
    return c

bridge = ring_of(lambda p: p.get('osm_id') == '11137268')
fountain = ring_of(lambda p: p.get('osm_way_id') == '488565859')
fcentre = ring_of(lambda p: p.get('osm_way_id') == '807787567')
fc = (sum(p[0] for p in fcentre) / len(fcentre), sum(p[1] for p in fcentre) / len(fcentre))
plateau = [ring_of(lambda p, i=i: p.get('osm_id') == i) for i in ('5325529', '5325527', '5325526')]
# Areas the game already draws or that belong to others: pedestrian squares (paved by the game), pitches / track (sports agent).
paved = [[rel(c) for c in f['geometry']['coordinates'][0][0]] for f in P if tag(f['properties'].get('other_tags'), 'highway') == 'pedestrian']
sports = [[rel(c) for c in f['geometry']['coordinates'][0][0]] for f in P
          if tag(f['properties'].get('other_tags'), 'leisure') in ('pitch', 'track', 'sports_centre', 'playground')]

def arts(pred):
    r = []
    for f in N:
        o = f['properties'].get('other_tags')
        if tag(o, 'tourism') != 'artwork': continue
        p = rel(f['geometry']['coordinates'])
        if pred(p, o): r.append((p, int(f['properties']['osm_id'])))
    return sorted(r, key=lambda a: a[1])

bridge_figs = arts(lambda p, o: tag(o, 'material') == 'bronze' and 190 <= st(p)[0] <= 312 and 6 <= abs(st(p)[1]) <= 18)   # parapets and the end balustrades
children = arts(lambda p, o: tag(o, 'material') == 'bronze' and 240 <= st(p)[0] <= 262 and 15 <= st(p)[1] <= 35)
fountain_groups = arts(lambda p, o: tag(o, 'material') == 'bronze' and math.hypot(p[0] - fc[0], p[1] - fc[1]) < 25)
granite = arts(lambda p, o: tag(o, 'material') == 'stone' and math.hypot(p[0] - mono[0], p[1] - mono[1]) < 30)
wheel = [a for a in arts(lambda p, o: True) if a[1] == 260642493]   # name=Livshjulet (a column, not in other_tags)
assert len(wheel) == 1

trees = []
for f in N:
    o = f['properties'].get('other_tags')
    if tag(o, 'natural') != 'tree': continue
    p = rel(f['geometry']['coordinates'])
    if not inside(p) or any(pip(p, s) for s in sports): continue
    genus = (tag(o, 'genus') or (tag(o, 'species') or '').split(' ')[0] or '').lower()
    leaf = tag(o, 'leaf_type')
    kind = 2 if leaf == 'needleleaved' and genus != 'larix' else 1 if genus == 'betula' else 0
    circ = tag(o, 'circumference')
    try: circ = float(circ.replace(',', '.').split()[0]) if circ else 0.0
    except ValueError: circ = 0.0
    if circ > 10: circ /= 100.0   # cm
    trees.append((p, kind, circ, int(f['properties']['osm_id'])))
trees.sort(key=lambda a: a[3])

GAME_PATH = lambda hw, o: hw == 'cycleway' or (hw in ('footway', 'path') and ('designated' in (tag(o, 'foot'), tag(o, 'bicycle'))) and tag(o, 'footway') not in ('sidewalk', 'crossing'))
SURF = {'fine_gravel': 0, 'gravel': 0, 'compacted': 0, 'pebblestone': 0, 'asphalt': 1, 'paving_stones': 2, 'sett': 2, 'paved': 2}
paths = []
for f in L:
    p = f['properties']; o = p.get('other_tags'); hw = p.get('highway')
    if hw not in ('footway', 'path', 'steps') or tag(o, 'footway') in ('sidewalk', 'crossing', 'traffic_island') or GAME_PATH(hw, o): continue
    if tag(o, 'informal') == 'yes' or tag(o, 'access') in ('no', 'private', 'permit'): continue
    pts = [rel(c) for c in f['geometry']['coordinates']]
    # Keep the runs inside the park area and off the paved squares the game draws (midpoint test per segment).
    run = []
    def flush():
        if len(run) >= 2: paths.append((list(run), SURF.get(p.get('surface') or '', 0), 2 if hw == 'steps' else 0, int(p['osm_id'])))
        run.clear()
    for a, b in zip(pts, pts[1:]):
        m = ((a[0] + b[0]) / 2, (a[1] + b[1]) / 2)
        ok = inside(m) and not any(pip(m, q) for q in paved + [bridge, fountain, plateau[1]]) and not any(pip(m, s) for s in sports)   # the deck, basin and steps are drawn
        if ok:
            if not run: run.append(a)
            run.append(b)
        else: flush()
    flush()

def fl(v): return ('%.2f' % v).rstrip('0').rstrip('.') + 'f'
def arr(xs): return '{ ' + ', '.join(fl(v) for v in xs) + ' }'
def flat(pts): return [c for p in pts for c in p]

o = []
o.append('using Unity.Mathematics;\n')
o.append('// Generated (bake/gen_vigeland.py, a one-off over the OSM extract of 2026-12-08: norway.gpkg lines/multipolygons and the pbf\'s points;')
o.append('// regenerate only with a review). © OpenStreetMap contributors, ODbL (README Credits). Metres east/north (EPSG:25833) of the anchor')
o.append('// 59.92497 N 10.70788 E (the main gate on Kirkeveien, owner 2026-12-17).')
o.append('namespace Rally.World\n{\n    /// <summary>The Vigeland installation\'s OSM data (World/VigelandPark).</summary>\n    public static class VigelandData\n    {')
o.append('        /// <summary>The axis: the main gate (mean of its 7 OSM barrier=gate nodes) and the unit direction to the Monolith (OSM w807822129, %.0f m on).</summary>' % Lm)
o.append('        public static readonly float2 Gate = new float2(%s, %s), Axis = new float2(%.6ff, %.6ff);' % (fl(G[0]), fl(G[1]), U[0], U[1]))
o.append('        /// <summary>The main gate\'s OSM barrier=gate nodes (7), south to north.</summary>')
o.append('        public static readonly float[] GateNodes = %s;' % arr(flat(gates)))
o.append('        /// <summary>Vigelandsbrua: OSM man_made=bridge r11137268 (outer ring).</summary>')
o.append('        public static readonly float[] BridgeRing = %s;' % arr(flat(bridge)))
o.append('        /// <summary>The bridge\'s bronze figures on the parapets: OSM tourism=artwork material=bronze nodes on the deck (%d).</summary>' % len(bridge_figs))
o.append('        public static readonly float[] BridgeFigures = %s;' % arr(flat(a[0] for a in bridge_figs)))
o.append('        /// <summary>The children\'s circle by the bridge (bronze, OSM artwork nodes, %d).</summary>' % len(children))
o.append('        public static readonly float[] Children = %s;' % arr(flat(a[0] for a in children)))
o.append('        /// <summary>The fountain: basin OSM w488565859 (amenity=fountain), the centre group w807787567 (a building=yes outline, hidden), the tree groups (bronze artwork nodes, %d).</summary>' % len(fountain_groups))
o.append('        public static readonly float[] FountainRing = %s;' % arr(flat(fountain)))
o.append('        public static readonly float2 FountainCentre = new float2(%s, %s);' % (fl(fc[0]), fl(fc[1])))
o.append('        public static readonly float[] FountainGroups = %s;' % arr(flat(a[0] for a in fountain_groups)))
o.append('        /// <summary>The Monolith plateau: outer rings of the pedestrian terraces r5325529 (the oval), r5325527, r5325526; the Monolith w807822129 (height 17).</summary>')
for i, r in enumerate(plateau): o.append('        public static readonly float[] Plateau%d = %s;' % (i, arr(flat(r))))
o.append('        public static readonly float2 Monolith = new float2(%s, %s);' % (fl(mono[0]), fl(mono[1])))
o.append('        /// <summary>The granite groups round the Monolith (OSM artwork material=stone nodes, %d).</summary>' % len(granite))
o.append('        public static readonly float[] GraniteGroups = %s;' % arr(flat(a[0] for a in granite)))
o.append('        /// <summary>Livshjulet, the Wheel of Life (OSM n%d).</summary>' % wheel[0][1])
o.append('        public static readonly float2 Wheel = new float2(%s, %s);' % (fl(wheel[0][0][0]), fl(wheel[0][0][1])))
o.append('        /// <summary>Mapped trees (OSM natural=tree) within 72 m of the axis, off the pitches: x, y, kind (0 broadleaf, 1 birch, 2 conifer), trunk circumference m (0: not mapped). %d.</summary>' % len(trees))
o.append('        public static readonly float[] Trees = %s;' % arr([c for p, k, ci, _ in trees for c in (p[0], p[1], k, ci)]))
o.append('        /// <summary>Park footways/paths/steps (not sidewalks, not the designated ones the game draws, not over its pedestrian squares): surface (0 gravel, 1 asphalt, 2 paving), kind (0 path, 2 steps), point count, then the points. %d runs.</summary>' % len(paths))
o.append('        public static readonly float[] Paths = %s;' % arr([c for pts, sf, k, _ in paths for c in [sf, k, len(pts)] + flat(pts)]))
o.append('    }\n}\n')
open(out, 'w').write('\n'.join(o))
print('gate', G, 'axis', U, 'len', Lm, 'bridge figs', len(bridge_figs), 'children', len(children), 'fountain groups', len(fountain_groups),
      'granite', len(granite), 'trees', len(trees), 'paths', len(paths), 'path pts', sum(len(p[0]) for p in paths))
