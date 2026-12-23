#!/usr/bin/env python3
"""
Checks a slimmed bundle (slim_bundle.py) against the one it was made from: does the game read the same? Both are decoded with gtnd.py, the
reference reader, and handed to ports of the game's parsers and look-ups (unity/Assets/_Rally/Runtime: NvdbSource, NvdbSignals,
NvdbSpeedCameras, OverpassSource, SignPlacement, SpeedLimitRule, RoadSurfaces), not to slim_bundle.py's own reader.

  - Manifest: every other group is untouched, the covered list has every cell it answered for before, a cell without a file any more had
    nothing the game reads (every such cell is decoded), its layers and dictionaries fit.
  - A sample of cells (--sample, at least all within 25 km of Oslo, Bergen, Trondheim, Stavanger and Tromsø): each layer's objects as the
    parsers keep them, equal; osmh and osmt byte for byte; roads, houses, power lines and sports with every point, id and tag.
  - Lines cut at the cell edges (waterways, speed limits, surfaces), read together with the 8 cells around: every point of the old line has a
    piece within 0.5 m, every new piece lies on an old line, and at a cell edge the piece on the other side starts at the same point.
  - Speed limits, surfaces and widths at points along the roads (the game's own rules), and the limit plates the game makes itself: equal to
    the old bundle's with its lines of several parts taken apart. What those lines add is reported as a gain.

Prints one line per check, then the gains; exits 1 if a check fails.
Usage:  python3 -I bake/verify_slim.py --before ~/rally-bake/work/rel5-data --after ~/rally-bake/work/slim-data [--sample 1000] [--jobs 2]
"""
import argparse, collections, functools, glob, json, math, os, random, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
import shapely
from pyproj import Transformer
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
from slim_bundle import DROPPED_LAYERS, GROUPS, LAKE_LANDUSE, MIN_PIECE_M, SPLIT_TYPES

CELL = 8192
TOWNS = {"Oslo": (262000, 6650000), "Bergen": (-32000, 6735000), "Trondheim": (270500, 7041500), "Stavanger": (-33500, 6571500), "Tromsø": (653500, 7732500)}
TOWN_M = 25000
GAP_M = 0.5
ROAD_STEP_M = 40
TIES = 1e-5             # share of road points that may answer otherwise: a point as near to one line as to the next
to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
_W = {}


def start_worker(before, after):
    for k, d in (("before", before), ("after", after)):
        _W[k] = d
        _W[k + " dicts"] = {os.path.basename(f)[:-5]: json.load(open(f, encoding="utf-8")) for f in glob.glob(os.path.join(d, "dict", "*.json"))}


@functools.lru_cache(maxsize=60)
def raw_cell(which, group, i, j):
    path = os.path.join(_W[which], group, f"{i}_{j}.gtnd")
    return gtnd.read_cell(open(path, "rb").read()) if os.path.exists(path) else {}


@functools.lru_cache(maxsize=90)
def objects(which, group, layer, i, j):
    raw = raw_cell(which, group, i, j).get(layer)
    return gtnd.decode_layer(raw, _W[which + " dicts"])[1] if raw else []


# ---- the parsers -----------------------------------------------------------------------------------------------------------------------

def number(v):
    try:
        return float(v)
    except (TypeError, ValueError):
        return float("nan")


def gravel(kind):
    """NvdbSource.SurfaceFromMassetype: True gravel, False asphalt."""
    v = kind.lower()
    return v == "grus" or v.startswith(("enkel overflatebehandling grus", "dobbel overflatebehandling grus")) \
        or ("grus" in v and not any(w in v for w in ("asfalt", "emulsjon", "olje")))


def points(part):
    return tuple(tuple(round(c, 7) for c in p) for p in part)


def related(o, side, t):
    return tuple(i for s, k, ids in o.rels if s == side and k == t for i in ids)


