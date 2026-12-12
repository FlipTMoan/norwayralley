#!/usr/bin/env python3
"""
Where reindeer, bears and wolves live, from the official open data (tasks/plan_20261211_wildlife.md, "Official area data"),
for the Unity game's Actors/WildlifeAreas (it falls back to its hand-drawn polygons when the bundle has no such group).

  data/wildlife/areas.gtwa   one small binary file (format below), manifest group "wildlife" (bake_global.py)

Layers (lat/lon polygons, simplified to TOLERANCE_M in EPSG:25833, clipped to the mainland outline, cut into GRID_DEG cells):
  herding   the Sámi reindeer herding area (Landbruksdirektoratet "Reindrift - Reinbeiteområde": the six areas U Sør-Trøndelag/
            Hedmark, V Nord-Trøndelag, W Nordland, X Troms, Y Vest-Finnmark, Z Øst-Finnmark, tag = the letter) plus the seasonal
            pastures outside it (tame-reindeer herding south of it: Fram, Vågå, Lom, Filefjell ..., tag "T")
  spring, summer, autumn, autumnwinter, winter
            the seasonal pastures ("Reindrift - Årstidsbeite": vårbeite, sommerbeite, høstbeite, høstvinterbeite, vinterbeite)
  wild      the 24 wild reindeer areas (Miljødirektoratet "Villreinområder", funksjon = leveområde; tag = index into names)
  bear      the bear management areas (Miljødirektoratet "Forvaltningsområder for rovdyr", bjorn_forvaltningsomrade: where bears
            have priority, their breeding areas; tag = the carnivore management region 1-8)
  bearroam  the bear areas grown by BEAR_ROAM_M (bears, males above all, roam out of them; a game choice, not official data)
  wolf      the wolf zone (ulv_forvaltningsomrade, ulvesonen)

File: "GTWA", u16 version 1, then deflate-raw of: uvarint length + UTF-8 JSON header ({"names": {"wild": [...]}, "sources": ...}),
uvarint layer count; per layer: uvarint name length, name, uvarint piece count; per piece: u8 tag, uvarint ring count; per ring:
uvarint point count, then (lat, lon) as zigzag varint deltas in 1e-4 degrees from the piece's previous point (0, 0 before
the first). A point is in a layer when it is inside an odd number of one piece's rings (pieces do not overlap).

Downloads (bake/README.md lists the URLs): ~/rally-bake/raw/wildlife/<name>/*.zip, unpacked into fresh folders
~/rally-bake/work/wildlife/<name>/. Untrusted: run with python3 -I; ogr2ogr turns each into GeoJSON in EPSG:25833.

Usage:  python3 -I bake/bake_wildlife.py [--work ~/rally-bake/work/wildlife] [--out ~/rally-bake/data]
                                         [--outline unity/Assets/WebGLTemplates/Rally/norway-outline.json]
"""
import argparse, glob, json, os, struct, subprocess, sys, tempfile, time, zlib
import shapely
from shapely.geometry import shape, box, Polygon, MultiPolygon
from pyproj import Transformer

TOLERANCE_M = 250          # simplification (owner brief: 200-500 m)
PRE_SIMPLIFY_M = 50       # the raw layers (1.7 M corners) first, so unions and differences take seconds
MIN_AREA_M2 = 1e6          # pieces and holes smaller than 1 km² are dropped
GRID_DEG = (0.5, 1.0)      # pieces are cut into 0.5° lat x 1° lon cells (few corners each, fast to test)
BEAR_ROAM_M = 30000
Q = 1e-4                   # degrees per coordinate step
SEASONS = [("spring", "varbeite"), ("summer", "sommerbeite"), ("autumn", "hostbeite"), ("autumnwinter", "hostvinterbeite"),
           ("winter", "vinterbeite")]
TO_LL = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)
TO_UTM = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)


def features(path, tmp, where=None, encoding=None):
    """The features of a shapefile / GeoJSON as (properties, shapely geometry in EPSG:25833)."""
    out = os.path.join(tmp, f"{len(os.listdir(tmp))}.geojson")
    cmd = ["ogr2ogr", "-f", "GeoJSON", "-t_srs", "EPSG:25833", out, path]
    if where:
        cmd += ["-where", where]
    if encoding:
        cmd += ["-oo", f"ENCODING={encoding}"]
    subprocess.run(cmd, check=True)
    with open(out, encoding="utf-8") as f:
        fs = json.load(f)["features"]
    return [(f["properties"], shapely.make_valid(shape(f["geometry"]))) for f in fs if f.get("geometry")]


