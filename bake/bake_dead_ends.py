#!/usr/bin/env python3
"""
The country's road graph and its short dead ends (owner 2026-12-26: "Dead en short roads(less than 500m) should be gravel"). bake_surfaces.py uses it and writes the marks of a release; alone it marks every short dead end. The whole
country's road graph is looked at in one go, so a mark never depends on a cell's edge nor on what a player has loaded.

    cp -al ~/rally-bake/work/rel11-data ~/rally-bake/work/ends-data
    python3 -I bake/bake_dead_ends.py --out ~/rally-bake/work/ends-data            # writes the marks, stamps and manifest.bin
    python3 -I bake/bake_dead_ends.py --out ~/rally-bake/work/rel11-data --survey ends.tsv --towns towns.gpkg    # counts only, writes nothing there
    (towns.gpkg: ogr2ogr -f GPKG towns.gpkg norway-latest.osm.pbf multipolygons -where "landuse in ('residential','commercial','industrial','retail')" -t_srs EPSG:25833)

A road counts as a dead end when one of its ends joins nothing a car can go on to and the way from there back to the last junction is under MAX_M. OSM ways
that follow each other across a plain node are one road. A turning loop at the end belongs to it. For a street (unclassified, residential, living street) a side
road that is a short dead end itself (a driveway, a parking aisle: service or track) is no junction: a cul-de-sac with ten driveways is one short road, not a street that turns to gravel
after the last of them. An end that lies on another road, in a car park or square, or where a pedestrian street or busway goes on is no dead end.

The mark is the attribute "dead" of the way: "1" the whole way, else "i-j" (node numbers) of the stretch or stretches, comma between. Only ways are marked that the game would
otherwise draw as asphalt by default: no surface tag, no bridge or tunnel, one of MARKED. (NVDB's registered surface goes before the mark in the game:
Rally.Roads.DeadEnds.) Older builds read the attribute as a tag they do not know.
"""
import argparse, collections, glob, os, sys, time
import numpy as np
from numba import njit
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd, slim_bundle

MAX_M = 500.0
LOOP_M = 200.0        # a turning loop is at most this long round
ON_ROAD_M = 4.0       # an end this near another road's line ends on that road
ACCESS = ("service", "track")
STREET = ("unclassified", "residential", "living_street", "road")
MARKED = ("unclassified", "residential", "living_street", "road", "service")   # a track is gravel already
Q = 4e-6


def dictionaries(out):
    t = {}
    for f in glob.glob(os.path.join(out, "dict", "*.gtsd")):
        with open(f, "rb") as h:
            t.update(gtnd.decode_table(h.read()))
    return t


def layers(path, dicts, names):
    with open(path, "rb") as f:
        cell = gtnd.read_cell(f.read())
    return cell, {n: slim_bundle.Layer(cell[n], dicts) for n in names if n in cell}


def grid(layer):
    """Whole-number coordinates on the lattice every cell shares."""
    q = layer.header["q"]
    assert abs(q - Q) < 1e-12
    x0, y0 = layer.header["origin"]
    return layer.x + round(x0 / q), layer.y + round(y0 / q)


_to_utm = []


def utm(x, y):
    if not _to_utm:
        import pyproj
        _to_utm.append(pyproj.Transformer.from_crs(4326, 25833, always_xy=True))
    return _to_utm[0].transform(np.asarray(x) * Q, np.asarray(y) * Q)


