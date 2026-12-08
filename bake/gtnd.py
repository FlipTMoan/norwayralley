"""
GTND: Grand Tour Norway data cells (tasks/plan_20261208_bundled_data.md).

A cell file holds one or more layers of objects (NVDB objects of one type, OSM ways / relations of one group).

File:   b"GTND" | u16 version | u16 layer count | per layer: u8 name length, name (UTF-8), u32 raw length, u32 packed
        length | the layers' blocks, each deflate-raw (zlib wbits -15) of the raw bytes.            (little endian)
Layer (raw): sections, each a uvarint byte length + bytes, in this order:
   0 header   UTF-8 JSON {"crs": "25833"|"4326", "q": quantum, "zq": height quantum or 0, "origin": [x0, y0],
              "count": objects, "props": [property key, ...], "local": {key: [value, ...]}, "gdict": name or null,
              ...any layer info}
   1 ids      zigzag varint, delta to the previous object's id
   2 gtype    one byte per object: 0 point, 1 linestring, 2 polygon, 3 multilinestring, 4 multipolygon,
              5 relation (OSM multipolygon: parts are member ways, role 0 outer / 1 inner); bit 0x80 set (layers
              with heights only): the object has no heights (a 2-D NVDB geometry) and has no entries in zs
   3 parts    per object uvarint part count; per part (gtype 2, 4, 5) a role byte (0 outer, 1 inner / a new polygon
              starts at each outer for 4), then uvarint point count. Rings (gtype 2, 4, 5) are stored without
              their closing point (the repeat of the first); the reader adds it back.
   4 xs       zigzag varint, quantized (value - origin) / q, delta to the previous point (running across objects)
   5 ys       likewise
   6 zs       likewise with zq (empty when zq is 0), for the points of objects with heights; a single missing height
              inside such an object is stored as the previous one
   7 attrs    one column per property in header.props (all objects of the first property, then the next ...): uvarint
              code per object, 0 absent, 1..G the global dictionary's values (dict/<gdict>.json {key: [value, ...]},
              shared by every cell of the layer, fetched once), G+1.. header.local[key]. Values keep their JSON type.
   8 rels     per object uvarint group count; per group: u8 side (0 foreldre, 1 barn), uvarint type id, uvarint count,
              ids as zigzag varint delta to the object's own id
   9 extra    per object uvarint length + UTF-8 JSON (length 0: none)

The games decode this (Unity Rally.Geo.Bundle.GtndCell, JS src/bundle.js) and rebuild what the live service would
have answered. Keep the three in step; bump VERSION on any change.
"""
import json, struct, zlib

VERSION = 2   # 2 (2026-12-08): gtype bit 0x80 = object without heights
MAGIC = b"GTND"
POINT, LINESTRING, POLYGON, MULTILINESTRING, MULTIPOLYGON, RELATION = range(6)
ROLED = (POLYGON, MULTIPOLYGON, RELATION)
NO_Z = 0x80


def _uvar(n, out):
    while True:
        b = n & 0x7F
        n >>= 7
        if n:
            out.append(b | 0x80)
        else:
            out.append(b)
            return


def _svar(n, out):
    _uvar((n << 1) ^ (n >> 63), out)


class _Reader:
    def __init__(self, b):
        self.b, self.i = b, 0

    def uvar(self):
        shift = n = 0
        while True:
            c = self.b[self.i]
            self.i += 1
            n |= (c & 0x7F) << shift
            if c < 0x80:
                return n
            shift += 7

    def svar(self):
        n = self.uvar()
        return (n >> 1) ^ -(n & 1)

    def byte(self):
        c = self.b[self.i]
        self.i += 1
        return c

    def bytes(self, n):
        v = self.b[self.i:self.i + n]
        self.i += n
        return v


class Obj:
    """id, gtype, parts [(role, [(x, y, z or None), ...])], attrs (JSON-able), rels [(side, type, [ids])], extra (JSON-able or None)."""
    __slots__ = ("id", "gtype", "parts", "attrs", "rels", "extra")

    def __init__(self, id, gtype, parts, attrs=None, rels=None, extra=None):
        self.id, self.gtype, self.parts, self.attrs, self.rels, self.extra = id, gtype, parts, attrs, rels or [], extra


def build_global_dict(objs, min_count=2):
    """{key: [value, ...]}: the values of each property seen at least min_count times, most frequent first."""
    counts = {}
    for o in objs:
        for k, v in (o.attrs or {}).items():
            counts.setdefault(k, {}).setdefault(_vkey(v), [v, 0])[1] += 1
    out = {}
    for k, vals in counts.items():
        common = sorted((c for c in vals.values() if c[1] >= min_count), key=lambda c: -c[1])
        if common:
            out[k] = [c[0] for c in common]
    return out


