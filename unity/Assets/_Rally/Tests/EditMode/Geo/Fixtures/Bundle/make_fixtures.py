#!/usr/bin/env python3
"""
Fixtures for the bundle tests (BundleTests.cs): a tiny bundle under data/ written by the bakers' own code (bake/gtnd.py,
bake/bake_nvdb.py convert), the original answers it was made from, and decoded.json (gtnd.decode_layer of every layer,
what the C# decoder must give).

  nvdb   real NVDB objects: 8 sign plates (96) from the first downloaded page, the 162 / 89 / 90 / 91 test fixtures of
         World/Fixtures, and two synthetic speed limits (105), one crossing a cell border
  osm    a synthetic Overpass answer (buildings, land cover, a lake relation with a hole, a stream, a power line)
  roads  synthetic roads, one crossing the same border, one in a third cell
data_lake/ (lake_bundle): a lake over four cells with an island, cut into pieces by bake_osm.huge_pieces with a baked level
data_nigard/ (nigard_bundle): the real Nigardsbrevatnet (relation 5845303, outer ring and islands) from the bundle's osm cell
         10_837 and that cell's real terrain (dem/10_837.gtdm, Kartverket DTM 10, NLOD) from a built bundle (WorldLakeTests)

Usage (downloaded data is untrusted: isolated mode):
  python3 -I make_fixtures.py ~/rally-bake/raw/nvdb/96/000000.json.gz
  python3 -I make_fixtures.py --lake-only   (data_lake/ alone)
  python3 -I make_fixtures.py --nigard-only [~/rally-bake/data]   (data_nigard/ alone, from a built bundle)
  python3 -I make_fixtures.py --tables-only   (data_bin/ alone: data/'s dictionaries as binary tables and its manifest as
                                               manifest.bin, "covered" = every listed cell so the cell bitsets are used)
"""
import gzip, json, os, shutil, sys
from pyproj import Transformer

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, *[".."] * 8))
sys.path.insert(0, os.path.join(REPO, "bake"))
import gtnd, bake_nvdb, bake_osm   # noqa: E402

WORLD = os.path.join(HERE, "..", "..", "..", "World", "Fixtures")
OUT = os.path.join(HERE, "data")
CELL = 8192
to_ll = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)
SLIM = ("href", "kontraktsområder", "riksvegruter", "vegforvaltere", "adresser", "kommuner", "fylker")


def slim(o):
    """Drop what no parser reads and the bundle does not keep (keeps the fixture small)."""
    o = {k: v for k, v in o.items() if k != "href"}
    if "lokasjon" in o:
        o["lokasjon"] = {k: v for k, v in o["lokasjon"].items() if k not in SLIM}
    return o


def pick_signs(page):
    objs = [o for o in json.load(gzip.open(page))["objekter"] if any(e["id"] == 5530 for e in o["egenskaper"])]
    side = lambda o: ((o.get("lokasjon") or {}).get("stedfestinger") or [{}])[0].get("sideposisjon")
    has = lambda o, p: any(e["id"] == p for e in o["egenskaper"])
    wanted = [lambda o: has(o, 1910), lambda o: has(o, 1910), lambda o: has(o, 5128), lambda o: has(o, 1970),
              lambda o: side(o) is None, lambda o: side(o) == "M", lambda o: side(o) == "V", lambda o: side(o) == "H"]
    out = []
    for w in wanted:
        o = next((o for o in objs if w(o) and o not in out), None)
        if o is not None:
            out.append(o)
    return [slim(o) for o in out]


def speed_limits():
    # E = 262144 is a cell border (i = 32); the first line crosses it, the second lies east of it.
    def obj(i, pts, kmh):
        wkt = "LINESTRING Z (" + ",".join(f"{x} {y} {z}" for x, y, z in pts) + ")"
        return {"id": i, "egenskaper": [{"id": 2021, "verdi": kmh}], "geometri": {"wkt": wkt, "srid": 5973},
                "lokasjon": {"vegsystemreferanser": [{"strekning": {"trafikantgruppe": "K", "adskilte_løp": "Nei"}}]}}
    return [obj(900001, [(262000.25, 6793000.5, 200.1), (262300.5, 6793050.0, 201.7)], 60),
            obj(900002, [(263000.0, 6793100.0, 205.3), (263400.0, 6793100.0, 206.0)], 80)]


