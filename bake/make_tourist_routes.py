#!/usr/bin/env python3
"""
The 18 National Tourist Routes of CHOOSE ROUTE, made in advance (owner 2026-12-24: "The national tourist routes takes some time to load"):

  unity/Assets/WebGLTemplates/Rally/tourist/routes.json          the list: name, length, line for the map, stages with their ends' names
  unity/Assets/WebGLTemplates/Rally/tourist/<route>-<stage>.txt  one stage's driving line, there and (second line) back, polyline6
  unity/Assets/_Rally/Runtime/Gameplay/Resources/TouristRoutes.txt   the stages' ids, names and ends for C# (Gameplay/TouristStages.cs)

The routes are NVDB 777 (Turistveg, NLOD): lines with side roads, two roads to the same place and ferry crossings. STAGES below names the
points each drive goes through; between them the line follows NVDB's, and OSRM (OpenStreetMap's roads, ODbL) is asked through a point every
few kilometres of it, because its own way from end to end is the fastest one: it took the E6 past Helgelandskysten and the tunnel under
Aurlandsfjellet. A drive is cut where it follows a ferry line (NVDB 770; the game has no ferry to board): each road between two quays is a
stage of its own.

Usage:  python3 -I bake/make_tourist_routes.py [--raw ~/rally-bake/raw/nvdb] [--cache DIR]
Needs shapely 2, pyproj and networkx; asks router.project-osrm.org and Kartverket's place names (answers are kept in --cache).
"""
import argparse, gzip, hashlib, itertools, json, math, os, re, time, urllib.parse, urllib.request
import networkx as nx
from pyproj import Transformer
from shapely.geometry import LineString, MultiLineString, Point

HERE = os.path.dirname(os.path.abspath(__file__))
UNITY = os.path.join(HERE, "..", "unity", "Assets")
OSRM = "https://router.project-osrm.org/route/v1/driving/"
PLACES = "https://ws.geonorge.no/stedsnavn/v1/punkt"
VIA_M = 5000        # a point on the tourist route every so far
QUAY_M = 150        # a stage's end stands this far from the ferry quay
END_M = 20          # and this far in from the route's own end, which is a junction
MIN_STAGE_M = 3000  # a shorter piece between two quays is not a drive
MAP_M = 25          # the map line's simplification
to_ll = Transformer.from_crs(25833, 4326, always_xy=True)
to_utm = Transformer.from_crs(4326, 25833, always_xy=True)

# Each route's drives as points (lat, lon) in driving order, from NVDB's own part ends; a route not named here is one drive between its two
# farthest ends. The first drive of a route is its main one, the others its side roads and second ways (5 km and more).
STAGES = {
    "Gaularfjellet": [[(61.2106, 6.5283), (61.4423, 6.0008)], [(61.3393, 6.1306), (61.3265, 5.8017)]],
    "Hardanger": [[(60.5297, 6.7284), (60.3728, 6.1438), (59.9470, 6.5841)]],
    "Helgelandskysten": [[(65.1307, 12.1182), (67.2461, 14.7239)], [(65.4957, 12.2485), (65.3960, 12.0973)]],
    "Lofoten": [[(67.8805, 12.9785), (68.4561, 15.2024)], [(68.0724, 13.3338), (68.0353, 13.3479)], [(68.1566, 13.5271), (68.2122, 13.5212)],
                [(68.2277, 13.7350), (68.2663, 13.5896)], [(68.2517, 13.7712), (68.3082, 13.6774)], [(68.2062, 14.2398), (68.1569, 14.2069)]],
    "Rondane": [[(61.6840, 10.1281), (62.1289, 10.0001)], [(61.7862, 10.2293), (61.7826, 10.4086)]],
    "Ryfylke": [[(58.9141, 6.0776), (59.6483, 6.3489)], [(59.6483, 6.3491), (59.8290, 6.8206), (59.4036, 6.1999)]],
    "Senja": [[(69.3628, 17.0541), (69.5058, 17.9022)], [(69.4855, 17.4867), (69.5211, 17.4389)], [(69.4847, 17.8443), (69.5453, 17.6715)]],
}
# The names of ends where the nearest place name is not what the road is known by: (lat, lon) rounded to 2 decimals.
NAMES = {
    (58.79, 5.59): "Bore", (58.30, 6.67): "Flekkefjord", (61.27, 8.86): "Garli", (61.62, 8.97): "Hindsæter", (61.68, 10.13): "Venabygdsfjellet",
    (61.79, 10.23): "Enden", (68.07, 13.33): "Kilan", (68.46, 15.20): "Raftsundet", (61.44, 6.00): "Moskog", (61.34, 6.13): "Eldalsosen",
    (58.91, 6.08): "Oanes", (59.26, 6.16): "Nesvik", (59.40, 6.20): "Lovraeidet", (61.94, 7.26): "Ospeli", (62.01, 7.39): "Langvatnet",
    (62.28, 7.19): "Linge", (62.53, 7.74): "Sogge", (63.01, 7.43): "Kårvåg", (69.52, 17.44): "Mefjordvær", (60.53, 6.73): "Granvin",
    (70.17, 28.57): "Varangerbotn", (59.95, 6.58): "Låtefoss", (65.58, 12.30): "Horn", (65.58, 12.39): "Anddalsvågen", (65.40, 12.10): "Torghatten",
    (65.50, 12.25): "Brønnøysund", (66.74, 13.52): "Forøy", (66.15, 13.08): "Levang", (63.01, 7.42): "Kårvåg", (65.71, 12.46): "Forvik",
}


