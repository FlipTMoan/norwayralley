#!/usr/bin/env python3
"""
Makes a baked bundle smaller without changing what the game reads: osm/, nvdb/ and roads/ are rewritten in place, still GTND version 2, so
today's game and the build before it read the result as it is (2026-12-23; GitHub Pages holds 1 GB and the bundle had 944 MB of it).
Run it LAST, after every other bake script (bake_houses.py included), on a copy of the bundle:

    cp -al ~/rally-bake/work/rel5-data ~/rally-bake/work/slim-data
    python3 -I bake/slim_bundle.py --out ~/rally-bake/work/slim-data [--jobs 2]
    python3 -I bake/verify_slim.py --before ~/rally-bake/work/rel5-data --after ~/rally-bake/work/slim-data

A hard link is never written through (every file is written beside its place and renamed over it), so the bundle the copy was made from stays
as it was. A second run changes nothing; after a run that was stopped half way, start from a fresh copy (the cells written first may
have cut a river from another copy of its line than the rest would, a step of up to 0.4 m). It ends with bake_global.slim_only: cell
lists, dictionaries, stamps, manifest.json and manifest.bin.

What it does (MB saved on the live bundle of 2026-12-22, osm + nvdb + roads 459.4 MB; bake/README.md "Slimming"):
  1. NVDB types no code reads (DROPPED_TYPES) are left out: markings, curvature, bridges, sidewalks, shelters, quays, tunnel points and the
     per-cell place names (global/global.gtnd keeps those).                                                                        46 MB
  2. What the parsers skip is left out: tags, relations and location values without a reader (DROPPED_TAGS, RELATIONS), the holes of
     lakes and land cover (OverpassSource.RingsOf takes outer rings only), NVDB objects the parser answers null for.       15 MB
  3. The objects of a cell are sorted by id: ids and neighbouring objects get small deltas (the reader sorts by id anyway).         13 MB
  4. Waterways, speed limits (105) and surfaces (241) are cut at the cell edges. Before, a line was stored whole in every cell it
     touches. Every cell computes the same cuts from the same whole line, so the pieces share their end point exactly.             21 MB
     The pieces are numbered in the order of the file, from CUT_ID on: the game takes no id of these three.
  5. libdeflate (level 12) packs the same deflate format about 2 % smaller than zlib. Without the library: zlib level 9.             6 MB
Two faults of the data are put right on the way:
  - The game reads an NVDB line only as LINESTRING. Objects of several parts (MULTILINESTRING) of the types in SPLIT_TYPES become one
    object per part: 10,434 speed limits on 9,745 km of road were missing in the game. Parts that follow each other end to start are
    joined. Not split: 86 lit stretches (see DROPPED_MULTI) and 241 on foot and cycle paths.
  - A lake tagged landuse=reservoir or basin besides natural=water was read as land use and not drawn (LAKE_LANDUSE): that tag goes.

The buildings' layers keep every object, id, tag and ring (the other bake scripts measure them): osmh (heights) and osmt (types) are keyed
by the ids of osmb and pass through byte for byte, only packed anew. Roads keep every point, id and tag (junctions are found by equal points); they are only sorted.
"""
import argparse, collections, ctypes, ctypes.util, glob, json, os, sys, time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

VERSION = 1
GROUPS = ("osm", "nvdb", "roads")
CELL = 8192
# No caller asks the bundle for these (NvdbObjects in unity/Assets/_Rally/Runtime, 2026-12-23): 25 shelters, 48 sidewalks, 60 bridges, 64 ferry
# quays, 99 / 519 markings, 343 place names (read from global.gtnd), 581 tunnels, 639 / 640 / 825 curvature and gradient. Kept though
# unread: 47 lay-bys, 103 speed bumps, 174 crossings (tasks/plan_20261212_traffic.md). The downloads stay in raw/: a type that gets a reader
# is taken off this list and baked again.
DROPPED_TYPES = (25, 48, 60, 64, 99, 343, 519, 581, 639, 640, 825)
DROPPED_LAYERS = {f"nvdb{t}" for t in DROPPED_TYPES}
# Properties without a reader, per layer. (838's 9800 and 583's 5556 are read only where the paved width is missing: see filter_nvdb.)
DROPPED_TAGS = {
    "osmw": {"name", "layer", "intermittent", "type", "wetland"},
    "osml": {"name", "layer", "type", "wetland", "start_date", "height"},
    "nvdb105": {"_tg", "_al"}, "nvdb241": {"_tg", "_al"}, "nvdb291": {"_dir", "10412", "10413"},
}
# The relations that are read, per layer: {(side 0 foreldre / 1 barn, type)}. Layers not named here keep theirs.
RELATIONS = {"nvdb181": {(0, 87)}, "nvdb89": {(1, 90)}, "nvdb90": {(0, 89)}, "nvdb91": {(0, 90)}, "nvdb162": {(0, 823)},
             "nvdb67": set(), "nvdb69": set(), "nvdb86": set(), "nvdb87": set(), "nvdb823": set()}
