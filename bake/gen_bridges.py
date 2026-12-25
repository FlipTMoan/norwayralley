#!/usr/bin/env python3
"""
Large bridges -> unity/Assets/_Rally/Runtime/Roads/BridgeTable.g.cs (package 1 of tasks/plan_20261223_tourist_sites.md, 2026-12-24).

Every road bridge of NVDB type 60 (Bru) with a superstructure of its own: suspension and cable-stayed from 60 m main span, arches and trusses
from 40 m, box girders built out from the piers (haunched) from 100 m. Statens vegvesen's Byggverkstype gives the kind, "Lengste spenn" the main
span; the axis is OSM's bridge way (the game's road runs on it), the road's heights are NVDB's surveyed ones (types 60, 825, 640), fitted by a
smooth curve. Tower and arch heights: KNOWN where a source gave them, else a rule by the span. Piers and towers are moved along the bridge off
roads, railways, paths and houses (OSM).

Input (in WORK, made by bake/bridges_input.py from local downloads; nothing is fetched): nvdb60.json, zpts.json, osm/bridges.json, match.json, obst_lines.json,
obst_houses.json.   Usage: python3 -I bake/gen_bridges.py WORK
"""
import json, math, os, re, subprocess, sys
import numpy as np
from shapely.geometry import Point, Polygon
from shapely.strtree import STRtree
WORK = sys.argv[1]
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from bridges_utm import utm33
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../unity/Assets/_Rally/Runtime/Roads/BridgeTable.g.cs")
SUSPENSION, CABLE, BOX, ARCH, TRUSS, PORTAL = range(6)
load = lambda n: json.load(open(os.path.join(WORK, n)))

# Checked entries (name -> what differs from the rule). top: tower tops, m a.s.l.; src: where the figure is from.
KNOWN = {
    "Hardangerbrua": dict(top=[200, 200], src="Wikipedia: 200 m"),
    "Hålogalandsbrua": dict(form=1, src="A towers"),
    "Askøybrua": dict(top=[152, 152], src="Wikipedia: pylons 152 m"),
    "Skarnsundbrua": dict(top=[152, 152], form=1, src="Structurae: pylons 152 m, A-shaped"),
    "Helgelandsbrua": dict(top=[127.5, 138], src="arkitekturguide.uit.no: 127.5 and 138 m"),
    "Grenlandsbrua": dict(top=[166], form=1, single=1, src="Structurae: one pylon, 166 m"),
    "Svinesundsbrua": dict(rise=30, span=247, src="Structurae: span 247 m, 30 m over the deck, 28 m wide with a 6.2 m gap"),
    "Stavanger Bybru": dict(single=1, form=1), "Nydalsbrua": dict(single=1), "Smålenene bru": dict(single=1), "Tana bru": dict(single=1),
    "Nordhordlandsbrua": dict(single=1, form=33, end=1, gap=113), "Farrisbrua": dict(towers=3), "Harpe": dict(towers=4, low=1), "Norgesporten": None,
    "Samelandsbrua": None, "Tromsøbrua": dict(twin_legs=1), "Bergsøysundbrua": dict(kind=TRUSS, ways=[753097042], form=32), "Kolomoen": None,
}

def dist(a, b): return math.hypot(a[0] - b[0], a[1] - b[1])
def length(L): return sum(dist(a, b) for a, b in zip(L, L[1:]))
def proj(p, L):
    """(distance, station, side) of p to the polyline L; past its ends the station runs on along the end segments."""
    best = (1e9, 0); s = 0; n = len(L) - 1
    for i, (a, b) in enumerate(zip(L, L[1:])):
        dx, dy = b[0] - a[0], b[1] - a[1]; l = math.hypot(dx, dy)
        if l < 1e-6: continue
        t = ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l / l
        t = max(-1e9 if i == 0 else 0, min(1e9 if i == n - 1 else 1, t))
        d = math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)
        if d < best[0]: best = (d, s + t * l)
        s += l
    return best
