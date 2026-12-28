#!/usr/bin/env python3
"""
Where a road for cars crosses Norway's land border -> unity/Assets/_Rally/Runtime/Roads/Resources/Border/Crossings.txt (owner 2026-12-27: "The border
crossing roads should have closed barriers showing "Grense""). The game puts a closed boom at each (Rally.Roads.BorderBooms).

The border is the outline of the 15 mainland counties together (OSM admin_level=4, as make_norway_mask.py has it): on land they end on the border's own lines, and the relation of the
country itself does not come out of the Geofabrik extract whole (a part of its sea is missing). The roads are those of the map bundle, the classes the game draws and a car
can use (KINDS). The country's road pieces abroad that hang together are looked at as one:
  - a piece that comes back to Norway and never gets more than RETURN_M (a track TRACK_M) from the border, or a tenth of its length, runs along it: nothing, or a track beside a reindeer fence would have a row of
    booms. One that ends abroad within ALONG_M: nothing either (the line in the map is no better than that);
  - else a boom at every place where a road goes from Norway into it: a road that leaves and comes back is closed at both ends;
  - a piece of Norway shorter than ISLAND_M that can only be reached from abroad gets none, nobody comes there;
  - a road whose map ends at the border (within END_M, heading for it: the extract holds nothing of the road beyond) is closed there too.
The boom stands BACK_M before the border on the Norwegian side; where the border lies on a bridge or in a tunnel, OFF_M before its end; never past a junction, whose
other roads would lead round it. A carriageway of its own has its own boom. Two within SAME_M are one.

Each line, tab separated, sorted by way id: way, E, N (EPSG:25833, dm), degrees out of Norway (compass), width (dm, OSM's or the class's), highway, S | F | R, name or ref.

Prepare (6 min):  OGR_INTERLEAVED_READING=YES ogr2ogr -f GeoJSON admin4.geojson ~/rally-bake/raw/osm/norway-latest.osm.pbf multipolygons
                      -where "boundary='administrative' AND admin_level='4'"
Usage:  python3 -I bake/make_border_crossings.py --border admin4.geojson [--data ~/rally-bake/work/surfaces-data] [--survey survey.tsv]
The same input gives the same bytes. Map data (c) OpenStreetMap contributors, ODbL.
"""
import argparse, collections, glob, json, math, os, sys
import numpy as np
import shapely
from shapely.geometry import LineString, Point, Polygon, shape
from shapely.ops import transform
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_dead_ends as ends
from make_norway_mask import MAINLAND_COUNTIES

OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "../unity/Assets/_Rally/Runtime/Roads/Resources/Border/Crossings.txt")
KINDS = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street", "service", "track", "motorway_link", "trunk_link", "primary_link",
         "secondary_link", "tertiary_link"}
# RoadWidths.Norm (m): lane, shoulder, the lane of a one-lane road, lanes when not tagged (two ways, one way)
NORM = {"motorway": (3.5, 1, 3.5, 2, 2), "trunk": (3.5, 1, 3.5, 2, 2), "primary": (3.25, 1, 3.25, 2, 1), "secondary": (3, 0.75, 3, 2, 1), "tertiary": (2.75, 0.5, 3, 2, 1), "link": (3.5, 0.25, 3.5, 1, 1),
        "residential": (2.75, 0.25, 4, 1, 1), "unclassified": (2.75, 0.25, 3.5, 1, 1), "living_street": (2.75, 0.25, 3.5, 1, 1), "service": (2.75, 0.25, 3, 1, 1), "track": (2.75, 0.25, 2.75, 1, 1)}
CELL, NEAR = 8192, 1500.0
RETURN_M, TRACK_M, ALONG_M, ISLAND_M, END_M, BACK_M, OFF_M, SAME_M = 150.0, 400.0, 40.0, 400.0, 6.0, 12.0, 15.0, 3.0
JUNCTION_M, NODE_M = 10.0, 3.0
# The stones where three countries meet (lon, lat): Treriksroysa and Muotkavaara.
SF, FR = (20.5486, 69.0600), (28.9290, 69.0517)