OUTER_ONLY = {"osml", "osmw"}
CUT = {"osmw", "nvdb105", "nvdb241"}          # lines cut at the cell edges and renumbered
SPLIT_TYPES = {"nvdb105", "nvdb241", "nvdb838", "nvdb583", "nvdb291"}
# Lit stretches in several parts: LightPlacement.Place starts a post at the start of every line and does not keep the made-up posts of two
# lines apart; in a sample of about 600 cells 57 of the 1 296 posts of such parts would stand within 15 m of another line's (no duplicate
# lights, owner). The game reads none of these objects today; left out until it keeps the posts apart, then move 86 to SPLIT_TYPES.
DROPPED_MULTI = {"nvdb86"}
READS_LINES = SPLIT_TYPES | DROPPED_MULTI
LAKE_LANDUSE = {"reservoir", "basin"}
UNTOUCHED = {"osmh", "osmt"}
CUT_ID = 1 << 43          # ids of cut pieces: CUT_ID + (cell number << 20) + k. Above every OSM and NVDB id, exact in a double.
SPLIT_ID = 1 << 41        # ids of the parts of a split object that is not cut: SPLIT_ID + id * 256 + part
MIN_PIECE_M = 3.0         # a line passes less than this through a cell: that piece stays with the one before it


# ---- packing ------------------------------------------------------------------------------------------------------------------------