T0 = time.time()


def log(msg):
    print(f"{time.time() - T0:6.1f} s  {msg}", flush=True)


def one(work, name, pattern):
    hits = sorted(glob.glob(os.path.join(work, name, pattern)))
    if len(hits) != 1:
        sys.exit(f"{name}: expected one {pattern} in {os.path.join(work, name)}, found {len(hits)}")
    return hits[0]


def polys(g):
    """The polygons of a geometry (collections flattened, lines and points dropped)."""
    if g.is_empty:
        return []
    if isinstance(g, Polygon):
        return [g]
    if hasattr(g, "geoms"):
        return [p for x in g.geoms for p in polys(x)]
    return []


def tidy(g, mask):
    """Union -> simplified -> small bits dropped -> clipped to the mainland outline, as a list of polygons (EPSG:25833)."""
    g = shapely.make_valid(g).simplify(TOLERANCE_M, preserve_topology=True)
    keep = []
    for p in polys(shapely.make_valid(g)):
        if p.area < MIN_AREA_M2:
            continue
        p = Polygon(p.exterior, [h for h in p.interiors if Polygon(h).area >= MIN_AREA_M2])
        keep.append(p)
    return polys(shapely.make_valid(MultiPolygon(keep)).intersection(mask)) if keep else []


def to_ll(p):
    def ring(r):
        xs, ys = r.xy
        lon, lat = TO_LL.transform(list(xs), list(ys))
        return list(zip(lon, lat))
    return Polygon(ring(p.exterior), [ring(h) for h in p.interiors])


