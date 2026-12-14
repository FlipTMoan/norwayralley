"""Sentinel-2 L2A palette calibration (tasks/plan_20261214_sentinel2_calibration.md).

Offline tool, not part of the bundle bake. Calibration only: no imagery is shipped; per-class median reflectance is
compared with the game's ground albedo. Run with the venv and -I (downloaded data is untrusted):

  ~/rally-bake/venv-s2/bin/python -I bake/s2cal/s2cal.py search  OUT_DIR       # STAC item lists (new empty dir)
  ~/rally-bake/venv-s2/bin/python -I bake/s2cal/s2cal.py sr16    OUT_DIR       # NIBIO SR16 WMS windows (new empty dir)
  ~/rally-bake/venv-s2/bin/python -I bake/s2cal/s2cal.py osm     OUT_DIR       # OSM landcover rasters from the local gpkg
  ~/rally-bake/venv-s2/bin/python -I bake/s2cal/s2cal.py windows STAC_DIR OUT_DIR   # windowed COG reads (new empty dir)
  ~/rally-bake/venv-s2/bin/python -I bake/s2cal/s2cal.py stats   WIN_DIR SR16_DIR OSM_DIR OUT.json

Credit: "Contains modified Copernicus Sentinel data 2025".
"""
import json, os, subprocess, sys, urllib.request
from concurrent.futures import ThreadPoolExecutor
import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
STAC = "https://earth-search.aws.element84.com/v1"
COLL = "sentinel-2-c1-l2a"
GPKG = os.path.expanduser("~/rally-bake/work/osm/norway.gpkg")
GDAL_ENV = dict(os.environ, PROJ_DATA=os.path.expanduser("~/anaconda3/share/proj"))   # the system ogr2ogr; the venv python runs with PROJ_DATA unset
SR16 = "https://wms.nibio.no/cgi-bin/sr16"   # the game's own source (Runtime/Geo/Landcover/Sr16Source.cs)
SIZE, CELL = 300, 10.0                        # 3 x 3 km at 10 m, EPSG:25833
YEARS, MONTHS, PER_MONTH = (2023, 2024, 2025), range(3, 11), 2
MIN_SUN, MAX_CLOUD, MIN_VALID = 15.0, 60.0, 0.4

# Classes (plan §6). 0 = unclassified.
CLASSES = {1: "conifer", 2: "deciduous", 3: "field", 4: "grass", 5: "heath", 6: "bog", 7: "rock", 8: "glacier", 9: "snow", 10: "open_fjell"}
FJELL_REGIONS = ("mountains", "finnmark")   # class 10 only there: unmapped open land above/beyond the forest = mostly heath
OSM_SQL = ("SELECT geom, CASE WHEN \"natural\"='glacier' THEN 8 WHEN \"natural\" IN ('bare_rock','scree') THEN 7 "
           "WHEN \"natural\"='wetland' THEN 6 WHEN \"natural\"='heath' THEN 5 WHEN landuse IN ('meadow','grass') OR \"natural\"='grassland' THEN 4 "
           "WHEN landuse='farmland' THEN 3 ELSE 0 END AS cls FROM multipolygons ORDER BY cls")
OSM_WHERE = ("landuse IN ('farmland','meadow','grass') OR \"natural\" IN ('heath','wetland','bare_rock','scree','glacier','grassland')")
SCL_KEEP = (4, 5, 11)          # vegetation, not vegetated, snow/ice
SCL_BAD = (0, 1, 2, 3, 7, 8, 9, 10)   # nodata, saturated, dark/topographic shadow, cloud shadow, unclassified, clouds, cirrus

# Sr16Colours.cs, ported.
SPECIES = [((0x52, 0xb0, 0x38), 1), ((0xcd, 0xaa, 0x65), 1), ((0xff, 0xdc, 0x82), 2)]   # spruce, pine -> conifer; deciduous
DENSITY = [(0xf7, 0xfc, 0xf5), (0xe5, 0xf5, 0xe0), (0xc7, 0xe9, 0xc0), (0xa1, 0xd9, 0x9b), (0x74, 0xc4, 0x76),
           (0x41, 0xab, 0x5d), (0x23, 0x8b, 0x45), (0x00, 0x6d, 0x2c), (0x00, 0x44, 0x1b), (0x00, 0x28, 0x0f)]


