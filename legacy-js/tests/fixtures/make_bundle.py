#!/usr/bin/env python3
"""
Writes the small GTND fixture bundle for tests/bundle.test.mjs with the reference writer bake/gtnd.py.

    python3 -I legacy-js/tests/fixtures/make_bundle.py [~/rally-bake/raw/nvdb/96/000000.json.gz]

bundle/                     manifest.json, dict/*.json, nvdb/, osm/, roads/ cells laid out like the real data/
bundle-orig96.json          the original NVDB sign objects the nvdb96 layer was made from (live answer to compare with)
bundle-decoded.json         gtnd.decode_layer() of every layer, for the JS decoder to match
Real sign plates from an NVDB page (when given) plus synthetic objects for the other geometry kinds and OSM.
"""
import gzip, json, os, shutil, sys
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(HERE, "..", "..", "..", "bake"))
import gtnd, bake_nvdb
from pyproj import Transformer

OUT = os.path.join(HERE, "bundle")
CELL = 8192
SIGN_IDS = [78748717, 78749905, 78750237, 78777214, 78777216, 78775902, 78775905]

page = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/rally-bake/raw/nvdb/96/000000.json.gz")
with gzip.open(page, "rb") as f:
    orig = [o for o in json.load(f)["objekter"] if o["id"] in SIGN_IDS]
assert len(orig) == len(SIGN_IDS), [o["id"] for o in orig]

layers = {}   # (group, cell) -> {layer: [Obj]}


def put(group, layer, obj, cells):
    for c in cells:
        layers.setdefault((group, c), {}).setdefault(layer, []).append(obj)


# NVDB 96: real plates, converted by the baker.
for o in orig:
    obj = bake_nvdb.convert(o, 96, set())
    put("nvdb", "nvdb96", obj, bake_nvdb.cells_of(obj))
# NVDB 105: a speed limit across the cell edge E = 12 * 8192 (stored in both cells).
line = gtnd.Obj(1000105, gtnd.LINESTRING, [(0, [(98200.2, 6897300.7, 12.0), (98400.9, 6897350.1, 14.3)])],
                {"2021": 80, "_tg": "K", "_al": "Nei"})
put("nvdb", "nvdb105", line, bake_nvdb.cells_of(line))
line2 = gtnd.Obj(1000106, gtnd.LINESTRING, [(0, [(98000.0, 6897000.0, 10.0), (98100.0, 6897100.0, 11.0)])], {"2021": 80})
put("nvdb", "nvdb105", line2, bake_nvdb.cells_of(line2))
# NVDB 823: every other geometry kind, relations, extra.lokasjon, a point without height.
x0, y0 = 11 * CELL, 841 * CELL
syn = [
    gtnd.Obj(2000001, gtnd.POLYGON, [(0, [(x0 + 100, y0 + 100, 5.0), (x0 + 200, y0 + 100, 5.0), (x0 + 200, y0 + 200, 6.0), (x0 + 100, y0 + 100, 5.0)]),
                                     (1, [(x0 + 150, y0 + 120, 5.0), (x0 + 180, y0 + 120, 5.0), (x0 + 180, y0 + 150, 5.0), (x0 + 150, y0 + 120, 5.0)])],
             {"10020": "Strekning A"}, [(0, 162, [2000004, 1999990]), (1, 105, [1000105])], {"lokasjon": {"stedfestinger": [{"retning": "MOT"}], "kommuner": [4651]}}),
    gtnd.Obj(2000002, gtnd.MULTIPOLYGON, [(0, [(x0 + 300, y0 + 300, 1.0), (x0 + 310, y0 + 300, 1.0), (x0 + 310, y0 + 310, 1.0), (x0 + 300, y0 + 300, 1.0)]),
                                          (0, [(x0 + 400, y0 + 400, 2.0), (x0 + 420, y0 + 400, 2.0), (x0 + 420, y0 + 420, 2.0), (x0 + 400, y0 + 400, 2.0)]),
                                          (1, [(x0 + 405, y0 + 405, 2.0), (x0 + 410, y0 + 405, 2.0), (x0 + 410, y0 + 410, 2.0), (x0 + 405, y0 + 405, 2.0)])],
             {"10020": "Strekning A"}),
    gtnd.Obj(2000003, gtnd.MULTILINESTRING, [(0, [(x0 + 500.3, y0 + 500.2, 3.25), (x0 + 510.7, y0 + 520.4, 3.5)]), (0, [(x0 + 530, y0 + 530, -999999.0), (x0 + 540, y0 + 545, -999999.0)])],
             {"10020": "Strekning B", "9800": 12.5}),
    gtnd.Obj(2000004, gtnd.POINT, [(0, [(x0 + 600.25, y0 + 600.75, None)])], {}, [], None),
]
for o in syn:
    put("nvdb", "nvdb823", o, bake_nvdb.cells_of(o))

