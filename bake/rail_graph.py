#!/usr/bin/env python3
"""
The railways of the OSM extract as a graph a train can run on (bake_rail_lines.py): links between switches and ends in EPSG:25833, and the
ways a train may go on from one to the next (no turning back on a switch). Prepared with ogr2ogr (see bake_rail_lines.py).
"""
import collections, heapq, math, re, sqlite3, struct
import numpy as np
from pyproj import Transformer

_H = re.compile(r'"((?:[^"\\]|\\.)*)"=>"((?:[^"\\]|\\.)*)"')
UTM = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)


def tags(s): return dict(_H.findall(s or ""))


def wkb(g): return g[8 + [0, 32, 48, 48, 64][(g[3] >> 1) & 7]:]


class Link:
    __slots__ = ("i", "a", "b", "p", "s", "len", "cls", "pref", "right", "left", "spans", "ways", "electric", "crossings", "way", "kmh", "loop")
    # a, b end nodes; p points; s metres along; cls 0 main 1 siding 2 crossover 3 spur, yard; pref +1 / -1 / 0; right/left: share with a main track on that side
    # way: +1 / -1 the direction most trains use on a line of several tracks (bake_rail_lines.py), 0 any; loop: a passing loop on a single line, one track per direction
    # spans [(kind 1 bridge 2 tunnel, from, to)]; crossings [(s, node)]

    def at(self, s):
        k = max(0, min(len(self.s) - 2, int(np.searchsorted(self.s, s, "right")) - 1)); d = self.s[k + 1] - self.s[k]
        f = 0 if d < 1e-9 else (s - self.s[k]) / d
        return self.p[k] + (self.p[k + 1] - self.p[k]) * f

    def dir(self, s, r=6.0):
        v = self.at(min(self.len, s + r)) - self.at(max(0, s - r)); return v / max(1e-9, np.hypot(*v))


def load(lines, points):
    db = sqlite3.connect(f"file:{lines}?mode=ro", uri=True); ways = []
    for wid, name, br, tn, ms, ot, g in db.execute("select osm_id, name, bridge, tunnel, maxspeed, other_tags, geom from lines order by cast(osm_id as integer)"):
        t = tags(ot)
        if t.get("railway") != "rail" or t.get("usage") in ("tourism", "industrial", "military", "test") or t.get("railway:preserved") == "yes": continue
        w = wkb(g); n = struct.unpack("<I", w[5:9])[0]; ll = [struct.unpack("<dd", w[9 + 16 * i:25 + 16 * i]) for i in range(n)]
        sv = t.get("service"); cls = {None: 0, "siding": 1, "crossover": 2}.get(sv, 3)
        pref = {"forward": 1, "backward": -1}.get(t.get("railway:preferred_direction"), 0)
        kind = 2 if tn and tn != "no" else 1 if br and br != "no" else 0
        ways.append((int(wid), ll, cls, pref, kind, t.get("electrified"), ms))
    key = {}; pos = []
    def node(q):
        k = (round(q[0] * 1e7), round(q[1] * 1e7))
        if k not in key: key[k] = len(pos); pos.append(q)
        return key[k]
    W = [(w[0], [node(q) for q in w[1]]) + w[2:] for w in ways]
    e, n = UTM.transform([q[0] for q in pos], [q[1] for q in pos]); xy = np.column_stack([e, n])
    cross = {}
    for ot, g in sqlite3.connect(f"file:{points}?mode=ro", uri=True).execute("select other_tags, geom from points"):
        t = tags(ot); w = wkb(g); q = struct.unpack("<dd", w[5:21]); k = (round(q[0] * 1e7), round(q[1] * 1e7))
        if k in key and t.get("railway") == "level_crossing": cross[key[k]] = t
    deg = collections.Counter(); attr = {}; brk = set()
    for wid, ns, cls, pref, kind, el, ms in W:
        for a in ns[:-1]: deg[a] += 1
        for a in ns[1:]: deg[a] += 1
        for a in (ns[0], ns[-1]):
            if attr.setdefault(a, cls) != cls: brk.add(a)
    stop = {a for a in deg if deg[a] != 2} | brk
    # ways cut at stops, then joined through nodes of degree two
    pieces = []; ends = collections.defaultdict(list)
    for wid, ns, cls, pref, kind, el, ms in W:
        i = 0
        for j in range(1, len(ns)):
            if j == len(ns) - 1 or ns[j] in stop: pieces.append([ns[i:j + 1], cls, pref, kind, wid, el, ms]); i = j
    for k, p in enumerate(pieces): ends[p[0][0]].append((k, 0)); ends[p[0][-1]].append((k, 1))
    used = [False] * len(pieces); links = []
    def grow(k, end):
        out = [(k, end)]   # (piece, leaves through end)
        while True:
            k, e = out[-1]; a = pieces[k][0][-1 if e else 0]
            if a in stop: return out
            nx = [(q, z) for q, z in ends[a] if not (q == k and z == (1 if e else 0))]
            if len(nx) != 1 or nx[0][0] == out[0][0]: return out
            q, z = nx[0]; out.append((q, 0 if z else 1))
    for k0 in range(len(pieces)):
        if used[k0]: continue
        back = grow(k0, 0); chain = [(k, 1 - e) for k, e in reversed(back[1:])] + grow(k0, 1)
        l = Link(); ns = []; l.spans = []; l.ways = []; pr = 0; el = 0; kmh = 0
        for k, e in chain:
            used[k] = True; q = pieces[k][0] if e else pieces[k][0][::-1]
            f = len(ns) - 1 if ns else 0; ns += q if not ns else q[1:]
            if pieces[k][3]: l.spans.append((pieces[k][3], f, len(ns) - 1))
            pr += pieces[k][2] * (1 if e else -1); m = pieces[k][3 + 3]; kmh += (float(m) if m and m.isdigit() else 80) * (len(q) - 1); l.ways.append(pieces[k][4]); el += pieces[k][5] not in (None, "no")
        l.i = len(links); l.a, l.b = ns[0], ns[-1]; l.p = xy[ns]; l.cls = pieces[k0][1]; l.pref = (pr > 0) - (pr < 0); l.electric = el * 2 >= len(chain); l.kmh = kmh / max(1, len(ns) - 1)
        l.s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(l.p, axis=0).T))]); l.len = float(l.s[-1]); l.right = l.left = l.way = 0; l.loop = False
        sp = []
        for kind, i, j in l.spans:
            a, b = float(l.s[i]), float(l.s[j])
            if sp and sp[-1][0] == kind and a - sp[-1][2] < 1: sp[-1] = (kind, sp[-1][1], b)
            else: sp.append((kind, a, b))
        l.spans = sp; l.crossings = [(float(l.s[i]), n) for i, n in enumerate(ns) if n in cross]
        if l.len > 0.5: l.i = len(links); links.append(l)
    return links, xy, cross


