#!/usr/bin/env python3
"""
Lakes for the far terrain (tasks/plan_20261216_phone_memory.md, step 4): the share of each far-terrain sample covered by OSM
natural=water (lakes, reservoirs, wide rivers mapped as areas; closed ways and multipolygon relations, islands cut out), so the
far ground past the streamed world shows lakes as water. Under DETAIL RANGE NEAR the streamed world ends at ~1 km and the far
terrain draws the rest: without this, Mjøsa or Tyrifjorden would be ground-coloured past 1 km. The sea needs nothing (0 m).

  data/farwater/<I>_<J>.gtdm  the far tiles' grid as bake_farice.py (n 401, 163.84 m, EPSG:25833), GTDM version 2 with the
                              cover in percent (0..100) as the "height". Only tiles with water are written.
  manifest group "farwater" (bake_global.py; keys are far tiles). The game: BundleSource.FarWater (off until the data is
  published: BundleSource.FarWaterOn), the FarTerrain texture's G channel (negative = water, positive = glacier).

Prepare:  the GeoPackage of bake_osm.py (ogr2ogr ... multipolygons).
Usage:    python3 -I bake/bake_farwater.py [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--out ~/rally-bake/data] [--tiles 4_101,0_103]
"""
import argparse, os, sqlite3, sys, time
import numpy as np
import shapely
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_terrain
from bake_osm import wkb_of, to_utm_geom, polygons
from bake_farice import TILE, SPACING, tile_cover


def lakes(gpkg, box=None):
    """Every natural=water polygon in EPSG:25833 (box: only those whose lat/lon bounds meet (minLon, minLat, maxLon, maxLat))."""
    c = sqlite3.connect(gpkg)
    out = []
    for (blob,) in c.execute("select geom from multipolygons where \"natural\" = 'water'"):
        g = shapely.from_wkb(wkb_of(blob))
        if g.is_empty:
            continue
        if box is not None:
            b = g.bounds
            if b[2] < box[0] or b[0] > box[2] or b[3] < box[1] or b[1] > box[3]:
                continue
        out += polygons(shapely.make_valid(to_utm_geom(g)))
    return out


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--tiles", help="comma-separated far tiles I_J (default: every tile a lake meets)")
    a = ap.parse_args()
    t0 = time.time()
    tiles = sorted(tuple(int(v) for v in t.split("_")) for t in a.tiles.split(",")) if a.tiles else None
    box = None
    if tiles:   # read only the lakes near the asked tiles (a rough lat/lon box with a margin)
        from pyproj import Transformer
        tr = Transformer.from_crs(25833, 4326, always_xy=True)
        pts = [tr.transform(I * TILE + dx, J * TILE + dy) for I, J in tiles for dx in (-TILE, 2 * TILE) for dy in (-TILE, 2 * TILE)]
        box = (min(p[0] for p in pts), min(p[1] for p in pts), max(p[0] for p in pts), max(p[1] for p in pts))
    polys = lakes(a.gpkg, box)
    tree = shapely.STRtree(polys)
    print(f"{len(polys)} water polygons, {time.time() - t0:.0f}s", flush=True)
    if not tiles:
        tiles = sorted({(int(x // TILE), int(y // TILE)) for p in polys for x, y in
                        [(p.bounds[0], p.bounds[1]), (p.bounds[2], p.bounds[1]), (p.bounds[0], p.bounds[3]), (p.bounds[2], p.bounds[3])]})
    d = os.path.join(a.out, "farwater")
    os.makedirs(d, exist_ok=True)
    total, written = 0, set()
    for I, J in tiles:
        box = shapely.box(I * TILE - SPACING, J * TILE - SPACING, (I + 1) * TILE + SPACING, (J + 1) * TILE + SPACING)
        hit = [polys[k] for k in tree.query(box, predicate="intersects")]
        path = os.path.join(d, f"{I}_{J}.gtdm")
        cover = tile_cover(hit, I, J) if hit else None
        if cover is None or not cover.any():
            if os.path.exists(path):
                os.remove(path)
            continue
        data = bake_terrain.encode2(cover.astype(np.float64), SPACING)
        with open(path, "wb") as f:
            f.write(data)
        total += len(data)
        written.add(os.path.basename(path))
        print(f"  {I}_{J}: {len(hit)} lakes, {np.count_nonzero(cover)} samples, {cover.sum() / 100 * SPACING * SPACING / 1e6:.1f} km2, {len(data)} B", flush=True)
    print(f"farwater: {len(written)} tiles, {total / 1e3:.0f} kB, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    main()