def value(layer, a):
    """What a line of the type says (None: the parser drops it): its limit, surface, width with both-ways, species."""
    if layer == "nvdb105":
        return number(a.get("2021")) if number(a.get("2021")) == number(a.get("2021")) else None
    if layer == "nvdb241":
        return gravel(a["1216"]) if a.get("1216") else None
    if layer == "nvdb291":
        return a.get("2221") or ""
    if a.get("_tg") == "G":
        return None
    paved, way = ("9537", "9800") if layer == "nvdb838" else ("5555", "5556")
    w = number(a.get(paved))
    if not w > 0:
        w = number(a.get(way)) + 0.5 if number(a.get(way)) > 0 else float("nan")
    return (w, a.get("_al") in (None, "Nei")) if 2 <= w <= 40 else None


def lines(objs, layer, split):
    """[(value, points)] the game keeps of a line type, in its order (by id). split: objects of several parts as one line a part."""
    out = []
    for o in sorted(objs, key=lambda o: o.id):
        v = value(layer, o.attrs)
        if v is None or not (o.gtype == gtnd.LINESTRING or split and o.gtype == gtnd.MULTILINESTRING and not (layer == "nvdb241" and o.attrs.get("_tg") == "G")):
            continue
        out += [(v, points(p)) for _, p in o.parts if len(p) >= 2]
    return out


def seen(layer, o):
    """An object of the other layers as its parser keeps it; None: dropped. Unknown layers: everything."""
    a, g = o.attrs, [points(p) for _, p in o.parts]
    if layer == "nvdb96":
        return o.id, [a.get(k) for k in ("5530", "1894", "1910", "1970", "5128", "_side")], g
    if layer == "nvdb87":
        return o.id, [a.get(k) for k in ("1874", "1883", "1272")], g
    if layer == "nvdb181":
        return o.id, related(o, 0, 87), [a.get(k) for k in ("1338", "3895", "10020")], g
    if layer == "nvdb86":
        return (o.id, a.get("1714"), a.get("1271"), g) if o.gtype == gtnd.LINESTRING else None
    if layer == "nvdb89":
        return o.id, a.get("1273"), a.get("7570"), related(o, 1, 90), g
    if layer == "nvdb90":
        return o.id, a.get("1875"), related(o, 0, 89), g
    if layer == "nvdb91":
        return o.id, a.get("1147"), a.get("1958"), related(o, 0, 90)
    if layer == "nvdb162":
        return o.id, json.dumps(o.extra, sort_keys=True), related(o, 0, 823), [a.get(k) for k in ("9522", "9527", "11583")], g
    if layer == "nvdb823":
        return o.id, a.get("9519"), a.get("9520"), g
    if layer in ("nvdb67", "nvdb69"):
        return o.id, a.get("1130"), g
    if layer in ("osml", "osmw"):                      # areas: OverpassSource.Parse, the outer rings
        kind = a.get("landuse") or a.get("natural") or ("cemetery" if a.get("amenity") == "grave_yard" else None)
        if a.get("landuse") in LAKE_LANDUSE and a.get("natural") == "water":
            kind = "water"                             # the fault slim_bundle.py puts right
        return o.gtype, o.id, kind, [a.get(k) for k in ("leaf_type", "water", "rally:level", "rally:sloped")], [points(p) for r, p in o.parts if r == 0]
    return o.gtype, o.id, sorted(a.items(), key=str), o.rels, json.dumps(o.extra), [(r, points(p)) for r, p in o.parts]


# ---- look-ups along the roads ------------------------------------------------------------------------------------------------------------

def segments(ls):
    """(n, 4) ends and the line of each segment."""
    if not ls:
        return np.zeros((0, 4)), np.zeros(0, int)
    xy = [np.array(p)[:, :2] for _, p in ls]
    return np.concatenate([np.hstack([p[:-1], p[1:]]) for p in xy]), np.concatenate([np.full(len(p) - 1, k) for k, p in enumerate(xy)])


