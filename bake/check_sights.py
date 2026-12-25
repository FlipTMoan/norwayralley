#!/usr/bin/env python3
"""
Checks the 50 sights of CHOOSE ROUTE (unity/Assets/WebGLTemplates/Rally/sights.json, written by hand: the one place they are kept),
and with --birds the 25 bird sites (birdsites.json beside it: best and quiet months and birds to look for in place of look).

One object a sight: id (never changed: the stamps on players' devices are kept by it), name, region, text (what one sees), look (true once
the sight has a 3D look of its own in the game), pin (the sight, lat lon), see (the place on the road it is seen from) and r (m round it that
earn the stamp), start (lat, lon, heading of DRIVE THERE; on a two-way road in the right-hand lane, about 1.1 to 1.7 m right of
the map's line, because the game puts the car exactly there and other cars drive) and km (from start to see by road).

Asked of OSRM for each: is there a road from start to see, km long, without a ferry, that begins the way the car faces? And of the map
bundle's roads: does the car stand on a road a car may use, not in a tunnel or on a bridge, and is the road at see open to the public?

When a sight gets its 3D look:  python3 bake/check_sights.py --look hardangerbrua,atlanterhavsvegen   (sets look to true, checks nothing)

Usage:  python3 bake/check_sights.py [--birds] [--data ~/rally-bake/work/rel9-data] [--cache DIR]
Needs shapely 2 and pyproj; asks router.project-osrm.org (answers are kept in --cache).
"""
import argparse, json, math, os, sys
from shapely.geometry import LineString, Point

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import gtnd
from make_tourist_routes import OSRM, Web, to_utm

SIGHTS = os.path.join(HERE, "..", "unity", "Assets", "WebGLTemplates", "Rally", "sights.json")
CELL = 8192
CAR_ROADS = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street", "service"}


class Roads:
    """The bundle's roads round a point, nearest first: [(metres, tags)]."""
    def __init__(self, data):
        self.data, self.cells = data, {}
        with open(os.path.join(data, "dict", "roads.json"), encoding="utf-8") as f:
            self.dicts = {"roads": json.load(f)}

    def cell(self, i, j):
        if (i, j) not in self.cells:
            f, out = os.path.join(self.data, "roads", "%d_%d.gtnd" % (i, j)), []
            layers = {}
            if os.path.exists(f):
                with open(f, "rb") as r:
                    layers = gtnd.read_cell(r.read())
            if "roads" in layers:
                for o in gtnd.decode_layer(layers["roads"], self.dicts)[1]:
                    if "highway" in (o.attrs or {}):
                        out += [(o.attrs, LineString([to_utm.transform(p[0], p[1]) for p in pts])) for _, pts in o.parts if len(pts) > 1]
            self.cells[(i, j)] = out
        return self.cells[(i, j)]

    def near(self, p):
        i, j = int(p[0] // CELL), int(p[1] // CELL)
        return sorted(((l.distance(Point(p)), t) for a in (-1, 0, 1) for b in (-1, 0, 1) for t, l in self.cell(i + a, j + b)), key=lambda x: x[0])


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/work/rel9-data"))
    ap.add_argument("--cache", default=os.path.expanduser("~/rally-bake/raw/tourist-osrm"))
    ap.add_argument("--birds", action="store_true", help="the bird sites in place of the sights")
    ap.add_argument("--look", help="ids, comma separated: these have a 3D look of their own now")
    a = ap.parse_args()
    if a.look:
        with open(SIGHTS, encoding="utf-8") as f:
            text = f.read()
        for i in a.look.split(","):
            line = next((l for l in text.split("\n") if '"id": "%s"' % i in l), None)
            if line is None:
                raise SystemExit("no sight called " + i)
            text = text.replace(line, line.replace('"look": false', '"look": true'))
        with open(SIGHTS, "w", encoding="utf-8", newline="\n") as f:
            f.write(text)
        print("without a look of their own: " + ", ".join(s["id"] for s in json.loads(text) if not s["look"]))
        return
    web, roads, wrong = Web(a.cache), Roads(a.data), 0
    with open(SIGHTS.replace("sights.json", "birdsites.json") if a.birds else SIGHTS, encoding="utf-8") as f:
        sights = json.load(f)
    for s in sights:
        bad, (lat, lon, heading), see = [], s["start"], s["see"]
        r = web.get(OSRM + "%.6f,%.6f;%.6f,%.6f?overview=full&geometries=geojson&steps=true&bearings=%d,45;0,180" % (lon, lat, see[1], see[0], heading))
        if r["code"] != "Ok":
            bad.append("no road from the start the way the car faces")
        else:
            route = r["routes"][0]
            if any(st["mode"] == "ferry" for l in route["legs"] for st in l["steps"]):
                bad.append("a ferry on the way")
            if abs(route["distance"] / 1000 - s["km"]) > 0.3:
                bad.append("%.1f km by road, the list says %.1f" % (route["distance"] / 1000, s["km"]))
            if max(w["distance"] for w in r["waypoints"]) > 15:
                bad.append("off the road by %.0f m" % max(w["distance"] for w in r["waypoints"]))
        u, v = to_utm.transform(lon, lat), to_utm.transform(see[1], see[0])
        d, t = next((x for x in roads.near(u) if x[1]["highway"] in CAR_ROADS), (9e9, {}))
        if d > 12 or t.get("tunnel") or t.get("bridge") or t.get("access") in ("no", "private"):
            bad.append("the start: %.0f m from %s" % (d, t))
        if t.get("oneway") not in ("yes", "1", "-1") and not 0.8 < d < 2.2:
            bad.append("%.1f m from the middle of a two-way road: not in its lane" % d)
        d, t = next((x for x in roads.near(v) if x[1]["highway"] in CAR_ROADS), (9e9, {}))
        if d > 12 or t.get("access") in ("no", "private"):
            bad.append("the end: %.0f m from %s" % (d, t))
        if math.dist(u, v) < s["r"] + 100:
            bad.append("a stamp at the start: %.0f m from it, r %d" % (math.dist(u, v), s["r"]))
        wrong += bool(bad)
        print("%-20s %s" % (s["id"], "; ".join(bad) or "ok"), flush=True)
    print("%d sights, %d to look at" % (len(sights), wrong))


if __name__ == "__main__":
    main()