def border(path):
    """Mainland Norway with its sea, EPSG:25833, and the ring's metres at the two stones."""
    c = {f["properties"]["name"]: shape(f["geometry"]) for f in json.load(open(path))["features"] if f["properties"].get("name") in MAINLAND_COUNTIES}
    assert set(c) == MAINLAND_COUNTIES, "missing counties: %s" % sorted(MAINLAND_COUNTIES - set(c))
    geo = shapely.union_all([c[k] for k in sorted(c)])
    parts = sorted(getattr(geo, "geoms", [geo]), key=lambda p: -p.area)
    assert parts[0].is_valid and parts[0].exterior.is_ring and sum(p.area for p in parts[1:]) < 1e-4 * parts[0].area, "the counties do not make one whole ring"
    to = lambda x, y, z=None: ends.utm(np.asarray(x) / ends.Q, np.asarray(y) / ends.Q)
    land = Polygon(transform(to, Polygon(parts[0].exterior)).exterior)
    return land, [land.exterior.project(Point(*to(np.array([p[0]]), np.array([p[1]])))) for p in (SF, FR)]


def country(ring, stones, p):
    """Sweden, Finland and Russia follow each other from the Skagerrak to the Barents Sea; the sea is the ring's long way round."""
    s, (a, b), n = ring.project(p), stones, ring.length
    if (b - a) % n > n / 2:        # the ring runs the other way
        s, a, b = -s, -a, -b
    return "F" if (s - a) % n < (b - a) % n else "R" if (s - b) % n < 400_000 else "S"


def ways(data, land):
    dicts, seen, out = ends.dictionaries(data), set(), []
    line = land.exterior.segmentize(2000)
    near = line.buffer(NEAR)
    shapely.prepare(near)
    for f in sorted(glob.glob(os.path.join(data, "roads", "*.gtnd"))):
        i, j = map(int, os.path.basename(f)[:-5].split("_"))
        if not near.intersects(shapely.box(i * CELL, j * CELL, (i + 1) * CELL, (j + 1) * CELL)):
            continue
        r = ends.layers(f, dicts, ("roads",))[1].get("roads")
        if r is None or not len(r):
            continue
        x, y = ends.grid(r)
        first = np.cumsum(r.points) - r.points
        cols = {k: r.values(k) for k in ("highway", "oneway", "bridge", "tunnel", "lanes", "width", "name", "ref", "junction")}
        for k in range(len(r)):
            if cols["highway"][k] not in KINDS or int(r.id[k]) in seen:
                continue
            seen.add(int(r.id[k]))
            a, b = first[k], first[k] + r.points[k]
            e, n = ends.utm(x[a:b], y[a:b])
            if b - a < 2 or not near.intersects(LineString(np.column_stack([e, n]))):
                continue
            out.append(dict(id=int(r.id[k]), key=list(zip(x[a:b].tolist(), y[a:b].tolist())), p=np.column_stack([e, n]), **{t: c[k] for t, c in cols.items()}))
    return sorted(out, key=lambda w: w["id"])


def structure(w):
    return w["bridge"] not in (None, "no") or w["tunnel"] not in (None, "no")


def width(w):
    try:
        v = float(str(w["width"]).replace("m", "").replace(",", ".").strip())
        if 2 <= v <= 30:
            return v
    except ValueError:
        pass
    lane, shoulder, single, two, one = NORM["link" if w["highway"].endswith("_link") else w["highway"]]
    lanes = min(int(w["lanes"]), 6) if str(w["lanes"]).isdigit() and int(w["lanes"]) else one if w["oneway"] in ("yes", "1", "-1") else two
    return single + 2 * shoulder if lanes == 1 else lanes * lane + 2 * shoulder


