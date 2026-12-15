#!/usr/bin/env python3
"""
OSM scenery points and lines → GTND cells, group "poi", layer "osmf" (tasks/plan_20261214_osm_features.md, 2026-12-14).

A group of its own (not a layer of "osm"): the osm cells and their stamp stay as they are, so players keep their cached copy and an
older game build never sees the layer. Kept, each object with "rally:kind" and the few tags the game reads:
  rally:kind   from                                                       geometry
  viewpoint    tourism=viewpoint (nodes; areas: their centre)              point
  attraction   tourism=attraction (nodes; areas: their centre)             point
  turbine      power=generator + generator:source=wind (nodes)             point   (height, rotor:diameter)
  mast         man_made=mast with height >= 20 m, or tower:type=communication  point (height)
  tower        man_made=tower | communications_tower (nodes; areas: centre)  point (height, tower:type)
  lighthouse   man_made=lighthouse (nodes; areas: centre)                  point (height)
  dam          waterway=dam | man_made=dam (ways; areas: their outline)    line
  waterfall    waterway=waterfall nodes (+ "rally:dir", the downstream bearing in degrees from grid north (EPSG:25833) of the nearest
               river or stream within 30 m; none: no direction) and waterfall ways        point / line
  cliff        natural=cliff ways                                          line
  bus_stop     highway=bus_stop, public_transport=platform (bus) nodes     point   (shelter, name; "rally:shelter": "mapped" when an
               amenity=shelter area or node lies within 20 m: the shelter is drawn from the map already)
An area's centre is left out when a node of the same kind is within 50 m (the node carries the tags; no near-duplicates).
Coordinates in degrees (EPSG:4326), 4e-6° quantum, as the osm group.

Prepare:  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work-osmfeat/points.gpkg \\
              ~/rally-bake/raw/osm/norway-latest.osm.pbf points -where "$(cat bake/poi_where.txt)" -gt 200000 -lco SPATIAL_INDEX=NO
          (2 min; nodes only: the GeoPackage of bake_osm.py has no points layer)
Usage:    python3 -I bake/bake_poi.py [--points …/points.gpkg] [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--out ~/rally-bake/data]
          then bake_global.py (manifest group "poi").
"""
import argparse, collections, json, math, os, re, sqlite3, struct, sys, time
import shapely
from pyproj import Transformer
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

CELL = 8192
Q = 4e-6
MAST_MIN_M = 20.0
KEEP = ["name", "height", "tower:type", "rotor:diameter", "shelter", "direction", "ele"]
to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
_H = re.compile(r'"((?:[^"\\]|\\.)*)"=>"((?:[^"\\]|\\.)*)"')


def hstore(s):
    unq = lambda t: t.replace('\\"', '"').replace('\\\\', '\\')
    return {unq(k): unq(v) for k, v in _H.findall(s or "")}


def wkb_of(blob):
    env = (blob[3] >> 1) & 7
    return blob[8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[env]:]


def height(t):
    try:
        return float(t.get("height", "").replace("m", "").replace(",", ".").strip())
    except ValueError:
        return None


def kind_of(t):
    """rally:kind of a tag set (None: not kept)."""
    if t.get("tourism") == "viewpoint":
        return "viewpoint"
    if t.get("power") == "generator" and (t.get("generator:source") == "wind" or t.get("generator:method") == "wind_turbine"):
        return "turbine"
    mm = t.get("man_made")
    if mm == "lighthouse":
        return "lighthouse"
    if mm in ("tower", "communications_tower"):
        return "tower"
    if mm == "mast":
        h = height(t)
        return "mast" if (h is not None and h >= MAST_MIN_M) or (h is None and t.get("tower:type") == "communication") else None
    if t.get("waterway") == "waterfall":
        return "waterfall"
    if t.get("waterway") == "dam" or mm == "dam":
        return "dam"
    if t.get("natural") == "cliff":
        return "cliff"
    if t.get("highway") == "bus_stop" or (t.get("public_transport") == "platform" and (t.get("bus") == "yes" or t.get("highway") == "bus_stop")):
        return "bus_stop"
    if t.get("tourism") == "attraction":
        return "attraction"
    return None


