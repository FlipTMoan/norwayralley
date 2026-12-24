#!/usr/bin/env python3
"""
False ground in Kartverket's height models, repaired in a bundle (2026-12-24, after bake_terrain.py and bake_fine.py; run again after either: what is
right already stays as it is, byte for byte; the tiles of fine/ it repairs are made anew from Kartverket's answers, so give it fine/ as it was baked). Two kinds, each found by comparing independent sources:

  1. Hills in water. DTM 10 2021 has a 250 m high hill standing in a lake (60.0325 N 6.5607 E, 87 m), the 1 m model slopes of 60 m drawn over the lake
     Losna (61.3760 N 10.2712 E) and over Hallingdalselva (60.5351 N 9.1557 E). A sample inside a water area of the map (OSM), at least INSET_M from its
     shore and more than HILL_M over the water's own level (rivers: that of the water within RIVER_M), is false; it and all the ground of the same water
     area that hangs together with it are put down to that level, in dem/ and in fine/. The judge is the other model where it covers the place and has the
     water there. Else DTM 10's own shape (drawn()): these hills are triangles drawn over gaps between two surveys, with walls between two pixels and straight
     faces, rising out of flat water. An island the map lacks, a glacier older than its lake or a water area drawn over land has none of that and stays.
     The sea was looked at too (15 000 hills, 2026-12-24): all islands, so it is left alone.
  2. Old ground in dem/. Where the 1 m model (fine/) and DTM 10 differ by more than PATCH_M over 3 x 3 samples (60 m) or more, outside water, the ground has
     changed (gravel pits, quarries, road works) or DTM 10 is wrong; the 1 m model is the newer and finer one: dem/ takes its average (as
     bake_terrain.py averages), fading out over FADE samples round the patch and beyond the last fine tile.

Everything follows from the world position and the ground within MARGIN samples, so neighbouring cells and tiles keep the same shared edges. After it:
bake_terrain.py --far (writes only what changed when --keep), bake_global.py --fine-only or --dem-only, verify_bundle.py.

Water areas, once (1 min, 830 MB):
  ogr2ogr -f GPKG water.gpkg ~/rally-bake/work/osm/norway.gpkg -t_srs EPSG:25833 -nln water -nlt PROMOTE_TO_MULTI -sql "SELECT osm_id, osm_way_id, natural,
    water, landuse, name, other_tags, geom FROM multipolygons WHERE natural='water' OR landuse='reservoir' OR other_tags LIKE '%\\"waterway\\"=>\\"riverbank\\"%'"

Usage:  python3 -I bake/repair_ground.py --water water.gpkg --out <bundle copy> [--plan] [--cells 3_816,30_831] [--jobs 2]
        python3 -I bake/repair_ground.py --self-test
"""
import argparse, collections, gzip, math, os, sqlite3, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bake_fine as bf, bake_terrain as bt

CELL, N, Q = bt.CELL, bt.N, bt.SPACING
INSET_M, HILL_M, RIVER_M, PATCH_M, FADE = 30.0, 8.0, 300.0, 6.0, 5
MARGIN = 40          # samples read round a cell
REACH = 4000.0       # metres round a hill's top that are looked at (the longest slab: 3 km, in the lake Bandak); in the 1 m model FINE_REACH
FINE_REACH = 2000.0
SKIRT_M = 60.0
OVER = 1.5           # metres over the water that still count as water (dem/ has 1 m steps)
FLOWING = ("river", "stream", "canal", "rapids", "ditch", "riverbank")


def polygon(blob):
    """The geometry of a GeoPackage blob."""
    import shapely
    return shapely.from_wkb(blob[8 + {0: 0, 1: 32, 2: 48, 3: 48, 4: 64}[blob[3] >> 1 & 7]:])