def _vkey(v):
    return json.dumps(v, ensure_ascii=False)


def encode_layer(objs, crs, q, zq, origin, info=None, gdict=None, gdict_name=None):
    """Raw bytes of one layer. objs are written in the given order (sort them spatially first). gdict: the layer's
    global dictionary ({key: [values]}, build_global_dict over all cells) saved as dict/<gdict_name>.json."""
    gdict = gdict or {}
    gindex = {k: {_vkey(v): i + 1 for i, v in enumerate(vals)} for k, vals in gdict.items()}
    props = sorted({k for o in objs for k in (o.attrs or {})})
    local = {k: [] for k in props}
    lindex = {k: {} for k in props}
    sec = [bytearray() for _ in range(10)]
    pid = 0
    px = py = pz = 0
    x0, y0 = origin
    for o in objs:
        _svar(o.id - pid, sec[1])
        pid = o.id
        flat = bool(zq) and all(len(p) < 3 or p[2] is None for _, pts in o.parts for p in pts)
        sec[2].append(o.gtype | (NO_Z if flat else 0))
        _uvar(len(o.parts), sec[3])
        for role, pts in o.parts:
            if o.gtype in ROLED:
                sec[3].append(role)
                if len(pts) > 1 and pts[0][:2] == pts[-1][:2]:
                    pts = pts[:-1]
            _uvar(len(pts), sec[3])
            for p in pts:
                X = round((p[0] - x0) / q)
                Y = round((p[1] - y0) / q)
                _svar(X - px, sec[4])
                _svar(Y - py, sec[5])
                px, py = X, Y
                if zq and not flat:
                    Z = pz if len(p) < 3 or p[2] is None else round(p[2] / zq)
                    _svar(Z - pz, sec[6])
                    pz = Z
        _uvar(len(o.rels), sec[8])
        for side, tid, ids in o.rels:
            sec[8].append(side)
            _uvar(tid, sec[8])
            _uvar(len(ids), sec[8])
            for i in ids:
                _svar(i - o.id, sec[8])
        e = b"" if o.extra is None else json.dumps(o.extra, ensure_ascii=False, separators=(",", ":")).encode()
        _uvar(len(e), sec[9])
        sec[9] += e
    for k in props:
        g = gindex.get(k, {})
        G = len(gdict.get(k, []))
        for o in objs:
            a = o.attrs or {}
            if k not in a:
                _uvar(0, sec[7])
                continue
            vk = _vkey(a[k])
            code = g.get(vk)
            if code is None:
                li = lindex[k].get(vk)
                if li is None:
                    li = lindex[k][vk] = len(local[k])
                    local[k].append(a[k])
                code = G + 1 + li
            _uvar(code, sec[7])
    header = dict(info or {})
    header.update({"crs": crs, "q": q, "zq": zq, "origin": [x0, y0], "count": len(objs), "props": props,
                   "local": {k: v for k, v in local.items() if v}, "gdict": gdict_name})
    sec[0] = bytearray(json.dumps(header, ensure_ascii=False, separators=(",", ":")).encode())
    out = bytearray()
    for s_ in sec:
        _uvar(len(s_), out)
        out += s_
    return bytes(out)


def decode_layer(raw, gdicts=None):
    """(header, [Obj]) from a layer's raw bytes; coordinates come back as floats (quantized). gdicts: {name: {key: [values]}}."""
    r = _Reader(raw)
    secs = []
    for _ in range(10):
        n = r.uvar()
        secs.append(_Reader(r.bytes(n)))
    header = json.loads(bytes(secs[0].b))
    q, zq = header["q"], header["zq"]
    x0, y0 = header["origin"]
    gd = (gdicts or {}).get(header.get("gdict")) or {}
    objs = []
    pid = px = py = pz = 0
    for _ in range(header["count"]):
        pid += secs[1].svar()
        gtype = secs[2].byte()
        flat = bool(gtype & NO_Z)
        gtype &= 0x7F
        parts = []
        for _ in range(secs[3].uvar()):
            role = secs[3].byte() if gtype in ROLED else 0
            pts = []
            for _ in range(secs[3].uvar()):
                px += secs[4].svar()
                py += secs[5].svar()
                if zq and not flat:
                    pz += secs[6].svar()
                    pts.append((x0 + px * q, y0 + py * q, pz * zq))
                else:
                    pts.append((x0 + px * q, y0 + py * q))
            if gtype in ROLED and pts:
                pts.append(pts[0])
            parts.append((role, pts))
        rels = []
        for _ in range(secs[8].uvar()):
            side = secs[8].byte()
            tid = secs[8].uvar()
            ids = [pid + secs[8].svar() for _ in range(secs[8].uvar())]
            rels.append((side, tid, ids))
        n = secs[9].uvar()
        extra = json.loads(bytes(secs[9].bytes(n))) if n else None
        objs.append(Obj(pid, gtype, parts, {}, rels, extra))
    for k in header["props"]:
        g = gd.get(k, [])
        loc = header["local"].get(k, [])
        for o in objs:
            code = secs[7].uvar()
            if code:
                o.attrs[k] = g[code - 1] if code <= len(g) else loc[code - 1 - len(g)]
    return header, objs


