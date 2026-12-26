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


def fit(links, vrt, rounds=12):
    """links: [(p at s, metres, spans, node a, node b)] -> per link (metres, heights, what the ground says)"""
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
    A = sp.csr_matrix((D, (R, C)), shape=(row, n)); W = np.array(W); N = len(ii); I = sp.csr_matrix((np.ones(N), (np.arange(N), ii)), shape=(N, n))
    AtA = A.T @ sp.diags(W ** 2) @ A + sp.identity(n) * 1e-9; w = w0 / 0.8 ** 2; z = None
    for k in range(rounds):
        z = sla.spsolve((AtA + I.T @ sp.diags(w) @ I).tocsc(), I.T @ (w * g)); r = g - z[ii]
        c = max(1.5, 8 * 0.6 ** k); w = w0 / 0.8 ** 2 / (1 + (r / c) ** 2) ** 2
    out = []; at = 0
    for ids, s in zip(idx, S): out.append((s, z[ids], g[at:at + len(s)], w0[at:at + len(s)] > 0)); at += len(s)
    return out
