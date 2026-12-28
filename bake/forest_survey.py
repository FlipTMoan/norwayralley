"""The game's drawn crowns against the forest map and Kartverket's 1 m surface model (tasks/plan_20261223_scenery_refresh.md).

  python3 -I bake/forest_survey.py DIR [old]

DIR: forest_I_J.bin files of `PreviewShots -previewForest` (Editor/PreviewForest.cs), or a folder of such folders; `old`: a build from
before small trees were drawn wider. The raw height files are ~/rally-bake/raw (dom1, dtm2; only round roads we baked). Prints, over the 16 m cells more than 24 m inside each tile and off the roads,
the share of the ground under crowns taller than 2.5 m: drawn, by the map, measured; by crown class, height against the tree line,
species, distance to a road, and outside the mapped forest. Measuring only.
"""
import collections, glob, gzip, os, sys
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))

AREA = {0: 21.0, 1: 21.0, 2: 21.0, 3: 12.0, 4: 1.8, 5: 30.0, 6: 29.9, 7: 29.7, 8: 19.1, 9: 28.4, 10: 24.1, 11: 150.8, 12: 63.2, 13: 93.6, 14: 8.3, 15: 13.4}          # crown seen from above at scale 1 (m²): DIR/forest.txt replaces it
HEIGHT = [22, 19, 15, 6, 1.4, 12, 18, 17, 9, 7, 12, 16, 20, 17, 14, 6]
NAMES = ['spruce', 'pine', 'birch', 'mountain birch', 'shrub', 'broadleaf', 'silver birch', 'aspen', 'rowan', 'goat willow', 'grey alder', 'oak', 'ash', 'maple', 'mountain spruce', 'twisted pine']   # VegetationRenderer.SpeciesNames


def load(path):
    b = open(path, 'rb').read()
    i, j, n, res, count = np.frombuffer(b, '<i4', 5, 0)
    f = np.frombuffer(b, '<f4', 9, 20)
    o = 60
    h = np.frombuffer(b, '<f4', n * n, o).reshape(n, n); o += 4 * n * n
    m = np.frombuffer(b, 'u1', n * n, o).reshape(n, n); o += n * n
    c = np.frombuffer(b, 'u1', 4 * res * res, o).reshape(res, res, 4); o += 4 * res * res
    t = np.frombuffer(b, np.dtype([('p', '<f4', 3), ('s', '<f4'), ('y', '<f4'), ('k', '<u4'), ('t', '<f4'), ('w', '<f4')]), count, o); o += 32 * count
    x = np.frombuffer(b, 'u1', -1, o) if len(b) > o else np.zeros(2 * res * res, 'u1')
    keys = ('cell', 'treeline', 'snowline', 'broadleaf', 'wall', 'budget', 'belt', 'density', 'scale')
    return dict(i=int(i), j=int(j), n=int(n), res=int(res), heights=h, mask=m, cover=c, trees=t, houses=x[:res * res].reshape(res, res), streams=x[res * res:].reshape(res, res), **dict(zip(keys, map(float, f))))


def areas(folder):
    a = dict(AREA)
    p = os.path.join(folder, 'forest.txt')
    if os.path.exists(p):
        for line in open(p):
            if line.startswith('proto ') and ' lod 0: ' in line:
                a[NAMES.index(line[6:line.index(' lod')])] = float(line.split(' lod 0: ')[1].split()[0])
    return a


# Rally/Tree's low-wide shape: a small tree of these species is wider than its height says (TreeVariety.Spread; 0 = none)
SPREAD = collections.defaultdict(float, dict(enumerate((.35, .2, .3, .5, 0, .2, .3, .25, .3, .3, .35, .15, .25, .2, .3, .2))) if 'old' not in sys.argv else {})


def crowns(t, area, size=2048, tall=2.5):
    """1 m raster (row = north) of the ground under crowns of trees over `tall` metres, and under any."""
    out = np.zeros((size, size), bool); low = np.zeros((size, size), bool)
    for k in range(len(NAMES)):
        q = t[t['k'] == k]
        w = np.clip(q['s'], .05, None) ** -SPREAD[k] if SPREAD[k] else 1.0
        r = np.sqrt(area[k] / np.pi) * q['s'] * np.clip(w, 1, 2.2)
        for x, z, rr, hh in zip(q['p'][:, 0], q['p'][:, 2], r, q['s'] * HEIGHT[k]):
            x0, x1, z0, z1 = max(0, int(x - rr)), min(size, int(x + rr) + 1), max(0, int(z - rr)), min(size, int(z + rr) + 1)
            if x0 >= x1 or z0 >= z1: continue
            yy, xx = np.ogrid[z0:z1, x0:x1]
            d = (xx + .5 - x) ** 2 + (yy + .5 - z) ** 2 <= max(rr, .6) ** 2
            low[z0:z1, x0:x1] |= d
            if hh > tall: out[z0:z1, x0:x1] |= d
    return out, low


class Surface:
    """Surface model minus ground on 256 m squares, from the raw downloads of the canopy bake."""
    def __init__(self, raw):
        import bake_houses as h
        self.h, self.raw = h, raw
        self.dom = collections.defaultdict(list); self.dtm = collections.defaultdict(list)
        for name, into in (('dom1', self.dom), ('dtm2', self.dtm)):
            for f, w in h.windows(raw, name).items():
                for a in range(w[0], w[0] + w[2]):
                    for b in range(w[1], w[1] + w[3]): into[a, b].append((f, w))

    def square(self, i, j):
        import bake_fine as bf
        if (i, j) not in self.dom or (i, j) not in self.dtm: return None
        f, w = self.dom[i, j][0]
        s = self.h.Surface(i * 256, j * 256, 256); s.put(w, bf.read_nc(gzip.open(f'{self.raw}/dom1/{f}').read(), w[2] * 256, w[3] * 256))
        f, w = self.dtm[i, j][0]
        g = self.h.Grid(i * 256, j * 256, 256); g.put(w, bf.read_nc(gzip.open(f'{self.raw}/dtm2/{f}').read(), w[2] * 128 + 1, w[3] * 128 + 1))
        yy, xx = np.mgrid[0:256, 0:256] + .5
        z = s.v - g.at(xx + i * 256, yy + j * 256)
        return z if np.isfinite(z).all() else None


