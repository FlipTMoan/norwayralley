#!/usr/bin/env python3
"""
What small roads without a surface tag are made of (owner 2026-12-26: "in cities and such asphalt is fine, but it seems to me that on the country side too many small roads are asphalt" and
"Dead en short roads(less than 500m) should be gravel"). The game drew every one of them as asphalt. This looks at the whole country in one go and marks the gravel ones in a baked bundle's
roads/ cells (attribute "dead", read by Rally.Roads.DeadEnds):

    cp -al ~/rally-bake/work/rel11-data ~/rally-bake/work/ends-data
    python3 -I bake/bake_surfaces.py --out ~/rally-bake/work/ends-data --work DIR [--check]        # --check: hit rates and kilometres only, writes no marks

DIR holds what is read besides the bundle, all from files that are on the baking machine already (raw/osm, raw/nvdb; nothing is downloaded):
    towns.gpkg   OSM landuse residential, commercial, industrial, retail       ogr2ogr -f GPKG towns.gpkg norway-latest.osm.pbf multipolygons -where "landuse in (...)" -t_srs EPSG:25833
    tags.csv     the tags of the small roads the bundle leaves out              ogr2ogr -f CSV tags.csv norway-latest.osm.pbf lines -where "highway in (...)" (osmconf attributes: TAGS)
    gates.csv    gates and toll boxes                                          ogr2ogr -f CSV gates.csv ... points -where "barrier in (...)" -lco GEOMETRY=AS_XY
    cat105.npz   every speed limit's line with its road's category (E R F K P S) from raw/nvdb/105: the category of nearly every road

Order, best source first: 1 the surface tag, 2 NVDB's registered surface (both before the mark in the game), 3 outside built-up areas a dead end under 500 m is gravel, 4 the tag or registered surface of the
rest of the same road, 5 an estimate from everything else that is known of the road (FEATURES), learnt from the roads that have a tag. Built-up: see town_rule.
One answer per road (ways that follow on from each other, or share their name and class), so a road never changes back and forth.
"""
import argparse, glob, os, sys, time
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_dead_ends as ends, gtnd, slim_bundle

JUDGED = ("unclassified", "residential", "living_street", "service", "road")
UNPAVED = {"gravel", "unpaved", "dirt", "ground", "compacted", "fine_gravel", "earth", "grass", "sand", "mud", "pebblestone"}   # ProfileGrader.Unpaved
CATEGORY = {"E": 0, "R": 0, "F": 1, "K": 2, "P": 3, "S": 4}
FEATURES = ("class", "category", "service", "access", "speed", "named", "lit", "sidewalk", "lanes", "width", "oneway", "length", "road length", "dead end", "houses", "house size", "near a town", "gate",
            "gravel near, class", "gravel near, category", "gravel near", "north", "east", "limit sign", "track grade", "smooth")
APRON = "<>"


def tick(t0, what):
    print(f"  {what} ({time.time() - t0:.0f} s)", flush=True)


def samples(g, share=(0.1, 0.3, 0.5, 0.7, 0.9)):
    """Points along every way: (ways, len(share)) E, N."""
    first, n = g["first"], g["counts"]
    step = np.zeros(len(g["E"]))
    step[1:] = np.hypot(np.diff(g["E"]), np.diff(g["N"]))
    step[first] = 0
    run = np.cumsum(step)
    start, total = run[first], run[first + n - 1] - run[first]
    out = []
    for s in share:
        at = start + s * total
        k = np.clip(np.searchsorted(run, at, side="right") - 1, first, first + np.maximum(n - 2, 0))
        d = np.maximum(run[np.minimum(k + 1, len(run) - 1)] - run[k], 1e-9)
        f = np.clip((at - run[k]) / d, 0, 1)
        k1 = np.minimum(k + 1, first + n - 1)
        out.append((g["E"][k] + f * (g["E"][k1] - g["E"][k]), g["N"][k] + f * (g["N"][k1] - g["N"][k])))
    return np.stack([o[0] for o in out], 1), np.stack([o[1] for o in out], 1), total