def collect(out):
    """Every drivable way once: (ids, kind codes, surface tag, structure, node start, x, y), the joined nodes of roadx and its polygons."""
    dicts = dictionaries(out)
    ids, kinds, surf, struct, counts, xs, ys, ax, ay, polys = [], [], [], [], [], [], [], [], [], []
    names = {}
    files = sorted(glob.glob(os.path.join(out, "roads", "*.gtnd")))
    for n, f in enumerate(files):
        _, l = layers(f, dicts, ("roads", "roadx"))
        r = l.get("roads")
        if r is not None and len(r):
            x, y = grid(r)
            assert (r.parts == 1).all()
            hw = r.values("highway")
            ids.append(r.id); counts.append(r.points); xs.append(x); ys.append(y)
            kinds.append(np.array([names.setdefault(k, len(names)) for k in hw], np.int16))
            surf.append(np.array([bool(s) for s in r.values("surface")]))
            struct.append(np.array([(b not in (None, "no")) or (t not in (None, "no")) for b, t in zip(r.values("bridge"), r.values("tunnel"))]))
        p = l.get("roadx")
        if p is not None and len(p):
            x, y = grid(p)
            hw, am, area = p.values("highway"), p.values("amenity"), p.values("area")
            first = np.cumsum(p.points) - p.points
            owner = p.owner()
            for part in range(len(owner)):
                o = owner[part]
                a, b = first[part], first[part] + p.points[part]
                poly = am[o] == "parking" or hw[o] == "pedestrian" and (area[o] == "yes" or (p.kind[o] & 0x7F) != gtnd.LINESTRING)
                if poly and p.role[part] == 0 and b - a >= 3:
                    polys.append((x[a:b], y[a:b]))
                if poly or hw[o] in ("pedestrian", "busway"):
                    ax.append(x[a:b]); ay.append(y[a:b])
        if n % 1000 == 0:
            print(f"  read {n} of {len(files)}", flush=True)
    ids, counts = np.concatenate(ids), np.concatenate(counts)
    kinds, surf, struct = np.concatenate(kinds), np.concatenate(surf), np.concatenate(struct)
    xs, ys = np.concatenate(xs), np.concatenate(ys)
    _, keep = np.unique(ids, return_index=True)          # a way stands whole in every cell it touches
    first = np.cumsum(counts) - counts
    at = slim_bundle.ragged(first[keep], counts[keep])
    names = [k for k, _ in sorted(names.items(), key=lambda kv: kv[1])]
    return ids[keep], kinds[keep], names, surf[keep], struct[keep], counts[keep], xs[at], ys[at], np.concatenate(ax), np.concatenate(ay), polys


def key(x, y):
    return (np.asarray(x, np.int64) << 32) | np.asarray(y, np.int64)


@njit(cache=True)
def _walk(u, start_edge, deg, adj0, adj, va, vb, length, active, limit, out):
    """From node u along start_edge over plain nodes: (length, end node, edges in out)."""
    n, total, e = 0, 0.0, start_edge
    while True:
        if n < len(out):
            out[n] = e
        n += 1
        total += length[e]
        u = vb[e] if va[e] == u else va[e]
        if deg[u] != 2 or total > limit or n >= len(out):
            return total, u, n
        nxt = -1
        for k in range(adj0[u], adj0[u + 1]):
            f = adj[k]
            if active[f] and f != e:
                nxt = f
                break
        if nxt < 0:
            return total, u, n
        e = nxt


@njit(cache=True)
def _first_edge(v, adj0, adj, active):
    for k in range(adj0[v], adj0[v + 1]):
        if active[adj[k]]:
            return adj[k]
    return -1


@njit(cache=True)
def _mark(v, tail, into, kinds, deg, adj0, adj, va, vb, length, active, max_m, buf, loop_of, loop_n, loop_edges):
    """The road that ends at v, if it is short from here to its last junction, and the turning loop it ends in."""
    e = _first_edge(v, adj0, adj, active)
    if e < 0:
        return
    total, end, n = _walk(v, e, deg, adj0, adj, va, vb, length, active, max_m, buf)
    if total + tail >= max_m:
        return
    for q in range(n):
        if kinds[buf[q]]:
            into[buf[q]] = 1
    if loop_of[v] >= 0:
        for q in range(loop_of[v], loop_of[v] + loop_n[v]):
            if kinds[loop_edges[q]]:
                into[loop_edges[q]] = 1


