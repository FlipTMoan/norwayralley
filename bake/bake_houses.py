#!/usr/bin/env python3
"""
House heights and roofs for every building in the tiles fetch_surface.py has fetched the surface model of (1 m, raw/dom1), over the ground of
bake_fine.py (2 m, raw/dtm2): Kartverket's DOM - DTM, CC BY 4.0, into layer "osmh" of the bundle's osm cells (format, measuring and the game's reader:
bake_building_heights.py, World/MeasuredRoof.cs). Owner, 2026-12-22: "House height should be read out per house."

Usage:  python3 -I bake/bake_houses.py --out <bundle copy> [--jobs 6]        (its osm cells are replaced, hard links never written through)
        python3 -I bake/bake_houses.py --self-test
"""
import os
os.environ.setdefault("OMP_NUM_THREADS", "1"); os.environ.setdefault("OPENBLAS_NUM_THREADS", "1")
import argparse, collections, gzip, json, sys, time
from concurrent.futures import ProcessPoolExecutor, as_completed
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_building_heights as bh, bake_building_heights_stream as bs, bake_fine as bf, gtnd

PAD = 256    # m round a cell: a house over its edge


class Surface:
    """1 m pixels, centres on the half metres; NaN where nothing is fetched."""
    def __init__(self, x0, y0, side):
        self.x0, self.y0 = x0, y0
        self.v = np.full((side, side), np.nan, np.float32)

    def put(self, win, a):
        c, r = win[0] * bf.TILE - self.x0, win[1] * bf.TILE - self.y0
        c0, r0, c1, r1 = max(c, 0), max(r, 0), min(c + a.shape[1], self.v.shape[1]), min(r + a.shape[0], self.v.shape[0])
        if c0 < c1 and r0 < r1:
            self.v[r0:r1, c0:c1] = a[r0 - r:r1 - r, c0 - c:c1 - c]

    def covers(self, x0, y0, x1, y1):
        c0, r0, c1, r1 = int((x0 - self.x0) // 1), int((y0 - self.y0) // 1), int((x1 - self.x0) // 1) + 1, int((y1 - self.y0) // 1) + 1
        return c0 >= 0 and r0 >= 0 and c1 <= self.v.shape[1] and r1 <= self.v.shape[0] and bool(np.isfinite(self.v[r0:r1, c0:c1]).all())

    def at(self, e, n):
        c, r = (np.floor(np.asarray(v, float) - o).astype(int) for v, o in ((e, self.x0), (n, self.y0)))
        ok = (c >= 0) & (r >= 0) & (c < self.v.shape[1]) & (r < self.v.shape[0])
        return np.where(ok, self.v[np.clip(r, 0, self.v.shape[0] - 1), np.clip(c, 0, self.v.shape[1] - 1)], np.nan)


class Grid:
    """2 m samples on even metres, bilinear between; NaN where nothing is fetched."""
    def __init__(self, x0, y0, side):
        self.x0, self.y0 = x0, y0
        self.v = np.full((side // 2 + 1, side // 2 + 1), np.nan, np.float32)

    def put(self, win, a):
        i, j, w, h = win
        c, r = (i * bf.TILE - self.x0) // 2, (j * bf.TILE - self.y0) // 2
        c0, r0, c1, r1 = max(c, 0), max(r, 0), min(c + a.shape[1], self.v.shape[1]), min(r + a.shape[0], self.v.shape[0])
        if c0 < c1 and r0 < r1:
            self.v[r0:r1, c0:c1] = a[r0 - r:r1 - r, c0 - c:c1 - c]

    def at(self, e, n):
        x, y = (np.asarray(e, float) - self.x0) / 2, (np.asarray(n, float) - self.y0) / 2
        c = np.clip(np.floor(x).astype(int), 0, self.v.shape[1] - 2)
        r = np.clip(np.floor(y).astype(int), 0, self.v.shape[0] - 2)
        fx, fy, v = x - c, y - r, self.v
        return (v[r, c] * (1 - fx) + v[r, c + 1] * fx) * (1 - fy) + (v[r + 1, c] * (1 - fx) + v[r + 1, c + 1] * fx) * fy


def windows(raw, folder):
    """{file: window} of a folder of answers."""
    out = {}
    for f in os.listdir(os.path.join(raw, folder)):
        if f.endswith(".nc.gz"):
            i, j, size = f[:-6].rsplit("_", 2)
            w, h = map(int, size.split("x"))
            out[f] = (int(i), int(j), w, h)
    return out


def measure_cell(job):
    """{osm key: osmh attributes} of an 8 km cell's houses inside the fetched windows, and how many it could not measure."""
    raw, data, i, j, wins = job
    side = bh.CELL + 2 * PAD
    dom, dtm = (g(i * bh.CELL - PAD, j * bh.CELL - PAD, side) for g in (Surface, Grid))
    for folder, f, win in wins:
        body = gzip.open(os.path.join(raw, folder, f)).read()
        if folder == "dom1":
            dom.put(win, bf.read_nc(body, win[2] * bf.TILE, win[3] * bf.TILE))
        else:
            dtm.put(win, bf.read_nc(body, win[2] * 128 + 1, win[3] * 128 + 1))
    out, failed = {}, 0
    for item, o in bs.cell_buildings(data, i, j, lambda poly, c: dom.covers(*poly.bounds)):
        m = bh.measure(o, dom, dtm, bs.to_utm())
        if m is None or m["conf"] < 1:
            failed += 1
            continue
        out[item[0]] = bh.encode(m)
    return i, j, out, failed


def write(out, found):
    """The measurements into the osm cells; a house on a cell's edge is in each cell that holds it."""
    gd = {"osmb": json.load(open(os.path.join(out, "dict", "osmb.json"), encoding="utf-8"))}
    near = {(i + di, j + dj) for i, j in found for di in (-1, 0, 1) for dj in (-1, 0, 1)}
    rows = grown = 0
    for i, j in sorted(near):
        path = os.path.join(out, "osm", f"{i}_{j}.gtnd")
        if not os.path.exists(path):
            continue
        res = {}
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                res.update(found.get((i + di, j + dj), {}))
        layers = gtnd.read_cell(open(path, "rb").read())
        if "osmb" not in layers:
            continue
        h, objs = gtnd.decode_layer(layers["osmb"], gd)
        keys = sorted({bs.key_of(o) for o in objs if "building" in o.attrs} & res.keys())
        if not keys:
            continue
        before = os.path.getsize(path)
        raw = gtnd.encode_layer([gtnd.Obj(k, gtnd.POINT, [], res[k]) for k in keys], "4326", h["q"], 0, h["origin"], {"layer": "osmh"}, bh.DICT, "osmh")
        bh.write_cell_safely(path, [(n, layers[n]) for n in layers if n != "osmh"] + [("osmh", raw)])
        rows, grown = rows + len(keys), grown + os.path.getsize(path) - before
    path = os.path.join(out, "dict", "osmh.json")
    if os.path.exists(path):
        os.unlink(path)
    json.dump(bh.DICT, open(path, "w"), separators=(",", ":"))
    print(f"osmh: {rows} houses in {len(near)} cells, +{grown / 1e6:.2f} MB")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--out", required=True)
    ap.add_argument("--jobs", type=int, default=6)
    ap.add_argument("--keep", default="", help="JSON file of the measurements per cell: cells in it are not measured again")
    a = ap.parse_args()
    cells = collections.defaultdict(list)
    k = bh.CELL // bf.TILE
    for folder, f, w in [(d, f, w) for d in ("dom1", "dtm2") for f, w in windows(a.raw, d).items()]:
        x0, x1, y0, y1 = (w[0] - 1) // k, (w[0] + w[2]) // k, (w[1] - 1) // k, (w[1] + w[3]) // k
        for i in range(x0, x1 + 1):
            for j in range(y0, y1 + 1):
                cells[(i, j)].append((folder, f, w))
    found = {}
    if a.keep and os.path.exists(a.keep):
        found = {tuple(map(int, c.split("_"))): {int(o): v for o, v in d.items()} for c, d in json.load(open(a.keep)).items()}
    t0, failed, todo = time.time(), 0, [(a.raw, a.out, i, j, w) for (i, j), w in sorted(cells.items(), key=lambda c: -len(c[1])) if (i, j) not in found and any(f[0] == "dom1" for f in w)]
    with ProcessPoolExecutor(a.jobs) as pool:
        for n, r in enumerate(as_completed([pool.submit(measure_cell, t) for t in todo]), 1):
            i, j, res, bad = r.result()
            found[(i, j)] = res
            failed += bad
            if n % 25 == 0 or n == len(todo):
                print(f"{n}/{len(todo)} cells, {sum(map(len, found.values()))} houses, {failed} not measured, {time.time() - t0:.0f} s", flush=True)
                if a.keep:
                    json.dump({f"{c[0]}_{c[1]}": d for c, d in found.items()}, open(a.keep + ".tmp", "w"))
                    os.replace(a.keep + ".tmp", a.keep)
    write(a.out, {c: d for c, d in found.items() if d})


def self_test():
    g = Grid(0, 0, 1024)
    y, x = np.mgrid[0:257:2, 0:257:2]
    g.put((1, 1, 1, 1), 5 + 0.5 * x + 0.25 * y)
    assert abs(g.at(np.array([300.5]), np.array([310.5]))[0] - (5 + 0.5 * 44.5 + 0.25 * 54.5)) < 1e-4
    s = Surface(0, 0, 1024)
    s.put((1, 1, 1, 1), np.arange(256 * 256.0).reshape(256, 256))
    assert s.at(np.array([258.5]), np.array([257.5]))[0] == 256 + 2 and np.isnan(s.at(np.array([255.5]), np.array([300.0]))[0])
    assert s.covers(256, 256, 511.5, 511.5) and not s.covers(200, 260, 300, 300) and not s.covers(400, 400, 600, 500)
    print("bake_houses ok")


if __name__ == "__main__":
    self_test() if "--self-test" in sys.argv else main()
