#!/usr/bin/env python3
"""
OSM (Geofabrik Norway extract → GeoPackage by ogr2ogr with bake/osmconf.ini) → GTND cells, groups "osm" and "roads"
(tasks/plan_20261208_bundled_data.md).

What is kept mirrors the games' Overpass queries (unity/Assets/_Rally/Runtime/Geo/Osm/OverpassQuery.cs, the JS game's
buildings.js asks for a subset):
  group "osm":   layer osmb  buildings: closed ways, and multipolygon relations tagged building
                 layer osml  land cover: closed ways with landuse / natural of the queried classes (no relations), and
                             natural=glacier relations cut at the cell edges and through their nunataks (huge_pieces);
                             with --glaciers the glaciers are NVE's outlines instead of OSM's (nve_glaciers, bake/README.md)
                 layer osmw  waterways (river, stream, canal, drain, ditch) and natural=water multipolygon relations;
                             a relation whose outline is 50 km or more (the live query's OverpassQuery.MaxLakeOutlineM
                             leaves those out) is cut at the cell edges and through its islands into hole-free pieces,
                             each stored in its own cell as a relation with its own negative id (see huge_pieces)
  Water areas wider than a coarse tile (2048 m; osml ways and osmw relations) get "rally:level": the lake's surface in metres
  from the terrain (lake_levels), so the game draws every tile's part of the lake at one level; flowing water (water=river,
  stream, canal, rapids) whose inside spans more than 2 m gets "rally:sloped": "yes" instead (no flat level fits it).
                 layer osmp  power lines, and (since 2026-12-12) barrier=fence ways with the one tag "barrier" (World/Scenery fences;
                             game builds before then skip them: no power tag, no landuse)
                 layer osms  outdoor sports areas (2026-12-17, World/Sports): leisure=pitch | track | stadium | ice_rink polygons and
                             multipolygon relations, and ice areas tagged only sport=skating | ice_skating | ice_hockey | bandy |
                             speed_skating; not buildings, not indoor / covered / under ground / on a roof (layer other than 0); and
                             closed leisure=track lines of sport athletics | running (an oval mapped as its line); tags SPORT_TAGS
  group "roads": layer roads the drivable classes with OverpassQuery.RoadTags
                 layer roadx the classes added 2026-12-11 (tasks/road_types_20261211.md), apart so that older game builds never see
                             them: pedestrian streets, busways and race tracks (lines), railway lines (tram, rail, narrow_gauge,
                             light_rail), cycle / foot paths (cycleway; footway / path designated, not sidewalks), car parks (amenity=parking) and
                             pedestrian squares (highway=pedestrian areas) as polygons / multipolygon relations; tags OverpassQuery.RoadTags
                             (tags that are not GeoPackage columns are read from other_tags)
Coordinates in degrees (EPSG:4326, as Overpass gives them), 4e-6° quantum (≤ 0.22 m north, ≤ 0.1 m east). Relations
are stored as their assembled rings (outer / inner); Overpass gives member ways, the games join them into rings anyway.

Prepare:  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work/osm/norway.gpkg \\
              ~/rally-bake/raw/osm/norway-latest.osm.pbf lines multipolygons -gt 200000 -lco SPATIAL_INDEX=NO
Usage:    python3 -I bake/bake_osm.py [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
                                      [--layers osml,osmw] [--dem ~/rally-bake/data/dem] [--vrt ~/rally-bake/work/dem/dtm10.vrt]
          --layers bakes only those layers again (the others' pieces in work/pieces-osm are joined as they are).
          --sport-points ~/rally-bake/work/sports/points/points.gpkg: floodlight masts for layer osms, prepared with
                     OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG …/points.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf points -where
                     "other_tags LIKE '%\"tower:type\"=>\"lighting\"%' OR other_tags LIKE '%\"light_source\"=>\"floodlight\"%' OR
                     other_tags LIKE '%\"man_made\"=>\"floodlight\"%'" -gt 200000 -lco SPATIAL_INDEX=NO   (22 s; 896 points 2026-12)
          --glaciers ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg: osml's natural=glacier from NVE's 2018-19 inventory
                     (OSM's natural=glacier left out but on Svalbard and Jan Mayen), tagged and cut as OSM glacier relations are.
"""
import argparse, collections, glob, json, os, sqlite3, struct, subprocess, sys, time
import numpy as np
import shapely
import shapely.prepared
from pyproj import Transformer
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
import bake_terrain