def nearest(P, n, E, N, reach, step=6.0):
    """Index of the line (points P, n[k] of them for line k) nearest to each point within reach (-1 none), from points every `step` m along the lines."""
    from scipy.spatial import cKDTree
    line = np.repeat(np.arange(len(n)), n)
    d = np.concatenate([P[1:] - P[:-1], [[0.0, 0.0]]])
    d[:-1][line[1:] != line[:-1]] = 0                      # from one line's end to the next one's start: nothing
    k = np.maximum(np.ceil(np.hypot(d[:, 0], d[:, 1]) / step), 1).astype(np.int64)
    at = np.repeat(np.arange(len(P)), k)
    f = (np.arange(len(at)) - np.repeat(np.cumsum(k) - k, k)) / k[at]
    dist, i = cKDTree(P[at] + f[:, None] * d[at]).query(np.column_stack([E.ravel(), N.ravel()]), distance_upper_bound=np.hypot(reach, step / 2), workers=3)
    return np.where(i < len(at), line[at[np.minimum(i, len(at) - 1)]], -1).reshape(E.shape)


def majority(codes, k):
    """The commonest code >= 0 per row (-1 none) and its share of the row."""
    c = np.stack([(codes == v).sum(1) for v in range(k)], 1)
    best = c.argmax(1)
    m = c.max(1)
    return np.where(m > 0, best, -1), m / codes.shape[1]


def registered(out):
    """NVDB 241 as lines: (points, counts, gravel)."""
    d = ends.dictionaries(out)
    P, n, gravel = [], [], []
    for f in sorted(glob.glob(os.path.join(out, "nvdb", "*.gtnd"))):
        _, l = ends.layers(f, d, ("nvdb241",))
        l = l.get("nvdb241")
        if l is None or not len(l):
            continue
        q, (x0, y0) = l.header["q"], l.header["origin"]
        v = [str(t or "").lower() for t in l.values("1216")]
        P.append(np.column_stack([x0 + l.x * q, y0 + l.y * q])); n.append(l.points)
        # NvdbSource.surfaceKindFromMassetype: 0 asphalt, 1 gravel, -1 not said
        gravel.append(np.array([-1 if not t else int(t == "grus" or t.startswith(("enkel overflatebehandling grus", "dobbel overflatebehandling grus"))
                                or "grus" in t and not any(w in t for w in ("asfalt", "emulsjon", "olje"))) for t in v]))
    P, n, gravel = np.concatenate(P), np.concatenate(n), np.concatenate(gravel)
    ok = (n >= 2) & (gravel >= 0)
    return P[np.repeat(ok, n)], n[ok], gravel[ok]


def houses(out):
    """Every building's middle, its size (m2) and whether it is a block, shop, works or the like."""
    d = ends.dictionaries(out)
    E, N, A, big = [], [], [], []
    town = {"apartments", "commercial", "industrial", "retail", "office", "warehouse", "hotel", "school", "hospital", "public", "supermarket", "university", "kindergarten", "civic", "train_station", "dormitory"}
    for f in sorted(glob.glob(os.path.join(out, "osm", "*.gtnd"))):
        _, l = ends.layers(f, d, ("osmb",))
        l = l.get("osmb")
        if l is None or not len(l):
            continue
        q, (x0, y0) = l.header["q"], l.header["origin"]
        first_part = np.cumsum(l.parts) - l.parts
        start = (np.cumsum(l.points) - l.points)[np.minimum(first_part, len(l.points) - 1)]
        n = l.points[np.minimum(first_part, len(l.points) - 1)]
        x, y = l.x.astype(float), l.y.astype(float)
        cx, cy = np.concatenate([[0], np.cumsum(x)]), np.concatenate([[0], np.cumsum(y)])
        nn = np.maximum(n, 1)
        lon, lat = x0 + (cx[start + n] - cx[start]) / nn * q, y0 + (cy[start + n] - cy[start]) / nn * q
        nxt = np.arange(len(x)) + 1
        last = start + n - 1
        nxt[last] = start
        nxt = np.minimum(nxt, len(x) - 1)
        X, Y = x * q * 111320 * np.cos(np.radians(y0)), y * q * 111320
        X0, Y0 = X[np.repeat(start, n)] if False else X, Y
        cr = np.concatenate([[0], np.cumsum(X0 * Y0[nxt] - X0[nxt] * Y0)])
        area = np.abs(cr[start + n] - cr[start]) / 2
        E.append(lon); N.append(lat); A.append(area)
        big.append(np.array([v in town for v in l.values("building")]))
    lon, lat, A, big = map(np.concatenate, (E, N, A, big))
    import pyproj
    e, n = pyproj.Transformer.from_crs(4326, 25833, always_xy=True).transform(lon, lat)
    return np.asarray(e), np.asarray(n), np.clip(A, 0, 50000), big