class Grid:
    """Points every step metres along the links, by cell."""
    def __init__(self, links, step=20, cell=50, want=lambda l: True):
        self.c = cell; self.g = collections.defaultdict(list); self.links = links
        for l in links:
            if not want(l): continue
            for s in np.arange(min(step, l.len) / 2, l.len, step):
                p = l.at(s); self.g[(int(p[0] // cell), int(p[1] // cell))].append((l.i, float(s)))

    def near(self, p, r):
        n = int(r // self.c) + 1; cx, cy = int(p[0] // self.c), int(p[1] // self.c); out = set()
        for i in range(-n, n + 1):
            for j in range(-n, n + 1): out.update(k for k, s in self.g.get((cx + i, cy + j), ()))
        return out


def project(l, p):
    """(metres along, metres to the right of the link's direction) of the link's nearest point."""
    a = l.p[:-1]; d = l.p[1:] - a; L2 = np.maximum((d * d).sum(1), 1e-12); t = np.clip(((p - a) * d).sum(1) / L2, 0, 1)
    c = a + d * t[:, None]; r = p - c; k = int(np.argmin((r * r).sum(1))); L = math.sqrt(L2[k])
    return float(l.s[k] + t[k] * L), float((r[k][0] * d[k][1] - r[k][1] * d[k][0]) / L), float(np.hypot(*r[k]))


def sides(links):
    """Which links have another main track beside them, and on which side (3 to 9 m): a double line."""
    g = Grid(links, want=lambda l: l.cls == 0)
    for l in links:
        if l.cls != 0: continue
        S = np.arange(min(40, l.len) / 2, l.len, 40); R = L = 0
        for s in S:
            p = l.at(s); d = l.dir(s); r = le = False
            for k in g.near(p, 12):
                if k == l.i: continue
                m = links[k]; ms, off, dist = project(m, p)
                if not 2.5 < dist < 9 or ms < 1 or ms > m.len - 1: continue
                q = m.at(ms) - p; v = m.dir(ms)
                if abs(v @ d) < 0.97: continue
                if q[0] * d[1] - q[1] * d[0] > 0: r = True
                else: le = True
            R += r; L += le
        l.right = R / len(S); l.left = L / len(S)


def turns(links):
    """next[(link, forward)] -> [(link, forward)] a train can run on to."""
    at = collections.defaultdict(list)
    def lead(l, end):   # direction pointing out of the link at that end
        return -l.dir(0, 8) if end == 0 else l.dir(l.len, 8)
    D = {}
    for l in links: D[(l.i, 0)] = lead(l, 0); D[(l.i, 1)] = lead(l, 1); at[l.a].append((l.i, 0)); at[l.b].append((l.i, 1))
    nx = {}
    for l in links:
        for f in (0, 1):   # f 1: runs a to b, leaves at b
            n = l.b if f else l.a; out = D[(l.i, f)]
            nx[(l.i, f)] = [(k, 1 - e) for k, e in at[n] if not (k == l.i and e == f) and out @ -D[(k, e)] > 0.7]
    return nx


def loops(links, nx):
    """Passing loops on single lines: a siding beside the main track that a train can take instead of it. Each of the two belongs to one direction, the right one: trains that meet
    there are on different tracks, and one can wait for the other."""
    g = Grid(links, want=lambda l: l.cls == 1); n = 0
    def round_(m, f, by):   # from the links before m on to one after it without m, over the siding
        ends = set(nx[(m, f)])
        if not ends: return False
        todo = [((k, 1 - e), 0.0, False) for k, e in nx[(m, 1 - f)]]; seen = set()
        while todo:
            st, d, on = todo.pop()
            if (st, on) in seen or d > 2 * links[m].len + 900: continue
            seen.add((st, on))
            for q in nx[st]:
                if q[0] == m: continue
                w = on or q[0] == by
                if w and q in ends: return True
                todo.append((q, d + links[q[0]].len, w))
        return False
    for l in links:
        if l.cls != 0 or not 120 < l.len < 3000 or l.left + l.right > 0.3 or l.way: continue
        p, d = l.at(l.len / 2), l.dir(l.len / 2); best = None
        for k in g.near(p, 21):
            m = links[k]
            if m.len < 120: continue
            s, off, dist = project(m, p)
            if not 3 < dist < 20 or s < 5 or s > m.len - 5 or abs(m.dir(s) @ d) < 0.95: continue
            q = m.at(s) - p; right = q[0] * d[1] - q[1] * d[0] > 0; f = 1 if right else 0
            if (best is None or dist < best[0]) and round_(l.i, f, k): best = (dist, k, f, m.dir(s) @ d > 0)
        if best is None: continue
        _, k, f, along = best; m = links[k]; l.way = -1 if f else 1; l.loop = True; n += 1
        if not m.way: m.way = (1 if f else -1) * (1 if along else -1); m.loop = True
    return n


def cost(l, f):
    c = l.len * (1, 1.25, 1.1, 6)[l.cls] + (0, 40, 60, 300)[l.cls]
    if l.cls == 0:
        c *= min(1.15, max(0.65, 110 / max(l.kmh, 40))) ** 0.5   # the new fast line rather than the old one beside it, for a train that does not call there
        side = l.right if f else l.left      # another main track on the train's right: it is on the wrong one
        if l.pref: side = 1 if (l.pref > 0) != bool(f) else 0
        c += l.len * 0.6 * side
    if l.way and (l.way > 0) != bool(f): c += 900 if l.loop else 1500 + min(l.len, 2000) * 8   # against everybody else's direction
    return c


def reach(links, nx, l0, s0, f0, targets, most):
    """Cheapest ways from (link, metres, direction) to the target places {(link, metres, i)}: {(i, direction): (cost, metres, [(link, f)])}"""
    by = collections.defaultdict(list)
    for l, s, i in targets: by[l].append((s, i))
    out = {}
    def hits(l, f, frm, c, m, path):
        L = links[l]; k = cost(L, f) / max(L.len, 1e-6)
        for s, i in by.get(l, ()):
            d = (s - frm) if f else (frm - s)
            if d < 0: continue
            v = c + d * k
            if (i, f) not in out or v < out[(i, f)][0]: out[(i, f)] = (v, m + d, path)
    L = links[l0]; hits(l0, f0, s0, 0, 0, [(l0, f0)])
    d = (L.len - s0) if f0 else s0; h = []; best = {}; par = {}
    def push(c, m, st, frm):
        if st not in best or c < best[st][0]: best[st] = (c, m); par[st] = frm; heapq.heappush(h, (c, m, st))
    for st in nx[(l0, f0)]: push(d * cost(L, f0) / max(L.len, 1e-6), d, st, None)
    done = set()
    while h:
        c, m, st = heapq.heappop(h)
        if st in done: continue
        done.add(st)
        if c > most or (len(out) and c > min(v[0] for v in out.values()) + 25000): break
        l, f = st; L = links[l]
        if l in by:
            path = [st]; q = par[st]
            while q is not None: path.append(q); q = par[q]
            hits(l, f, 0 if f else L.len, c, m, [(l0, f0)] + path[::-1])
        for n in nx[st]:
            if n not in done: push(c + cost(L, f), m + L.len, n, st)
    return out