class Water:
    """The map's lakes and rivers (water.gpkg)."""
    def __init__(self, path):
        self.db = sqlite3.connect(f"file:{path}?mode=ro", uri=True)

    def _near(self, columns, x0, y0, x1, y1):
        return self.db.execute(f"SELECT {columns} FROM water w JOIN rtree_water_geom r ON w.fid = r.id WHERE r.minx < ? AND r.maxx > ? AND r.miny < ? AND r.maxy > ? "
                               "ORDER BY w.fid", (x1, x0, y1, y0))

    def flowing(self, x0, y0, x1, y1):
        """The ids of the flowing waters that touch the box."""
        return {fid for fid, water, tags in self._near("w.fid, w.water, w.other_tags", x0, y0, x1, y1) if water in FLOWING or "riverbank" in (tags or "")}

    def ids(self, x0, y0, step, h, w, only=None):
        """The water area's id on h x w points, `step` apart from (x0, y0), row 0 south; 0: land (and sea). only: of this area."""
        import rasterio.features, rasterio.transform, shapely
        box, at = (x0, y0, x0 + step * w, y0 + step * h), rasterio.transform.Affine(step, 0, x0 - step / 2, 0, step, y0 - step / 2)
        rows = self._near("w.fid, w.geom", *box) if only is None else self.db.execute("SELECT fid, geom FROM water WHERE fid = ?", (only,))
        areas = [(g if shapely.is_valid(g) else shapely.make_valid(g), fid) for fid, b in rows for g in [polygon(b)]]
        return rasterio.features.rasterize(areas, (h, w), dtype="int32", transform=at) if areas else np.zeros((h, w), np.int32)