def areas():
    return json.load(open(os.path.join(HERE, "areas.json")))["areas"]


def bounds25833(lon, lat):
    from rasterio.warp import transform
    (e,), (n,) = transform("EPSG:4326", "EPSG:25833", [lon], [lat])
    e, n = round(e / CELL) * CELL, round(n / CELL) * CELL
    h = SIZE * CELL / 2
    return e - h, n - h, e + h, n + h


def sr16_classes(rgba_species, rgba_density):
    """(4,H,W) uint8 species + density PNG pixels -> tree class (0/1/2) and crown 0..1, as Sr16Colours.cs."""
    sp = rgba_species.astype(int); de = rgba_density.astype(int)
    tree = np.zeros(sp.shape[1:], np.uint8); best = np.full(sp.shape[1:], 90)
    for (r, g, b), c in SPECIES:
        d = abs(sp[0] - r) + abs(sp[1] - g) + abs(sp[2] - b)
        m = d < best; tree[m] = c; best[m] = d[m]
    tree[sp[3] < 64] = 0
    ds = np.stack([abs(de[0] - r) + abs(de[1] - g) + abs(de[2] - b) for r, g, b in DENSITY])
    idx, dmin = ds.argmin(0), ds.min(0)
    crown = np.where((dmin > 120) | (de[3] < 64), 0.0, (idx + 0.5) / len(DENSITY))
    return tree, crown


def erode(mask, px=2):
    """Drop pixels within px of the class edge (mixed pixels)."""
    m = mask.copy()
    for _ in range(px):
        e = m.copy()
        e[1:] &= m[:-1]; e[:-1] &= m[1:]; e[:, 1:] &= m[:, :-1]; e[:, :-1] &= m[:, 1:]
        e[0] = e[-1] = False; e[:, 0] = e[:, -1] = False
        m = e
    return m


def class_map(tree, crown, osm, fjell=False):
    """Per-pixel class: SR16 forest where crown >= 0.5, OSM open classes where crown < 0.25 (plan §6); in the fjell
    regions land with neither SR16 forest nor an OSM class is 'open_fjell' (OSM rarely maps heath there)."""
    cls = np.zeros(osm.shape, np.uint8)
    if fjell: cls[(crown == 0) & (tree == 0) & (osm == 0)] = 10
    open_ = crown < 0.25
    cls[open_ & (osm > 0)] = osm[open_ & (osm > 0)]
    cls[(crown >= 0.5) & (tree == 1)] = 1
    cls[(crown >= 0.5) & (tree == 2)] = 2
    out = np.zeros_like(cls)
    for c in np.unique(cls):
        if c: out[erode(cls == c)] = c
    return out


def reflectance(dn, scale=1e-4, offset=-0.1):
    """Collection-1 L2A DN -> BOA reflectance (scale/offset from the asset's raster:bands; 0 = nodata)."""
    r = dn.astype(np.float32) * scale + offset
    r[dn == 0] = np.nan
    return r


def scl_masks(scl):
    """(valid non-snow, snow) pixel masks from the scene classification, clouds/shadows buffered by 2 px (40 m)."""
    bad = np.isin(scl, (3, 8, 9, 10))
    for _ in range(2):      # dilate the cloud/shadow mask
        d = bad.copy()
        d[1:] |= bad[:-1]; d[:-1] |= bad[1:]; d[:, 1:] |= bad[:, :-1]; d[:, :-1] |= bad[:, 1:]
        bad = d
    ok = ~bad & ~np.isin(scl, SCL_BAD)
    return ok & np.isin(scl, (4, 5)), ok & (scl == 11)


# --- tonemapping for report swatches (plan §7): noon-lit albedo through ACES (Narkowicz fit of the URP ACES mode) ---
LIT = 2.0   # ~ NoonIntensity 2.2 * sin(45 deg) + ambient ~0.45; no post exposure in WorldStyleSO


