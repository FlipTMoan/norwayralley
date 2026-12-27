#!/usr/bin/env python3
"""
The surveyed road heights over ordinary bridges -> unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Heights.bytes (tasks/plan_20261226_road_laws.md, law 7; 2026-12-27).

NVDB's road lines (types 825 and 640, with heights) run along the OSM bridge ways the game draws. A way takes a line's heights when the line goes with it (within 15 m, 20 degrees) over nine tenths of it, and no other
line there says something else: where the deck's line and one of a road below or above it both lie within 15 m, go the same way and differ by more than 1 m, neither is taken. Lines that cross are told by their direction.
Input: WORK/osm/bridges.json (bridges_input.py), ~/rally-bake/raw/nvdb. Nothing is fetched.   Usage: python3 -I bake/gen_bridge_heights.py WORK [tubes]
With tubes: the tunnel ways of the OSM GeoPackage from NVDB 67 (Tunnelløp) -> Tubes.bytes, the same format. The map data's own 67 lines keep a point only where the plan bends: a straight undersea tunnel lost its dip (Nordkapptunnelen: -52 to -49 m, it goes under -170).
File: "BHI1", ways (uint32); per way by id: id - last id (varint), points (varint), per point metres from the way's first node (half metres, less the last one's, varint) and height (decimetres, less the last one's, zigzag varint).
"""
import collections, glob, gzip, json, math, os, struct, sys, multiprocessing as mp
import numpy as np
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bridges_utm import utm33, lonlat
RAW = os.path.expanduser("~/rally-bake/raw/nvdb"); OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Heights.bytes")
REACH, COS, COVER, APART, TOL = 15, math.cos(math.radians(20)), 0.9, 1.0, 0.1
DRIVE = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified', 'residential', 'service', 'living_street', 'motorway_link', 'trunk_link', 'primary_link', 'secondary_link', 'tertiary_link', 'road', 'busway'}

def lines(fn):
    """E, N, z, direction of points at most 4 m apart on every road line in use."""
    out = []
    try: d = json.loads(gzip.open(fn).read())
    except (OSError, ValueError): return np.zeros((0, 6))
    for o in d.get("objekter", []):
        w = o.get("geometri", {}).get("wkt", "")
        if not w.startswith("LINESTRING Z"): continue
        ref = (o.get("lokasjon", {}).get("vegsystemreferanser") or [{}])[0]; vs = ref.get("vegsystem", {})
        if vs.get("fase") != "V" or (ref.get("strekning") or {}).get("trafikantgruppe") == "G": continue
        P = np.array([p.split()[:3] for p in w[w.index("(") + 1:-1].split(",")], float)
        if len(P) < 2 or (P[:, 2] < -400).any() or (P[:, 2] == 0).any(): continue
        v = P[1:, :2] - P[:-1, :2]; l = np.hypot(*v.T)
        if (np.abs(P[1:, 2] - P[:-1, 2])[l > 0.5] > 0.25 * l[l > 0.5]).any(): continue
        for a, b, u, m in zip(P, P[1:], v, l):
            if m < 1e-3: continue
            n = max(1, math.ceil(m / 4))
            for k in range(n + 1): out.append((*(a + (b - a) * k / n), *(u / m), o["id"]))
    return np.array(out).reshape(-1, 6)

def simplify(s, z, tol):
    keep, todo = {0, len(s) - 1}, [(0, len(s) - 1)]
    while todo:
        a, b = todo.pop()
        if b - a < 2: continue
        d = np.abs(z[a + 1:b] - np.interp(s[a + 1:b], [s[a], s[b]], [z[a], z[b]])); k = int(np.argmax(d))
        if d[k] > tol: k += a + 1; keep.add(k); todo += [(a, k), (k, b)]
    return sorted(keep)
def varint(n):
    o = bytearray()
    while n > 127: o.append(n & 127 | 128); n >>= 7
    o.append(n); return bytes(o)
zigzag = lambda n: n * 2 if n >= 0 else -n * 2 - 1

def tunnels():
    import sqlite3
    out = []
    for i, hw, tn, g in sqlite3.connect("file:" + os.path.expanduser("~/rally-bake/work/osm/norway.gpkg") + "?mode=ro", uri=True).execute("select osm_id,highway,tunnel,geom from lines where highway is not null and tunnel is not null"):
        if hw not in DRIVE and hw != "track" or tn in ("no", "culvert", "building_passage", "covered", "avalanche_protector"): continue
        w = g[8 + [0, 32, 48, 48, 64][(g[3] >> 1) & 7]:]; out.append({"id": int(i), "hw": hw, "ll": [struct.unpack("<dd", w[9 + 16 * k:25 + 16 * k]) for k in range(struct.unpack("<I", w[5:9])[0])]})
    return out