class Pieces:
    """The roads cut at the border: every piece wholly inside or outside, joined where they share a node on their own side."""

    def __init__(self, land, ws):
        self.land, self.ring, self.ws = land, land.exterior, ws
        shapely.prepare(land)
        shapely.prepare(self.ring)
        self.edges, self.at, self.cross, deg = [], collections.defaultdict(list), [], collections.Counter()
        for wi, w in enumerate(ws):
            for k in range(len(w["key"])):
                deg[w["key"][k]] += (k > 0) + (k + 1 < len(w["key"]))
            g = LineString(w["p"])
            s = np.concatenate([[0], np.cumsum(np.hypot(*np.diff(w["p"], axis=0).T))])
            w["s"], w["g"] = s, g
            cut = g.intersection(self.ring) if self.ring.intersects(g) else None
            pts = [] if cut is None or cut.is_empty else [q for q in getattr(cut, "geoms", [cut])]
            c = sorted({round(g.project(Point(q.coords[0])), 3) for q in pts} | {round(g.project(Point(q.coords[-1])), 3) for q in pts})
            c = sorted({float(s[k]) if abs(s[k := int(np.abs(s - v).argmin())] - v) < NODE_M else v for v in c})      # a junction at the border lies on it
            c = [0.0] + [v for v in c if 0.01 < v < s[-1] - 0.01] + [float(s[-1])]
            run = []
            for a, b in zip(c, c[1:]):
                if b - a < 0.01:
                    continue
                inside = bool(land.contains(g.interpolate((a + b) / 2)))
                if run and run[-1][2] == inside:
                    run[-1][1] = b
                else:
                    run.append([a, b, inside])
            for a, b, inside in run:
                e = len(self.edges)
                self.edges.append((wi, a, b, inside))
                for k in np.flatnonzero((s >= a - 0.01) & (s <= b + 0.01)):
                    self.at[(w["key"][k], inside)].append((e, int(k)))
            for (a, b, i0), (_, _, i1) in zip(run, run[1:]):
                self.cross.append((wi, b, i0))        # i0: comes from inside, goes out along the way
        self.deg = deg
        up = list(range(len(self.edges)))

        def find(i):
            while up[i] != i:
                up[i] = up[up[i]]
                i = up[i]
            return i
        for l in self.at.values():
            for e, _ in l[1:]:
                up[find(e)] = find(l[0][0])
        self.comp = [find(i) for i in range(len(self.edges))]
        self.length, self.deep = collections.Counter(), collections.Counter()
        for i, (wi, a, b, inside) in enumerate(self.edges):
            self.length[self.comp[i]] += b - a
            if not inside:
                q = shapely.points([ws[wi]["g"].interpolate(v).coords[0] for v in np.linspace(a, b, max(2, int((b - a) / 10) + 1))])
                self.deep[self.comp[i]] = max(self.deep[self.comp[i]], float(shapely.distance(q, self.ring).max()))

    def edge(self, wi, s, inside):
        for i, (w, a, b, ins) in enumerate(self.edges):
            if w == wi and ins == inside and a - 0.02 <= s <= b + 0.02:
                return i
        return None

    def entries(self):
        """(way, s, +1 out of Norway along the way or -1, component inside, component outside)"""
        for wi, s, out_ahead in self.cross:
            i, o = self.edge(wi, s, True), self.edge(wi, s, False)
            yield wi, s, 1 if out_ahead else -1, self.comp[i], self.comp[o]
        # a border that passes through a shared node: the way ends there, another goes on abroad
        for node in {n for n, ins in self.at if ins} & {n for n, ins in self.at if not ins}:
            ins, outs = [x for x in self.at[(node, True)]], [x for x in self.at[(node, False)]]
            through = {self.edges[e][0] for e, _ in ins} & {self.edges[e][0] for e, _ in outs}      # goes through itself: a crossing above
            for e, k in ins:
                wi, a, b, _ = self.edges[e]
                if wi in through:
                    continue
                s = self.ws[wi]["s"][k]
                yield wi, float(s), 1 if s - a > b - s else -1, self.comp[e], self.comp[outs[0][0]]

    def stops(self):
        """Ways inside whose last node lies at the border, nothing going on: (way, s, direction)."""
        for wi, w in enumerate(self.ws):
            for k, d in ((0, -1), (len(w["key"]) - 1, 1)):
                if self.deg[w["key"][k]] != 1:
                    continue
                p = Point(w["p"][k])
                if self.ring.distance(p) > END_M:
                    continue
                e = [x for x, _ in self.at[(w["key"][k], True)]] or [x for x, _ in self.at[(w["key"][k], False)]]
                back = w["g"].interpolate(max(0.0, w["s"][k] - 30) if d > 0 else min(w["s"][-1], 30.0))
                if self.ring.distance(back) > self.ring.distance(p) + 10 and self.land.contains(back):
                    over = [c for v, c, _ in self.cross if v == wi and abs(c - w["s"][k]) < 3 * END_M]      # it ends a few metres abroad: from the border
                    yield wi, min(over, key=lambda c: abs(c - w["s"][k])) if over else float(w["s"][k]), d, self.comp[e[0]]

    def place(self, wi, s, d):
        """Where the boom stands: back along the road from the border into Norway; (way, s, dir out along the way)."""
        need, w = BACK_M, self.ws[wi]
        gap = min([abs(c - s) for v, c, _ in self.cross if v == wi and (s - c) * d > 0.5], default=math.inf)
        if gap < need + 2 and not structure(w):       # the border again just behind: between the two
            return wi, s - d * gap / 2, d
        for _ in range(12):
            on = structure(w)
            end = 0.0 if d > 0 else float(w["s"][-1])
            k = np.flatnonzero((w["s"] < s - 0.5) if d > 0 else (w["s"] > s + 0.5))
            nodes = [i for i in (k[::-1] if d > 0 else k) if self.deg[w["key"][i]] > 2]     # junctions on the way back
            if not on:
                room = abs(s - end)
                if nodes:
                    room = min(room, abs(w["s"][nodes[0]] - s))
                    if room < need + JUNCTION_M:                      # between the junction and the border
                        return wi, s - d * max(min(room * 0.5, room - 3), min(1.0, room)), d
                if room >= need:
                    return wi, s - d * need, d
            elif nodes:
                return wi, s - d * abs(w["s"][nodes[0]] - s) * 0.5, d
            node, here = w["key"][0 if d > 0 else -1], wi
            go = [(i, j) for i, x in enumerate(self.ws) for j in (0, len(x["key"]) - 1) if x["key"][j] == node and i != here] if self.deg[node] == 2 else []
            if len(go) != 1:
                return wi, (s + end) / 2 if not on else end, d
            need = OFF_M if on else need - abs(s - end)
            wi, j = go[0]
            w = self.ws[wi]
            d, s = (1, float(w["s"][-1])) if j else (-1, 0.0)
        return wi, s, d