def at(L, s):
    for i, (a, b) in enumerate(zip(L, L[1:])):
        l = dist(a, b)
        if s <= l or i == len(L) - 2:
            t = s / max(l, 1e-9); d = ((b[0] - a[0]) / max(l, 1e-9), (b[1] - a[1]) / max(l, 1e-9))
            return (a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t), d
        s -= l
def chain(ways):
    """OSM ways joined end to end into lines (oneways apart)."""
    ways = [list(w) for w in ways]
    done = False
    while not done:
        done = True
        for i in range(len(ways)):
            for j in range(len(ways)):
                if i == j: continue
                a, b = ways[i], ways[j]
                for x, y in ((a, b), (a, b[::-1]), (a[::-1], b)):
                    if dist(x[-1], y[0]) < 0.5:
                        u, v = (x[-1][0] - x[-2][0], x[-1][1] - x[-2][1]), (y[1][0] - y[0][0], y[1][1] - y[0][1])
                        if u[0] * v[0] + u[1] * v[1] < 0.8 * math.hypot(*u) * math.hypot(*v): continue
                        ways = [w for k, w in enumerate(ways) if k not in (i, j)] + [x + y[1:]]; done = False; break
                if not done: break
            if not done: break
    return ways
def simplify(L, tol):
    if len(L) < 3: return L
    a, b = L[0], L[-1]; l = dist(a, b)
    d = [abs((p[0] - a[0]) * (b[1] - a[1]) - (p[1] - a[1]) * (b[0] - a[0])) / max(l, 1e-9) for p in L]
    k = max(range(len(L)), key=lambda i: d[i])
    return simplify(L[:k + 1], tol)[:-1] + simplify(L[k:], tol) if d[k] > tol else [a, b]

