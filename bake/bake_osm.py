#!/usr/bin/env python3
"""
OSM (Geofabrik Norway extract → GeoPackage by ogr2ogr with bake/osmconf.ini) → GTND cells, groups "osm" and "roads"
(tasks/plan_20261208_bundled_data.md).

What is kept mirrors the games' Overpass queries (unity/Assets/_Rally/Runtime/Geo/Osm/OverpassQuery.cs, the JS game's
buildings.js asks for a subset):
  group "osm":   layer osmb  buildings: closed ways, and multipolygon relations tagged building
                 layer osml  land cover: closed ways with landuse / natural of the queried classes (no relations)
                 layer osmw  waterways (river, stream, canal, drain, ditch) and natural=water multipolygon relations
                             whose outline is under 50 km (OverpassQuery.MaxLakeOutlineM)
                 layer osmp  power lines
  group "roads": layer roads the drivable classes with OverpassQuery.RoadTags
Coordinates in degrees (EPSG:4326, as Overpass gives them), 4e-6° quantum (≤ 0.22 m north, ≤ 0.1 m east). Relations
are stored as their assembled rings (outer / inner); Overpass gives member ways, the games join them into rings anyway.

Prepare:  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work/osm/norway.gpkg \\
              ~/rally-bake/raw/osm/norway-latest.osm.pbf lines multipolygons -gt 200000 -lco SPATIAL_INDEX=NO
Usage:    python3 -I bake/bake_osm.py [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
"""
import argparse, collections, glob, json, os, sqlite3, struct, sys, time
import shapely
import shapely.prepared
from pyproj import Transformer
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

CELL = 8192
Q = 4e-6
AREA_LANDUSE = {"farmland", "meadow", "orchard", "farmyard", "grass", "forest", "residential", "industrial", "commercial",
                "retail", "quarry", "cemetery"}
AREA_NATURAL = {"wood", "water", "wetland", "scrub", "grassland", "heath", "bare_rock", "scree", "sand"}
WATERWAYS = {"river", "stream", "canal", "drain", "ditch"}
ROAD_CLASSES = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street",
                "service", "track", "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link"}
POWER = {"line", "minor_line"}
MAX_LAKE_OUTLINE_M = 50000
ROAD_TAGS = ["highway", "name", "ref", "surface", "lanes", "bridge", "tunnel", "ford", "access", "motorroad", "oneway",
             "maxspeed", "layer", "junction", "width", "est_width"]
LINE_TAGS = {"waterway": ["waterway", "name", "intermittent", "tunnel", "layer", "width"], "power": ["power"]}
# Douglas-Peucker tolerance per layer in metres (as degrees of latitude; east-west it is about half that in metres at
# Norway's latitudes). Norway's land cover and water are the detailed N50 import: 43 M and 42 M points; measured on 300
# cells 2026-12-08: 2 m makes land cover 21 % smaller, 1 m water 15 %, invisible at the game's scale. Houses and roads keep
# every point.
SIMPLIFY_M = {"osml": 2.0, "osmw": 1.0}
POLY_TAGS = ["building", "building_levels", "height", "start_date", "amenity", "name", "roof_shape", "roof_levels",
             "roof_colour", "building_colour", "landuse", "natural", "water", "wetland", "leaf_type", "layer"]
OSM_KEY = {"building_levels": "building:levels", "roof_shape": "roof:shape", "roof_levels": "roof:levels",
           "roof_colour": "roof:colour", "building_colour": "building:colour"}

to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
to_utm_inv = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)


def wkb_of(blob):
    """The WKB inside a GeoPackage geometry blob."""
    flags = blob[3]
    env = (flags >> 1) & 7
    return blob[8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[env]:]


def tags_of(row, names):
    t = {}
    for k, v in zip(names, row):
        if v is not None and v != "":
            t[OSM_KEY.get(k, k)] = v
    return t


def cells_of(lons, lats):
    xs, ys = to_utm.transform([min(lons), max(lons), min(lons), max(lons)], [min(lats), min(lats), max(lats), max(lats)])
    i0, j0 = gtnd.cell_of(min(xs), min(ys), CELL)
    i1, j1 = gtnd.cell_of(max(xs), max(ys), CELL)
    return [(i, j) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)]


def outline_m(poly_parts):
    total = 0.0
    for _, pts in poly_parts:
        xs, ys = to_utm.transform([p[0] for p in pts], [p[1] for p in pts])
        total += sum(((xs[k + 1] - xs[k]) ** 2 + (ys[k + 1] - ys[k]) ** 2) ** 0.5 for k in range(len(xs) - 1))
    return total


