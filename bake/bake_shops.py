#!/usr/bin/env python3
"""
OSM petrol stations, EV chargers and shops → GTND cells, group "shop", layer "shop" (tasks/plan_20261221_shops_fuel.md, 2026-12-21).

A group of its own (as "poi"): the osm cells, their stamp and the live Overpass queries stay as they are, so players keep their cached
copy and an older game build never sees the layer. Kept, each object with "rally:kind" and the few tags the game reads (KEEP):
  rally:kind   from                                                    geometry
  fuel         amenity=fuel nodes; areas: their outline                point / polygon ("rally:building": "yes" when the outline is a
                                                                       building, i.e. the station's shop, not its forecourt)
  charging     amenity=charging_station nodes; areas: their centre     point
  shop         shop=* nodes; areas and building outlines: a point      point   (an area's representative point lies inside it, so inside
               inside them                                                      the building the shop is in)
A fuel node within FUEL_MERGE_M of a fuel area (not a building) is folded into the area (its tags fill the area's missing ones): one
station, never two. A shop area whose node twin (same name, within SHOP_MERGE_M) exists is left out.
Coordinates in degrees (EPSG:4326), 4e-6° quantum, as the osm group.

Prepare (1.5 min):
  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG …/points.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf points -where
      "other_tags LIKE '%\"amenity\"=>\"fuel\"%' OR other_tags LIKE '%\"shop\"=>%' OR other_tags LIKE '%\"amenity\"=>\"charging_station\"%'"
      -gt 200000 -lco SPATIAL_INDEX=NO
  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG …/polys.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf multipolygons -where
      "amenity = 'fuel' OR amenity = 'charging_station' OR other_tags LIKE '%\"shop\"=>%'" -gt 200000 -lco SPATIAL_INDEX=NO
Usage:    python3 -I bake/bake_shops.py --points …/points.gpkg --polys …/polys.gpkg [--out ~/rally-bake/data]
          then bake_global.py (manifest group "shop", dictionary table "shop").
"""
import argparse, collections, json, os, re, sqlite3, sys, time
import shapely
from pyproj import Transformer
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

CELL = 8192
Q = 4e-6
FUEL_MERGE_M = 60.0
SHOP_MERGE_M = 30.0
KEEP = ["name", "shop", "brand", "opening_hours", "fuel:diesel", "fuel:octane_95", "fuel:octane_98", "fuel:HVO100", "automated",
        "car_wash", "self_service"]
to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
_H = re.compile(r'"((?:[^"\\]|\\.)*)"=>"((?:[^"\\]|\\.)*)"')


def hstore(s):
    unq = lambda t: t.replace('\\"', '"').replace('\\\\', '\\')
    return {unq(k): unq(v) for k, v in _H.findall(s or "")}


def wkb_of(blob):
    env = (blob[3] >> 1) & 7
    return blob[8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[env]:]


def kind_of(t):
    """rally:kind of a tag set (None: not kept)."""
    if t.get("amenity") == "fuel":
        return "fuel"
    if t.get("amenity") == "charging_station":
        return "charging"
    if t.get("shop") and t.get("shop") not in ("no", "vacant"):
        return "shop"
    return None


