#!/usr/bin/env python3
"""
The bundle's coarse terrain (tasks/plan_20261208_bundled_data.md, step 4b): Kartverket DTM 10 (download_dtm10.py)
resampled per 8192 m cell to 401 x 401 heights 20.48 m apart (8192 / 400; the cell's edges are shared with its
neighbours), area-averaged from the 10 m pixels (not the sheets' overviews), holes in the source filled (fill_pits), 1 m
steps. Nodata and sea are 0, as the game treats Kartverket's nodata. A cell that is 0 everywhere (open sea) is not written; the manifest's "covered" list makes the game answer it flat.

  data/dem/<i>_<j>.gtdm   "GTDM", u16 version, u16 n (401), f32 spacing (20.48), f32 quantum (1.0), then the body of
                          version 2 (the default since 2026-12-09) or version 1 (--format 1). Rows run south to north,
                          samples west to east; sample (r, c) is at E = 8192 i + 20.48 c, N = 8192 j + 20.48 r.

  Version 1 (--format 1): one deflate-raw block of n*n int16 LE: each height (in quanta) minus the planar prediction
  left + up - upleft (first row: left; first column: up; first sample: 0).

  Version 2 (default; tasks/lab_20261209_landscape.md, 329 -> 226 MB for Norway): the same 16-byte header
  with version 2 and any n / spacing, then u8 K, u8 S, K taps (i8 dr, i8 dc, i16 w), then one deflate-raw block of
  n*n zigzag uvarints (as GTND: (r << 1) ^ (r >> 31), 7 bits per byte, low first): each height minus its prediction.
  Prediction of sample (row, col): inside (row >= 2, 2 <= col <= n - 3) (sum of w * v[row + dr, col + dc] + 2^(S-1)) >> S
  (arithmetic shift); elsewhere the planar rule of version 1. The taps lie in the two rows before or to the left
  (-2 <= dr <= 0, |dc| <= 2, dc < 0 when dr = 0); the weights (least squares per cell, sum 2^S) are the cell's own.
  The same format serves the far terrain (--far): one file per 64 km tile, far/<I>_<J>.gtdm, I = i // 8, n 401,
  spacing 163.84 m (8 cell samples), area-averaged from the cells, sample (r, c) at E = 65536 I + 163.84 c.

Measured on two sheets (2026-12-08): 20 m / 0.5 m ~ 1.5-2.4 MB per 50 x 50 km, ~260 MB for Norway. The full bake at 1 m:
329 MB in version 1, 226 MB in version 2 (6471 cells).
Needs gdalbuildvrt / gdalwarp (GDAL). The zips are read in place through /vsizip/.

Usage:  python3 -I bake/bake_terrain.py [--raw ~/rally-bake/raw] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
                                        [--cells 102_865,103_865] [--jobs 4] [--format 1]
        python3 -I bake/bake_terrain.py --far [--out ~/rally-bake/data]     (far/ from dem/, GTDM version 2)
        python3 -I bake/bake_terrain.py --self-test
"""
import argparse, glob, json, os, struct, subprocess, sys, time, zlib
from concurrent.futures import ThreadPoolExecutor
import numpy as np

CELL = 8192
N = 401
SPACING = CELL / (N - 1)   # 20.48 m
QUANTUM = 1.0   # 0.5 m made 429 MB for Norway, 1 m 348 MB (owner chose 1 m, 2026-12-08): far terrain, the generated detail adds up to 1.2 m
VERSION = 1   # of encode(); encode2() writes version 2
FORMAT = 2    # what the bake writes by default (the games read both)


def encode(h):
    """Heights (n x n float, metres, south row first; n is N for a cell) -> version 1 file bytes."""
    v = np.round(np.clip(h, 0, None) / QUANTUM).astype(np.int32)
    p = np.zeros_like(v)
    p[0, 1:] = v[0, :-1]
    p[1:, 0] = v[:-1, 0]
    p[1:, 1:] = v[1:, :-1] + v[:-1, 1:] - v[:-1, :-1]
    r = (v - p).astype("<i2")
    co = zlib.compressobj(9, zlib.DEFLATED, -15)
    body = co.compress(r.tobytes()) + co.flush()
    return b"GTDM" + struct.pack("<HHff", VERSION, v.shape[0], SPACING, QUANTUM) + body


# ---- version 2: per-cell least-squares predictor, zigzag uvarint residuals (lab 2026-12-09) ----------------------------
# left, below, below-left, below-right, 2 left, 2 below, then the rest of the 5 x 2 window before (row, col)
V2_TAPS = ((0, -1), (-1, 0), (-1, -1), (-1, 1), (0, -2), (-2, 0), (-1, -2), (-1, 2), (-2, -1), (-2, 1))
V2_SHIFT = 6


