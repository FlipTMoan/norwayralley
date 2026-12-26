#!/usr/bin/env python3
"""
The named waterfalls and the ground at the sharp cliffs for World/Nature (tourist sites, 2026-12-24), from data already on this machine:
OSM's river lines as the bundle holds them (ODbL) and Kartverket's heights (raw/dtm2 where the 2 m model lies, else DTM 10; CC BY 4.0).

  NatureSites.Data.g.cs    Falls: per arm the line downstream, E, N, height (EPSG:25833, metres), and the widths of the table below
                           (from photographs; the river's own width is seldom mapped)
  Resources/Nature/Ground.bytes  (--ground) the cliffs' ground, see write_ground()

Usage:  python3 -I bake/bake_nature.py [--data <bundle>] [--raw ~/rally-bake/raw] [--vrt ~/rally-bake/work/dem/dtm10.vrt] [--ground]
"""
import argparse, glob, gzip, json, os, re, struct, subprocess, sys, tempfile, zlib
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd, bake_fine
from pyproj import Transformer
from scipy.ndimage import map_coordinates

TO = Transformer.from_crs(4326, 25833, always_xy=True)
HERE = os.path.dirname(os.path.abspath(__file__))
OUT = os.path.join(HERE, "..", "unity", "Assets", "_Rally", "Runtime", "World")

# name, (lat, lon), regulated days (from, to), spray (m), arms: ([OSM line ids in the bundle, downstream], from height, to height, width at the lip, at the foot)
FALLS = [
    ("Låtefossen", (59.9477, 6.5850), (0, 0), 55, [([17605924487169], 340, 184, 14, 26), ([17605924487171], 332, 184, 12, 24)]),
    ("Vøringsfossen", (60.4262, 7.2510), (152, 258), 0, [([17631700582492], 628, 462, 14, 22), ([17631700582404], 700, 462, 3, 6)]),
    ("De syv søstre", (62.1074, 7.0938), (0, 0), 0, [([i], h, 1, a, b) for i, h, a, b in (
        (17636019667026, 500, 3.5, 6), (17636019667028, 440, 4, 7), (17636019667039, 368, 2, 3), (17636019667056, 317, 3, 6),
        (17636019667064, 400, 4, 7), (17636019667072, 393, 2.5, 5), (17636019667086, 470, 3, 6))]),
    ("Friaren", (62.1000, 7.0740), (0, 0), 0, [([17636019667004], 470, 1, 4, 10)]),
    ("Brudesløret", (62.09708, 7.06612), (0, 0), 0, [([17636019667041, 17636019667033], 400, 24, 3, 9)]),
    ("Stigfossen", (62.45559, 7.67137), (0, 0), 25, [([17653203730544], 690, 328, 5, 9)]),
    ("Kjosfossen", (60.74573, 7.13886), (0, 0), 0, [([17627410858294], 764, 665, 6, 13)]),
    ("Steinsdalsfossen", (60.37078, 6.10288), (0, 0), 0, [([17597341892697], 75, 4, 6, 13)]),
    ("Langfossen", (59.84409, 6.33989), (0, 0), 45, [([17597333504173], 612, 1, 5, 22)]),
    ("Vettisfossen", (61.37983, 7.946), (0, 0), 0, [([17657484017808], 653, 370, 5, 8)]),
    ("Mardalsfossen", (62.47149, 8.11992), (171, 232), 0, [([17666088632444], 940, 255, 4, 9)]),
    ("Tvindefossen", (60.7261, 6.48578), (0, 0), 0, [([17610230988864], 189, 103, 9, 14), ([17610230988913], 189, 103, 8, 13), ([17610230989157], 235, 189, 8, 10)]),
    ("Stalheimsfossen", (60.83308, 6.68423), (0, 0), 0, [([17614527004873], 262, 126, 6, 11)]),
    ("Sivlefossen", (60.84045, 6.68823), (0, 0), 0, [([17614527004871], 292, 131, 4, 8)]),
    ("Skjervsfossen", (60.58794, 6.63642), (0, 0), 0, [([17614523859278], 220, 141, 5, 10), ([17614523859276], 210, 151, 3, 6), ([17614523859268], 139, 60, 7, 10)]),
]


