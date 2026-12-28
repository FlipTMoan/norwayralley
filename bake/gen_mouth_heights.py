#!/usr/bin/env python3
"""
The surveyed road heights at tunnel mouths -> unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Mouths.bytes (tasks/plan_20261226_road_laws.md, step D; 2026-12-27).

At a mouth the 20 m terrain has the mountain, 3-18 m over the road, and the road outside followed it. From every end of a road tunnel the road that goes on straightest is walked for 200 m at most; NVDB's road lines (825, 640) along it
(8 m, 20 degrees) give its height. They count in full to where survey and terrain agree within 1 m, then fade over 50 m. No line at the mouth, or two that differ by more than 1 m: the mouth is left out.
Input: the OSM GeoPackage, ~/rally-bake/raw/nvdb, the terrain VRT. Nothing is fetched.   Usage: python3 -I bake/gen_mouth_heights.py
File: "MHI1", tunnel ways (uint32), road ways (uint32). Tunnel ways by id: id - last id (varint), 1 start | 2 end (byte), a height (int16, decimetres) for each. Road ways by id: id - last id, points (varints), per point its metres from the
way's first node (half metres, less the last one's, varint), height (int16, decimetres), weight (byte, 255 all).
"""
import collections, glob, gzip, json, math, os, sqlite3, struct, sys, multiprocessing as mp
import numpy as np, rasterio
from scipy.spatial import cKDTree
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bridges_utm import utm33, lonlat
HOME = os.path.expanduser("~/rally-bake"); OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../unity/Assets/_Rally/Runtime/Roads/Resources/Bridges/Mouths.bytes")
OUTWARD, FADE, REACH, COS, STEP = 200, 50, 8, math.cos(math.radians(20)), 4
DRIVE = {'motorway', 'trunk', 'primary', 'secondary', 'tertiary', 'unclassified', 'residential', 'service', 'living_street', 'motorway_link', 'trunk_link', 'primary_link', 'secondary_link', 'tertiary_link', 'road', 'busway', 'track'}
cells = set()