def parts(wkt):
    return [[tuple(map(float, p.split()[:2])) for p in m.split(",")] for m in re.findall(r"\(([^()]+)\)", wkt)]


class Web:
    """GET as JSON, each answer kept in a folder; one question a second."""
    def __init__(self, folder):
        self.folder = folder
        os.makedirs(folder, exist_ok=True)

    def get(self, url):
        f = os.path.join(self.folder, hashlib.sha256(url.encode()).hexdigest()[:24])
        if not os.path.exists(f):
            time.sleep(1.1)
            with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": "tourist-route-bake/1.0"}), timeout=60) as r:
                data = r.read()
            with open(f, "wb") as o:
                o.write(data)
        with open(f, encoding="utf-8") as r:
            return json.load(r)


class Network:
    """A route's NVDB parts as a graph: joined where a part ends on or near another (a roundabout, a town the route does not claim)."""
    def __init__(self, ps, through):
        cuts = [{0.0, LineString(p).length} for p in ps]
        lines = [LineString(p) for p in ps]
        for q in map(Point, through):   # a drive may turn or pass anywhere on a part
            i = min(range(len(ps)), key=lambda i: lines[i].distance(q))
            if all(q.distance(Point(e)) > 300 for p in ps for e in (p[0], p[-1])):
                cuts[i].add(lines[i].project(q))
        joins = []
        for i, l in enumerate(lines):
            for end in (0.0, l.length):
                q = l.interpolate(end)
                near = sorted((o.distance(q), j) for j, o in enumerate(lines) if j != i)
                for d, j in near[:3]:
                    if d < 60 or (d < 3000 and (d, j) == near[0]):
                        s = lines[j].project(q)
                        cuts[j].add(s)
                        joins.append(((i, end), (j, s), d))
        self.g = nx.Graph()
        for i, l in enumerate(lines):
            c = sorted(cuts[i])
            far = [0.0, *itertools.accumulate(math.dist(p, q) for p, q in zip(ps[i], ps[i][1:]))]
            for a, b in zip(c, c[1:]):
                pts = [l.interpolate(a).coords[0]] + [p for p, d in zip(ps[i], far) if a < d < b] + [l.interpolate(b).coords[0]]
                self.g.add_edge((i, a), (i, b), w=b - a, pts=pts, at=(i, a))
        for u, v, d in joins:
            self.g.add_edge(u, v, w=d * 1.5, pts=None, at=None)
        self.nodes = {n: lines[n[0]].interpolate(n[1]).coords[0] for n in self.g.nodes}

    def path(self, a, b):
        """The way along the route from a to b (UTM points nearest its nodes)."""
        near = lambda p: min(self.nodes, key=lambda n: math.dist(self.nodes[n], p))
        ns = nx.shortest_path(self.g, near(a), near(b), weight="w")
        out = [self.nodes[ns[0]]]
        for u, v in zip(ns, ns[1:]):
            e = self.g[u][v]
            pts = [self.nodes[u], self.nodes[v]] if e["pts"] is None else e["pts"] if e["at"] == u else e["pts"][::-1]
            out += [p for p in pts if math.dist(p, out[-1]) > 0.01]
        return LineString(out)