if __name__ == "__main__":
    TUBES = "tubes" in sys.argv[2:]
    W = tunnels() if TUBES else [w for w in json.load(open(os.path.join(sys.argv[1], "osm/bridges.json"))) if w["hw"] in DRIVE and w["bridge"] not in ("no", "culvert")]
    if TUBES: OUT = OUT.replace("Heights", "Tubes"); TOL = 0.2; COVER = 0.6
    with mp.Pool(2) as p: R = np.concatenate(list(p.imap_unordered(lines, sorted(glob.glob(RAW + "/67/*.gz") if TUBES else glob.glob(RAW + "/825/*.gz") + glob.glob(RAW + "/640/*.gz")), 8)))
    T = cKDTree(R[:, :2]); print("ways", len(W), "points of road lines", len(R)); why = collections.Counter(); km = collections.Counter(); rec = {}; bad = []; off = {}
    for w in W:
        P = np.array([utm33(*q)[:2] for q in w["ll"]]); st = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))]); L = st[-1]
        if L < 4: why["under 4 m"] += 1; continue
        s = np.linspace(0, L, max(3, math.ceil(L / 4) + 1)); q = np.column_stack([np.interp(s, st, P[:, 0]), np.interp(s, st, P[:, 1])]); seg = np.clip(np.searchsorted(st, s, "right") - 1, 0, len(P) - 2)
        u = P[seg + 1] - P[seg]; u /= np.maximum(1e-9, np.hypot(*u.T))[:, None]; z = np.full(len(s), np.nan); two = 0
        if TUBES:
            # One surveyed tube along the way: the line that lies along most of it, nearest first; others only where that one has nothing and they join it.
            by = collections.defaultdict(dict)
            for i, near in enumerate(T.query_ball_point(q, REACH)):
                if not near: continue
                c = R[near]; c = c[(np.abs(c[:, 3:5] @ u[i]) > COS) & (np.abs((c[:, :2] - q[i]) @ u[i]) < 3)]
                for r in c:
                    d = math.hypot(r[0] - q[i][0], r[1] - q[i][1]); o = by[r[5]].get(i)
                    if o is None or d < o[0]: by[r[5]][i] = (d, r[2])
            for m in sorted(by.values(), key=lambda m: -(len(m) - sum(v[0] for v in m.values()) / REACH)):
                new = [i for i in m if np.isnan(z[i])]; had = np.flatnonzero(~np.isnan(z))
                if had.size and any(abs(m[i][1] - z[(k := had[np.argmin(np.abs(had - i))])]) > 1 + 0.12 * abs(s[i] - s[k]) for i in new): continue
                for i in new: z[i] = m[i][1]
                off[w["id"]] = max(off.get(w["id"], 0), sum(v[0] for v in m.values()) / len(m))
        for i, near in enumerate([] if TUBES else T.query_ball_point(q, REACH)):
            if not near: continue
            c = R[near]; c = c[np.abs(c[:, 3:5] @ u[i]) > COS]
            c = c[np.abs((c[:, :2] - q[i]) @ u[i]) < 3]   # beside this place, not ahead of it
            if len(c) == 0: continue
            if np.ptp(c[:, 2]) > APART + 0.3: two += 1; continue   # (0.3: the slope over the 3 m either way)
            z[i] = c[np.argmin(np.hypot(*(c[:, :2] - q[i]).T)), 2]
        have = ~np.isnan(z); ok = "two heights within 15 m" if two else "no line along it" if have.mean() < COVER else "taken"
        why[ok] += 1; km[ok] += L / 1000
        if ok != "taken": bad.append((ok, w["id"], w["hw"], L, q[len(q) // 2])); continue
        z = np.interp(s, s[have], z[have]); k = simplify(s, z, TOL); rec[w["id"]] = [(round(s[i] * 2), round(z[i] * 10)) for i in k]
    print(dict(why), {k: round(v, 1) for k, v in km.items()}, "km")
    # Two tunnel ways that meet more than 1 m apart took different tubes' lines: the one farther from its line goes, until all agree.
    if TUBES:
        at = collections.defaultdict(list); byid = {w["id"]: w for w in W}
        for i in rec: at[byid[i]["ll"][0]].append((i, 0)); at[byid[i]["ll"][-1]].append((i, -1))
        clash = True; gone = 0
        while clash:
            clash = collections.Counter()
            for l in at.values():
                l = [v for v in l if v[0] in rec]
                for a in range(len(l)):
                    for c in range(a):
                        if l[a][0] != l[c][0] and abs(rec[l[a][0]][l[a][1]][1] - rec[l[c][0]][l[c][1]][1]) > 10: clash[l[a][0]] += 1; clash[l[c][0]] += 1
            if clash: del rec[max(clash, key=lambda i: (clash[i], off[i]))]; gone += 1
        print("tunnel ways dropped where two met at different heights:", gone)
    # Bridges the national scan (unity/Tools/roadscan) found too low over a road with their line: the line is an older road's or the one below's.
    skip = os.path.join(os.path.dirname(os.path.abspath(__file__)), "bridge_heights_skip.txt")
    if not TUBES and os.path.exists(skip):
        for l in open(skip):
            if l.strip() and l[0] != "#": rec.pop(int(l.split()[0]), None)
    b = bytearray(b"BHI1" + struct.pack("<I", len(rec))); last = 0
    for i in sorted(rec):
        b += varint(i - last) + varint(len(rec[i])); last = i; ps = pz = 0
        for x, y in rec[i]: b += varint(x - ps) + varint(zigzag(y - pz)); ps, pz = x, y
    open(OUT, "wb").write(b); import zlib; print("points", sum(map(len, rec.values())), "file", len(b), "bytes, packed", len(zlib.compress(bytes(b), 9)))
    print("not taken for two heights, the longest:"); 
    for r in sorted((r for r in bad if r[0].startswith("two")), key=lambda r: -r[3])[:12]: lo, la = lonlat(*r[4]); print("  way %d %s %.0f m %.5f,%.5f" % (r[1], r[2], r[3], la, lo))