# OSM: a cell in Oslo; buildings, land cover, waterways, water relation, power line, roads.
to_ll = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)
to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
OI, OJ = 31, 815
ox, oy = OI * CELL, OJ * CELL


def ll(dx, dy):
    return to_ll.transform(ox + dx, oy + dy)


def ring(dx, dy, w, h):
    return [ll(dx, dy), ll(dx + w, dy), ll(dx + w, dy + h), ll(dx, dy + h), ll(dx, dy)]


def osm_cells(obj):
    lons = [p[0] for _, pts in obj.parts for p in pts]
    lats = [p[1] for _, pts in obj.parts for p in pts]
    xs, ys = to_utm.transform([min(lons), max(lons), min(lons), max(lons)], [min(lats), min(lats), max(lats), max(lats)])
    i0, j0 = gtnd.cell_of(min(xs), min(ys), CELL)
    i1, j1 = gtnd.cell_of(max(xs), max(ys), CELL)
    return [(i, j) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)]


osm = {
    "osmb": [gtnd.Obj(9000000001, gtnd.POLYGON, [(0, ring(1000, 1000, 12, 8))], {"building": "house", "building:levels": "2"}),
             gtnd.Obj(9000000002, gtnd.POLYGON, [(0, ring(1020, 1000, 30, 12))], {"building": "barn"}),
             gtnd.Obj(9000000003, gtnd.POLYGON, [(0, ring(CELL - 6, 2000, 12, 10))], {"building": "house"}),   # across the east edge
             gtnd.Obj(55, gtnd.RELATION, [(0, ring(1100, 1100, 40, 40)), (1, ring(1110, 1110, 10, 10))], {"building": "yes", "type": "multipolygon"})],
    "osml": [gtnd.Obj(8000000001, gtnd.POLYGON, [(0, ring(2000, 2000, 300, 200))], {"landuse": "forest", "leaf_type": "needleleaved"}),
             gtnd.Obj(8000000002, gtnd.POLYGON, [(0, ring(2400, 2000, 100, 100))], {"natural": "water", "water": "pond", "name": "Tjern"})],
    "osmw": [gtnd.Obj(7000000001, gtnd.LINESTRING, [(0, [ll(1000, 3000), ll(1200, 3100), ll(1400, 3150)])], {"waterway": "stream", "name": "Bekken"}),
             gtnd.Obj(7000000002, gtnd.LINESTRING, [(0, [ll(1500, 3000), ll(1520, 3010)])], {"waterway": "stream", "tunnel": "culvert"}),
             gtnd.Obj(56, gtnd.RELATION, [(0, ring(3000, 3000, 500, 400)), (1, ring(3100, 3100, 50, 50))], {"natural": "water", "type": "multipolygon"})],
    "osmp": [gtnd.Obj(6000000001, gtnd.LINESTRING, [(0, [ll(100, 100), ll(4000, 4000)])], {"power": "line"})],
    "roads": [gtnd.Obj(5000000001, gtnd.LINESTRING, [(0, [ll(900, 900), ll(1500, 950), ll(CELL + 300, 1000)])],
                       {"highway": "primary", "ref": "Rv4", "surface": "asphalt", "maxspeed": "60", "oneway": "yes", "lanes": "2", "bridge": "yes"}),
              gtnd.Obj(5000000002, gtnd.LINESTRING, [(0, [ll(1000, 1500), ll(1100, 1600)])], {"highway": "motorway_link"}),
              gtnd.Obj(5000000003, gtnd.LINESTRING, [(0, [ll(1200, 1500), ll(1300, 1700)])], {"highway": "track", "name": "Skogsvegen"})],
}
for layer, objs in osm.items():
    for o in objs:
        put("roads" if layer == "roads" else "osm", layer, o, osm_cells(o))

