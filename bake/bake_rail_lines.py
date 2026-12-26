#!/usr/bin/env python3
"""
Where the trains of bake_trains.py run: the railway tracks they use, from OSM (ODbL), as a small table, so that the game needs no national rail graph
(owner 2026-12-26, tasks/plan_20261226_trains.md). For every pattern of the timetable: which platform track at each station, and which tracks between them.

Rules: right-hand running on a double line (railway:preferred_direction where tagged, else the track with no other main track on its right), no turning
back on a switch, sidings only at stations where two trains would stand in each other, yards never. Stations outside the extract (Sweden): the train
runs on to the end of the track at the border, and the time there follows from the distance.

Prepare (read only, ~4 min each):
  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG rail.gpkg norway-latest.osm.pbf lines -where "other_tags LIKE '%\"railway\"=>%'" -gt 200000 -lco SPATIAL_INDEX=NO
  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG railp.gpkg norway-latest.osm.pbf points -where "other_tags LIKE '%\"railway\"=>%'" -gt 200000 -lco SPATIAL_INDEX=NO
python3 bake/bake_rail_lines.py --trains .../trains.bytes --lines rail.gpkg --points railp.gpkg --dtm .../dtm10.vrt --roads .../norway.gpkg --out .../rail.bytes [--report report.json]

Format (u = LEB128 varint, z = zigzag of it): "GRLN" 1 |
 links: u n, then per link: start z,z (0.25 m, from the last link's start), u points, first step z,z (0.25 m), then per point u along (2 m, the last point's 0.25 m) and z sideways (0.25 m)
   of the step before; u flags (1 siding, 2 electric) | u spans, per span u kind (1 bridge, 2 tunnel) u gap u length (m) | u crossings, per crossing u gap (m) u site |
   heights (rail_heights.py): u parts the link is divided in, then per knot u parts on z step (0.1 m), straight between them, until the last part
 sites (level crossings): u n, per site u kind (0 not known, 1 none, 2 lamps, 3 half barriers, 4 full barriers)
 ways on: per link and direction (0 against its points, 1 with them) u n, per way z (link - this link) * 2 + direction
 places: per station of the timetable u n, per track z (link - last link), u metres along it
 patterns, in the timetable's order: u stops kept (0: none in the country), u first stop kept, u tail before (links); then the way: u place * 2 + direction at the first stop and per
   next stop: u place * 2 + direction it arrives in, u 1 when the train turns round before it leaves (the last stop's: 0), and at every link with more than one way on the choice (u).
   A last or first stop abroad: place = number of the station's places, u metres past the end of the track instead.
 per trip of the patterns that run in the country (dispatch): z half minutes it is moved, u waits, per wait u stop (of those kept) u half minutes it stands there longer
"""
import argparse, bisect, collections, json, math, os, sys, zlib
import numpy as np
import shapely
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import rail_graph as G
import rail_heights

TAIL = 150                         # m of track past the first and last stop: a long train stands with its middle at the platform's


def uv(n, o):
    n = int(n); assert n >= 0
    while n > 127: o.append(n & 127 | 128); n >>= 7
    o.append(n)
def sv(n, o): n = int(n); uv(n * 2 if n >= 0 else -n * 2 - 1, o)


ACCEL, FAST, NEAR, DWELL = 0.9, 58.0, 45.0, 0.42     # m/s2, m/s, m/s between stations under 9 km apart, minutes: World/Trains/TrainTable.cs has the same
HEADWAY, MOST = 1.4, 8              # minutes between two trains one after the other; half minutes a train may be moved to keep it
WAIT, LATE = 12, 16                 # half minutes it may wait at one station for another one, and in all


