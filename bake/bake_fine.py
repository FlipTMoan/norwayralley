#!/usr/bin/env python3
"""
The bundle's fine ground (tasks/plan_20261222_heights_on_pages.md, step 1): Kartverket's 1 m model (NHM DTM 1 m, CC BY 4.0) for the 256 m tiles the
game draws at 1 m round the car, where the game otherwise asks Kartverket's WCS for a 330-590 kB GeoTIFF each. Adaptive (owner, 2026-12-22):
2 m between samples and 10 cm near every road, coarser away from the roads, except where the landscape needs more.

  data/fine/<I>_<J>.gtfn   the 256 m tiles of one 2048 m block (I = floor(E / 2048): the game's coarse tile), one file per block that has any:
                           "GTFN", u16 version 1, u16 side 8, u64 mask (bit r * 8 + c: tile c from the west, r from the south),
                           u32 offset per tile present plus one for the end (from the file's start), then the tiles in bit order, each in the
                           coding of gtad.py: 129 x 129 samples 2 m apart, first spacing 128 m, class lattice 32 m. Tiles share their edges.

  Heights. The sample at an even metre (E, N) is the mean of the four 1 m pixels that meet there: what the WCS answers for a window with its
  pixel centres on the even metres, and what the game reads from the 1 m model at that point.
  Tolerance (the largest error of a sample) by the distance to the nearest road a car can use (the bundle's roads cells, service roads and tracks
  too): NEAR_TOL 10 cm up to NEAR_M 25 m, then + 1.2 cm per metre up to FAR_TOL 3 m (from 267 m on). Lakes 30 cm at most, land just above
  the sea half its height, the sea exactly 0.
  Reader: unity/Assets/_Rally/Runtime/Geo/Bundle/FineBlock.cs (cubic between the 2 m samples; decodes one tile, never the block).

Tiles come from groups, in this order, until --budget-mb of bundle or --fetch-mb of download is full; only tiles within 100 m of a road (the game's
TileScheduler.FineBand: it draws no others in a free drive):
  towns (OSM place=city|town: within 1500 / 700 m of the centre, Karl Johans gate first), airports (the 8 of Core/AirportTraffic.cs, 1200 m), routes
  (the 18 National Tourist Routes, NVDB 777 in the bundle's global file), main (motorway and trunk of the roads cells).
  --wide instead (owner, 2026-12-23: no live 1 m tiles along the tourist routes): every tile the game asks for on the 18 routes that --out does not
  have yet: 300 m each side of the line (a stage: TileScheduler.RouteFineBand, + 40 m: the route line and the driven road are not the same
  line) and the tiles nearest to a car on it among those by any drivable road (a free drive: held()). The routes in the order
  of WIDE_ORDER, so that --max-mb leaves out the last ones; the tiles in --out stay as they are, byte for byte.
  --main instead (owner, 2026-12-23): the tiles within 100 m of every motorway and trunk road that --out does not have yet, by road number in the
  order of MAIN_ORDER (the other numbers by length), slip roads last. Every run bakes what it fetched, so a small --max-mb gives usable parts.
  --pilot instead: Geiranger-Trollstigen's first 8 km near Geiranger, +-300 m, and 1500 m round Karl Johans gate.

Download: windows of up to 8 x 8 tiles of a block at 2 m as NetCDF (native EPSG:25833 grid; GeoTIFF is padded to whole 128 px blocks), gzip on the
wire, one request at a time, --pause between them, back-off on errors, a full stop on the quota answer ("Overforbruk") and at --max-mb. The
answers are kept in raw/dtm2/<i>_<j>_<w>x<h>.nc.gz (the south-west tile and the size in tiles), so a second run asks only for what is missing.

Usage:  python3 -I bake/bake_fine.py --plan [--pilot] [--budget-mb 60] [--fetch-mb 2000]      tiles, files, MB, hours; downloads nothing
        python3 -I bake/bake_fine.py --pilot --max-mb 40 --out <bundle copy>
        python3 -I bake/bake_fine.py --wide [--plan | --max-mb 1150] --out <bundle copy with fine/>
        python3 -I bake/bake_fine.py --main [--plan | --max-mb 150] --budget-mb 90 --fetch-mb 3200 --out <bundle copy with fine/>
        python3 -I bake/bake_fine.py --self-test
Then bake_global.py --fine-only --out <bundle copy>.
"""
import argparse, collections, csv, glob, gzip, io, json, math, os, struct, subprocess, sys, time, urllib.error, urllib.request
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtad, gtnd

TILE, SIDE, STEP, N = 256, 8, 2, 129   # metres, tiles per block side, metres between samples, samples per tile side
BLOCK = TILE * SIDE
CELL = 8192                 # the bundle's cells
TOP, LATTICE = 64, 16            # samples: the pyramid's first spacing, the class lattice
NEAR_M, NEAR_TOL, TOL_PER_M, FAR_TOL, WATER_TOL = 25.0, 100, 12, 3000, 300   # m, mm
PAD = 150                        # samples round a block whose roads count: FAR_TOL is reached within them
BAND = 100.0          # TileScheduler.FineBand
ROUTE_BAND, LIVE, KEEP = 340.0, 28, 940.0   # RouteFineBand, FineMaxLive and FineKeep, each with a margin
WIDE_ORDER = ("Geiranger - Trollstigen", "Lofoten", "Atlanterhavsvegen", "Hardanger", "Sognefjellet", "Valdresflye", "Aurlandsfjellet", "Senja", "Rondane", "Gamle Strynefjellsvegen",
              "Hardangervidda", "Ryfylke", "Gaularfjellet", "Helgelandskysten", "Jæren", "Andøya", "Varanger", "Havøysund")