class Ground:
    """dem/ and fine/ of a bundle, read when asked for."""
    def __init__(self, out, keep=80):
        self.out, self.keep = out, keep
        self.cells, self.blocks, self.tiles = collections.OrderedDict(), collections.OrderedDict(), collections.OrderedDict()

    def _kept(self, d, k, make, most):
        if k not in d:
            d[k] = make()
            if len(d) > most:
                d.popitem(last=False)
        d.move_to_end(k)
        return d[k]

    def cell(self, i, j):
        f = os.path.join(self.out, "dem", f"{i}_{j}.gtdm")
        return self._kept(self.cells, (i, j), lambda: bt.decode(open(f, "rb").read()) if os.path.exists(f) else np.zeros((N, N), np.float32), self.keep)

    def tile(self, i, j):
        """The 1 m model's tile in metres, 129 x 129 samples 2 m apart, or None."""
        def block():
            f = os.path.join(self.out, "fine", f"{i // bf.SIDE}_{j // bf.SIDE}.gtfn")
            return bf.decode_block(open(f, "rb").read()) if os.path.exists(f) else {}
        def tile():
            data = self._kept(self.blocks, (i // bf.SIDE, j // bf.SIDE), block, 200).get((j % bf.SIDE, i % bf.SIDE))
            return None if data is None else (bf.decode_tile(data) / 1000).astype(np.float32)
        return self._kept(self.tiles, (i, j), tile, 1500)

    def coarse(self, I0, J0, w, h):
        """dem/ at the nodes I0 .. I0 + w - 1, J0 .. (node I is at E = I Q), row 0 south."""
        out = np.zeros((h, w), np.float32)
        for ci in range(I0 // (N - 1), (I0 + w - 1) // (N - 1) + 1):
            for cj in range(J0 // (N - 1), (J0 + h - 1) // (N - 1) + 1):
                a, b = max(I0, ci * (N - 1)), min(I0 + w - 1, ci * (N - 1) + N - 1)
                c, d = max(J0, cj * (N - 1)), min(J0 + h - 1, cj * (N - 1) + N - 1)
                s = np.s_[c - J0:d - J0 + 1, a - I0:b - I0 + 1]   # (the higher on a shared edge: a cell without a file is 0)
                out[s] = np.maximum(out[s], self.cell(ci, cj)[c - cj * (N - 1):d - cj * (N - 1) + 1, a - ci * (N - 1):b - ci * (N - 1) + 1])
        return out

    def fine2m(self, x0, y0, w, h):
        """The 1 m model on w x h points 2 m apart from (x0, y0) (even metres); NaN where fine/ has no tile."""
        out = np.full((h, w), np.nan, np.float32)
        T = bf.TILE
        for i in range(math.floor(x0 / T), math.floor((x0 + 2 * (w - 1)) / T) + 1):
            for j in range(math.floor(y0 / T), math.floor((y0 + 2 * (h - 1)) / T) + 1):
                t = self.tile(i, j)
                if t is None:
                    continue
                c0, r0 = (i * T - x0) // 2, (j * T - y0) // 2
                a, b, c, d = max(c0, 0), min(c0 + 129, w), max(r0, 0), min(r0 + 129, h)
                out[c:d, a:b] = t[c - r0:d - r0, a - c0:b - c0]
        return out

    def averaged(self, I0, J0, w, h):
        """The 1 m model averaged over 20 m round the nodes, as bake_terrain.py averages DTM 10; NaN where part of that is not in fine/."""
        x0, y0 = 2 * math.floor(I0 * Q / 2) - 12, 2 * math.floor(J0 * Q / 2) - 12
        m = self.fine2m(x0, y0, int(w * Q / 2) + 16, int(h * Q / 2) + 16)
        if np.isnan(m).all():
            return np.full((h, w), np.nan, np.float32)
        s = np.pad(np.where(np.isnan(m), 0, m).astype(np.float64).cumsum(0).cumsum(1), ((1, 0), (1, 0)))
        n = np.pad((~np.isnan(m)).astype(np.int64).cumsum(0).cumsum(1), ((1, 0), (1, 0)))
        c, r = (np.floor(((k0 + np.arange(k)) * Q - o) / 2 + 0.5).astype(int) for k0, k, o in ((I0, w, x0), (J0, h, y0)))
        box = lambda a: a[np.ix_(r + 6, c + 6)] - a[np.ix_(r - 5, c + 6)] - a[np.ix_(r + 6, c - 5)] + a[np.ix_(r - 5, c - 5)]
        k = box(n)
        return np.where(k == 121, box(s) / np.maximum(k, 1), np.nan).astype(np.float32)


# ---- 1. hills in water --------------------------------------------------------------------------------------------------

def hills(ground, water, ci, cj):
    """The hills in water whose top is in the cell: [(model, id, flowing, E, N of the top, the water's level, height over it, samples, who judges)]."""
    from scipy import ndimage as nd
    I0, J0, n = ci * (N - 1) - MARGIN, cj * (N - 1) - MARGIN, N + 2 * MARGIN
    wet = water.ids(I0 * Q, J0 * Q, Q, n, n)
    if not wet.any():
        return []
    ids, lab = np.unique(np.concatenate([[0], wet.ravel()]), return_inverse=True)   # (0, land, first)
    lab = lab[1:]
    lab = lab.reshape(n, n)
    deep = nd.distance_transform_edt(wet > 0) * Q - Q / 2 >= INSET_M
    flowing, out = water.flowing(I0 * Q, J0 * Q, (I0 + n) * Q, (J0 + n) * Q), []
    if not deep.any():
        return []
    g, f = ground.coarse(I0, J0, n, n), ground.averaged(I0, J0, n, n)
    for k, box in enumerate(nd.find_objects(lab), 1):
        if box is None or ids[k] == 0 or not deep[box].any():
            continue
        box = tuple(slice(max(0, b.start - 2), b.stop + 2) for b in box)
        M = lab[box] == k
        G, F, D = g[box], f[box], deep[box] & M
        if ids[k] in flowing:
            low, r = np.percentile(G[M], 10), int(RIVER_M / Q)
            level = np.full(G.shape, np.float32(1e9))
            for y, x in np.argwhere(D & ((G > low + HILL_M) | (np.nan_to_num(F) > low + HILL_M))):
                s = np.s_[max(0, y - r):y + r + 1, max(0, x - r):x + r + 1]
                level[y, x] = np.percentile(G[s][M[s]], 40)
        else:
            shore = nd.binary_dilation(M) & ~nd.binary_erosion(M)
            level = np.full(G.shape, np.float32(max(np.median(G[M]), np.median(G[shore]))))   # (a reservoir drawn down: its shore)
        for model, h, other in (("dem", G, F), ("fine", F, G)):
            bad = D & (np.nan_to_num(h) > level + HILL_M)
            if not bad.any():
                continue
            parts, m = nd.label(bad, np.ones((3, 3)))
            for q in range(1, m + 1):
                b = parts == q
                over = np.where(b, h - level, -1e9)
                y, x = np.unravel_index(over.argmax(), over.shape)
                I, J = I0 + box[1].start + x, J0 + box[0].start + y
                if (I // (N - 1), J // (N - 1)) != (ci, cj):
                    continue
                o = (other - level)[b]
                known = ~np.isnan(o)
                seen = "both models" if known.any() and (o[known] > HILL_M / 2).mean() > 0.3 else "the other model" if known.any() else "one model"
                out.append((model, int(ids[k]), bool(ids[k] in flowing), I * Q, J * Q, float(level[y, x]), float(over.max()), int(b.sum()), seen))
    return out


class Dtm10:
    """DTM 10's own pixels, read a cell and 1 km round it at a time (the sheets are read out of their zips)."""
    def __init__(self, path):
        import rasterio
        self.f, self.at, self.px = rasterio.open(path), None, None

    def window(self, e, n, d):
        """(pixels, E and N of the first one's middle) of the (2 d + 1)² pixels round a point, row 0 south."""
        from rasterio.windows import Window
        t, c = self.f.transform, (int(e // CELL), int(n // CELL))
        x, y = int((e - t.c) / t.a) - d, int((n - t.f) / t.e) - d
        if self.at is None or self.at[0] != c:
            x0, y0 = int((c[0] * CELL - 1000 - t.c) / t.a), int(((c[1] + 1) * CELL + 1000 - t.f) / t.e)
            self.px = self.f.read(1, window=Window(x0, y0, 1021, 1021), boundless=True, fill_value=-32767)
            self.at = (c, x0, y0)
        r, k = y - self.at[2], x - self.at[1]
        return self.px[r:r + 2 * d + 1, k:k + 2 * d + 1][::-1].astype(np.float64).clip(0), t.c + (x + 0.5) * t.a, t.f + (y + 2 * d + 0.5) * t.e


def drawn(dtm, water, hill):
    """(share of the hill's rim that is at the water's level, share of its 10 m pixels on straight lines, its highest wall between two pixels as a share
    of its height) in DTM 10 itself: ground that was drawn over a gap between two surveys has straight faces and walls, an island has neither."""
    from scipy import ndimage as nd
    _, fid, _, e, n, level, high, *_ = hill
    d = 70
    z, x0, y0 = dtm.window(e, n, d)
    inside = water.ids(x0, y0, 10, 2 * d + 1, 2 * d + 1, fid) > 0
    parts, _ = nd.label(inside & (z > level + 3), np.ones((3, 3)))
    b = np.isin(parts, [k for k in np.unique(parts[d - 2:d + 3, d - 2:d + 3]) if k])
    if not b.any():
        return 0.0, 0.0, 0.0
    rim = nd.binary_dilation(b, iterations=2) & ~b
    bend = np.full(z.shape, 9.0)
    bend[1:-1, 1:-1] = np.maximum(np.abs(z[2:, 1:-1] + z[:-2, 1:-1] - 2 * z[1:-1, 1:-1]), np.abs(z[1:-1, 2:] + z[1:-1, :-2] - 2 * z[1:-1, 1:-1]))
    core = nd.binary_erosion(b)
    core = core if core.sum() >= 5 else b
    near = b | rim & inside & (z < level + 3)   # (not the wall of a real shore)
    wall = max(np.abs(np.diff(z, axis=k))[np.logical_and(*(np.take(near, range(i, near.shape[k] - 1 + i), k) for i in (0, 1)))].max(initial=0) for k in (0, 1))
    return float(((z[rim] < level + 3) & inside[rim]).mean()), float((bend[core] < 0.03).mean()), float(wall / max(high, 1))


def false(dtm, water, hill):
    if hill[8] == "the other model":   # which has the water there
        return True
    rim, straight, wall = drawn(dtm, water, hill)
    return rim >= 0.5 and (wall >= 1 or straight >= 0.3) or rim >= 0.75 and wall >= 0.8 and hill[6] >= 15


def hilly(h, level, size, even):
    """Where the ground is over the water, but not where it is water at another level: even and lower than a hill (a river goes on uphill, a reservoir
    was surveyed on two days)."""
    from scipy import ndimage as nd
    z = np.nan_to_num(h, nan=-1e4)
    flat = nd.maximum_filter(z, size) - nd.minimum_filter(z, size) <= even
    return (h > level + HILL_M) | (h > level + OVER) & ~flat


def level_dem(ground, water, hill):
    """The nodes a false hill in dem/ covers -> {(I, J): height}."""
    from scipy import ndimage as nd
    _, fid, flowing, e, n, level, *_ = hill
    k = int(REACH / Q)
    I0, J0, w = round(e / Q) - k, round(n / Q) - k, 2 * k + 1
    inside = water.ids(I0 * Q, J0 * Q, Q, w, w, fid) > 0
    g = ground.coarse(I0, J0, w, w)
    parts, _ = nd.label(inside & hilly(g, level, 5, 1.0), np.ones((3, 3)))
    if not parts[k, k]:
        return {}
    b, r = parts == parts[k, k], int(SKIRT_M / Q)
    if flowing:
        b, to = b | nd.binary_dilation(b, iterations=r) & inside & (g > level + OVER), level
    else:
        b, to = settle(g, inside, b, level, r)
    return {(I0 + int(x), J0 + int(y)): round(to) for y, x in np.argwhere(b)}


def settle(h, inside, b, level, r):
    """(the samples to put down, the height): the lake's own water. A reservoir drawn down lies under its shore's level: then what is left of the hill
    round b goes too, r samples wide (not the bare slopes of the shore)."""
    from scipy import ndimage as nd
    rest = inside & ~b & (h > 0)
    to = float(np.median(h[rest])) if rest.sum() > 100 else level
    if abs(to - level) < OVER:
        return b, to
    return b | nd.binary_dilation(b, iterations=r) & inside & (h > to + OVER), to


def level_fine(ground, water, hill):
    """The 2 m samples a false hill in the 1 m model covers -> (x0, y0, mask, heights)."""
    from scipy import ndimage as nd
    _, fid, flowing, e, n, level, _, _, seen = hill
    k = int(FINE_REACH / 2)
    x0, y0, w = 2 * round(e / 2) - 2 * k, 2 * round(n / 2) - 2 * k, 2 * k + 1
    inside = water.ids(x0, y0, 2, w, w, fid) > 0
    h = ground.fine2m(x0, y0, w, w)
    if flowing and seen != "both models":   # the water's own fall from the coarse ground, which is right here
        I0, J0 = math.floor(x0 / Q) - 1, math.floor(y0 / Q) - 1
        m = int(2 * w / Q) + 4
        c = nd.map_coordinates(ground.coarse(I0, J0, m, m), np.meshgrid((y0 + 2 * np.arange(w)) / Q - J0, (x0 + 2 * np.arange(w)) / Q - I0, indexing="ij"), order=1)
    else:
        c = np.full((w, w), np.float32(level))
    parts, _ = nd.label(inside & hilly(h, c, 21, 0.4), np.ones((3, 3)))
    near = np.unique(parts[k - 12:k + 13, k - 12:k + 13])   # the 20 m sample's own ground
    mask = np.isin(parts, near[near > 0])
    if flowing:
        right = inside & (np.abs(h - c) < OVER)
        return x0, y0, mask, (c + (np.median((h - c)[right]) if right.sum() > 100 else 0)).astype(np.float32)
    mask, to = settle(h, inside, mask, level, int(SKIRT_M / 2))
    return x0, y0, mask, np.full((w, w), np.float32(to))


# ---- 2. old ground in dem/ ----------------------------------------------------------------------------------------------

def patches(ground, water, ci, cj):
    """(the cell's new heights, samples changed) after the 1 m model where it differs in patches."""
    from scipy import ndimage as nd
    I0, J0, n = ci * (N - 1) - MARGIN, cj * (N - 1) - MARGIN, N + 2 * MARGIN
    g, f = ground.coarse(I0, J0, n, n), ground.averaged(I0, J0, n, n)
    d = f - g
    known = ~np.isnan(d)
    if not known.any() or np.nanmax(np.abs(d)) <= PATCH_M:
        return None, 0
    wet = water.ids(I0 * Q, J0 * Q, Q, n, n) > 0
    dry = np.where(known & ~wet & (f > 0) & (g > 0), d, 0)   # (0: sea, or abroad)
    core = np.zeros((n, n), bool)
    for s in (1, -1):
        core |= nd.binary_opening(s * dry > PATCH_M, np.ones((3, 3)))
    if not core.any():
        return None, 0
    # all of the difference within 2 samples of a patch, then less and less; past the last fine tile the nearest known difference
    away = nd.distance_transform_edt(~core)
    (y, x) = nd.distance_transform_edt(~(known & ~wet), return_distances=False, return_indices=True)
    off = np.hypot(y - np.arange(n)[:, None], x - np.arange(n)[None])
    share = np.clip(1 - (away - 2) / FADE, 0, 1) * np.clip(1 - off / FADE, 0, 1) * ~wet * (g > 0)
    new = np.where(share > 0, np.maximum(np.round(g + share * np.where(np.isnan(d), 0, d)[y, x]), 1), g)
    s = np.s_[MARGIN:MARGIN + N, MARGIN:MARGIN + N]
    return new[s], int((new[s] != g[s]).sum())


# ---- main ---------------------------------------------------------------------------------------------------------------

def write(path, data):
    """tmp + rename: the file may be a hard link into another bundle."""
    with open(path + ".tmp", "wb") as f:
        f.write(data)
    os.replace(path + ".tmp", path)


def _hills(job):
    out, path, vrt, cells = job
    ground, water, dtm = Ground(out), Water(path), Dtm10(vrt)
    return [(h, false(dtm, water, h)) for c in cells for h in hills(ground, water, *c)]


def _patches(job):
    out, path, cells = job
    ground, water, done = Ground(out), Water(path), []
    for c in cells:
        new, k = patches(ground, water, *c)
        if k:
            old = ground.cell(*c)
            done.append((c, k, float(np.abs(new - old).max()), bt.encode2(new)))
    return done


def runs(cells, n):
    """The cells in runs of n neighbours (their margins are read once)."""
    cells = sorted(cells)
    return [cells[k:k + n] for k in range(0, len(cells), n)]


def put_down(out, water_path, raw, data, found, have, log):
    """The false hills in water out of dem/ and fine/."""
    ground, water = Ground(out), Water(water_path)
    nodes = {}
    for h in (h for h in found if h[0] == "dem"):
        for k, v in level_dem(ground, water, h).items():
            nodes[k] = min(v, nodes.get(k, 1e9))
    touched = collections.defaultdict(list)
    for (I, J), v in nodes.items():
        for ci in {I // (N - 1), (I - 1) // (N - 1)}:
            for cj in {J // (N - 1), (J - 1) // (N - 1)}:
                touched[(ci, cj)].append((J - cj * (N - 1), I - ci * (N - 1), v))
    new_cells = {}
    for c, ps in touched.items():
        if c in have:
            g = ground.cell(*c).copy()
            for r, k, v in ps:
                g[r, k] = v
            new_cells[c] = bt.encode2(g)
    parts = [level_fine(ground, water, h) for h in found if h[0] == "fine"]
    tiles = collections.defaultdict(list)
    for p in parts:
        ys, xs = np.nonzero(p[2])
        for i, j in {(int((p[0] + 2 * x + a) // bf.TILE), int((p[1] + 2 * y + b) // bf.TILE)) for y, x in zip(ys, xs) for a in (0, -1) for b in (0, -1)}:
            if ground.tile(i, j) is not None:
                tiles[(i, j)].append(p)
    kept, roads, tol, blocks = bf.kept(raw), bf.Roads(data), {}, collections.defaultdict(dict)
    for (i, j), ps in tiles.items():
        if (i, j) in kept:   # the answer itself: the tile's other samples come out as they were
            f, (i0, j0, w, h) = kept[(i, j)]
            v = bf.read_nc(gzip.open(f).read(), w * 128 + 1, h * 128 + 1)[(j - j0) * 128:(j - j0) * 128 + 129, (i - i0) * 128:(i - i0) * 128 + 129].copy()
        else:
            log(f"  tile {i}_{j}: no answer kept, taken from the bundle")
            v = ground.tile(i, j).astype(np.float64)
        for x0, y0, mask, to in ps:
            c0, r0 = (i * bf.TILE - x0) // 2, (j * bf.TILE - y0) // 2
            a, b, c, d = max(c0, 0), min(c0 + 129, mask.shape[1]), max(r0, 0), min(r0 + 129, mask.shape[0])
            s, m = np.s_[c - r0:d - r0, a - c0:b - c0], mask[c:d, a:b]
            v[s] = np.where(m, np.minimum(v[s], to[c:d, a:b]), v[s])
        B = (i // bf.SIDE, j // bf.SIDE)
        if B not in tol:
            tol[B] = bf.road_tolerance(roads.near_block(*B), *B)
        r, c = (j - B[1] * bf.SIDE) * 128, (i - B[0] * bf.SIDE) * 128
        blocks[B][(j % bf.SIDE, i % bf.SIDE)] = bf.encode_tile(np.round(v * 1000).astype(np.int64), tol[B][r:r + bf.N + bf.LATTICE, c:c + bf.N + bf.LATTICE])
    for c, data in new_cells.items():
        write(os.path.join(out, "dem", f"{c[0]}_{c[1]}.gtdm"), data)
    for B, ts in blocks.items():
        path = os.path.join(out, "fine", f"{B[0]}_{B[1]}.gtfn")
        write(path, bf.encode_block({**bf.decode_block(open(path, "rb").read()), **ts}))
    log(f"put down to the water: {len(nodes)} samples in {len(new_cells)} cells of dem/, {sum(int(p[2].sum()) for p in parts)} samples in {len(tiles)} tiles of fine/")


def old_ground(out, water_path, cells, jobs, plan, log):
    """dem/ after the 1 m model where the two differ in patches."""
    from concurrent.futures import ProcessPoolExecutor
    fine = {(int(a) * bf.BLOCK // CELL, int(b) * bf.BLOCK // CELL) for a, b in (f[:-5].split("_") for f in os.listdir(os.path.join(out, "fine")) if f.endswith(".gtfn"))}
    near = {(i + a, j + b) for i, j in fine for a in (-1, 0, 1) for b in (-1, 0, 1)}
    changed, samples, most = [], 0, 0.0
    with ProcessPoolExecutor(jobs) as ex:   # nothing is written before every cell is read
        for done in ex.map(_patches, [(out, water_path, r) for r in runs([c for c in cells if c in near], 20)]):
            changed += done
    for c, k, m, data in changed:
        if not plan:
            write(os.path.join(out, "dem", f"{c[0]}_{c[1]}.gtdm"), data)
        samples, most = samples + k, max(most, m)
    log(f"old ground in dem/, by the 1 m model: {samples} samples in {len(changed)} cells, by {most:.0f} m at most")


def repair(out, water_path, raw, vrt, data="", cells=None, jobs=2, plan=False, log=print):
    from concurrent.futures import ProcessPoolExecutor
    from pyproj import Transformer
    back = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True).transform
    at = lambda e, n: "{1:.5f},{0:.5f}".format(*back(e, n))
    have = sorted(tuple(map(int, f[:-5].split("_"))) for f in os.listdir(os.path.join(out, "dem")) if f.endswith(".gtdm"))
    cells = [c for c in have if cells is None or c in cells]
    found = []
    with ProcessPoolExecutor(jobs) as ex:
        for k, hs in enumerate(ex.map(_hills, [(out, water_path, vrt, r) for r in runs(cells, 20)])):
            found += hs
            if k % 20 == 0:
                log(f"  {min(20 * (k + 1), len(cells))}/{len(cells)} cells, {len(found)} hills in water", flush=True)
    left = collections.Counter((h[0], h[8]) for h, no in found if not no)
    found = [h for h, no in found if no]
    for h in sorted(found, key=lambda h: (h[0], -h[6])):
        log(f"{h[0]:<5}{at(h[3], h[4])}  {h[6]:.0f} m over {'the river at' if h[2] else 'the lake at'} {h[5]:.0f} m, {h[7]} samples")
    log(f"hills in water: {sum(h[0] == 'dem' for h in found)} in dem/, {sum(h[0] == 'fine' for h in found)} in fine/; by {dict(collections.Counter(h[8] for h in found))}; left as islands: {dict(left)}")
    if not plan:
        put_down(out, water_path, raw, data or out, found, set(have), log)
    old_ground(out, water_path, cells, jobs, plan, log)
    return found


def self_test():
    import json, shapely, tempfile
    with tempfile.TemporaryDirectory() as d:
        out, gpkg = os.path.join(d, "b"), os.path.join(d, "w.gpkg")
        for f in ("dem", "fine", "roads", "dict"):
            os.makedirs(os.path.join(out, f))
        json.dump({}, open(os.path.join(out, "dict", "roads.json"), "w"))
        db = sqlite3.connect(gpkg)
        db.execute("CREATE TABLE water (fid INTEGER, water TEXT, other_tags TEXT, geom BLOB)")
        db.execute("CREATE TABLE rtree_water_geom (id INTEGER, minx REAL, maxx REAL, miny REAL, maxy REAL)")
        lakes = [shapely.box(6000, 3000, 10000, 5000), shapely.box(1000, 6000, 3000, 7500)]   # the first over the edge of two cells
        for k, g in enumerate(lakes, 1):
            db.execute("INSERT INTO water VALUES (?, NULL, NULL, ?)", (k, b"GP\0\1" + bytes(4) + shapely.to_wkb(g)))
            x0, y0, x1, y1 = g.bounds
            db.execute("INSERT INTO rtree_water_geom VALUES (?, ?, ?, ?, ?)", (k, x0, x1, y0, y1))
        db.commit(), db.close()
        lake = lambda e, n, g: (e > g.bounds[0]) & (e < g.bounds[2]) & (n > g.bounds[1]) & (n < g.bounds[3])
        land = lambda e, n: np.where(lake(e, n, lakes[0]), 100.0, np.where(lake(e, n, lakes[1]), 180.0, 200.0 + e / 100))
        bump = lambda e, n, ce, cn, r, h: h * (np.hypot(e - ce, n - cn) < r)
        island = lambda e, n: 40 * np.exp(-((e - 2000) ** 2 + (n - 6700) ** 2) / 2 / 80 ** 2)
        coarse = lambda e, n: land(e, n) + bump(e, n, 8192, 4000, 150, 200) + bump(e, n, 7000, 3400, 150, 25) + island(e, n) + bump(e, n, 4000, 1000, 120, -30)   # false, an island, a pit since filled
        true = lambda e, n: land(e, n) + island(e, n)
        one = lambda e, n: true(e, n) + bump(e, n, 7168, 4096, 90, 60)   # and the 1 m model's own false hill, over the corner of tiles (28, 16)
        for ci in (0, 1):
            e, n = np.meshgrid(ci * CELL + Q * np.arange(N), Q * np.arange(N))
            open(os.path.join(out, "dem", f"{ci}_0.gtdm"), "wb").write(bt.encode2(coarse(e, n)))
        packed = {}
        for i in list(range(24, 40)) + list(range(4, 20)):
            for j in (range(14, 24) if i >= 24 else list(range(0, 8)) + list(range(22, 30))):
                e, n = np.meshgrid(256 * i + 2 * np.arange(129), 256 * j + 2 * np.arange(129))
                packed.setdefault((i // 8, j // 8), {})[(j % 8, i % 8)] = bf.encode_tile(np.round(one(e, n) * 1000).astype(np.int64), np.full((145, 145), 100))
        for (a, b), ts in packed.items():
            open(os.path.join(out, "fine", f"{a}_{b}.gtfn"), "wb").write(bf.encode_block(ts))
        import rasterio
        e, n = np.meshgrid(5 + 10.0 * np.arange(1640), 8195 - 10.0 * np.arange(820))
        with rasterio.open(os.path.join(d, "dtm.tif"), "w", driver="GTiff", width=1640, height=820, count=1, dtype="float32", crs="EPSG:25833", transform=rasterio.transform.Affine(10, 0, 0, 0, -10, 8200)) as f:
            f.write(coarse(e, n).astype(np.float32), 1)
        ls = []
        repair(out, gpkg, d, os.path.join(d, "dtm.tif"), jobs=1, log=lambda *a, **k: ls.append(a[0]))
        g = Ground(out)
        a, b = g.cell(0, 0), g.cell(1, 0)
        assert np.array_equal(a[:, -1], b[:, 0]), "the shared edge"
        e, n = np.meshgrid(Q * np.arange(N), Q * np.arange(N))
        off = np.abs(a - np.round(true(e, n)))
        assert off[lake(e, n, lakes[0])].max() == 0, "the hill in the lake is gone"
        assert a[round(6700 / Q), round(2000 / Q)] == 220, "an island stays"
        assert off[np.hypot(e - 4000, n - 1000) < 100].max() <= 1, "the filled pit"
        assert off[(np.hypot(e - 4000, n - 1000) > 260) & ~lake(e, n, lakes[0])].max() <= 0, "nothing else"
        t = {k: g.tile(*k) for k in ((27, 15), (28, 15), (27, 16), (28, 16))}
        assert all(abs(v - 100).max() < 1 for v in t.values()), "the 1 m model's hill is gone"
        assert np.array_equal(t[(27, 15)][:, -1], t[(28, 15)][:, 0]) and np.array_equal(t[(27, 15)][-1], t[(27, 16)][0]), "shared edges of tiles"
        files = {f: open(os.path.join(p, f), "rb").read() for p, _, fs in os.walk(out) for f in fs}
        repair(out, gpkg, d, os.path.join(d, "dtm.tif"), jobs=1, log=lambda *a, **k: None)
        assert files == {f: open(os.path.join(p, f), "rb").read() for p, _, fs in os.walk(out) for f in fs}, "a second run changes nothing"
    print("\n".join(ls))
    print("repair_ground ok")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--water")
    ap.add_argument("--out")
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--vrt", default=os.path.expanduser("~/rally-bake/work/dem/dtm10.vrt"), help="DTM 10 (bake_terrain.py's)")
    ap.add_argument("--data", default="", help="the bundle whose roads/ fine/ was baked with (default --out): the tolerance by road distance must be the same")
    ap.add_argument("--cells", default="")
    ap.add_argument("--jobs", type=int, default=2)
    ap.add_argument("--plan", action="store_true", help="list and count only")
    ap.add_argument("--self-test", action="store_true")
    a = ap.parse_args()
    if a.self_test:
        return self_test()
    if not a.water or not a.out:
        ap.error("--water and --out are needed")
    repair(a.out, a.water, a.raw, a.vrt, a.data, {tuple(map(int, c.split("_"))) for c in a.cells.split(",")} if a.cells else None, a.jobs, a.plan)


if __name__ == "__main__":
    main()
