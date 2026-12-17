#!/usr/bin/env python3
"""
Tree canopy from Kartverket's surface model (DOM − DTM, 1 m, CC BY 4.0) → group "canopy" of a TEST bundle, 16 m cells
(tasks/plan_20261217_building_heights.md §5, 2026-12-17, phase 2; test boxes only: central Oslo and Lillehammer).

Canopy height model (CHM) = DOM − DTM at each 1 m pixel. Left out (counted as "not canopy"): OSM building footprints grown by 1.5 m
(layer osmb: walls, eaves, a crane over a roof), water (osml natural=water, osmw areas and rivers/streams by width), roads and
railways grown to their half width + 1.5 m (layers roads, roadx: cars, signs, bridges over a road). A pixel is canopy when its CHM is
between 2.5 m (over bushes, fences and cars) and 45 m (masts, chimneys).

Per 16 m cell (the grid of the data plan's SR16 "cover" group: 512 × 512 per 8192 m bundle cell, column = E, row 0 = the south edge):
  cover   canopy pixels / 256, in percent 0–100           (byte 0)
  height  90th percentile of the canopy pixels, 0.25 m steps, 0 when under 4 canopy pixels   (byte 1)
  255     no measurement (outside the DOM tiles): the game keeps today's forest there
File canopy/<i>_<j>.gtch:  b"GTCH" | u16 version 1 | u16 n 512 | deflate-raw(cover plane, n × n bytes, row by row from the south
then height plane). Broadleaf / conifer: not here; SR16's species (already read by the game) and OSM leaf_type stay the source.

Usage:  python3 -I bake/bake_canopy.py --raw ~/rally-bake/raw/dom-test --data ~/rally-bake/data --out ~/rally-bake/work/dom-test/data
        (after bake_building_heights.py made the test bundle; adds group "canopy" to its manifest)
        python3 -I bake/bake_canopy.py --selftest
"""
import argparse, json, math, os, struct, sys, tempfile, time, zlib
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
from bake_building_heights import Mosaic, CELL

N = 512
PX = CELL // N            # 16 m
MIN_H, MAX_H = 2.5, 45.0
GROW = 1.5
NODATA = 255


def cell_stats(chm, excluded):
    """(cover %, height byte) of one 16 × 16 m cell's CHM (NaN: no data) and exclusion mask; (255, 255) without data."""
    if np.isnan(chm).mean() > 0.5:
        return NODATA, NODATA
    canopy = (~excluded) & (chm >= MIN_H) & (chm <= MAX_H)
    k = int(canopy.sum())
    cover = int(round(100 * k / chm.size))
    h = float(np.quantile(chm[canopy], 0.9)) if k >= 4 else 0.0
    return cover, min(254, int(round(h / 0.25)))


def planes(chm, excluded):
    """cover and height planes (rows south → north) of a CHM whose shape is a multiple of PX, row 0 = north (raster order)."""
    rows, cols = chm.shape[0] // PX, chm.shape[1] // PX
    cover = np.full((rows, cols), NODATA, np.uint8)
    height = np.full((rows, cols), NODATA, np.uint8)
    for r in range(rows):
        for c in range(cols):
            sl = (slice(r * PX, (r + 1) * PX), slice(c * PX, (c + 1) * PX))
            cover[rows - 1 - r, c], height[rows - 1 - r, c] = cell_stats(chm[sl], excluded[sl])
    return cover, height


def write_gtch(path, cover, height):
    c = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
    body = c.compress(cover.tobytes() + height.tobytes()) + c.flush()
    data = b"GTCH" + struct.pack("<HH", 1, N) + body
    if os.path.exists(path) and os.stat(path).st_nlink > 1:
        os.unlink(path)
    with open(path + ".tmp", "wb") as f:
        f.write(data)
    os.replace(path + ".tmp", path)
    return len(data)


def read_gtch(data):
    assert data[:4] == b"GTCH"
    v, n = struct.unpack_from("<HH", data, 4)
    raw = zlib.decompress(data[8:], -15)
    a = np.frombuffer(raw, np.uint8)
    return a[:n * n].reshape(n, n), a[n * n:].reshape(n, n)


ROAD_HALF = {"motorway": 6, "trunk": 5, "primary": 4.5, "secondary": 4, "tertiary": 3.5, "residential": 3, "unclassified": 3,
             "living_street": 3, "service": 2.5, "pedestrian": 3, "busway": 3.5, "cycleway": 1.5, "footway": 1.2}