def nearest(at, ls, reach, score, along=0.0):
    """The line each point (x, y, direction) takes, -1 none: the smallest score(distance, |cos|, line) within reach, running along by at
    least that |cos|; the first of equals."""
    s, line = segments(ls)
    out = np.full(len(at), -1)
    ab = s[:, 2:] - s[:, :2]
    ok = np.hypot(*ab.T) > 1e-3
    s, line, ab = s[ok], line[ok], ab[ok]
    if not len(s) or not len(at):
        return out
    p, k = shapely.STRtree(shapely.linestrings(s.reshape(-1, 2, 2))).query(shapely.points(at[:, :2]), predicate="dwithin", distance=reach)
    ap, l2 = at[p, :2] - s[k, :2], (ab[k] ** 2).sum(1)
    t = np.clip((ap * ab[k]).sum(1) / l2, 0, 1)
    d = np.hypot(*(ap - ab[k] * t[:, None]).T)
    cos = np.abs((ab[k] * at[p, 2:4]).sum(1)) / np.sqrt(l2)
    keep = (d < reach) & (cos >= along)
    p, k, v = p[keep], line[k[keep]], score(d[keep], cos[keep], line[k[keep]])
    order = np.lexsort((k, np.round(v, 6), p))
    first = np.unique(p[order], return_index=True)[1]
    out[p[order][first]] = k[order][first]
    return out


def plates(ls, box):
    """SignPlacement.SpeedChangePlates: where the ends of exactly two limits meet (under 1 m) and differ: {(x, y, the two limits)}."""
    ends = [(p[k][:2], v) for v, p in ls for k in (0, -1)]
    if not ends:
        return set()
    xy = shapely.points([e[0] for e in ends])
    near = collections.defaultdict(list)
    for a, b in zip(*shapely.STRtree(xy).query(xy, predicate="dwithin", distance=0.999)):
        near[a].append(b)
    out, done = set(), set()
    for a in range(len(ends)):
        if a in done:
            continue
        meet = [b for b in sorted(near[a]) if b not in done]
        done.update(meet)
        if len(meet) == 2 and ends[meet[0]][1] != ends[meet[1]][1]:
            x, y = ends[a][0]
            if box[0] <= x < box[2] and box[1] <= y < box[3]:
                out.add((x, y, *sorted((ends[meet[0]][1], ends[meet[1]][1]))))
    return out


# ---- a cell --------------------------------------------------------------------------------------------------------------------------------

def around(which, group, layer, i, j):
    """The objects of the cell and the 8 around it, each id once (BundleSource.NvdbObjects)."""
    return list({(o.gtype == gtnd.RELATION, o.id): o for di in (-1, 0, 1) for dj in (-1, 0, 1) for o in objects(which, group, layer, i + di, j + dj)}.values())


def river_lines(objs):
    out = []
    for o in objs:
        if o.gtype == gtnd.LINESTRING:
            e, n = to_utm.transform(*np.array(o.parts[0][1])[:, :2].T)
            out.append(((o.attrs.get("waterway"), o.attrs.get("width"), o.attrs.get("tunnel")), tuple(zip(e, n))))
    return out