def ll(x, y):
    lon, lat = to_ll.transform(x, y)
    return round(lat, 7), round(lon, 7)


def ring(cx, cy, r, n):
    import math
    pts = [ll(cx + r * math.cos(2 * math.pi * k / n), cy + r * math.sin(2 * math.pi * k / n)) for k in range(n)]
    return pts + pts[:1]


def geom(pts):
    return [{"lat": a, "lon": b} for a, b in pts]


def bounds(pts):
    return {"minlat": min(p[0] for p in pts), "minlon": min(p[1] for p in pts), "maxlat": max(p[0] for p in pts), "maxlon": max(p[1] for p in pts)}


def way(i, pts, tags):
    return {"type": "way", "id": i, "bounds": bounds(pts), "geometry": geom(pts), "tags": tags}


def overpass():
    """Features west and east of the border E = 262144 near Lillehammer; roads likewise and one further north."""
    feats = [
        way(1001, ring(261800, 6793200, 8, 4), {"building": "house", "building:levels": "2"}),
        way(1002, ring(262600, 6793300, 7, 4), {"building": "house"}),
        way(1003, ring(261500, 6793500, 120, 7), {"landuse": "forest"}),
        way(1004, ring(262500, 6792800, 90, 6), {"natural": "wood", "leaf_type": "needleleaved"}),
        way(1005, [ll(261900, 6793400), ll(262000, 6793450), ll(262400, 6793500)], {"waterway": "stream", "name": "Testbekken"}),
        way(1006, [ll(261000, 6792000), ll(263000, 6794000)], {"power": "line"}),
    ]
    outer, inner = ring(261700, 6792700, 150, 9), ring(261700, 6792700, 40, 5)
    pts = outer + inner
    feats.append({"type": "relation", "id": 2001, "bounds": bounds(outer), "tags": {"natural": "water", "name": "Testtjern", "type": "multipolygon"},
                  "members": [{"type": "way", "ref": 0, "role": "outer", "geometry": geom(outer)},
                              {"type": "way", "ref": 0, "role": "inner", "geometry": geom(inner)}]})
    roads = [
        {"type": "way", "id": 3001, "tags": {"highway": "primary", "ref": "Fv 255", "maxspeed": "60"}, "geometry": geom([ll(261200, 6793000), ll(261900, 6793050)])},
        {"type": "way", "id": 3002, "tags": {"highway": "residential", "name": "Grensevegen"}, "geometry": geom([ll(262000, 6793100), ll(262150, 6793120), ll(262500, 6793150)])},
        {"type": "way", "id": 3003, "tags": {"highway": "track"}, "geometry": geom([ll(261500, 6801500), ll(261600, 6801600)])},
    ]
    return feats, roads


def osm_obj(el):
    """bake_osm.py's object for an Overpass element (its rings come from the GeoPackage; here from the answer)."""
    tags = dict(el["tags"])
    if el["type"] == "relation":
        parts = [(0 if m["role"] == "outer" else 1, [(g["lon"], g["lat"]) for g in m["geometry"]]) for m in el["members"]]
        return gtnd.Obj(el["id"], gtnd.RELATION, parts, tags)
    pts = [(g["lon"], g["lat"]) for g in el["geometry"]]
    closed = pts[0] == pts[-1] and len(pts) > 3
    return gtnd.Obj(el["id"], gtnd.POLYGON if closed else gtnd.LINESTRING, [(0, pts)], tags)


def osm_layer(el):
    t = el["tags"]
    return "osmb" if "building" in t else "osmw" if "waterway" in t or el["type"] == "relation" else "osmp" if "power" in t else "roads" if "highway" in t else "osml"