def dry(path, ferries):
    """The roads of a path between its ferry crossings, each end QUAY_M from the quay."""
    step, runs, s0 = 50, [], None
    for i in range(int(path.length / step) + 1):
        wet = ferries.distance(path.interpolate(i * step)) < 100
        if wet and s0 is None:
            s0 = i * step
        elif not wet and s0 is not None:
            runs.append((s0, i * step))
            s0 = None
    ends = [END_M] + [x for a, b in runs if b - a > 500 for x in (a - QUAY_M, b + QUAY_M)] + [path.length - END_M]
    return [LineString(cut(list(path.coords), a, b)) for a, b in zip(ends[::2], ends[1::2]) if b - a >= MIN_STAGE_M]


def drive(web, path):
    """OSRM along path: [(lon, lat), ...] and what is still wrong. The via points move (a junction, a road beside the road) until none makes a detour."""
    n = max(1, round(path.length / VIA_M))
    at = [path.length * i / n for i in range(n)] + [path.length]
    for go in range(12):
        ll = [to_ll.transform(*path.interpolate(s).coords[0]) for s in at]
        r = web.get(OSRM + ";".join("%.6f,%.6f" % q for q in ll) + "?overview=full&geometries=geojson&steps=true&continue_straight=true")
        legs = r["routes"][0]["legs"]
        bad = [i for i, l in enumerate(legs) if abs(l["distance"] - (at[i + 1] - at[i])) > max(120, 0.04 * (at[i + 1] - at[i]))]
        moved = sorted({j for i in bad for j in (i, i + 1) if 0 < j < len(at) - 1})
        if not moved:
            break
        if go >= 6:
            at = [s for j, s in enumerate(at) if j not in moved]   # no good place for this one: the road between its neighbours
            continue
        for j in moved:
            at[j] += 370
        at = sorted(s for s in at if s < path.length - 500 or s == path.length)
    line = []
    for l in legs:
        for st in l["steps"]:
            if st["mode"] == "ferry":
                bad.append("ferry")
            line += [tuple(q) for q in st["geometry"]["coordinates"] if not line or tuple(q) != line[-1]]
    return line, bad


def cut(line, s0, s1):
    """The part of a line (UTM points) between two distances along it."""
    out, s = [], 0.0
    for a, b in zip(line, line[1:]):
        d = math.dist(a, b)
        at = lambda t: (a[0] + (b[0] - a[0]) * (t - s) / d, a[1] + (b[1] - a[1]) * (t - s) / d)
        if d > 0 and s + d > s0 and s < s1:
            out += [at(max(s, s0))] if not out else []
            out.append(at(min(s + d, s1)))
        s += d
    return out


def length(line):
    return LineString([to_utm.transform(*q) for q in line]).length


def encode(line):
    """Polyline6 (Geo/Routing/Polyline.cs)."""
    out, at = [], [0, 0]
    for lon, lat in line:
        for k, v in enumerate((round(lat * 1e6), round(lon * 1e6))):
            d = v - at[k]
            at[k] = v
            d = ~(d << 1) if d < 0 else d << 1
            while d >= 0x20:
                out.append(chr((0x20 | (d & 0x1F)) + 63))
                d >>= 5
            out.append(chr(d + 63))
    return "".join(out)


TIER = {"By": 0, "Tettsted": 0, "Tettsteddel": 1, "Bydel": 1, "Tettbebyggelse": 1, "Bygdelag (bygd)": 1, "Grend": 1, "Statistisk tettsted": 1}