def built_up(work, E, N):
    import shapely, sqlite3
    db = sqlite3.connect(os.path.join(work, "towns.gpkg"))
    table, col = db.execute("select table_name, column_name from gpkg_geometry_columns").fetchone()
    rows = list(db.execute(f'select "{col}", landuse from "{table}"'))
    polys = shapely.make_valid(shapely.from_wkb([b[8 + (0, 32, 48, 48, 64)[(b[3] >> 1) & 7]:] for b, _ in rows]))
    home = np.array([l == "residential" for _, l in rows])
    q = shapely.STRtree(polys).query(shapely.points(E.ravel(), N.ravel()), predicate="within")
    inside, work_area = np.zeros(E.size, bool), np.zeros(E.size, bool)
    inside[q[0]] = True
    work_area[q[0][~home[q[1]]]] = True
    return inside.reshape(E.shape).mean(1) >= 0.5, work_area.reshape(E.shape).mean(1) >= 0.5


def roads_of(g, names):
    """The road each way belongs to: ways that follow on from each other over a plain node, or share a node, their name and their class."""
    from scipy.sparse import coo_matrix
    from scipy.sparse.csgraph import connected_components
    n = len(g["ids"])
    ew, a, b = g["way"], g["node_a"], g["node_b"]
    deg = np.bincount(a, minlength=g["nodes"]) + np.bincount(b, minlength=g["nodes"])
    node, way = np.concatenate([a, b]), np.concatenate([ew, ew])
    o = np.argsort(node, kind="stable")
    node, way = node[o], way[o]
    i, j = way[:-1], way[1:]
    same = node[:-1] == node[1:]
    judged = np.isin(np.array(g["names"])[g["kinds"]], JUDGED)
    plain = same & (deg[node[:-1]] == 2) & judged[i] & judged[j]
    u, v = [i[plain]], [j[plain]]
    # one name through a junction: every way at the node with it
    m = judged[way] & (names[way] > 0)
    key = node[m] * (names.max() + 1) + names[way[m]]
    o = np.argsort(key, kind="stable")
    key, w = key[o], way[m][o]
    s = (key[:-1] == key[1:]) & (g["kinds"][w[:-1]] == g["kinds"][w[1:]])
    u.append(w[:-1][s]); v.append(w[1:][s])
    u, v = np.concatenate(u), np.concatenate(v)
    return connected_components(coo_matrix((np.ones(len(u), np.int8), (u, v)), shape=(n, n)), directed=False)[1]


def share_near(E, N, known, gravel, group, road, k=40, reach=15000):
    """For every way the share of gravel among the k nearest known ways of its group (its own road left out), drawn to the group's mean where few are near."""
    from scipy.spatial import cKDTree
    out = np.full(len(E), np.nan)
    for v in np.unique(group):
        m = group == v
        t = np.flatnonzero(m & known)
        if v < 0 or len(t) < 50:
            continue
        mean = gravel[t].mean()
        at = np.flatnonzero(m)
        d, i = cKDTree(np.column_stack([E[t], N[t]])).query(np.column_stack([E[at], N[at]]), k=min(k, len(t)), distance_upper_bound=reach, workers=2)
        ok = i < len(t)
        i = np.where(ok, i, 0)
        ok &= road[t][i] != road[at][:, None]
        w = ok / (300 + np.where(ok, d, 0))
        prior = 3 / 3000
        out[at] = ((w * gravel[t][i]).sum(1) + prior * mean) / (w.sum(1) + prior)
    return out


def read_tags(work, ids):
    import pandas as pd
    t = pd.read_csv(os.path.join(work, "tags.csv"), dtype=str, low_memory=False).drop_duplicates("osm_id")
    t["osm_id"] = t["osm_id"].astype(np.int64)
    return t.set_index("osm_id").reindex(ids)


