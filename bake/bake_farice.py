#!/usr/bin/env python3
"""
Glaciers for the far terrain (tasks/plan_20261211_snow_line_glaciers.md): the share of each far-terrain sample covered by
OSM natural=glacier (closed ways and multipolygon relations, glacier:type icefield / snowfield included), so the mountains
past the streamed world show Jostedalsbreen, Folgefonna and Svartisen white in summer as the near terrain does. With --nve
the cover is NVE's 2018-19 glacier outlines instead (bake/README.md; OSM's on Svalbard and Jan Mayen), as osml's (bake_osm.py --glaciers).

  data/farice/<I>_<J>.gtdm   the far tiles' grid (bake_terrain.py --far: n 401, 163.84 m, sample (r, c) at
                             E = 65536 I + 163.84 c, N = 65536 J + 163.84 r, EPSG:25833), GTDM version 2 with the
                             cover in percent (0..100) as the "height". Only tiles with a glacier are written.
  manifest group "farice" (bake_global.py; keys are far tiles, as group "far"). The game: BundleSource.FarIce, FarTerrain.

Each sample's share is counted on a 4 x 4 grid of 40.96 m points around it (PIL polygon fill, holes cut out).

Prepare:  the GeoPackage of bake_osm.py (ogr2ogr ... multipolygons).
Usage:    python3 -I bake/bake_farice.py [--gpkg ~/rally-bake/work/osm/norway.gpkg] [--out ~/rally-bake/data]
                                         [--tiles 4_101,0_103] [--nve ~/rally-bake/work/nve-glacier/bre_2018_2019/bre.gpkg]
"""
import argparse, os, sqlite3, sys, time
import numpy as np
import shapely
from PIL import Image, ImageDraw
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_terrain
from bake_osm import wkb_of, to_utm_geom, polygons, nve_glaciers, outside_nve

TILE = 65536          # far tile side (8 cells of 8192 m)
N = 401               # samples per side, edges shared
SPACING = TILE / (N - 1)
SUB = 4               # points per sample per axis


def glaciers(gpkg, outside_only=False):
    """Every natural=glacier polygon in EPSG:25833 (outside_only: only those NVE does not map, bake_osm.outside_nve)."""
    c = sqlite3.connect(gpkg)
    out = []
    for (blob,) in c.execute("select geom from multipolygons where \"natural\" = 'glacier'"):
        g = shapely.from_wkb(wkb_of(blob))
        if not g.is_empty and (not outside_only or outside_nve(g.bounds)):
            out += polygons(shapely.make_valid(to_utm_geom(g)))
    return out


def tile_cover(polys, I, J):
    """Percent cover (N x N uint8, south row first) of far tile (I, J) from the polygons that meet it."""
    px = SPACING / SUB
    e0, n0 = I * TILE - SPACING / 2, J * TILE - SPACING / 2   # the image's south-west corner: sample (0, 0) is the middle of a 4 x 4 block
    side = N * SUB
    img = Image.new("L", (side, side), 0)
    draw = ImageDraw.Draw(img)
    to_px = lambda xs, ys: list(zip(((np.asarray(xs) - e0) / px).tolist(), (side - (np.asarray(ys) - n0) / px).tolist()))
    for p in polys:
        draw.polygon(to_px(*p.exterior.xy), fill=1)
        for h in p.interiors:
            draw.polygon(to_px(*h.xy), fill=0)
    a = np.asarray(img, np.float64)[::-1]   # south row first
    share = a.reshape(N, SUB, N, SUB).mean(axis=(1, 3))
    return np.round(share * 100).astype(np.uint8)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--gpkg", default=os.path.expanduser("~/rally-bake/work/osm/norway.gpkg"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--tiles", help="comma-separated far tiles I_J (default: every tile a glacier meets)")
    ap.add_argument("--nve", help="NVE's glacier GeoPackage (bake/README.md): its outlines instead of OSM's natural=glacier")
    a = ap.parse_args()
    t0 = time.time()
    polys = [p for _, _, g in nve_glaciers(a.nve) for p in polygons(g)] + glaciers(a.gpkg, True) if a.nve else glaciers(a.gpkg)
    tree = shapely.STRtree(polys)
    print(f"{len(polys)} glacier polygons, {time.time() - t0:.0f}s", flush=True)
    if a.tiles:
        tiles = sorted(tuple(int(v) for v in t.split("_")) for t in a.tiles.split(","))
    else:
        tiles = sorted({(int(x // TILE), int(y // TILE)) for p in polys for x, y in
                        [(p.bounds[0], p.bounds[1]), (p.bounds[2], p.bounds[1]), (p.bounds[0], p.bounds[3]), (p.bounds[2], p.bounds[3])]})
    d = os.path.join(a.out, "farice")
    os.makedirs(d, exist_ok=True)
    total, written = 0, set()
    for I, J in tiles:
        box = shapely.box(I * TILE - SPACING, J * TILE - SPACING, (I + 1) * TILE + SPACING, (J + 1) * TILE + SPACING)
        hit = [polys[k] for k in tree.query(box, predicate="intersects")]
        path = os.path.join(d, f"{I}_{J}.gtdm")
        if not hit:
            if os.path.exists(path):
                os.remove(path)
            continue
        cover = tile_cover(hit, I, J)
        if not cover.any():
            continue
        data = bake_terrain.encode2(cover.astype(np.float64), SPACING)
        with open(path, "wb") as f:
            f.write(data)
        total += len(data)
        written.add(os.path.basename(path))
        print(f"  {I}_{J}: {len(hit)} glaciers, {np.count_nonzero(cover)} samples, {cover.sum() / 100 * SPACING * SPACING / 1e6:.1f} km2, {len(data)} B", flush=True)
    if not a.tiles:
        # A tile that had glacier from another source (OSM before --nve) and has none now would be left stale.
        for f in os.listdir(d):
            if f.endswith(".gtdm") and f not in written:
                os.remove(os.path.join(d, f))
    print(f"farice: {len(written)} tiles, {total / 1e3:.0f} kB, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    main()