def lake_bundle():
    """data_lake/: a 5 x 3 km lake over cells 31..32 x 828..829 (E = 262144, N = 6791168 are cell borders) with a 400 m island in cell 32_829,
    cut by the baker's huge_pieces, tagged rally:level 200.00, osm group only."""
    import shapely
    out = os.path.join(HERE, "data_lake")
    shutil.rmtree(out, ignore_errors=True)
    for d in ("dict", "osm"):
        os.makedirs(os.path.join(out, d))
    utm = shapely.Polygon([(260000, 6790000), (265000, 6790000), (265000, 6793000), (260000, 6793000)],
                          [[(263000, 6791500), (263400, 6791500), (263400, 6791900), (263000, 6791900)]])
    lake = gtnd.Obj(77, gtnd.RELATION, [], {"natural": "water", "name": "Teststorvatnet", "type": "multipolygon", "rally:level": "200.00"})
    pieces = bake_osm.huge_pieces(lake, utm)
    gdict = gtnd.build_global_dict([o for _, o in pieces], 2)
    json.dump(gdict, open(os.path.join(out, "dict", "osmw.json"), "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    by_cell = {}
    for c, o in pieces:
        by_cell.setdefault(c, []).append(o)
    keys = []
    for (i, j), lst in sorted(by_cell.items()):
        lon0 = min(p[0] for o in lst for _, pts in o.parts for p in pts)
        lat0 = min(p[1] for o in lst for _, pts in o.parts for p in pts)
        origin = (round(lon0 / bake_osm.Q) * bake_osm.Q, round(lat0 / bake_osm.Q) * bake_osm.Q)
        raw = gtnd.encode_layer(lst, "4326", bake_osm.Q, 0, origin, {"layer": "osmw"}, gdict, "osmw")
        gtnd.write_cell(os.path.join(out, "osm", f"{i}_{j}.gtnd"), [("osmw", raw)])
        keys.append(f"{i}_{j}")
    manifest = {"format": gtnd.VERSION, "cell": CELL, "built": "fixture", "sources": {}, "attribution": "test fixture",
                "groups": {"osm": {"layers": ["osmb", "osml", "osmp", "osmw"], "cells": keys}}}   # the cells hold osmw only
    json.dump(manifest, open(os.path.join(out, "manifest.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("lake:", len(pieces), "pieces in", keys)


def nigard_bundle(root):
    """data_nigard/: Nigardsbrevatnet (r5845303) re-encoded alone (local values, no dictionary) in osm/10_837 and the built
    bundle's terrain cell 10_837 copied as it is; the 8 cells around covered and empty (sea in the slope margin)."""
    out = os.path.join(HERE, "data_nigard")
    shutil.rmtree(out, ignore_errors=True)
    for d in ("osm", "dem"):
        os.makedirs(os.path.join(out, d))
    dicts = {}
    for f in os.listdir(os.path.join(root, "dict")):
        dicts[f[:-5]] = json.load(open(os.path.join(root, "dict", f), encoding="utf-8"))
    cell = gtnd.read_cell(open(os.path.join(root, "osm", "10_837.gtnd"), "rb").read())
    lake = [o for o in gtnd.decode_layer(cell["osmw"], dicts)[1] if o.id == 5845303][0]
    lon0 = min(p[0] for _, pts in lake.parts for p in pts)
    lat0 = min(p[1] for _, pts in lake.parts for p in pts)
    origin = (round(lon0 / bake_osm.Q) * bake_osm.Q, round(lat0 / bake_osm.Q) * bake_osm.Q)
    raw = gtnd.encode_layer([lake], "4326", bake_osm.Q, 0, origin, {"layer": "osmw"})
    gtnd.write_cell(os.path.join(out, "osm", "10_837.gtnd"), [("osmw", raw)])
    shutil.copyfile(os.path.join(root, "dem", "10_837.gtdm"), os.path.join(out, "dem", "10_837.gtdm"))
    # The 8 cells around are covered (a tile box with its margin reaches into them) and hold nothing: no features, sea terrain.
    covered = [f"{10 + di}_{837 + dj}" for di in (-1, 0, 1) for dj in (-1, 0, 1)]
    manifest = {"format": gtnd.VERSION, "cell": CELL, "built": "fixture", "sources": {}, "attribution": "test fixture; terrain Kartverket DTM 10 (NLOD), OSM (ODbL)",
                "covered": covered,
                "groups": {"osm": {"layers": ["osmb", "osml", "osmp", "osmw"], "cells": ["10_837"]}, "dem": {"layers": ["dem"], "cells": ["10_837"]}}}
    json.dump(manifest, open(os.path.join(out, "manifest.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    print("nigard:", lake.attrs, len(lake.parts), "rings")


def tables_bundle():
    """data_bin/: dict/<table>.gtsd and manifest.bin made from data/ by the bakers' code (bake_global.write_tables)."""
    import bake_global
    out = os.path.join(HERE, "data_bin")
    os.makedirs(os.path.join(out, "dict"), exist_ok=True)
    for d in (out, os.path.join(out, "dict")):   # the files, not Unity's .meta files
        for f in os.listdir(d):
            if not f.endswith(".meta") and os.path.isfile(os.path.join(d, f)):
                os.remove(os.path.join(d, f))
    for f in os.listdir(os.path.join(OUT, "dict")):
        if f.endswith(".json"):
            shutil.copy(os.path.join(OUT, "dict", f), os.path.join(out, "dict", f))
    m = json.load(open(os.path.join(OUT, "manifest.json"), encoding="utf-8"))
    m["covered"] = sorted({c for g in m["groups"].values() for c in g["cells"]})
    m["dicts"] = bake_global.write_tables(out, m["groups"])
    for f in os.listdir(os.path.join(out, "dict")):
        if f.endswith(".json"):
            os.remove(os.path.join(out, "dict", f))
    with open(os.path.join(out, "manifest.bin"), "wb") as f:
        f.write(gtnd.encode_manifest(m))


def main():
    if "--tables-only" in sys.argv:
        tables_bundle()
        return
    if "--lake-only" in sys.argv:
        lake_bundle()
        return
    if "--nigard-only" in sys.argv:
        args = [a for a in sys.argv[1:] if not a.startswith("--")]
        nigard_bundle(os.path.expanduser(args[0] if args else "~/rally-bake/data"))
        return
    page = os.path.expanduser(sys.argv[1] if len(sys.argv) > 1 else "~/rally-bake/raw/nvdb/96/000000.json.gz")
    shutil.rmtree(OUT, ignore_errors=True)
    for d in ("dict", "nvdb", "osm", "roads"):
        os.makedirs(os.path.join(OUT, d))
    signs = pick_signs(page)
    with open(os.path.join(HERE, "signs_original.json"), "w", encoding="utf-8") as f:
        json.dump({"objekter": signs}, f, ensure_ascii=False, indent=0)
    limits = speed_limits()
    with open(os.path.join(HERE, "limits_original.json"), "w", encoding="utf-8") as f:
        json.dump({"objekter": limits}, f, ensure_ascii=False, indent=0)
    types = {96: signs, 105: limits}
    for t, name in ((162, "nvdb_162_atk.json"), (89, "nvdb_89_drammen.json"), (90, "nvdb_90_drammen.json"), (91, "nvdb_91_drammen.json")):
        types[t] = json.load(open(os.path.join(WORLD, name), encoding="utf-8"))["objekter"]
    manifest = {"format": gtnd.VERSION, "cell": CELL, "built": "fixture", "sources": {}, "groups": {}, "attribution": "test fixture"}
    cells = {}   # (group, cell) -> [(layer, raw)]
    for t, originals in sorted(types.items()):
        objs = [o for o in (bake_nvdb.convert(o, t, set()) for o in originals) if o]
        gdict = gtnd.build_global_dict(objs, 2)
        json.dump(gdict, open(os.path.join(OUT, "dict", f"nvdb{t}.json"), "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
        by_cell = {}
        for o in objs:
            for c in bake_nvdb.cells_of(o):
                by_cell.setdefault(c, []).append(o)
        for (i, j), lst in by_cell.items():
            lst.sort(key=lambda o: (int(o.parts[0][1][0][1] // 256), o.parts[0][1][0][0]))
            raw = gtnd.encode_layer(lst, "25833", 0.5, 0.1, (i * CELL, j * CELL), {"type": t}, gdict, f"nvdb{t}")
            cells.setdefault(("nvdb", f"{i}_{j}"), []).append((f"nvdb{t}", raw))
    feats, roads = overpass()
    json.dump({"elements": feats}, open(os.path.join(HERE, "overpass_original.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=0)
    json.dump({"elements": roads}, open(os.path.join(HERE, "roads_original.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=0)
    stores = {}
    for el in feats + roads:
        stores.setdefault(osm_layer(el), []).append(osm_obj(el))
    for layer, objs in stores.items():
        gdict = gtnd.build_global_dict(objs, 2)
        json.dump(gdict, open(os.path.join(OUT, "dict", f"{layer}.json"), "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
        by_cell = {}
        for o in objs:
            lons = [p[0] for _, pts in o.parts for p in pts]
            lats = [p[1] for _, pts in o.parts for p in pts]
            for c in bake_osm.cells_of(lons, lats):
                by_cell.setdefault(c, []).append(o)
        for (i, j), lst in by_cell.items():
            lst.sort(key=lambda o: (round(o.parts[0][1][0][1] / 0.002), o.parts[0][1][0][0]))
            lon0 = min(p[0] for o in lst for _, pts in o.parts for p in pts)
            lat0 = min(p[1] for o in lst for _, pts in o.parts for p in pts)
            origin = (round(lon0 / bake_osm.Q) * bake_osm.Q, round(lat0 / bake_osm.Q) * bake_osm.Q)
            raw = gtnd.encode_layer(lst, "4326", bake_osm.Q, 0, origin, {"layer": layer}, gdict, layer)
            cells.setdefault(("roads" if layer == "roads" else "osm", f"{i}_{j}"), []).append((layer, raw))
    decoded = {}
    gdicts = {os.path.basename(f)[:-5]: json.load(open(os.path.join(OUT, "dict", f), encoding="utf-8")) for f in os.listdir(os.path.join(OUT, "dict"))}
    for (group, key), layers in sorted(cells.items()):
        layers.sort(key=lambda lr: (len(lr[0]), lr[0]))   # nvdb89 < nvdb105 as bake_nvdb's numeric sort
        path = os.path.join(OUT, group, key + ".gtnd")
        gtnd.write_cell(path, layers)
        g = manifest["groups"].setdefault(group, {"layers": [], "cells": []})
        g["cells"].append(key)
        for name, raw in gtnd.read_cell(open(path, "rb").read()).items():
            if name not in g["layers"]:
                g["layers"].append(name)
            header, objs = gtnd.decode_layer(raw, gdicts)
            decoded.setdefault(f"{group}/{key}", {})[name] = {"header": header, "objects": [
                {"id": o.id, "gtype": o.gtype, "parts": [[r, [list(p) for p in pts]] for r, pts in o.parts], "attrs": o.attrs,
                 "rels": [[s, t, ids] for s, t, ids in o.rels], "extra": o.extra} for o in objs]}
    for g in manifest["groups"].values():
        g["layers"].sort()
        g["cells"].sort()
    json.dump(manifest, open(os.path.join(OUT, "manifest.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    json.dump(decoded, open(os.path.join(HERE, "decoded.json"), "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print({k: v["cells"] for k, v in manifest["groups"].items()})
    lake_bundle()


if __name__ == "__main__":
    main()