@njit(cache=True)
def solve(nv, va, vb, length, access, street, anchored, max_m, loop_m):
    """
    (dead, plain) per stretch: dead the rule of the game; plain the same with every side road a junction, for the survey. An access (service, track) goes by the
    plain rule, a street by the map without the accesses that are short dead ends themselves.
    """
    ne = len(va)
    deg = np.zeros(nv, np.int64)
    for e in range(ne):
        deg[va[e]] += 1
        deg[vb[e]] += 1
    adj0 = np.zeros(nv + 1, np.int64)
    for v in range(nv):
        adj0[v + 1] = adj0[v] + deg[v]
    adj = np.zeros(2 * ne, np.int64)
    fill = adj0[:-1].copy()
    for e in range(ne):
        adj[fill[va[e]]] = e; fill[va[e]] += 1
        adj[fill[vb[e]]] = e; fill[vb[e]] += 1
    active = np.ones(ne, np.bool_)
    dead = np.zeros(ne, np.uint8)
    plain = np.zeros(ne, np.uint8)
    loop_of = np.full(nv, -1, np.int64)
    tail = np.zeros(nv)
    buf = np.zeros(4096, np.int64)
    # Turning loops: a ring that hangs on one node of a road's end.
    loop_edges = np.zeros(ne, np.int64)      # one after the other: a stretch is in one loop at most
    loop_n = np.zeros(nv, np.int64)
    used = 0
    for v in range(nv):
        if deg[v] != 3 or anchored[v]:
            continue
        for k in range(adj0[v], adj0[v + 1]):
            e = adj[k]
            if not active[e]:
                continue
            if va[e] == vb[e]:
                total, end, n = length[e], v, 1
                buf[0] = e
            else:
                total, end, n = _walk(v, e, deg, adj0, adj, va, vb, length, active, loop_m, buf)
            if end == v and total <= loop_m:
                for q in range(n):
                    active[buf[q]] = False
                deg[v] -= 2
                tail[v] = total / 2
                loop_of[v] = used
                loop_n[v] = n
                loop_edges[used:used + n] = buf[:n]
                used += n
                break
    for v in range(nv):
        if anchored[v]:
            deg[v] += 2          # something goes on there: never an end, always a junction

    every, other = np.ones(ne, np.bool_), ~street
    for v in range(nv):
        if deg[v] == 1:
            _mark(v, tail[v], plain, every, deg, adj0, adj, va, vb, length, active, max_m, buf, loop_of, loop_n, loop_edges)
            _mark(v, tail[v], dead, other, deg, adj0, adj, va, vb, length, active, max_m, buf, loop_of, loop_n, loop_edges)
    # Driveways and other short accesses that end blind are taken off; the streets they stood on are looked at again.
    before = deg.copy()
    reach = tail.copy()          # how far the blind road goes on past a node, of the accesses taken off
    stack = [v for v in range(nv) if deg[v] == 1]
    while len(stack):
        v = stack.pop()
        if deg[v] != 1:
            continue
        e = _first_edge(v, adj0, adj, active)
        if e < 0 or not access[e] or reach[v] + length[e] >= max_m:
            continue
        u = vb[e] if va[e] == v else va[e]
        active[e] = False
        deg[v] -= 1
        deg[u] -= 1
        reach[u] = max(reach[u], reach[v] + length[e])
        if deg[u] == 1:
            stack.append(u)
    for v in range(nv):
        if before[v] != 2 and loop_of[v] < 0:
            reach[v] = 0.0       # side roads at the street's end, not the street going on
    for v in range(nv):
        if deg[v] == 1:
            _mark(v, reach[v], dead, street, deg, adj0, adj, va, vb, length, active, max_m, buf, loop_of, loop_n, loop_edges)
    return dead, plain


def in_towns(g, towns):
    """Per stretch: does its way lie in a built-up area?"""
    import shapely, sqlite3
    db = sqlite3.connect(towns)
    table, col = db.execute("select table_name, column_name from gpkg_geometry_columns").fetchone()
    polys = [b[8 + (0, 32, 48, 48, 64)[(b[3] >> 1) & 7]:] for (b,) in db.execute(f'select "{col}" from "{table}"')]
    polys = shapely.make_valid(shapely.from_wkb(polys))
    at = np.flatnonzero(g["dead"] > 0)
    mid = (g["a"][at] + g["b"][at]) // 2
    inside = np.zeros(len(at), bool)
    inside[np.unique(shapely.STRtree(polys).query(shapely.points(g["E"][mid], g["N"][mid]), predicate="within")[0])] = True
    m, w = np.zeros(len(g["ids"])), np.zeros(len(g["ids"]))
    np.add.at(m, g["way"][at], g["length"][at])
    np.add.at(w, g["way"][at], g["length"][at] * inside)
    return (w[g["way"]] >= 0.5 * m[g["way"]]) & (m[g["way"]] > 0)


