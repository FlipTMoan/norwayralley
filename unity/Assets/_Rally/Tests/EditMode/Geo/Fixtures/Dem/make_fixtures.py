#!/usr/bin/env python3
"""
Fixtures for the bundled-terrain tests (BundleDemTests.cs): a tiny bundle under data/ written by the baker's own encoder
(bake/bake_terrain.py encode), and expected.json (bake_terrain.decode at chosen samples, what the C# decoder must give).

  dem/10_840, dem/11_840   two neighbouring cells of one synthetic surface (hills, a steep face, a stretch of sea at 0 in the
                           south of both cells, so the edge with the sea cell is 0 as in a real bake), so the shared edge is the same in both files
  10_839                   covered without map data and without a terrain file: open sea
  12_840                   covered with map data (the "roads" group) but no terrain file: not baked yet, ask the WCS
  anything else            outside the bundle (abroad)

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
    print("written", [f"{i}_{j}" for i, j in CELLS], [os.path.getsize(os.path.join(OUT, "dem", f"{i}_{j}.gtdm")) for i, j in CELLS])


if __name__ == "__main__":
    main()