def lines(fn):
    out = []
    try: d = json.loads(gzip.open(fn).read())
    except (OSError, ValueError): return np.zeros((0, 5))
    for o in d.get("objekter", []):
        w = o.get("geometri", {}).get("wkt", "")
        if not w.startswith("LINESTRING Z"): continue
        ref = (o.get("lokasjon", {}).get("vegsystemreferanser") or [{}])[0]
        if ref.get("vegsystem", {}).get("fase") != "V" or (ref.get("strekning") or {}).get("trafikantgruppe") == "G": continue
        P = np.array([p.split()[:3] for p in w[w.index("(") + 1:-1].split(",")], float)
        if len(P) < 2 or (P[:, 2] < -400).any() or (P[:, 2] == 0).any(): continue
        v = P[1:, :2] - P[:-1, :2]; l = np.hypot(*v.T)
        for a, b, u, m in zip(P, P[1:], v, l):
            if m < 1e-3 or abs(b[2] - a[2]) > 0.25 * m + 0.2 or (int(a[0] // 100), int(a[1] // 100)) not in cells and (int(b[0] // 100), int(b[1] // 100)) not in cells: continue
            n = max(1, math.ceil(m / 2))
            for k in range(n + 1): out.append((*(a + (b - a) * k / n), *(u / m)))
    return np.array(out).reshape(-1, 5)
def thin(r):
    """Fewer points: within 0.1 m and 4 % of the weight of the line between those kept."""
    keep, todo = {0, len(r) - 1}, [(0, len(r) - 1)]; v = np.array([(x, z / 0.1, w / 10) for x, (z, w) in r], float)
    while todo:
        a, b = todo.pop()
        if b - a < 2: continue
        t = (v[a + 1:b, 0] - v[a, 0]) / max(1, v[b, 0] - v[a, 0]); d = np.abs(v[a + 1:b, 1:] - (v[a, 1:] + t[:, None] * (v[b, 1:] - v[a, 1:]))).max(1); k = int(np.argmax(d))
        if d[k] > 1: k += a + 1; keep.add(k); todo += [(a, k), (k, b)]
    return [r[k] for k in sorted(keep)]
def varint(n):
    o = bytearray()
    while n > 127: o.append(n & 127 | 128); n >>= 7
    o.append(n); return bytes(o)

if __name__ == "__main__":
    db = sqlite3.connect("file:" + HOME + "/work/osm/norway.gpkg?mode=ro", uri=True); W = {}; ends = collections.defaultdict(list)
    for i, hw, br, tn, g in db.execute("select osm_id,highway,bridge,tunnel,geom from lines where highway is not null"):
        if hw not in DRIVE: continue
        w = g[8 + [0, 32, 48, 48, 64][(g[3] >> 1) & 7]:]; n = struct.unpack("<I", w[5:9])[0]
        if n < 2: continue
        q = [struct.unpack("<dd", w[9 + 16 * k:25 + 16 * k]) for k in range(n)]
        tube = bool(tn) and tn not in ("no", "culvert", "building_passage", "covered", "avalanche_protector"); W[int(i)] = (hw, bool(br) and br != "no", tube, q); ends[q[0]].append((int(i), True)); ends[q[-1]].append((int(i), False))
    proj = {}
    def P(i):
        if i not in proj: proj[i] = np.array([utm33(*q)[:2] for q in W[i][3]])
        return proj[i]
    walks = []
    for i, (hw, br, tube, q) in W.items():
        if not tube: continue
        for start in (True, False):
            node = q[0] if start else q[-1]
            if any(W[j][2] for j, _ in ends[node] if j != i): continue   # goes on as a tunnel
            p = P(i); d = p[0] - p[1] if start else p[-1] - p[-2]; path = []; run = 0; at = node; seen = {i}
            while run < OUTWARD:
                best = None; d = d / max(1e-9, np.hypot(*d))
                for j, s in ends[at]:
                    if j in seen or W[j][2]: continue
                    r = P(j); u = r[1] - r[0] if s else r[-2] - r[-1]; c = d @ u / max(1e-9, np.hypot(*u))
                    if c > 0.8 and (best is None or c > best[0]): best = (c, j, s)
                if not best or W[best[1]][1]: break   # no road, or a bridge: the joints there have their own rule
                _, j, s = best; seen.add(j); r = P(j); l = float(np.hypot(*np.diff(r, axis=0).T).sum()); path.append((j, s, l)); run += l; at = W[j][3][-1] if s else W[j][3][0]; d = r[-1] - r[-2] if s else r[0] - r[1]
            if path: walks.append((i, start, path))
    # Stations out from each mouth.
    S = []
    for i, start, path in walks:
        s = []; o = 0
        for j, fwd, l in path:
            r = P(j); st = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(r, axis=0).T))]); k = np.arange(0, min(l, OUTWARD - o) + 1e-6, STEP)
            if l <= OUTWARD - o and l - k[-1] > 0.5: k = np.append(k, l)
            t = k if fwd else l - k; x, y = np.interp(t, st, r[:, 0]), np.interp(t, st, r[:, 1]); seg = np.clip(np.searchsorted(st, t, "right") - 1, 0, len(r) - 2); u = r[seg + 1] - r[seg]; u = u / np.maximum(1e-9, np.hypot(*u.T))[:, None]
            for a in range(len(k)): s.append((o + k[a], j, t[a], x[a], y[a], u[a][0], u[a][1]))
            o += l
            if o >= OUTWARD: break
        S.append(s)
        for v in s:
            for a in (-1, 0, 1):
                for b in (-1, 0, 1): cells.add((int(v[3] // 100) + a, int(v[4] // 100) + b))
    print("mouths with a road", len(walks), "of", sum(w[2] for w in W.values()), "tunnel ways", flush=True)
    with mp.Pool(2) as pool: R = np.concatenate(list(pool.imap_unordered(lines, sorted(glob.glob(HOME + "/raw/nvdb/825/*.gz") + glob.glob(HOME + "/raw/nvdb/640/*.gz")), 8)))
    T = cKDTree(R[:, :2]); dem = rasterio.open(HOME + "/work/dem/dtm10.vrt"); why = collections.Counter(); tubes = collections.defaultdict(dict); roads = collections.defaultdict(dict); off = []; far = []
    out = [l.split()[:2] for l in open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "mouths_left_out.txt")) if l[0] != "#"]; out = np.array([(*utm33(*map(float, p.split(",")[::-1]))[:2], float(r)) for p, r in out])
    for (i, start, path), s in zip(walks, S):
        if (np.hypot(*(out[:, :2] - np.array(s[0][3:5])).T) < out[:, 2]).any(): why["left out by the list"] += 1; continue
        z = []
        for v in s:
            c = R[T.query_ball_point(v[3:5], REACH)]; c = c[np.abs(c[:, 3:5] @ np.array(v[5:7])) > COS] if len(c) else c; c = c[np.abs((c[:, :2] - np.array(v[3:5])) @ np.array(v[5:7])) < 2] if len(c) else c
            z.append(float("nan") if len(c) == 0 or np.ptp(c[:, 2]) > 1.2 else float(c[np.argmin(np.hypot(*(c[:, :2] - np.array(v[3:5])).T)), 2]))
        z = np.array(z); d = np.array([v[0] for v in s]); first = np.flatnonzero(~np.isnan(z))
        if len(first) == 0 or d[first[0]] > 8: why["no line at the mouth, or two"] += 1; continue
        gap = np.flatnonzero(np.isnan(z)); end = len(z)   # up to the first hole over 12 m
        have = ~np.isnan(z); idx = np.flatnonzero(have)
        for a, b in zip(idx, idx[1:]):
            if d[b] - d[a] > 12 or abs(z[b] - z[a]) > 0.2 * (d[b] - d[a]) + 0.3: end = a + 1; break
        else: end = idx[-1] + 1
        z = np.interp(d[:end], d[have], z[have]); d = d[:end]; g = np.array([float(v[0]) for v in dem.sample([(v[3], v[4]) for v in s[:end]])]); miss = z - g
        agree = [k for k in range(len(d)) if d[k] >= 10 and np.all(np.abs(miss[k:k + 3]) < 1)]; full = min(d[agree[0]] if agree else 1e9, max(10.0, d[-1] - FADE), OUTWARD - FADE)
        if d[-1] < 15: why["surveyed for less than 15 m"] += 1; continue
        why["taken"] += 1; off.append(-miss[0]); far.append(full); tubes[i]["s" if start else "e"] = z[0]; fade = min(FADE, max(1e-3, d[-1] - full))
        for k, v in enumerate(s[:end]):
            w = 1 - min(1, max(0, (d[k] - full) / fade)); w = w * w * (3 - 2 * w)
            old = roads[v[1]].get(round(v[2] * 2)); new = (z[k], round(255 * w))
            if old is None or new[1] > old[1]: roads[v[1]][round(v[2] * 2)] = new
    off = np.array(off); print(dict(why)); print("terrain over the road at the mouth: median %.1f m, over 1 m %d, over 3 m %d, over 8 m %d, under by 1 m %d; counts in full for %.0f m (median)" % (np.median(off), (off > 1).sum(), (off > 3).sum(), (off > 8).sum(), (off < -1).sum(), np.median(far)))
    b = bytearray(b"MHI1" + struct.pack("<II", len(tubes), len(roads))); last = 0
    for i in sorted(tubes):
        t = tubes[i]; b += varint(i - last) + bytes([("s" in t) + 2 * ("e" in t)]); last = i
        for e in "se":
            if e in t: b += struct.pack("<h", round(t[e] * 10))
    last = 0
    for i in sorted(roads):
        r = thin(sorted(roads[i].items())); b += varint(i - last) + varint(len(r)); last = i; ps = 0
        for x, (z, w) in r: b += varint(x - ps) + struct.pack("<hB", round(z * 10), w); ps = x
    open(OUT, "wb").write(b); import zlib; print("tunnel ways", len(tubes), "road ways", len(roads), "file", len(b), "bytes, packed", len(zlib.compress(bytes(b), 9)))