def analyse(out):
    t0 = time.time()
    ids, kinds, names, surf, struct, counts, x, y, ax, ay, polys = collect(out)
    print(f"{len(ids)} ways, {len(x)} nodes, {len(polys)} car parks and squares ({time.time() - t0:.0f} s)", flush=True)
    E, N = utm(x, y)
    first = np.cumsum(counts) - counts
    last = first + counts - 1
    way = np.repeat(np.arange(len(ids)), counts)
    k = key(x, y)
    uniq, node, times = np.unique(k, return_inverse=True, return_counts=True)
    cut = times[node] > 1
    cut[first] = cut[last] = True
    at = np.flatnonzero(cut)
    same = way[at[1:]] == way[at[:-1]]
    a, b = at[:-1][same], at[1:][same]
    step = np.zeros(len(x))
    step[1:] = np.hypot(np.diff(E), np.diff(N))
    step[first] = 0
    run = np.cumsum(step)
    length = run[b] - run[a]
    verts, v = np.unique(np.concatenate([node[a], node[b]]), return_inverse=True)
    va, vb = v[:len(a)], v[len(a):]
    anchored = np.isin(uniq[verts], np.unique(key(ax, ay)))
    kind_at = lambda group: np.isin(kinds, [i for i, n in enumerate(names) if n in group])
    access, street, marked = kind_at(ACCESS), kind_at(STREET), kind_at(MARKED)
    # Blind ends that lie on another road or in a car park or square.
    import shapely
    deg = np.bincount(va, minlength=len(verts)) + np.bincount(vb, minlength=len(verts))
    leaf = np.flatnonzero((deg == 1) & ~anchored)
    node_at = np.zeros(len(uniq), np.int64)
    node_at[node] = np.arange(len(node))
    lx, ly = E[node_at[verts[leaf]]], N[node_at[verts[leaf]]]
    own = way[node_at[verts[leaf]]]
    pts = shapely.points(lx, ly)
    size = np.array([len(px) for px, _ in polys])
    ring = np.column_stack(utm(np.concatenate([p for p, _ in polys]), np.concatenate([p for _, p in polys])))
    ps = shapely.polygons(shapely.linearrings(ring, indices=np.repeat(np.arange(len(polys)), size)))
    inside = shapely.STRtree(ps).query(pts, predicate="within")[0] if len(polys) else np.zeros(0, int)
    anchored[leaf[np.unique(inside)]] = True
    good = counts >= 2
    lines = shapely.linestrings(np.column_stack([E, N]), indices=np.repeat(np.arange(len(ids)), counts)) if good.all() else None
    hit = shapely.STRtree(lines).query(pts, predicate="dwithin", distance=ON_ROAD_M)
    other = hit[1] != own[hit[0]]
    anchored[leaf[np.unique(hit[0][other])]] = True
    print(f"{len(va)} stretches, {len(leaf)} blind ends, {len(np.unique(inside))} in car parks, {len(np.unique(hit[0][other]))} on another road ({time.time() - t0:.0f} s)", flush=True)
    ew = way[a]
    dead, plain = solve(len(verts), va.astype(np.int64), vb.astype(np.int64), length, access[ew], street[ew], anchored, MAX_M, LOOP_M)
    print(f"{(dead > 0).sum()} dead stretches ({time.time() - t0:.0f} s)", flush=True)
    changed = (dead > 0) & marked[ew] & ~surf[ew] & ~struct[ew]
    return dict(ids=ids, kinds=kinds, names=names, surf=surf, struct=struct, counts=counts, first=first, E=E, N=N, a=a, b=b, way=ew, length=length, dead=dead, plain=plain, changed=changed, x=x, y=y, node_a=va, node_b=vb, nodes=len(verts))