def aces(x):
    x = np.asarray(x, float) * 0.6
    return np.clip(x * (2.51 * x + 0.03) / (x * (2.43 * x + 0.59) + 0.14), 0, 1)


def srgb_encode(l):
    l = np.clip(np.asarray(l, float), 0, 1)
    return np.where(l <= 0.0031308, 12.92 * l, 1.055 * l ** (1 / 2.4) - 0.055)


def srgb_decode(s):
    s = np.asarray(s, float)
    return np.where(s <= 0.04045, s / 12.92, ((s + 0.055) / 1.055) ** 2.4)


def swatch(albedo):
    """Linear albedo -> displayed sRGB 0..1 (lit, ACES, encoded)."""
    return srgb_encode(aces(np.asarray(albedo, float) * LIT))


def lab(srgb):
    l = srgb_decode(srgb)
    M = np.array([[0.4124, 0.3576, 0.1805], [0.2126, 0.7152, 0.0722], [0.0193, 0.1192, 0.9505]])
    xyz = M @ l / np.array([0.95047, 1.0, 1.08883])
    f = np.where(xyz > 0.008856, np.cbrt(xyz), 7.787 * xyz + 16 / 116)
    return np.array([116 * f[1] - 16, 500 * (f[0] - f[1]), 200 * (f[1] - f[2])])


def de2000(l1, l2):
    L1, a1, b1 = l1; L2, a2, b2 = l2
    C1, C2 = np.hypot(a1, b1), np.hypot(a2, b2); Cb = (C1 + C2) / 2
    G = 0.5 * (1 - np.sqrt(Cb ** 7 / (Cb ** 7 + 25 ** 7)))
    a1p, a2p = a1 * (1 + G), a2 * (1 + G)
    C1p, C2p = np.hypot(a1p, b1), np.hypot(a2p, b2)
    h1, h2 = np.degrees(np.arctan2(b1, a1p)) % 360, np.degrees(np.arctan2(b2, a2p)) % 360
    dL, dC = L2 - L1, C2p - C1p
    dh = h2 - h1
    dh = dh - 360 if dh > 180 else dh + 360 if dh < -180 else dh
    if C1p * C2p == 0: dh = 0
    dH = 2 * np.sqrt(C1p * C2p) * np.sin(np.radians(dh / 2))
    Lb, Cbp = (L1 + L2) / 2, (C1p + C2p) / 2
    hb = h1 + h2 if C1p * C2p == 0 else ((h1 + h2 + 360) / 2 if abs(h1 - h2) > 180 else (h1 + h2) / 2)
    T = 1 - 0.17 * np.cos(np.radians(hb - 30)) + 0.24 * np.cos(np.radians(2 * hb)) + 0.32 * np.cos(np.radians(3 * hb + 6)) - 0.2 * np.cos(np.radians(4 * hb - 63))
    SL = 1 + 0.015 * (Lb - 50) ** 2 / np.sqrt(20 + (Lb - 50) ** 2); SC = 1 + 0.045 * Cbp; SH = 1 + 0.015 * Cbp * T
    RT = -2 * np.sqrt(Cbp ** 7 / (Cbp ** 7 + 25 ** 7)) * np.sin(np.radians(60 * np.exp(-(((hb - 275) / 25) ** 2))))
    return float(np.sqrt((dL / SL) ** 2 + (dC / SC) ** 2 + (dH / SH) ** 2 + RT * (dC / SC) * (dH / SH)))


# --- commands ---
def fresh(d):
    os.makedirs(d, exist_ok=False)   # each download in its own new directory
    return d


