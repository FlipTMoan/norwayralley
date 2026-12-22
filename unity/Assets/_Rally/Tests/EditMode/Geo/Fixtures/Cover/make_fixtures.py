#!/usr/bin/env python3
"""
Fixtures for CoverTests.cs: a small bundle (data/) with four cells of the baked forest (bake/bake_cover.py), expected.json (per tile the SHA-1 of the
baker's species, crown and height bytes, 128 x 128, south row first) and the two WMS pictures of four of the tiles (wms/, from the mirror of
unity/Tools/serve.py). Skogressurskart SR16 © NIBIO (NLOD).

Usage:  python3 -I make_fixtures.py <baked bundle> <mirror folder of wms.nibio.no>     (kept in git; only needed again when the format changes)
"""
import glob, hashlib, json, os, shutil, sys, urllib.parse
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(os.path.abspath(os.path.join(HERE, *[".."] * 8)), "bake"))
import bake_cover as bc   # noqa: E402

TILES = [(82, 3322), (86, 3324), (60, 3388), (6, 3244)]       # 2048 m tiles: two by Lillehammer, one in Romsdalen's hills, one west of Oslo


def main(bundle, mirror):
    out = os.path.join(HERE, "data")
    os.makedirs(os.path.join(out, "cover"), exist_ok=True)
    os.makedirs(os.path.join(HERE, "wms"), exist_ok=True)
    asked = {}
    for f in glob.glob(os.path.join(mirror, "*.json")):
        q = urllib.parse.parse_qs(urllib.parse.urlparse(json.load(open(f))["url"]).query)
        e, n = (float(v) for v in q["BBOX"][0].split(",")[:2])
        asked[(int(e // 2048), int(n // 2048), q["LAYERS"][0])] = f[:-5]
    cells, expected = sorted({f"{i // 4}_{j // 4}" for i, j in TILES}), {}
    for c in cells:
        shutil.copyfile(os.path.join(bundle, "cover", c + ".gtcv"), os.path.join(out, "cover", c + ".gtcv"))
        i, j = map(int, c.split("_"))
        tiles, tall = bc.decode_cell(open(os.path.join(out, "cover", c + ".gtcv"), "rb").read())
        for k, t in enumerate(tiles):
            s, cr, h = bc.decode_tile(t, tall)
            crown = np.where(cr > 0, np.round((cr - 0.5) / 10 * 255), 0)
            expected[f"{i * 4 + k % 4}_{j * 4 + k // 4}"] = [hashlib.sha1(p.astype(np.uint8).tobytes()).hexdigest() for p in (s, crown, bc.heights(s, h))]
    json.dump(expected, open(os.path.join(HERE, "expected.json"), "w"), indent=0)
    for i, j in TILES:
        for l in bc.LAYERS[:2]:
            shutil.copyfile(asked[(i, j, l)], os.path.join(HERE, "wms", f"{i}_{j}_{l}.png"))
    json.dump({"format": 2, "cell": bc.CELL, "built": "fixture", "sources": {}, "attribution": "test fixture", "covered": cells + ["-9_800"],
               "groups": {"cover": {"layers": ["cover"], "cells": cells, "complete": True}}}, open(os.path.join(out, "manifest.json"), "w"), indent=1)


if __name__ == "__main__":
    main(*sys.argv[1:3])