def number(col):
    import pandas as pd
    return pd.to_numeric(col.str.extract(r"(\d+(?:\.\d+)?)")[0], errors="coerce").to_numpy()


def gather(out, work):
    t0 = time.time()
    g = ends.analyse(out)
    names = np.array(g["names"])
    kind = names[g["kinds"]]
    ids = g["ids"]
    E, N, total = samples(g)
    tick(t0, "points along the ways")
    t = read_tags(work, ids)
    import pandas as pd
    code = lambda col: pd.factorize(t[col])[0]
    c = np.load(os.path.join(work, "cat105.npz"))
    near = nearest(c["P"], c["N"], E, N, 12.0)
    codes = np.array([CATEGORY.get(x, -1) for x in c["C"]])
    category, share = majority(np.where(near >= 0, codes[near], -1), 5)
    category[share < 0.4] = -1
    limit = np.where(near[:, 2] >= 0, c["V"][near[:, 2]], 0)
    tick(t0, "NVDB's road category")
    P, n, gr = registered(out)
    near = nearest(P, n, E, N, 6.0)
    reg, share = majority(np.where(near >= 0, gr[near], -1), 2)
    reg[share < 0.5] = -1
    tick(t0, "registered surfaces")
    town, work_area = built_up(work, E, N)
    he, hn, area, block = houses(out)
    from scipy.spatial import cKDTree
    tree = cKDTree(np.column_stack([he, hn]))
    mid = np.column_stack([E[:, 2], N[:, 2]])
    d, i = tree.query(mid, k=12, distance_upper_bound=80, workers=2)
    ok = i < len(he)
    i0 = np.where(ok, i, 0)
    count = ok.sum(1)
    size = np.where(ok, area[i0], 0).sum(1) / np.maximum(count, 1)
    blocks = (ok & (block[i0] | (area[i0] > 600))).sum(1)
    tick(t0, f"{len(he)} buildings")
    gates = pd.read_csv(os.path.join(work, "gates.csv"))
    import pyproj
    ge, gn = pyproj.Transformer.from_crs(4326, 25833, always_xy=True).transform(gates["X"].to_numpy(), gates["Y"].to_numpy())
    gate = np.min([cKDTree(np.column_stack([ge, gn])).query(np.column_stack([E[:, k], N[:, k]]), distance_upper_bound=30, workers=2)[0] for k in range(5)], 0) < 30
    surface = t["surface"].to_numpy(dtype=object)
    # The bundle's own tag decides what the game sees; the value comes from the same map.
    tagged = g["surf"]
    value = np.array([isinstance(s, str) and s in UNPAVED for s in surface])
    known_value = np.array([isinstance(s, str) for s in surface]) & tagged
    name = pd.factorize(t["name"])[0] + 1
    road = roads_of(g, name)
    dead_m = np.bincount(g["way"], weights=g["length"] * (g["dead"] > 0), minlength=len(ids))
    dead = dead_m > 0.5 * np.maximum(total, 1e-6)
    judged = np.isin(kind, JUDGED)
    tick(t0, "roads, gates, tags")
    g.update(kind=kind, total=total, category=category, limit=limit, reg=reg, town=town, work_area=work_area, count=count, size=size, blocks=blocks, gate=gate, tagged=tagged, gravel=value, known=known_value & judged,
             road=road, dead_way=dead, judged=judged, tags=t, mid=mid, name=name, code=code, dead_m=dead_m)
    return g


def learn_from(g):
    """The ways the estimate is learnt from and what they are: the tagged ones, and streets and public roads whose surface NVDB has (not service roads: the line beside them is the road they leave)."""
    more = g["judged"] & ~g["tagged"] & (g["reg"] >= 0) & (g["kind"] != "service")
    return g["known"] & g["judged"] | more, np.where(more, g["reg"] == 1, g["gravel"])


