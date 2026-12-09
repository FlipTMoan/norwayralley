#!/usr/bin/env python3
"""
Fixtures for the bundled-terrain tests (BundleDemTests.cs): a tiny bundle under data/ written by the baker's own encoder
(bake/bake_terrain.py encode), and expected.json (bake_terrain.decode at chosen samples, what the C# decoder must give).

  dem/10_840, dem/11_840   two neighbouring cells of one synthetic surface (hills, a steep face, a stretch of sea at 0 in the
                           south of both cells, so the edge with the sea cell is 0 as in a real bake), so the shared edge is the same in both files
  10_839                   covered without map data and without a terrain file: open sea
  12_840                   covered with map data (the "roads" group) but no terrain file: not baked yet, ask the WCS
  anything else            outside the bundle (abroad)

The cells under data/ are GTDM version 1 (bake_terrain.encode: what an older bundle, or a cell cached from one, holds; the
committed ones still have the 0.5 m steps of before 2026-12-08, a rerun writes 1 m steps).
v2/ holds version 2 files (bake_terrain.encode2, what the bake writes since 2026-12-09) next to a version 1 file of the
same heights, for the test that both decode to exactly the same heights:
  v2/cell_v1.gtdm, cell_v2.gtdm     cell 10_840 above (401 x 401)
  v2/steep_v1.gtdm, steep_v2.gtdm   65 x 65 real heights (DTM 10, Kartverket, CC BY 4.0: cell 20_849 rows 320-384, columns
                                    256-320 of the bundle, 75-1643 m, the steepest crop found), negative weights and
                                    multi-byte varints; copied from ~/rally-bake/data when it is there, otherwise kept
  v2/tiny_v1.gtdm, tiny_v2.gtdm     4 x 4 random heights (too small for the predictor: planar only)

Usage:  python3 -I make_fixtures.py
"""
import json, os, sys
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.abspath(os.path.join(HERE, *[".."] * 8))
sys.path.insert(0, os.path.join(REPO, "bake"))
import bake_terrain as bt   # noqa: E402

OUT = os.path.join(HERE, "data")
CELLS = [(10, 840), (11, 840)]


def surface(e, n):
    """Metres at EPSG:25833 (e, n): rolling hills, a steep east-facing face, sea (0) along the south edge of row 840."""
    h = 300 + 120 * np.sin(e / 1700.0) * np.cos(n / 2300.0) + 400 / (1 + np.exp(-(e - 90500) / 120.0))
    sea = n < 6881600
    return np.where(sea, 0.0, h)


def write_pair(folder, name, h):
    """<name>_v1.gtdm and <name>_v2.gtdm of the same heights (any n)."""
    v1 = bt.encode(h)
    v2 = bt.encode2(h, bt.SPACING)
    assert np.array_equal(bt.decode(v1), bt.decode(v2)), name
    open(os.path.join(folder, f"{name}_v1.gtdm"), "wb").write(v1)
    open(os.path.join(folder, f"{name}_v2.gtdm"), "wb").write(v2)


def main():
    os.makedirs(os.path.join(OUT, "dem"), exist_ok=True)
    expected = {}
    for i, j in CELLS:
        c = np.arange(bt.N) * bt.SPACING
        e, n = np.meshgrid(i * bt.CELL + c, j * bt.CELL + c)   # rows south to north, samples west to east
        data = bt.encode(surface(e, n))
        open(os.path.join(OUT, "dem", f"{i}_{j}.gtdm"), "wb").write(data)
        back = bt.decode(data)
        picks = [(0, 0), (0, 1), (1, 0), (200, 200), (400, 400), (0, 400), (400, 0), (123, 321), (5, 7), (399, 17)]
        expected[f"{i}_{j}"] = [[r, col, float(back[r, col])] for r, col in picks]
    manifest = {"format": 2, "cell": bt.CELL, "built": "fixture", "sources": {}, "attribution": "test fixture",
                "covered": ["10_840", "11_840", "10_839", "12_840"],
                "groups": {"dem": {"layers": ["dem"], "cells": [f"{i}_{j}" for i, j in CELLS]},
                           "roads": {"layers": ["roads"], "cells": ["12_840"]}}}
    json.dump(manifest, open(os.path.join(OUT, "manifest.json"), "w"), indent=1)
    json.dump(expected, open(os.path.join(HERE, "expected.json"), "w"), indent=1)
    v2 = os.path.join(HERE, "v2")
    os.makedirs(v2, exist_ok=True)
    c = np.arange(bt.N) * bt.SPACING
    e, n = np.meshgrid(10 * bt.CELL + c, 840 * bt.CELL + c)
    write_pair(v2, "cell", surface(e, n))
    real = os.path.expanduser("~/rally-bake/data/dem/20_849.gtdm")
    if os.path.exists(real):
        steep = bt.decode(open(real, "rb").read())[320:385, 256:321]
        write_pair(v2, "steep", steep)
    write_pair(v2, "tiny", np.random.default_rng(4).uniform(0, 2500, (4, 4)))
    print("written", [f"{i}_{j}" for i, j in CELLS], [os.path.getsize(os.path.join(OUT, "dem", f"{i}_{j}.gtdm")) for i, j in CELLS],
          {f: os.path.getsize(os.path.join(v2, f)) for f in sorted(os.listdir(v2)) if f.endswith(".gtdm")})


if __name__ == "__main__":
    main()