def attrs_of(kind, t):
    a = {"rally:kind": kind}
    for k in KEEP:
        if k in t:
            a[k] = t[k]
    return a


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--points", required=True)
    ap.add_argument("--polys", required=True)
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    a = ap.parse_args()
    t0 = time.time()
    objs = []
    counts = collections.Counter()

    # ---- nodes
    nodes = collections.defaultdict(list)   # kind -> [(utm x, y, name, obj)]
    for oid, geom, name, other in sqlite3.connect(a.points).execute("select osm_id, geom, name, other_tags from points"):
        t = hstore(other)
        if name:
            t["name"] = name
        k = kind_of(t)
        if k is None:
            continue
        p = shapely.from_wkb(wkb_of(geom))
        o = gtnd.Obj(int(oid), gtnd.POINT, [(0, [(p.x, p.y)])], attrs_of(k, t))
        x, y = to_utm.transform(p.x, p.y)
        nodes[k].append((x, y, t.get("name"), o))
        counts[k + " node"] += 1

    # ---- areas
    areas = []
    q = "select osm_id, osm_way_id, geom, name, amenity, building, other_tags from multipolygons"
    for rid, wid, geom, name, amenity, building, other in sqlite3.connect(a.polys).execute(q):
        t = hstore(other)
        if name: t["name"] = name
        if amenity: t["amenity"] = amenity
        k = kind_of(t)
        if k is None:
            continue
        g = shapely.from_wkb(wkb_of(geom))
        oid = int(wid) if wid else -int(rid)   # ways keep their id, relations negative
        c = g.representative_point()
        if k == "fuel":
            poly = max(g.geoms, key=lambda p: p.area) if g.geom_type == "MultiPolygon" else g
            ring = [tuple(xy[:2]) for xy in poly.exterior.coords][:-1]
            at = attrs_of(k, t)
            if building:
                at["rally:building"] = "yes"
            areas.append((k, to_utm.transform(c.x, c.y), t.get("name"), bool(building), gtnd.Obj(oid, gtnd.POLYGON, [(0, ring)], at)))
        else:
            areas.append((k, to_utm.transform(c.x, c.y), t.get("name"), bool(building), gtnd.Obj(oid, gtnd.POINT, [(0, [(c.x, c.y)])], attrs_of(k, t))))
        counts[k + " area"] += 1

    # ---- merge: fuel nodes into their forecourt area, shop areas with a node twin left out
    trees = {k: shapely.STRtree([shapely.Point(x, y) for x, y, _, _ in v]) for k, v in nodes.items() if v}
    folded = set()
    for k, (x, y), name, building, o in areas:
        tr = trees.get(k)
        near = list(tr.query(shapely.Point(x, y).buffer(FUEL_MERGE_M if k == "fuel" else SHOP_MERGE_M))) if tr is not None else []
        if k == "fuel" and not building:
            for i in near:
                nx, ny, nname, no = nodes[k][i]
                for key, v in no.attrs.items():
                    o.attrs.setdefault(key, v)
                folded.add((k, i))
                counts["fuel node folded into its area"] += 1
            objs.append(o)
        elif k == "fuel":
            objs.append(o)
        elif k == "shop" and name and any(nodes[k][i][2] == name for i in near):
            counts["shop area with a node twin: left out"] += 1
        else:
            objs.append(o)
    for k, v in nodes.items():
        for i, (_, _, _, o) in enumerate(v):
            if (k, i) not in folded:
                objs.append(o)
    kinds = collections.Counter(o.attrs["rally:kind"] for o in objs)
    print(f"read: {dict(counts)}; kept {dict(kinds)} {time.time() - t0:.0f}s", flush=True)

    # ---- cells (an object in every cell its points touch)
    store = collections.defaultdict(list)
    for o in objs:
        xs, ys = to_utm.transform([p[0] for p in o.parts[0][1]], [p[1] for p in o.parts[0][1]])
        for c in {gtnd.cell_of(x, y, CELL) for x, y in zip(xs, ys)}:
            store[c].append(o)
    gdict = gtnd.build_global_dict(objs, 2)
    os.makedirs(os.path.join(a.out, "dict"), exist_ok=True)
    with open(os.path.join(a.out, "dict", "shop.json"), "w", encoding="utf-8") as f:
        json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
    d = os.path.join(a.out, "shop")
    os.makedirs(d, exist_ok=True)
    total = 0
    for (i, j), cobjs in store.items():
        cobjs.sort(key=lambda o: (round(o.parts[0][1][0][1] / 0.002), o.parts[0][1][0][0]))
        lon0 = min(p[0] for o in cobjs for _, pts in o.parts for p in pts)
        lat0 = min(p[1] for o in cobjs for _, pts in o.parts for p in pts)
        raw = gtnd.encode_layer(cobjs, "4326", Q, 0, (round(lon0 / Q) * Q, round(lat0 / Q) * Q), {"layer": "shop"}, gdict, "shop")
        total += gtnd.write_cell(os.path.join(d, f"{i}_{j}.gtnd"), [("shop", raw)])
    print(f"shop: {len(objs)} objects ({dict(kinds)}) in {len(store)} cells, {total / 1e6:.2f} MB, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    main()