def same_lines(name, i, j, old, new, new_here, C, bad):
    """old: the whole lines that touch cell (i, j); new: the pieces of the 9 cells; new_here: those of the cell itself. Per value."""
    box = (i * CELL, j * CELL, (i + 1) * CELL, (j + 1) * CELL)
    by_old, by_new, by_here = (collections.defaultdict(list) for _ in range(3))
    for to, ls in ((by_old, old), (by_new, new), (by_here, new_here)):
        for v, p in ls:
            to[v].append(shapely.linestrings(np.array(p)[:, :2]))
    wide = shapely.box(box[0] - 100, box[1] - 100, box[2] + 100, box[3] + 100)
    for v in by_old.keys() | by_here.keys():
        # Every 20 m of the old lines in the cell and 100 m round it.
        for a, b, what in ((by_old[v], by_new[v], "off the new lines"), (by_here[v], by_old[v], "off the old lines")):
            if not a:
                continue
            clipped = shapely.intersection(np.array(a), wide)
            at = shapely.points(shapely.get_coordinates(shapely.segmentize(clipped, 20)))
            if not len(at):
                continue
            d = shapely.STRtree(b).query_nearest(at, return_distance=True, all_matches=False)[1] if b else np.full(len(at), np.inf)
            C[name, "points on lines"] += len(at)
            C[name, "max " + what] = max(C[name, "max " + what], float(d.max()))
            if d.max() > GAP_M:
                bad.append(f"{name} {i}_{j}: {v}: {d.max():.2f} m {what}")
    # Pieces ending on the cell's edge: one of the next cell with the same value starts there.
    ends = collections.defaultdict(list)
    for v, p in new:
        for q in (p[0], p[-1]):
            ends[v].append(q[:2])
    for v, p in new_here:
        for q in (p[0], p[-1]):
            if min(abs(q[0] - box[0]), abs(q[0] - box[2]), abs(q[1] - box[1]), abs(q[1] - box[3])) < GAP_M:
                near = sorted(math.dist(q[:2], r) for r in ends[v])[1:2]          # [0] is the end itself
                C[name, "ends at a cell edge"] += 1
                if near and near[0] <= 0.01:
                    C[name, "met exactly"] += 1
                elif near and near[0] <= GAP_M:
                    C[name, "met within 0.5 m"] += 1
                else:                                                             # a line that ends there in the old bundle too?
                    own = any(math.dist(q[:2], e[:2]) < GAP_M for w, l in old if w == v for e in (l[0], l[-1]))
                    C[name, "own end" if own else "GAPS"] += 1
                    if not own:
                        bad.append(f"{name} {i}_{j}: a piece ends at {q[0]:.1f} {q[1]:.1f}, {near[0] if near else math.inf:.1f} m from the next")


