#!/usr/bin/env python3
"""
Building heights and roof shapes from Kartverket's surface model (DOM, hoydedata.no, CC BY 4.0) → layer "osmh" of the osm cells
(tasks/plan_20261217_building_heights.md, 2026-12-17; TEST AREA only: central Oslo and Lillehammer).

For every OSM building (layer osmb, ways and multipolygon relations) whose footprint lies in a box with DOM and DTM tiles:
  z     = DOM − the DTM at the footprint's centroid (the game stands a house on the ground at its centroid), sampled at the 1 m
          pixel centres inside the footprint shrunk by 1 m (no edge pixels: walls, gutters, the ground beside the house)
  roof  = the points over 1.5 m; cover = their share (a house missing from the DOM, a new one, scores low)
  fits  = one plane (flat / shed), two planes meeting at a ridge (gable: ridge direction scanned, then refined), a hip (the
          gable's frame with the ridge shortened); each least squares, refitted once without the worst 15 % of residuals
          (chimneys, dormers, a tree's crown over the eaves, a crane's jib)
  shape = flat | gable | hip | shed | complex by the trimmed RMS of each fit (see classify)
  eaves = the fitted roof at the walls (the footprint's edge); complex: the 25th percentile of the roof points (the median when
          they span more than 6 m: a tower on a podium)
  ridge = the fitted ridge; flat and complex: the 95th percentile (a crane or a tree crown over a few pixels does not move it)
  conf  = 2 shape and heights trusted, 1 heights only (complex roof), 0 rejected (cover < 60 %, under 12 points, eaves < 1.8 m,
          a roof rise steeper than 60°); the game uses conf >= 1 for heights, 2 for the roof

Layer osmh (one object per measured building, keyed like osmb: id = the way id, −id for a relation; gtype point, no parts, so
the game reads it without geometry); attrs, each a byte-sized code through the global dictionary dict/osmh.json ([0, 1, … n]:
code = value + 1):
  e  eaves over the ground, 0.25 m steps (0–800 = 0–200 m)        r  ridge, likewise
  s  shape: 0 flat, 1 gable, 2 hip, 3 shed, 4 complex              p  pitch in degrees (0–60)
  a  gable / hip: the ridge's direction relative to the footprint's long axis (its longest edge, as World/Buildings), 2° steps,
     0–89 = 0–178°; shed: the direction the roof slopes DOWN to, 2° steps, 0–179 = 0–358°, counter-clockwise from the long axis
  c  confidence 0–2
Footprint frame as the game: the outer ring counter-clockwise in EPSG:25833, u = its longest edge, v = u turned left.

Input: 1 m DOM and DTM GeoTIFF tiles (Kartverket WCS nhm_dom_topo_25833 / nhm_dtm_topo_25833), named <area>_<dom|dtm>_<E0>_<N0>.tif,
1000 × 1000 px, read through `gdal_translate -of ENVI` (no GDAL Python binding needed); untrusted, run with python3 -I.
Output: a TEST copy of the bundle (--out): every file hard-linked from --data, the touched osm cells, dict/ and manifest.json real
files (a trial bundle must never write through a link into ~/rally-bake/data, lessons 2026-12-15).

Usage:  python3 -I bake/bake_building_heights.py --raw ~/rally-bake/raw/dom-test --data ~/rally-bake/data \\
            --out ~/rally-bake/work/dom-test/data [--dump buildings.csv]
        python3 -I bake/bake_building_heights.py --selftest
"""
import argparse, glob, json, math, os, re, shutil, subprocess, sys, tempfile, time
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

