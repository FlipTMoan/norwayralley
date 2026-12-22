#!/usr/bin/env python3
"""
The bundle's forest (tasks/plan_20261222_heights_on_pages.md, step 2): NIBIO's forest map SR16 (Skogressurskart SR16 © NIBIO, NLOD), species and
crown cover, which the game otherwise asks NIBIO's WMS for, two pictures per 2 km tile.

  data/cover/<i>_<j>.gtcv   one 8192 m cell, only cells with forest (a covered cell without a file has none: manifest "complete"):
                            "GTCV", u16 version 1, u8 side 4, u8 flags (1: with tree heights), u16 length of each of the 16 tiles (row by row from the south-west), then the
                            tiles; a tile without forest has length 0.

  A tile (2048 m, the game's coarse tile) is 64 x 64 squares of 32 m, south row first, each as
    near a road (the 256 m blocks, 8 x 8 a tile, that come within NEAR_M of a road a car can use): the four 16 m pixels of the raster as they are,
      wooded or not and the species (spruce 1, pine 2, deciduous 3);
    elsewhere: one value for the square, wooded when 3 of its 4 pixels are (2: as the neighbours are), the commonest species;
    then, where it is wooded, one crown class 1-10 (the ten colours of the WMS, cover = (class - 0.5) / 10): the mean of its wooded pixels, or a class
      at most 1 beside it where that takes fewer bits (LAMBDA).
  Then, with flag 1, the height of the wood (the top height of the stand, SRRHOYDEO) at the 33 x 33 corners of the tile's 64 m squares, those of
    squares with wood in them only: class 1-10 (HEIGHT_DM metres), 0 where the map has none; the mean of the samples round the corner, so two tiles have the
    same on their shared edge. The game interpolates between the corners and varies each tree at random (owner, 2026-12-22: "smaller wiggles
    (tree-tops etc) can be created by random perturbations"). Without flag 1: the trees' own sizes.
  Bytes: gtad.py's range coder (adaptive bits). First the 64 flags of the blocks (contexts: the block west and south), then the squares. Contexts:
    wooded: which of six pixels to the west and south are; species (deciduous?, pine?): the pixels west, south and south-west; crown (4 bits, high
    first): the mean of the squares west, south (weight 2), south-west and south-east (1), and whether the wood is whole there; height (4 bits): the same mean of the corners, and whether west and south differ.
    The chances start from PRIORS, one byte (of 256: a 0) per context, counted over NORWAY_SAMPLE windows (--train), as if seen SEEN times.
  Reader: unity/Assets/_Rally/Runtime/Geo/Bundle/CoverCell.cs, with the same PRIORS.

Download: GetMap windows of 4 x 4 cells at the raster's 16 m (2048 x 2048, a PNG with a palette), one request at a time, --pause between them,
the heights at 64 m (512 x 512); back-off on errors, a full stop on 429 / 403 and at --max-mb. The answers are kept in raw/sr16/<I>_<J>_<layer>.png (I, J = cell // 4), so a second
run asks only for what is missing. Only windows with a land cell of the bundle (manifest group dem).

Usage:  python3 -I bake/bake_cover.py --plan --out <bundle copy>         requests, MB, hours; downloads nothing
        python3 -I bake/bake_cover.py --out <bundle copy>                fetches what is missing, bakes when all is there
        python3 -I bake/bake_cover.py --train --out <bundle copy>        prints new PRIORS (then also into CoverCell.cs, and bake again)
        python3 -I bake/bake_cover.py --self-test
Then bake_global.py --cover-only --out <bundle copy>.
"""
import argparse, base64, collections, glob, json, os, struct, sys, time, urllib.error, urllib.request
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from numba import njit
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_fine
from gtad import _get_bit, _put_bit, _shift