def cells(a, k=16):
    n = a.shape[0] // k
    return a.reshape(n, k, n, k).mean((1, 3))


def survey(folder, surface=None, trees=None):
    """One record array over the usable 16 m cells of every tile of a place."""
    area, out = areas(folder), []
    for p in sorted(glob.glob(os.path.join(folder, 'forest_*.bin'))):
        d = load(p)
        t = d['trees'] if trees is None else trees(d)
        tall, low = crowns(t, area)
        meas = np.full((2048, 2048), np.nan, 'f4')
        if surface is not None:
            for a in range(8):
                for b in range(8):
                    z = surface.square(d['i'] * 8 + a, d['j'] * 8 + b)
                    if z is None: continue
                    rough = np.abs(z - np.roll(z, 1, 0)) + np.abs(z - np.roll(z, 1, 1))
                    meas[b * 256:b * 256 + 256, a * 256:a * 256 + 256] = (z > 2.5) & (z < 40) & (rough > .3)   # flat roofs out
        c = d['cover']; crown = c[..., 1] / 255.; cls = np.rint(c[..., 2] / 25.).astype(int); sp = c[..., 0] >> 6; hc = c[..., 0] & 63
        g = d['cell']; at = lambda a, m: a[np.clip(((np.arange(128) + .5) * 16 / g + .5).astype(int), 0, d['n'] - 1)][:, np.clip(((np.arange(128) + .5) * 16 / g + .5).astype(int), 0, d['n'] - 1)]
        h = at(d['heights'], 0)
        from scipy import ndimage
        dist = at(ndimage.distance_transform_edt(d['mask'] <= 63) * g, 0)
        cnt = np.zeros((128, 128)); ok = t['k'] != 4
        np.add.at(cnt, (np.clip(t['p'][ok, 2] // 16, 0, 127).astype(int), np.clip(t['p'][ok, 0] // 16, 0, 127).astype(int)), 1)
        rec = np.zeros((128, 128), [('drawn', 'f4'), ('low', 'f4'), ('meas', 'f4'), ('crown', 'f4'), ('cls', 'i4'), ('sp', 'i4'), ('hc', 'i4'), ('dh', 'f4'), ('road', 'f4'), ('n', 'f4'), ('a', 'f4')])
        for k, v in (('drawn', cells(tall)), ('low', cells(low)), ('meas', cells(meas)), ('crown', crown), ('cls', cls), ('sp', sp), ('hc', hc), ('dh', h - d['treeline']), ('road', dist), ('n', cnt), ('a', c[..., 3] / 255.)): rec[k] = v
        out.append(rec[2:-2, 2:-2].ravel())
    return np.concatenate(out) if out else None


def table(title, r, groups):
    print(f'  {title:<26} cells   map  drawn  low+  meas  trees/ha')
    for name, m in groups:
        q = r[m]
        if len(q) < 30: continue
        me = q['meas'][np.isfinite(q['meas'])]
        dm = q['drawn'][np.isfinite(q['meas'])]
        print(f"  {name:<26} {len(q):5d}  {q['crown'].mean():.2f}  {q['drawn'].mean():.2f}   {q['low'].mean():.2f}  " + (f"{me.mean():.2f}" if len(me) > 30 else ' -  ') + f"  {q['n'].mean() * 39.06:6.0f}" + (f"   (drawn where measured {dm.mean():.2f})" if len(me) > 30 else ''))


def report(r):
    f = (r['cls'] == 1) & (r['road'] > 12); o = ~np.isin(r['cls'], [1, 4, 10]) & (r['road'] > 12)
    table('forest by crown', r, [(f'{a:.1f}-{a + .2:.1f}', f & (r['crown'] >= a) & (r['crown'] < a + .2)) for a in (0, .2, .4, .6, .8)])
    table('forest by height', r, [(f'{a:+d} to {b:+d} m of tree line', f & (r['dh'] >= a) & (r['dh'] < b)) for a, b in ((-2000, -500), (-500, -300), (-300, -150), (-150, 0), (0, 150))])
    table('forest by species', r, [(n, f & (r['sp'] == k)) for k, n in ((1, 'spruce'), (2, 'pine'), (3, 'deciduous'))])
    table('forest by road distance', r, [(f'{a}-{b} m', f & (r['road'] >= a) & (r['road'] < b)) for a, b in ((12, 32), (32, 64), (64, 130), (130, 260), (260, 3000))])
    table('no forest, by class', r, [(n, o & (r['cls'] == k)) for k, n in ((0, 'open'), (2, 'field'), (3, 'meadow / grass'), (5, 'bog'), (6, 'built-up'), (7, 'rock'), (8, 'heath / scrub'), (9, 'residential'))])


if __name__ == '__main__':
    folder = os.path.abspath(sys.argv[1]); raw = os.path.expanduser('~/rally-bake/raw')
    s = Surface(raw) if os.path.isdir(raw) else None
    for d in [folder] if glob.glob(folder + '/forest_*.bin') else sorted(glob.glob(folder + '/*/')):
        r = survey(d, s)
        if r is None: continue
        print(os.path.basename(d.rstrip('/'))); report(r)