CELL = 8192
SHAPES = ["flat", "gable", "hip", "shed", "complex"]
FLAT, GABLE, HIP, SHED, COMPLEX = range(5)
ROOF_MIN = 1.5          # m over the ground: a roof point
SHRINK = 1.0            # m the footprint is shrunk before sampling
MIN_POINTS = 12
MIN_COVER = 0.6
FIT_OK = 0.45           # m capped RMS: a fit that explains the roof (tuned on 801 OSM roof:shape tags in Lillehammer, 2026-12-17)
FLAT_SLOPE = math.tan(math.radians(5))
FLAT_PITCH = 8.0        # degrees: a two-plane fit flatter than this is a flat roof (membranes fall a little to their drains)
TIERED = 6.0            # m: p95 − p25 over which a complex roof's walls go up to the median
HIP_GAIN = 0.9          # a hip must explain the roof this much better than the gable it shortens
MAX_PITCH = 60.0
Q = 0.25                # m per step of e / r
DICT = {"e": list(range(801)), "r": list(range(801)), "s": list(range(5)), "p": list(range(61)), "a": list(range(180)), "c": [0, 1, 2]}


# ---------------------------------------------------------------- analysis (pure: numbers in, numbers out) -------------------------

def frame_of(ring):
    """(centroid, u, v) of a ring of (E, N): counter-clockwise, u along its longest edge (World/Buildings), v = u turned left."""
    r = np.asarray(ring, float)
    if len(r) > 1 and np.allclose(r[0], r[-1], rtol=0, atol=1e-6):   # a closing point; allclose's default rtol is ±68 m at N 6.8e6
        r = r[:-1]                                                       # and dropped a real last corner (2026-12-18)
    o = r[0].copy()      # sums relative to the first vertex: at UTM coordinates (~2.5e5, 6.8e6) the cross products cancel in float64
    x, y = r[:, 0] - o[0], r[:, 1] - o[1]   # and put a house's centroid metres off (2026-12-18)
    x1, y1 = np.roll(x, -1), np.roll(y, -1)
    cross = x * y1 - x1 * y
    a2 = cross.sum()
    if a2 < 0:
        r = r[::-1]
        x, y = r[:, 0] - o[0], r[:, 1] - o[1]
        x1, y1 = np.roll(x, -1), np.roll(y, -1)
        cross = x * y1 - x1 * y
        a2 = -a2
    c = o + np.array([((x + x1) * cross).sum(), ((y + y1) * cross).sum()]) / (3 * a2) if a2 > 1e-9 else r.mean(0)
    e = np.roll(r, -1, axis=0) - r
    k = int(np.argmax(np.hypot(e[:, 0], e[:, 1])))
    u = e[k] / np.hypot(*e[k])
    return c, u, np.array([-u[1], u[0]]), r


CAP = 0.6              # m: a residual counts at most this much in a fit's score (a tree crown, a chimney, a crane)


def _lsq(A, z):
    """
    Least squares refitted three times on the points within max(0.5 m, 2.5 × the inliers' RMS) of the last fit (a tree crown over
    a quarter of the roof drops out); (coefficients, score) with score = RMS of the residuals capped at CAP, over all points.
    """
    coef, *_ = np.linalg.lstsq(A, z, rcond=None)
    keep = np.ones(len(z), bool)
    if len(z) >= 12:   # start from the best 75 %: a crown over a fifth of the roof pulls the first fit too far to be cut by its RMS
        res = np.abs(A @ coef - z)
        keep = res <= np.quantile(res, 0.75)
        coef, *_ = np.linalg.lstsq(A[keep], z[keep], rcond=None)
    for _ in range(4):
        res = np.abs(A @ coef - z)
        rms = math.sqrt(float(np.mean(res[keep] ** 2))) if keep.any() else 0.0
        nk = res <= max(0.5, 2.5 * rms)
        if nk.sum() < A.shape[1] + 3 or (nk == keep).all():
            break
        keep = nk
        coef, *_ = np.linalg.lstsq(A[keep], z[keep], rcond=None)
    res = np.minimum(np.abs(A @ coef - z), CAP)
    return coef, float(np.sqrt(np.mean(res ** 2)))


def _gable(pu, pv, z, thetas, offsets_of):
    """Best two-plane ridge fit: z = zr − k1·max(t − t0, 0) − k2·max(t0 − t, 0), t across the ridge at angle θ from u."""
    best = None
    for th in thetas:
        t = -math.sin(th) * pu + math.cos(th) * pv
        for t0 in offsets_of(t):
            A = np.stack([np.ones_like(t), -np.maximum(t - t0, 0), -np.maximum(t0 - t, 0)], 1)
            coef, rms = _lsq(A, z)
            if coef[1] <= 0 or coef[2] <= 0:
                continue
            if best is None or rms < best[0]:
                best = (rms, th, t0, coef)
    return best