def marks(g):
    """{way id: "1" or "i-j[,i-j]"}"""
    out = {}
    order = np.flatnonzero(g["changed"])
    for w, group in _groups(g["way"][order], order):
        f, runs = g["first"][w], []
        for e in group:
            i, j = int(g["a"][e] - f), int(g["b"][e] - f)
            if runs and runs[-1][1] == i:
                runs[-1][1] = j
            else:
                runs.append([i, j])
        out[int(g["ids"][w])] = "1" if runs == [[0, int(g["counts"][w]) - 1]] else ",".join(f"{i}-{j}" for i, j in runs)
    return out


def _groups(keys, values):
    if not len(keys):
        return
    edges = np.concatenate([[0], np.flatnonzero(np.diff(keys)) + 1, [len(keys)]])
    for i, j in zip(edges[:-1], edges[1:]):
        yield keys[i], values[i:j]


def write(out, mark):
    pack, name = slim_bundle.packer()
    dicts = dictionaries(out)
    before = after = 0
    for f in sorted(glob.glob(os.path.join(out, "roads", "*.gtnd"))):
        cell, l = layers(f, dicts, ("roads",))
        r = l.get("roads")
        if r is None:
            continue
        vals = [mark.get(int(i)) for i in r.id]
        r.columns.pop("dead", None)
        if any(vals):
            own = sorted({v for v in vals if v}, key=lambda v: (v != "1", v))
            code = {v: i + 1 for i, v in enumerate(own)}
            assert not r.gdict.get("dead")
            r.columns["dead"], r.local["dead"] = np.array([code.get(v, 0) for v in vals], np.int64), own
            r.columns = {p: r.columns[p] for p in sorted(r.columns)}
        cell["roads"] = r.encode()
        size = os.path.getsize(f)
        before += size
        after += gtnd.write_cell(f, list(cell.items()), pack)       # (beside its place and renamed over it: never through a hard link)
    print(f"roads: {before / 1e6:.2f} -> {after / 1e6:.2f} MB ({name})")
    import bake_global
    bake_global.slim_only(out)


def survey(g, path, towns):
    names, c = np.array(g["names"]), g["changed"]
    kind = names[g["kinds"][g["way"]]]
    mid = (g["a"] + g["b"]) // 2
    E, N = g["E"][mid], g["N"][mid]
    town = in_towns(g, towns) if towns else np.zeros(len(E), bool)
    km = g["length"] / 1000
    dead = g["dead"] > 0
    print("\nall dead ends under 500 m, by class: stretches, km | of them marked (no surface tag, no bridge or tunnel) stretches, ways, km, in built-up areas ways, km | only by the driveway rule ways, km")
    for k in [k for k in g["names"] if (kind[dead] == k).any()]:
        m = dead & (kind == k)
        d, t, r2 = m & c, m & c & town, m & c & (g["plain"] == 0)
        print(f"  {k:14s} {m.sum():7d} {km[m].sum():8.0f} | {d.sum():7d} {len(np.unique(g['way'][d])):7d} {km[d].sum():8.0f} | {len(np.unique(g['way'][t])):7d} {km[t].sum():8.0f} | {len(np.unique(g['way'][r2])):7d} {km[r2].sum():8.0f}")
    d = c
    print(f"  total marked: {len(np.unique(g['way'][d]))} ways, {km[d].sum():.0f} km; in built-up areas {len(np.unique(g['way'][d & town]))} ways, {km[d & town].sum():.0f} km")
    tails = (g["plain"] > 0) & ~dead & np.isin(kind, STREET) & ~g["surf"][g["way"]] & ~g["struct"][g["way"]]
    print(f"  street ends under 500 m from the last driveway but over 500 m from the last street, left as asphalt: {len(np.unique(g['way'][tails]))} ways, {km[tails].sum():.0f} km")
    allk = {k: km[kind == k].sum() for k in g["names"]}
    print("  the whole network, km by class:", {k: round(v) for k, v in allk.items()})
    tag = g["surf"][g["way"]]
    m = dead & np.isin(kind, MARKED)
    print(f"  dead ends of the marked classes with a surface tag (kept as tagged): {len(np.unique(g['way'][m & tag]))} ways, {km[m & tag].sum():.0f} km")
    import pyproj
    back = pyproj.Transformer.from_crs(25833, 4326, always_xy=True)
    rng = np.random.default_rng(20261226)
    with open(path, "w") as f:
        f.write("lat\tlon\tclass\tm\tin built-up area\trule\tway\n")
        street = d & np.isin(kind, STREET)
        for pool, n in ((street & town, 10), (street & ~town, 5), (d & (kind == "service") & town, 3), (d & (kind == "service") & ~town, 2)):
            for e in rng.choice(np.flatnonzero(pool), n, replace=False):
                lon, lat = back.transform(E[e], N[e])
                f.write(f"{lat:.5f}\t{lon:.5f}\t{kind[e]}\t{g['length'][e]:.0f}\t{'yes' if town[e] else 'no'}\t{'driveways are no junctions' if g['plain'][e] == 0 else 'plain'}\t{g['ids'][g['way'][e]]}\n")
    np.savez_compressed(path + ".npz", ids=g["ids"][g["way"][dead]], E=E[dead], N=N[dead], plain=g["plain"][dead], length=g["length"][dead], changed=c[dead], town=town[dead], kind=kind[dead])