def course(run, dwell, D):
    """Minutes of arriving and leaving at every stop, as the game has them (TrainTable.Times)."""
    r = [(0.0, 0.0)]; t = 0
    for k in range(1, len(run)):
        t += run[k]; a = t; t += dwell[k]; last = k == len(run) - 1; v = NEAR if D[k - 1] < 9000 else FAST
        can = r[-1][1] + (D[k - 1] / v + v / ACCEL if D[k - 1] >= v * v / ACCEL else 2 * math.sqrt(D[k - 1] / ACCEL)) / 60
        a = max(a if last else min(a, t - DWELL), can); r.append((a, a if last else max(t, a + DWELL)))
    return r


def when(D, T, x):
    """Minutes into a run of D metres in T minutes at which x metres are done (TrainTable.Run the other way round)."""
    T *= 60; q = (ACCEL * T) ** 2 - 4 * ACCEL * D
    if q < 0: return x / D * T / 60
    v = (ACCEL * T - math.sqrt(q)) / 2; up = v / ACCEL; d = v * up / 2
    return (math.sqrt(2 * x / ACCEL) if x < d else T - math.sqrt(max(0, 2 * (D - x) / ACCEL)) if x > D - d else x / v + up / 2) / 60


def dispatch(trips, ways):
    """
    trips [(pattern, start, days)], ways {pattern: [(link, direction, in, out, stop left last)] in minutes from the start} -> per trip [half minutes moved, stop, half minutes it waits
    there longer, stop, ...]. The timetable's whole minutes put trains inside each other on busy lines, and it does not say where trains pass on a single line. Each is moved as little as
    clears it, or waits at a station before the single track until the other one is by: HEADWAY behind another one, never on one track with one that comes the other way.
    """
    occ = collections.defaultdict(list); plan = [(0, ()) for _ in trips]
    def times(i, d, waits):
        p, t, m = trips[i]; t += d / 2; r = []
        for l, f, a, b, k in ways[p]:
            w = t + sum(h / 2 for s, h in waits if s <= k)
            if r and r[-1][0] == l and r[-1][1] == f: r[-1][3] = w + b
            else: r.append([l, f, w + a, w + b, k])
        return r
    def put(i, on):
        for l, f, a, b, _ in times(i, *plan[i]):
            e = (a, b, f, trips[i][2], i)
            if on: bisect.insort(occ[l], e)
            else: occ[l].remove(e)
    def clashes(i, d, waits, enough, where=None):
        m = trips[i][2]; n = 0
        for l, f, a, b, h in times(i, d, waits):
            o = occ[l]; k = bisect.bisect_left(o, (a - 45,))
            while k < len(o) and o[k][0] < b + HEADWAY:
                c, e, g, q, _ = o[k]; k += 1
                if not q & m or e < a - HEADWAY: continue
                if g != f:
                    if c < b + 0.25 and e > a - 0.25: n += 1; where is not None and where.append((h, e - a))
                elif not (c >= a + HEADWAY and e >= b + HEADWAY or a >= c + HEADWAY and b >= e + HEADWAY): n += 1
            if n > enough: return n
        return n
    order = sorted(range(len(trips)), key=lambda i: trips[i][1])
    for i in order: put(i, True)
    for turn in range(8):
        moved = left = 0
        for i in order:
            put(i, False); where = []; now = clashes(i, *plan[i], 9999, where); best = (now, plan[i])
            if now:
                for d in sorted(range(-MOST, MOST + 1), key=abs):
                    n = clashes(i, d, plan[i][1], best[0])
                    if n < best[0]: best = (n, (d, plan[i][1]))
                    if not best[0]: break
                if best[0] and turn > 0:
                    for h, late in where[:6]:
                        for s in range(h, max(0, h - 3), -1):
                            for more in (0, 1):
                                w = math.ceil((late + 0.4) * 2) + more
                                if not 0 < w <= WAIT: continue
                                waits = tuple(sorted({**dict(plan[i][1]), s: min(WAIT, dict(plan[i][1]).get(s, 0) + w)}.items()))
                                if sum(x for _, x in waits) > LATE: continue
                                n = clashes(i, plan[i][0], waits, best[0])
                                if n < best[0]: best = (n, (plan[i][0], waits))
            moved += best[1] != plan[i]; plan[i] = best[1]; left += best[0] > 0; put(i, True)
        print(f"dispatch {turn}: {moved} trips changed, {left} still meet another")
        if not moved and turn > 1: break
    return plan