def cmd_search(out):
    from pystac_client import Client
    fresh(out); c = Client.open(STAC)
    for a in areas():
        picks = []
        for y in YEARS:
            items = c.search(collections=[COLL], intersects={"type": "Point", "coordinates": [a["lon"], a["lat"]]},
                             datetime=f"{y}-03-01/{y}-10-31", query={"eo:cloud_cover": {"lt": MAX_CLOUD}}).item_collection()
            by = {}
            for it in items:
                p = it.properties
                if p.get("view:sun_elevation", 0) < MIN_SUN: continue
                by.setdefault((y, int(p["datetime"][5:7])), []).append(it)
            for (yy, m), its in sorted(by.items()):
                seen, n = set(), 0
                for it in sorted(its, key=lambda i: i.properties["eo:cloud_cover"]):
                    day = it.properties["datetime"][:10]
                    if day in seen: continue
                    seen.add(day); n += 1
                    picks.append({"id": it.id, "date": day, "month": m, "cloud": it.properties["eo:cloud_cover"],
                                  "sun": it.properties["view:sun_elevation"],
                                  "assets": {k: it.assets[k].href for k in ("red", "green", "blue", "nir", "scl")},
                                  "bands": it.assets["red"].extra_fields.get("raster:bands", [{}])[0]})
                    if n >= PER_MONTH * 2: break   # spare candidates: half are cloudy over the window
        json.dump(picks, open(os.path.join(out, a["id"] + ".json"), "w"), indent=0)
        print(a["id"], len(picks), flush=True)


def cmd_sr16(out):
    fresh(out)
    for a in areas():
        b = bounds25833(a["lon"], a["lat"])
        for layer in ("SRRTRESLAG", "SRRKRONEDEK"):
            url = (f"{SR16}?SERVICE=WMS&VERSION=1.3.0&REQUEST=GetMap&LAYERS={layer}&STYLES=&CRS=EPSG%3A25833"
                   f"&BBOX={b[0]:.1f}%2C{b[1]:.1f}%2C{b[2]:.1f}%2C{b[3]:.1f}&WIDTH={SIZE}&HEIGHT={SIZE}&FORMAT=image%2Fpng&TRANSPARENT=TRUE")
            data = urllib.request.urlopen(url, timeout=60).read()
            open(os.path.join(out, f"{a['id']}_{layer}.png"), "wb").write(data)
        print(a["id"], flush=True)


def cmd_osm(out):
    from rasterio.warp import transform
    os.makedirs(out, exist_ok=False)
    inv = lambda e, n: tuple(v[0] for v in transform("EPSG:25833", "EPSG:4326", [e], [n]))
    for a in areas():
        b = bounds25833(a["lon"], a["lat"])
        lo = inv(b[0] - 500, b[1] - 500); hi = inv(b[2] + 500, b[3] + 500)
        g = os.path.join(out, a["id"] + ".gpkg"); t = os.path.join(out, a["id"] + ".img")   # ENVI: rasterio 1.5 rejects the anaconda GTiff writer's shared empty strips
        subprocess.run(["ogr2ogr", "-f", "GPKG", g, GPKG, "multipolygons", "-spat", str(lo[0]), str(lo[1]), str(hi[0]), str(hi[1]),
                        "-where", OSM_WHERE, "-t_srs", "EPSG:25833", "-nln", "multipolygons"], check=True, env=GDAL_ENV)
        subprocess.run(["gdal_rasterize", "-q", "-dialect", "SQLite", "-sql", OSM_SQL, "-a", "cls", "-of", "ENVI", "-te", *map(str, b),
                        "-tr", str(CELL), str(CELL), "-ot", "Byte", "-init", "0", "-a_srs", "EPSG:25833", g, t], check=True, env=GDAL_ENV)
        print(a["id"], flush=True)


def read_window(pick, b):
    import rasterio
    from rasterio.vrt import WarpedVRT
    from rasterio.enums import Resampling
    from rasterio.transform import from_origin
    tr = from_origin(b[0], b[3], CELL, CELL)
    out = {}
    for k in ("red", "green", "blue", "nir", "scl"):
        with rasterio.open(pick["assets"][k]) as src, WarpedVRT(src, crs="EPSG:25833", transform=tr, width=SIZE, height=SIZE,
                                                                 resampling=Resampling.nearest, nodata=0) as v:
            out[k] = v.read(1)
            if k == "scl":
                ok, ok_snow = scl_masks(out[k])
                if (ok | ok_snow).mean() < MIN_VALID: return None   # skip the other bands: window too cloudy
    return out