def analyse(pu, pv, z, poly_uv, area):
    """
    One building: pu, pv the sample points in the footprint frame (metres from the centroid along u, v), z their height over the
    ground, poly_uv the footprint's corners in the same frame, area its m². Returns a dict (eaves, ridge, shape, angle_deg, pitch,
    conf, cover, p25, p95, rms) or None when there is nothing to measure.
    """
    pu, pv, z = (np.asarray(a, float) for a in (pu, pv, z))
    n = len(z)
    if n < MIN_POINTS // 2:
        return None
    roof = z > ROOF_MIN
    cover = float(roof.mean())
    out = dict(cover=cover, n=n, eaves=0.0, ridge=0.0, shape=COMPLEX, angle=0.0, pitch=0.0, conf=0, rms=9.9,
               p25=float(np.quantile(z, 0.25)), p95=float(np.quantile(z, 0.95)))
    if roof.sum() < MIN_POINTS or cover < MIN_COVER:
        return out
    pu, pv, z = pu[roof], pv[roof], z[roof]
    p25, p50, p95 = (float(np.quantile(z, q)) for q in (0.25, 0.5, 0.95))
    out.update(p25=p25, p95=p95)
    # A complex roof's walls: the 25th percentile, but the median where the roof spans more than 6 m (a tower on a podium, a
    # stepped block: the 25th percentile drew Oslo Plaza's 108 m tower as a 15 m block).
    low = p50 if p95 - p25 > TIERED else p25
    poly = np.asarray(poly_uv, float)

    # One plane: flat or shed.
    plane, prms = _lsq(np.stack([pu, pv, np.ones_like(pu)], 1), z)
    grad = math.hypot(plane[0], plane[1])
    # Two planes at a ridge: every 10°, offsets over the middle 70 %, then ±5° by 1° and finer offsets.
    def coarse(t):
        lo, hi = np.quantile(t, 0.15), np.quantile(t, 0.85)
        return np.linspace(lo, hi, 9)
    g = _gable(pu, pv, z, [math.radians(d) for d in range(0, 180, 10)], coarse)
    if g is not None:
        th0, t00 = g[1], g[2]
        g = _gable(pu, pv, z, [th0 + math.radians(d) for d in range(-5, 6)], lambda t: np.linspace(t00 - 1.0, t00 + 1.0, 9)) or g
    best = ("plane", prms)
    if g is not None and g[0] < prms * 0.8:
        best = ("gable", g[0])

    if best[0] == "plane":
        eaves_plane = poly @ plane[:2] + plane[2]
        if prms <= FIT_OK and grad < FLAT_SLOPE:
            out.update(shape=FLAT, eaves=p50, ridge=max(p50, p95), pitch=math.degrees(math.atan(grad)), conf=2, rms=prms)
        elif prms <= FIT_OK:
            down = math.degrees(math.atan2(-plane[1], -plane[0])) % 360
            out.update(shape=SHED, eaves=float(eaves_plane.min()), ridge=float(eaves_plane.max()), angle=down,
                       pitch=math.degrees(math.atan(grad)), conf=2, rms=prms)
        elif p95 - p25 < 1.5:
            # Flat with clutter on it (plant rooms, rails, snow guards): a flat roof, heights trusted.
            out.update(shape=FLAT, eaves=p50, ridge=p95, pitch=math.degrees(math.atan(grad)), conf=1, rms=prms)
        else:
            out.update(shape=COMPLEX, eaves=low, ridge=p95, conf=1, rms=prms)
    else:
        rms, th, t0, (zr, k1, k2) = g
        tp = -math.sin(th) * poly[:, 0] + math.cos(th) * poly[:, 1]
        sp = math.cos(th) * poly[:, 0] + math.sin(th) * poly[:, 1]
        e1, e2 = zr - k1 * max(tp.max() - t0, 0), zr - k2 * max(t0 - tp.min(), 0)
        shape, eaves, ridge, k = GABLE, (e1 + e2) / 2, zr, (k1 + k2) / 2
        # Hip: the same frame, the ridge shortened by a; the hip ends slope at the same pitch.
        t = -math.sin(th) * pu + math.cos(th) * pv
        s = math.cos(th) * pu + math.sin(th) * pv
        s0 = (sp.max() + sp.min()) / 2
        half_s, half_t = (sp.max() - sp.min()) / 2, max(tp.max() - t0, t0 - tp.min())
        hbest = None
        for a in np.linspace(0, max(half_s - 1.5, 0), 10):
            d = np.maximum(np.abs(t - t0), np.abs(s - s0) - a)
            coef, hr = _lsq(np.stack([np.ones_like(d), -d], 1), z)
            if coef[1] > 0 and (hbest is None or hr < hbest[0]):
                hbest = (hr, a, coef)
        if hbest is not None and half_s - hbest[1] >= 1.5 and hbest[0] < rms * HIP_GAIN:
            rms, a, (zr, kh) = hbest
            shape, ridge, k = HIP, zr, kh
            eaves = zr - kh * half_t
        pitch = math.degrees(math.atan(k))
        if pitch < FLAT_PITCH:
            shape, eaves, ridge = FLAT, p50, max(p50, p95)
        ok = rms <= max(FIT_OK, 0.06 * (ridge - eaves)) and pitch <= MAX_PITCH
        out.update(shape=shape if ok else COMPLEX, eaves=eaves if ok else low, ridge=ridge if ok else p95,
                   angle=math.degrees(th) % 180, pitch=pitch if ok else 0.0, conf=2 if ok else 1, rms=rms)
    # Sanity: walls, a roof no steeper than 60° over the footprint's half width, nothing taller than the footprint allows.
    width = float(np.ptp(poly[:, 1])) if len(poly) else 0
    if out["eaves"] < 1.8 or out["ridge"] < out["eaves"] - 0.05:
        out["conf"] = 0
    elif out["shape"] in (GABLE, HIP) and out["ridge"] - out["eaves"] > 0.5 * max(width, 1) * math.tan(math.radians(MAX_PITCH)) + 0.5:
        out.update(conf=1, shape=COMPLEX, eaves=low, ridge=p95)
    out["ridge"] = max(out["ridge"], out["eaves"])
    return out


