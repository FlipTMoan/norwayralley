#!/usr/bin/env python3
"""
The bundle's coarse terrain (tasks/plan_20261208_bundled_data.md, step 4b): Kartverket DTM 10 (download_dtm10.py)
resampled per 8192 m cell to 401 x 401 heights 20.48 m apart (8192 / 400; the cell's edges are shared with its
neighbours), area-averaged, 1 m steps. Nodata and sea are 0, as the game treats Kartverket's nodata. A cell that is
0 everywhere (open sea) is not written; the manifest's "covered" list makes the game answer it flat.

  data/dem/<i>_<j>.gtdm   "GTDM", u16 version 1, u16 n (401), f32 spacing (20.48), f32 quantum (1.0),
                          then one deflate-raw block of n*n int16 LE: each height (in quanta) minus the planar
                          prediction left + up - upleft (first row: left; first column: up; first sample: 0).
                          Rows run south to north, samples west to east; sample (r, c) is at
                          E = 8192 i + 20.48 c, N = 8192 j + 20.48 r.

Measured on two sheets (2026-12-08): 20 m / 0.5 m ~ 1.5-2.4 MB per 50 x 50 km, ~260 MB for Norway.
Needs gdalbuildvrt / gdalwarp (GDAL). The zips are read in place through /vsizip/.

Usage:  python3 -I bake/bake_terrain.py [--raw ~/rally-bake/raw] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
                                        [--cells 102_865,103_865] [--jobs 4]
"""
import argparse, glob, json, os, struct, subprocess, sys, time, zlib
from concurrent.futures import ThreadPoolExecutor
import numpy as np

CELL = 8192
N = 401
SPACING = CELL / (N - 1)   # 20.48 m
QUANTUM = 1.0   # 0.5 m made 429 MB for Norway, 1 m 348 MB (owner chose 1 m, 2026-12-08): far terrain, the generated detail adds up to 1.2 m
VERSION = 1


def encode(h):
    """Heights (N x N float, metres, south row first) -> file bytes."""
    v = np.round(np.clip(h, 0, None) / QUANTUM).astype(np.int32)
    p = np.zeros_like(v)
    p[0, 1:] = v[0, :-1]
    p[1:, 0] = v[:-1, 0]
    p[1:, 1:] = v[1:, :-1] + v[:-1, 1:] - v[:-1, :-1]
    r = (v - p).astype("<i2")
    co = zlib.compressobj(9, zlib.DEFLATED, -15)
    body = co.compress(r.tobytes()) + co.flush()
    return b"GTDM" + struct.pack("<HHff", VERSION, N, SPACING, QUANTUM) + body


def decode(data):
    """File bytes -> heights (N x N float32 metres); the reference reader for the games' decoders and the tests."""
    assert data[:4] == b"GTDM"
    version, n, spacing, q = struct.unpack("<HHff", data[4:16])
    assert version == VERSION
    r = np.frombuffer(zlib.decompress(data[16:], -15), dtype="<i2").astype(np.int32).reshape(n, n)
    v = np.zeros_like(r)
    for row in range(n):   # the inverse of the planar predictor, row by row
        if row == 0:
            v[0] = np.cumsum(r[0])
        else:
            # v[row, c] = r + v[row, c-1] + v[row-1, c] - v[row-1, c-1]  ->  cumulative sum of (r + up - upleft)
            d = r[row].copy()
            d[0] += v[row - 1, 0]
            d[1:] += v[row - 1, 1:] - v[row - 1, :-1]
            v[row] = np.cumsum(d)
    return v.astype(np.float32) * q


def warp_cell(vrt, i, j, tmp):
    """gdalwarp the cell to N x N sample points (pixel centres on the sample positions), area average."""
    half = SPACING / 2
    x0, y0 = CELL * i - half, CELL * j - half
    x1, y1 = x0 + N * SPACING, y0 + N * SPACING
    subprocess.run(["gdalwarp", "-q", "-overwrite", "-te", str(x0), str(y0), str(x1), str(y1), "-ts", str(N), str(N),
                    "-r", "average", "-dstnodata", "-32767", "-ot", "Float32", "-of", "ENVI", vrt, tmp], check=True)
    a = np.fromfile(tmp, dtype=np.float32).reshape(N, N)[::-1]   # GDAL rows run north to south
    for f in (tmp, tmp[:-4] + ".hdr", tmp + ".aux.xml"):
        if os.path.exists(f):
            os.remove(f)
    a = np.where(a < -1000, 0, a)
    return a


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--cells", default="")
    ap.add_argument("--jobs", type=int, default=4)
    a = ap.parse_args()
    zips = sorted(glob.glob(os.path.join(a.raw, "dtm10", "zip", "*.zip")))
    tifs = []
    for z in zips:
        import zipfile
        tifs += [f"/vsizip/{z}/{n}" for n in zipfile.ZipFile(z).namelist() if n.endswith(".tif")]
    os.makedirs(os.path.join(a.work, "dem"), exist_ok=True)
    vrt = os.path.join(a.work, "dem", "dtm10.vrt")
    lst = os.path.join(a.work, "dem", "tifs.txt")
    open(lst, "w").write("\n".join(tifs))
    subprocess.run(["gdalbuildvrt", "-q", "-overwrite", "-input_file_list", lst, vrt], check=True)
    if a.cells:
        cells = a.cells.split(",")
    else:
        cells = json.load(open(os.path.join(a.out, "manifest.json")))["covered"]
    out = os.path.join(a.out, "dem")
    os.makedirs(out, exist_ok=True)
    t0 = time.time()
    stats = {"written": 0, "sea": 0, "bytes": 0}

    def one(cell):
        i, j = map(int, cell.split("_"))
        h = warp_cell(vrt, i, j, os.path.join(a.work, "dem", f"{cell}.raw"))
        path = os.path.join(out, f"{cell}.gtdm")
        if not (h > 0).any():
            if os.path.exists(path):
                os.remove(path)
            stats["sea"] += 1
            return
        data = encode(h)
        open(path + ".tmp", "wb").write(data)
        os.replace(path + ".tmp", path)
        stats["written"] += 1
        stats["bytes"] += len(data)

    with ThreadPoolExecutor(a.jobs) as ex:
        for n, _ in enumerate(ex.map(one, cells)):
            if n % 500 == 0:
                print(f"{n}/{len(cells)} cells, {stats['bytes'] / 1e6:.1f} MB, {time.time() - t0:.0f}s", flush=True)
    if not a.cells:   # the whole covered list: a cell without a file is sea (manifest "dem": {"complete": true})
        open(os.path.join(out, "DONE"), "w").write(time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))
    print(f"dem: {stats['written']} cells, {stats['sea']} sea, {stats['bytes'] / 1e6:.1f} MB, {time.time() - t0:.0f}s")


if __name__ == "__main__":
    if len(sys.argv) > 1 and sys.argv[1] == "--self-test":
        rng = np.random.default_rng(1)
        h = np.cumsum(np.cumsum(rng.normal(0, 1, (N, N)), 0), 1) * 0.1 + 500
        h[:50, :50] = 0
        back = decode(encode(h))
        err = np.abs(back - np.round(np.clip(h, 0, None) / QUANTUM) * QUANTUM).max()
        assert err < 1e-3, err
        print("gtdm round trip ok,", len(encode(h)), "bytes")
    else:
        main()