def features(g, known, value):
    """One row per way; `known`: the ways whose surface (`value`: gravel) may be used for their neighbours."""
    t, kind = g["tags"], g["kind"]
    k = np.isin(kind, JUDGED)
    cls = np.select([kind == x for x in JUDGED], range(len(JUDGED)), -1)
    e, n = g["mid"][:, 0], g["mid"][:, 1]
    serv = t["service"].map({"driveway": 1, "parking_aisle": 2, "alley": 3}).fillna(0).to_numpy() + 4 * (t["service"].notna() & ~t["service"].isin(["driveway", "parking_aisle", "alley"])).to_numpy()
    acc = t["access"].fillna(t["motor_vehicle"]).fillna(t["vehicle"])
    acc = np.select([acc.isin(["private", "no"]), acc.isin(["permissive", "destination", "customers", "agricultural", "forestry", "delivery"]), acc.isin(["yes", "public"])], [1, 2, 3], 0)
    road_m = np.bincount(g["road"], weights=g["total"])[g["road"]]
    sub = np.flatnonzero(k)
    put = lambda v: _spread(v, sub, len(k))
    near = lambda group: put(share_near(e[sub], n[sub], known[sub], value[sub].astype(float), group[sub], g["road"][sub]))
    grade = number(t["tracktype"])
    smooth = t["smoothness"].map({"excellent": 0, "good": 1, "intermediate": 2, "bad": 3, "very_bad": 4, "horrible": 5, "very_horrible": 6, "impassable": 7}).to_numpy(dtype=float)
    return np.column_stack([cls, g["category"], serv, acc, number(t["maxspeed"]), (g["name"] > 0), (t["lit"] == "yes"), t["sidewalk"].notna() & ~t["sidewalk"].isin(["no", "none"]), number(t["lanes"]), number(t["width"]),
                            (t["oneway"] == "yes"), g["total"], road_m, g["dead_way"], g["count"], g["size"], g["town"], g["gate"], near(cls), near(np.where(g["category"] >= 0, g["category"], -1)), near(np.zeros(len(k), int)),
                            n / 1000, e / 1000, g["limit"], grade, smooth]).astype(np.float32)


def _spread(v, at, n):
    out = np.full(n, np.nan)
    out[at] = v
    return out


def model():
    from sklearn.ensemble import HistGradientBoostingClassifier
    return HistGradientBoostingClassifier(max_iter=250, learning_rate=0.08, max_leaf_nodes=31, min_samples_leaf=100, l2_regularization=1.0, random_state=1)


def per_road(g, p, rows):
    """The mean of p over each road's ways (by length) among `rows`, for every way."""
    w = np.where(rows, np.maximum(g["total"], 1), 0)
    s, m = np.bincount(g["road"], weights=w * np.where(rows, p, 0)), np.bincount(g["road"], weights=w)
    return (s / np.maximum(m, 1e-9))[g["road"]], (m > 0)[g["road"]]