def encode(m):
    """The osmh attrs of one measurement (dict codes are values + 1 through DICT)."""
    a = m["angle"] / 2
    a = int(round(a)) % (180 if m["shape"] == SHED else 90)
    return {"e": min(800, max(0, int(round(m["eaves"] / Q)))), "r": min(800, max(0, int(round(m["ridge"] / Q)))), "s": int(m["shape"]),
            "p": min(60, max(0, int(round(m["pitch"])))), "a": a, "c": int(m["conf"])}


# ---------------------------------------------------------------- rasters ----------------------------------------------------------

class Mosaic:
    """The 1 m tiles of one product as one array per area: value at a pixel centre (E, N) = E0 + col + 0.5, N1 − row − 0.5."""

    def __init__(self, raw, area, product, tmp):
        tiles = sorted(glob.glob(os.path.join(raw, f"{area}_{product}_*_*.tif")))
        if not tiles:
            raise SystemExit(f"no {product} tiles for {area} in {raw}")
        xy = [tuple(int(v) for v in re.findall(r"_(\d+)_(\d+)\.tif$", t)[0]) for t in tiles]
        self.e0, self.n0 = min(x for x, _ in xy), min(y for _, y in xy)
        self.e1, self.n1 = max(x for x, _ in xy) + 1000, max(y for _, y in xy) + 1000
        self.a = np.full((self.n1 - self.n0, self.e1 - self.e0), np.nan, np.float32)
        for t, (x, y) in zip(tiles, xy):
            out = os.path.join(tmp, os.path.basename(t) + ".bin")
            subprocess.run(["gdal_translate", "-q", "-of", "ENVI", "-ot", "Float32", t, out], check=True)
            v = np.fromfile(out, "<f4").reshape(1000, 1000)
            v[(v < -500) | (v > 3000)] = np.nan
            r0 = self.n1 - (y + 1000)
            self.a[r0:r0 + 1000, x - self.e0:x - self.e0 + 1000] = v

    def at(self, e, n):
        col = np.floor(np.asarray(e) - self.e0).astype(int)
        row = np.floor(self.n1 - np.asarray(n)).astype(int)
        ok = (col >= 0) & (col < self.a.shape[1]) & (row >= 0) & (row < self.a.shape[0])
        out = np.full(np.shape(col), np.nan, np.float32)
        out[ok] = self.a[row[ok], col[ok]]
        return out

    def covers(self, x0, y0, x1, y1):
        return x0 >= self.e0 and x1 <= self.e1 and y0 >= self.n0 and y1 <= self.n1