def rings(geom):
    """[(role, [(lon, lat)])] of a (Multi)Polygon: each polygon's exterior (role 0) then its holes (role 1)."""
    polys = list(geom.geoms) if geom.geom_type == "MultiPolygon" else [geom]
    out = []
    for p in polys:
        out.append((0, [tuple(c[:2]) for c in p.exterior.coords]))
        for h in p.interiors:
            out.append((1, [tuple(c[:2]) for c in h.coords]))
    return out


_cell_shapes = {}


def cell_shape(i, j):
    """Cell (i, j) as a lat/lon polygon (its UTM corners and edge midpoints), 20 m wider all round."""
    s = _cell_shapes.get((i, j))
    if s is None:
        e0, n0, e1, n1 = i * CELL - 20, j * CELL - 20, (i + 1) * CELL + 20, (j + 1) * CELL + 20
        em, nm = (e0 + e1) / 2, (n0 + n1) / 2
        es = [e0, em, e1, e1, e1, em, e0, e0]
        ns = [n0, n0, n0, nm, n1, n1, n1, nm]
        lons, lats = to_utm_inv.transform(es, ns)
        s = _cell_shapes[(i, j)] = shapely.prepared.prep(shapely.Polygon(list(zip(lons, lats))))
    return s


def shape_of(obj):
    if obj.gtype in gtnd.ROLED:
        polys, cur = [], None
        for role, pts in obj.parts:
            if len(pts) < 4:
                continue
            if role == 0 or cur is None:
                cur = [pts, []]
                polys.append(cur)
            else:
                cur[1].append(pts)
        try:
            return shapely.MultiPolygon([shapely.Polygon(o, h) for o, h in polys]).buffer(0) if polys else None
        except Exception:
            return None
    return shapely.LineString(obj.parts[0][1]) if len(obj.parts[0][1]) > 1 else None


def simplify(obj, tol_m):
    tol = tol_m / 111000.0
    parts = []
    for role, pts in obj.parts:
        if len(pts) > 3:
            g = shapely.LineString(pts).simplify(tol, preserve_topology=False)
            new = [tuple(c) for c in g.coords]
            if obj.gtype not in gtnd.ROLED or len(new) >= 4:
                pts = new
        parts.append((role, pts))
    obj.parts = parts
    return obj


def add(store, obj, layer=None):
    if layer in SIMPLIFY_M:
        simplify(obj, SIMPLIFY_M[layer])
    lons = [p[0] for _, pts in obj.parts for p in pts]
    lats = [p[1] for _, pts in obj.parts for p in pts]
    cells = cells_of(lons, lats)
    if len(cells) > 1:
        # Only the cells its shape meets (a polygon's area counts: a cell inside a big lake keeps the lake); its bounding
        # box alone put long rivers and lake outlines into 1.37x their cells.
        shape = shape_of(obj)
        if shape is not None and not shape.is_empty:
            hit = [c for c in cells if cell_shape(*c).intersects(shape)]
            cells = hit or cells
    for c in cells:
        store[c].append(obj)


def write_pieces(layer, store, work):
    d = os.path.join(work, "pieces-osm", layer)
    os.makedirs(d, exist_ok=True)
    for f in glob.glob(os.path.join(d, "*.raw")):
        os.remove(f)
    everyone = {(o.gtype == gtnd.RELATION, o.id): o for objs in store.values() for o in objs}.values()
    gdict = gtnd.build_global_dict(everyone, 2)
    os.makedirs(os.path.join(work, "dict"), exist_ok=True)
    with open(os.path.join(work, "dict", f"{layer}.json"), "w", encoding="utf-8") as f:
        json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
    for (i, j), objs in store.items():
        objs.sort(key=lambda o: (round(o.parts[0][1][0][1] / 0.002), o.parts[0][1][0][0]))
        lon0 = min(p[0] for o in objs for _, pts in o.parts for p in pts)
        lat0 = min(p[1] for o in objs for _, pts in o.parts for p in pts)
        origin = (round(lon0 / Q) * Q, round(lat0 / Q) * Q)
        raw = gtnd.encode_layer(objs, "4326", Q, 0, origin, {"layer": layer}, gdict, layer)
        with open(os.path.join(d, f"{i}_{j}.raw"), "wb") as f:
            f.write(raw)
    return len(everyone), len(store)