def timetable(b):
    assert b[:5] == b"GTTT\x01"; i = 5
    def u():
        nonlocal i; s = v = 0
        while True:
            c = b[i]; i += 1; v |= (c & 127) << s; s += 7
            if c < 128: return v
    def z(): v = u(); return -(v + 1) // 2 if v & 1 else v // 2
    def t():
        nonlocal i; n = u(); s = b[i:i + n].decode(); i += n; return s
    st = []; la = lo = 0
    for _ in range(u()): n = t(); la += z(); lo += z(); st.append((n, la / 1e4, lo / 1e4))
    lines = [(t(), t(), t()) for _ in range(u())]; pats = []
    for _ in range(u()):
        l = u(); n = u(); s = [(u(), 0, 0)] + [(u(), u(), u()) for _ in range(n - 1)]; T = []; x = 0
        for _ in range(u()): x += u(); T.append((x, u()))
        pats.append((l, s, T))
    assert i == len(b); return st, lines, pats


def deep(spans, s, z, g, free, L):
    """The spans, and where the ground model does not know the line (built since): over 6 m under it is a tunnel, over 5 m above it a bridge."""
    out = [list(x) for x in spans]
    for k in np.flatnonzero(free & ((g - z > 6) | (z - g > 5))):
        out.append([2 if g[k] > z[k] else 1, max(0, s[k] - rail_heights.STEP * .6), min(L, s[k] + rail_heights.STEP * .6)])
    out.sort(key=lambda x: x[1]); r = []
    for x in out:
        if r and x[1] <= r[-1][2] + 0.5:
            if x[0] == r[-1][0] or x[2] <= r[-1][2]: r[-1][2] = max(r[-1][2], x[2]); continue
            x[1] = r[-1][2]
        r.append(x)
    return [tuple(x) for x in r]


def knots(s, z, tol=0.13):
    """Heights as straight pieces no further than tol from the fit."""
    k = [0]; i = 0; n = len(s)
    while i < n - 1:
        lo, hi, j, best = -9e9, 9e9, i + 1, i + 1
        while j < n:
            v = (z[j] - z[i]) / (s[j] - s[i])
            if lo <= v <= hi: best = j
            lo = max(lo, (z[j] - tol - z[i]) / (s[j] - s[i])); hi = min(hi, (z[j] + tol - z[i]) / (s[j] - s[i])); j += 1
            if lo > hi: break
        k.append(best); i = best
    return k


def simple(p, tol, q=0.25):
    """The points coded as (along, sideways) of the last step, and what the reader gets back."""
    p = np.array(shapely.LineString(p).simplify(tol).coords) / q; a = np.round(p[0]); e = np.round(p[1] - a)
    if not e.any(): e = np.array([1.0, 0.0])
    code = [e]; out = [a, a + e]; h = e / np.hypot(*e); a = a + e
    for i, v in enumerate(p[2:]):
        m = 1 if i == len(p) - 3 else 8   # the last point to 0.25 m: the next link begins there
        d = v - a; f = max(0, round((d @ h) / m)); g = round(d[1] * h[0] - d[0] * h[1])
        if f == 0 and g == 0 and m > 1: continue
        code.append((f, g)); s = h * f * m + np.array([-h[1], h[0]]) * g; a = a + s; out.append(a); h = s / np.hypot(*s) if s.any() else h
    return code, np.array(out) * q


