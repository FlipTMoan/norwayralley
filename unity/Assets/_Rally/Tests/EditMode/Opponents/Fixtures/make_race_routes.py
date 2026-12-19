"""Makes race_routes.txt for OpponentTests (2026-12-19, tasks/plan_20261218_ai_opponents.md §8.1): three short real stage lines
for the AI driver, from local data only (nothing is downloaded):
  - the road: OSM ways by ref (the local Geofabrik extract as GeoPackage, ~/rally-bake/work/osm/norway.gpkg, ODbL), the shortest
    path between two points, resampled every 5 m in EPSG:25833, with each point's surface (OSM surface) and tunnel flag;
  - heights: the game's own terrain (~/rally-bake/data/dem, Kartverket DTM 10 at 20 m, NLOD) bilinear, straight through tunnels
    from portal to portal, then smoothed along the road (3 passes of a ±45 m mean, as StageRoute.AssignRoadY's grading).
  python3 -I make_race_routes.py [race_routes.txt]
"""
import math, os, sqlite3, sys, heapq
import numpy as np
from shapely import wkb
from pyproj import Transformer

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, *[".."] * 7))
sys.path.insert(0, os.path.join(REPO, "bake"))
import bake_terrain   # noqa: E402  (decode, CELL, SPACING)

GPKG = os.path.expanduser("~/rally-bake/work/osm/norway.gpkg")
DEM = os.path.expanduser("~/rally-bake/data/dem")
T = Transformer.from_crs(4326, 25833, always_xy=True)
STEP = 5.0

# name: (refs, start lat/lon, end lat/lon, carriageway half width (m), description)
ROUTES = {
    "gravel": (["258"], (61.9960, 7.5900), (61.9790, 7.5200), 2.5,
               "Fv258 Gamle Strynefjellsvegen (Strynsfjellvegen) west of Grotli: a twisty mountain gravel road"),
    "fjord": (["7"], (60.4713, 6.9311), (60.4506, 7.0953), 3.25,
              "Rv7 along Eidfjorden, Fossånatunnelen to Stiganestunnelen: a fjord road with tunnels"),
    "pass": (["63"], (62.4547, 7.6652), (62.4740, 7.6705), 2.75,
             "Fv63 Trollstigen down from Stigrøra to Isterdalen: a mountain pass with hairpins"),
}