CELL = 8192
Q = 4e-6
AREA_LANDUSE = {"farmland", "meadow", "orchard", "farmyard", "grass", "forest", "residential", "industrial", "commercial",
                "retail", "quarry", "cemetery"}
AREA_NATURAL = {"wood", "water", "wetland", "scrub", "grassland", "heath", "bare_rock", "scree", "sand", "glacier"}
WATERWAYS = {"river", "stream", "canal", "drain", "ditch"}
ROAD_CLASSES = {"motorway", "trunk", "primary", "secondary", "tertiary", "unclassified", "residential", "living_street",
                "service", "track", "motorway_link", "trunk_link", "primary_link", "secondary_link", "tertiary_link"}
ROADX_CLASSES = {"pedestrian", "busway", "raceway"}   # layer roadx (OverpassQuery.RoadClasses ends with them)
RAIL_CLASSES = {"tram", "rail", "narrow_gauge", "light_rail"}   # OverpassQuery.RailClasses
PATH_CLASSES = {"cycleway", "footway", "path"}   # OverpassQuery.PathClasses (footway / path only when designated, see is_path)
AREA_SKIP_PARKING = {"underground", "multi-storey", "rooftop", "carports", "garage_boxes"}   # OverpassSource.PavedAreaKept
POWER = {"line", "minor_line"}
SPORT_LEISURE = {"pitch", "track", "stadium", "ice_rink"}   # layer osms (World/Sports/SportsRules.Kinds)
ICE_SPORTS = {"skating", "ice_skating", "ice_hockey", "bandy", "speed_skating"}   # sport=* alone (no leisure) that is an outdoor rink
TRACK_LINE_SPORTS = {"athletics", "running"}   # closed leisure=track lines drawn as an oval band (232 + 48 ways in the 2026-12 extract)
SPORT_TAGS = ["leisure", "sport", "surface", "lit", "name", "seasonal", "lanes", "width"]
NVE_ID = 1_000_000_000      # an NVE glacier is relation NVE_ID + its objectid (OSM relation ids are < 2e7); pieces as huge_pieces
MAX_LAKE_OUTLINE_M = 50000   # relations with a longer outline are cut into pieces per cell (huge_pieces)
LEVEL_EXTENT_M = 2048        # water areas wider or taller than a coarse tile get "rally:level" (lake_levels)
LEVEL_INSET_M = 30           # the level is sampled this far inside the shore (the 20 m terrain blends shore and water)
LEVEL_SAMPLES = 150          # about this many samples per lake
FLOWING = {"river", "stream", "canal", "rapids", "stream_pool"}   # water=* of areas that run downhill
SLOPED_SPREAD_M = 2.0        # flowing water whose inside spans more (10th to 90th percentile) is not drawn as one flat level
ROAD_TAGS = ["highway", "name", "ref", "surface", "lanes", "bridge", "tunnel", "ford", "access", "motorroad", "oneway",
             "maxspeed", "layer", "junction", "width", "est_width"]
# OverpassQuery.RoadTags since RoadsVersion 3; not GeoPackage columns (bake/osmconf.ini), so read from other_tags.
ROAD_TAGS_X = ["motor_vehicle", "motorcar", "vehicle", "psv", "bus", "railway", "area", "amenity", "parking", "location", "building",
               "foot", "bicycle", "footway", "cycleway", "service", "gauge", "covered", "level"]