# Global dictionaries over all objects of a layer, cells, manifest, decoded reference.
if os.path.isdir(OUT):
    shutil.rmtree(OUT)
os.makedirs(os.path.join(OUT, "dict"))
by_layer = {}
for (g, c), ls in layers.items():
    for name, objs in ls.items():
        for o in objs:
            by_layer.setdefault(name, {})[(o.gtype == gtnd.RELATION, o.id)] = o
gdicts = {name: gtnd.build_global_dict(objs.values(), 2) for name, objs in by_layer.items()}
for name, d in gdicts.items():
    with open(os.path.join(OUT, "dict", name + ".json"), "w", encoding="utf-8") as f:
        json.dump(d, f, ensure_ascii=False, separators=(",", ":"))
groups, decoded = {}, {}
for (g, (i, j)), ls in sorted(layers.items()):
    blobs = []
    for name, objs in sorted(ls.items()):
        if g == "nvdb":
            raw = gtnd.encode_layer(objs, "25833", 0.5, 0.1, (i * CELL, j * CELL), {"type": int(name[4:])}, gdicts[name], name)
        else:
            lon0 = min(p[0] for o in objs for _, pts in o.parts for p in pts)
            lat0 = min(p[1] for o in objs for _, pts in o.parts for p in pts)
            raw = gtnd.encode_layer(objs, "4326", 4e-6, 0, (round(lon0 / 4e-6) * 4e-6, round(lat0 / 4e-6) * 4e-6), {"layer": name}, gdicts[name], name)
        blobs.append((name, raw))
    os.makedirs(os.path.join(OUT, g), exist_ok=True)
    path = os.path.join(OUT, g, f"{i}_{j}.gtnd")
    gtnd.write_cell(path, blobs)
    key = f"{g}/{i}_{j}"
    grp = groups.setdefault(g, {"layers": set(), "cells": []})
    grp["cells"].append(f"{i}_{j}")
    decoded[key] = {}
    for name, raw in gtnd.read_cell(open(path, "rb").read()).items():
        grp["layers"].add(name)
        h, objs = gtnd.decode_layer(raw, gdicts)
        decoded[key][name] = {"header": h, "objs": [{"id": o.id, "gtype": o.gtype, "parts": o.parts, "attrs": o.attrs,
                                                     "rels": o.rels, "extra": o.extra} for o in objs]}
manifest = {"format": gtnd.VERSION, "cell": CELL, "built": "fixture", "sources": {},
            "groups": {g: {"layers": sorted(v["layers"]), "cells": v["cells"]} for g, v in groups.items()},
            "attribution": "test fixture"}
with open(os.path.join(OUT, "manifest.json"), "w") as f:
    json.dump(manifest, f, indent=1)
with open(os.path.join(HERE, "bundle-decoded.json"), "w", encoding="utf-8") as f:
    json.dump(decoded, f, ensure_ascii=False)
with open(os.path.join(HERE, "bundle-orig96.json"), "w", encoding="utf-8") as f:
    json.dump(orig, f, ensure_ascii=False)
print(json.dumps(manifest["groups"]))