def footprint(o, to_utm):
    """(outer ring as [(E, N)], shapely polygon) of an osmb object in EPSG:25833, or None."""
    import shapely
    outers, inners = [], []
    for role, pts in o.parts:
        if len(pts) < 4:
            continue
        xs, ys = to_utm.transform([p[0] for p in pts], [p[1] for p in pts])
        ring = list(zip(xs, ys))
        (inners if role == 1 else outers).append(ring)
    if not outers:
        return None
    if o.gtype == gtnd.RELATION:
        outers.sort(key=lambda r: -abs(shapely.Polygon(r).area))
    outer = outers[0]
    poly = shapely.Polygon(outer, [h for h in inners if shapely.Polygon(outer).contains(shapely.Polygon(h).representative_point())])
    if not poly.is_valid:
        poly = poly.buffer(0)
    return outer, poly


def measure(o, dom, dtm, to_utm):
    """The measurement of one osmb object, or None (outside the rasters, too small)."""
    import shapely
    fp = footprint(o, to_utm)
    if fp is None:
        return None
    outer, poly = fp
    x0, y0, x1, y1 = poly.bounds
    if not dom.covers(x0, y0, x1, y1) or poly.area < 6:
        return None
    inner = poly.buffer(-SHRINK)
    if inner.is_empty or inner.area < 4:
        inner = poly.buffer(-SHRINK / 2)
    if inner.is_empty:
        return None
    gx, gy = np.meshgrid(np.arange(math.floor(x0), math.ceil(x1)) + 0.5, np.arange(math.floor(y0), math.ceil(y1)) + 0.5)
    gx, gy = gx.ravel(), gy.ravel()
    inside = shapely.contains_xy(inner, gx, gy)
    gx, gy = gx[inside], gy[inside]
    c, u, v, ring = frame_of(outer)
    ground = dtm.at(np.array([c[0] - 1, c[0], c[0] + 1, c[0], c[0]]), np.array([c[1], c[1], c[1], c[1] - 1, c[1] + 1]))
    ground = float(np.nanmean(ground)) if np.isfinite(ground).any() else float(np.nanmedian(dtm.at(gx, gy)))
    z = dom.at(gx, gy) - ground
    ok = np.isfinite(z)
    gx, gy, z = gx[ok], gy[ok], z[ok]
    d = np.stack([gx - c[0], gy - c[1]], 1)
    poly_uv = np.stack([(ring - c) @ u, (ring - c) @ v], 1)
    m = analyse(d @ u, d @ v, z, poly_uv, poly.area)
    if m is not None:
        m.update(ground=ground, area=poly.area, length=float(np.ptp(poly_uv[:, 0])), width=float(np.ptp(poly_uv[:, 1])),
                 cx=float(c[0]), cy=float(c[1]))
    return m


# ---------------------------------------------------------------- bundle -----------------------------------------------------------

