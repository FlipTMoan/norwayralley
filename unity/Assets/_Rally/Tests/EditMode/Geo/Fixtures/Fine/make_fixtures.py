#!/usr/bin/env python3
"""
Fixtures for FineGroundTests.cs: a small bundle (data/) with two blocks of the fine ground, cut from a real bake (bake/bake_fine.py --pilot;
Kartverket NHM DTM 1 m, CC BY 4.0), expected.json (what bake_fine.fill makes of a tile, at chosen samples) and the 1 m model of one tile
per block to compare with (truth_*.gtdm: GTDM version 2, 257 x 257, 1 m, 0.05 m steps).

  fine/128_3246   Oslo by Slottsparken: tiles 1024|1025_25975 and 1025_25974
  fine/45_3374    the hillside north of Geiranger: tiles 366|367_26993 and 367_26992

Usage:  python3 -I make_fixtures.py <baked bundle> <folder with gei.nc and kj.nc: the WCS's 1 m windows, 512 x 512 from the south-west tile's
        south-west corner + 0.5 m>      (kept in git; only needed again when the format changes)
"""
import json, os, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.abspath(os.path.join(HERE, *[".."] * 8)), "bake"))
import bake_fine as bf   # noqa: E402
import bake_terrain as bt   # noqa: E402

TILES = {"128_3246": [(1024, 25975), (1025, 25975), (1025, 25974)], "45_3374": [(366, 26993), (367, 26993), (367, 26992)]}
TRUTH = {"kj": (1025, 25975), "gei": (367, 26993)}


def main(bundle, windows):
    import scipy.io
    out = os.path.join(HERE, "data")
    os.makedirs(os.path.join(out, "fine"), exist_ok=True)
    expected = {}
    rng = np.random.default_rng(7)
    for block, tiles in TILES.items():
        have = bf.decode_block(open(os.path.join(bundle, "fine", block + ".gtfn"), "rb").read())
        keep = {(j % 8, i % 8): have[(j % 8, i % 8)] for i, j in tiles}
        open(os.path.join(out, "fine", block + ".gtfn"), "wb").write(bf.encode_block(keep))
        for i, j in tiles:
            h = bf.fill(keep[(j % 8, i % 8)])
            picks = [(0, 0), (0, 1), (1, 0), (256, 256), (255, 256), (256, 255), (1, 1)] + [tuple(map(int, p)) for p in rng.integers(0, 257, (60, 2))]
            expected[f"{i}_{j}"] = [[r, c, round(float(h[r, c]), 4)] for r, c in picks]
    json.dump(expected, open(os.path.join(HERE, "expected.json"), "w"), separators=(",", ":"))
    for name in TRUTH:
        a = scipy.io.netcdf_file(os.path.join(windows, name + ".nc"), mmap=False).variables["Band1"].data.astype(float)[255:512, 255:512]
        bt.QUANTUM = 0.05
        open(os.path.join(HERE, f"truth_{name}.gtdm"), "wb").write(bt.encode2(np.where(a > 1e30, 0, np.maximum(a, 0)), 1.0))
    json.dump({"format": 2, "cell": bt.CELL, "built": "fixture", "sources": {}, "attribution": "test fixture", "covered": ["32_811", "11_843"],
               "groups": {"fine": {"layers": ["fine"], "cells": list(TILES)}}}, open(os.path.join(out, "manifest.json"), "w"), indent=1)


if __name__ == "__main__":
    main(*sys.argv[1:3])