def bake(gpkg, work):
    c = sqlite3.connect(gpkg)
    stores = {k: collections.defaultdict(list) for k in ("osmb", "osml", "osmw", "osmp", "roads")}
    t0 = time.time()
    line_cols = ["osm_id"] + ROAD_TAGS + ["waterway", "power", "intermittent"]
    sql = f"select geom, {', '.join(chr(34) + k + chr(34) for k in line_cols)} from lines where highway is not null or waterway is not null or power is not null"
    n = 0
    for row in c.execute(sql):
        blob, vals = row[0], row[1:]
        rec = dict(zip(line_cols, vals))
        if rec["highway"] in ROAD_CLASSES:
            layer, keys = "roads", ROAD_TAGS
        elif rec["waterway"] in WATERWAYS:
            layer, keys = "osmw", LINE_TAGS["waterway"]
        elif rec["power"] in POWER:
            layer, keys = "osmp", LINE_TAGS["power"]
        else:
            continue
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty:
            continue
        lines = list(g.geoms) if g.geom_type == "MultiLineString" else [g]
        pts = [tuple(cc[:2]) for cc in lines[0].coords]
        add(stores[layer], gtnd.Obj(int(rec["osm_id"]), gtnd.LINESTRING, [(0, pts)], {k: rec[k] for k in keys if rec.get(k) not in (None, "")}), layer)
        n += 1
        if n % 500000 == 0:
            print(f"  lines {n} {time.time() - t0:.0f}s", flush=True)
    poly_cols = ["osm_id", "osm_way_id", "type"] + POLY_TAGS
    sql = (f"select geom, {', '.join(chr(34) + k + chr(34) for k in poly_cols)} from multipolygons "
           "where building is not null or landuse is not null or \"natural\" is not null")
    n = 0
    for row in c.execute(sql):
        blob, vals = row[0], row[1:]
        rec = dict(zip(poly_cols, vals))
        way = rec["osm_way_id"] is not None
        if rec["building"]:
            layer = "osmb"
            if not way and rec["type"] != "multipolygon":
                continue
        elif way and (rec["landuse"] in AREA_LANDUSE or rec["natural"] in AREA_NATURAL):
            layer = "osml"
        elif not way and rec["natural"] == "water" and rec["type"] == "multipolygon":
            layer = "osmw"
        else:
            continue
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty:
            continue
        parts = rings(g)
        if layer == "osmw" and outline_m(parts) >= MAX_LAKE_OUTLINE_M:
            continue
        tags = tags_of([rec[k] for k in POLY_TAGS], POLY_TAGS)
        if way:
            obj = gtnd.Obj(int(rec["osm_way_id"]), gtnd.POLYGON, parts[:1], tags)
        else:
            tags["type"] = "multipolygon"
            obj = gtnd.Obj(int(rec["osm_id"]), gtnd.RELATION, parts, tags)
        add(stores[layer], obj, layer)
        n += 1
        if n % 500000 == 0:
            print(f"  polygons {n} {time.time() - t0:.0f}s", flush=True)
    for layer, store in stores.items():
        objs, cells = write_pieces(layer, store, work)
        print(f"{layer}: {objs} objects in {cells} cells", flush=True)
        store.clear()


def join(work, out):
    groups = {"osm": ("osmb", "osml", "osmw", "osmp"), "roads": ("roads",)}
    sizes = collections.Counter()
    import zlib
    for group, layers in groups.items():
        cells = collections.defaultdict(list)
        for layer in layers:
            for f in glob.glob(os.path.join(work, "pieces-osm", layer, "*.raw")):
                cells[os.path.basename(f)[:-4]].append((layer, f))
        d = os.path.join(out, group)
        os.makedirs(d, exist_ok=True)
        total = 0
        for key, items in cells.items():
            blobs = [(layer, open(f, "rb").read()) for layer, f in sorted(items)]
            total += gtnd.write_cell(os.path.join(d, key + ".gtnd"), blobs)
            for name, raw in blobs:
                cz = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
                sizes[name] += len(cz.compress(raw) + cz.flush())
        print(f"group {group}: {len(cells)} cells, {total / 1e6:.1f} MB")
    import shutil
    os.makedirs(os.path.join(out, "dict"), exist_ok=True)
    for layer in ("osmb", "osml", "osmw", "osmp", "roads"):
        shutil.copy(os.path.join(work, "dict", f"{layer}.json"), os.path.join(out, "dict", f"{layer}.json"))
    for name, s in sorted(sizes.items(), key=lambda kv: -kv[1]):
        print(f"  {name:6s} {s / 1e6:7.2f} MB")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--join-only", action="store_true")
    a = ap.parse_args()
    if not a.join_only:
        bake(a.gpkg, a.work)
    join(a.work, a.out)


if __name__ == "__main__":
    main()