KJ = (59.9139, 10.7522)
GEIRANGER = (62.1040, 7.2010)
AIRPORTS = (("OSL", 60.1939, 11.1004), ("BGO", 60.2934, 5.2181), ("TRD", 63.4578, 10.9240), ("SVG", 58.8767, 5.6378),
            ("TOS", 69.6833, 18.9189), ("BOO", 67.2692, 14.3653), ("KRS", 58.2042, 8.0854), ("AES", 62.5625, 6.1197))   # Core/AirportTraffic.cs
CITY_M, TOWN_M, AIRPORT_M = 1500, 700, 1200
WCS = ("https://wcs.geonorge.no/skwms1/wcs.hoyde-dtm-nhm-25833?service=WCS&version=1.0.0&request=GetCoverage&Coverage=nhm_dtm_topo_25833"
       "&CRS=EPSG:25833&BBOX={x0},{y0},{x1},{y1}&WIDTH={w}&HEIGHT={h}&FORMAT=NetCDF")
UA = "map-bake/1.0"
# For --plan, measured on the pilot (2026-12-22): bytes of a packed tile per group, wire bytes and seconds of a fetched tile.
MAIN_ORDER = ("E 6", "E 18", "E 39", "E 16", "E 8", "E 10", "E 134", "E 136", "7", "3", "13", "15")
FIRST = ("7", 60.39, 8.80, 60.71, 9.60)   # before them all: road 7 through Hallingdal, Flå - Gol (number, south, west, north, east)
TILE_BYTES = {"towns": 1700, "airports": 900, "routes": 1900, "main": 1600, "wide": 650}
WIRE_BYTES, WINDOW_S = 51000, 0.6


# ---- the format ---------------------------------------------------------------------------------------------------------

def road_tolerance(lines, bi, bj):
    """The tolerance (mm) by road distance on the 2 m samples of block (bi, bj), LATTICE / 2 samples further out on each side."""
    from scipy.ndimage import distance_transform_edt
    n = BLOCK // STEP + 1 + 2 * PAD
    free = np.ones((n, n), bool)
    c0, r0 = bi * BLOCK // STEP - PAD, bj * BLOCK // STEP - PAD
    for line in lines:
        p = line / STEP
        if p[:, 0].max() < c0 or p[:, 0].min() > c0 + n or p[:, 1].max() < r0 or p[:, 1].min() > r0 + n:
            continue
        for a, b in zip(p, p[1:]):
            if max(a[0], b[0]) < c0 or max(a[1], b[1]) < r0 or min(a[0], b[0]) > c0 + n or min(a[1], b[1]) > r0 + n:
                continue
            t = np.linspace(0, 1, int(np.abs(b - a).max() * 1.5) + 2)[:, None]
            c, r = np.round(a + (b - a) * t).astype(int).T   # rounded in the world's grid, so every block marks the same samples
            c, r = c - c0, r - r0
            ok = (c >= 0) & (r >= 0) & (c < n) & (r < n)
            free[r[ok], c[ok]] = False
    d = distance_transform_edt(free) * STEP if not free.all() else np.full((n, n), 1e6)
    tol = np.minimum(FAR_TOL, NEAR_TOL + TOL_PER_M * np.maximum(0, d - NEAR_M)).astype(np.int64)
    k = PAD - LATTICE // 2
    return tol[k:n - k, k:n - k]