def place(web, lat, lon):
    """The nearest town or village, else the nearest hamlet (as the page asked for before)."""
    named = NAMES.get((round(lat, 2), round(lon, 2)))
    if named:
        return named
    q = dict(nord=round(lat, 5), ost=round(lon, 5), koordsys=4258, radius=5000, treffPerSide=500)
    found = []
    for n in web.get(PLACES + "?" + urllib.parse.urlencode(q)).get("navn", []):
        t = TIER.get(n["navneobjekttype"].strip())
        if t is not None and n["stedsnavn"]:
            found.append((t, n["meterFraPunkt"], n["stedsnavn"][0]["skrivemåte"]))
    return min(found)[2] if found else "?"


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw/nvdb"))
    ap.add_argument("--cache", default=os.path.expanduser("~/rally-bake/raw/tourist-osrm"))
    a = ap.parse_args()
    web = Web(a.cache)
    out = os.path.join(UNITY, "WebGLTemplates", "Rally", "tourist")
    os.makedirs(out, exist_ok=True)
    def nvdb(kind):
        with gzip.open(os.path.join(a.raw, kind, "000000.json.gz")) as f:
            return json.load(f)["objekter"]
    objs = nvdb("777")
    ferries = MultiLineString([p for o in nvdb("770") if "geometri" in o for p in parts(o["geometri"]["wkt"]) if len(p) > 1])
    routes, table, written = [], [], set()
    for o in objs:
        prop = {e["id"]: e.get("verdi") for e in o["egenskaper"]}
        name, ps = prop[8129].strip(), parts(o["geometri"]["wkt"])
        whole = MultiLineString(ps)
        ends = [q for p in ps for q in (p[0], p[-1])]
        chains = [[to_utm.transform(lon, lat) for lat, lon in c] for c in STAGES.get(name, [])] or [max(itertools.combinations(ends, 2), key=lambda e: math.dist(*e))]
        net = Network(ps, [p for c in chains for p in c])
        print("%s (%.0f km in NVDB)" % (name, whole.length / 1000))
        stages = []
        for way, chain in enumerate(chains):
            pts = []
            for p, q in zip(chain, chain[1:]):
                pts += [c for c in net.path(p, q).coords if not pts or math.dist(c, pts[-1]) > 0.01]
            for path in dry(LineString(pts), ferries):
                (fwd, bad), (bwd, bad_back) = drive(web, path), drive(web, path.reverse())
                if bad or bad_back:
                    print("  CHECK: %s / %s" % (bad, bad_back))
                n = len(stages) + 1
                pa, pb = [[round(q[1], 5), round(q[0], 5)] for q in (fwd[0], fwd[-1])]
                st = {"a": pa, "b": pb, "an": place(web, *pa), "bn": place(web, *pb), "km": round(length(fwd) / 1000)}
                if way:
                    st["side"] = 1
                stages.append(st)
                fn = "%d-%d.txt" % (o["id"], n)
                written.add(fn)
                with open(os.path.join(out, fn), "w", newline="\n") as f:
                    f.write(encode(fwd) + "\n" + encode(bwd) + "\n")
                on = LineString([to_utm.transform(*q) for q in fwd]).intersection(whole.buffer(40)).length / length(fwd)
                gap = [math.dist(to_utm.transform(*x), to_utm.transform(*y)) for x, y in ((fwd[0], bwd[-1]), (fwd[-1], bwd[0]))]
                print("  %d. %s %s → %s %s  %.1f km (road %.1f, back %.1f), %.0f %% on the tourist route, %d points, ends there/back %.0f / %.0f m apart" % (
                    n, st["an"], pa, st["bn"], pb, length(fwd) / 1000, path.length / 1000, length(bwd) / 1000, 100 * on, len(fwd), *gap))
        line = [[[round(v, 5) for v in to_ll.transform(*q)[::-1]] for q in LineString(p).simplify(MAP_M).coords] for p in ps if LineString(p).length > 150]
        routes.append({"id": str(o["id"]), "name": name, "km": round(whole.length / 1000), "stages": stages, "line": line})
    routes.sort(key=lambda r: r["name"])
    with open(os.path.join(out, "routes.json"), "w", encoding="utf-8", newline="\n") as f:
        f.write("[\n" + ",\n".join(json.dumps(r, ensure_ascii=False, separators=(",", ":")) for r in routes) + "\n]\n")
    for r in routes:
        for n, s in enumerate(r["stages"], 1):
            # (a hyphen: the game's font has no dash)
            title = r["name"] if len(r["stages"]) == 1 else "%s: %s - %s" % (r["name"], s["an"], s["bn"])
            table.append("\t".join([r["id"] + "-" + str(n), title, *("%.5f" % v for v in s["a"] + s["b"])]))
    with open(os.path.join(UNITY, "_Rally", "Runtime", "Gameplay", "Resources", "TouristRoutes.txt"), "w", encoding="utf-8", newline="\n") as f:
        f.write("# The National Tourist Routes' stages: id, name, start and finish (lat, lon), tab separated. Made by bake/make_tourist_routes.py.\n")
        f.write("\n".join(table) + "\n")
    for fn in os.listdir(out):
        if fn.endswith(".txt") and fn not in written:
            print("not of this run:", fn)
    print("%d routes, %d stages, %.0f km" % (len(routes), len(table), sum(s["km"] for r in routes for s in r["stages"])))


if __name__ == "__main__":
    main()