def attrs_of(kind, t):
    a = {"rally:kind": kind}
    for k in KEEP:
        if k in t:
            a[k] = t[k]
    return a


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--points", default=os.path.expanduser("~/rally-bake/work-osmfeat/points.gpkg"))
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    a = ap.parse_args()
    t0 = time.time()
    objs = []          # (kind, gtnd.Obj)
    shelters = []      # UTM points of mapped shelters
    counts = collections.Counter()

    # ---- nodes
    con = sqlite3.connect(a.points)
    for oid, geom, name, other in con.execute("select osm_id, geom, name, other_tags from points"):
        t = hstore(other)
        if name:
            t["name"] = name
        if t.get("amenity") == "shelter":
            p = shapely.from_wkb(wkb_of(geom))
            shelters.append(to_utm.transform(p.x, p.y))
        k = kind_of(t)
        if k is None:
            continue
        p = shapely.from_wkb(wkb_of(geom))
        objs.append((k, gtnd.Obj(int(oid), gtnd.POINT, [(0, [(p.x, p.y)])], attrs_of(k, t))))
        counts[k] += 1
    print(f"nodes: {dict(counts)} {time.time() - t0:.0f}s", flush=True)

    # ---- ways (lines layer): dams, waterfalls, cliffs
    gp = sqlite3.connect(a.gpkg)
    q = ("select osm_id, geom, name, waterway, natural, other_tags from lines where waterway in ('dam','waterfall') or natural='cliff' "
         "or other_tags like '%\"man_made\"=>\"dam\"%'")
    for oid, geom, name, ww, nat, other in gp.execute(q):
        t = hstore(other)
        if ww: t["waterway"] = ww
        if nat: t["natural"] = nat
        if name: t["name"] = name
        k = kind_of(t)
        if k not in ("dam", "waterfall", "cliff"):
            continue
        g = shapely.from_wkb(wkb_of(geom))
        lines = list(g.geoms) if g.geom_type == "MultiLineString" else [g]
        for ln in lines:
            pts = [tuple(c[:2]) for c in ln.coords]
            if len(pts) > 1:
                objs.append((k, gtnd.Obj(int(oid), gtnd.LINESTRING, [(0, pts)], attrs_of(k, t))))
                counts[k + " (way)"] += 1

    # ---- areas: centres of viewpoints / attractions / towers / lighthouses, dam outlines, mapped shelters
    q = ("select osm_id, osm_way_id, geom, name, amenity, other_tags from multipolygons where amenity='shelter' or "
         "other_tags like '%\"tourism\"=>\"viewpoint\"%' or other_tags like '%\"tourism\"=>\"attraction\"%' or "
         "other_tags like '%\"man_made\"=>\"%tower\"%' or other_tags like '%\"man_made\"=>\"lighthouse\"%' or "
         "other_tags like '%\"waterway\"=>\"dam\"%' or other_tags like '%\"man_made\"=>\"dam\"%'")
    node_pts = collections.defaultdict(list)
    for k, o in objs:
        if o.gtype == gtnd.POINT:
            node_pts[k].append(to_utm.transform(*o.parts[0][1][0]))
    trees = {k: shapely.STRtree([shapely.Point(p) for p in v]) for k, v in node_pts.items() if v}
    for rid, wid, geom, name, amenity, other in gp.execute(q):
        t = hstore(other)
        if name: t["name"] = name
        g = shapely.from_wkb(wkb_of(geom))
        c = g.representative_point()
        if amenity == "shelter":
            shelters.append(to_utm.transform(c.x, c.y))
            continue
        k = kind_of(t)
        oid = int(wid) if wid else -int(rid)   # ways keep their id, relations negative (no clash with nodes is needed: kinds differ)
        if k == "dam":
            polys = list(g.geoms) if g.geom_type == "MultiPolygon" else [g]
            for p in polys:
                objs.append((k, gtnd.Obj(oid, gtnd.LINESTRING, [(0, [tuple(xy[:2]) for xy in p.exterior.coords])], attrs_of(k, t))))
                counts["dam (area)"] += 1
            continue
        if k not in ("viewpoint", "attraction", "tower", "lighthouse"):
            continue
        u = shapely.Point(to_utm.transform(c.x, c.y))
        tr = trees.get(k)
        if tr is not None and len(tr.query(u.buffer(50))) > 0:
            counts[k + " (area, node near: left out)"] += 1
            continue
        objs.append((k, gtnd.Obj(oid, gtnd.POINT, [(0, [(c.x, c.y)])], attrs_of(k, t))))
        counts[k + " (area)"] += 1

    # ---- bus stops: shelter drawn from the map already?
    st = shapely.STRtree([shapely.Point(p) for p in shelters]) if shelters else None
    # ---- waterfalls: downstream bearing of the nearest river / stream
    falls = [(o, to_utm.transform(*o.parts[0][1][0])) for k, o in objs if k == "waterfall" and o.gtype == gtnd.POINT]
    for k, o in objs:
        if k == "bus_stop" and st is not None:
            u = shapely.Point(to_utm.transform(*o.parts[0][1][0]))
            if len(st.query(u.buffer(20))) > 0:
                o.attrs["rally:shelter"] = "mapped"
                counts["bus_stop shelter mapped"] += 1
    if falls:
        # Only the rivers and streams whose GeoPackage envelope meets a 0.01° bucket holding a waterfall (814 k ways in all).
        fb = [(o.parts[0][1][0][0], o.parts[0][1][0][1]) for o, _ in falls]
        buckets = {(int(x * 100), int(y * 100)) for x, y in fb}
        rgeom = []
        for (geom,) in gp.execute("select geom from lines where waterway in ('river','stream')"):
            if (geom[3] >> 1) & 7 == 0:
                continue
            x0, x1, y0, y1 = struct.unpack_from("<dddd", geom, 8)
            if any((i, j) in buckets for i in range(int(x0 * 100) - 1, int(x1 * 100) + 2) for j in range(int(y0 * 100) - 1, int(y1 * 100) + 2)) \
                    if (x1 - x0) < 0.5 and (y1 - y0) < 0.5 else True:
                rgeom.append(shapely.from_wkb(wkb_of(geom)))
        tree = shapely.STRtree(rgeom)
        for (o, u), (lon, lat) in zip(falls, fb):
            near = tree.query(shapely.Point(lon, lat).buffer(0.0006))
            best, bd = None, 1e9
            for i in near:
                g = rgeom[i]
                d = g.distance(shapely.Point(lon, lat))
                if d < bd:
                    best, bd = g, d
            if best is None:
                continue
            ln = shapely.LineString([to_utm.transform(x, y) for x, y in [tuple(c[:2]) for c in best.coords]])
            p = shapely.Point(u)
            if ln.distance(p) > 30:
                continue
            s = ln.project(p)
            a0, b0 = ln.interpolate(max(0, s - 10)), ln.interpolate(min(ln.length, s + 10))   # OSM waterways are drawn downstream
            if a0.distance(b0) < 1:
                continue
            o.attrs["rally:dir"] = f"{math.degrees(math.atan2(b0.x - a0.x, b0.y - a0.y)) % 360:.0f}"
            counts["waterfall with direction"] += 1
        del rgeom, tree
    print(f"all: {dict(counts)} {time.time() - t0:.0f}s", flush=True)

    # ---- cells
    store = collections.defaultdict(list)
    for k, o in objs:
        xs, ys = to_utm.transform([p[0] for p in o.parts[0][1]], [p[1] for p in o.parts[0][1]])
        cs = {gtnd.cell_of(x, y, CELL) for x, y in zip(xs, ys)}
        for c in cs:
            store[c].append(o)
    everyone = list({(o.id, o.gtype, o.parts[0][1][0]): o for _, o in objs}.values())
    gdict = gtnd.build_global_dict(everyone, 2)
    os.makedirs(os.path.join(a.out, "dict"), exist_ok=True)
    with open(os.path.join(a.out, "dict", "osmf.json"), "w", encoding="utf-8") as f:
        json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
    d = os.path.join(a.out, "poi")
    os.makedirs(d, exist_ok=True)
    total = 0
    for (i, j), cobjs in store.items():
        cobjs.sort(key=lambda o: (round(o.parts[0][1][0][1] / 0.002), o.parts[0][1][0][0]))
        lon0 = min(p[0] for o in cobjs for _, pts in o.parts for p in pts)
        lat0 = min(p[1] for o in cobjs for _, pts in o.parts for p in pts)
        raw = gtnd.encode_layer(cobjs, "4326", Q, 0, (round(lon0 / Q) * Q, round(lat0 / Q) * Q), {"layer": "osmf"}, gdict, "osmf")
        total += gtnd.write_cell(os.path.join(d, f"{i}_{j}.gtnd"), [("osmf", raw)])
    kinds = collections.Counter(k for k, _ in objs)
    print(f"poi: {len(objs)} objects ({dict(kinds)}) in {len(store)} cells, {total / 1e6:.2f} MB, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    main()
