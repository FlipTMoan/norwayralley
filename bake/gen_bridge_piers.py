#!/usr/bin/env python3
"""
Where ordinary bridges have their piers -> unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Piers.bytes (owner 2026-12-25: "this bridge is a suspension
bridge so no pilars underneath. Try to work this out for other bridges in norway").

For every bridge in use over 24 m of NVDB type 60 (Bru: Vegbru, G/S-bru, Jernbanebru) with a longest span ("Lengste spenn"), matched to the OSM bridge ways
the game draws: at most ceil(length / longest span - 0.05) - 1 piers, none where one span carries the bridge, and the longest span over the water, railway or
road it crosses. A way without a register match that OSM tags bridge:structure=suspension, simple-suspension, arch or cable-stayed gets none. Bridges of
BridgeTable are left out (their structure has its own supports). Everything else is not in the file and gets piers by the old rule (one about every 30 m).

Input in WORK: nvdb60.json, osm/bridges.json (bridges_input.py), rows.json (gen_bridges.py), the OSM GeoPackage, the terrain VRT. Nothing is fetched.
Usage: python3 -I bake/gen_bridge_piers.py WORK
File: "BPI1", ways (uint32); per way by id: id - last id (varint), piers | 128 when a road, railway or path passes under, longest span (m, at most 255), per
pier its distance from the way's first node (uint16, half metres).
"""
import collections, json, math, os, re, sqlite3, struct, subprocess, sys
import numpy as np
from shapely.geometry import LineString, Polygon
from shapely.strtree import STRtree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bridges_utm import utm33, lonlat
WORK = sys.argv[1]
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Piers.bytes")
GPKG = os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"); DTM = os.path.expanduser("~/rally-bake/work/dem/dtm10.vrt")
DRIVE = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified', 'residential', 'service', 'living_street', 'motorway_link', 'trunk_link', 'primary_link', 'secondary_link', 'tertiary_link', 'track', 'road', 'pedestrian', 'busway'}
HALF = {"motorway": 7, "trunk": 6, "primary": 5, "secondary": 4.5, "tertiary": 4, "rail": 4}
load = lambda n: json.load(open(os.path.join(WORK, n)))
dist = lambda a, b: math.hypot(a[0] - b[0], a[1] - b[1])

table = load("rows.json"); in_table = {r["id"] for r in table}
B = [b for b in load("nvdb60.json") if b["L"] > 24 and b["cat"] in ("Vegbru", "G/S-bru", "Jernbanebru") and not (b["status"] or "").startswith(("Nybygd", "Planlagt", "Nedlagt")) and b["pts"]]
W = {}
for w in load("osm/bridges.json"):
    if w["hw"] in DRIVE and w["bridge"] not in ("no", "culvert"):
        w["p"] = [utm33(*q) for q in w["ll"]]; w["line"] = LineString(w["p"]) if len(w["p"]) > 1 else None
        if w["line"] is not None and w["line"].length > 1: W[w["id"]] = w
ids = list(W); tree = STRtree([W[i]["line"] for i in ids])

# --- which register bridge a way belongs to: the one it runs along best
best = {}
for k, b in enumerate(B):
    line = LineString([p[:2] for p in b["pts"]]) if len(b["pts"]) > 1 else None
    if line is None or line.length < 1: continue
    near = max(7, (b["w"] or 8) / 2 + 3); area = line.buffer(near)
    for t in tree.query(area):
        w = W[ids[t]]; inside = w["line"].intersection(area).length / w["line"].length
        if inside < 0.6: continue
        mid = w["line"].interpolate(0.5, normalized=True).distance(line)
        if w["line"].length > 1.5 * b["L"] + 15: continue
        if ids[t] not in best or (mid, -inside) < best[ids[t]][0]: best[ids[t]] = ((mid, -inside), k)
ways = collections.defaultdict(list)
for i, (_, k) in best.items(): ways[k].append(i)
print("register bridges in use over 24 m:", len(B), "- matched to a way the game draws:", len(ways))

