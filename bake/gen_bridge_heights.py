#!/usr/bin/env python3
"""
The surveyed road heights over ordinary bridges -> unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Heights.bytes (tasks/plan_20261226_road_laws.md, law 7; 2026-12-27).

NVDB's road lines (types 825 and 640, with heights) run along the OSM bridge ways the game draws. A way takes a line's heights when the line goes with it (within 15 m, 20 degrees) over nine tenths of it, and no other
line there says something else: where the deck's line and one of a road below or above it both lie within 15 m, go the same way and differ by more than 1 m, neither is taken. Lines that cross are told by their direction.
Input: WORK/osm/bridges.json (bridges_input.py), ~/rally-bake/raw/nvdb. Nothing is fetched.   Usage: python3 -I bake/gen_bridge_heights.py WORK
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
    except (OSError, ValueError): return np.zeros((0, 5))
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
            for k in range(n + 1): out.append((*(a + (b - a) * k / n), *(u / m)))
    return np.array(out).reshape(-1, 5)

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

if __name__ == "__main__":
    W = [w for w in json.load(open(os.path.join(sys.argv[1], "osm/bridges.json"))) if w["hw"] in DRIVE and w["bridge"] not in ("no", "culvert")]
    with mp.Pool(2) as p: R = np.concatenate(list(p.imap_unordered(lines, sorted(glob.glob(RAW + "/825/*.gz") + glob.glob(RAW + "/640/*.gz")), 8)))
    T = cKDTree(R[:, :2]); print("bridge ways", len(W), "points of road lines", len(R)); why = collections.Counter(); km = collections.Counter(); rec = {}; bad = []
    for w in W:
        P = np.array([utm33(*q)[:2] for q in w["ll"]]); st = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(P, axis=0).T))]); L = st[-1]
        if L < 4: why["under 4 m"] += 1; continue
        s = np.linspace(0, L, max(3, math.ceil(L / 4) + 1)); q = np.column_stack([np.interp(s, st, P[:, 0]), np.interp(s, st, P[:, 1])]); seg = np.clip(np.searchsorted(st, s, "right") - 1, 0, len(P) - 2)
        u = P[seg + 1] - P[seg]; u /= np.maximum(1e-9, np.hypot(*u.T))[:, None]; z = np.full(len(s), np.nan); two = 0
        for i, near in enumerate(T.query_ball_point(q, REACH)):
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
    b = bytearray(b"BHI1" + struct.pack("<I", len(rec))); last = 0
    for i in sorted(rec):
        b += varint(i - last) + varint(len(rec[i])); last = i; ps = pz = 0
        for x, y in rec[i]: b += varint(x - ps) + varint(zigzag(y - pz)); ps, pz = x, y
    open(OUT, "wb").write(b); import zlib; print("points", sum(map(len, rec.values())), "file", len(b), "bytes, packed", len(zlib.compress(bytes(b), 9)))
    print("not taken for two heights, the longest:"); 
    for r in sorted((r for r in bad if r[0].startswith("two")), key=lambda r: -r[3])[:12]: lo, la = lonlat(*r[4]); print("  way %d %s %.0f m %.5f,%.5f" % (r[1], r[2], r[3], la, lo))