def link_bundle(src, dst):
    """dst = hard links of every file of src, except dict/, global/ and manifest.json (real copies)."""
    if os.path.exists(dst) and os.listdir(dst):
        raise SystemExit(f"{dst} is not empty: move it aside first")
    os.makedirs(dst, exist_ok=True)
    for root, dirs, files in os.walk(src):
        rel = os.path.relpath(root, src)
        os.makedirs(os.path.join(dst, rel), exist_ok=True)
        real = rel.split(os.sep)[0] in ("dict", "global") or rel == "."
        for f in files:
            s, d = os.path.join(root, f), os.path.join(dst, rel, f)
            (shutil.copy2 if real else os.link)(s, d)


def write_cell_safely(path, layers):
    """gtnd.write_cell writes a .tmp and renames it over the target, so a hard link is replaced, never written through."""
    if os.path.exists(path) and os.stat(path).st_nlink > 1:
        os.unlink(path)
    return gtnd.write_cell(path, layers)


_W = {}


def _measure_any(o):
    """measure() over every area's rasters (a pool worker: the rasters come with the fork)."""
    for dom, dtm, ar in _W["rasters"]:
        m = measure(o, dom, dtm, _W["to_utm"])
        if m is not None:
            m["area_name"] = ar
            return m
    return None


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw/dom-test"))
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/work/dom-test/data"))
    ap.add_argument("--areas", default="oslo,lill")
    ap.add_argument("--dump", help="CSV of every measured building")
    ap.add_argument("--jobs", type=int, default=1, help="processes measuring buildings (fork)")
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    if a.selftest:
        return selftest()
    from pyproj import Transformer
    to_utm = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
    if os.path.realpath(a.out).startswith(os.path.realpath(a.data)):
        raise SystemExit("--out must not be inside --data")
    tmp = tempfile.mkdtemp(prefix="dom-")
    rasters = [(Mosaic(a.raw, ar, "dom", tmp), Mosaic(a.raw, ar, "dtm", tmp), ar) for ar in a.areas.split(",")]
    _W.update(rasters=rasters, to_utm=to_utm)
    pool = __import__("multiprocessing").get_context("fork").Pool(a.jobs) if a.jobs > 1 else None
    gd = {"osmb": json.load(open(os.path.join(a.data, "dict", "osmb.json")))}
    cells = set()
    for dom, _, _ in rasters:
        for i in range(dom.e0 // CELL, (dom.e1 - 1) // CELL + 1):
            for j in range(dom.n0 // CELL, (dom.n1 - 1) // CELL + 1):
                cells.add((i, j))
    link_bundle(a.data, a.out)
    dump = open(a.dump, "w") if a.dump else None
    if dump:
        dump.write("area,cell,id,type,building,levels,height,roof_shape,area_m2,length,width,cx,cy,ground,n,cover,p25,p95,eaves,ridge,shape,angle,pitch,conf,rms\n")
    done, sizes, t0 = {}, {}, time.time()
    for (i, j) in sorted(cells):
        path = os.path.join(a.out, "osm", f"{i}_{j}.gtnd")
        if not os.path.exists(path):
            continue
        layers = gtnd.read_cell(open(path, "rb").read())
        _, objs = gtnd.decode_layer(layers["osmb"], gd)
        rows = []
        todo = [o for o in objs if "building" in o.attrs and (-o.id if o.gtype == gtnd.RELATION else o.id) not in done]
        for o, m in zip(todo, pool.map(_measure_any, todo, chunksize=16) if pool else map(_measure_any, todo)):
            done[-o.id if o.gtype == gtnd.RELATION else o.id] = m
        fresh = {id(o) for o in todo}
        for o in objs:
            if "building" not in o.attrs:
                continue
            key = -o.id if o.gtype == gtnd.RELATION else o.id
            if id(o) in fresh:
                m = done[key]
                if m is not None and dump:
                    t = o.attrs
                    dump.write(f"{m['area_name']},{i}_{j},{o.id},{'r' if o.gtype == gtnd.RELATION else 'w'},{t.get('building')},"
                               f"{t.get('building:levels', '')},{str(t.get('height', '')).replace(',', '.')},{t.get('roof:shape', '')},"
                               f"{m['area']:.0f},{m['length']:.1f},{m['width']:.1f},{m['cx']:.1f},{m['cy']:.1f},{m['ground']:.2f},{m['n']},"
                               f"{m['cover']:.2f},{m['p25']:.2f},{m['p95']:.2f},{m['eaves']:.2f},{m['ridge']:.2f},{SHAPES[m['shape']]},"
                               f"{m['angle']:.0f},{m['pitch']:.0f},{m['conf']},{m['rms']:.2f}\n")
            m = done[key]
            if m is not None and m["conf"] > 0:
                rows.append(gtnd.Obj(key, gtnd.POINT, [], encode(m)))
        rows.sort(key=lambda r: r.id)
        before = os.path.getsize(path)
        h, _ = gtnd.decode_layer(layers["osmb"], gd)
        raw = gtnd.encode_layer(rows, "4326", h["q"], 0, h["origin"], {"layer": "osmh"}, DICT, "osmh")
        names = [n for n in layers if n != "osmh"]
        after = write_cell_safely(path, [(n, layers[n]) for n in names] + [("osmh", raw)])
        sizes[f"{i}_{j}"] = (len(rows), before, after)
        print(f"cell {i}_{j}: {len(rows)} measured of {sum(1 for o in objs if 'building' in o.attrs)} buildings, "
              f"{before} → {after} bytes (+{after - before}, {(after - before) / max(len(rows), 1):.1f} B per building), "
              f"{time.time() - t0:.0f} s", flush=True)
    if dump:
        dump.close()
    json.dump(DICT, open(os.path.join(a.out, "dict", "osmh.json"), "w"), separators=(",", ":"))
    mp = os.path.join(a.out, "manifest.json")
    man = json.load(open(mp))
    g = man["groups"]["osm"]
    if "osmh" not in g["layers"]:
        g["layers"].append("osmh")
    man["stamps"]["osm"] = man["stamps"]["osm"][:8] + "dom1"
    man["stamps"]["dict"] = man["stamps"]["dict"][:8] + "dom1"
    man["sources"]["dom"] = "Kartverket DOM/DTM 1 m (hoydedata.no WCS, CC BY 4.0), test area " + a.areas + ", " + time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    json.dump(man, open(mp + ".tmp", "w"), separators=(",", ":"))
    os.replace(mp + ".tmp", mp)
    n = sum(1 for m in done.values() if m is not None)
    print(f"measured {n} buildings, conf: " + ", ".join(f"{c} {sum(1 for m in done.values() if m and m['conf'] == c)}" for c in (0, 1, 2)))


# ---------------------------------------------------------------- self-test --------------------------------------------------------

def _house(kind, length=12.0, width=8.0, eaves=5.0, pitch=35.0, ridge_across=False, noise=0.05, seed=1, extra=None):
    """Synthetic roof points (1 m grid, footprint shrunk by 1 m) in the footprint frame."""
    rng = np.random.default_rng(seed)
    hl, hw = length / 2, width / 2
    u, v = np.meshgrid(np.arange(-hl + 1.5, hl - 1, 1.0), np.arange(-hw + 1.5, hw - 1, 1.0))
    u, v = u.ravel(), v.ravel()
    k = math.tan(math.radians(pitch))
    if kind == "flat":
        z = np.full_like(u, eaves)
    elif kind == "gable":
        t, half = (u, hl) if ridge_across else (v, hw)
        z = eaves + k * (half - np.abs(t))
    elif kind == "hip":
        a = hl - hw
        z = eaves + k * (hw - np.maximum(np.abs(v), np.abs(u) - a))
    elif kind == "shed":
        z = eaves + k * (v + hw)
    z = z + rng.normal(0, noise, len(z))
    if extra:
        z = extra(u, v, z)
    poly = np.array([[-hl, -hw], [hl, -hw], [hl, hw], [-hl, hw]])
    return u, v, z, poly, length * width


def selftest():
    def check(name, got, want, tol):
        assert abs(got - want) <= tol, f"{name}: {got:.2f}, want {want:.2f} ± {tol}"
    # Percentiles and the plain shapes.
    m = analyse(*_house("flat", eaves=9.0))
    assert m["shape"] == FLAT and m["conf"] == 2, m
    check("flat eaves", m["eaves"], 9.0, 0.1)
    m = analyse(*_house("gable", eaves=5.0, pitch=35))
    assert m["shape"] == GABLE and m["conf"] == 2, m
    check("gable eaves", m["eaves"], 5.0, 0.2)
    check("gable ridge", m["ridge"], 5.0 + 4 * math.tan(math.radians(35)), 0.2)
    check("gable pitch", m["pitch"], 35, 2)
    check("gable along the long axis", min(m["angle"], 180 - m["angle"]), 0, 3)
    m = analyse(*_house("gable", ridge_across=True, length=10, width=9))
    assert m["shape"] == GABLE, m
    check("gable across", m["angle"], 90, 3)
    m = analyse(*_house("hip", length=16, width=10, eaves=6.0, pitch=25))
    assert m["shape"] == HIP and m["conf"] == 2, m
    check("hip eaves", m["eaves"], 6.0, 0.3)
    check("hip pitch", m["pitch"], 25, 3)
    m = analyse(*_house("shed", eaves=3.0, pitch=12))
    assert m["shape"] == SHED and m["conf"] == 2, m
    check("shed eaves", m["eaves"], 3.0, 0.2)
    check("shed pitch", m["pitch"], 12, 2)
    check("shed slopes down to −v (270° from u)", m["angle"], 270, 3)
    # A tree crown over a quarter of a gable: still a gable, heights within 0.3 m.
    tree = lambda u, v, z: np.where((u > 2) & (v > 0), z + 4.0, z)
    m = analyse(*_house("gable", length=16, eaves=5.0, pitch=30, extra=tree))
    check("gable under a tree, eaves", m["eaves"], 5.0, 0.4)
    # A crane's jib over 3 % of a flat block: the ridge (p95) does not see it.
    crane = lambda u, v, z: np.where((np.abs(v) < 0.5) & (u > 5), z + 40.0, z)
    m = analyse(*_house("flat", length=40, width=20, eaves=18.0, extra=crane))
    assert m["shape"] == FLAT, m
    check("flat with a crane, ridge", m["ridge"], 18.0, 0.3)
    # A building missing from the DOM (built after the flight): rejected.
    m = analyse(*_house("flat", eaves=0.2))
    assert m["conf"] == 0, m
    # Encoding.
    e = encode(dict(eaves=5.1, ridge=8.0, shape=GABLE, angle=91, pitch=35.4, conf=2))
    assert e == {"e": 20, "r": 32, "s": 1, "p": 35, "a": 46, "c": 2}, e
    assert encode(dict(eaves=300, ridge=300, shape=SHED, angle=358, pitch=80, conf=2)) == {"e": 800, "r": 800, "s": 3, "p": 60, "a": 179, "c": 2}
    c, u, v, _ = frame_of([(0, 0), (0, 4), (10, 4), (10, 0)])   # clockwise in: made counter-clockwise, u along a 10 m edge
    assert abs(abs(u[0]) - 1) < 1e-9 and np.allclose(c, (5, 2)), (c, u)
    # The same small shed (4 × 3 m) at real UTM coordinates (Lillehammer), an open ring as gtnd gives it: all four corners kept, the
    # centroid within a millimetre (before 2026-12-18: the last corner dropped as a "closing point" and float64 cancellation).
    e0, n0 = 256807.19, 6782951.08
    c, _, _, _ = frame_of([(e0, n0), (e0 + 4, n0), (e0 + 4, n0 + 3), (e0, n0 + 3)])
    assert np.hypot(c[0] - (e0 + 2), c[1] - (n0 + 1.5)) < 1e-3, ("centroid at UTM coordinates", c)
    assert len(frame_of([(e0, n0), (e0 + 4, n0), (e0 + 4, n0 + 3), (e0, n0 + 3)])[3]) == 4, "an open ring keeps its last corner"
    print("bake_building_heights self-test ok")


if __name__ == "__main__":
    main()
