#!/usr/bin/env python3
"""
OSM marinas, harbours and slipways with their piers → the game's harbour table (tasks/plan_20261216_boats.md, 2026-12-16).

The boats (World/Boats) need, per harbour, where it is, how big, how many berths, and the piers / jetties the boats tie to.
Not in the data bundle yet: this writes a small Resources table (unity/Assets/_Rally/Runtime/World/Resources/Boats/Harbours.bytes),
as the landmark table was made (a one-off over the GeoPackage, regenerate with a review). The plan proposes moving it into the
bundle's "poi" group (layer "osmh") at the next bake; the game then reads the same records from there.

Kept (nodes from --points, areas from the multipolygons layer of --gpkg):
  kind 0 marina     leisure=marina, seamark:harbour:category=marina / marina_no_facilities
  kind 1 harbour    harbour=yes or seamark:type=harbour without a category (small guest harbours, village quays)
  kind 2 fishing    seamark:harbour:category=fishing
  kind 3 slipway    leisure=slipway (nodes; ways: their seaward end is unknown, both ends kept as one record at the midpoint)
  left out: seamark categories ferry, passenger, cargo, roro, container, tanker, bulk, naval (no leisure boats there).
A node inside a kept area, or within 120 m of a node of the same kind, is merged into it (the capacity carried over).
capacity: OSM capacity, else seamark:harbour:berths / berths; 0 unknown.
Piers: man_made=pier ways (lines) and areas (outline) within 150 m of an area harbour or 300 m of a node harbour, each given to the
nearest one; coordinates simplified to 0.5 m.

Format (little endian): b"GTBH", u16 version 1, u32 count; per harbour: i64 osm id (areas: way id or -relation id), u8 kind,
u8 flags (1: an area), i32 E, i32 N (dm, EPSG:25833), u16 radius m, u16 capacity, u16 ring points, ring as i16 dE, dN (half metres from
the centre); u16 piers; per pier u8 flags (1: area outline), u16 points, points as i16 dE, dN (half metres).

Prepare:  OSM_CONFIG_FILE=bake/osmconf.ini ogr2ogr -f GPKG ~/rally-bake/work/boats-data/points.gpkg ~/rally-bake/raw/osm/norway-latest.osm.pbf \\
              points -where "other_tags LIKE '%\"leisure\"=>\"marina\"%' OR other_tags LIKE '%\"leisure\"=>\"slipway\"%' OR other_tags LIKE
              '%\"seamark:type\"=>\"harbour\"%' OR other_tags LIKE '%\"harbour\"=>%'" -gt 200000 -lco SPATIAL_INDEX=NO      (40 s)
Usage:    python3 -I bake/bake_harbours.py [--points …] [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--out …/Harbours.bytes]
"""
import argparse, collections, math, os, re, sqlite3, struct, time
import numpy as np
import shapely
from pyproj import Transformer

to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
_H = re.compile(r'"((?:[^"\\]|\\.)*)"=>"((?:[^"\\]|\\.)*)"')
SKIP_CATS = {"ferry", "passenger", "cargo", "roro", "container", "tanker", "bulk", "naval"}
AREA_REACH, NODE_REACH, MERGE_M, MAX_RADIUS = 150.0, 300.0, 120.0, 800


def hstore(s):
    return {k: v for k, v in _H.findall(s or "")}


def wkb_of(blob):
    env = (blob[3] >> 1) & 7
    return blob[8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[env]:]


def kind_of(t):
    cat = t.get("seamark:harbour:category")
    if cat in SKIP_CATS:
        return None
    if t.get("leisure") == "marina" or cat in ("marina", "marina_no_facilities"):
        return 0
    if cat == "fishing":
        return 2
    if t.get("leisure") == "slipway":
        return 3
    if t.get("harbour") == "yes" or t.get("seamark:type") == "harbour":
        return 1
    return None


def capacity(t):
    for k in ("capacity", "seamark:harbour:berths", "berths", "capacity:berths"):
        m = re.match(r"\s*(\d+)", t.get(k, ""))
        if m:
            return min(int(m.group(1)), 65535)
    return 0