def cmd_windows(stac_dir, out):
    import rasterio
    fresh(out)
    env = rasterio.Env(GDAL_DISABLE_READDIR_ON_OPEN="EMPTY_DIR", AWS_NO_SIGN_REQUEST="YES", GDAL_HTTP_MAX_RETRY="3",
                       GDAL_HTTP_RETRY_DELAY="2", CPL_VSIL_CURL_ALLOWED_EXTENSIONS=".tif")
    for a in areas():
        picks = json.load(open(os.path.join(stac_dir, a["id"] + ".json")))
        b = bounds25833(a["lon"], a["lat"]); d = os.path.join(out, a["id"]); os.makedirs(d)
        kept = {}

        def one(p):
            with env:
                try: return p, read_window(p, b)
                except Exception as e: print("  fail", p["id"], e, flush=True); return p, None
        # scl first in order of cloudiness; stop per month once PER_MONTH usable windows are in
        with ThreadPoolExecutor(6) as ex:
            for p, w in ex.map(one, picks):
                key = (p["date"][:4], p["month"])
                if w is None or kept.get(key, 0) >= PER_MONTH: continue
                kept[key] = kept.get(key, 0) + 1
                np.savez_compressed(os.path.join(d, p["date"] + ".npz"), **w,
                                    meta=np.array(json.dumps({"id": p["id"], "month": p["month"], "bands": p["bands"]})))
        print(a["id"], sum(kept.values()), "windows", flush=True)


def cmd_stats(win_dir, sr16_dir, osm_dir, out_json):
    import rasterio
    res = []
    for a in areas():
        with rasterio.open(os.path.join(sr16_dir, a["id"] + "_SRRTRESLAG.png")) as s, \
             rasterio.open(os.path.join(sr16_dir, a["id"] + "_SRRKRONEDEK.png")) as dd:
            sp, de = s.read(), dd.read()
        if sp.shape[0] == 3: sp = np.concatenate([sp, np.full((1,) + sp.shape[1:], 255, np.uint8)])
        if de.shape[0] == 3: de = np.concatenate([de, np.full((1,) + de.shape[1:], 255, np.uint8)])
        tree, crown = sr16_classes(sp, de)
        with rasterio.open(os.path.join(osm_dir, a["id"] + ".img")) as o: osm = o.read(1)
        cls = class_map(tree, crown, osm, a["region"] in FJELL_REGIONS)
        pool = {}
        d = os.path.join(win_dir, a["id"])
        for f in sorted(os.listdir(d)):
            z = np.load(os.path.join(d, f), allow_pickle=False)
            meta = json.loads(str(z["meta"])); bd = meta["bands"]
            sc, off = bd.get("scale", 1e-4), bd.get("offset", -0.1)
            rgbn = [reflectance(z[k], sc, off) for k in ("red", "green", "blue", "nir")]
            ok, snow = scl_masks(z["scl"])
            for c in CLASSES:
                m = snow if c == 9 else ok & (cls == c)
                if m.sum() < 50: continue
                px = np.stack([r[m] for r in rgbn], 1); px = px[~np.isnan(px).any(1)]
                pool.setdefault((c, meta["month"]), []).append(px)
        for (c, m), lst in sorted(pool.items()):
            px = np.concatenate(lst)
            ndvi = (px[:, 3] - px[:, 0]) / np.maximum(px[:, 3] + px[:, 0], 1e-4)
            res.append({"area": a["id"], "region": a["region"], "class": CLASSES[c], "month": m, "scenes": len(lst),
                        "pixels": int(len(px)), "median": np.median(px[:, :3], 0).round(4).tolist(),
                        "p25": np.percentile(px[:, :3], 25, 0).round(4).tolist(), "p75": np.percentile(px[:, :3], 75, 0).round(4).tolist(),
                        "ndvi": round(float(np.median(ndvi)), 3)})
        print(a["id"], flush=True)
    json.dump(res, open(out_json, "w"), indent=0)


if __name__ == "__main__":
    {"search": cmd_search, "sr16": cmd_sr16, "osm": cmd_osm, "windows": cmd_windows, "stats": cmd_stats}[sys.argv[1]](*sys.argv[2:])