def shoulder(half):
    return min(1.5, max(0.75, 0.25 + 0.25 * half))            # RoadConstants.ShoulderOf


def beside(ws):
    """Moves a boom up to 60 m back where its post would stand on another road on both sides (the lanes of a customs yard); not past a junction."""
    lines, half = [w["g"] for w in ws], [width(w) / 2 for w in ws]
    tree = shapely.STRtree(lines)

    def free(q):
        return all(lines[i].distance(q) >= half[i] + shoulder(half[i]) + 0.1 for i in tree.query(q.buffer(12)))

    def roomy(w, s, d):
        e = width(w) / 2 + shoulder(width(w) / 2) + 0.4
        for back in range(0, 61, 4):
            v = s - d * back
            if not 4 < v < w["s"][-1] - 4 and back:
                break
            a, b = (np.array(w["g"].interpolate(min(max(v + k, 0), w["s"][-1])).coords[0]) for k in (-3, 3))
            n = np.array([b[1] - a[1], a[0] - b[0]]) / max(np.hypot(*(b - a)), 1e-6)
            p = np.array(w["g"].interpolate(v).coords[0])
            if free(Point(p + n * e)) or free(Point(p - n * e)):
                return v
        return s
    return roomy


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--border", required=True)
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/work/surfaces-data"))
    ap.add_argument("--out", default=OUT)
    ap.add_argument("--survey")
    a = ap.parse_args()
    land, stones = border(a.border)
    print("Norway: %.0f km2 with the sea, ring %.0f km, %d points" % (land.area / 1e6, land.exterior.length / 1e3, len(land.exterior.coords)))
    ws = ways(a.data, land)
    ps = Pieces(land, ws)
    print("%d roads within %.1f km of the border, %d cross it" % (len(ws), NEAR / 1000, len({c[0] for c in ps.cross})))
    entry = sorted(set(ps.entries()))
    back = collections.Counter(e[4] for e in entry)

    def along(outside):
        far = TRACK_M if all(ws[e[0]]["highway"] == "track" for e in entry if e[4] == outside) else RETURN_M
        return ps.deep[outside] <= (max(far, 0.1 * ps.length[outside]) if back[outside] > 1 else ALONG_M)
    alongs = {o for o in back if along(o)}
    # Norway's pieces joined by a road along the border are one
    home = {e[3]: e[3] for e in entry}

    def root(i):
        while home[i] != i:
            i = home[i]
        return i
    for o in sorted(alongs):
        r = sorted({root(e[3]) for e in entry if e[4] == o})
        for i in r[1:]:
            home[i] = r[0]
    size, outer = collections.Counter(), collections.Counter(root(e[3]) for e in entry if e[4] not in alongs)
    for i in home:
        size[root(i)] += ps.length[i]
    what, booms = collections.Counter(), []
    for wi, s, d, inside, outside in entry:
        if outside in alongs:
            why = "along the border"
        elif size[root(inside)] < ISLAND_M and outer[root(inside)] > 1:
            why = "a corner of Norway reached from abroad only"
        else:
            why = "boom"
            booms.append((wi, s, d, "crosses"))
        what[why] += 1
    for wi, s, d, inside in sorted(ps.stops()):
        what["ends at the border"] += 1
        booms.append((wi, s, d, "ends"))
    rows, kept, roomy = [], [], beside(ws)
    for wi, s, d, why in booms:
        bi, bs, bd = ps.place(wi, s, d)
        w = ws[bi]
        bs = roomy(w, bs, bd)
        p = np.array(w["g"].interpolate(bs).coords[0])
        q = np.array(w["g"].interpolate(min(max(bs + bd * 6, 0), w["s"][-1])).coords[0])
        r = np.array(w["g"].interpolate(min(max(bs - bd * 6, 0), w["s"][-1])).coords[0])
        t = (q - r) / max(np.hypot(*(q - r)), 1e-6)
        if any(math.hypot(*(p - k[0])) < SAME_M and float(t @ k[1]) > 0.5 for k in kept):
            what["the same place twice"] += 1
            continue
        kept.append((p, t))
        c = ws[wi]["g"].interpolate(s)
        rows.append((w["id"], p[0], p[1], math.degrees(math.atan2(t[0], t[1])) % 360, width(w), w["highway"], country(ps.ring, stones, c), (w["name"] or w["ref"] or ws[wi]["name"] or ws[wi]["ref"] or ""), why,
                     ws[wi]["id"], bool(land.contains(Point(p))), ps.ring.distance(Point(p)), structure(w), structure(ws[wi])))
    rows.sort(key=lambda r: (r[0], r[1], r[2]))
    os.makedirs(os.path.dirname(a.out), exist_ok=True)
    text = "".join("%d\t%d\t%d\t%d\t%d\t%s\t%s\t%s\n" % (r[0], round(r[1] * 10), round(r[2] * 10), round(r[3]) % 360, round(r[4] * 10), r[5], r[6], " ".join(r[7].split())) for r in rows)
    with open(a.out, "w", encoding="utf-8", newline="\n") as f:
        f.write(text)
    print("crossings:", dict(what))
    print("booms %d, %d bytes" % (len(rows), len(text.encode())))
    for name, col in (("by country", 6), ("by class", 5)):
        print(name, dict(collections.Counter(r[col] for r in rows).most_common()))
    print("on the wrong side of the border %d, on a bridge or in a tunnel %d, border on a bridge or in a tunnel %d, farther than 60 m from it %d"
          % (sum(not r[10] for r in rows), sum(r[12] for r in rows), sum(r[13] for r in rows), sum(r[11] > 60 for r in rows)))
    if a.survey:
        with open(a.survey, "w", encoding="utf-8") as f:
            for r in rows:
                lon, lat = shapely.ops.transform(lambda x, y: LONLAT(x, y), Point(r[1], r[2])).coords[0]
                f.write("%.5f,%.5f\t%s\n" % (lat, lon, "\t".join(str(round(v, 1) if isinstance(v, float) else v) for v in r)))


def LONLAT(x, y):
    import pyproj
    return pyproj.Transformer.from_crs(25833, 4326, always_xy=True).transform(x, y)


if __name__ == "__main__":
    main()