def packer():
    """(function raw → deflate-raw bytes, its name): libdeflate level 12 where the library is installed, else zlib level 9."""
    path = ctypes.util.find_library("deflate")
    try:
        lib = ctypes.CDLL(path) if path else None
    except OSError:
        lib = None
    if lib is None:
        return gtnd.deflate, "zlib 9 (libdeflate not found: about 2 % larger)"
    lib.libdeflate_alloc_compressor.restype = ctypes.c_void_p
    lib.libdeflate_alloc_compressor.argtypes = [ctypes.c_int]
    lib.libdeflate_deflate_compress.restype = ctypes.c_size_t
    lib.libdeflate_deflate_compress.argtypes = [ctypes.c_void_p, ctypes.c_char_p, ctypes.c_size_t, ctypes.c_void_p, ctypes.c_size_t]
    c = lib.libdeflate_alloc_compressor(12)

    def pack(raw):
        room = ctypes.create_string_buffer(len(raw) + len(raw) // 8 + 256)
        n = lib.libdeflate_deflate_compress(c, raw, len(raw), room, len(room))
        if not n:
            raise RuntimeError("libdeflate: no room")
        return room.raw[:n]
    return pack, "libdeflate 12"


# ---- varints, whole arrays at once (gtnd.py's _uvar / _svar) --------------------------------------------------------------------------

def get_uvars(b):
    """Every uvarint of the bytes, uint64."""
    a = np.frombuffer(b, np.uint8)
    ends = np.flatnonzero(a < 128)
    if not len(ends):
        return np.zeros(0, np.uint64)
    starts = np.concatenate([[0], ends[:-1] + 1])
    size = ends - starts + 1
    v = (a[starts] & 127).astype(np.uint64)
    for k in range(1, int(size.max())):
        m = np.flatnonzero(size > k)
        v[m] |= (a[starts[m] + k] & 127).astype(np.uint64) << np.uint64(7 * k)
    return v


def put_uvars(v):
    v = np.asarray(v).astype(np.uint64)
    if not len(v):
        return b""
    size = np.ones(len(v), np.int64)
    for k in range(1, 10):
        m = v >= np.uint64(1) << np.uint64(7 * k)
        if not m.any():
            break
        size += m
    at = np.concatenate([[0], np.cumsum(size)])
    out = np.zeros(at[-1], np.uint8)
    for k in range(int(size.max())):
        m = np.flatnonzero(size > k)
        out[at[m] + k] = ((v[m] >> np.uint64(7 * k)) & np.uint64(127)).astype(np.uint8) | np.where(size[m] > k + 1, 128, 0).astype(np.uint8)
    return out.tobytes()


def get_deltas(b):
    """The running sum of zigzag deltas."""
    u = get_uvars(b)
    return np.cumsum((u >> np.uint64(1)).astype(np.int64) ^ -(u & np.uint64(1)).astype(np.int64))


def put_deltas(v):
    d = np.diff(np.asarray(v, np.int64), prepend=0)
    return put_uvars((d << 1) ^ (d >> 63))


# ---- a layer as arrays -----------------------------------------------------------------------------------------------------------------

def ragged(starts, counts):
    """The indexes starts[0] .. +counts[0], starts[1] .. +counts[1], … one after the other."""
    counts = np.asarray(counts, np.int64)
    ends = np.cumsum(counts)
    return np.arange(ends[-1] if len(ends) else 0) + np.repeat(np.asarray(starts, np.int64) - (ends - counts), counts)


class Layer:
    """
    One GTND layer (gtnd.py) as arrays. Per object: id, kind (the gtype byte), parts (their number), columns {property: codes},
    rels / extra (their bytes, None when no object has any). Per part: role, points (their number). Per point: x, y (quantized, from the
    origin), z (0 for the points of an object without heights; None when the layer has none).
    """

    def __init__(self, raw, dicts):
        r = gtnd._Reader(raw)
        sec = [r.bytes(r.uvar()) for _ in range(10)]
        h = self.header = json.loads(sec[0])
        self.gdict = dicts.get(h.get("gdict")) or {}
        self.id = get_deltas(sec[1])
        self.kind = np.frombuffer(sec[2], np.uint8)
        n = len(self.id)
        assert n == h["count"] == len(self.kind)
        self.parts, self.role, self.points = self._parts(sec[3])
        self.x, self.y = get_deltas(sec[4]), get_deltas(sec[5])
        assert len(self.x) == len(self.y) == self.points.sum()
        self.z = None
        if h["zq"]:
            self.z = np.zeros(len(self.x), np.int64)
            self.z[self._has_height()] = get_deltas(sec[6])
        codes = get_uvars(sec[7]).astype(np.int64).reshape(len(h["props"]), n)
        self.columns = {p: codes[k] for k, p in enumerate(h["props"])}
        self.local = {p: h["local"].get(p, []) for p in h["props"]}
        self.rels = self._slices(sec[8], n, self._rel_end)
        self.extra = self._slices(sec[9], n, self._extra_end)

    def _parts(self, b):
        """Objects of several parts and rings with a role byte make the section's layout depend on what was read before: a plain loop."""
        v, i = get_uvars(b).tolist(), 0            # a role is 0 or 1: one byte, a varint of its own
        parts, role, points = [], [], []
        for roled in np.isin(self.kind & 0x7F, gtnd.ROLED).tolist():
            c = v[i]
            i += 1
            parts.append(c)
            for _ in range(c):
                if roled:
                    role.append(v[i])
                    i += 1
                else:
                    role.append(0)
                points.append(v[i])
                i += 1
        assert i == len(v)
        return np.array(parts, np.int64), np.array(role, np.uint8), np.array(points, np.int64)

    @staticmethod
    def _rel_end(r):
        for _ in range(r.uvar()):
            r.byte(), r.uvar()
            for _ in range(r.uvar()):
                r.uvar()

    @staticmethod
    def _extra_end(r):
        r.bytes(r.uvar())

    @staticmethod
    def _slices(b, n, skip):
        if len(b) == n and not any(b):
            return None
        r, out = gtnd._Reader(b), []
        for _ in range(n):
            i = r.i
            skip(r)
            out.append(bytes(b[i:r.i]))
        assert r.i == len(b)
        return out

    def __len__(self):
        return len(self.id)

    def gtype(self):
        return self.kind & 0x7F

    def owner(self):
        """The object of each part."""
        return np.repeat(np.arange(len(self)), self.parts)

    def _has_height(self):
        return np.repeat(((self.kind & gtnd.NO_Z) == 0)[self.owner()], self.points)

    def values(self, prop):
        """The property's value per object (None: absent)."""
        if prop not in self.columns:
            return [None] * len(self)
        g, loc = self.gdict.get(prop, []), self.local[prop]
        return [None if c == 0 else g[c - 1] if c <= len(g) else loc[c - 1 - len(g)] for c in self.columns[prop].tolist()]

    def take(self, objects):
        """Only these objects, in this order."""
        objects = np.asarray(objects, np.int64)
        first = np.cumsum(self.parts) - self.parts
        parts = ragged(first[objects], self.parts[objects])
        self.id, self.kind, self.parts = self.id[objects], self.kind[objects], self.parts[objects]
        self.columns = {p: c[objects] for p, c in self.columns.items()}
        self.rels, self.extra = ([v[k] for k in objects] if v else None for v in (self.rels, self.extra))
        self._take_parts(parts)

    def _take_parts(self, parts):
        first = np.cumsum(self.points) - self.points
        at = ragged(first[parts], self.points[parts])
        self.role, self.points, self.x, self.y = self.role[parts], self.points[parts], self.x[at], self.y[at]
        if self.z is not None:
            self.z = self.z[at]

    def drop_parts(self, keep):
        owner = self.owner()[keep]
        self._take_parts(np.flatnonzero(keep))
        self.parts = np.bincount(owner, minlength=len(self))

    def sort(self):
        if (np.diff(self.id) < 0).any():
            self.take(np.argsort(self.id, kind="stable"))

    def encode(self):
        """The raw bytes, as gtnd.encode_layer lays them out."""
        columns, local = {}, {}
        for p, c in self.columns.items():
            if not c.any():
                continue                                  # no object left with it
            own = c > len(self.gdict.get(p, []))          # values of the cell's own list: numbered again as they come
            if own.any():
                g = len(self.gdict.get(p, []))
                used, first, back = np.unique(c[own], return_index=True, return_inverse=True)
                rank = np.empty(len(used), np.int64)
                rank[np.argsort(first)] = np.arange(len(used))
                c = c.copy()
                c[own] = g + 1 + rank[back]
                local[p] = [self.local[p][int(used[k]) - 1 - g] for k in np.argsort(first)]
            columns[p] = c
        h = dict(self.header, count=len(self), props=list(columns), local=local)
        counts = []
        roled = np.isin(self.gtype(), gtnd.ROLED).tolist()
        role, points, k = self.role.tolist(), self.points.tolist(), 0
        for r, c in zip(roled, self.parts.tolist()):
            counts.append(c)
            for _ in range(c):
                if r:
                    counts.append(role[k])
                counts.append(points[k])
                k += 1
        none = bytes(len(self))
        sec = [json.dumps(h, ensure_ascii=False, separators=(",", ":")).encode(), put_deltas(self.id), self.kind.tobytes(),
               put_uvars(np.array(counts, np.int64)), put_deltas(self.x), put_deltas(self.y),
               put_deltas(self.z[self._has_height()]) if self.z is not None else b"",
               put_uvars(np.concatenate(list(columns.values()))) if columns else b"",
               b"".join(self.rels) if self.rels else none, b"".join(self.extra) if self.extra else none]
        out = bytearray()
        for s in sec:
            gtnd._uvar(len(s), out)
            out += s
        return bytes(out)


# ---- what the game does not read -------------------------------------------------------------------------------------------------------

def keep_relations(layer, wanted):
    if not layer.rels:
        return
    out = []
    for b in layer.rels:
        r, groups = gtnd._Reader(b), []
        for _ in range(r.uvar()):
            i = r.i
            side, t = r.byte(), r.uvar()
            for _ in range(r.uvar()):
                r.uvar()
            if (side, t) in wanted:
                groups.append(b[i:r.i])
        n = bytearray()
        gtnd._uvar(len(groups), n)
        out.append(bytes(n) + b"".join(groups))
    layer.rels = out if any(b != b"\0" for b in out) else None


def number(v):
    try:
        return float(v)
    except (TypeError, ValueError):
        return float("nan")


def filter_nvdb(name, layer):
    """NVDB objects the parser answers null for (NvdbSource.Parse…): no value, a width out of range, a width on a foot or cycle path,
    a polygon where a line is read. Lines of several parts pass: split_parts."""
    line, multi = layer.gtype() == gtnd.LINESTRING, layer.gtype() == gtnd.MULTILINESTRING
    path = np.array([v == "G" for v in layer.values("_tg")], bool)
    if name not in SPLIT_TYPES:
        multi &= False
    if name == "nvdb241":                   # a road would take the surface of the path beside it
        multi &= ~path
    keep = line | multi
    if name == "nvdb241":                   # ParseRoadSurface: no Massetype, no line
        keep &= np.array([bool(v) for v in layer.values("1216")], bool)
    if name == "nvdb105":                   # ParseSpeedLimit
        keep &= np.array([number(v) == number(v) for v in layer.values("2021")], bool)
    if name in ("nvdb838", "nvdb583"):      # ParseRoadWidth: the paved width, else the carriageway + 0.5 m; 2-40 m
        a, b = ("9537", "9800") if name == "nvdb838" else ("5555", "5556")
        paved, way = (np.array([number(v) for v in layer.values(p)]) for p in (a, b))
        ask = ~(paved > 0)
        w = np.where(ask, np.where(way > 0, way + 0.5, np.nan), paved)
        with np.errstate(invalid="ignore"):
            keep &= (w >= 2) & (w <= 40) & ~path
        if b in layer.columns:
            layer.columns[b] = np.where(ask, layer.columns[b], 0)
    if not keep.all():
        layer.take(np.flatnonzero(keep))


def drop_reservoir_tag(layer):
    """landuse=reservoir / basin on natural=water: OverpassSource.Parse takes landuse first, a kind it does not draw. Returns how many."""
    if "landuse" not in layer.columns or "natural" not in layer.columns:
        return 0
    hit = np.array([u in LAKE_LANDUSE and k == "water" for u, k in zip(layer.values("landuse"), layer.values("natural"))], bool)
    layer.columns["landuse"] = np.where(hit, 0, layer.columns["landuse"])
    return int(hit.sum())


# ---- lines ------------------------------------------------------------------------------------------------------------------------------

def lines_of(layer, only=None):
    """[(object, x, y)] of the parts of the objects (all, or where only is True)."""
    first = np.cumsum(layer.points) - layer.points
    out = []
    for p, k in enumerate(layer.owner().tolist()):
        if only is None or only[k]:
            out.append((k, layer.x[first[p]:first[p] + layer.points[p]], layer.y[first[p]:first[p] + layer.points[p]]))
    return out


def join_parts(parts):
    """
    The parts [(x, y)] of one object, those that follow each other joined: one part's end is the next one's start and nothing else of the
    object ends there. Never turned round: a width line's direction is read (RoadWidths.SplitLines).
    """
    heads, ends = {}, collections.Counter()
    for k, (x, y) in enumerate(parts):
        heads[(int(x[0]), int(y[0]))] = k
        ends[(int(x[0]), int(y[0]))] += 1
        ends[(int(x[-1]), int(y[-1]))] += 1
    follows = {}
    for k, (x, y) in enumerate(parts):
        e = (int(x[-1]), int(y[-1]))
        if ends[e] == 2 and heads.get(e, k) != k:
            follows[k] = heads[e]
    out, done = [], set()
    starts = [k for k in range(len(parts)) if k not in follows.values()] + list(range(len(parts)))   # then what is left: closed rounds
    for k in starts:
        xs, ys = [], []
        while k is not None and k not in done:
            done.add(k)
            x, y = parts[k]
            xs.append(x[1:] if xs else x)
            ys.append(y[1:] if ys else y)
            k = follows.get(k)
        if xs:
            out.append((np.concatenate(xs), np.concatenate(ys)))
    return out


def set_lines(layer, pieces, ids):
    """The layer's objects replaced by one LINESTRING per piece [(source object, x, y)], with these ids."""
    src = np.array([p[0] for p in pieces], np.int64)
    layer.columns = {p: c[src] for p, c in layer.columns.items()}
    layer.rels, layer.extra = ([v[k] for k in src] if v else None for v in (layer.rels, layer.extra))
    layer.kind = (layer.kind[src] & gtnd.NO_Z) | gtnd.LINESTRING
    layer.id = np.asarray(ids, np.int64)
    layer.parts, layer.role = np.ones(len(src), np.int64), np.zeros(len(src), np.uint8)
    layer.points = np.array([len(p[1]) for p in pieces], np.int64)
    empty = np.zeros(0, np.int64)
    layer.x, layer.y = (np.concatenate([p[k] for p in pieces]) if pieces else empty for k in (1, 2))


def split_parts(layer, i, j):
    """Objects of several parts → one object per part (join_parts), in the cells whose box the part touches."""
    multi = layer.gtype() == gtnd.MULTILINESTRING
    if not multi.any():
        return
    assert layer.z is None
    by = collections.defaultdict(list)
    for k, x, y in lines_of(layer):
        by[k].append((x, y))
    pieces, ids = [], []
    size = CELL / layer.header["q"]
    for k in range(len(layer)):
        if not multi[k]:
            pieces.append((k, *by[k][0]))
            ids.append(int(layer.id[k]))
            continue
        parts = join_parts(by[k])
        assert len(parts) <= 256
        for n, (x, y) in enumerate(parts):
            if len(x) >= 2 and x.max() >= 0 and y.max() >= 0 and x.min() <= size and y.min() <= size:
                pieces.append((k, x, y))
                ids.append(SPLIT_ID + int(layer.id[k]) * 256 + n)
    set_lines(layer, pieces, ids)


_T = {}


def projection():
    if not _T:
        from pyproj import Transformer
        _T["to"], _T["back"] = (Transformer.from_crs(a, b, always_xy=True) for a, b in (("EPSG:4326", "EPSG:25833"), ("EPSG:25833", "EPSG:4326")))
    return _T["to"], _T["back"]


def cell_pieces(e, n):
    """
    A line (EPSG:25833) cut where it crosses the cell grid: [((i, j), from, to)], positions as point index + fraction. A stretch shorter
    than MIN_PIECE_M stays with the one before it (the first: with the next): no cut lies near the line's own end, where the game looks for
    the limit that follows (SignPlacement.SpeedChangePlates), and a line running along the grid is not chopped up.
    """
    ci, cj = np.floor(e / CELL).astype(int), np.floor(n / CELL).astype(int)
    cuts = [0.0]
    for s in np.flatnonzero((np.diff(ci) != 0) | (np.diff(cj) != 0)).tolist():
        ts = set()
        for v, c in ((e, ci), (n, cj)):
            for g in range(min(c[s], c[s + 1]) + 1, max(c[s], c[s + 1]) + 1):
                ts.add(float((g * CELL - v[s]) / (v[s + 1] - v[s])))
        cuts += [s + min(max(t, 0.0), 1.0) for t in sorted(ts)]
    cuts.append(len(e) - 1.0)
    at = np.concatenate([[0], np.cumsum(np.hypot(np.diff(e), np.diff(n)))])
    index = np.arange(len(e))
    runs = []
    for a, b in zip(cuts, cuts[1:]):
        length = np.interp(b, index, at) - np.interp(a, index, at)
        m = (a + min(b, np.floor(a) + 1)) / 2          # a place inside the run, on its first segment
        cell = (int(np.floor(np.interp(m, index, e) / CELL)), int(np.floor(np.interp(m, index, n) / CELL)))
        if runs and (length < MIN_PIECE_M or runs[-1][0] == cell or runs[-1][3] < MIN_PIECE_M):
            c, a0, _, l0 = runs[-1]
            runs[-1] = (cell if l0 < MIN_PIECE_M <= length else c, a0, b, l0 + length)
        else:
            runs.append((cell, a, b, length))
    return [r[:3] for r in runs]


def country_metres(layer):
    """(x, y on the whole country's quantized grid, E, N) of the layer's points: the same numbers whichever cell a point is read from."""
    q = layer.header["q"]
    x, y = (v + round(o / q) for v, o in zip((layer.x, layer.y), layer.header["origin"]))
    e, n = projection()[0].transform(x * q, y * q) if layer.header["crs"] == "4326" else (x * q, y * q)
    return x, y, np.asarray(e), np.asarray(n)


def long_rivers(path):
    """[(way id, x, y)] on the country's grid: the waterways of a cell that reach out of it, still uncut."""
    raw = gtnd.read_cell(open(path, "rb").read()).get("osmw")
    if raw is None:
        return []
    layer = Layer(raw, {})
    line = (layer.gtype() == gtnd.LINESTRING) & (layer.id < CUT_ID)
    if not line.any():
        return []
    x, y, e, n = country_metres(layer)
    last = np.cumsum(layer.points)
    out = []
    for p, k in enumerate(layer.owner().tolist()):
        s = slice(last[p] - layer.points[p], last[p])
        if line[k] and any(v[s].min() // CELL != v[s].max() // CELL for v in (e, n)):
            out.append((int(layer.id[k]), x[s], y[s]))
    return out


def cut_lines(layer, i, j, one_copy=None):
    """
    The layer's lines cut at the cell grid, the pieces of this cell kept and numbered from CUT_ID on, after the areas. All coordinates
    are taken on the whole country's quantized grid, so the cells a line passes, each with its own copy of it, all cut it alike.
    one_copy {id: (x, y)}: a line's points for every cell alike. bake_osm.py rounds from each cell's own corner, so the copies of one river
    differ by a step (0.2-0.4 m) at the points that lie half way between two; NVDB's corners are whole steps apart, its copies are equal.
    """
    line = layer.gtype() == gtnd.LINESTRING
    if not line.any() or layer.id.max() >= CUT_ID:
        return                                                  # nothing to cut, or cut in an earlier run
    assert layer.z is None and not layer.rels and not layer.extra
    q, degrees = layer.header["q"], layer.header["crs"] == "4326"
    ox, oy = (round(v / q) for v in layer.header["origin"])
    here, areas = (i, j), np.flatnonzero(~line)
    first = np.cumsum(layer.points) - layer.points
    if one_copy:
        layer.x, layer.y = layer.x.copy(), layer.y.copy()
        for p, k in enumerate(layer.owner().tolist()):
            if line[k] and int(layer.id[k]) in one_copy:
                s, (x, y) = slice(first[p], first[p] + layer.points[p]), one_copy[int(layer.id[k])]
                assert len(x) == layer.points[p]
                layer.x[s], layer.y[s] = x - ox, y - oy
    _, _, e, n = country_metres(layer)
    pieces = []
    for p, k in enumerate(layer.owner().tolist()):
        if not line[k]:
            continue
        s = slice(first[p], first[p] + layer.points[p])
        x, y, le, ln = layer.x[s], layer.y[s], e[s], n[s]
        lo, hi = (le.min() // CELL, ln.min() // CELL), (le.max() // CELL, ln.max() // CELL)
        if lo == hi:
            if lo == here:
                pieces.append((k, x, y))
            continue
        for cell, a, b in cell_pieces(le, ln):
            if cell != here:
                continue
            inner = np.arange(int(np.floor(a)) + 1, int(np.ceil(b)))
            ends = np.array([a, b])
            index = np.arange(len(le))
            ce, cn = np.interp(ends, index, le), np.interp(ends, index, ln)
            if degrees:
                ce, cn = projection()[1].transform(ce, cn)
            cx, cy = np.round(np.asarray(ce) / q).astype(np.int64) - ox, np.round(np.asarray(cn) / q).astype(np.int64) - oy
            for t, v in enumerate((a, b)):                     # the line's own point where the cut is at one
                if v == int(v):
                    cx[t], cy[t] = x[int(v)], y[int(v)]
            px, py = np.concatenate([cx[:1], x[inner], cx[1:]]), np.concatenate([cy[:1], y[inner], cy[1:]])
            new = np.concatenate([[True], (np.diff(px) != 0) | (np.diff(py) != 0)])
            if new.sum() >= 2:
                pieces.append((k, px[new], py[new]))
    base = CUT_ID + (((i + 2048) * 4096 + j) << 20)
    assert 0 <= i + 2048 < 4096 and 0 <= j < 4096 and len(pieces) < 1 << 20
    if not len(areas):
        set_lines(layer, pieces, base + np.arange(len(pieces)))
        return
    # Areas and lines in one layer (osmw): the areas as they are, then the lines.
    lines = Layer.__new__(Layer)
    lines.__dict__.update(layer.__dict__)
    set_lines(lines, pieces, base + np.arange(len(pieces)))
    layer.take(areas)
    for v in ("id", "kind", "parts", "role", "points", "x", "y"):
        setattr(layer, v, np.concatenate([getattr(layer, v), getattr(lines, v)]))
    layer.columns = {p: np.concatenate([c, lines.columns[p]]) for p, c in layer.columns.items()}


# ---- a cell, a bundle --------------------------------------------------------------------------------------------------------------------

def slim_layer(name, raw, i, j, dicts, count):
    """The layer's new raw bytes, None when nothing is left of it."""
    if name in DROPPED_LAYERS:
        return None
    if name in UNTOUCHED:
        return raw
    layer = Layer(raw, dicts)
    if name in RELATIONS:
        keep_relations(layer, RELATIONS[name])
    if name == "nvdb823":
        layer.extra = None                                      # the location of a speed camera section: ParseSection reads its line only
    if name in ("osmw", "osml"):
        count["lakes with landuse"] += drop_reservoir_tag(layer)
    if name in READS_LINES:
        count[name + " several parts"] += int((layer.gtype() == gtnd.MULTILINESTRING).sum())
        filter_nvdb(name, layer)
    for p in DROPPED_TAGS.get(name, ()):
        layer.columns.pop(p, None)
    if name in OUTER_ONLY and layer.role.any():
        layer.drop_parts(layer.role == 0)
    layer.sort()
    if name in SPLIT_TYPES:
        split_parts(layer, i, j)
        if name not in CUT:
            layer.sort()
    if name in CUT:
        cut_lines(layer, i, j, _W.get("rivers") if name == "osmw" else None)
    return layer.encode() if len(layer) else None


_W = {}


def start_worker(out, rivers):
    _W["pack"], _ = packer()
    _W["rivers"] = rivers
    _W["dicts"] = {}
    for f in glob.glob(os.path.join(out, "dict", "*.json")):
        _W["dicts"][os.path.basename(f)[:-5]] = json.load(open(f, encoding="utf-8"))


def slim_cell(path):
    """One cell file. (changed, bytes before, bytes after, {layer: (before, after)}, counts)"""
    data = open(path, "rb").read()
    i, j = map(int, os.path.basename(path)[:-5].split("_"))
    before, count, sizes, new = gtnd.read_cell(data), collections.Counter(), {}, []
    for name, raw in before.items():
        out = slim_layer(name, raw, i, j, _W["dicts"], count)
        if out is not None:
            new.append((name, out))
    if not new:
        os.unlink(path)                                         # the manifest's covered list answers for it: nothing there
        return True, len(data), 0, count
    tmp = path + ".slim"
    size = gtnd.write_cell(tmp, new, _W["pack"])
    if new == list(before.items()) and size >= len(data):       # the same content, packed no better: left alone
        os.unlink(tmp)
        return False, len(data), len(data), count
    os.replace(tmp, path)
    return True, len(data), size, count


def own_copy(path):
    """A hard-linked file replaced by a copy of its own."""
    if os.path.exists(path) and os.stat(path).st_nlink > 1:
        data = open(path, "rb").read()
        with open(path + ".slim", "wb") as f:
            f.write(data)
        os.replace(path + ".slim", path)


def slim(out, jobs):
    import bake_global
    t0 = time.time()
    print(f"packing with {packer()[1]}", flush=True)
    for f in [os.path.join(out, "manifest.json"), os.path.join(out, "manifest.bin")] + glob.glob(os.path.join(out, "dict", "*")):
        own_copy(f)
    any_change, count, rivers = False, collections.Counter(), {}
    with ProcessPoolExecutor(jobs) as pool:
        for found in pool.map(long_rivers, sorted(glob.glob(os.path.join(out, "osm", "*.gtnd"))), chunksize=8):
            for way, x, y in found:
                rivers.setdefault(way, (x, y))
    print(f"{len(rivers)} waterways reach over a cell edge, {time.time() - t0:.0f} s", flush=True)
    with ProcessPoolExecutor(jobs, initializer=start_worker, initargs=(out, rivers)) as pool:
        for group in GROUPS:
            files = sorted(glob.glob(os.path.join(out, group, "*.gtnd")))
            changed = gone = a = b = 0
            for n, (ch, x, y, c) in enumerate(pool.map(slim_cell, files, chunksize=8), 1):
                changed, gone, a, b = changed + ch, gone + (y == 0), a + x, b + y
                count.update(c)
                if n % 1000 == 0:
                    print(f"  {group} {n}/{len(files)}, {time.time() - t0:.0f} s", flush=True)
            any_change |= bool(changed)
            print(f"{group}: {a / 1e6:.1f} -> {b / 1e6:.1f} MB, {changed} of {len(files)} cells written, {gone} with nothing left, {time.time() - t0:.0f} s", flush=True)
    for k, v in sorted(count.items()):
        if v:
            print(f"  {k}: {v} (a line in several cells counts in each)")
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    if any_change or m.get("slim") != marker():
        bake_global.slim_only(out)
    else:
        print("nothing changed: the bundle was slim already")


def marker():
    """The manifest's "slim": what verify_bundle.py must not expect to find by id any more."""
    return {"version": VERSION, "dropped": sorted(DROPPED_LAYERS), "read_only": sorted(READS_LINES), "cut": sorted(CUT)}


def self_test():
    v = np.array([0, 1, 127, 128, 300, 1 << 35, (1 << 52) + 5], np.int64)
    assert (get_uvars(put_uvars(v)).astype(np.int64) == v).all() and (get_deltas(put_deltas(v[::-1])) == v[::-1]).all()
    # A layer of every kind of object comes back byte for byte.
    objs = [gtnd.Obj(7, gtnd.POINT, [(0, [(10.0, 20.0, 3.5)])], {"a": "x"}, [(0, 87, [3, 9]), (1, 5, [2])], {"k": 1}),
            gtnd.Obj(-3, gtnd.MULTIPOLYGON, [(0, [(0, 0), (9, 0), (9, 9), (0, 0)]), (1, [(2, 2), (3, 2), (3, 3), (2, 2)])], {"b": 4}),
            gtnd.Obj(5, gtnd.LINESTRING, [(0, [(1, 1, 7.0), (2, 5, 8.0)])], {"a": "z", "b": 4})]
    gd = {"t": {"b": [4]}}
    raw = gtnd.encode_layer(objs, "25833", 0.5, 0.1, (0.0, 0.0), {"type": 1}, gd["t"], "t")
    layer = Layer(raw, gd)
    assert layer.encode() == raw and layer.values("a") == ["x", None, "z"] and layer.values("b") == [None, 4, 4]
    layer.sort()
    assert [o.id for o in gtnd.decode_layer(layer.encode(), gd)[1]] == [-3, 5, 7]
    # Two cells cut one line alike: a corner passed, a step of 1 m over the edge and back, both ends kept.
    x = np.array([8000, 8193, 8100, 8500, 9000, 9000.0])
    y = np.array([100, 100, 100, 8100, 8300, 16384 + 1.0])
    runs = cell_pieces(x, y)
    assert [r[0] for r in runs] == [(0, 0), (1, 0), (1, 1)], runs     # 1 m into the last cell stays with the piece before
    assert runs[0][1] == 0 and runs[-1][2] == 5 and all(a[2] == b[1] for a, b in zip(runs, runs[1:]))
    a = lambda *p: tuple(np.array(v) for v in zip(*p))
    j = join_parts([a((0, 0), (1, 0)), a((5, 5), (6, 5)), a((1, 0), (2, 0)), a((6, 5), (7, 5)), a((6, 5), (6, 9))])
    assert sorted(len(p[0]) for p in j) == [2, 2, 2, 3], "0-1-2 joined; three meet at (6, 5): left apart"
    # Whole layers: a two-part speed limit over a cell edge and a lake with a landuse.
    lim = [gtnd.Obj(100, gtnd.MULTILINESTRING, [(0, [(8000, 50), (8400, 50)]), (0, [(8000, 90), (8000, 200)])], {"2021": 50, "_tg": "K"})]
    got = []
    for i in (0, 1):
        raw = gtnd.encode_layer(lim, "25833", 0.5, 0, (i * CELL, 0), {"type": 105}, {}, None)
        new = slim_layer("nvdb105", raw, i, 0, {}, collections.Counter())
        assert slim_layer("nvdb105", new, i, 0, {}, collections.Counter()) == new, "a second run changes nothing"
        got.append([o.parts[0][1] for o in gtnd.decode_layer(new)[1]])
    assert got == [[[(8000, 50), (8192, 50)], [(8000, 90), (8000, 200)]], [[(8192, 50), (8400, 50)]]], got
    lake = [gtnd.Obj(1, gtnd.RELATION, [(0, [(10, 60), (10.01, 60), (10, 60.01), (10, 60)])], {"natural": "water", "landuse": "reservoir", "name": "X"})]
    new = slim_layer("osmw", gtnd.encode_layer(lake, "4326", 4e-6, 0, (10.0, 60.0), {}, {}, None), 0, 0, {}, collections.Counter())
    assert gtnd.decode_layer(new)[1][0].attrs == {"natural": "water"}
    assert slim_layer("osmh", b"any bytes", 0, 0, {}, None) == b"any bytes" and slim_layer("nvdb99", b"", 0, 0, {}, None) is None
    print("slim_bundle ok")


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("--out", required=True, help="a copy of the bundle (hard links are fine): rewritten in place")
    ap.add_argument("--jobs", type=int, default=2)
    a = ap.parse_args()
    slim(a.out, a.jobs)


if __name__ == "__main__":
    self_test() if "--self-test" in sys.argv else main()