def self_test():
    """Small maps with their answers. Edges (node, node, metres, class)."""
    def run(edges, anchors=()):
        names = sorted({n for e in edges for n in e[:2]})
        i = {n: k for k, n in enumerate(names)}
        kind = [e[3] for e in edges]
        d, _ = solve(len(names), np.array([i[e[0]] for e in edges]), np.array([i[e[1]] for e in edges]), np.array([float(e[2]) for e in edges]), np.array([k in ACCESS for k in kind]),
                  np.array([k in STREET for k in kind]), np.array([n in anchors for n in names]), MAX_M, LOOP_M)
        return "".join("x" if v else "." for v in d)
    T, R, S = "tertiary", "residential", "service"
    main = [("m0", "a", 900, T), ("a", "m1", 900, T)]
    assert run(main + [("a", "b", 300, R)]) == "..x"
    assert run(main + [("a", "b", 600, R)]) == "..."
    assert run(main + [("a", "b", 300, R), ("b", "c", 150, R)]) == "..xx", "split ways are one road"
    assert run(main + [("a", "b", 300, R), ("b", "c", 250, S)]) == "....", "550 m in all"
    assert run(main + [("a", "b", 300, R), ("b", "c", 100, R), ("b", "d", 700, R)]) == "...x.", "from the last junction"
    assert run(main + [("a", "b", 300, R)], anchors=("b",)) == "...", "ends at a car park"
    assert run(main + [("a", "b", 200, R), ("b", "h1", 20, S), ("b", "c", 100, R), ("c", "h2", 30, S)]) == "..xxxx", "a cul-de-sac with driveways is one road"
    assert run(main + [("a", "b", 450, R), ("b", "h1", 20, S), ("b", "c", 100, R)]) == "...x.", "550 m of street is not short, with or without a driveway near its end"
    assert run(main + [("a", "b", 200, R), ("b", "b2", 40, R), ("b2", "b", 40, R)]) == "..xxx", "a turning loop belongs to the end"
    assert run(main + [("a", "b", 200, R), ("b", "b", 80, R)]) == "..xx"
    assert run(main + [("a", "b", 200, R), ("b", "c", 900, "track")]) == "....", "goes on as a long track"
    assert run([("p", "q", 300, R)]) == "x"
    print("self test ok")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out"); ap.add_argument("--survey"); ap.add_argument("--towns"); ap.add_argument("--self-test", action="store_true")
    a = ap.parse_args()
    self_test()
    if a.out:
        g = analyse(os.path.expanduser(a.out))
        if a.survey:
            survey(g, a.survey, a.towns)
        else:
            m = marks(g)
            print(f"{len(m)} ways marked, {sum(v != '1' for v in m.values())} of them in part")
            write(os.path.expanduser(a.out), m)