def utm(g):
    return shapely.transform(g, lambda c: np.column_stack(to_utm.transform(c[:, 0], c[:, 1])))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--points", default=os.path.expanduser("~/rally-bake/work/boats-data/points.gpkg"))
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--out", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "unity/Assets/_Rally/Runtime/World/Resources/Boats/Harbours.bytes"))
    a = ap.parse_args()
    t0 = time.time()
    areas, nodes = [], []   # dicts: id, kind, cap, geom (UTM)
    gp = sqlite3.connect(f"file:{a.gpkg}?mode=ro", uri=True)
    q = ("select osm_id, osm_way_id, geom, other_tags from multipolygons where other_tags like '%\"leisure\"=>\"marina\"%' "
         "or other_tags like '%\"seamark:type\"=>\"harbour\"%' or other_tags like '%\"harbour\"=>%' or other_tags like '%\"leisure\"=>\"slipway\"%'")
    for rid, wid, geom, other in gp.execute(q):
        t = hstore(other)
        k = kind_of(t)
        if k is None:
            continue
        g = utm(shapely.from_wkb(wkb_of(geom)))
        oid = int(wid) if wid else -int(rid)
        areas.append(dict(id=oid, kind=k, cap=capacity(t), geom=g))
    pc = sqlite3.connect(f"file:{a.points}?mode=ro", uri=True)
    for oid, geom, other in pc.execute("select osm_id, geom, other_tags from points"):
        t = hstore(other)
        k = kind_of(t)
        if k is None:
            continue
        p = shapely.from_wkb(wkb_of(geom))
        e, n = to_utm.transform(p.x, p.y)
        nodes.append(dict(id=int(oid), kind=k, cap=capacity(t), geom=shapely.Point(e, n)))
    # slipway ways (lines layer)
    for oid, geom, other in gp.execute("select osm_id, geom, other_tags from lines where other_tags like '%\"leisure\"=>\"slipway\"%'"):
        g = utm(shapely.from_wkb(wkb_of(geom)))
        nodes.append(dict(id=int(oid), kind=3, cap=0, geom=g.interpolate(0.5, normalized=True)))
    print(f"areas {len(areas)}, nodes {len(nodes)} {time.time() - t0:.0f}s", flush=True)

    # merge nodes into areas / near nodes of the same kind
    tree = shapely.STRtree([x["geom"] for x in areas])
    kept = []
    merged = 0
    for nd in nodes:
        hit = tree.query(nd["geom"], predicate="intersects")
        if len(hit):
            ar = areas[hit[0]]
            ar["cap"] = ar["cap"] or nd["cap"]
            ar["kind"] = min(ar["kind"], nd["kind"])
            merged += 1
            continue
        kept.append(nd)
    nodes = []
    for nd in kept:
        twin = next((x for x in nodes if x["kind"] == nd["kind"] and x["geom"].distance(nd["geom"]) < MERGE_M), None)
        if twin:
            twin["cap"] = twin["cap"] or nd["cap"]
            merged += 1
        else:
            nodes.append(nd)
    harbours = areas + nodes
    print(f"merged {merged}; harbours {len(harbours)} " + str(collections.Counter(h["kind"] for h in harbours)), flush=True)

    # piers
    reach = [h["geom"].buffer(AREA_REACH if h in areas else NODE_REACH) for h in harbours]
    htree = shapely.STRtree(reach)
    for h in harbours:
        h["piers"] = []
    npier = 0
    for table, flag in (("lines", 0), ("multipolygons", 1)):
        for oid, geom in gp.execute(f"select osm_id, geom from {table} where other_tags like '%\"man_made\"=>\"pier\"%'"):
            g = utm(shapely.from_wkb(wkb_of(geom)))
            hit = htree.query(g, predicate="intersects")
            if not len(hit):
                continue
            best = min(hit, key=lambda i: harbours[i]["geom"].distance(g))
            parts = []
            if flag:
                polys = list(g.geoms) if g.geom_type == "MultiPolygon" else [g]
                parts = [p.exterior for p in polys]
            else:
                parts = list(g.geoms) if g.geom_type == "MultiLineString" else [g]
            for ln in parts:
                ln = ln.simplify(0.5)
                if len(ln.coords) >= 2:
                    harbours[best]["piers"].append((flag, list(ln.coords)))
                    npier += 1
    print(f"piers kept {npier} {time.time() - t0:.0f}s", flush=True)

    out = bytearray(b"GTBH" + struct.pack("<HI", 1, len(harbours)))
    dm = lambda v: int(round(v * 10))
    hm = lambda v: max(-32768, min(32767, int(round(v * 2))))   # offsets in half metres (piers are within ~1.1 km of the centre)
    for h in sorted(harbours, key=lambda h: (h["geom"].centroid.y, h["geom"].centroid.x)):
        g = h["geom"]
        c = g.centroid if g.geom_type != "Point" else g
        ring = []
        if g.geom_type in ("Polygon", "MultiPolygon"):
            poly = max(g.geoms, key=lambda p: p.area) if g.geom_type == "MultiPolygon" else g
            ring = list(poly.exterior.simplify(1.0).coords)[:-1]
            radius = max(math.hypot(x - c.x, y - c.y) for x, y in ring)
        else:
            radius = 0
        radius = min(int(math.ceil(radius)), MAX_RADIUS)
        out += struct.pack("<qBBiiHHH", h["id"], h["kind"], 1 if ring else 0, dm(c.x), dm(c.y), radius, h["cap"], len(ring))
        for x, y in ring:
            out += struct.pack("<hh", hm(x - c.x), hm(y - c.y))
        out += struct.pack("<H", len(h["piers"]))
        for flag, pts in h["piers"]:
            out += struct.pack("<BH", flag, len(pts))
            for x, y in pts:
                out += struct.pack("<hh", hm(x - c.x), hm(y - c.y))
    os.makedirs(os.path.dirname(a.out), exist_ok=True)
    with open(a.out, "wb") as f:
        f.write(out)
    print(f"wrote {a.out}: {len(out)} bytes, {len(harbours)} harbours, {npier} piers, "
          f"{sum(1 for h in harbours if h['cap'])} with capacity, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    main()