def write_cell(path, layers):
    """layers: [(name, raw bytes)] → a cell file (each layer deflate-raw, level 9)."""
    blocks = []
    for name, raw in layers:
        c = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
        blocks.append((name.encode(), raw, c.compress(raw) + c.flush()))
    out = bytearray(MAGIC + struct.pack("<HH", VERSION, len(blocks)))
    for name, raw, packed in blocks:
        out += struct.pack("<B", len(name)) + name + struct.pack("<II", len(raw), len(packed))
    for _, _, packed in blocks:
        out += packed
    tmp = path + ".tmp"
    with open(tmp, "wb") as f:
        f.write(out)
    import os
    os.replace(tmp, path)
    return len(out)


def read_cell(data):
    """{name: raw bytes} of a cell file's bytes."""
    if data[:4] != MAGIC:
        raise ValueError("not a GTND cell")
    version, n = struct.unpack_from("<HH", data, 4)
    if version != VERSION:
        raise ValueError(f"GTND version {version}, expected {VERSION}")
    i, toc = 8, []
    for _ in range(n):
        ln = data[i]
        name = data[i + 1:i + 1 + ln].decode()
        raw_len, packed_len = struct.unpack_from("<II", data, i + 1 + ln)
        toc.append((name, raw_len, packed_len))
        i += 1 + ln + 8
    out = {}
    for name, raw_len, packed_len in toc:
        raw = zlib.decompress(data[i:i + packed_len], -15)
        if len(raw) != raw_len:
            raise ValueError(f"layer {name}: {len(raw)} bytes, expected {raw_len}")
        out[name] = raw
        i += packed_len
    return out


def cell_of(x, y, size=8192):
    return int(x // size), int(y // size)


if __name__ == "__main__":
    # Round trip self-test.
    import os, tempfile
    objs = [
        Obj(1027851473, POINT, [(0, [(262001.3, 6649002.7, 101.25)])], {"5530": "362 Fartsgrense", "side": "H"}, [(0, 823, [1027851480])]),
        Obj(5, POINT, [(0, [(262003.0, 6649004.0)])], {"5530": "362 Fartsgrense"}),
        Obj(1027851470, LINESTRING, [(0, [(262010.0, 6649010.0, 100.0), (262030.4, 6649050.9, 103.1)])], {"2021": 60}),
        Obj(99, MULTIPOLYGON, [(0, [(262000, 6649000, None), (262010, 6649000, None), (262010, 6649010, None), (262000, 6649000, None)]), (1, [(262002, 6649002, None), (262004, 6649002, None), (262004, 6649004, None), (262002, 6649002, None)])], {"a": 1}, extra={"lokasjon": {"x": 1}}),
    ]
    gdict = build_global_dict(objs + objs[:1], 2)
    raw = encode_layer(objs, "25833", 0.5, 0.1, (262144.0, 6643712.0), {"type": 96}, gdict, "nvdb96")
    path = os.path.join(tempfile.mkdtemp(), "t.gtnd")
    write_cell(path, [("nvdb96", raw)])
    back = read_cell(open(path, "rb").read())
    h, got = decode_layer(back["nvdb96"], {"nvdb96": gdict})
    assert h["type"] == 96 and len(got) == 4
    assert len(got[1].parts[0][1][0]) == 2 and len(got[0].parts[0][1][0]) == 3, "the flat point has no height, the others keep theirs"
    for a, b in zip(objs, got):
        assert a.id == b.id and a.gtype == b.gtype and a.attrs == b.attrs and a.extra == b.extra, (a.id, b.id)
        assert [(s, t, list(i)) for s, t, i in a.rels] == b.rels
        for (ra, pa), (rb, pb) in zip(a.parts, b.parts):
            assert ra == rb and len(pa) == len(pb)
            for p, s in zip(pa, pb):
                assert abs(p[0] - s[0]) <= 0.25 and abs(p[1] - s[1]) <= 0.25
    print("gtnd round trip ok,", len(raw), "raw bytes")