def check_cell(cell):
    i, j = cell
    C, bad = collections.Counter(), []
    old, new = ({g: raw_cell(w, g, i, j) for g in GROUPS} for w in ("before", "after"))
    road = []
    for o in objects("before", "roads", "roads", i, j):
        e, n = to_utm.transform(*np.array(o.parts[0][1])[:, :2].T)
        d = np.hypot(np.diff(e), np.diff(n))
        for k in np.flatnonzero(d > 0.5):
            m = max(1, int(d[k] // ROAD_STEP_M))
            t = (np.arange(m) + 0.5) / m
            ux, uy = (e[k + 1] - e[k]) / d[k], (n[k + 1] - n[k]) / d[k]
            road += [(e[k] + d[k] * a * ux, n[k] + d[k] * a * uy, ux, uy) for a in t]
    road = np.array([r for r in road if i * CELL <= r[0] < (i + 1) * CELL and j * CELL <= r[1] < (j + 1) * CELL] or np.zeros((0, 4)))
    C["road points"] += len(road)
    for g in GROUPS:
        for name in old[g].keys() | new[g].keys():
            if name in DROPPED_LAYERS:
                if name in new[g]:
                    bad.append(f"{name} {i}_{j}: still there")
                continue
            if name in ("osmh", "osmt"):
                C[name, "cells"] += 1
                if old[g].get(name) != new[g].get(name):
                    bad.append(f"{name} {i}_{j}: bytes differ")
                continue
            a, b = objects("before", g, name, i, j), objects("after", g, name, i, j)
            if name == "osmw":
                same_lines(name, i, j, river_lines(a), river_lines(around("after", g, name, i, j)), river_lines(b), C, bad)
                a, b = ([o for o in x if o.gtype != gtnd.LINESTRING] for x in (a, b))
            if name in SPLIT_TYPES:
                was, want = lines(a, name, False), lines(a, name, True)
                C[name, "lines read before"] += len(was)
                C[name, "gained"] += len(want) - len(was)
                if name in ("nvdb105", "nvdb241"):
                    a = around("before", g, name, i, j)              # as the game asks: a road's box, whichever cells it lies in
                    was, want = lines(a, name, False), lines(a, name, True)
                    got = lines(around("after", g, name, i, j), name, False)
                    same_lines(name, i, j, want, got, lines(b, name, False), C, bad)
                else:
                    got = lines(b, name, False)
                    # The parts of an object that do not reach the cell are not in it, parts end to start are one line.
                    x, y = collections.Counter(was), collections.Counter(got)
                    if x - y:
                        bad.append(f"{name} {i}_{j}: {sum((x - y).values())} lines missing, e.g. {next(iter(x - y))}")
                    whole = shapely.union_all([shapely.linestrings(np.array(p)[:, :2]) for v, p in want] or [shapely.Point()])
                    for v, p in (y - x):
                        if shapely.hausdorff_distance(shapely.intersection(whole, shapely.linestrings(np.array(p)[:, :2]).buffer(0.01)), shapely.linestrings(np.array(p)[:, :2])) > GAP_M:
                            bad.append(f"{name} {i}_{j}: a line that was not there: {v} {p[:2]}")
                if name == "nvdb291" or not len(road):
                    continue
                if name == "nvdb105":                                            # SignPlacement.KmhAt, SpeedLimitRule.KmhAt
                    rules = {"limit (signs)": dict(reach=15, score=lambda d, c, l: d), "limit (HUD)": dict(reach=25, score=lambda d, c, l: d + 6 * (1 - c))}
                    at = road.copy()                                             # a car's place on the road, up to 3 m off its middle
                    side = np.random.default_rng([i + 5000, j]).uniform(-3, 3, len(at))
                    at[:, 0], at[:, 1] = at[:, 0] - at[:, 3] * side, at[:, 1] + at[:, 2] * side
                elif name == "nvdb241":                                          # RoadSurfaceIndex.Nearest
                    rules, at = {"surface": dict(reach=12, score=lambda d, c, l: d, along=0.7)}, road
                else:                                                            # RoadWidthIndex.Nearest
                    rules, at = {"width " + name[4:]: dict(reach=12, score=lambda d, c, l: d, along=math.cos(math.radians(30)))}, road
                for rule, how in rules.items():
                    ans = []
                    for ls in (was, want, got):
                        k = nearest(at, ls, **how)
                        ans.append([ls[q][0] if q >= 0 else None for q in k])
                    C[rule, "points"] += len(at)
                    C[rule, "answered before"] += sum(v is not None for v in ans[0])
                    C[rule, "gained"] += sum(v is None and w is not None for v, w in zip(ans[0], ans[1]))
                    C[rule, "another answer by a gained line"] += sum(v is not None and v != w for v, w in zip(ans[0], ans[1]))
                    C[rule, "WRONG"] += sum(v != w for v, w in zip(ans[1], ans[2]))
                if name == "nvdb105":
                    box = (i * CELL, j * CELL, (i + 1) * CELL, (j + 1) * CELL)
                    p0, p1, p2 = (plates(ls, box) for ls in (was, want, got))
                    near = lambda p, s: any(abs(p[0] - q[0]) <= 1 and abs(p[1] - q[1]) <= 1 and p[2:] == q[2:] for q in s)
                    C["limit changes", "before"] += len(p0)
                    C["limit changes", "gained"] += sum(not near(p, p0) for p in p1)
                    C["limit changes", "gone: a third limit meets there"] += sum(not near(p, p1) for p in p0)
                    wrong = [p for p in p1 if not near(p, p2)] + [p for p in p2 if not near(p, p1)]
                    C["limit changes", "WRONG"] += len(wrong)
                    bad += [f"limit change {i}_{j}: {p}" for p in wrong]
                continue
            x, y = (sorted(map(repr, (v for v in (seen(name, o) for o in objs) if v is not None))) for objs in (a, b))
            C[name, "objects read"] += len(x)
            if x != y:
                d = collections.Counter(x)
                d.subtract(collections.Counter(y))
                bad.append(f"{name} {i}_{j}: {sum(map(abs, d.values()))} objects differ: {next(k for k, v in d.items() if v)[:300]}")
    return C, bad


def nothing_read(job):
    """Of a cell that has no file any more: the layers the game reads something of. A line that only had its box over the cell, or passes
    less than slim_bundle.MIN_PIECE_M through it (that stretch is with the next piece), is not something."""
    group, i, j = job
    out, box = [], shapely.box(i * CELL, j * CELL, (i + 1) * CELL, (j + 1) * CELL)
    for name in raw_cell("before", group, i, j):
        if name in DROPPED_LAYERS:
            continue
        objs = objects("before", group, name, i, j)
        if name in SPLIT_TYPES or name == "osmw":
            ls = lines(objs, name, True) if name in SPLIT_TYPES else river_lines(objs)
            found = any(shapely.intersection(shapely.linestrings(np.array(p)[:, :2]), box).length >= MIN_PIECE_M for _, p in ls)
            objs = [] if name in SPLIT_TYPES else [o for o in objs if o.gtype != gtnd.LINESTRING]
        else:
            found = False
        if found or any(seen(name, o) is not None for o in objs):
            out.append(f"{group}/{i}_{j} {name}")
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("--before", required=True)
    ap.add_argument("--after", required=True)
    ap.add_argument("--sample", type=int, default=1000)
    ap.add_argument("--jobs", type=int, default=2)
    a = ap.parse_args()
    fails, t0 = [], time.time()

    def check(ok, what):
        print(("OK   " if ok else "FAIL ") + what, flush=True)
        if not ok:
            fails.append(what)

    m0, m1 = (json.load(open(os.path.join(d, "manifest.json"), encoding="utf-8")) for d in (a.before, a.after))
    check("slim" in m1, f"manifest: slim {m1.get('slim', {}).get('version')}")
    check(all(m0["groups"][g] == m1["groups"].get(g) for g in m0["groups"] if g not in GROUPS) and set(m0["groups"]) == set(m1["groups"]), "manifest: the other groups are as before")
    check(all(m0["stamps"][g] == m1["stamps"].get(g) for g in m0["stamps"] if g not in GROUPS + ("dict",)), "stamps: the other folders are as before")
    answered = set(m0["covered"]).union(*(m0["groups"][g]["cells"] for g in GROUPS))
    check(answered <= set(m1["covered"]).union(*(m1["groups"][g]["cells"] for g in GROUPS)), f"covered: every one of the {len(answered)} cells answered before is still answered")
    gone = []
    for g in GROUPS:
        c0, c1 = set(m0["groups"][g]["cells"]), set(m1["groups"][g]["cells"])
        files = {os.path.basename(f)[:-5] for f in glob.glob(os.path.join(a.after, g, "*"))}
        check(c1 == files and c1 <= c0, f"{g}: the list is the {len(files)} files")
        check(set(m1["groups"][g]["layers"]) == set(m0["groups"][g]["layers"]) - DROPPED_LAYERS, f"{g}: layers {' '.join(m1['groups'][g]['layers'])}")
        gone += [(g, *map(int, c.split("_"))) for c in sorted(c0 - c1)]
    # The sample: the towns, then cells drawn from all the rest.
    cells = sorted({tuple(map(int, c.split("_"))) for g in GROUPS for c in m0["groups"][g]["cells"]})
    pick = set()
    for town, (e, n) in TOWNS.items():
        near = {c for c in cells if math.hypot((c[0] + 0.5) * CELL - e, (c[1] + 0.5) * CELL - n) < TOWN_M}
        print(f"     {town}: {len(near)} cells")
        pick |= near
    rest = [c for c in cells if c not in pick]
    pick |= set(random.Random(20261223).sample(rest, max(0, min(len(rest), a.sample - len(pick)))))
    pick = sorted(pick)                                  # neighbours one after the other: the cells around are decoded once
    C, bad = collections.Counter(), []
    with ProcessPoolExecutor(a.jobs, initializer=start_worker, initargs=(a.before, a.after)) as pool:
        read = [r for rs in pool.map(nothing_read, gone, chunksize=8) for r in rs]
        check(not read, f"{len(gone)} cells without a file any more: the game read nothing there ({', '.join(read[:5]) or 'none'})")
        for n, (c, b) in enumerate(pool.map(check_cell, pick, chunksize=6), 1):
            for k, v in c.items():
                C[k] = max(C[k], v) if isinstance(k, tuple) and k[1].startswith("max") else C[k] + v
            bad += b
            if n % 200 == 0:
                print(f"     {n}/{len(pick)} cells, {time.time() - t0:.0f} s", flush=True)
    by = collections.defaultdict(list)
    for b in bad:
        by[b.split()[0]].append(b)
    print(f"{len(pick)} cells compared, {C['road points']} points on roads, {time.time() - t0:.0f} s")
    for name in sorted({k[0] for k in C if isinstance(k, tuple) and k[1] in ("objects read", "cells")}):
        check(not by.pop(name, []) if name != "osmw" else not [b for b in by["osmw"] if "objects differ" in b], f"{name}: {C[name, 'objects read']} objects as before" if C[name, "objects read"] else f"{name}: the bytes of {C[name, 'cells']} cells")
    for name in ("nvdb291", "nvdb583", "nvdb838"):
        check(not by.pop(name, []), f"{name}: the {C[name, 'lines read before']} lines read before, and {C[name, 'gained']} more")
    for name in ("osmw", "nvdb105", "nvdb241"):
        off = max(C[name, "max off the new lines"], C[name, "max off the old lines"])
        check(off <= GAP_M, f"{name}: {C[name, 'points on lines']} points of the lines, at most {off:.2f} m between old and new")
        check(C[name, "GAPS"] == 0, f"{name}: {C[name, 'ends at a cell edge']} ends at a cell edge: {C[name, 'met exactly']} meet the next piece exactly, {C[name, 'met within 0.5 m']} within 0.5 m, "
              f"{C[name, 'own end']} are the line's own end, {C[name, 'GAPS']} gaps")
    for rule in ("limit (signs)", "limit (HUD)", "surface", "width 838", "width 583"):
        check(C[rule, "WRONG"] <= TIES * max(1, C[rule, "points"]), f"{rule}: {C[rule, 'WRONG']} of {C[rule, 'points']} road points answer wrong")
    k = "limit changes"
    check(C[k, "WRONG"] <= 1e-3 * C[k, "before"], f"{k}: {C[k, 'WRONG']} wrong plates")
    print("gained by the lines of several parts:")
    for rule in ("limit (signs)", "limit (HUD)", "surface", "width 838", "width 583"):
        n = max(1, C[rule, "points"])
        print(f"     {rule}: {100 * C[rule, 'answered before'] / n:.2f} % of the road points had an answer, {100 * C[rule, 'gained'] / n:.2f} % gain one, "
              f"{100 * C[rule, 'another answer by a gained line'] / n:.3f} % get another")
    print(f"     {k}: {C[k, 'before']} before, {C[k, 'gained']} gained, {C[k, 'gone: a third limit meets there']} gone (a third limit meets there)")
    for b in bad[:20]:
        print("     " + b)
    print(f"\n{'ALL OK' if not fails else str(len(fails)) + ' FAILED'}, {time.time() - t0:.0f} s")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