def chains(idlist):
    """The ways end to end: [[(id, reversed)]]."""
    left = list(idlist); out = []
    while left:
        c = [(left.pop(), False)]
        grew = True
        while grew:
            grew = False
            head = W[c[0][0]]["p"][-1 if c[0][1] else 0]; tail = W[c[-1][0]]["p"][0 if c[-1][1] else -1]
            for i in left:
                p = W[i]["p"]
                if dist(p[0], tail) < 0.5: c.append((i, False))
                elif dist(p[-1], tail) < 0.5: c.append((i, True))
                elif dist(p[-1], head) < 0.5: c.insert(0, (i, False))
                elif dist(p[0], head) < 0.5: c.insert(0, (i, True))
                else: continue
                left.remove(i); grew = True; break
        out.append(c)
    return out
jobs = []   # (bridge, chain, points, length)
for k, l in ways.items():
    if B[k]["id"] in in_table: continue
    for c in chains(l):
        pts = []
        for i, rev in c:
            p = W[i]["p"][::-1] if rev else W[i]["p"]; pts += p[1:] if pts else p
        jobs.append((B[k], c, pts, LineString(pts).length))

# --- what each crosses
cells = set()
for _, _, pts, L in jobs:
    for a, b in zip(pts, pts[1:]):
        for t in range(int(dist(a, b) // 100) + 2):
            u = min(1, t * 100 / max(1, dist(a, b))); lo, la = lonlat(a[0] + (b[0] - a[0]) * u, a[1] + (b[1] - a[1]) * u); cells.add((int(lo * 200), int(la * 400)))
grown = {(x + i, y + j) for x, y in cells for i in (-1, 0, 1) for j in (-1, 0, 1)}
db = sqlite3.connect("file:" + GPKG + "?mode=ro", uri=True)
def head(b): e = [0, 32, 48, 48, 64][(b[3] >> 1) & 7]; return struct.unpack("<4d", b[8:40]) if e else None, b[8 + e:]
under, kinds = [], []
for hw, ww, other, br, tn, width, g in db.execute("select highway, waterway, other_tags, bridge, tunnel, width, geom from lines where highway is not null or waterway is not null or other_tags like '%\"railway\"=>%'"):
    if br and br != "no" or tn and tn != "no": continue
    env, w = head(g)
    if env and not any((x, y) in cells for x in range(int(env[0] * 200), int(env[1] * 200) + 1) for y in range(int(env[2] * 400), int(env[3] * 400) + 1)): continue
    n = struct.unpack("<I", w[5:9])[0]; p = [struct.unpack("<dd", w[9 + 16 * i:25 + 16 * i]) for i in range(n)]
    if n < 2: continue
    if ww:
        m = re.match(r"[\d.]+", width or ""); kinds.append(("water", float(m[0]) / 2 if m and m[0] != "." else 6 if ww in ("river", "canal") else 1.5))
    elif hw: kinds.append(("road" if hw in DRIVE and hw != "track" else "path", HALF.get(hw, 3)))
    elif re.search(r'"railway"=>"(rail|narrow_gauge|light_rail|subway|preserved)"', other or ""): kinds.append(("rail", 4))
    else: continue
    under.append(LineString([utm33(*q) for q in p]))
lakes = []
for (g,) in db.execute("select geom from multipolygons where natural='water' or water is not null"):
    env, w = head(g)
    if env and (env[1] - env[0] < 0.5) and not any((x, y) in cells for x in range(int(env[0] * 200), int(env[1] * 200) + 1) for y in range(int(env[2] * 400), int(env[3] * 400) + 1)): continue
    o = 9
    for _ in range(struct.unpack("<I", w[5:9])[0]):
        rings = struct.unpack("<I", w[o + 5:o + 9])[0]; o += 9; rr = []
        for _ in range(rings):
            n = struct.unpack("<I", w[o:o + 4])[0]; rr.append([utm33(*struct.unpack("<dd", w[o + 4 + 16 * i:o + 20 + 16 * i])) for i in range(n)]); o += 4 + 16 * n
        if len(rr[0]) > 3: lakes.append(Polygon(rr[0], [r for r in rr[1:] if len(r) > 3]).buffer(0))
print("lines under or near:", len(under), "waters:", len(lakes))
utree, ltree = STRtree(under), STRtree(lakes)
# the sea: the terrain model at 0
q, where = [], []
for j, (_, _, pts, L) in enumerate(jobs):
    ln = LineString(pts)
    for t in range(int(L // 4) + 1): p = ln.interpolate(t * 4); q.append("%f %f" % (p.x, p.y)); where.append((j, t * 4))
r = subprocess.run(["gdallocationinfo", "-valonly", "-geoloc", DTM], input="\n".join(q), capture_output=True, text=True).stdout.split("\n")
sea = collections.defaultdict(list)
for (j, s), v in zip(where, r):
    if v.strip() and abs(float(v)) < 0.05: sea[j].append(s)

def crossings(j, pts, L):
    """[(from, to, weight)] along the chain: water by its width, a railway or a main road before a small one."""
    ln = LineString(pts); out = []; passes = False
    for t in ltree.query(ln):
        x = ln.intersection(lakes[t])
        for part in getattr(x, "geoms", [x]):
            if part.length > 2: s = sorted(ln.project(__import__("shapely").geometry.Point(c)) for c in (part.coords[0], part.coords[-1])); out.append((s[0], s[1], 3 * (s[1] - s[0])))
    s = sea[j]
    if len(s) > 1:
        a = p = s[0]
        for v in s[1:] + [1e9]:
            if v - p > 9: out.append((a, p, 3 * (p - a))); a = v
            p = v
    for t in utree.query(ln):
        x = ln.intersection(under[t]); k, half = kinds[t]
        if x.is_empty: continue
        c = x.representative_point(); at = ln.project(c)
        ends = min(at, L - at)
        if ends < 3 and k != "water": continue   # joins it at its end
        out.append((at - half, at + half, {"water": 4 * half, "rail": 30, "road": 3 * half, "path": 2}[k]))
        passes |= k != "water"
    return out, passes

def layout(L, M, n, cross):
    """Pier stations: n + 1 spans, one of M over the heaviest crossings, the others at most M, even on each side."""
    if n <= 0: return []
    best = None
    for low in (0.45, 0.2, 0.0):
        for k in range(n + 1):
            r = n - k
            lo, hi = max(k * M * low, L - M - r * M), min(k * M, L - M - r * M * low)
            if k == 0: lo, hi = max(lo, 0), min(hi, 0)
            if r == 0: lo, hi = max(lo, L - M), min(hi, L - M)
            if lo > hi + 1e-6: continue
            for x in np.linspace(lo, hi, max(2, int((hi - lo) / 1.0) + 1)):
                score = sum(w * max(0, min(b, x + M) - max(a, x)) / max(0.1, b - a) for a, b, w in cross) - sum(w * 0.5 for a, b, w in cross if a < x < b or a < x + M < b) - 0.02 * abs(x + M / 2 - L / 2) - (0 if low else 5)
                if best is None or score > best[0]: best = (score, x, k, r)
        if best: break
    if not best: return [L * (i + 1) / (n + 1) for i in range(n)]
    _, x, k, r = best
    return (aside(0, x, k, M, cross) + ([x] if k else []) + ([x + M] if r else []) + aside(x + M, L, r, M, cross)) if k or r else []

def aside(a, b, spans, M, cross):
    """The piers between a and b in so many spans: as even as may be, but out of what passes under the bridge there (a brook, a road, a path)."""
    if spans < 2: return []
    D = b - a; even = D / spans; hi = max(1.1 * M, even * 1.05); at = [int(a + t) + 0.5 for t in range(int(D) + 1)]
    cost = lambda s, i: sum((12 if z - y < M else 0.5) for y, z, _ in cross if y - 0.5 < s < z + 0.5) + 6 * ((s - a - even * i) / even) ** 2
    run = {a: (0, [])}   # the last pier: (cost, piers)
    for i in range(1, spans):
        now = {}
        for s in at:
            if not 0 < s - a < D or abs(s - a - even * i) > 0.45 * even: continue
            p = min(((c, l) for q, (c, l) in run.items() if 0.4 * even <= s - q <= hi), key=lambda v: v[0], default=None)
            if p: now[s] = (p[0] + cost(s, i), p[1] + [s])
        run = now
    end = [v for q, v in run.items() if 0.4 * even <= b - q <= hi]
    return min(end, key=lambda v: v[0])[1] if end else [a + even * i for i in range(1, spans)]

rec = {}; stat = collections.Counter(); rows = []
for j, (b, c, pts, L) in enumerate(jobs):
    if L <= 24: continue
    before = max(1, int(L // 30))
    if not b["span"]: stat["no longest span"] += 1; continue
    M = min(b["span"], L); n = max(0, math.ceil((min(b["L"], L * 1.15) if L > 0.7 * b["L"] else L) / M - 0.05) - 1)
    if L > b["L"]: M = min(L, M * L / b["L"])   # drawn longer than the register has it: the same number of spans, each as much longer
    cross, passes = crossings(j, pts, L)
    at = [s for s in layout(L, M, n, cross) if min(s, L - s) > 0.1 * M]; o = 0;   # (the way is shorter than the register's bridge: that pier is the abutment)
    stat["bridges"] += 1; stat["piers before"] += before; stat["piers after"] += len(at)
    old = [L * (i + 1) / (before + 1) for i in range(before)]
    # a pier inside the longest span: the piers leave no gap as long as it
    gap = lambda p: max(y - x for x, y in zip([0] + p, p + [L]))
    stat["pier in longest span before"] += gap(old) < 0.93 * M; stat["pier in longest span after"] += gap(at) < 0.93 * M
    stat["fewer"] += len(at) < before; stat["more"] += len(at) > before
    for i, rev in c:
        l = W[i]["line"].length; mine = [s - o for s in at if o <= s < o + l]
        rec[i] = (int(round(M)), passes, sorted(l - s if rev else s for s in mine)); o += l
    p = lonlat(*pts[len(pts) // 2]); rows.append(dict(name=b["name"], id=b["id"], L=L, M=M, at=at, before=before, ways=[i for i, _ in c], lat=p[1], lon=p[0], type=b["type"], cross=[(round(a), round(z), round(w)) for a, z, w in cross], passes=bool(passes)))
tab = set()
for k, l in ways.items():
    if B[k]["id"] in in_table: tab.update(l)
tagged = 0
for i, w in W.items():
    m = re.search(r'"bridge:structure"=>"(suspension|simple-suspension|arch|cable-stayed)"', w["o"] or "")
    if m and i not in rec and i not in tab and w["line"].length > 24:
        near = any(dist(((w["p"][0][0] + w["p"][-1][0]) / 2, (w["p"][0][1] + w["p"][-1][1]) / 2), ((r["ax"][0][0] + r["ax"][-1][0]) / 2, (r["ax"][0][1] + r["ax"][-1][1]) / 2)) < r["L"] / 2 + 30 for r in table)
        if near: continue   # the table's own
        rec[i] = (min(255, int(w["line"].length)), True, []); tagged += 1
def varint(n):
    o = b""
    while n > 127: o += bytes([n & 127 | 128]); n >>= 7
    return o + bytes([n])
data = b"BPI1" + struct.pack("<I", len(rec)); last = 0
for i in sorted(rec):
    M, passes, at = rec[i]; data += varint(i - last) + bytes([min(127, len(at)) | (128 if passes else 0), min(255, M)]) + b"".join(struct.pack("<H", int(round(s * 2))) for s in at[:127]); last = i
open(OUT, "wb").write(data)
json.dump(rows, open(os.path.join(WORK, "piers.json"), "w"))
print(dict(stat), "tagged only:", tagged, "ways:", len(rec), "bytes:", len(data))