def rivers(data, lat, lon, r=3000):
    """{id: (n, 2) UTM} of the bundle's waterway lines near a point."""
    e, n = TO.transform(lon, lat)
    d = json.load(open(os.path.join(data, "dict", "osmw.json"))) if os.path.exists(os.path.join(data, "dict", "osmw.json")) else {}
    out = {}
    for i in range(int((e - r) // 8192), int((e + r) // 8192) + 1):
        for j in range(int((n - r) // 8192), int((n + r) // 8192) + 1):
            f = os.path.join(data, "osm", f"{i}_{j}.gtnd")
            if not os.path.exists(f):
                continue
            raw = gtnd.read_cell(open(f, "rb").read()).get("osmw")
            if raw is None:
                continue
            for o in gtnd.decode_layer(raw, {"osmw": d})[1]:
                if "waterway" in o.attrs:
                    a = np.array([q[:2] for q in o.parts[0][1]])
                    out[o.id] = np.stack(TO.transform(a[:, 0], a[:, 1]), 1)
    return out


class Heights:
    """Heights at UTM points: raw/dtm2 (2 m) where it lies, else DTM 10 (bilinear)."""
    def __init__(self, raw, vrt):
        self.vrt, self.win = vrt, []
        for f in glob.glob(os.path.join(raw, "dtm2", "*.nc.gz")):
            self.win.append((f,) + tuple(map(int, re.match(r"(-?\d+)_(-?\d+)_(\d+)x(\d+)", os.path.basename(f)).groups())))
        self.open = {}

    def grid10(self, x0, y0, x1, y1, cell=10, how="bilinear"):
        """Samples at x0 + c cell, y0 + r cell, south row first."""
        n, m, h = int(round((x1 - x0) / cell)) + 1, int(round((y1 - y0) / cell)) + 1, cell / 2
        with tempfile.TemporaryDirectory() as t:
            f = os.path.join(t, "d.raw")
            subprocess.run(["gdalwarp", "-q", "-overwrite", "-ovr", "NONE", "-te", str(x0 - h), str(y0 - h), str(x0 - h + n * cell), str(y0 - h + m * cell),
                            "-ts", str(n), str(m), "-r", how, "-dstnodata", "-32767", "-ot", "Float32", "-of", "ENVI", self.vrt, f], check=True)
            a = np.fromfile(f, np.float32).reshape(m, n)[::-1]
        return np.where(a < -1000, 0, a)

    def at(self, p):
        x0, y0 = np.floor(p.min(0) / 10) * 10 - 20
        x1, y1 = np.ceil(p.max(0) / 10) * 10 + 20
        g = self.grid10(x0, y0, x1, y1)
        h = map_coordinates(g, [(p[:, 1] - y0) / 10, (p[:, 0] - x0) / 10], order=1)
        for w in self.win:
            f, i, j, a, b = w
            u, v = p[:, 0] - i * 256, p[:, 1] - j * 256
            inside = (u >= 0) & (v >= 0) & (u <= a * 256) & (v <= b * 256)
            if inside.any():
                if f not in self.open:
                    self.open[f] = bake_fine.read_nc(gzip.open(f).read(), a * 128 + 1, b * 128 + 1)
                h[inside] = map_coordinates(self.open[f], [v[inside] / 2, u[inside] / 2], order=1)
        return h


def arm(lines, ids, top, foot, hts):
    """The joined lines cut between two heights, each point moved up to 8 m across to the lowest ground (a smooth shift), every ~4 m."""
    p = np.concatenate([lines[i] for i in ids])
    p = p[np.r_[True, np.hypot(*np.diff(p, axis=0).T) > 0.5]]
    s = np.r_[0, np.cumsum(np.hypot(*np.diff(p, axis=0).T))]
    q = np.arange(0, s[-1], 4.0)
    p = np.stack([np.interp(q, s, p[:, 0]), np.interp(q, s, p[:, 1])], 1)
    h = hts.at(p)
    first = max(0, len(h) - 1 - int(np.argmax(h[::-1] >= top)) - 2) if (h >= top).any() else 0
    last = first + int(np.argmax(h[first:] <= foot + 0.5)) if (h[first:] <= foot + 0.5).any() else len(h) - 1
    p = p[first:last + 1]
    d = np.gradient(p, axis=0)
    d /= np.maximum(np.hypot(d[:, 0], d[:, 1]), 1e-6)[:, None]
    side = np.stack([d[:, 1], -d[:, 0]], 1)
    offs = np.arange(-8, 9, 2.0)
    cost = hts.at(np.concatenate([p + side * o for o in offs])).reshape(len(offs), -1).T + 0.15 * np.abs(offs)
    best = offs[np.argmin(cost, 1)]
    k = np.ones(7) / 7
    best = np.convolve(np.pad(best, 3, mode="edge"), k, "valid")
    p = p + side * best[:, None]
    return p, hts.at(p)


def simplify(p, h, tol=1.0):
    """Douglas-Peucker in 3-D."""
    a = np.c_[p, h]
    keep = np.zeros(len(a), bool)
    keep[[0, -1]] = True
    st = [(0, len(a) - 1)]
    while st:
        i, j = st.pop()
        if j - i < 2:
            continue
        ab = a[j] - a[i]
        t = np.clip(((a[i + 1:j] - a[i]) @ ab) / max(ab @ ab, 1e-9), 0, 1)
        d = np.linalg.norm(a[i + 1:j] - a[i] - t[:, None] * ab, axis=1)
        k = int(np.argmax(d))
        if d[k] > tol:
            keep[i + 1 + k] = True
            st += [(i, i + 1 + k), (i + 1 + k, j)]
    return a[keep]


def write_falls(a, hts):
    out = ["// Generated by bake/bake_nature.py (OSM rivers, ODbL; Kartverket heights, CC BY 4.0). Do not edit.", "namespace Rally.World", "{",
           "    public static partial class NatureSites", "    {",
           "        /// <summary>The named waterfalls: each arm's line downstream (E, N, height; EPSG:25833) and its widths at the lip and the foot.</summary>",
           "        public static readonly FallSpec[] Falls =", "        {"]
    for name, (lat, lon), (d0, d1), spray, arms in FALLS:
        lines = rivers(a.data, lat, lon)
        out.append(f"            new FallSpec {{ Name = \"{name}\", FromDay = {d0}, ToDay = {d1}, SprayM = {spray}f, Strands = new[]")
        out.append("            {")
        for ids, top, foot, w0, w1 in arms:
            p, h = arm(lines, ids, top, foot, hts)
            s = simplify(p, h)
            print(f"{name}: {ids[0]} {len(p) * 4} m long, {h[0]:.0f} -> {h[-1]:.0f} m, {len(s)} points", flush=True)
            out.append(f"                new FallStrand {{ Top = {w0}f, Foot = {w1}f, Line = new double[] {{ " + ", ".join(f"{x:.1f}, {y:.1f}, {z:.1f}" for x, y, z in s) + " } },")
        out.append("            } },")
    out += ["        };", "    }", "}", ""]
    open(os.path.join(OUT, "Nature", "NatureSites.Data.g.cs"), "w", encoding="utf-8").write("\n".join(out))


# The cliffs and fjord walls whose ground the bundle's 20 m heights round off: name, centre (E, N), samples (2^k + 1), metres between them.
# None may hold a road (its profile was graded on the bundle's own ground): checked below.
GROUND = [
    ("Preikestolen", (-5470, 6572080), 129, 8),
    ("Trolltunga", (42700, 6694820), 129, 8),
    ("Kjerag", (18290, 6574300), 129, 8),
    ("Trollveggen", (125650, 6949150), 257, 8),
    ("Besseggen", (166300, 6835400), 257, 12),
    ("Geirangerfjorden", (87350, 6911000), 257, 8),
    ("Vettisfossen", (123559, 6825475), 129, 8),
    ("Mardalsfossen", (145650, 6945450), 129, 8),
]


def write_ground(a, hts):
    """Resources/Nature/Ground.bytes: "NGRD", i32 count; per patch i32 name length, UTF-8 name, f64 E0, f64 N0 (sample 0,0: south-west), f32 cell,
    i32 n, i32 packed length; then the packed blocks: deflate-raw of n * n zigzag uvarints, each height in decimetres (rows south to north) less left + up - upleft."""
    head, blocks = b"NGRD" + struct.pack("<i", len(GROUND)), b""
    for name, (ce, cn), n, cell in GROUND:
        e0, n0 = ce - (n - 1) // 2 * cell, cn - (n - 1) // 2 * cell
        span = (n - 1) * cell
        road = near_road(a.data, e0, n0, span, 60)
        if road:
            raise SystemExit(f"{name}: road {road} in the patch")
        h = np.maximum(hts.grid10(e0, n0, e0 + span, n0 + span, cell), 0)
        v = np.round(h * 10).astype(np.int64)
        p = np.zeros_like(v)
        p[0, 1:] = v[0, :-1]
        p[1:, 0] = v[:-1, 0]
        p[1:, 1:] = v[1:, :-1] + v[:-1, 1:] - v[:-1, :-1]
        r = (v - p).ravel()
        out = bytearray()
        for z in ((r << 1) ^ (r >> 63)).tolist():
            while z > 127:
                out.append(z & 127 | 128)
                z >>= 7
            out.append(z)
        co = zlib.compressobj(9, zlib.DEFLATED, -15)
        b = co.compress(bytes(out)) + co.flush()
        nm = name.encode()
        head += struct.pack("<i", len(nm)) + nm + struct.pack("<ddfii", e0, n0, cell, n, len(b))
        blocks += b
        print(f"{name}: {n} x {n} at {cell} m, {h.min():.0f}..{h.max():.0f} m, {len(b)} bytes", flush=True)
    open(os.path.join(OUT, "Resources", "Nature", "Ground.bytes"), "wb").write(head + blocks)


def near_road(data, e0, n0, span, clear):
    """The id of a drivable road within `clear` m of the square, or None."""
    d = {}
    for i in range(int((e0 - clear) // 8192), int((e0 + span + clear) // 8192) + 1):
        for j in range(int((n0 - clear) // 8192), int((n0 + span + clear) // 8192) + 1):
            f = os.path.join(data, "roads", f"{i}_{j}.gtnd")
            if not os.path.exists(f):
                continue
            for k, raw in gtnd.read_cell(open(f, "rb").read()).items():
                if k not in d:
                    g = os.path.join(data, "dict", k + ".json")
                    d[k] = json.load(open(g)) if os.path.exists(g) else {}
                for o in gtnd.decode_layer(raw, {k: d[k]})[1]:
                    if o.attrs.get("highway") in (None, "footway", "path", "steps", "cycleway", "track", "pedestrian") or o.attrs.get("tunnel"):
                        continue
                    for _, q in o.parts:
                        p = np.array([t[:2] for t in q])
                        x, y = TO.transform(p[:, 0], p[:, 1])
                        if ((x > e0 - clear) & (x < e0 + span + clear) & (y > n0 - clear) & (y < n0 + span + clear)).any():
                            return o.id
    return None


def main():
    home = os.path.expanduser("~/rally-bake")
    ap = argparse.ArgumentParser()
    ap.add_argument("--data", default=home + "/work/rel9-data")
    ap.add_argument("--raw", default=home + "/raw")
    ap.add_argument("--vrt", default=home + "/work/dem/dtm10.vrt")
    ap.add_argument("--ground", action="store_true", help="the cliffs' ground instead of the falls")
    a = ap.parse_args()
    (write_ground if a.ground else write_falls)(a, Heights(a.raw, a.vrt))


if __name__ == "__main__":
    main()
