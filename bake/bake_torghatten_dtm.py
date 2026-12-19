#!/usr/bin/env python3
"""
Torghatten's ground from Kartverket's 1 m DTM (hoydedata.no WCS, CC BY 4.0; tasks/plan_20261218_torghatten_dtm1.md): the 640 x 640 m
round the hole, fetched once into ~/rally-bake/raw/torghatten-dtm1/ (owner approved 2026-12-18), as 4 m block means in a small
binary the game reads from Resources (World/TorghattenGround): the coarse tiles there take it instead of the 20 m DTM, so the
mouths get their real cliffs.

  TorghattenGround.bytes   "THGD", i32 version 1, f64 E0, f64 N0 (sample 0,0: the SW cell centre), f32 cell (4), i32 n (160),
                           then n*n i16 LE heights in decimetres, rows south to north, samples west to east.

Usage:  python3 -I bake/bake_torghatten_dtm.py --tif ~/rally-bake/raw/torghatten-dtm1/dtm1_364576_7255568_640.tif \
                --out unity/Assets/_Rally/Runtime/World/Resources/Rock/TorghattenGround.bytes
"""
import argparse, os, struct, subprocess, tempfile
import numpy as np

X0, Y1, SIZE, CELL = 364576, 7256208, 640, 4   # the WCS box: west edge, north edge, metres, block


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--tif", required=True)
    ap.add_argument("--out", required=True)
    a = ap.parse_args()
    with open(a.tif, "rb") as f:
        if f.read(4) not in (b"II*\x00", b"MM\x00*"):
            raise SystemExit("not a TIFF (the WCS answers a refusal as XML)")
    with tempfile.TemporaryDirectory() as tmp:
        raw = os.path.join(tmp, "dtm.raw")
        subprocess.run(["gdal_translate", "-q", "-of", "ENVI", "-ot", "Float32", a.tif, raw], check=True)
        h = np.fromfile(raw, dtype=np.float32).reshape(SIZE, SIZE)[::-1]   # GDAL rows run north to south
    if not np.isfinite(h).all() or h.min() < -50:
        raise SystemExit("nodata in the tile")
    n = SIZE // CELL
    m = h.reshape(n, CELL, n, CELL).mean(axis=(1, 3))
    dm = np.round(m * 10).astype("<i2")
    head = b"THGD" + struct.pack("<iddfi", 1, X0 + CELL / 2, Y1 - SIZE + CELL / 2, CELL, n)
    with open(a.out, "wb") as f:
        f.write(head + dm.tobytes())
    print(f"{a.out}: {n} x {n} at {CELL} m, {m.min():.1f}..{m.max():.1f} m, {len(head) + dm.nbytes} bytes")


if __name__ == "__main__":
    main()