def main():
    ap = argparse.ArgumentParser()
    for k in ("trains", "lines", "points", "out"): ap.add_argument("--" + k, required=True)
    ap.add_argument("--dtm", required=True); ap.add_argument("--roads", required=True); ap.add_argument("--report"); ap.add_argument("--tol", type=float, default=1.0); a = ap.parse_args()
    st, ln, P = timetable(open(a.trains, "rb").read())
    L, xy, cr = G.load(a.lines, a.points); G.sides(L); nx = G.turns(L); grid = G.Grid(L, want=lambda l: l.cls < 2)
    E, N = G.UTM.transform([s[2] for s in st], [s[1] for s in st])
    cand = []
    for k in range(len(st)):
        p = np.array([E[k], N[k]]); c = sorted((lambda r: (r[2], i, r[0]))(G.project(L[i], p)) for i in grid.near(p, 220))
        c = [x for x in c if x[0] < max(60, c[0][0] + 45) and x[0] < 220][:14]
        cand.append([(i, s) for d, i, s in c])
    abroad = [not c for c in cand]
    deg = collections.Counter(n for l in L for n in (l.a, l.b)); dead = [(l.i, 1 if deg[l.b] == 1 else 0) for l in L if l.cls == 0 and 1 in (deg[l.a], deg[l.b])]

    ways = {}
    def hop(sa, i, s, f, sb):
        k = (sa, i, f, sb)
        if k not in ways:
            d = math.dist((E[sa], N[sa]), (E[sb], N[sb]))
            ways[k] = G.reach(L, nx, i, s, f, [(l, q, j) for j, (l, q) in enumerate(cand[sb])], d * 2.2 + 90000)
        return ways[k]

    occ = {}
    def conflict(i, s, a, b, T, most=9):
        n = 0
        for m, t0, t1, q in occ[i]:
            if abs(q - s) > 260: continue
            for t, k in T:
                if m & k and any(t + a + sh < t1 and t + b + sh > t0 for sh in (-1440, 0, 1440)): n += 1; break
            if n >= most: break
        return n

    # ---- the tracks of every pattern: long-distance trains choose first, then the lines with most trains
    order = sorted(range(len(P)), key=lambda i: (ln[P[i][0]][0][0] != "F", -sum(x[1] for x in P[i][1]), i))
    # Twice: on a line of several tracks each then belongs to the direction most trains gave it the first time.
    for turn in (0, 1):
        occ = collections.defaultdict(list); plan = {}; bad = []; ways.clear()   # occ: link -> [(day mask, from, to, metres)]
        for pi in order:
            l, s, T = P[pi]; keep = [i for i, x in enumerate(s) if not abroad[x[0]]]
            if len(keep) < 2 or keep != list(range(keep[0], keep[-1] + 1)): plan[pi] = None; bad.append((ln[l][0], st[s[0][0]][0], st[s[-1][0]][0])); continue
            x0 = keep[0]; s = s[keep[0]:keep[-1] + 1]; t = [(0, 0)]
            for x in s[1:]: t.append((t[-1][1] + x[1], t[-1][1] + x[1] + x[2]))
            def here(si, k):
                i, q = cand[s[si][0]][k]; u, v = t[si]
                f = 0
                if len(cand[s[si][0]]) > 1:   # a loop on a single line: each direction its own track, the right one
                    p, d = L[i].at(q), L[i].dir(q)
                    for j, (m, q2) in enumerate(cand[s[si][0]]):
                        o = L[m].at(q2) - p; side = o[0] * d[1] - o[1] * d[0]
                        if j != k and abs(o @ d) < 30 and 3 < abs(side) < 14: f |= 1 if side > 0 else 2
                right[(si, k)] = f   # 1: a track to the right of the link's direction, 2: to its left
                return 900 * conflict(i, q, u - (10 if si == 0 else 1), v + (5 if si == len(s) - 1 else 1), T) + (150 if L[i].cls else 0)
            right = {}
            V = {(k, f): (here(0, k), None) for k in range(len(cand[s[0][0]])) for f in (0, 1)}; hist = [V]
            for si in range(1, len(s)):
                A0, B0 = s[si - 1][0], s[si][0]; W = {}; cs = [here(si, k) for k in range(len(cand[B0]))]
                for (k, f), (c, _) in V.items():
                    for f2 in ((f, 1 - f) if si > 1 else (f,)):
                        for (q, f3), o in hop(A0, *cand[A0][k], f2, B0).items():
                            v = c + o[0] + (4000 if f2 != f else 0) + cs[q] + (400 if si < len(s) - 1 and right[(si, q)] & (1 if f3 else 2) else 0)
                            if (q, f3) not in W or v < W[(q, f3)][0]: W[(q, f3)] = (v, (k, f, f2))
                assert W, ("no way", ln[l], st[A0], st[B0])
                V = W; hist.append(V)
            kf = min(V, key=lambda x: V[x][0]); ks = [kf]; fs = []
            for si in range(len(s) - 1, 0, -1):
                k, f, f2 = hist[si][ks[-1]][1]; fs.append((f2, ks[-1][1])); ks.append((k, f))
            ks = [k for k, f in ks[::-1]]; fs = fs[::-1]
            H = [hop(s[i][0], *cand[s[i][0]][ks[i]], fs[i][0], s[i + 1][0])[(ks[i + 1], fs[i][1])] for i in range(len(s) - 1)]
            plan[pi] = [x0, s, ks, fs, [h[2] for h in H], [h[1] for h in H]]
            for si, k in enumerate(ks):
                i, q = cand[s[si][0]][k]; u, v = t[si]
                for tt, m in T: occ[i].append((m, tt + u - (10 if si == 0 else 1), tt + v + (5 if si == len(s) - 1 else 1), q))
        use = collections.Counter()
        for pi, r in plan.items():
            if r:
                for h in r[4]:
                    for k, f in set(h): use[(k, f)] += len(P[pi][2])
        both = sum(min(use[(l.i, 0)], use[(l.i, 1)]) * l.len for l in L if max(l.left, l.right) > 0.3); print(f"turn {turn}: {both / 1000:.0f} train km against the other trains on lines of several tracks")
        for l in L:
            if max(l.left, l.right) > 0.3 and (use[(l.i, 0)] or use[(l.i, 1)]): l.way = 1 if use[(l.i, 1)] >= use[(l.i, 0)] else -1

    # ---- track past the ends: to the border for a train to or from Sweden, else room for the train
    def onward(i, s, f, most):
        path = [(i, f)]; m = (L[i].len - s) if f else s
        while m < most:
            n = nx[path[-1]]
            if not n: break
            g = min(n, key=lambda q: (L[q[0]].cls, -(L[path[-1][0]].dir(0 if not path[-1][1] else L[path[-1][0]].len, 8) @ L[q[0]].dir(0 if q[1] else L[q[0]].len, 8)) * (1 if path[-1][1] == q[1] else -1)))
            if g in path: break
            path.append(g); m += L[g[0]].len
        return path, m
    def border(pt, i, s, f):
        T = [(l, L[l].len - 0.5 if e else 0.5, j) for j, (l, e) in enumerate(dead) if np.hypot(*(L[l].at(L[l].len if e else 0) - pt)) < 90000]
        r = G.reach(L, nx, i, s, f, T, 80000); w = {}
        for (j, g), v in r.items():
            l, e = dead[j]
            if g == e: w[np.hypot(*(L[l].at(L[l].len if e else 0) - pt))] = v
        return (min(w), w[min(w)]) if w else None
    for pi, r in plan.items():
        if not r: continue
        x0, s, ks, fs, H, D = r; full = P[pi][1]; r += [None, None]
        for end in (0, 1):
            near = s[-1 if end else 0][0]; i, q = cand[near][ks[-1 if end else 0]]; f = fs[-1][1] if end else 1 - fs[0][0]; out = None
            j = x0 + len(s) if end else x0 - 1
            if 0 <= j < len(full):
                b = border(np.array([E[full[j][0]], N[full[j][0]]]), i, q, f)
                if b: out = (b[1][2], b[1][1], b[0] * 1.1, j)
            r[6 + end] = out or onward(i, q, f, TAIL) + (None, None)

    # ---- number the links in the order the trains meet them, cut those only a tail uses
    num = {}; mainuse = set(); trans = collections.defaultdict(set)
    def full_path(r):
        """[(link, direction)] of the whole run with its tails, and per stop where it stands: [legs], a leg ends where the train turns"""
        x0, s, ks, fs, H, D, T0, T1 = r; legs = []; cur = [(k, 1 - f) for k, f in T0[0][::-1]]
        for i, h in enumerate(H):
            if i and fs[i][0] != fs[i - 1][1]: legs.append(cur); cur = [h[0]]
            assert cur[-1] == h[0]; cur += h[1:]
        assert cur[-1] == T1[0][0]; cur += T1[0][1:]; legs.append(cur); return legs
    for pi in order:
        if plan[pi]:
            for h in plan[pi][4]:
                for k, f in h: num.setdefault(k, len(num)); mainuse.add(k)
    # turning trains need room past the platform too
    turnroom = {}
    for pi in order:
        r = plan[pi]
        if not r: continue
        x0, s, ks, fs, H, D, T0, T1 = r
        for t in (T0, T1):
            for k, f in t[0]: num.setdefault(k, len(num))
            if t[2] is not None: mainuse.update(k for k, f in t[0])
        for i in range(1, len(H)):
            if fs[i][0] != fs[i - 1][1]:
                q = cand[s[i][0]][ks[i]]; turnroom[(pi, i)] = (onward(*q, fs[i - 1][1], TAIL)[0], onward(*q, 1 - fs[i][0], TAIL)[0])
                for t in turnroom[(pi, i)]:
                    for k, f in t: num.setdefault(k, len(num))
    cut = {}
    for pi, r in plan.items():
        if not r: continue
        for t in [r[6], r[7]] + [x for i in range(len(r[1])) for x in turnroom.get((pi, i), ())and [(y, 0) for y in turnroom[(pi, i)]]]:
            for a0, b0 in zip(t[0], t[0][1:]): trans[a0].add(b0); trans[(b0[0], 1 - b0[1])].add((a0[0], 1 - a0[1]))
            for j, (k, f) in enumerate(t[0]):
                if k not in mainuse and j: cut.setdefault(k, set()).add(f)
        for h in r[4]:
            for a0, b0 in zip(h, h[1:]): trans[a0].add(b0)
    for k, e in cut.items():
        l = L[k]
        if len(e) != 1 or l.len < 260: continue
        if any(k == cand[s][j][0] for s in range(len(st)) for j in range(len(cand[s]))): continue
        f = e.pop(); keep = 200.0; lo, hi = (0, keep) if f else (l.len - keep, l.len)
        pts = [l.at(lo)] + [p for p, s in zip(l.p, l.s) if lo + .5 < s < hi - .5] + [l.at(hi)]
        l.p = np.array(pts); l.s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(l.p, axis=0).T))]); l.len = float(l.s[-1])
        l.spans = [(z, max(0, u - lo), min(l.len, v - lo)) for z, u, v in l.spans if v > lo and u < hi]; l.crossings = [(s - lo, n) for s, n in l.crossings if lo < s < hi]
    ids = sorted(num, key=num.get)

    # ---- level crossings: nodes within 25 m are one place
    nodes = sorted({n for k in ids for s, n in L[k].crossings}); site = {}; sites = []
    for n in nodes:
        for j, (c, m) in enumerate(sites):
            if np.hypot(*(xy[n] - c)) < 25: m.append(n); site[n] = j; break
        else: site[n] = len(sites); sites.append((xy[n], [n]))
    def kind(ns):
        k = 0
        for n in ns:
            t = cr[n]; b = t.get("crossing:barrier"); lamp = t.get("crossing:light")
            v = 0 if b is None and lamp is None else 4 if b and ("full" in b) else 3 if b and b not in ("no", "gate") else 2 if lamp == "yes" else 1
            k = max(k, v)
        return k

    fit = dict(zip(ids, rail_heights.fit([(L[k].at, L[k].len, L[k].spans, tuple(np.round(L[k].p[0], 2)), tuple(np.round(L[k].p[-1], 2))) for k in ids], a.dtm,
                                              roads=rail_heights.roads_under(a.roads, [(shapely.LineString(L[k].p), L[k].spans) for k in ids], a.dtm))))
    for k in ids: L[k].spans = deep(L[k].spans, *fit[k], L[k].len)

    # ---- write
    o = bytearray(b"GRLN\x01"); uv(len(ids), o); last = np.zeros(2); size = {}; off = []; pts = nk = 0; length = {}
    ptsof = {}
    for k in ids:
        l = L[k]; code, back = simple(l.p, a.tol); q = back[0] / 0.25; ptsof[k] = back
        sv(round(q[0] - last[0]), o); sv(round(q[1] - last[1]), o); last = np.round(q); uv(len(back), o); sv(code[0][0], o); sv(code[0][1], o); pts += len(back)
        for f, g in code[1:]: uv(f, o); sv(g, o)
        uv((1 if l.cls else 0) | (2 if l.electric else 0), o); length[k] = float(np.hypot(*np.diff(back, axis=0).T).sum())
        scale = length[k] / l.len; at = 0; uv(len(l.spans), o)
        for z, u, v in l.spans: u = round(u * scale); v = max(u + 1, round(v * scale)); uv(z, o); uv(max(0, u - at), o); uv(v - max(u, at), o); at = v
        at = 0; uv(len(l.crossings), o)
        for s, n in l.crossings: s = round(s * scale); uv(s - at, o); uv(site[n], o); at = s
        fs, fz = fit[k][0], fit[k][1]; kn = knots(fs, fz); uv(len(fs) - 1, o); at = hz = 0; nk += len(kn)
        for i in kn: h = round(fz[i] * 10); uv(i - at, o); sv(h - hz, o); at, hz = i, h
        line = shapely.LineString(back); off += [line.distance(shapely.Point(p)) for p in l.p]
    size["links"] = len(o); uv(len(sites), o)
    for c, ns in sites: uv(kind(ns), o)
    nxt = {(k, f): sorted(trans.get((k, f), ()), key=lambda q: (num[q[0]], q[1])) for k in ids for f in (0, 1)}
    for k in ids:
        for f in (0, 1):
            w = nxt[(k, f)]; uv(len(w), o)
            for q, g in w: d = num[q] - num[k]; uv((d * 2 if d >= 0 else -d * 2 - 1) * 2 + g, o)
    size["ways on"] = len(o); places = []
    for s in range(len(st)):
        used = sorted({r[2][i] for r in plan.values() if r for i in range(len(r[1])) if r[1][i][0] == s}); places.append({j: n for n, j in enumerate(used)}); uv(len(used), o); at = 0
        for j in used: k, q = cand[s][j]; sv(num[k] - at, o); at = num[k]; uv(round(q * length[k] / L[k].len), o)
    size["places"] = len(o); full = 0
    def walk(path, o):
        for x, y in zip(path, path[1:]):
            w = nxt[x]
            if len(w) > 1: uv(w.index(y), o)
    for pi in range(len(P)):
        r = plan[pi]
        if not r: uv(0, o); continue
        x0, s, ks, fs, H, D, T0, T1 = r
        uv(len(s), o); uv(x0, o)
        for t in (T0, T1):   # the tails: links, (metres past the track's end when it goes abroad) + 1, choices outwards from the stop
            uv(len(t[0]) - 1, o); uv(0 if t[2] is None else round(t[2]) + 1, o)
        p0 = places[s[0][0]][ks[0]]; uv(p0 * 2 + fs[0][0], o); walk(T0[0], o)
        for i, h in enumerate(H):
            turn = i + 1 < len(H) and fs[i + 1][0] != fs[i][1]
            uv(places[s[i + 1][0]][ks[i + 1]] * 2 + fs[i][1], o); uv(1 if turn else 0, o); uv(len(h) - 1, o); walk(h, o)
            if turn:
                for t in turnroom[(pi, i + 1)]: uv(len(t) - 1, o); walk(t, o)
        walk(T1[0], o); full += sum(D)
    size["patterns"] = len(o)
    ways_ = {}; trips = []
    for pi, r in plan.items():
        if not r: continue
        x0, s, ks, fs, H, D, T0, T1 = r; raw = P[pi][1]; c = course([0] + [x[1] for x in s[1:]], [0] + [x[2] for x in s[1:]], D); at0 = sum(x[1] + x[2] for x in raw[1:x0 + 1]); w = []
        for i, h in enumerate(H):
            q0, q1 = cand[s[i][0]][ks[i]][1], cand[s[i + 1][0]][ks[i + 1]][1]; x = 0; t0, T = c[i][1], c[i + 1][0] - c[i][1]
            for j, (k, f) in enumerate(h):
                a_ = (q0 if f else L[k].len - q0) if j == 0 else 0; b_ = (q1 if f else L[k].len - q1) if j == len(h) - 1 else L[k].len
                u = t0 + when(D[i], T, min(x, D[i])); x += b_ - a_; v = t0 + when(D[i], T, min(x, D[i]))
                w.append((k, f, at0 + u, at0 + v, i))
        ways_[pi] = w; trips += [(pi, t, m) for t, m in P[pi][2]]
    trips.sort(key=lambda t: t[0]); shift = dispatch(trips, ways_)
    if a.report: import pickle; pickle.dump((trips, ways_, shift, {k: (L[k].p, L[k].cls, L[k].left, L[k].right, L[k].spans, L[k].len) for w in ways_.values() for k, *_ in w}, [ln[p[0]][0] + ' ' + st[p[1][0][0]][0] + '-' + st[p[1][-1][0]][0] for p in P]), open(a.report + '.pkl', 'wb'))
    for d, waits in shift:   # (the first stop of the game's pattern is one earlier when the train comes from abroad)
        sv(d, o); uv(len(waits), o)
        for k, h in waits: uv(k, o); uv(h, o)
    size["moved"] = len(o); print("half minutes moved:", sorted(collections.Counter(abs(d) for d, w in shift).items()), "waits:", sum(len(w) for d, w in shift), "half minutes waited:", sorted(collections.Counter(sum(h for k, h in w) for d, w in shift if w).items())); open(a.out, "wb").write(o); off = np.array(off)
    print(f"{len(ids)} links, {sum(length.values()) / 1000:.0f} km of track, {pts} points, {nk} heights, {len(sites)} level crossings {sorted(collections.Counter(kind(n) for c, n in sites).items())}, kinds {collections.Counter(L[k].cls for k in ids)}")
    print(f"{len(o)} bytes, deflated {len(zlib.compress(bytes(o), 9))}; {size}; metres off OSM: 99 % {np.percentile(off, 99):.2f}, most {off.max():.2f}; not in the country: {bad}")
    abroad_ = [(ln[P[pi][0]][0], st[P[pi][1][0][0]][0], st[P[pi][1][-1][0]][0], round(t[2]), round(t[1])) for pi, r in plan.items() if r for t in (r[6], r[7]) if t[2] is not None]; print("over the border:", abroad_)
    if a.report:
        json.dump({"links": [{"w": L[k].ways, "cls": L[k].cls, "len": round(length[k], 1)} for k in ids],
                   "patterns": [None if not r else {"line": ln[P[pi][0]][0], "from": st[r[1][0][0]][0], "to": st[r[1][-1][0]][0], "metres": [round(d) for d in r[5]], "track": [num[cand[x[0]][k][0]] for x, k in zip(r[1], r[2])],
                                                              "first": [round(v, 2) for v in L[cand[r[1][0][0]][r[2][0]][0]].at(cand[r[1][0][0]][r[2][0]][1])], "last": [round(v, 2) for v in L[cand[r[1][-1][0]][r[2][-1]][0]].at(cand[r[1][-1][0]][r[2][-1]][1])]} for pi, r in ((pi, plan[pi]) for pi in range(len(P)))]}, open(a.report, "w"))


if __name__ == "__main__": main()
