#!/usr/bin/env python3
"""Where the mountain heath comes down to the shore in the north -> Assets/_Rally/Runtime/Geo/Resources/heathline.bytes, the 8 km grid Rally.World.HeathLine reads.

Owner 2026-12-26: "in the north the alpine flora goes down to sealevel, not so many flowers and lush grass". The climate zones alone do not say where: Artsdatabanken's grid has the
outer coast of Finnmark in the same north boreal zone as the wooded Tana valley. The wood does. So, from what the game already ships or was baked from:

  bare  = 1 - the share of wood (NIBIO SR16, 16 m) on the low ground (land under the latitude's tree line - 100 m) round a place, a Gaussian of SIGMA km: 3 % wood or less 1, 30 % 0
  cold  = the zone (bioclimate.bytes) of the same ground: north boreal and alpine 1, middle boreal 0.45, south boreal 0.2, boreonemoral 0 (a judgement:
          Lofoten and Andoya are greener than the coast of Finnmark)
  share = bare x cold x a gate that opens from 66 to 68 degrees north (the treeless heath of Jaeren, Smola and Hitra is grazed, not cold, and stays as it is)

The byte is min(1, 1.3 share) x 255: how far the plants' line is lowered from the latitude's tree line to 150 m under the sea.
Header: none; COLS x ROWS bytes, rows south -> north, node (0, 0) at (X0, Y0), EPSG:25833.
Only ground inside Norway counts (Assets/WebGLTemplates/Rally/norway-outline.json): the forest map ends at the border, and the woods of Finland and Sweden read as treeless ground.
Usage: python3 -I bake_heathline.py KM.npz BIOCLIMATE.bytes OUT.bytes ; KM.npz (mean height and share of wood per 1 km cell of the climate grid): --km FARDIR SR16DIR KM.npz
"""
import glob, os, sys
import numpy as np

W, H, CX0, CY0 = 1200, 1504, -80000, 6440000            # Bioclimate.cs
X0, Y0, NODE, COLS, ROWS = 296000, 7288000, 8000, 104, 83    # HeathLine.cs
SIGMA = 6.0                                             # km


def km(far, sr16, out):
    from PIL import Image
    sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "..", "bake"))
    import bake_terrain
    hs, hn, fs = np.zeros((H, W)), np.zeros((H, W)), np.zeros((H, W))
    for f in glob.glob(far + "/*.gtdm"):
        i, j = map(int, os.path.basename(f)[:-5].split("_"))
        if (j + 1) * 65536 < Y0 - 60000:
            continue
        d = bake_terrain.decode(open(f, "rb").read())
        h = d if isinstance(d, np.ndarray) else next(x for x in d if hasattr(x, "shape") and x.ndim == 2)
        n = h.shape[0]
        c = np.floor((i * 65536 + np.arange(n - 1) * 65536 / (n - 1) - CX0) / 1000).astype(int)
        r = np.floor((j * 65536 + np.arange(n - 1) * 65536 / (n - 1) - CY0) / 1000).astype(int)
        rr, cc = np.meshgrid(r, c, indexing="ij")
        a, ok = h[:-1, :-1], (rr >= 0) & (rr < H) & (cc >= 0) & (cc < W)
        land = ok & (a > 0.5)
        np.add.at(hs, (rr[land], cc[land]), a[land]); np.add.at(hn, (rr[land], cc[land]), 1)
    for f in glob.glob(sr16 + "/*_SRRTRESLAG.png"):
        I, J = map(int, os.path.basename(f).split("_")[:2])
        if (J + 1) * 32768 < Y0 - 60000:
            continue
        wood = np.asarray(Image.open(f).convert("RGBA"))[::-1, :, 3] > 0
        y, x = np.nonzero(wood)
        c = np.floor((I * 32768 + (x + 0.5) * 16 - CX0) / 1000).astype(int); r = np.floor((J * 32768 + (y + 0.5) * 16 - CY0) / 1000).astype(int)
        ok = (r >= 0) & (r < H) & (c >= 0) & (c < W)
        fs += np.bincount(r[ok] * W + c[ok], minlength=W * H).reshape(H, W) / 62.5 ** 2
    np.savez_compressed(out, height=np.where(hn > 0, hs / np.maximum(hn, 1), np.nan).astype(np.float32), land=(hn / max(hn.max(), 1)).astype(np.float32), wood=fs.astype(np.float32))


def ramp(x, a, b):
    t = np.clip((x - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


def inside():
    """The 1 km cells whose middle is in Norway."""
    import json
    from PIL import ImageDraw
    from pyproj import Transformer
    from PIL import Image
    t = Transformer.from_crs(4326, 25833, always_xy=True)
    im = Image.new("1", (W, H)); d = ImageDraw.Draw(im)
    f = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "WebGLTemplates", "Rally", "norway-outline.json")
    for ring in json.load(open(f)):
        e, n = t.transform([p[1] for p in ring], [p[0] for p in ring])
        d.polygon([((x - CX0) / 1000 - 0.5, (y - CY0) / 1000 - 0.5) for x, y in zip(e, n)], fill=1)
    return np.asarray(im)


def latitude(n):                                        # within 0.1 degrees to 25 E, up to 0.7 too high in the far east: the gate (66-68) and the "low ground" need no more
    return 65.0 + (n - 7211000) / 111400.0


def main():
    if sys.argv[1] == "--km":
        return km(*sys.argv[2:5])
    k = np.load(sys.argv[1]); zone = np.fromfile(sys.argv[2], np.uint8).reshape(H, W) & 15
    e = CX0 + (np.arange(W) + 0.5) * 1000; n = CY0 + (np.arange(H) + 0.5) * 1000
    line = np.clip(1100 - 75 * (latitude(n) - 61), 300, 1200)[:, None]
    low = np.where(inside() & (zone > 0) & np.isfinite(k["height"]) & (k["height"] < line - 100), np.maximum(k["land"], 0.02), 0)
    cold = np.array([0, 0, 0.2, 0.45, 1, 1, 1, 1] + [0] * 8)[zone]
    out = np.zeros((ROWS, COLS))
    for r in range(ROWS):
        y = Y0 + r * NODE
        wy = np.exp(-0.5 * ((n - y) / (SIGMA * 1000)) ** 2)
        for c in range(COLS):
            w = low * wy[:, None] * np.exp(-0.5 * ((e - X0 - c * NODE) / (SIGMA * 1000)) ** 2)[None]
            s = w.sum()
            if s < 1e-3:                                # open sea or high ground only
                out[r, c] = np.nan
                continue
            f = (w * np.minimum(k["wood"], 1)).sum() / s
            out[r, c] = (1 - ramp(f, 0.03, 0.30)) * (w * cold).sum() / s * ramp(latitude(y), 66, 68)
    for _ in range(40):                                 # nodes without low land take their neighbours' mean (small islands, the edge of the land)
        bad = np.isnan(out)
        if not bad.any():
            break
        p = np.pad(out, 1, constant_values=np.nan); near = np.stack([p[1:-1, :-2], p[1:-1, 2:], p[:-2, 1:-1], p[2:, 1:-1]])
        have = np.isfinite(near).sum(0); out = np.where(bad & (have > 0), np.nansum(near, 0) / np.maximum(have, 1), out)
    b = np.round(np.clip(np.nan_to_num(out) * 1.3, 0, 1) * 255).astype(np.uint8)
    b.tofile(sys.argv[3]); print("bytes", b.size, "share of nodes over 0:", round(float((b > 0).mean()), 3), "full:", round(float((b == 255).mean()), 3))


main()