def _planar(v):
    p = np.zeros_like(v)
    p[0, 1:] = v[0, :-1]
    p[1:, 0] = v[:-1, 0]
    p[1:, 1:] = v[1:, :-1] + v[:-1, 1:] - v[:-1, :-1]
    return p


def _shifted(v, dr, dc):
    """v[row + dr, col + dc] for the inside samples (rows 2.., cols 2..n-3)."""
    n = v.shape[0]
    return v[2 + dr:n + dr, 2 + dc:n - 2 + dc]


def _zigzag_uvarints(r):
    u = np.where(r >= 0, 2 * r, -2 * r - 1).astype(np.int64).ravel()
    nb = np.ones_like(u)
    t = u >> 7
    while (t > 0).any():
        nb += t > 0
        t >>= 7
    cols = [((u >> (7 * k)) & 0x7F) | np.where(nb > k + 1, 0x80, 0) for k in range(int(nb.max()))]
    m = np.stack(cols, 1).astype(np.uint8)
    return m[np.arange(m.shape[1])[None, :] < nb[:, None]].tobytes()


def encode2(h, spacing=SPACING):
    """Heights (n x n float, metres, south row first) -> version 2 file bytes."""
    v = np.round(np.clip(h, 0, None) / QUANTUM).astype(np.int64)
    n = v.shape[0]
    p = _planar(v)
    w = np.zeros(len(V2_TAPS), np.int64)
    w[0] = 1 << V2_SHIFT
    if n >= 5:
        X = np.stack([_shifted(v, dr, dc).ravel() for dr, dc in V2_TAPS], 1).astype(np.float64)
        y = v[2:, 2:-2].ravel().astype(np.float64)
        if X.any():
            w = np.round(np.linalg.lstsq(X, y, rcond=None)[0] * (1 << V2_SHIFT)).astype(np.int64)
            w[0] += (1 << V2_SHIFT) - w.sum()   # the weights sum to 1: flat ground and sea predict exactly
            w = np.clip(w, -32768, 32767)   # (an i16 each; the decoder does not need the sum)
        acc = sum(wk * _shifted(v, dr, dc) for wk, (dr, dc) in zip(w, V2_TAPS))
        p[2:, 2:-2] = (acc + (1 << (V2_SHIFT - 1))) >> V2_SHIFT
    head = b"GTDM" + struct.pack("<HHff", 2, n, spacing, QUANTUM) + struct.pack("<BB", len(V2_TAPS), V2_SHIFT)
    head += b"".join(struct.pack("<bbh", dr, dc, int(wk)) for (dr, dc), wk in zip(V2_TAPS, w))
    raw = _zigzag_uvarints(v - p)
    bodies = []
    for strategy in (zlib.Z_RLE, zlib.Z_DEFAULT_STRATEGY):   # run-length matches only is ~9 % smaller on real cells; keep the smaller
        co = zlib.compressobj(9, zlib.DEFLATED, -15, 9, strategy)
        bodies.append(co.compress(raw) + co.flush())
    return head + min(bodies, key=len)


def _decode2(data, n, q):
    k, sh = data[16], data[17]
    taps = [struct.unpack_from("<bbh", data, 18 + 4 * t) for t in range(k)]
    raw = zlib.decompress(data[18 + 4 * k:], -15)
    u = np.frombuffer(raw, np.uint8)
    ends = np.flatnonzero(u < 0x80)   # the last byte of each uvarint
    if ends.size != n * n:
        raise ValueError(f"GTDM v2: {ends.size} values, expected {n * n}")
    starts = np.concatenate(([0], ends[:-1] + 1))
    val = np.zeros(n * n, np.int64)
    for b in range(int((ends - starts).max()) + 1):   # byte b of every value that has one
        idx = starts + b
        has = idx <= ends
        val[has] |= (u[idx[has]].astype(np.int64) & 0x7F) << (7 * b)
    res = ((val >> 1) ^ -(val & 1)).reshape(n, n)
    v = np.zeros((n, n), np.int64)
    rows_taps = [(dr, dc, w) for dr, dc, w in taps if dr < 0]
    left_taps = [(-dc, w) for dr, dc, w in taps if dr == 0]
    half = 1 << (sh - 1) if sh else 0
    for row in range(n):
        if row < 2 or n < 5:   # planar: cumulative sum of (residual + up - upleft)
            d = res[row].copy()
            if row:
                d[0] += v[row - 1, 0]
                d[1:] += v[row - 1, 1:] - v[row - 1, :-1]
            v[row] = np.cumsum(d)
            continue
        line = v[row]
        line[0] = res[row, 0] + v[row - 1, 0]
        line[1] = res[row, 1] + line[0] + v[row - 1, 1] - v[row - 1, 0]
        base = sum(w * v[row + dr, 2 + dc:n - 2 + dc] for dr, dc, w in rows_taps) + half
        rr = res[row]
        b = base.tolist()
        lv = line.tolist()
        rl = rr.tolist()
        for c in range(2, n - 2):   # sequential along the row: the left taps
            s_ = b[c - 2]
            for back, w in left_taps:
                s_ += w * lv[c - back]
            lv[c] = rl[c] + (s_ >> sh)
        for c in range(n - 2, n):
            lv[c] = rl[c] + lv[c - 1] + v[row - 1, c] - v[row - 1, c - 1]
        v[row] = lv
    return v