# Lane tags read by RoadNetwork.DuplicateWays (2026-12-17: a lane that splits off or merges in is not a duplicate): every other_tags
# key starting with one of these (turn:lanes, turn:lanes:forward, placement, placement:backward, ...).
ROAD_TAG_PREFIXES = ("turn:lanes", "placement")


def is_path(highway, other):
    """The paths the live query asks for: every cycleway but crossings; footways and paths designated for walkers or cyclists, not
    sidewalks or crossings (OverpassQuery.BuildRoads)."""
    if highway == "cycleway":
        return other.get("cycleway") != "crossing"
    return highway in ("footway", "path") and (other.get("foot") == "designated" or other.get("bicycle") == "designated") \
        and other.get("footway") not in ("sidewalk", "crossing")
LINE_TAGS = {"waterway": ["waterway", "name", "intermittent", "tunnel", "layer", "width"], "power": ["power"], "barrier": ["barrier"]}
FENCE = '"barrier"=>"fence"'   # in other_tags (not a GeoPackage column, bake/osmconf.ini); 36 812 ways in the 2026-12 extract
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


_HSTORE = None


def hstore(s):
    """GDAL's other_tags ("k"=>"v","k2"=>"v2", quotes and backslashes escaped) as a dict."""
    global _HSTORE
    if not s:
        return {}
    if _HSTORE is None:
        import re
        _HSTORE = re.compile(r'"((?:[^"\\]|\\.)*)"=>"((?:[^"\\]|\\.)*)"')
    unq = lambda t: t.replace('\\"', '"').replace('\\\\', '\\')
    return {unq(k): unq(v) for k, v in _HSTORE.findall(s)}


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


def utm_extent(g):
    """Width and height of a lat/lon geometry's UTM envelope, metres (from its four lat/lon box corners)."""
    x0, y0, x1, y1 = g.bounds
    xs, ys = to_utm.transform([x0, x1, x0, x1], [y0, y0, y1, y1])
    return max(xs) - min(xs), max(ys) - min(ys)


def level_points(utm):
    """Sample points (E, N) inside a lake's UTM polygon, LEVEL_INSET_M from the shore where it is wide enough."""
    inner = utm.buffer(-LEVEL_INSET_M)
    if inner.is_empty or inner.area < 0.05 * utm.area:
        inner = utm
    step = max(20.0, (inner.area / LEVEL_SAMPLES) ** 0.5)
    x0, y0, x1, y1 = inner.bounds
    xs, ys = np.meshgrid(np.arange(x0 + step / 2, x1, step), np.arange(y0 + step / 2, y1, step))
    xs, ys = xs.ravel(), ys.ravel()
    keep = shapely.contains_xy(inner, xs, ys)
    pts = list(zip(xs[keep], ys[keep]))
    if len(pts) < 10:
        pts += [tuple(shapely.get_coordinates(inner.representative_point())[0])]
    return pts