def check(g):
    """Hides the surface tag of whole blocks of 40 km and asks the rule; and asks it about the roads whose surface NVDB has and the map has not."""
    truth = g["known"] & g["judged"]
    learn, value = learn_from(g)
    rural = ~g["town"]
    block = (g["mid"][:, 0] // 40000).astype(int) * 1000 + (g["mid"][:, 1] // 40000).astype(int)
    fold = np.random.default_rng(5).permutation(int(block.max()) + 1 - min(0, int(block.min())))[block - min(0, int(block.min()))] % 5
    p = np.full(len(g["ids"]), np.nan)
    for f in range(5):
        train, test = learn & (fold != f), g["judged"] & (fold == f)
        X = features(g, train, value)
        m = model().fit(X[train], value[train])
        p[test] = m.predict_proba(X[test])[:, 1]
        print(f"    fold {f}: learnt from {train.sum()} ways", flush=True)
    q, _ = per_road(g, p, g["judged"])
    say = q > 0.5
    say_all = np.where(rural & g["dead_way"], True, say)
    km = g["total"] / 1000
    def table(title, rows, gravel):
        print(f"\n  {title}\n    class          ways      km   gravel in truth | right today (asphalt)  right with the estimate  with short dead ends gravel too | asphalt called gravel, gravel called asphalt (km share)")
        for k in JUDGED[:4] + ("all",):
            m = rows & ((g["kind"] == k) if k != "all" else True)
            if m.sum() < 50:
                continue
            w = km[m] / km[m].sum()
            t, a, b = gravel[m], say[m], say_all[m]
            print(f"    {k:13s} {m.sum():6d} {km[m].sum():7.0f}   {100 * (w * t).sum():5.1f} % | {100 * (w * ~t).sum():5.1f} %   {100 * (w * (a == t)).sum():5.1f} %   {100 * (w * (b == t)).sum():5.1f} % |  {100 * (w * (a & ~t)).sum():5.1f} %  {100 * (w * (~a & t)).sum():5.1f} %")
    table("rural roads with a surface tag, hidden in blocks of 40 km", truth & rural, g["gravel"])
    table("the same in built-up areas", truth & ~rural, g["gravel"])
    table("rural roads without a tag whose surface NVDB has registered", g["judged"] & rural & ~g["tagged"] & (g["reg"] >= 0), g["reg"] == 1)
    table("the same in built-up areas", g["judged"] & ~rural & ~g["tagged"] & (g["reg"] >= 0), g["reg"] == 1)
    garden, m = town_rule(g), truth & ~rural & (g["kind"] == "service")
    for name, rows in (("house gardens' drives", m & garden), ("other service roads", m & ~garden)):
        print(f"    built-up, {name}: {rows.sum()} tagged, {km[rows].sum():.0f} km, gravel in truth {100 * np.average(g['gravel'][rows], weights=km[rows]):.0f} %")
    print("\n  gravel in truth by NVDB's category (rural, tagged): " + ", ".join(f"{n} {100 * np.average(g['gravel'][m], weights=km[m]):.0f} % of {km[m].sum():.0f} km" for n, c in (("E/R", 0), ("F", 1), ("K", 2), ("P", 3), ("S", 4), ("none", -1))
          for m in [truth & rural & (g["category"] == c)] if m.sum() > 20))
    return q


def town_rule(g):
    """
    In a built-up area every street is asphalt. A drive there is gravel only where it is a house garden's: a short dead end that is no parking aisle or alley, in a residential area, with one to
    eleven small buildings (under 200 m2 on average, no block of flats, shop, works, school or other large building) within 80 m of its middle.
    """
    serv = g["tags"]["service"].fillna("").to_numpy()
    garden = (g["kind"] == "service") & g["dead_way"] & ~np.isin(serv, ("parking_aisle", "alley", "emergency_access", "drive-through")) & ~g["work_area"] & (g["count"] >= 1) & (g["count"] < 12) & (g["blocks"] == 0) & (g["size"] < 200)
    return garden


def decide(g, p):
    """gravel per way for every judged way without a tag (True: marked), from the estimate p and the better sources before it."""
    q, _ = per_road(g, p, g["judged"])
    # What the tag or the register says of the rest of the road, where that is a quarter of it or 200 m.
    said = g["judged"] & (g["known"] | (g["reg"] >= 0))
    value = np.where(g["known"], g["gravel"], g["reg"] == 1).astype(float)
    m, _ = per_road(g, value, said)
    length = np.bincount(g["road"], weights=np.where(g["judged"], g["total"], 0))[g["road"]]
    known = np.bincount(g["road"], weights=np.where(said, g["total"], 0))[g["road"]]
    strong = known >= np.minimum(200, 0.25 * length)
    rural = np.where(strong & (known > 0), m > 0.5, q > 0.5)
    return np.where(g["town"], town_rule(g), rural | g["dead_way"]) & g["judged"] & ~g["tagged"], q


def marks(g, gravel):
    """{way id: mark}: whole ways, else the short dead ends of rural ways that are asphalt otherwise; "<" / ">" where the start / end meets asphalt."""
    n = len(g["ids"])
    paved = np.where(g["tagged"], ~g["gravel"], np.where(g["reg"] >= 0, g["reg"] == 0, g["kind"] != "track"))
    paved &= ~gravel
    a, b, w = g["node_a"], g["node_b"], g["way"]
    tail = g["changed"] & ~g["town"][w] & ~gravel[w]                      # a dead end's stretch on a way that stays asphalt
    asphalt_here = paved[w] & ~tail
    meets = np.zeros(g["nodes"], bool)
    meets[a[asphalt_here]] = True
    meets[b[asphalt_here]] = True
    first, last = np.full(n, -1), np.full(n, -1)
    e = np.arange(len(w))
    last[w] = e                                                          # stretches of a way stand in its order
    first[w[::-1]] = e[::-1]
    out = {}
    for k in np.flatnonzero(gravel & ~g["struct"]):
        out[int(g["ids"][k])] = "1" + ("<" if meets[a[first[k]]] else "") + (">" if meets[b[last[k]]] else "")
    t = np.flatnonzero(tail)
    for k, group in ends._groups(w[t], t):
        f, runs = g["first"][k], []
        for x in group:
            i, j = int(g["a"][x] - f), int(g["b"][x] - f)
            if runs and runs[-1][1] == i:
                runs[-1][1:] = [j, runs[-1][2], bool(meets[b[x]])]
            else:
                runs.append([i, j, bool(meets[a[x]]), bool(meets[b[x]])])
        out[int(g["ids"][k])] = ",".join(f"{i}-{j}" + ("<" if s else "") + (">" if z else "") for i, j, s, z in runs)
    return out


def report(g, gravel, q, path):
    km = g["total"] / 1000
    print("\n  km drawn as asphalt before -> after, by class (rural | built-up); ways that change")
    free = g["judged"] & ~g["tagged"] & (g["reg"] < 0)
    base = np.where(g["tagged"], ~g["gravel"], np.where(g["reg"] >= 0, g["reg"] == 0, True))
    now = base & ~(gravel & (g["reg"] < 0))
    for k in JUDGED[:4]:
        row = []
        for area in (~g["town"], g["town"]):
            m = (g["kind"] == k) & area
            row.append(f"{km[m & base].sum():7.0f} -> {km[m & now].sum():7.0f} of {km[m].sum():7.0f} km, {(m & base & ~now).sum():6d} ways")
        print(f"    {k:13s} " + " | ".join(row))
    for area, name in ((~g["town"], "rural"), (g["town"], "built-up")):
        m = g["judged"] & area
        print(f"    {name}: {km[m & base].sum():.0f} -> {km[m & now].sum():.0f} km of asphalt; without a tag or register {km[m & free].sum():.0f} km, of these gravel now {km[m & free & gravel].sum():.0f} km")
    import pyproj
    back = pyproj.Transformer.from_crs(25833, 4326, always_xy=True)
    rng = np.random.default_rng(20261227)
    cat = np.array(["-", "E/R", "F", "K", "P", "S"])
    with open(path, "w") as f:
        f.write("lat\tlon\tclass\tcategory\tm\tdead end\testimate gravel\tnow\tname\tway\n")
        pool = free & ~g["town"] & (g["kind"] != "service") & (g["total"] > 150)
        for k in rng.choice(np.flatnonzero(pool), 20, replace=False):
            lon, lat = back.transform(*g["mid"][k])
            nm = g["tags"]["name"].iloc[k]
            f.write(f"{lat:.5f}\t{lon:.5f}\t{g['kind'][k]}\t{cat[g['category'][k] + 1]}\t{g['total'][k]:.0f}\t{'yes' if g['dead_way'][k] else 'no'}\t{q[k]:.2f}\t{'gravel' if gravel[k] else 'asphalt'}\t{nm if isinstance(nm, str) else ''}\t{g['ids'][k]}\n")


if __name__ == "__main__":
    ap = argparse.ArgumentParser()
    ap.add_argument("--out", required=True); ap.add_argument("--work", required=True); ap.add_argument("--check", action="store_true")
    a = ap.parse_args()
    import pickle
    keep = os.path.join(a.work, "gathered.pickle")            # reading takes two minutes; delete it when a source changes
    if os.path.exists(keep):
        g = pickle.load(open(keep, "rb"))
    else:
        g = gather(os.path.expanduser(a.out), a.work)
        g.pop("code")
        pickle.dump(g, open(keep, "wb"), protocol=4)
    if a.check:
        check(g)
    learn, value = learn_from(g)
    X = features(g, learn, value)
    m = model().fit(X[learn], value[learn])
    p = np.full(len(g["ids"]), np.nan)
    p[g["judged"]] = m.predict_proba(X[g["judged"]])[:, 1]
    gravel, q = decide(g, p)
    report(g, gravel, q, os.path.join(a.work, "rural20.tsv"))
    if not a.check:
        mark = marks(g, gravel)
        print(f"{len(mark)} ways marked, {sum(v[0] != '1' or '-' in v for v in mark.values())} of them in part")
        ends.write(os.path.expanduser(a.out), mark)