def decode(data):
    """File bytes (version 1 or 2) -> heights (n x n float32 metres); the reference reader for the games' decoders and the tests."""
    assert data[:4] == b"GTDM"
    version, n, spacing, q = struct.unpack("<HHff", data[4:16])
    if version == 2:
        return _decode2(data, n, q).astype(np.float32) * q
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


PIT_M = 100.0   # a sample this far below every sample two away is a hole in the source, not terrain (verify_bundle SPIKE_M)
MARGIN = 3      # samples warped past each edge: a hole just outside the cell repairs the shared edge as the neighbour does


def fill_pits(h, depth=PIT_M):
    """Holes in the source raised to the ground round them (2026-12-18). A sample more than `depth` below every sample two
    away (the ring of its 5 x 5 block, all on land) is a void no 20 m terrain has: DTM 10 2021 has 10 m pixels of 290-440 m
    in 680 m ground at 60.4155 N 5.9429 E (cell 0_821) and a 137 m pit in an 810 m flat at 61.6702 N 12.0767 E (42_835); real
    pits and cirques stay under 90 m at 20 m (Rana Gruber's open pit 81 m, 66.967 N 15.970 E). The 3 x 3 block round each such
    sample is raised, never lowered, to the plane through that ring, from the unrepaired heights (so both cells of a shared
    edge get the same values)."""
    n = h.shape[0]
    offs = [(dr, dc) for dr in range(-2, 3) for dc in range(-2, 3) if max(abs(dr), abs(dc)) == 2]
    ring = np.stack([h[2 + dr:n - 2 + dr, 2 + dc:n - 2 + dc] for dr, dc in offs]).min(axis=0)
    pits = np.argwhere((ring > 0.5) & (ring - h[2:-2, 2:-2] > depth)) + 2
    if not len(pits):
        return h
    out, A = h.copy(), np.array([(1.0, dr, dc) for dr, dc in offs])
    for r, c in pits:
        k = np.linalg.lstsq(A, np.array([h[r + dr, c + dc] for dr, dc in offs], np.float64), rcond=None)[0]
        for dr in (-1, 0, 1):
            for dc in (-1, 0, 1):
                out[r + dr, c + dc] = max(out[r + dr, c + dc], k[0] + k[1] * dr + k[2] * dc)
    return out


def warp_cell(vrt, i, j, tmp, margin=MARGIN):
    """gdalwarp the cell to N x N sample points (pixel centres on the sample positions), area average of the full 10 m
    DTM, holes filled (fill_pits). -ovr NONE (2026-12-18): by default gdalwarp read the sheets' 20 m overviews, up to 98 m off
    the 10 m average on steep ground, and where neighbouring cells' requests met different sheets their shared edge differed
    (16 seams of 2-9 m at cells 115|116_952-960)."""
    half, n = SPACING / 2, N + 2 * margin
    x0, y0 = CELL * i - half - margin * SPACING, CELL * j - half - margin * SPACING
    x1, y1 = x0 + n * SPACING, y0 + n * SPACING
    subprocess.run(["gdalwarp", "-q", "-overwrite", "-ovr", "NONE", "-te", str(x0), str(y0), str(x1), str(y1), "-ts", str(n), str(n),
                    "-r", "average", "-dstnodata", "-32767", "-ot", "Float32", "-of", "ENVI", vrt, tmp], check=True)
    a = np.fromfile(tmp, dtype=np.float32).reshape(n, n)[::-1]   # GDAL rows run north to south
    for f in (tmp, tmp[:-4] + ".hdr", tmp + ".aux.xml"):
        if os.path.exists(f):
            os.remove(f)
    a = np.where(a < -1000, 0, a)
    return fill_pits(a)[margin:margin + N, margin:margin + N]


FAR_CELLS = 8          # a far tile is 8 x 8 cells (65 536 m)
FAR_STEP = 8           # every 8th cell sample: 163.84 m, 401 x 401 per tile