class GtdmHeights:
    """Bilinear heights from the bundle's coarse terrain (data/dem/<i>_<j>.gtdm; no file: sea, 0), as the game's BundleDem."""
    def __init__(self, folder):
        self.folder, self.cells = folder, collections.OrderedDict()

    def cell(self, i, j):
        k = (i, j)
        if k not in self.cells:
            f = os.path.join(self.folder, f"{i}_{j}.gtdm")
            self.cells[k] = bake_terrain.decode(open(f, "rb").read()) if os.path.exists(f) else None
            if len(self.cells) > 64:
                self.cells.popitem(last=False)
        self.cells.move_to_end(k)
        return self.cells[k]

    def at(self, e, n):
        i, j = int(e // CELL), int(n // CELL)
        h = self.cell(i, j)
        if h is None:
            return 0.0
        c, r = (e - CELL * i) / bake_terrain.SPACING, (n - CELL * j) / bake_terrain.SPACING
        c0, r0 = min(int(c), bake_terrain.N - 2), min(int(r), bake_terrain.N - 2)
        fc, fr = c - c0, r - r0
        return float((h[r0, c0] * (1 - fc) + h[r0, c0 + 1] * fc) * (1 - fr) + (h[r0 + 1, c0] * (1 - fc) + h[r0 + 1, c0 + 1] * fc) * fr)


def lake_levels(utms, dem, vrt):
    """
    Each lake's surface, metres: the 20th percentile of the terrain inside it (as the game's Water.LakeLevel, which then
    adds its LakeLift), the higher of Kartverket's DTM 10 (gdallocationinfo on the VRT, nodata left out) and the bundle's
    1 m-step coarse terrain the game draws (a surface rounded up there must not show through the water). Samples at 0 (sea,
    outside Norway) are left out; a lake with no other sample gets None. Also the spread of the inside (90th minus 10th
    percentile, DTM 10 where it answers): [(level, spread)].
    """
    pts = [level_points(u) for u in utms]
    flat = [p for ps in pts for p in ps]
    dtm = None
    if vrt and os.path.exists(vrt):
        out = subprocess.run(["gdallocationinfo", "-valonly", "-geoloc", vrt], input="\n".join(f"{e:.1f} {n:.1f}" for e, n in flat),
                             capture_output=True, text=True).stdout.split("\n")   # exit 1 when a point is off the VRT (an empty line)
        dtm = [float(v) if v.strip() else -1e9 for v in out[:len(flat)]]
        assert len(dtm) == len(flat), (len(dtm), len(flat))
    gt = GtdmHeights(dem)
    levels, k = [], 0
    for ps in pts:
        best, spread = None, 0.0
        for src in ([dtm[k:k + len(ps)]] if dtm else []) + [[gt.at(e, n) for e, n in ps]]:
            hs = [h for h in src if h > 0.05]
            if not hs:
                continue
            hs.sort()
            v = hs[int(len(hs) * 0.2)]
            if best is None:
                spread = hs[int(len(hs) * 0.9)] - hs[int(len(hs) * 0.1)]
            best = v if best is None else max(best, v)
        levels.append((best, spread))   # best None: no terrain there (or none baked yet), no rally:level
        k += len(ps)
    return levels


def split_holes(p):
    """A polygon cut by vertical lines through its holes until none is left (the games draw outer rings only)."""
    if not p.interiors:
        return [p]
    hx0, _, hx1, _ = shapely.Polygon(p.interiors[0]).bounds
    x, (x0, y0, x1, y1) = (hx0 + hx1) / 2, p.bounds
    out = []
    for half in (shapely.box(x0 - 1, y0 - 1, x, y1 + 1), shapely.box(x, y0 - 1, x1 + 1, y1 + 1)):
        for q in polygons(p.intersection(half)):
            out += split_holes(q)
    return out


def polygons(g):
    if g.is_empty:
        return []
    if g.geom_type == "Polygon":
        return [g]
    return [q for part in getattr(g, "geoms", []) for q in polygons(part)]   # lines and points of a touching cut: none


def huge_pieces(obj, utm):
    """
    A lake too long to copy into every cell it touches (outline >= MAX_LAKE_OUTLINE_M: Mjøsa 390 km, Jonsvatnet 52 km), cut
    at the cell edges (exactly: neighbouring pieces share their edge points, so they meet without a gap or an overlap) and
    through its islands into hole-free pieces: [((i, j), Obj)], ids -(relation id * 65536 + k), tags as the relation's.
    Simplified once before the cut (1 m, as the layer), so the cut edges are not moved afterwards; made valid (some OSM
    lakes have touching or crossing rings, which GEOS cannot cut).
    """
    utm = shapely.MultiPolygon(polygons(shapely.make_valid(utm.simplify(SIMPLIFY_M["osmw"], preserve_topology=True))))
    x0, y0, x1, y1 = utm.bounds
    out = []
    for i in range(int(x0 // CELL), int(x1 // CELL) + 1):
        for j in range(int(y0 // CELL), int(y1 // CELL) + 1):
            box = shapely.box(i * CELL, j * CELL, (i + 1) * CELL, (j + 1) * CELL)
            for p in polygons(utm.intersection(box)):
                for q in split_holes(p):
                    if q.area < 1:
                        continue
                    xs, ys = q.exterior.xy
                    lons, lats = to_utm_inv.transform(list(xs), list(ys))
                    k = len(out)
                    assert k < 65536
                    out.append(((i, j), gtnd.Obj(-(obj.id * 65536 + k), gtnd.RELATION, [(0, list(zip(lons, lats)))], dict(obj.attrs))))
    return out


def outside_nve(lonlat_bounds):
    """NVE maps mainland Norway only: OSM keeps the glaciers of Svalbard (north of 71.5 N) and Jan Mayen (west of 4 E)."""
    return lonlat_bounds[1] > 71.5 or lonlat_bounds[2] < 4.0


def nve_glaciers(gpkg):
    """NVE's glaciers (layer bre of the GeoPackage made from Breatlas layer 15 "Bre", EPSG:25833; bake/README.md):
    [(objectid, name or None, valid (Multi)Polygon in EPSG:25833)]."""
    out = []
    for oid, name, main, blob in sqlite3.connect(gpkg).execute("select objectid, brenavn, hovedbrenavn, geom from bre order by objectid"):
        g = shapely.make_valid(shapely.from_wkb(wkb_of(blob)))
        name = (name or "").strip() or (main or "").strip() or None
        if not g.is_empty:
            out.append((oid, name, g))
    return out


def to_utm_geom(g):
    return shapely.transform(g, lambda c: np.column_stack(to_utm.transform(c[:, 0], c[:, 1])))


def sport_kept(building, landuse, layer, other):
    """An outdoor sports area of layer osms: leisure in SPORT_LEISURE, or an ice sport (ICE_SPORTS) with no leisure; not a building,
    not indoor, covered, under ground or on a roof (a layer other than 0)."""
    leisure, sports = other.get("leisure"), set((other.get("sport") or "").split(";"))
    if building or layer not in (None, "", "0") or other.get("indoor") not in (None, "no") or other.get("covered") not in (None, "no") \
            or other.get("location") in ("indoor", "underground", "rooftop", "roof"):
        return False
    return leisure in SPORT_LEISURE or (leisure is None and landuse is None and bool(sports & ICE_SPORTS))


def bake_sports(c, store, points=None):
    """Layer osms (World/Sports): the polygons and relations of sport_kept, closed athletics / running track lines, and (with the
    points GeoPackage of --sport-points) mapped floodlight masts: man_made=mast | tower with tower:type=lighting, light_source=floodlight."""
    t0, n = time.time(), 0
    for blob, oid, wid, building, landuse, layer, other_s in c.execute(
            "select geom, osm_id, osm_way_id, building, landuse, layer, other_tags from multipolygons "
            "where other_tags like '%\"leisure\"=>%' or other_tags like '%\"sport\"=>%'"):
        other = hstore(other_s)
        if not sport_kept(building, landuse, layer, other):
            continue
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty:
            continue
        tags = {k: other[k] for k in SPORT_TAGS if other.get(k)}
        parts = rings(g)
        if wid is not None:
            obj = gtnd.Obj(int(wid), gtnd.POLYGON, parts[:1], tags)
        else:
            tags["type"] = "multipolygon"
            obj = gtnd.Obj(int(oid), gtnd.RELATION, parts, tags)
        add(store, obj, "osms")
        n += 1
    lines = 0
    for blob, oid, layer, other_s in c.execute("select geom, osm_id, layer, other_tags from lines where other_tags like '%\"leisure\"=>\"track\"%'"):
        other = hstore(other_s)
        if not (set((other.get("sport") or "").split(";")) & TRACK_LINE_SPORTS) or layer not in (None, "", "0") \
                or other.get("indoor") not in (None, "no") or other.get("covered") not in (None, "no"):
            continue
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty or g.geom_type != "LineString" or not g.is_closed or len(g.coords) < 5:
            continue
        tags = {k: other[k] for k in SPORT_TAGS if other.get(k)}
        tags["area"] = "no"   # a line (osmconf.ini makes closed leisure ways polygons unless area=no): the game draws an oval band on it
        add(store, gtnd.Obj(int(oid), gtnd.LINESTRING, [(0, [tuple(cc[:2]) for cc in g.coords])], tags), "osms")
        lines += 1
    masts = 0
    for blob, oid, other_s in (sqlite3.connect(points).execute("select geom, osm_id, other_tags from points") if points else []):
        other = hstore(other_s)
        if other.get("tower:type") != "lighting" and other.get("light_source") != "floodlight" and other.get("man_made") != "floodlight":
            continue
        g = shapely.from_wkb(wkb_of(blob))
        tags = {k: other[k] for k in ("man_made", "height", "tower:type", "light_source") if other.get(k)}
        add(store, gtnd.Obj(int(oid), gtnd.POINT, [(0, [(g.x, g.y)])], tags), "osms")
        masts += 1
    print(f"  sports: {n} areas, {lines} track lines, {masts} floodlight masts, {time.time() - t0:.0f}s", flush=True)


def bake(gpkg, work, only=None, dem=None, vrt=None, nve=None, sport_points=None):
    c = sqlite3.connect(gpkg)
    stores = {k: collections.defaultdict(list) for k in ("osmb", "osml", "osmw", "osmp", "osms", "roads", "roadx") if not only or k in only}
    big = []   # water areas wider than a coarse tile: (layer, obj, lat/lon geometry, outline >= MAX_LAKE_OUTLINE_M)
    t0 = time.time()
    line_cols = ["osm_id"] + ROAD_TAGS + ["waterway", "power", "intermittent", "other_tags"]
    sql = (f"select geom, {', '.join(chr(34) + k + chr(34) for k in line_cols)} from lines where highway is not null or waterway is not null or power is not null"
           + (" or other_tags like '%\"railway\"=>%'" if "roadx" in stores else "")
           + (f" or other_tags like '%{FENCE}%'" if "osmp" in stores else ""))
    n = 0
    for row in c.execute(sql):
        blob, vals = row[0], row[1:]
        rec = dict(zip(line_cols, vals))
        if rec["highway"] in ROAD_CLASSES or rec["highway"] in ROADX_CLASSES or rec["highway"] in PATH_CLASSES \
                or (rec["highway"] is None and rec["other_tags"] and '"railway"=>' in rec["other_tags"]):
            other = hstore(rec["other_tags"])
            for k in ROAD_TAGS_X:
                if k in other:
                    rec[k] = other[k]
            lane_keys = [k for k in other if k.startswith(ROAD_TAG_PREFIXES)]
            for k in lane_keys:
                rec[k] = other[k]
            if rec["highway"] in ROAD_CLASSES:
                layer = "roads"
            elif rec["highway"] in ROADX_CLASSES or (rec["highway"] is None and rec.get("railway") in RAIL_CLASSES) \
                    or (rec["highway"] in PATH_CLASSES and is_path(rec["highway"], other)):
                if "roadx" not in stores:
                    continue
                layer = "roadx"
            else:
                continue
            keys = ROAD_TAGS + ROAD_TAGS_X + lane_keys
        elif rec["waterway"] in WATERWAYS:
            layer, keys = "osmw", LINE_TAGS["waterway"]
        elif rec["power"] in POWER:
            layer, keys = "osmp", LINE_TAGS["power"]
        elif rec["highway"] is None and rec["waterway"] is None and rec["power"] is None and rec["other_tags"] and FENCE in rec["other_tags"]:
            layer, keys = "osmp", LINE_TAGS["barrier"]
            rec["barrier"] = "fence"
        else:
            continue
        if layer not in stores:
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
    poly_cols = ["osm_id", "osm_way_id", "type"] + POLY_TAGS + ["other_tags"]
    sql = (f"select geom, {', '.join(chr(34) + k + chr(34) for k in poly_cols)} from multipolygons "
           "where building is not null or landuse is not null or \"natural\" is not null"
           + (" or amenity = 'parking' or other_tags like '%\"highway\"=>\"pedestrian\"%'" if "roadx" in stores else ""))
    n = 0
    for row in c.execute(sql):
        blob, vals = row[0], row[1:]
        rec = dict(zip(poly_cols, vals))
        way = rec["osm_way_id"] is not None
        if "roadx" in stores and not rec["building"] and (rec["amenity"] == "parking" or (rec["other_tags"] and '"highway"=>"pedestrian"' in rec["other_tags"])):
            # A car park or a pedestrian square (OverpassSource.IsPavedArea / PavedAreaKept): not under ground, not on a roof.
            other = hstore(rec["other_tags"])
            if other.get("parking") in AREA_SKIP_PARKING or other.get("location") in ("underground", "rooftop") \
                    or (rec["layer"] not in (None, "", "0")) or (rec["amenity"] != "parking" and other.get("highway") != "pedestrian"):
                continue
            g = shapely.from_wkb(wkb_of(blob))
            if g.is_empty:
                continue
            tags = {k: v for k, v in (("amenity", rec["amenity"]), ("name", rec["name"])) if v}
            for k in ("highway", "surface", "parking", "access"):
                if other.get(k):
                    tags[k] = other[k]
            if "highway" in tags:
                tags["area"] = "yes"   # osmconf.ini drops area= from polygons; a highway polygon is one
            parts = rings(g)
            if way:
                obj = gtnd.Obj(int(rec["osm_way_id"]), gtnd.POLYGON, parts[:1], tags)
            else:
                tags["type"] = "multipolygon"
                obj = gtnd.Obj(int(rec["osm_id"]), gtnd.RELATION, parts, tags)
            add(stores["roadx"], obj, "roadx")
            continue
        if rec["building"]:
            layer = "osmb"
            if not way and rec["type"] != "multipolygon":
                continue
        elif nve and rec["natural"] == "glacier" and not outside_nve(shapely.from_wkb(wkb_of(blob)).bounds):
            continue   # NVE's glaciers instead (below)
        elif way and (rec["landuse"] in AREA_LANDUSE or rec["natural"] in AREA_NATURAL):
            layer = "osml"
        elif not way and rec["natural"] == "water" and rec["type"] == "multipolygon":
            layer = "osmw"
        elif not way and rec["natural"] == "glacier":
            layer = "osml"
        else:
            continue
        if layer not in stores:
            continue
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty:
            continue
        parts = rings(g)
        tags = tags_of([rec[k] for k in POLY_TAGS], POLY_TAGS)
        if way:
            obj = gtnd.Obj(int(rec["osm_way_id"]), gtnd.POLYGON, parts[:1], tags)
        else:
            tags["type"] = "multipolygon"
            obj = gtnd.Obj(int(rec["osm_id"]), gtnd.RELATION, parts, tags)
        if not way and tags.get("natural") == "glacier":
            # A glacier relation (Jostedalsbreen r5742212: 1.2 MB, ~25 cells; nunataks as inner rings): cut at the cell edges and
            # through its nunataks like a huge lake (the game reads one outer ring per area).
            for cell, piece in huge_pieces(obj, to_utm_geom(g)):
                stores[layer][cell].append(piece)
            continue
        if tags.get("natural") == "water" and max(utm_extent(g)) > LEVEL_EXTENT_M:
            big.append((layer, obj, g, not way and outline_m(parts) >= MAX_LAKE_OUTLINE_M))
            continue
        add(stores[layer], obj, layer)
        n += 1
        if n % 500000 == 0:
            print(f"  polygons {n} {time.time() - t0:.0f}s", flush=True)
    if "osms" in stores:
        bake_sports(c, stores["osms"], sport_points)
    if nve and "osml" in stores:
        # NVE's 2018-19 outlines (tasks/plan_20261212_nveglacier.md): each glacier cut at the cell edges and through its nunataks as an
        # OSM glacier relation is, with the tags the game reads (natural=glacier; LandcoverSplat.Glacier, VergeRules, the car's snow).
        t1, pieces = time.time(), 0
        for oid, name, g in nve_glaciers(nve):
            tags = {"natural": "glacier", "type": "multipolygon"}
            if name:
                tags["name"] = name
            for c, piece in huge_pieces(gtnd.Obj(NVE_ID + oid, gtnd.RELATION, [], tags), g):
                stores["osml"][c].append(piece)
                pieces += 1
        print(f"  NVE glaciers: {pieces} pieces, {time.time() - t1:.0f}s", flush=True)
    t1 = time.time()
    utms = [to_utm_geom(g) for _, _, g, _ in big]
    levels = lake_levels(utms, dem, vrt)
    huge = 0
    sloped = 0
    for (layer, obj, g, cut), utm, (level, spread) in zip(big, utms, levels):
        if obj.attrs.get("water") in FLOWING and spread > SLOPED_SPREAD_M:
            # A river down a valley (Istra on Trollstigen, r14304499: 88-696 m) has no one level: drawn flat at its 20th
            # percentile it was a slab in the air over the valley below (2026-12-09). The game draws its centre line instead.
            obj.attrs["rally:sloped"] = "yes"
            sloped += 1
        elif level is not None:
            obj.attrs["rally:level"] = f"{level:.2f}"
        if cut:
            for c, piece in huge_pieces(obj, utm):
                stores[layer][c].append(piece)
                huge += 1
        else:
            add(stores[layer], obj, layer)
    print(f"  levels for {len(big)} water areas wider than {LEVEL_EXTENT_M} m ({sloped} flowing and sloped: none), {sum(1 for b in big if b[3])} cut into {huge} pieces, {time.time() - t1:.0f}s", flush=True)
    for layer, store in stores.items():
        objs, cells = write_pieces(layer, store, work)
        print(f"{layer}: {objs} objects in {cells} cells", flush=True)
        store.clear()


def join(work, out):
    groups = {"osm": ("osmb", "osml", "osmw", "osmp", "osms"), "roads": ("roads", "roadx")}
    sizes = collections.Counter()
    import zlib
    for group, layers in groups.items():
        cells = collections.defaultdict(list)
        for layer in layers:
            for f in glob.glob(os.path.join(work, "pieces-osm", layer, "*.raw")):
                cells[os.path.basename(f)[:-4]].append((layer, f))
        if not cells:
            continue   # a work folder baked for some layers only (--layers)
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
    for layer in ("osmb", "osml", "osmw", "osmp", "osms", "roads", "roadx"):
        if os.path.exists(os.path.join(work, "dict", f"{layer}.json")):
            shutil.copy(os.path.join(work, "dict", f"{layer}.json"), os.path.join(out, "dict", f"{layer}.json"))
    for name, s in sorted(sizes.items(), key=lambda kv: -kv[1]):
        print(f"  {name:6s} {s / 1e6:7.2f} MB")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--join-only", action="store_true")
    ap.add_argument("--layers", help="comma-separated layers to bake again (default: all)")
    ap.add_argument("--dem", default=os.path.expanduser("~/rally-bake/data/dem"))
    ap.add_argument("--vrt", default=os.path.expanduser("~/rally-bake/work/dem/dtm10.vrt"))
    ap.add_argument("--sport-points", help="floodlight masts for layer osms: the points GeoPackage of the Prepare step above (bake_sports)")
    ap.add_argument("--glaciers", help="NVE's glacier GeoPackage (bake/README.md): its outlines replace OSM's natural=glacier in osml")
    a = ap.parse_args()
    if not a.join_only:
        bake(a.gpkg, a.work, set(a.layers.split(",")) if a.layers else None, a.dem, a.vrt, a.glaciers, a.sport_points)
    join(a.work, a.out)


if __name__ == "__main__":
    main()