def exclusion(data, cells, e0, n1, shape, to_utm):
    """1 m mask (raster order, row 0 = north edge n1) of buildings, water and roads near the box."""
    import shapely
    mask = np.zeros(shape, bool)
    H, W = shape

    def burn(geom):
        if geom.is_empty:
            return
        x0, y0, x1, y1 = geom.bounds
        c0, c1 = max(0, int(math.floor(x0 - e0))), min(W, int(math.ceil(x1 - e0)))
        r0, r1 = max(0, int(math.floor(n1 - y1))), min(H, int(math.ceil(n1 - y0)))
        if c0 >= c1 or r0 >= r1:
            return
        gx, gy = np.meshgrid(e0 + np.arange(c0, c1) + 0.5, n1 - np.arange(r0, r1) - 0.5)
        mask[r0:r1, c0:c1] |= shapely.contains_xy(geom, gx, gy)

    def geoms(o):
        parts = []
        for role, pts in o.parts:
            if len(pts) < 2:
                continue
            xs, ys = to_utm.transform([p[0] for p in pts], [p[1] for p in pts])
            parts.append((role, list(zip(xs, ys))))
        return parts

    seen = set()
    for (i, j) in cells:
        for group, layers in (("osm", ("osmb", "osml", "osmw")), ("roads", ("roads", "roadx"))):
            p = os.path.join(data, group, f"{i}_{j}.gtnd")
            if not os.path.exists(p):
                continue
            L = gtnd.read_cell(open(p, "rb").read())
            for ly in layers:
                if ly not in L:
                    continue
                r = gtnd._Reader(L[ly]); n = r.uvar(); hd = json.loads(bytes(r.bytes(n)))
                gd = {hd["gdict"]: json.load(open(os.path.join(data, "dict", hd["gdict"] + ".json")))} if hd.get("gdict") else {}
                _, objs = gtnd.decode_layer(L[ly], gd)
                for o in objs:
                    key = (ly, o.gtype, o.id)
                    if key in seen:
                        continue
                    seen.add(key)
                    t = o.attrs
                    if ly == "osmb":
                        want = "building" in t and t.get("building") != "roof"
                    elif ly in ("osml", "osmw"):
                        want = t.get("natural") == "water" or t.get("waterway") in ("river", "stream", "canal", "riverbank")
                    else:
                        want = (t.get("highway") or t.get("railway")) is not None and t.get("tunnel") is None
                    if not want:
                        continue
                    parts = geoms(o)
                    if not parts:
                        continue
                    try:
                        if o.gtype in (gtnd.POLYGON, gtnd.MULTIPOLYGON, gtnd.RELATION) and ly != "roads" and ly != "roadx" or (ly == "roadx" and o.gtype != gtnd.LINESTRING):
                            outer = [pts for role, pts in parts if role == 0 and len(pts) >= 4]
                            inner = [pts for role, pts in parts if role == 1 and len(pts) >= 4]
                            for ring in outer:
                                g = shapely.Polygon(ring, [h for h in inner if shapely.Polygon(ring).contains(shapely.Point(h[0]))])
                                burn(g.buffer(GROW if ly == "osmb" else 0.5))
                        else:
                            if ly in ("roads", "roadx"):
                                try:
                                    half = float(str(t.get("width", "")).replace("m", "").strip()) / 2
                                except ValueError:
                                    half = ROAD_HALF.get(t.get("highway"), 2.0 if t.get("railway") else 2.5)
                            else:
                                try:
                                    half = float(str(t.get("width", "")).replace("m", "").strip()) / 2
                                except ValueError:
                                    half = {"river": 6, "canal": 5}.get(t.get("waterway"), 1.0)
                            for _, pts in parts:
                                burn(shapely.LineString(pts).buffer(half + (GROW if ly in ("roads", "roadx") else 0.5)))
                    except Exception:
                        continue
    return mask


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw/dom-test"))
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/work/dom-test/data"))
    ap.add_argument("--areas", default="oslo,lill")
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    if a.selftest:
        return selftest()
    from pyproj import Transformer
    to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
    if os.path.realpath(a.out).startswith(os.path.realpath(a.data)):
        raise SystemExit("--out must not be inside --data")
    tmp = tempfile.mkdtemp(prefix="chm-")
    os.makedirs(os.path.join(a.out, "canopy"), exist_ok=True)
    grids = {}
    t0 = time.time()
    for ar in a.areas.split(","):
        dom, dtm = Mosaic(a.raw, ar, "dom", tmp), Mosaic(a.raw, ar, "dtm", tmp)
        # Crop to whole 16 m cells.
        ea, eb = -(-dom.e0 // PX) * PX, (dom.e1 // PX) * PX
        na, nb = -(-dom.n0 // PX) * PX, (dom.n1 // PX) * PX
        r0, c0 = dom.n1 - nb, ea - dom.e0
        chm = (dom.a - dtm.a)[r0:r0 + nb - na, c0:c0 + eb - ea]
        cells = {(i, j) for i in range(ea // CELL, (eb - 1) // CELL + 1) for j in range(na // CELL, (nb - 1) // CELL + 1)}
        excl = exclusion(a.data, cells, ea, nb, chm.shape, to_utm)
        cover, height = planes(chm, excl)
        print(f"{ar}: {chm.shape[1]} × {chm.shape[0]} m, excluded {excl.mean() * 100:.0f} %, canopy cover mean {cover[cover != NODATA].mean():.1f} %, "
              f"{time.time() - t0:.0f} s", flush=True)
        np.savez_compressed(os.path.join(tmp, f"{ar}.npz"), cover=cover, height=height)
        # Into the 8 km cells' planes.
        for (i, j) in cells:
            g = grids.setdefault((i, j), (np.full((N, N), NODATA, np.uint8), np.full((N, N), NODATA, np.uint8)))
            gc0, gr0 = (ea - i * CELL) // PX, (na - j * CELL) // PX
            for r in range(cover.shape[0]):
                gr = gr0 + r
                if not 0 <= gr < N:
                    continue
                for c in range(cover.shape[1]):
                    gc = gc0 + c
                    if 0 <= gc < N:
                        g[0][gr, gc], g[1][gr, gc] = cover[r, c], height[r, c]
    total = 0
    for (i, j), (cv, ht) in sorted(grids.items()):
        n = write_gtch(os.path.join(a.out, "canopy", f"{i}_{j}.gtch"), cv, ht)
        total += n
        known = int((cv != NODATA).sum())
        print(f"canopy {i}_{j}: {n} bytes, {known} of {N * N} cells measured ({n / max(known, 1):.2f} B per measured cell)")
    mp = os.path.join(a.out, "manifest.json")
    man = json.load(open(mp))
    man["groups"]["canopy"] = {"layers": ["canopy"], "cells": sorted(f"{i}_{j}" for i, j in grids)}
    man["stamps"]["canopy"] = "dom1"
    man["sources"]["canopy"] = "Kartverket DOM/DTM 1 m (hoydedata.no WCS, CC BY 4.0), test area " + a.areas
    json.dump(man, open(mp + ".tmp", "w"), separators=(",", ":"))
    os.replace(mp + ".tmp", mp)
    print(f"canopy: {len(grids)} cells, {total} bytes; npz of the boxes in {tmp}")


def selftest():
    rng = np.random.default_rng(3)
    chm = np.zeros((32, 32), np.float32)
    chm[:16, :16] = 18 + rng.normal(0, 1, (16, 16))         # NW cell: forest, 18 m
    chm[:16, 16:] = np.where(rng.random((16, 16)) < 0.25, 12, 0.3)   # NE: a quarter canopy, 12 m
    chm[16:, :16] = 9                                         # SW: a building 9 m tall …
    excl = np.zeros_like(chm, bool); excl[16:, :16] = True     # … which the footprint leaves out
    chm[16:, 16:] = np.nan                                    # SE: no data
    cover, height = planes(chm, excl)
    assert cover.shape == (2, 2)
    assert cover[1, 0] == 100 and abs(height[1, 0] * 0.25 - 19.3) < 1.0, (cover, height)
    assert 18 <= cover[1, 1] <= 32 and height[1, 1] == 48, (cover, height)
    assert cover[0, 0] == 0 and height[0, 0] == 0, "the building is not canopy"
    assert cover[0, 1] == NODATA and height[0, 1] == NODATA
    d = tempfile.mkdtemp()
    cv = np.full((N, N), NODATA, np.uint8); ht = cv.copy(); cv[0, 0], ht[0, 0] = 42, 80
    write_gtch(os.path.join(d, "t.gtch"), cv, ht)
    c2, h2 = read_gtch(open(os.path.join(d, "t.gtch"), "rb").read())
    assert c2[0, 0] == 42 and h2[0, 0] == 80 and (c2 == cv).all()
    print("bake_canopy self-test ok")


if __name__ == "__main__":
    main()