def far_tile(dem, I, J, step=FAR_STEP):
    """Heights (m) of far tile (I, J) from the cells in dem/: the 20.48 m surface area-averaged over a box one far
    spacing wide (trapezoid taps), sampled every `step` cell samples. A cell without a file (sea, abroad) counts as 0."""
    k = N - 1
    m = np.zeros(((FAR_CELLS + 2) * k + 1,) * 2, np.float64)
    for di in range(-1, FAR_CELLS + 1):
        for dj in range(-1, FAR_CELLS + 1):
            f = os.path.join(dem, f"{I * FAR_CELLS + di}_{J * FAR_CELLS + dj}.gtdm")
            if os.path.exists(f):
                r0, c0 = (dj + 1) * k, (di + 1) * k
                m[r0:r0 + N, c0:c0 + N] = decode(open(f, "rb").read())
    w = np.ones(step + 1)
    w[0] = w[-1] = 0.5
    w /= w.sum()
    h = step // 2
    x = m[k - h:k + FAR_CELLS * k + h + 1, k - h:k + FAR_CELLS * k + h + 1]
    y = sum(w[t] * x[:, t:x.shape[1] - step + t] for t in range(step + 1))
    y = sum(w[t] * y[t:y.shape[0] - step + t, :] for t in range(step + 1))
    return y[::step, ::step]


def main_far(out):
    """far/<I>_<J>.gtdm (version 2) for every 64 km tile with a terrain cell."""
    dem, far = os.path.join(out, "dem"), os.path.join(out, "far")
    os.makedirs(far, exist_ok=True)
    tiles = sorted({(int(c.split("_")[0]) // FAR_CELLS, int(c.split("_")[1][:-5]) // FAR_CELLS)
                    for c in os.listdir(dem) if c.endswith(".gtdm")})
    t0, total = time.time(), 0
    for n, (I, J) in enumerate(tiles):
        h = far_tile(dem, I, J)
        path = os.path.join(far, f"{I}_{J}.gtdm")
        data = encode2(h, CELL * FAR_CELLS / (h.shape[0] - 1))
        open(path + ".tmp", "wb").write(data)
        os.replace(path + ".tmp", path)
        total += len(data)
        if n % 20 == 0:
            print(f"{n}/{len(tiles)} far tiles, {total / 1e6:.1f} MB, {time.time() - t0:.0f}s", flush=True)
    print(f"far: {len(tiles)} tiles, {total / 1e6:.1f} MB, {time.time() - t0:.0f}s")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--cells", default="")
    ap.add_argument("--jobs", type=int, default=4)
    ap.add_argument("--format", type=int, default=FORMAT, choices=(1, 2), help=f"GTDM version to write (default {FORMAT})")
    ap.add_argument("--far", action="store_true", help="only build far/ from the cells in dem/")
    a = ap.parse_args()
    if a.far:
        return main_far(a.out)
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
        data = encode2(h) if a.format == 2 else encode(h)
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
        q = np.round(np.clip(h, 0, None) / QUANTUM) * QUANTUM
        b2 = encode2(h)
        assert b2[4] == 2 and np.array_equal(decode(b2), q), "v2 round trip"
        for n in (2, 3, 4, 5, 6, 9):   # tiny grids: planar only up to 4, the predictor from 5
            hs = rng.uniform(0, 3000, (n, n))
            assert np.array_equal(decode(encode2(hs, 1.0)), np.round(hs)), n
        assert np.array_equal(decode(encode2(np.zeros((N, N)))), np.zeros((N, N))), "sea"
        steep = np.add.outer(np.arange(N) * 40.0, np.arange(N) * 7.0)   # 0..19 000 m: large residuals, multi-byte varints
        steep[::7, ::5] += 300
        assert np.array_equal(decode(encode2(steep)), steep), "steep"
        print("gtdm v2 round trip ok,", len(b2), "bytes (v1", len(encode(h)), ")")
        hf = far_tile("/nonexistent", 0, 0)
        assert hf.shape == (N, N) and not hf.any(), "far tile of nothing is sea"
        print("far tile ok")
        g = np.add.outer(np.arange(40) * 3.0, np.arange(40) * 2.0) + 500   # a slope with a 2-sample hole and a real 60 m bowl
        bowl = g.copy(); bowl[28:33, 28:33] -= 60
        g0, g = g, g.copy()
        g[10, 10:12] = 100
        f = fill_pits(np.where(np.arange(40)[:, None] < 20, g, bowl))
        assert np.abs(f[:20] - g0[:20]).max() < 1e-6, "hole filled to the plane"
        assert np.array_equal(f[20:], bowl[20:]), "real bowl kept"
        print("fill_pits ok")
    else:
        main()