def encode_tile(mm, tol):
    """129 x 129 heights (whole mm, south row first) and the road tolerance of them and LATTICE / 2 samples round them -> bytes. Everything on
    an edge follows from the world position and the edge's own heights, so the next tile codes the same edge."""
    from scipy.ndimage import minimum_filter
    h2 = LATTICE // 2
    low = minimum_filter(tol, size=LATTICE + 1)[h2:-h2, h2:-h2][::LATTICE, ::LATTICE]
    cls = np.floor(np.log2(low / NEAR_TOL) + 1e-9).astype(np.int64).clip(0, gtad.CLASSES - 1)
    t = tol[h2:-h2, h2:-h2].copy()
    span = np.empty_like(mm)   # a lake is level: the range of a sample and its neighbours, on an edge those of the edge
    w = np.lib.stride_tricks.sliding_window_view(mm, (3, 3)).reshape(N - 2, N - 2, 9)
    span[1:-1, 1:-1] = w.max(-1) - w.min(-1)
    for e in (np.s_[0, :], np.s_[-1, :], np.s_[:, 0], np.s_[:, -1]):
        w = np.lib.stride_tricks.sliding_window_view(mm[e], 3)
        span[e] = np.pad(w.max(-1) - w.min(-1), 1, constant_values=1 << 30)
    t = np.where(span <= 30, np.minimum(t, WATER_TOL), t)
    t = np.minimum(t, np.maximum(NEAR_TOL, mm // 2))
    return gtad.encode(mm, t, cls, TOP, LATTICE)


def decode_tile(data):
    return gtad.decode(data, N, TOP, LATTICE)


def encode_block(tiles):
    """{(r, c): tile bytes} -> a .gtfn file."""
    keys = sorted(tiles)
    mask = sum(1 << (r * SIDE + c) for r, c in keys)
    at, offsets = 16 + 4 * (len(keys) + 1), []
    for k in keys:
        offsets.append(at)
        at += len(tiles[k])
    return b"GTFN" + struct.pack("<HHQ", 1, SIDE, mask) + struct.pack(f"<{len(keys) + 1}I", *offsets, at) + b"".join(tiles[k] for k in keys)


def decode_block(data):
    """A .gtfn file -> {(r, c): tile bytes}."""
    version, side, mask = struct.unpack_from("<HHQ", data, 4)
    if data[:4] != b"GTFN" or version != 1 or side != SIDE:
        raise ValueError("not a GTFN 1 file")
    bits = [b for b in range(side * side) if mask >> b & 1]
    off = struct.unpack_from(f"<{len(bits) + 1}I", data, 16)
    if off[0] != 16 + 4 * len(off) or off[-1] != len(data) or any(a > b for a, b in zip(off, off[1:])):
        raise ValueError("bad GTFN offsets")
    return {divmod(b, side): data[off[k]:off[k + 1]] for k, b in enumerate(bits)}


def fill(data):
    """A tile's 257 x 257 heights 1 m apart (metres) as the game makes them (FineBlock.Fill)."""
    return gtad.double(decode_tile(data)) / 1000


# ---- which tiles --------------------------------------------------------------------------------------------------------

def utm(lat, lon):
    from pyproj import Transformer
    return Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True).transform(lon, lat)


def near(e, n, r):
    """The tiles within r metres of a point (TileKey.RectDistance)."""
    out = []
    for i in range(int((e - r) // TILE), int((e + r) // TILE) + 1):
        for j in range(int((n - r) // TILE), int((n + r) // TILE) + 1):
            dx = max(i * TILE - e, 0, e - (i + 1) * TILE)
            dy = max(j * TILE - n, 0, n - (j + 1) * TILE)
            if dx * dx + dy * dy <= r * r:
                out.append((i, j))
    return out


def along(lines, r, step=20.0):
    """The tiles within r metres of the lines, in the lines' order."""
    pts = []
    for l in lines:
        l = np.asarray(l, np.float64)[:, :2]
        for a, b in zip(l, l[1:]):
            pts.append(a + (b - a) * np.linspace(0, 1, max(1, int(np.hypot(*(b - a)) // step)) + 1)[:, None])
    if not pts:
        return []
    p = np.concatenate(pts)
    found = []
    k = int(r // TILE) + 1
    for di in range(-k, k + 1):
        for dj in range(-k, k + 1):
            t = np.floor(p / TILE).astype(np.int64) + (di, dj)
            d = np.maximum(np.maximum(t * TILE - p, p - (t + 1) * TILE), 0)
            ok = (d ** 2).sum(1) <= r * r
            found.append(np.column_stack([np.flatnonzero(ok), t[ok]]))
    f = np.concatenate(found)
    f = f[np.argsort(f[:, 0], kind="stable")]
    return list(dict.fromkeys(map(tuple, f[:, 1:].tolist())))


def held(lines, roads, step=40.0):
    """The tiles a free drive along the lines holds (TileScheduler.WantedNearRoads, TileWorld.GatherRoadPoints): the road points in the 48 m
    cells within 550 m of the led point (3.5 s ahead: standing, 80 and 108 km/h, either way), the tiles in the 100 m square round each, of those
    within KEEP of the car the LIVE nearest."""
    p = np.concatenate([np.zeros((0, 2))] + [a + (b - a) * np.linspace(0, 1, int(np.hypot(*(b - a)) // 5) + 2)[:, None] for l in roads for a, b in zip(l, l[1:])])
    at, sides = np.floor(p / 48).astype(np.int64), [np.floor((p + d) / TILE).astype(np.int64) for d in (-BAND, BAND)]
    by = collections.defaultdict(list)   # 48 m cell: the tiles its road points ask for
    for c, r, i, j in np.unique(np.concatenate([np.column_stack([at, a[:, 0], b[:, 1]]) for a in sides for b in sides]), axis=0).tolist():
        by[(c, r)].append((i, j))
    out, R = {}, math.ceil(550 / 48)
    for l in lines:
        l = np.asarray(l, np.float64)[:, :2]
        for a, b in zip(l, l[1:]):
            m = np.hypot(*(b - a))
            for car in a + (b - a) * np.linspace(0, 1, max(1, math.ceil(m / step)) + 1)[:, None]:
                for lead in (0.0, 77.0, -77.0, 105.0, -105.0):
                    c, r = np.floor((car + (b - a) / max(m, 1e-9) * lead) / 48).astype(int).tolist()
                    t = np.array(list({t for x in range(c - R, c + R + 1) for y in range(r - R, r + R + 1) for t in by.get((x, y), ())})).reshape(-1, 2)
                    d = np.hypot(*np.maximum(np.maximum(t * TILE - car, car - (t + 1) * TILE), 0).T)
                    out.update(dict.fromkeys(map(tuple, t[[k for k in np.argsort(d, kind="stable")[:LIVE] if d[k] <= KEEP]].tolist())))
    return list(out)


def routes(data):
    """{name: [line, ...]} of the National Tourist Routes in the bundle's global file."""
    gd = {"nvdb777": json.load(open(os.path.join(data, "dict", "nvdb777.json"), encoding="utf-8"))}
    cell = gtnd.read_cell(open(os.path.join(data, "global", "global.gtnd"), "rb").read())
    out = collections.OrderedDict()
    for o in gtnd.decode_layer(cell["nvdb777"], gd)[1]:
        out.setdefault(o.attrs.get("8129", "?"), []).extend(pts for _, pts in o.parts)
    return out


def towns(raw):
    """[(name, place, lat, lon)] from the OSM extract, cities first (kept in raw/osm/towns.csv)."""
    path = os.path.join(raw, "osm", "towns.csv")
    if not os.path.exists(path):
        subprocess.run(["ogr2ogr", "-f", "CSV", path, os.path.join(raw, "osm", "norway-latest.osm.pbf"), "points",
                        "-where", "place IN ('city','town')", "-select", "name,place", "-lco", "GEOMETRY=AS_XY"], check=True)
    with open(path, encoding="utf-8") as f:
        rows = [(r["name"], r["place"], float(r["Y"]), float(r["X"])) for r in csv.DictReader(f)]
    rows = [r for r in rows if r[2] < 72]   # not Longyearbyen: the model has no Svalbard ("parameter BBOX is invalid")
    return sorted(rows, key=lambda r: (r[1] != "city", r[0]))


MAIN = {"motorway", "trunk"}
DRIVABLE = {x + e for x in ("motorway", "trunk", "primary", "secondary", "tertiary") for e in ("", "_link")} | {
    "unclassified", "residential", "living_street", "road", "service", "track"}


class Roads:
    """The bundle's roads cells as lines in EPSG:25833, read when asked for."""
    def __init__(self, data):
        from pyproj import Transformer
        self.data, self.cells, self.refs = data, {}, {}   # refs: the road numbers by way id
        self.to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True).transform   # the OSM layers are in lon / lat
        self.dicts = {"roads": json.load(open(os.path.join(data, "dict", "roads.json"), encoding="utf-8"))}

    def cell(self, i, j, keep=400):
        """{(way, part): (highway, line)} of an 8 km cell."""
        if (i, j) not in self.cells:
            out, f = {}, os.path.join(self.data, "roads", f"{i}_{j}.gtnd")
            raw = gtnd.read_cell(open(f, "rb").read()) if os.path.exists(f) else {}
            if "roads" in raw:
                for o in gtnd.decode_layer(raw["roads"], self.dicts)[1]:
                    hw = (o.attrs or {}).get("highway")
                    if hw in DRIVABLE:
                        self.refs[o.id] = (o.attrs.get("ref") or "").split(";")
                        for k, (_, pts) in enumerate(o.parts):
                            out[(o.id, k)] = (hw, np.column_stack(self.to_utm([p[0] for p in pts], [p[1] for p in pts])))
            if len(self.cells) >= keep:
                self.cells.pop(next(iter(self.cells)))
            self.cells[(i, j)] = out
        return self.cells[(i, j)]

    def near_block(self, bi, bj):
        """Every drivable line that can come within PAD samples of a block."""
        ci, cj, out = bi * BLOCK // CELL, bj * BLOCK // CELL, {}
        for di in (-1, 0, 1):
            for dj in (-1, 0, 1):
                out.update(self.cell(ci + di, cj + dj))
        return [l for _, l in out.values()]

    def drivable(self, tiles):
        """The tiles within BAND of a drivable road, in their order."""
        near = {}
        for i, j in tiles:
            c = (i * TILE // CELL, j * TILE // CELL)
            if c not in near:
                near[c] = set(along([l for _, l in self.cell(*c).values()], BAND))
        return [t for t in tiles if t in near[(t[0] * TILE // CELL, t[1] * TILE // CELL)]]

    def beside(self, lines):
        """Every drivable line in the cells round the lines."""
        cells = {(i // 32 + di, j // 32 + dj) for i, j in along(lines, BAND) for di in (-1, 0, 1) for dj in (-1, 0, 1)}   # (32 tiles a cell)
        return [l for _, l in {k: v for c in sorted(cells) for k, v in self.cell(*c).items()}.values()]

    def main(self):
        """The motorways, then the trunk roads."""
        out = {}
        for f in sorted(glob.glob(os.path.join(self.data, "roads", "*.gtnd"))):
            i, j = map(int, os.path.basename(f)[:-5].split("_"))
            out.update({k: (hw, l) for k, (hw, l) in self.cell(i, j).items() if hw in MAIN})
        return [l for hw, l in sorted(out.values(), key=lambda v: v[0] != "motorway")]


def tile_groups(a):
    """[(group, name, [tiles])] in the order they are taken."""
    if a.pilot:
        e0, n0 = utm(*GEIRANGER)
        lines = [p for name, ls in routes(a.data).items() if name.startswith("Geiranger") for p in ls]
        line = min(lines, key=lambda l: min(math.dist(p[:2], (e0, n0)) for p in l))
        k0 = min(range(len(line)), key=lambda k: math.dist(line[k][:2], (e0, n0)))
        best = []
        for way in (line[k0:], line[k0::-1]):   # the 8 km on from Geiranger, whichever way the line has more of the road
            cut, m = way[:1], 0.0
            for p, q in zip(way, way[1:]):
                m += math.dist(p[:2], q[:2])
                cut.append(q)
                if m >= 8000:
                    break
            best.append((m, cut))
        m, cut = max(best, key=lambda b: b[0])
        print(f"pilot: {m / 1000:.1f} km of Geiranger - Trollstigen")
        return [("routes", "Geiranger", list(dict.fromkeys(near(e0, n0, 500) + [t for p in cut for t in near(p[0], p[1], 300)]))), ("towns", "Karl Johans gate", near(*utm(*KJ), 1500))]
    out = [("towns", "Karl Johans gate", near(*utm(*KJ), CITY_M))]
    out += [("towns", name, near(*utm(la, lo), CITY_M if place == "city" else TOWN_M)) for name, place, la, lo in towns(a.raw)]
    out += [("airports", name, near(*utm(la, lo), AIRPORT_M)) for name, la, lo in AIRPORTS]
    out += [("routes", name, along(ls, BAND)) for name, ls in routes(a.data).items()]
    return out


def baked_tiles(out):
    return {(bi * SIDE + c, bj * SIDE + r) for f in glob.glob(os.path.join(out, "fine", "*.gtfn"))
            for bi, bj in [map(int, os.path.basename(f)[:-5].split("_"))] for r, c in decode_block(open(f, "rb").read())}


def on_land(data, tiles):
    """The tiles where the bundle's coarse ground is above 0 somewhere: not those abroad (the roads cells reach over the border, Kartverket's models do
    not: a tile there would be a hole at 0 m) nor on open sea."""
    import bake_terrain
    cells, out = {}, set()
    for i, j in tiles:
        cells.setdefault((i * TILE // CELL, j * TILE // CELL), []).append((i, j))
    for (ci, cj), ts in cells.items():
        f = os.path.join(data, "dem", f"{ci}_{cj}.gtdm")
        if os.path.exists(f):
            h = bake_terrain.decode(open(f, "rb").read())
            out |= {(i, j) for i, j in ts for c, r in [((i * TILE - ci * CELL) / 20.48, (j * TILE - cj * CELL) / 20.48)]
                    if h[int(r):math.ceil(r + 12.5) + 1, int(c):math.ceil(c + 12.5) + 1].any()}
    return [t for t in tiles if t in out]


def no_ground(data, tiles):
    """Of {tile: heights in mm} those the 1 m model does not cover (over the border): 0 at more than 5 % of the points where the coarse ground is over 15 m."""
    import bake_terrain
    cells, out = {}, set()
    for (i, j), mm in tiles.items():
        c = (i * TILE // CELL, j * TILE // CELL)
        if (mm[::8, ::8] == 0).mean() > 0.05:
            if c not in cells:
                f = os.path.join(data, "dem", f"{c[0]}_{c[1]}.gtdm")
                cells[c] = bake_terrain.decode(open(f, "rb").read()) if os.path.exists(f) else np.zeros((401, 401))
            x, y = (np.round((k * TILE - q * CELL + np.arange(0, TILE + 1, 16)) / 20.48).astype(int) for k, q in zip((i, j), c))
            if ((mm[::8, ::8] == 0) & (cells[c][np.ix_(y, x)] > 15)).mean() > 0.05:
                out.add((i, j))
    return out


def main_groups(a, roads):
    """[("main", road number, [tiles])] of --main, without the tiles --out has."""
    number, south, west, north, east = FIRST
    e, n = zip(utm(south, west), utm(south, east), utm(north, west), utm(north, east))
    named, slip = collections.defaultdict(dict), {}
    for f in sorted(glob.glob(os.path.join(a.data, "roads", "*.gtnd"))):
        for k, (hw, l) in roads.cell(*map(int, os.path.basename(f)[:-5].split("_"))).items():
            if hw in MAIN:
                refs = roads.refs[k[0]]
                ref = min(refs, key=lambda x: MAIN_ORDER.index(x) if x in MAIN_ORDER else len(MAIN_ORDER))
                mid = l[len(l) // 2]
                named["first" if number in refs and min(e) < mid[0] < max(e) and min(n) < mid[1] < max(n) else ref][k] = l
            elif hw.replace("_link", "") in MAIN:
                slip[k] = l
    size = {ref: sum(np.hypot(*np.diff(l, axis=0).T).sum() for l in ls.values()) for ref, ls in named.items()}
    order = ["first", *MAIN_ORDER] + sorted(set(named) - {"first", *MAIN_ORDER}, key=lambda ref: -size[ref])
    have = baked_tiles(a.out)
    return [("main", f"road {name or 'without number'}" if name != "first" else f"road {number}, the first part", on_land(a.data, [t for t in along(ls.values(), BAND) if t not in have]))
            for name, ls in [(ref, named[ref]) for ref in order if ref in named] + [("slip roads", slip)]]


def wide_groups(a, roads):
    """[("wide", route, [tiles])] of --wide, without the tiles --out has."""
    baked = baked_tiles(a.out)
    rank = {name: k for k, name in enumerate(WIDE_ORDER)}
    out = []
    for name, ls in sorted(routes(a.data).items(), key=lambda r: rank.get(r[0], len(rank))):
        ts = dict.fromkeys(along(ls, ROUTE_BAND) + held(ls, roads.beside(ls)))
        out.append(("wide", name, [t for t in ts if t not in baked]))
    return out


def take(groups, budget, more=None, most=1 << 60):
    """The groups' tiles, each once, until the budget (bytes) or the number of tiles is full: ({tile: group}, [(group, name, new tiles, all its tiles)]). A route is cut
    where the budget ends; `more` gives the next groups (the main roads) when there is room left."""
    got, rows, used = {}, [], 0.0
    for part in (lambda: groups, more or (lambda: [])):
        if used >= budget or len(got) >= most:
            break
        for g, name, tiles in part():
            new = 0
            for t in tiles:
                if t in got:
                    continue
                if used + TILE_BYTES[g] > budget or len(got) >= most:
                    break
                got[t] = g
                used += TILE_BYTES[g]
                new += 1
            rows.append((g, name, new, sum(t in got for t in tiles), len(tiles)))
    return got, rows


def windows(tiles):
    """The tiles as WCS windows (i, j, w, h in tiles), each inside one block: equal runs of neighbouring rows joined."""
    out = []
    blocks = collections.defaultdict(set)
    for i, j in tiles:
        blocks[(i // SIDE, j // SIDE)].add((i, j))
    for (bi, bj), ts in sorted(blocks.items()):
        open_runs = {}
        for j in range(bj * SIDE, (bj + 1) * SIDE + 1):
            runs, i = set(), bi * SIDE
            while i < (bi + 1) * SIDE:
                if (i, j) in ts and j < (bj + 1) * SIDE:
                    i0 = i
                    while i < (bi + 1) * SIDE and (i, j) in ts:
                        i += 1
                    runs.add((i0, i - i0))
                else:
                    i += 1
            for r in [r for r in open_runs if r not in runs]:
                out.append((r[0], open_runs[r], r[1], j - open_runs.pop(r)))
            for r in runs:
                open_runs.setdefault(r, j)
    return out


# ---- download -----------------------------------------------------------------------------------------------------------

class Stop(Exception):
    pass


def read_nc(body, w, h):
    """The NetCDF answer's heights, south row first; sea and nodata 0, as the game reads them."""
    import scipy.io
    nc = scipy.io.netcdf_file(io.BytesIO(body), mmap=False)
    y, v = nc.variables["y"].data, nc.variables["Band1"].data.astype(np.float64)
    if v.shape != (h, w):
        raise ValueError(f"window {v.shape}, asked {(h, w)}")
    if y[0] > y[-1]:
        v = v[::-1]
    return np.where(np.isfinite(v) & (v > 0) & (v < 3000), v, 0.0)


def fetch(win, path, left):
    """One window from the WCS into path (gzip); the wire bytes. Raises Stop on the quota answer or after the last retry."""
    i, j, w, h = win
    pw, ph = w * (N - 1) + 1, h * (N - 1) + 1
    url = WCS.format(x0=i * TILE - 1, y0=j * TILE - 1, x1=(i + w) * TILE + 1, y1=(j + h) * TILE + 1, w=pw, h=ph)
    wire = 0
    for wait in (5, 20, 60, 180, None):
        if wire >= left:
            raise Stop("byte cap reached")
        try:
            with urllib.request.urlopen(urllib.request.Request(url, headers={"User-Agent": UA, "Accept-Encoding": "gzip"}), timeout=120) as r:
                body = r.read()
                wire += len(body)
                if r.headers.get("Content-Encoding") == "gzip":
                    body = gzip.decompress(body)
            if body[:3] == b"CDF":
                read_nc(body, pw, ph)
                with open(path + ".tmp", "wb") as f:
                    f.write(gzip.compress(body, 6))
                os.replace(path + ".tmp", path)
                return wire
            text = " ".join(body[:2000].decode("latin-1").split())
            if "Overforbruk" in text or "(429)" in text:
                raise Stop("Kartverket's quota answer: " + text[-160:])
            err = "not NetCDF: " + text[:160]
        except urllib.error.HTTPError as e:
            if e.code in (403, 429):
                raise Stop(f"HTTP {e.code}")
            err = f"HTTP {e.code}"
        except (OSError, ValueError) as e:
            err = f"{type(e).__name__}: {e}"
        print(f"  {win}: {err}" + (f", again in {wait} s" if wait else ""), flush=True)
        if wait is None:
            raise Stop("the service does not answer")
        time.sleep(wait)


def kept(raw):
    """{tile: (file, window)} of the answers on disk."""
    out = {}
    for f in sorted(glob.glob(os.path.join(raw, "dtm2", "*.nc.gz"))):
        i, j, size = os.path.basename(f)[:-6].rsplit("_", 2)
        w, h = map(int, size.split("x"))
        i, j = int(i), int(j)
        for dj in range(h):
            for di in range(w):
                out[(i + di, j + dj)] = (f, (i, j, w, h))
    return out


# ---- main ---------------------------------------------------------------------------------------------------------------

def report(tiles, rows, missing, pause, parts=None):
    """Prints the plan; the windows to fetch, those of the first of `parts` (lists of tiles) first."""
    count = collections.Counter(tiles.values())
    print(f"{'group':<10}{'places':>7}{'tiles':>8}{'covered':>9}{'MB in the bundle':>18}")
    for g in ("towns", "airports", "routes", "main", "wide"):
        rs = [r for r in rows if r[0] == g]
        if rs:
            print(f"{g:<10}{sum(r[3] > 0 for r in rs):>4}/{len(rs):<3}{count[g]:>7}{sum(r[3] for r in rs) / max(1, sum(r[4] for r in rs)):>9.0%}{count[g] * TILE_BYTES[g] / 1e6:>14.1f}")
    for g, name, new, have, of in rows:
        if g in ("routes", "airports", "wide", "main") and of:
            print(f"   {g:<9} {name:<28}{have:>6} of {of:<6}{have / max(1, of):>5.0%}")
    ws, left = [], dict.fromkeys(missing)
    for part in parts or [missing]:
        ws += windows([t for t in part if t in left])
        for t in part:
            left.pop(t, None)
    blocks = {(i // SIDE, j // SIDE) for i, j in tiles}
    print(f"total: {len(tiles)} tiles in {len(blocks)} files, ~{sum(count[g] * TILE_BYTES[g] for g in count) / 1e6:.1f} MB in the bundle")
    print(f"to fetch: {len(missing)} tiles in {len(ws)} requests, ~{len(missing) * WIRE_BYTES / 1e6:.0f} MB on the wire "
          f"(~{sum(((w * 128 + 1) * (h * 128 + 1)) * 4 + 5000 for _, _, w, h in ws) / 1e6:.0f} MB unpacked), ~{len(ws) * (pause + WINDOW_S) / 3600:.1f} h", flush=True)
    return ws


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--data", default="", help="the bundle whose global/ and roads/ name the roads (default: --out)")
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--plan", action="store_true", help="print sizes only")
    ap.add_argument("--pilot", action="store_true")
    ap.add_argument("--wide", action="store_true", help="what the game asks for on the tourist routes and --out does not have")
    ap.add_argument("--main", action="store_true", help="what --out does not have along all motorways and trunk roads")
    ap.add_argument("--budget-mb", type=float, default=60)
    ap.add_argument("--fetch-mb", type=float, default=2000, help="most MB to download for the whole list (the owner's yes, 2026-12-22)")
    ap.add_argument("--max-mb", type=float, default=0, help="stop after this many MB on the wire (needed to download)")
    ap.add_argument("--pause", type=float, default=1.0)
    a = ap.parse_args()
    a.data = a.data or a.out
    roads = Roads(a.data)
    more_of = a.wide or a.main   # adds to --out
    groups = wide_groups(a, roads) if a.wide else main_groups(a, roads) if a.main else tile_groups(a)
    if not a.pilot and not more_of:
        groups = [(g, name, roads.drivable(ts)) for g, name, ts in groups]
    more = None if a.pilot or more_of else lambda: [("main", "motorway and trunk", along(roads.main(), BAND))]
    tiles, rows = take(groups, a.budget_mb * 1e6, more, int(a.fetch_mb * 1e6 / WIRE_BYTES))
    have = kept(a.raw)
    ws = report(tiles, rows, [t for t in tiles if t not in have], a.pause, [ts for _, _, ts in groups] if more_of else None)
    if a.plan:
        return
    cap, wire, t0 = a.max_mb * 1e6, 0, time.time()
    os.makedirs(os.path.join(a.raw, "dtm2"), exist_ok=True)
    try:
        for n, win in enumerate(ws):
            size = ((win[2] * 128 + 1) * (win[3] * 128 + 1)) * 4 + 5000   # never more than this on the wire
            if wire + size > cap:
                raise Stop(f"byte cap: {wire / 1e6:.1f} MB fetched, the next window may be {size / 1e6:.1f} MB, --max-mb {a.max_mb:g}")
            wire += fetch(win, os.path.join(a.raw, "dtm2", f"{win[0]}_{win[1]}_{win[2]}x{win[3]}.nc.gz"), cap - wire)
            if n % 20 == 0:
                print(f"{n + 1}/{len(ws)} windows, {wire / 1e6:.1f} MB, {time.time() - t0:.0f} s", flush=True)
            time.sleep(a.pause)
    except Stop as e:
        print(f"STOPPED: {e}. What is on disk is baked; run again for the rest.")
    print(f"fetched {wire / 1e6:.1f} MB in {time.time() - t0:.0f} s")

    have = kept(a.raw)
    files = collections.defaultdict(list)
    for t in tiles:
        if t in have:
            files[have[t]].append(t)
    heights = collections.defaultdict(dict)   # block: {tile: mm}
    for f, (i0, j0, w, h) in {have[t] for t in tiles if t in have}:
        v = np.round(read_nc(gzip.open(f).read(), w * 128 + 1, h * 128 + 1) * 1000).astype(np.int64)
        for i, j in files[(f, (i0, j0, w, h))]:
            r, c = (j - j0) * 128, (i - i0) * 128
            heights[(i // SIDE, j // SIDE)][(i, j)] = v[r:r + N, c:c + N]
    if more_of:
        void = {t for ts in heights.values() for t in no_ground(a.data, ts)}
        print(f"not baked, no 1 m ground there: {len(void)} tiles {sorted(void)[:5]}")
        heights = {b: {t: mm for t, mm in ts.items() if t not in void} for b, ts in heights.items()}
        heights = {b: ts for b, ts in heights.items() if ts}
    packed, sizes = {}, collections.defaultdict(list)
    for (bi, bj), ts in sorted(heights.items()):
        tol = road_tolerance(roads.near_block(bi, bj), bi, bj)
        packed[(bi, bj)] = {}
        for (i, j), mm in ts.items():
            r, c = (j - bj * SIDE) * 128, (i - bi * SIDE) * 128
            data = encode_tile(mm, tol[r:r + N + LATTICE, c:c + N + LATTICE])
            packed[(bi, bj)][(j % SIDE, i % SIDE)] = data
            sizes[tiles[(i, j)]].append(len(data))
    out = os.path.join(a.out, "fine")
    os.makedirs(out, exist_ok=True)
    total = 0
    for (bi, bj), ts in packed.items():
        path = os.path.join(out, f"{bi}_{bj}.gtfn")
        if os.path.exists(path):   # an earlier run's other tiles stay
            ts = {**decode_block(open(path, "rb").read()), **ts}
        data = encode_block(ts)
        with open(path + ".tmp", "wb") as f:
            f.write(data)
        os.replace(path + ".tmp", path)
        total += len(data)
    for g, s in sizes.items():
        print(f"{g}: {len(s)} tiles, {np.mean(s) / 1000:.1f} kB mean, {np.percentile(s, 90) / 1000:.1f} kB p90")
    print(f"fine: {sum(map(len, sizes.values()))} tiles in {len(packed)} files, {total / 1e6:.2f} MB")


def self_test():
    # Two tiles side by side with a road through both: the shared edge is the same to the millimetre, the road within 10 cm, the far side coarse.
    y, x = np.mgrid[0:N, 0:2 * N - 1]
    h = np.round((300 + 25 * np.sin(x / 11.0) * np.cos(y / 9.0) + np.random.default_rng(2).normal(0, 0.4, x.shape)) * 1000).astype(np.int64)
    tol = road_tolerance([np.array([(-100.0, 60.0), (700.0, 60.0)])], 0, 0)
    ts = {(0, k): encode_tile(h[:, 128 * k:128 * k + N], tol[:N + LATTICE, 128 * k:128 * k + N + LATTICE]) for k in (0, 1)}
    ts[(7, 7)] = encode_tile(h[:, :N] * 0, tol[:N + LATTICE, :N + LATTICE])
    back = decode_block(encode_block(ts))
    assert back == ts
    a, b = decode_tile(back[(0, 0)]), decode_tile(back[(0, 1)])
    assert np.array_equal(a[:, -1], b[:, 0]), "the shared edge"
    assert np.array_equal(gtad.double(a)[:, -1], gtad.double(b)[:, 0]), "at 1 m too"
    beside = np.abs(np.arange(N) * STEP - 60) <= NEAR_M
    assert np.abs(a - h[:, :N])[beside].max() <= NEAR_TOL and np.abs(a - h[:, :N])[-1].max() > 1000 and not decode_tile(back[(7, 7)]).any()
    tiles = [(8, 8), (9, 8), (8, 9), (9, 9), (9, 10), (16, 8), (-1, 8)]
    ws = windows(tiles)
    cover = [(i + a, j + b) for i, j, w, h in ws for a in range(w) for b in range(h)]
    assert sorted(cover) == sorted(tiles) and len(ws) == 4, ws
    assert all(i // 8 == (i + w - 1) // 8 and j // 8 == (j + h - 1) // 8 for i, j, w, h in ws)
    assert set(near(128, 128, 100)) == {(0, 0)} and set(along([[(128, 128), (400, 128)]], 100)) == {(0, 0), (1, 0)} and len(near(256, 256, 10)) == 4
    assert set(along([[(128, 128), (129, 128)]], 300)) == {(i, j) for i in range(-1, 2) for j in range(-1, 2)}
    road = [np.array([(128.0, 128.0), (9000.0, 128.0)])]
    assert set(held([[(4000, 128), (4060, 128)]], road)) == {(i, 0) for i in range(12, 19)}, "a road through one row of tiles: 3895 - 583 - 100 m to 4165 + 587 + 100 m"
    assert no_ground("/nonexistent", {(0, 0): h[:, :N] * 0}) == set(), "open sea has ground: 0 m"
    got, rows = take([("towns", "a", [(0, 0), (1, 0)]), ("routes", "b", [(1, 0), (2, 0), (3, 0)])], 2 * TILE_BYTES["towns"] + TILE_BYTES["routes"])
    assert list(got) == [(0, 0), (1, 0), (2, 0)] and rows[1][2:] == (1, 2, 3)
    print("bake_fine ok")


if __name__ == "__main__":
    self_test() if "--self-test" in sys.argv else main()
