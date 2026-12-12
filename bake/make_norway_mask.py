#!/usr/bin/env python3
"""
The CHOOSE ROUTE map's "only Norway" mask (unity/Assets/WebGLTemplates/Rally/norway-outline.json).

The map greys everything outside one polygon: mainland Norway's land, its fjords and territorial sea, and the sea out to the
Norwegian economic zone (owner 2026-12-11: no grey in the fjords; grey only beyond the land borders with Sweden, Finland and
Russia and beyond the EEZ line at sea). Svalbard and Jan Mayen and their zones are left out: the map is mainland only.

Built from the Geofabrik Norway OSM extract (ODbL) that bake_osm.py uses:
  - the 15 mainland counties (boundary=administrative, admin_level=4), unioned: land plus the 12 nm territorial sea, so every
    fjord is inside, and the exact land borders with Sweden, Finland and Russia;
  - the economic-zone ways (border_type=eez): the agreed lines with Sweden, Denmark, the UK, the Faroes and Russia and the
    200 nm line of mainland Norway, polygonized against the counties' outline; the face that holds the Norwegian Sea is kept.
Simplified in EPSG:25833 to SIMPLIFY_M (land borders stay within that), written as [[lat, lon], ...] rings, 4 decimals,
the format the template's evenodd mask reads.

Usage:  python3 -I bake/make_norway_mask.py [--pbf ~/rally-bake/raw/osm/norway-latest.osm.pbf] [--out unity/Assets/WebGLTemplates/Rally/norway-outline.json]
Needs ogr2ogr (GDAL with the OSM driver), shapely 2 and pyproj.
"""
import argparse, json, os, re, subprocess, tempfile
from shapely.geometry import shape, box, LineString, Point, Polygon, MultiPolygon
from shapely.ops import unary_union, polygonize, snap, transform
from pyproj import Transformer

MAINLAND_COUNTIES = {"Østfold", "Akershus", "Oslo", "Buskerud", "Vestfold", "Telemark", "Agder", "Rogaland", "Vestland",
                     "Møre og Romsdal", "Trøndelag", "Nordland", "Troms", "Finnmark", "Innlandet"}
SEA_POINTS = [(4.0, 62.0), (3.0, 57.5), (20.0, 72.5), (33.0, 71.5)]   # lon, lat: North Sea, Skagerrak side, Norwegian and Barents Sea
SIMPLIFY_M = 150
# The extract's Norway-UK line starts at its point 2; its first leg (point 1, the tripoint with Denmark where the Norway-Denmark
# line ends, 56°05'12"N 3°15'00"E, to point 2) is a way without tags. The agreed line is straight there (1965 agreement).
UK_DK_LEG = [(3.248569, 56.085989), (2.6050276, 56.6086225)]
# The template loads map tiles only within NORWAY ([[57.5, 3.5], [71.4, 31.5]]); at zoom 4-5 the whole tiles that hold it reach
# 0°E and 74.0°N. The zone beyond (the 200 nm line north of 74°N, the Faroes corner west of 0°) would show as bare untiled
# background, so it is cut off there and greyed like the rest of the untiled area.
TILE_BOX = (0.0, 50.0, 40.0, 74.0)   # lon/lat min, max


def ogr(pbf, layer, where, out):
    env = dict(os.environ, OGR_INTERLEAVED_READING="YES")
    subprocess.run(["ogr2ogr", "-f", "GeoJSON", out, pbf, layer, "-where", where], check=True, env=env)
    return json.load(open(out))["features"]


def tags(f):
    return dict(re.findall(r'"([^"]+)"=>"([^"]*)"', f["properties"].get("other_tags") or ""))


def build(pbf):
    with tempfile.TemporaryDirectory() as tmp:
        counties = ogr(pbf, "multipolygons", "boundary='administrative' AND admin_level='4'", os.path.join(tmp, "c.geojson"))
        lines = ogr(pbf, "lines", "other_tags LIKE '%\"border_type\"=>\"eez\"%'", os.path.join(tmp, "l.geojson"))
    found = {f["properties"]["name"] for f in counties} & MAINLAND_COUNTIES
    if found != MAINLAND_COUNTIES:
        raise SystemExit("missing counties: %s" % sorted(MAINLAND_COUNTIES - found))
    land = unary_union([shape(f["geometry"]) for f in counties if f["properties"]["name"] in MAINLAND_COUNTIES]).buffer(0)
    eez = unary_union([LineString(f["geometry"]["coordinates"]) for f in lines if tags(f).get("border_type") == "eez"]
                      + [LineString(UK_DK_LEG)])
    eez = snap(eez, land.boundary, 2e-3)                       # the zone lines end on the territorial-sea lines
    faces = list(polygonize(unary_union([eez, land.boundary])))
    sea = [p for p in faces if any(p.contains(Point(q)) for q in SEA_POINTS)]
    if len(sea) != 1 or not all(sea[0].contains(Point(q)) for q in SEA_POINTS):
        raise SystemExit("economic zone did not close into one face (%d faces hold the sea points)" % len(sea))
    zone = unary_union([land, sea[0]]).buffer(0)
    if isinstance(zone, MultiPolygon):                         # skerries or slivers outside the zone line: keep the big one
        zone = max(zone.geoms, key=lambda g: g.area)
    return Polygon(zone.exterior).intersection(box(*TILE_BOX))   # no holes: lakes and inner slivers are not greyed


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--pbf", default=os.path.expanduser("~/rally-bake/raw/osm/norway-latest.osm.pbf"))
    ap.add_argument("--out", default=os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "unity", "Assets",
                                                  "WebGLTemplates", "Rally", "norway-outline.json"))
    a = ap.parse_args()
    zone = build(a.pbf)
    fwd = Transformer.from_crs(4326, 25833, always_xy=True).transform
    inv = Transformer.from_crs(25833, 4326, always_xy=True).transform
    zone = transform(inv, transform(fwd, zone).simplify(SIMPLIFY_M, preserve_topology=True))
    ring = [[round(y, 4), round(x, 4)] for x, y in zone.exterior.coords]
    with open(a.out, "w") as fh:
        json.dump([ring], fh, separators=(",", ":"))
    print("%s: 1 ring, %d points, %d bytes" % (a.out, len(ring), os.path.getsize(a.out)))


if __name__ == "__main__":
    main()