def cut(p):
    """A lat/lon polygon (x = lon) cut into the grid cells it touches."""
    dlat, dlon = GRID_DEG
    p = shapely.make_valid(p)   # reprojected corners can touch or cross where the simplified ring ran close
    x0, y0, x1, y1 = p.bounds
    out = []
    for i in range(int(y0 // dlat), int(y1 // dlat) + 1):
        for j in range(int(x0 // dlon), int(x1 // dlon) + 1):
            c = box(j * dlon, i * dlat, (j + 1) * dlon, (i + 1) * dlat)
            if p.intersects(c):
                out += polys(p.intersection(c))
    return out


def uvarint(v):
    b = bytearray()
    while True:
        x = v & 0x7F
        v >>= 7
        if v:
            b.append(x | 0x80)
        else:
            b.append(x)
            return bytes(b)


def zz(v):
    return uvarint((v << 1) ^ (v >> 63))


def encode_piece(tag, p):
    b = bytearray([tag & 0xFF])
    rings = [p.exterior] + list(p.interiors)
    b += uvarint(len(rings))
    plat = plon = 0
    for r in rings:
        pts = []
        for lon, lat in list(r.coords)[:-1]:   # without the closing point
            q = (round(lat / Q), round(lon / Q))
            if not pts or q != pts[-1]:
                pts.append(q)
        b += uvarint(len(pts))
        for la, lo in pts:
            b += zz(la - plat) + zz(lo - plon)
            plat, plon = la, lo
    return bytes(b)


def encode(header, layers):
    body = bytearray()
    hj = json.dumps(header, ensure_ascii=False, separators=(",", ":")).encode("utf-8")
    body += uvarint(len(hj)) + hj
    body += uvarint(len(layers))
    for name, pieces in layers:
        nb = name.encode("ascii")
        body += uvarint(len(nb)) + nb + uvarint(len(pieces))
        for tag, p in pieces:
            body += encode_piece(tag, p)
    z = zlib.compressobj(9, zlib.DEFLATED, -15)
    return b"GTWA" + struct.pack("<H", 1) + z.compress(bytes(body)) + z.flush()


def mainland(outline):
    rings = json.load(open(outline))
    ps = []
    for r in rings:
        xs, ys = TO_UTM.transform([p[1] for p in r], [p[0] for p in r])
        if len(xs) >= 3:
            ps.append(shapely.make_valid(Polygon(list(zip(xs, ys)))))
    return shapely.unary_union(ps)


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    ap = argparse.ArgumentParser()
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work/wildlife"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--outline", default=os.path.join(here, "..", "unity", "Assets", "WebGLTemplates", "Rally", "norway-outline.json"))
    a = ap.parse_args()
    mask = mainland(a.outline)
    layers, names = [], {}
    with tempfile.TemporaryDirectory() as tmp:
        # herding: the six Sámi areas by letter, then the seasonal pastures beyond them ("T")
        by = {}
        for props, g in features(one(a.work, "reindrift-reinbeiteomrade", "*.shp"), tmp):
            by.setdefault(props["omrkode"], []).append(g)
        sami = {k: shapely.unary_union(v).simplify(PRE_SIMPLIFY_M) for k, v in by.items()}
        log("herding areas read")
        seasons = {}
        for key, folder in SEASONS:
            seasons[key] = shapely.make_valid(shapely.unary_union([g for _, g in features(one(a.work, f"reindrift-{folder}", "*.shp"), tmp)])
                                              .simplify(PRE_SIMPLIFY_M))
            log(f"pasture {key} read")
        all_sami = shapely.unary_union(list(sami.values()))
        tame = shapely.unary_union([shapely.make_valid(g.difference(all_sami)) for g in seasons.values()])
        log("tame-reindeer pastures outside the Sámi area")
        herding = [(ord(k), p) for k, g in sorted(sami.items()) for p in tidy(g, mask)] + [(ord("T"), p) for p in tidy(tame, mask)]
        layers.append(("herding", herding))
        log("herding tidied")
        for key, _ in SEASONS:
            layers.append((key, [(0, p) for p in tidy(seasons[key], mask)]))
        # wild reindeer: the 24 living areas
        wild, wnames = [], []
        for props, g in sorted(features(one(a.work, "villrein", "*.json"), tmp, where="funksjon='leveområde'"),
                               key=lambda f: f[0].get("områdenavn") or ""):
            n = (props.get("områdenavn") or "").replace(" - Leveområde", "")
            wild += [(len(wnames), p) for p in tidy(g, mask)]
            wnames.append(n)
        names["wild"] = wnames
        layers.append(("wild", wild))
        # bears and wolves
        bears = features(one(a.work, "rovdyr-forvaltningsomrader", "bjorn_forvaltningsomrade.shp"), tmp, encoding="ISO-8859-1")
        layers.append(("bear", [(int(props.get("region") or 0), p) for props, g in bears for p in tidy(g, mask)]))
        roam = shapely.unary_union([g for _, g in bears]).buffer(BEAR_ROAM_M, quad_segs=8)
        layers.append(("bearroam", [(0, p) for p in tidy(roam, mask)]))
        wolf = shapely.unary_union([g for _, g in features(one(a.work, "rovdyr-forvaltningsomrader", "ulv_forvaltningsomrade.shp"), tmp,
                                                            encoding="ISO-8859-1")])
        layers.append(("wolf", [(0, p) for p in tidy(wolf, mask)]))
    out_layers = []
    for name, pieces in layers:
        cutp = [(tag, c) for tag, p in pieces for c in cut(to_ll(p))]
        corners = sum(len(c.exterior.coords) - 1 + sum(len(h.coords) - 1 for h in c.interiors) for _, c in cutp)
        km2 = sum(p.area for _, p in pieces) / 1e6
        log(f"{name:13s} {len(pieces):5d} polygons {km2:8.0f} km2 -> {len(cutp):5d} pieces, {corners:6d} corners")
        out_layers.append((name, cutp))
    header = {"version": 1, "tolerance_m": TOLERANCE_M, "names": names, "bear_roam_m": BEAR_ROAM_M,
              "sources": "Landbruksdirektoratet (Reindrift: reinbeiteområde, årstidsbeite), NLOD; Miljødirektoratet "
                         "(Villreinområder, NLOD 2.0; Forvaltningsområder for rovdyr, NLOD)"}
    data = encode(header, out_layers)
    os.makedirs(os.path.join(a.out, "wildlife"), exist_ok=True)
    path = os.path.join(a.out, "wildlife", "areas.gtwa")
    with open(path, "wb") as f:
        f.write(data)
    print(f"{path}: {len(data) / 1e3:.0f} kB")


if __name__ == "__main__":
    main()