DTM = os.path.expanduser("~/rally-bake/work/dem/dtm10.vrt")
def water(ax, L):
    """The widest water under the axis (Kartverket's 10 m terrain model within 0.5 m of its lowest under the bridge): (from, to) in stations."""
    n = int(L // 5) + 1
    r = subprocess.run(["gdallocationinfo", "-valonly", "-geoloc", DTM], input="\n".join("%f %f" % at(ax, i * 5)[0] for i in range(n)), capture_output=True, text=True).stdout.split("\n")[:n]
    z = [float(v) if v.strip() else 1e9 for v in r]; m = min(z); best = (0, 0); i = 0
    while i < n:
        if z[i] < m + 0.5:
            j = i
            while j + 1 < n and z[j + 1] < m + 0.5: j += 1
            if (j - i) * 5 > best[1] - best[0]: best = (i * 5, j * 5)
            i = j
        i += 1
    return best

# --- heights: a uniform cubic B-spline (C2) through the surveyed points --------------------------------------------------------------------
def basis(t): return np.array([(1 - t) ** 3, 3 * t ** 3 - 6 * t * t + 4, -3 * t ** 3 + 3 * t * t + 3 * t + 1, t ** 3]) / 6
def fit(S, Z, L, coarse=1):
    n = int(max(2, min(26, round(L / 60 / coarse)))); step = L / n; A = []; y = []
    for s, z in zip(S, Z):
        u = min(max(s / step, 0), n - 1e-9); k = int(u); r = np.zeros(n + 3); r[k:k + 4] = basis(u - k); A.append(r); y.append(z)
    for k in range(n + 1):   # little second-difference weight, so gaps in the points are bridged smoothly
        r = np.zeros(n + 3); r[k:k + 3] = [1, -2, 1]; A.append(r * 0.15 * math.sqrt(max(1, len(S) / n))); y.append(0)
    c = np.linalg.lstsq(np.array(A), np.array(y), rcond=None)[0]
    return step, c
def spline(step, c, s):
    n = len(c) - 3; u = min(max(s / step, 0), n - 1e-9); k = int(u); return float(c[k:k + 4] @ basis(u - k))

B = {b["id"]: b for b in load("nvdb60.json")}; W = {w["id"]: w for w in load("osm/bridges.json")}
for w in W.values(): w["p"] = [utm33(*q) for q in w["ll"]]
Zp = {}
for e, n, z in load("zpts.json"): Zp.setdefault((int(e // 50), int(n // 50)), []).append((e, n, z))
def grid(items, cell=100):
    g = {}
    for a, b, h in items:
        for x in range(int((min(a[0], b[0]) - 12) // cell), int((max(a[0], b[0]) + 12) // cell) + 1):
            for y in range(int((min(a[1], b[1]) - 12) // cell), int((max(a[1], b[1]) + 12) // cell) + 1): g.setdefault((x, y), []).append((a, b, h))
    return g
HALF = {"motorway": 7, "trunk": 6.5, "primary": 6, "secondary": 5.5, "tertiary": 5, "rail": 3, "footway": 2, "path": 1.5, "cycleway": 2, "steps": 1.5}
lines = grid([(a, b, HALF.get(k, 4)) for k, p in load("obst_lines.json") if k != "proposed" for a, b in zip(p, p[1:])])
houses = [Polygon(p).buffer(0) for p in load("obst_houses.json") if len(p) > 3]; house_tree = STRtree(houses)
def segd(p, a, b):
    dx, dy = b[0] - a[0], b[1] - a[1]; l = dx * dx + dy * dy; t = 0 if l == 0 else max(0, min(1, ((p[0] - a[0]) * dx + (p[1] - a[1]) * dy) / l))
    return math.hypot(p[0] - a[0] - t * dx, p[1] - a[1] - t * dy)
TOUCH = 1.5   # a road this near the axis' end is the one that runs on to the bridge (two carriageways: half their distance more)
def clear(ax, s, half, r, legs=False):
    """Whether a foot of radius r stands free at station s, on the axis and out to ±half (legs: at ±half only). The road that runs on to the bridge is no obstacle."""
    (x, y), d = at(ax, s)
    for k in (-2, 2) if legs else range(-2, 3):
        o = half * k / 2; q = (x - d[1] * o, y + d[0] * o)
        for a, b, h in lines.get((int(q[0] // 100), int(q[1] // 100)), ()):
            if segd(q, a, b) < h + r and (h < 4 or min(segd(e, a, b) for e in (ax[0], ax[-1])) > TOUCH): return False
        if len(house_tree.query(Point(q).buffer(r + 0.5), predicate="intersects")): return False
    return True
def free(ax, s, half, r, reach, lo, hi):
    for k in range(0, int(reach / 2) + 1):
        for g in (1, -1):
            t = s + g * 2 * k
            if lo <= t <= hi and clear(ax, t, half, r): return t
    return None

# Ends that keep the height the deck had (from -previewBridgeSet all, 2026-12-25): the road behind them runs into another bridge, a junction or a tunnel
# too soon to climb to the survey; it became 10-44 % steep where it was 3-10 %.
KEEP = {("Loftesnesbrui", "west"), ("Sarpsbrua", "west"), ("Åbrua", "west"), ("Kallefoss I", "east"), ("Åmot", "west"),
        ("Askøybrua", "west"), ("Evanger V", "west"), ("Fetsund", "east"), ("Stavanger Bybru", "east"), ("Engøy", "east"), ("Brattsund", "east"), ("Uttianbrua", "east")}
WHOLE = {"Sandesund Øst", "Sandesund Vest", "Lepsøysundet", "Kvellandsbrua - Østgående"}   # with an end kept the deck or the road got steeper still: all of it as graded
def form_float(kn): return kn.get("form", 0) & 32
def code(b):
    m = re.search(r"\((\d+)\)", b["type"] or ""); return int(m[1]) if m else 0
def kind_of(b):
    c = code(b)
    if b["name"] == "Gamle Bybro": return PORTAL
    if 710 <= c < 740: return SUSPENSION
    if 740 <= c < 770: return CABLE
    if 400 <= c < 460: return BOX
    if 500 <= c < 580: return ARCH
    return TRUSS
rows, skipped = [], []
used = {}
match = [(B[i], w) for i, w in load("match.json")]
# A way belongs to the one bridge whose length it fits best (two parallel bridges with an NVDB object each).
for b, ws in match:
    for w in ws:
        P = [q[:2] for q in b["pts"]]; mid = at(W[w]["p"], length(W[w]["p"]) / 2)[0]
        d = proj(mid, P)[0]
        if w not in used or d < used[w][0]: used[w] = (d, b["id"])
for b, ws in match:
    name, c, span, L0 = b["name"], code(b), b["span"], b["L"]
    kn = KNOWN.get(name, {}); k = (kn or {}).get("kind", kind_of(b))
    if kn is None: skipped.append((name, "left as it is")); continue
    mine = [w for w in ws if used[w][1] == b["id"]]
    if "ways" in kn: mine = kn["ways"]
    if name == "Grenlandsbrua": mine = [26752013]   # closed while the new bridge beside it is built (OSM 2026-12: highway=construction): it stands, no road on it
    if name == "Gamle Svinesundsbrua": mine += [4780162]   # the Swedish half of it
    pts = [q[:2] for q in b["pts"]]
    if mine: chains = [x for x in chain([W[w]["p"] for w in mine]) if length(x) > 0.6 * min(L0, 1.2 * span)]
    elif length(pts) < 1.3 * L0 and length(pts) > 0.8 * L0 and name in ("Skodjebrua", "Kjekallevågen", "Vingnes", "Kolo"): chains = [pts]
    else: chains = []
    if not chains: skipped.append((name, "no OSM way")); continue
    chains.sort(key=lambda x: -length(x))
    sep = 0
    if len(chains) > 1:
        d = proj(at(chains[1], length(chains[1]) / 2)[0], chains[0])[0]
        if k in (CABLE,) or name == "Svinesundsbrua":   # one structure carries both carriageways: its axis runs between them
            other = chains[1]
            mid = []
            for i in range(int(length(chains[0]) // 10) + 1):
                p = at(chains[0], i * length(chains[0]) / (length(chains[0]) // 10))[0]
                dd, s = proj(p, other); q = at(other, min(max(s, 0), length(other)))[0]; mid.append(((p[0] + q[0]) / 2, (p[1] + q[1]) / 2))
            chains = [mid]; sep = d
    for ci, ax in enumerate(chains[:2]):
        # west to east, trimmed to where NVDB's bridge is when OSM's reaches past it
        if ci and length(ax) < 0.85 * length(chains[0]): continue
        if ax[0][0] > ax[-1][0]: ax = ax[::-1]
        L = length(ax)
        zs = []
        for p in b["pts"]:
            if len(p) > 2 and p[2] > -50:
                d, s = proj(p, ax)
                if d < 12 and -5 <= s <= L + 5: zs.append((s, p[2]))
        n60 = len(zs)
        near = {}
        for i in range(int(L // 25) + 2):
            q = at(ax, min(L, i * 25))[0]; g = (int(q[0] // 50), int(q[1] // 50))
            for x in range(-1, 2):
                for y in range(-1, 2): near.update({r[:2] + (r[2],): 1 for r in Zp.get((g[0] + x, g[1] + y), ())})
        extra = []
        for p in near:
            d, s = proj(p, ax)
            if d < 7 and -2 <= s <= L + 2: extra.append((s, p[2]))
        ref = sorted(z for _, z in zs)
        zs += extra
        if zs:   # another road under or over the bridge: drop what lies far under the upper envelope
            zs.sort(); S = np.array([s for s, _ in zs]); Z = np.array([z for _, z in zs]); keep = np.ones(len(zs), bool)
            for i in range(len(zs)):
                w = np.abs(S - S[i]) < 20; keep[i] = Z[i] > np.percentile(Z[w], 90) - 3.5
            S, Z = S[keep], Z[keep]
        span_ = max(np.diff(np.concatenate([[0], np.sort(S), [L]]))) if zs else 1e9
        if not zs: skipped.append((name, "no heights")); continue
        survey = len(S) >= 5 and span_ < 0.6 * L
        for limit, coarse in ((1.5, 1), (1.5, 2), (1.5, 4), (2.6, 1), (2.6, 3)):   # a stiffer curve where a gap in the points lets it swing
            S1, Z1 = S, Z
            for _ in range(12):   # points off the curve (another road's, a survey's slip) go one by one
                step, cz = fit(S1, Z1, L, coarse); e = np.abs(Z1 - [spline(step, cz, s) for s in S1]); res = float(e.max())
                if res < 0.8 or len(S1) < 8: break
                S1, Z1 = np.delete(S1, e.argmax()), np.delete(Z1, e.argmax())
            grade = max(abs(spline(step, cz, s + 5) - spline(step, cz, s)) / 5 for s in np.arange(0, L - 5, 5))
            if res < limit and grade < 0.1: break
        S, Z = S1, Z1
        if res > 2.6 or grade > 0.1 or not survey:   # no curve to trust: a straight line for the shape's measures, the road stays as graded
            if L > 200 or os.environ.get('V'): print('  nosurvey', name, 'res %.1f grade %.3f n %d gap %.0f of %.0f' % (res, grade, len(S), span_, L), [(round(x), round(z, 1)) for x, z in zip(S, Z)][::max(1, len(S) // 12)])
            survey = False; up = Z > Z.max() - 12; S, Z = S[up], Z[up]   # (Kvellandsbrua: the road in the valley under it)
            p = np.polyfit(S, Z, 1) if len(S) > 2 and np.ptp(S) > 0.5 * L else [0, float(np.median(Z))]
            if abs(p[0]) > 0.06: p = [0, float(np.median(Z))]
            step, cz = L / 2, np.array([p[0] * L / 2 * k + p[1] for k in (-1, 0, 1, 2, 3)]); res = 0; grade = abs(p[0])
        H = [spline(step, cz, s) for s in np.linspace(0, L, 101)]
        span = kn.get("span", span); span = min(span, L - 4) if k not in (SUSPENSION, CABLE) else min(span, L - 2)
        width = b["w"] or 8
        half = max(width / 2, sep / 2 + 5.7) if sep else max(width / 2 / (1 if len(chains) == 1 or k != BOX else 2 if width > 17 else 1), (width - 1.5) * 0.625 + 0.85 if width < 14 else 0)
        TOUCH = 1.5 + sep / 2
        # The main span's middle: the crest of the road, if it has one, else the middle.
        i = int(np.argmax(H)); crest = i / 100 * L
        c0 = crest if 0.25 < i / 100 < 0.75 and H[i] - max(min(H[0], H[-1]), H[i] - 9) > 0.8 else L / 2
        c0 = min(max(c0, span / 2 + 1), L - span / 2 - 1)
        r = 2.0 if k in (SUSPENSION, CABLE) else 1.6
        sup = None
        nt = kn.get("towers", 1 if kn.get("single") else 2)
        lone = None
        if k in (SUSPENSION, CABLE) and not kn.get("end"):
            wa, wb = water(ax, L)
            if nt == 2 and 0.5 * span < wb - wa < 1.15 * span: c0 = min(max((wa + wb) / 2, span / 2 + 1), L - span / 2 - 1)   # the towers stand on the shores
            if nt == 1 and wb - wa > 40:   # one pylon on the shore, the side where the span fits and the back span is the longer
                fits = [t for t, e in ((wa - 8, wa - 8 + span), (wb + 8, wb + 8 - span)) if -8 <= e <= L + 8 and 0 < t < L]
                if fits: lone = max(fits, key=lambda t: t if t == wa - 8 else L - t)
        def supports(cc):
            if nt == 1: return [L * 0.88 - 5 if kn.get("end") else lone + cc - c0 if lone else (cc - span / 2 if cc - span / 2 > L - cc - span / 2 else cc + span / 2)]
            if nt == 2: return [cc - span / 2, cc + span / 2]
            t0 = cc - span * (nt - 1) / 2; return [t0 + span * j for j in range(nt)]
        if k in (SUSPENSION, CABLE, BOX, ARCH):
            for shrink, q in [(f, q) for f in (0, 0.03, 0.06) for q in range(0, int(max(1, min(0.22 * span, 45)) // 2) + 1)]:   # the main span moved, then a little shorter
                for g in (1, -1):
                    cc = c0 + 2 * q * g; ss = supports(cc); ss = [s + (cc - s) * shrink for s in ss] if nt == 2 else ss
                    if ss[0] < 0.5 or ss[-1] > L - 0.5: continue
                    legs = k in (SUSPENSION, CABLE) or k == ARCH and 530 <= c < 540 and not sep
                    if all(clear(ax, s, half + 1.5 if legs else 1 if sep and k == ARCH else half * (0.6 if k == BOX else 0.95), 0.8 if sep and k == ARCH else r, legs) and (not legs or clear(ax, s, half + (2.4 if k == ARCH else 3.5), r, True)) for s in ss): sup = ss; break
                if sup: break
            if not sup: skipped.append((name, "no free place for a tower or main pier: stays an ordinary bridge")); continue
        elif k == TRUSS:
            m = max(1, int(L / span + 0.12)); m = min(m, 12); t0 = L / 2 - span * m / 2; sup = [t0 + span * j for j in range(m + 1)]
        else: sup = [L / 2 - span / 2, L / 2 + span / 2]   # Gamle Bybro: its two gates stand on the piers either side of the longest span
        # Approach spans.
        piers = []
        gap = {SUSPENSION: 45, CABLE: 45, BOX: max(30, min(60, span * 0.35)), ARCH: 25, TRUSS: 30, PORTAL: 20}[k]
        gap = kn.get("gap", gap)
        if name == "Tromsøbrua": gap = 25
        ends = [(0, sup[0]), (sup[-1], L)]
        if nt == 1 and k == CABLE:   # no pier in the span a single pylon carries
            left = kn.get("end") or lone is not None and lone == wb + 8
            ends = [(0, max(0, sup[0] - span)), (sup[0], L)] if left else [(0, sup[0]), (min(L, sup[0] + span), L)]
        for a, e in ends:
            lo, hi = a, e
            if k == BOX:   # the side span beside the main one is about 0.55 of it
                side = min(0.55 * span, e - a)
                if a == 0: hi = e - side
                else: lo = a + side
                if hi - lo > 12:
                    p = free(ax, hi if a == 0 else lo, half * 0.6, r, side * 0.25, 6, L - 6)
                    if p is not None: piers.append(p)
            if hi - lo < gap * 1.25: continue
            m = int(round((hi - lo) / gap))
            for j in range(1, m):
                p = free(ax, lo + (hi - lo) * j / m, half * 0.6, r, gap * 0.3, 6, L - 6)
                if p is not None: piers.append(p)
        if k == TRUSS:
            sup = [min(s, L - 0.1) for s in sup] if sup[0] >= 0 else [0, L - 0.1]
            for g in sorted(range(-10, 11), key=abs):   # moved along until no pier stands on something
                ss = [s + g * 0.015 * span for s in sup]
                if ss[0] >= 0 and ss[-1] <= L - 0.1 and all(s < 4 or s > L - 4 or clear(ax, s, half * 0.95, 1.2) for s in ss): break
            else: skipped.append((name, "no free place for its piers: stays an ordinary bridge")); continue
            sup = ss
        if k == TRUSS and form_float(kn): piers = []
        piers = sorted(p for p in piers if all(abs(p - s) > 8 for s in sup))
        # Tower tops: known, else sag = span / 10 over the road at midspan (suspension), 0.21 of the span over the road (two pylons).
        zat = lambda s: spline(step, cz, s)
        mid = (sup[0] + sup[-1]) / 2
        form = kn.get("form", 0)
        if k == SUSPENSION:
            tops = kn.get("top") or [round(zat(mid) + span * 0.1 + 2.5, 1)] * 2
            if 720 <= c < 730 and c % 10 in (2, 3, 4): form |= 2   # stiffening truss
        elif k == CABLE:
            f = 0.12 if kn.get("low") else 0.21 if nt == 2 else 0.33 if nt == 1 else 0.2
            tops = kn.get("top") or [round(zat(s) + span * f + 1.5, 1) for s in sup]
        elif k == ARCH:
            pos = 0 if c // 10 in (50, 51, 52, 56, 57) else 1 if c // 10 == 53 else 2
            form = pos | (4 if c % 10 in (3, 4) and b["mat"] == "Stål" else 0) | (8 if c % 10 == 8 else 0) | (16 if sep else 0)
            road = zat(mid)
            if pos == 0: tops = [round(road - 0.9, 1)]
            else: tops = [round(road + (kn.get("rise") or (span * (0.16 if pos == 2 else 0.12))), 1)]
        elif k == TRUSS: form = kn.get("form", 1 if 620 <= c < 630 or c in (633, 600) else 0); tops = [0]
        else: form = 1 if kn.get("twin_legs") else 0; tops = [0]
        if not survey or name in WHOLE: form |= 256
        for end, bit in ("west", 512), ("east", 1024):
            if (name, end) in KEEP: form |= bit if L >= 200 else 256   # too short to come up to the survey from there
        col = {"Tre": 0x6b543c, "Stein": 0x8c8a82}.get(b["mat"]) or (0x9aa3a0 if k == TRUSS or k == ARCH and b["mat"] == "Stål" else 0xaba89f)
        if k == PORTAL: col = 0x9c2f26
        src = "NVDB 60 %d (%s)" % (b["id"], (b["type"] or "").replace('"', "")) + ("; " + kn["src"] if "src" in kn else "")
        rows.append(dict(name=name + (" (2)" if ci else ""), id=b["id"], k=k, form=form, span=span, half=round(half, 2), sep=round(sep, 1), top=tops, sup=[round(s, 1) for s in sup], ax=simplify(ax, 0.6 if L < 400 else 1.0),
                         step=step, z=cz, piers=[round(p, 1) for p in piers], col=col, src=src, L=L, res=res, grade=grade, zmax=max(H), z0=H[0], z1=H[-1], year=b["year"]))
F = lambda v: ("%.2f" % v).rstrip("0").rstrip(".") + "f"
o = ["// Generated by bake/gen_bridges.py from NVDB (Statens vegvesen, NLOD) and OpenStreetMap (ODbL): do not edit by hand.", "using Unity.Mathematics;", "", "namespace Rally.Roads", "{", "    public static partial class BridgeTable", "    {",
     "        public static readonly BridgeSpec[] All =", "        {"]
for r in sorted(rows, key=lambda r: (r["k"], -r["span"])):
    e0, n0 = round(r["ax"][0][0], 1), round(r["ax"][0][1], 1)
    xy = ", ".join("%s, %s" % (F(p[0] - e0), F(p[1] - n0)) for p in r["ax"])
    arr = lambda a: "new[] { " + ", ".join(F(v) for v in a) + " }" if len(a) else "null"
    o.append('            new BridgeSpec("%s", BridgeKind.%s, %d, %s, %s, %s, new double2(%.1f, %.1f), new[] { %s }, %s, %s, %s, %s, %s, 0x%06x, "%s"),' % (
        r["name"], ["Suspension", "CableStayed", "Box", "Arch", "Truss", "Portal"][r["k"]], r["form"], F(r["span"]), F(r["half"]), F(r["sep"]), e0, n0, xy, F(r["step"]), arr(r["z"]), arr(r["sup"]), arr(r["top"]), arr(r["piers"]), r["col"], r["src"]))
o += ["        };", "    }", "}", ""]
open(OUT, "w").write("\n".join(o))
import collections
print(len(rows), collections.Counter(r["k"] for r in rows), os.path.getsize(OUT))
for r in rows:
    if r["res"] > 1.0 or r["grade"] > 0.09: print("  check", r["name"], "res %.1f grade %.3f L %.0f" % (r["res"], r["grade"], r["L"]))
print("  without a surveyed curve:", ", ".join(r["name"] for r in rows if r["form"] & 256))
for s in skipped: print("  left", *s)
json.dump([{k: (list(v) if hasattr(v, "__len__") and not isinstance(v, str) else v) for k, v in r.items()} for r in rows], open(os.path.join(WORK, "rows.json"), "w"), default=float)
