#!/usr/bin/env python3
"""
The height of a railway track along its links (bake_rail_lines.py): Kartverket's DTM 10 read along the line and made as even as a railway is. One sparse least-squares fit over
all links together, so tracks meet at the same height at every switch: near the ground where the track lies on it, straight on over bridges and through tunnels (no ground
weight there), vertical curves as wide as a railway's. Ground that no track can follow (a stream under an unmapped culvert, the hill over a portal) loses its weight.
"""
import numpy as np
import scipy.sparse as sp
import scipy.sparse.linalg as sla

STEP = 20.0          # m between heights
CURVE = 0.06         # m: usual second difference over STEP (R = STEP^2 / CURVE = 6.7 km)
CLEAR = 12.0         # m past a bridge's or tunnel's end whose ground is not trusted (10 m cells)


def ground(vrt, xy):
    import rasterio
    from rasterio.windows import Window
    out = np.zeros(len(xy))
    with rasterio.open(vrt) as d:
        inv = ~d.transform; c, r = inv * (xy[:, 0], xy[:, 1]); c = np.asarray(c) - .5; r = np.asarray(r) - .5
        B = 512; key = (c // B).astype(int) * 100000 + (r // B).astype(int); order = np.argsort(key); cuts = np.flatnonzero(np.diff(key[order])) + 1
        for ix in np.split(order, cuts):
            c0, r0 = int(c[ix[0]] // B) * B, int(r[ix[0]] // B) * B
            a = d.read(1, window=Window(c0, r0, B + 2, B + 2)).astype(float); a[(a < -50) | (a > 3000)] = 0
            u = c[ix] - c0; v = r[ix] - r0; i = u.astype(int); j = v.astype(int); u -= i; v -= j
            out[ix] = (a[j, i] * (1 - u) + a[j, i + 1] * u) * (1 - v) + (a[j + 1, i] * (1 - u) + a[j + 1, i + 1] * u) * v
    return out


def roads_under(gpkg, lines, vrt):
    """The roads under the tracks' bridges: [(line index, metres along, the road's height there)]. lines: [(shapely line, spans)]. The height is the road's 20 and 30 m to each side: the
    10 m model knows no underpass, and the game's roads are graded over the same ground."""
    import sqlite3, struct, shapely, shapely.ops
    from pyproj import Transformer
    inv = Transformer.from_crs(25833, 4326, always_xy=True); fwd = Transformer.from_crs(4326, 25833, always_xy=True); br = []; cells = set()
    for k, (l, sp) in enumerate(lines):
        for kind, a, b in sp:
            if kind != 1 or b - a < 0.5: continue
            g = shapely.ops.substring(l, a, b); br.append((k, a, g))
            for s in np.arange(0, g.length + 1, 100):
                q = g.interpolate(s); lo, la = inv.transform(q.x, q.y); cells |= {(int(lo * 200) + x, int(la * 400) + y) for x in (-1, 0, 1) for y in (-1, 0, 1)}
    tree = shapely.STRtree([g for _, _, g in br]); found = []; pts = []
    for bridge, blob in sqlite3.connect(f"file:{gpkg}?mode=ro", uri=True).execute("select bridge, geom from lines where highway in ('motorway','trunk','primary','secondary','tertiary',"
            "'unclassified','residential','living_street','service','motorway_link','trunk_link','primary_link','secondary_link','tertiary_link')"):
        if bridge and bridge != "no" or (blob[3] >> 1) & 7 != 1: continue
        x0, x1, y0, y1 = struct.unpack("<4d", blob[8:40])
        if not any((x, y) in cells for x in range(int(x0 * 200), int(x1 * 200) + 1) for y in range(int(y0 * 400), int(y1 * 400) + 1)): continue
        l = shapely.transform(shapely.from_wkb(blob[40:]), lambda a: np.column_stack(fwd.transform(a[:, 0], a[:, 1])))
        for j in tree.query(l, "intersects"):
            x = l.intersection(br[j][2]).centroid; at = l.project(x); found.append((br[j][0], br[j][1] + br[j][2].project(x)))
            for d in (-30, -20, 20, 30): q = l.interpolate(min(l.length, max(0, at + d))); pts.append((q.x, q.y))
    h = np.median(ground(vrt, np.array(pts)).reshape(-1, 4), axis=1); return [(k, s, float(z)) for (k, s), z in zip(found, h)]


CLEARANCE, LIFT = 5.0, 2.2   # m from a road to the track over it; a track is lifted at most this for it


def fit(links, vrt, rounds=12, roads=()):
    """links: [(p at s, metres, spans, node a, node b)] -> per link (metres, heights, what the ground says). roads: roads_under."""
    nid = {}; idx = []; S = []; P = []; free = []; n = 0
    for at, L, spans, a, b in links:
        m = max(2, int(round(L / STEP)) + 1); s = np.linspace(0, L, m); ids = np.empty(m, int)
        for e, k in ((0, a), (-1, b)):
            if k not in nid: nid[k] = n; n += 1
            ids[e] = nid[k]
        if m > 2: ids[1:-1] = np.arange(n, n + m - 2); n += m - 2
        w = np.ones(m, bool)
        for z, u, v in spans: w &= ~((s > u - CLEAR) & (s < v + CLEAR))
        idx.append(ids); S.append(s); P.append(np.array([at(q) for q in s])); free.append(w)
    ii = np.concatenate(idx); g = ground(vrt, np.concatenate(P)); w0 = np.concatenate(free).astype(float)
    # second differences along links and across switches (each end with the straightest neighbour)
    R, C, D, W = [], [], [], []; row = 0; ends = {}
    for q, (ids, s) in enumerate(zip(idx, S)):
        h = s[1] - s[0]
        for k in range(1, len(ids) - 1): R += [row] * 3; C += [ids[k - 1], ids[k], ids[k + 1]]; D += [1, -2, 1]; W.append((STEP / h) ** 2 / CURVE); row += 1
        for e, k, near in ((0, 1, ids[0]), (-1, -2, ids[-1])):
            v = P[q][k] - P[q][e]; ends.setdefault(near, []).append((ids[k], v / max(1e-9, np.hypot(*v)), h))
    for near, l in ends.items():
        for x in range(len(l)):
            for y in range(x + 1, len(l)):
                if l[x][1] @ l[y][1] < -0.9:
                    hx, hy = max(l[x][2], 1), max(l[y][2], 1); t = 2 / (hx + hy)   # slope before and after
                    R += [row] * 3; C += [l[x][0], near, l[y][0]]; D += [1 / hx, -1 / hx - 1 / hy, 1 / hy]; W.append(t * STEP * STEP / CURVE); row += 1
    # tracks side by side (3 to 8 m) lie level with each other: 0.1 m
    cells = {}
    for q, (s, p) in enumerate(zip(S, P)):
        for k in range(len(s)): cells.setdefault((int(p[k][0] // 30), int(p[k][1] // 30)), []).append((q, k))
    for q, (s, p) in enumerate(zip(S, P)):
        for k in range(1, len(s) - 1):
            x, y = int(p[k][0] // 30), int(p[k][1] // 30); d = p[k + 1] - p[k - 1]; d = d / max(1e-9, np.hypot(*d)); done = set()
            for i in (-1, 0, 1):
                for j in (-1, 0, 1):
                    for q2, k2 in cells.get((x + i, y + j), ()):
                        if q2 <= q or q2 in done or k2 + 1 >= len(S[q2]): continue
                        a = P[q2][k2]; e = P[q2][k2 + 1] - a; L2 = e @ e; t = (p[k] - a) @ e / max(L2, 1e-9)
                        if not 0 <= t <= 1: continue
                        o = p[k] - a - e * t; w = np.hypot(*o)
                        if not 2.5 < w < 8 or abs(d @ e) < 0.97 * L2 ** 0.5 or free[q][k] != free[q2][k2]: continue
                        R += [row] * 3; C += [idx[q][k], idx[q2][k2], idx[q2][k2 + 1]]; D += [1, t - 1, -t]; W.append(1 / 0.1); row += 1; done.add(q2)
    A = sp.csr_matrix((D, (R, C)), shape=(row, n)); W = np.array(W); N = len(ii); I = sp.csr_matrix((np.ones(N), (np.arange(N), ii)), shape=(N, n))
    AtA = A.T @ sp.diags(W ** 2) @ A + sp.identity(n) * 1e-9; w = w0 / 0.8 ** 2; z = None
    for k in range(rounds):
        z = sla.spsolve((AtA + I.T @ sp.diags(w) @ I).tocsc(), I.T @ (w * g)); r = g - z[ii]
        c = max(1.5, 8 * 0.6 ** k); w = w0 / 0.8 ** 2 / (1 + (r / c) ** 2) ** 2
    if roads:   # room for a car under the bridges: the track is lifted a little where the ground model leaves none
        r, c, d, want = [], [], [], []
        for k, s, road in roads:
            j = min(len(S[k]) - 2, max(0, int(np.searchsorted(S[k], s)) - 1)); f = min(1, max(0, (s - S[k][j]) / (S[k][j + 1] - S[k][j]))); now = z[idx[k][j]] * (1 - f) + z[idx[k][j + 1]] * f
            if now < road + CLEARANCE: r += [len(want)] * 2; c += [idx[k][j], idx[k][j + 1]]; d += [1 - f, f]; want.append(min(road + CLEARANCE, now + LIFT) + 0.15)
        E = sp.csr_matrix((d, (r, c)), shape=(len(want), n)); lift = len(want)
        z = sla.spsolve((AtA + I.T @ sp.diags(w) @ I + E.T @ E * 60).tocsc(), I.T @ (w * g) + E.T @ np.array(want) * 60); left = np.array(want) - E @ z
        print(f"{len(roads)} roads under the bridges, the track lifted over {lift} (wanted height missed by more than 0.5 m at {(left > 0.5).sum()})")
    out = []; at = 0
    for ids, s in zip(idx, S): out.append((s, z[ids], g[at:at + len(s)], w0[at:at + len(s)] > 0)); at += len(s)
    return out