def geom(blob):
    flags = blob[3]
    env = (flags >> 1) & 7
    n = {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[env]
    return wkb.loads(bytes(blob[8 + n:]))


def path(refs, a, b):
    box = (min(a[1], b[1]) - 0.05, min(a[0], b[0]) - 0.03, max(a[1], b[1]) + 0.05, max(a[0], b[0]) + 0.03)
    con = sqlite3.connect("file:" + GPKG + "?mode=ro", uri=True)
    q = "select geom, surface, tunnel from lines where highway is not null and (" + " or ".join("ref = ?" for _ in refs) + ")"
    adj = {}

    def key(c):
        return (round(c[0], 6), round(c[1], 6))
    for g, surface, tunnel in con.execute(q, refs):
        ls = geom(g)
        x0, y0, x1, y1 = ls.bounds
        if x1 < box[0] or x0 > box[2] or y1 < box[1] or y0 > box[3]:
            continue
        gravel = (surface or "") in ("gravel", "unpaved", "compacted", "fine_gravel", "dirt", "ground")
        tun = tunnel in ("yes", "building_passage")
        cs = list(ls.coords)
        for p, r in zip(cs, cs[1:]):
            P, Q = key(p), key(r)
            x0, y0 = T.transform(*P)
            x1, y1 = T.transform(*Q)
            d = math.hypot(x1 - x0, y1 - y0)
            adj.setdefault(P, []).append((Q, d, gravel, tun))
            adj.setdefault(Q, []).append((P, d, gravel, tun))
    nodes = list(adj)
    arr = np.array(nodes)

    def near(ll):
        return nodes[int(np.argmin((arr[:, 0] - ll[1]) ** 2 + ((arr[:, 1] - ll[0]) * 2) ** 2))]
    s, t = near(a), near(b)
    dist, prev, pq = {s: 0.0}, {}, [(0.0, s)]
    while pq:
        d, u = heapq.heappop(pq)
        if u == t:
            break
        if d > dist.get(u, 1e18):
            continue
        for v, w, gr, tu in adj[u]:
            nd = d + w
            if nd < dist.get(v, 1e18):
                dist[v] = nd
                prev[v] = (u, gr, tu)
                heapq.heappush(pq, (nd, v))
    seq, flags, u = [t], [], t
    while u != s:
        u, gr, tu = prev[u]
        seq.append(u)
        flags.append((gr, tu))
    seq.reverse()
    flags.reverse()
    return [T.transform(*p) for p in seq], flags


def resample(pts, flags):
    """Every STEP m along the polyline, each sample with its edge's (gravel, tunnel)."""
    out, s_next, s_acc = [], 0.0, 0.0
    for (p, q), f in zip(zip(pts, pts[1:]), flags):
        d = math.hypot(q[0] - p[0], q[1] - p[1])
        while s_next <= s_acc + d and d > 0:
            t = (s_next - s_acc) / d
            out.append((p[0] + (q[0] - p[0]) * t, p[1] + (q[1] - p[1]) * t, f[0], f[1]))
            s_next += STEP
        s_acc += d
    return out


cells = {}


def height(x, y):
    c = bake_terrain.CELL
    i, j = int(math.floor(x / c)), int(math.floor(y / c))
    if (i, j) not in cells:
        with open(os.path.join(DEM, f"{i}_{j}.gtdm"), "rb") as f:
            cells[(i, j)] = bake_terrain.decode(f.read())
    h = cells[(i, j)]
    n = h.shape[0]
    fx, fy = (x - c * i) / bake_terrain.SPACING, (y - c * j) / bake_terrain.SPACING
    c0, r0 = min(int(fx), n - 2), min(int(fy), n - 2)
    tx, ty = fx - c0, fy - r0
    return float((h[r0, c0] * (1 - tx) + h[r0, c0 + 1] * tx) * (1 - ty) + (h[r0 + 1, c0] * (1 - tx) + h[r0 + 1, c0 + 1] * tx) * ty)


def heights(samples):
    hs = [height(x, y) for x, y, _, _ in samples]
    tun = [s[3] for s in samples]
    i = 0
    while i < len(hs):   # straight through each tunnel from the last open sample to the next
        if not tun[i]:
            i += 1
            continue
        j = i
        while j < len(hs) and tun[j]:
            j += 1
        a, b = max(0, i - 1), min(len(hs) - 1, j)
        for k in range(i, j):
            hs[k] = hs[a] + (hs[b] - hs[a]) * (k - a) / max(1, b - a)
        i = j
    w = int(round(45 / STEP))
    for _ in range(3):
        hs = [sum(hs[max(0, k - w):k + w + 1]) / len(hs[max(0, k - w):k + w + 1]) for k in range(len(hs))]
    return hs


def main(out):
    lines = ["# Real stage lines for the AI opponents (OpponentTests), made 2026-12-19 by make_race_routes.py: OSM roads by ref",
             "# (the local Geofabrik extract, ODbL), shortest path, every 5 m in EPSG:25833 relative to 'origin'; heights from the game's",
             "# terrain (Kartverket DTM 10, NLOD) straight through tunnels and smoothed along the road. 'p dx dy height surface tunnel'",
             "# with surface A (asphalt) or G (gravel) and tunnel 0/1; 'half' is the carriageway's half width used for the corridor."]
    for name, (refs, a, b, half, desc) in ROUTES.items():
        pts, flags = path(refs, a, b)
        smp = resample(pts, flags)
        hs = heights(smp)
        ox, oy = round(smp[0][0]), round(smp[0][1])
        lines.append(f"route {name} {desc}")
        lines.append(f"half {half}")
        lines.append(f"origin {ox} {oy}")
        for (x, y, gr, tu), h in zip(smp, hs):
            lines.append(f"p {x - ox:.1f} {y - oy:.1f} {h:.1f} {'G' if gr else 'A'} {1 if tu else 0}")
        print(f"{name}: {len(smp) * STEP / 1000:.2f} km, {sum(1 for s in smp if s[2])} gravel / {sum(1 for s in smp if s[3])} tunnel samples, "
              f"heights {min(hs):.0f}..{max(hs):.0f} m", file=sys.stderr)
    with open(out, "w") as f:
        f.write("\n".join(lines) + "\n")


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) > 1 else os.path.join(HERE, "race_routes.txt"))