CELL, SIDE, PX = 8192, 4, 16      # m; cells per window side; m per pixel (the raster's own resolution)
W = SIDE * CELL // PX             # pixels per window side
LAYERS = ("SRRTRESLAG", "SRRKRONEDEK", "SRRHOYDEO")
SIZE = {"SRRTRESLAG": W, "SRRKRONEDEK": W, "SRRHOYDEO": W // 4}   # pixels per window side asked
WMS = ("https://wms.nibio.no/cgi-bin/sr16?SERVICE=WMS&VERSION=1.3.0&REQUEST=GetMap&LAYERS={layer}&STYLES=&CRS=EPSG%3A25833"
       "&BBOX={x0},{y0},{x1},{y1}&WIDTH={w}&HEIGHT={w}&FORMAT=image%2Fpng%3B%20mode%3D8bit&TRANSPARENT=TRUE")
UA = "map-bake/1.0"
NEAR_M = 100.0                    # m from a road within which the forest keeps its 16 m
NORWAY_SAMPLE = 8                 # --train: one window in this many
REQUEST_S = 1.6                   # seconds a request takes (measured 2026-12-22)


class Stop(Exception):
    pass


def png(path, w=W):
    """A kept answer as RGBA, south row first; raises when it is not a whole w x w picture."""
    from PIL import Image
    im = Image.open(path)
    if im.format != "PNG" or im.size != (w, w):
        raise ValueError(f"{im.format} {im.size}, expected a PNG of {w} x {w}")
    return np.asarray(im.convert("RGBA"))[::-1]


def raw_path(raw, I, J, layer):
    return os.path.join(raw, "sr16", f"{I}_{J}_{layer}.png")


def windows(cells):
    """The windows (I, J: 4 x 4 cells) that hold any of the cells."""
    return sorted({(i // SIDE, j // SIDE) for i, j in cells})


def fetch(I, J, layer, path, left):
    """One GetMap into path; the bytes on the wire. Raises Stop on a quota answer (429, 403), at the byte cap or after the last retry."""
    s = SIDE * CELL
    url = WMS.format(layer=layer, x0=I * s, y0=J * s, x1=(I + 1) * s, y1=(J + 1) * s, w=SIZE[layer])
    wire = 0
    for wait in (5, 20, 60, 180, None):
        if wire >= left:
            raise Stop("byte cap reached")
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA}), timeout=120) as r:
                body = r.read()
            wire += len(body)
            with open(path + ".tmp", "wb") as f:
                f.write(body)
            png(path + ".tmp", SIZE[layer])
            os.replace(path + ".tmp", path)
            return wire
        except urllib.error.HTTPError as e:
            if e.code in (403, 429):
                raise Stop(f"HTTP {e.code}")
            err = f"HTTP {e.code}"
        except (OSError, ValueError, SyntaxError) as e:
            err = f"{type(e).__name__}: {e}"
        print(f"  {I}_{J} {layer}: {err}" + (f", again in {wait} s" if wait else ""), flush=True)
        if wait is None:
            raise Stop("the service does not answer")
        time.sleep(wait)


def download(a, wins):
    todo = [(I, J, l) for l in LAYERS for I, J in wins if not os.path.exists(raw_path(a.raw, I, J, l))]
    kept = [os.path.getsize(f) for f in glob.glob(os.path.join(a.raw, "sr16", "*.png"))]
    size = {"SRRTRESLAG": 200e3, "SRRKRONEDEK": 400e3, "SRRHOYDEO": 30e3}   # bytes, from the first windows (2026-12-22)
    print(f"cover: {len(wins)} windows of {SIDE} x {SIDE} cells, {len(wins) * len(LAYERS)} requests, {len(kept)} kept ({sum(kept) / 1e6:.0f} MB); "
          f"to fetch {len(todo)}, ~{sum(size[l] for *_, l in todo) / 1e6:.0f} MB, ~{len(todo) * (REQUEST_S + a.pause) / 3600:.1f} h", flush=True)
    if a.plan or not todo:
        return not todo
    os.makedirs(os.path.join(a.raw, "sr16"), exist_ok=True)
    cap, wire, t0 = a.max_mb * 1e6 - sum(kept), 0, time.time()   # the cap counts what earlier runs fetched
    try:
        for n, (I, J, l) in enumerate(todo):
            if wire >= cap:
                raise Stop(f"byte cap: {(wire + sum(kept)) / 1e6:.1f} MB of {a.max_mb:g} MB")
            wire += fetch(I, J, l, raw_path(a.raw, I, J, l), cap - wire)
            if n % 20 == 0:
                print(f"{n + 1}/{len(todo)}, {wire / 1e6:.1f} MB, {time.time() - t0:.0f} s", flush=True)
            time.sleep(a.pause)
    except Stop as e:
        print(f"STOPPED: {e}. Run again for the rest.")
        return False
    print(f"fetched {wire / 1e6:.1f} MB in {time.time() - t0:.0f} s")
    return True


# ---- the coding -------------------------------------------------------------------------------------------------------------

TILE, CELL_TILES, BLOCKS = 128, 4, 8    # pixels per tile side, tiles per cell side, blocks (256 m) per tile side
QUADS = TILE // 2
M_FAR, M_NEAR, S_NEAR, S_FAR, CROWN, FLAG, HEIGHT = 0, 64, 320, 448, 576, 1216, 1220   # first context of each kind
CTX = HEIGHT + 640
CORNERS = TILE // 4 + 1            # of the 64 m squares, per tile side
HEIGHT_DM = np.array([10, 30, 50, 70, 90, 110, 130, 150, 165, 200])   # the ten colours: 0-2 m, 2-4 ... 14-16, 16-17, over 17 (taken as 20)
SEEN = 9                                # how settled the priors are taken to be (gtad.RATE's index)
PRIORS = np.frombuffer(base64.b64decode("""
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"""), np.uint8)       # --train; the same in CoverCell.cs
assert len(PRIORS) == CTX
LAMBDA = 1.0                            # bits a crown step off the truth costs in the baker's choice


@njit(cache=True)
def _cheap(p, base, v):
    """The bits crown class v (0-9) takes now."""
    bits, node = 0.0, 1
    for b in range(3, -1, -1):
        z, q = (v >> b) & 1, min(max(p[0, base + node], 256), 65280) / 65536
        bits -= np.log2(1 - q if z else q)
        node = node * 2 + z
    return bits


@njit(cache=True)
def _code(s, c, h, near, p, st, data, tally, decode):
    """One tile: species s (0-3) and crown c (1-10 where s > 0), TILE x TILE, south row first; h: height classes at
    the corners, 0 x 0 without; near: BLOCKS x BLOCKS. decode: from data into
    s and c; else s and c into data, and what the reader will see back into them. tally: how often each context gave 0 / 1."""
    def bit(i, b):
        if decode:
            b = _get_bit(st, data, p, i)
        else:
            _put_bit(st, data, p, i, b)
            tally[int(b), i] += 1
        return int(b)

    for r in range(BLOCKS):
        for k in range(BLOCKS):
            near[r, k] = bit(FLAG + (near[r, k - 1] if k else 0) + 2 * (near[r - 1, k] if r else 0), near[r, k])
    g = np.zeros((TILE + 5, TILE + 5), np.int64)        # species, pixel (y, x) at (y + 3, x + 3)
    q = np.zeros((QUADS + 1, QUADS + 2), np.int64)      # crown, quad (y, x) at (y + 1, x + 1)
    count = np.zeros(4, np.int64)
    for y in range(QUADS):
        for x in range(QUADS):
            fine = near[y // (QUADS // BLOCKS), x // (QUADS // BLOCKS)]
            n, total = 0, 0
            if not decode:
                count[:] = 0
                for a in range(4):
                    v = s[2 * y + (a >> 1), 2 * x + (a & 1)]
                    count[v] += 1
                    if v:
                        n += 1
                        total += c[2 * y + (a >> 1), 2 * x + (a & 1)]
            wooded = 0
            for a in range(4 if fine else 1):
                Y, X = 2 * y + 3 + (a >> 1), 2 * x + 3 + (a & 1)
                west, south, sw = g[Y, X - 1], g[Y - 1, X], g[Y - 1, X - 1]
                se = g[Y - 1, X + 2] if not fine else g[Y - 1, X + 1] if a < 3 else south
                far = 1 if fine else 2
                i = (west > 0) + 2 * (south > 0) + 4 * (sw > 0) + 8 * (se > 0) + 16 * (g[Y, X - 1 - far] > 0) + 32 * (g[Y - 1 - far, X] > 0)
                i += M_NEAR + 64 * a if fine else M_FAR
                v = 0
                if not decode:
                    if fine:
                        v = s[2 * y + (a >> 1), 2 * x + (a & 1)]
                    elif n > 2 or n == 2 and p[0, i] < 32768:   # half wooded: as the neighbours are
                        v = 1 + int(np.argmax(count[1:]))
                if bit(i, v > 0):
                    i = (S_NEAR if fine else S_FAR) + 2 * (west + 4 * south + 16 * sw)
                    v = 3 if bit(i, v == 3) else 2 if bit(i + 1, v == 2) else 1
                    wooded += 1
                else:
                    v = 0
                g[Y, X] = v
                if not fine:
                    g[Y, X + 1] = g[Y + 1, X] = g[Y + 1, X + 1] = v
            if not wooded:
                continue
            west, south, sw, se = q[y + 1, x], q[y, x + 1], q[y, x], q[y, x + 2]
            weight = 2 * (west > 0) + 2 * (south > 0) + (sw > 0) + (se > 0)
            mean = (2 * (2 * west + 2 * south + sw + se) + weight // 2) // weight - 1 if weight else 0     # 0, or 1-19
            base = CROWN + 16 * (2 * mean + (wooded < 4 if fine else weight < 6))
            v = 0
            if not decode:
                want, best = total / n, 1e9
                for t in range(max(1, int(want + 0.5) - 1), min(10, int(want + 0.5) + 1) + 1):
                    cost = _cheap(p, base, t - 1) + LAMBDA * (t - want) ** 2
                    if cost < best:
                        best, v = cost, t - 1
            node = 1
            for b in range(3, -1, -1):
                node = node * 2 + bit(base + node, (v >> b) & 1)
            q[y + 1, x + 1] = min(node - 16, 9) + 1
    for y in range(TILE):
        for x in range(TILE):
            s[y, x] = g[y + 3, x + 3]
            c[y, x] = q[y // 2 + 1, x // 2 + 1] if s[y, x] else 0
    if h.size == 0:
        return
    z = np.zeros((CORNERS + 1, CORNERS + 2), np.int64)
    for y in range(CORNERS):
        for x in range(CORNERS):
            if not s[max(4 * y - 4, 0):4 * y + 4, max(4 * x - 4, 0):4 * x + 4].any():
                h[y, x] = 0
                continue
            west, south, sw, se = z[y + 1, x], z[y, x + 1], z[y, x], z[y, x + 2]
            weight = 2 * (west > 0) + 2 * (south > 0) + (sw > 0) + (se > 0)
            mean = (2 * (2 * west + 2 * south + sw + se) + weight // 2) // weight - 1 if weight else 0
            base = HEIGHT + 16 * (2 * mean + (abs(west - south) > 1))
            node = 1
            for b in range(3, -1, -1):
                node = node * 2 + bit(base + node, (h[y, x] >> b) & 1)
            z[y + 1, x + 1] = h[y, x] = min(node - 16, 10)


def start(priors):
    """The chances of a 0 the coder starts a tile with, from their bytes."""
    p = np.empty((2, CTX), np.int64)
    p[0], p[1] = priors.astype(np.int64) * 256 + 128, SEEN
    return p


def encode_tile(s, c, h, near, priors=None, tally=None):
    """Species, crown and corner heights (int64 arrays, changed to what the reader will see; h 0 x 0 without) -> bytes; b"" for a tile without forest."""
    if not s.any():
        return b""
    b = TILE // BLOCKS
    near = (near & s.reshape(BLOCKS, b, BLOCKS, b).any((1, 3))).astype(np.int64)
    out = np.zeros(TILE * TILE + 64, np.uint8)
    st = np.array([0, 0xFFFFFFFF, 0, 1, -1], np.int64)
    _code(s, c, h, near, start(PRIORS if priors is None else priors), st, out, np.zeros((2, CTX), np.int64) if tally is None else tally, False)
    for _ in range(5):
        _shift(st, out)
    return out[:st[4]].tobytes().rstrip(b"\0")


def decode_tile(data, tall):
    """(species 0-3, crown class 0-10), TILE x TILE, south row first, and the corners' height classes (tall: the cell has them)."""
    s, c, h = np.zeros((TILE, TILE), np.int64), np.zeros((TILE, TILE), np.int64), np.zeros((CORNERS * tall, CORNERS * tall), np.int64)
    if data:
        d = np.frombuffer(data, np.uint8).copy()
        st = np.array([int.from_bytes(data[:4].ljust(4, b"\0"), "big"), 0xFFFFFFFF, 4], np.int64)
        _code(s, c, h, np.zeros((BLOCKS, BLOCKS), np.int64), start(PRIORS), st, d, np.zeros((2, 1), np.int64), True)
    return s, c, h


def heights(s, h):
    """The height of the wood in each pixel as the game makes it, 0.25 m steps; 0 where there is no wood or no height."""
    m = np.concatenate([[0], HEIGHT_DM * 4 // 10])[h]
    y, x = np.mgrid[0:TILE, 0:TILE]
    fy, fx, total, weight = 2 * (y & 3) + 1, 2 * (x & 3) + 1, 0, 0
    for a in (0, 1):
        for b in (0, 1):
            v = m[(y >> 2) + a, (x >> 2) + b]
            k = (fy if a else 8 - fy) * (fx if b else 8 - fx) * (v > 0)
            total, weight = total + k * v, weight + k
    return np.where((s > 0) & (weight > 0), (2 * total + weight) // (2 * np.maximum(weight, 1)), 0)


def encode_cell(tiles, tall):
    """The 16 tiles' bytes, row by row from the south-west -> a .gtcv file."""
    return b"GTCV" + struct.pack("<HBB16H", 1, CELL_TILES, tall, *map(len, tiles)) + b"".join(tiles)


def decode_cell(data):
    """(the 16 tiles' bytes, has heights)"""
    version, side, flags, *sizes = struct.unpack_from("<HBB16H", data, 4)
    if data[:4] != b"GTCV" or version != 1 or side != CELL_TILES or flags > 1 or len(data) != 40 + sum(sizes):
        raise ValueError("not a GTCV 1 file")
    at = np.cumsum([40] + sizes)
    return [data[a:b] for a, b in zip(at, at[1:])], bool(flags)


# ---- the colours ------------------------------------------------------------------------------------------------------------

SPECIES = np.array([(0x52, 0xb0, 0x38), (0xcd, 0xaa, 0x65), (0xff, 0xdc, 0x82)])      # Sr16Colours.cs, its rules too
RAMP = np.array([(0xf7, 0xfc, 0xf5), (0xe5, 0xf5, 0xe0), (0xc7, 0xe9, 0xc0), (0xa1, 0xd9, 0x9b), (0x74, 0xc4, 0x76),
                 (0x41, 0xab, 0x5d), (0x23, 0x8b, 0x45), (0x00, 0x6d, 0x2c), (0x00, 0x44, 0x1b), (0x00, 0x28, 0x0f)])


def classify(rgba, swatches, limit):
    """0, or 1 + the nearest swatch, when it is nearer than the limit."""
    rgba = rgba.astype(np.int64)
    key = rgba[..., 0] << 24 | rgba[..., 1] << 16 | rgba[..., 2] << 8 | rgba[..., 3]
    keys, back = np.unique(key, return_inverse=True)      # flat colours: a handful
    c = np.stack([keys >> 24, keys >> 16 & 255, keys >> 8 & 255], -1)
    d = np.abs(c[:, None] - swatches[None]).sum(-1)
    return np.where((keys & 255 < 64) | (d.min(1) > limit), 0, 1 + d.argmin(1))[back].reshape(key.shape)


def forest(species, crown):
    """(species 0-3, crown class 1-10 where there is a species) of the two pictures' colours."""
    s = classify(species, SPECIES, 89)
    return s, np.where(s > 0, np.maximum(classify(crown, RAMP, 120), 1), 0)


# ---- the bake ---------------------------------------------------------------------------------------------------------------

def near_road(roads, i, j):
    """The 256 m blocks of a cell within NEAR_M of a drivable road, 32 x 32, south row first."""
    from scipy.ndimage import distance_transform_edt
    pad = int(NEAR_M // PX) + 2
    n = CELL // PX + 2 * pad
    free = np.ones((n, n), bool)
    origin = (i * CELL - pad * PX, j * CELL - pad * PX)
    for di in (-1, 0, 1):
        for dj in (-1, 0, 1):
            for _, line in roads.cell(i + di, j + dj, keep=60).values():
                p = (line - origin) / PX
                if p.max(0).min() < 0 or p.min(0).max() >= n:
                    continue
                for a, b in zip(p, p[1:]):
                    q = np.floor(a + (b - a) * np.linspace(0, 1, int(np.abs(b - a).max() * 1.5) + 2)[:, None]).astype(int)
                    q = q[((q >= 0) & (q < n)).all(1)]
                    free[q[:, 1], q[:, 0]] = False
    if free.all():
        return np.zeros((32, 32), bool)
    d = distance_transform_edt(free)[pad:-pad, pad:-pad] * PX
    return (d <= NEAR_M).reshape(32, 16, 32, 16).any((1, 3))


def corner_heights(raw, I, J):
    """The height classes at the corners of a window's 64 m squares, (W / 4 + 1) squared: the mean of the 2 x 2 samples round the corner, or of the
    4 x 4 where those have no wood, across the windows' borders."""
    n, pad = W // 4, 2
    a = np.zeros((n + 2 * pad, n + 2 * pad))
    for dj in (-1, 0, 1):
        for di in (-1, 0, 1):
            path = raw_path(raw, I + di, J + dj, "SRRHOYDEO")
            if not os.path.exists(path):   # no land there
                continue
            m = np.concatenate([[0], HEIGHT_DM])[classify(png(path, n), RAMP, 120)]
            y, x = pad + dj * n, pad + di * n
            y0, y1, x0, x1 = max(y, 0), min(y + n, n + 2 * pad), max(x, 0), min(x + n, n + 2 * pad)
            a[y0:y1, x0:x1] = m[y0 - y:y1 - y, x0 - x:x1 - x]
    mean = np.zeros((n + 1, n + 1))
    for r in (2, 1):
        w = np.lib.stride_tricks.sliding_window_view(a, (2 * r, 2 * r))[pad - r:pad - r + n + 1, pad - r:pad - r + n + 1]
        k = (w > 0).sum((2, 3))
        mean = np.where(k > 0, w.sum((2, 3)) / np.maximum(k, 1), mean)
    return np.where(mean > 0, 1 + np.abs(mean[..., None] - HEIGHT_DM).argmin(-1), 0).astype(np.int64)


def tiles_of(raw, roads, I, J, cells):
    """The tiles of a window's cells: (i, j, tile 0-15, species, crown, corner heights, near)."""
    s, c = forest(*(png(raw_path(raw, I, J, l)) for l in LAYERS[:2]))
    n = CELL // PX
    corners = corner_heights(raw, I, J)
    for i, j in cells:
        y, x = (j - J * SIDE) * n, (i - I * SIDE) * n
        cs, cc = s[y:y + n, x:x + n], c[y:y + n, x:x + n]
        if not cs.any():
            continue
        near = near_road(roads, i, j)
        for k in range(CELL_TILES ** 2):
            r, q = k // CELL_TILES, k % CELL_TILES
            at = np.s_[r * TILE:(r + 1) * TILE, q * TILE:(q + 1) * TILE]
            y0, x0 = (y + r * TILE) // 4, (x + q * TILE) // 4
            yield i, j, k, cs[at].copy(), cc[at].copy(), corners[y0:y0 + CORNERS, x0:x0 + CORNERS].copy(), near[r * BLOCKS:(r + 1) * BLOCKS, q * BLOCKS:(q + 1) * BLOCKS]


def bake_window(job):
    """Writes a window's cells; what it did, for the report."""
    raw, data, out, (I, J), cells = job
    cell, sums = collections.defaultdict(lambda: [b""] * CELL_TILES ** 2), np.zeros(6)
    for i, j, k, s, c, h, near in tiles_of(raw, bake_fine.Roads(data), I, J, cells):
        s0, c0, h0 = s.copy(), c.copy(), h.copy()
        packed = encode_tile(s, c, h, near)
        s1, c1, h1 = decode_tile(packed, True)
        assert np.array_equal(s, s1) and np.array_equal(c, c1) and np.array_equal(h1, np.where(h1 > 0, h0, 0)), (i, j, k)
        fine = np.kron(near, np.ones((16, 16), bool))
        assert np.array_equal(s1[fine], s0[fine]), "near a road the pixels are the map's own"
        cell[(i, j)][k] = packed
        sums += [(s0 > 0).sum(), (s1 > 0).sum(), c0.sum(), c1.sum(), (s0 == s1).sum(), s0.size]
    size = 0
    for (i, j), tiles in cell.items():
        if any(tiles):
            path = os.path.join(out, f"{i}_{j}.gtcv")
            with open(path + ".tmp", "wb") as f:
                size += f.write(encode_cell(tiles, True))
            os.replace(path + ".tmp", path)
    return size, sum(any(t) for t in cell.values()), sums


def train_window(job):
    raw, data, (I, J), cells, priors = job
    tally, size = np.zeros((2, CTX), np.int64), 0
    for *_, s, c, h, near in tiles_of(raw, bake_fine.Roads(data), I, J, cells):
        size += len(encode_tile(s, c, h, near, priors, tally))
    return tally, size


def train(a, jobs):
    """The chance of a 0 per context, counted over every NORWAY_SAMPLE-th window, a few rounds (the baker's choices follow the chances)."""
    jobs = jobs[NORWAY_SAMPLE // 2::NORWAY_SAMPLE]
    priors = np.full(CTX, 128, np.uint8)
    with ProcessPoolExecutor() as ex:
        for _ in range(4):
            got = list(ex.map(train_window, [(a.raw, a.out, w, cells, priors) for w, cells in jobs]))
            t = sum(g[0] for g in got)
            priors = np.clip((t[0] + 0.4) / (t.sum(0) + 0.8) * 256, 1, 254).astype(np.uint8)
            print(f"  {len(jobs)} windows: {sum(g[1] for g in got) / 1e6:.2f} MB", flush=True)
    text = base64.b64encode(priors.tobytes()).decode()
    print("\n".join(text[k:k + 128] for k in range(0, len(text), 128)))


def bake(a, jobs):
    out = os.path.join(a.out, "cover")
    os.makedirs(out, exist_ok=True)
    for f in glob.glob(os.path.join(out, "*")):
        os.remove(f)
    size, n, sums = 0, 0, np.zeros(6)
    with ProcessPoolExecutor() as ex:
        for k, (b, m, s) in enumerate(ex.map(bake_window, [(a.raw, a.out, out, w, cells) for w, cells in jobs])):
            size, n, sums = size + b, n + m, sums + s
            if k % 50 == 0:
                print(f"  {k + 1}/{len(jobs)} windows, {size / 1e6:.1f} MB", flush=True)
    open(os.path.join(out, "DONE"), "w").write(time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))
    print(f"cover: {n} cells with forest, {size / 1e6:.1f} MB; against the 16 m map: wooded area {sums[1] / sums[0]:.3f}, crown cover {sums[3] / sums[2]:.3f}, "
          f"{sums[4] / sums[5]:.1%} of the pixels the same species or none")


def self_test():
    rng = np.random.default_rng(1)
    y, x = np.mgrid[0:TILE, 0:TILE]
    s = np.where(np.sin(x / 9.0) + np.cos(y / 14.0) + rng.normal(0, 0.3, x.shape) > 0.2, 1 + (x // 40 + (rng.random(x.shape) < 0.1)) % 3, 0).astype(np.int64)
    c = np.where(s > 0, np.clip(np.round(6 + 3 * np.sin(y / 20.0) + rng.normal(0, 1, x.shape)), 1, 10), 0).astype(np.int64)
    near = np.zeros((BLOCKS, BLOCKS), bool)
    near[2:5] = True
    corner = 1 + (np.add.outer(np.arange(CORNERS), np.arange(CORNERS)) // 8) % 10
    for tall in (False, True):
        s1, c1, h1 = s.copy(), c.copy(), corner.copy() if tall else np.zeros((0, 0), np.int64)
        data = encode_tile(s1, c1, h1, near)
        s2, c2, h2 = decode_tile(data, tall)
        assert np.array_equal(s1, s2) and np.array_equal(c1, c2) and np.array_equal(s1[32:80], s[32:80]) and not np.array_equal(s1, s)
        assert np.array_equal(h1, h2) and (not tall or np.array_equal(h2[h2 > 0], corner[h2 > 0]) and (h2 > 0).any())
        tiles = [data if k in (0, 5, 15) else b"" for k in range(16)]
        assert decode_cell(encode_cell(tiles, tall)) == (tiles, tall)
    flat = heights(s2, np.where(h2 > 0, 5, 0))
    assert set(np.unique(flat)) == {0, 36} and np.array_equal(flat > 0, s2 > 0)
    assert encode_tile(s * 0, c * 0, corner.copy(), near) == b"" and not decode_tile(b"", True)[0].any()
    pic = np.zeros((1, 4, 4), np.uint8)
    pic[0, :3] = [(0x52, 0xb0, 0x38, 255), (0xcd, 0xaa, 0x65, 255), (0xff, 0xdc, 0x82, 255)]
    green = np.array([[(0, 0x28, 0x0f, 255), (0xe5, 0xf5, 0xe0, 255), (0, 0, 0, 0), (0, 0x28, 0x0f, 255)]], np.uint8)
    sp, cr = forest(pic, green)
    assert sp.tolist() == [[1, 2, 3, 0]] and cr.tolist() == [[10, 2, 1, 0]]
    assert windows([(-1, 3), (0, 4), (3, 7)]) == [(-1, 0), (0, 1)]
    print(f"bake_cover ok ({len(data)} bytes)")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"), help="the bundle: its land cells and roads are read, cover/ is written")
    ap.add_argument("--plan", action="store_true", help="print sizes only")
    ap.add_argument("--fetch-only", action="store_true")
    ap.add_argument("--train", action="store_true")
    ap.add_argument("--max-mb", type=float, default=350, help="most MB to download, earlier runs counted (the owner's yes, 2026-12-22: ~0.3 GB)")
    ap.add_argument("--pause", type=float, default=0.7)
    a = ap.parse_args()
    m = json.load(open(os.path.join(a.out, "manifest.json"), encoding="utf-8"))
    land = [tuple(map(int, c.split("_"))) for c in m["groups"]["dem"]["cells"]]
    wins = windows(land)
    jobs = [(w, [c for c in land if (c[0] // SIDE, c[1] // SIDE) == w]) for w in wins]
    if a.train:
        train(a, jobs)
    elif download(a, wins) and not (a.plan or a.fetch_only):
        bake(a, jobs)


if __name__ == "__main__":
    self_test() if "--self-test" in sys.argv else main()
