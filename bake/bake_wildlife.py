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
  protected the protected areas (Miljødirektoratet Naturbase "Naturvernområder", tasks/plan_20261221_reserve_wildlife.md), by class:
            tag S seabird reserve, W wetland / bird sanctuary, N national park, F forest reserve, R other nature reserve,
            L landscape protection area; one entry per area (not merged), the higher classes first, so where two
            overlap the lookup's first hit is the higher class. names["protected"] = the areas' status-line labels
            ("FOKSTUMYRA NATURRESERVAT"), names["protected_piece"] = the label index of every piece in order. Kept as drawn (islets and water
            included: not clipped to the mainland), simplified to PROTECTED_TOLERANCE_M, pieces under PROTECTED_MIN_AREA_M2 dropped.

  places    place names for the status line (OpenStreetMap, ODbL): tag A mapped town / village / city area, V village node
            (700 m), T town (2 km), C city (5 km); a node's piece is its circle cut to its Voronoi cell among its class; first
            hit wins; names as in names["protected"].
  districts the same for the parts of towns: A mapped city district (admin_level 9/10: Oslo's bydeler) or suburb / quarter
            area, S suburb or quarter node (1 km).

File: "GTWA", u16 version 1, then deflate-raw of: uvarint length + UTF-8 JSON header ({"names": {"wild": [...]}, "sources": ...}),
uvarint layer count; per layer: uvarint name length, name, uvarint piece count; per piece: u8 tag, uvarint ring count; per ring:
uvarint point count, then (lat, lon) as zigzag varint deltas in 1e-4 degrees from the piece's previous point (0, 0 before
the first). A point is in a layer when it is inside an odd number of one piece's rings (pieces do not overlap, except in "protected": the first piece that holds the point counts).

Downloads (bake/README.md lists the URLs): ~/rally-bake/raw/wildlife/<name>/*.zip (vern: two ArcGIS REST JSON pages), unpacked into fresh folders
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
PROTECTED_TOLERANCE_M = 40
PROTECTED_MIN_AREA_M2 = 2e4   # 0.02 km²: a bird cell is 128 m
# (tag, test on verneform / verneplan), in priority order
PROTECTED_CLASSES = [
    ("S", lambda f, p: p == "VerneplanSjoefugl"),
    ("W", lambda f, p: p in ("VerneplanVatmark", "VerneplanMyr") or f in ("Dyrefredningsomrade", "Dyrelivsfredning", "BiotopvernVilt",
                       "PlanteOgDyrefredningsomraade", "PlanteOgDyrelivsfredning") or "Dyrelivsfredning" in f),
    ("N", lambda f, p: f == "Nasjonalpark"),
    ("F", lambda f, p: f == "Naturreservat" and p in ("Skogvern", "VerneplanLoevskog")),
    ("R", lambda f, p: f == "Naturreservat"),
    ("L", lambda f, p: f.startswith("Landskapsvernomraade")),
]
Q = 1e-4                   # degrees per coordinate step
SEASONS = [("spring", "varbeite"), ("summer", "sommerbeite"), ("autumn", "hostbeite"), ("autumnwinter", "hostvinterbeite"),
           ("winter", "vinterbeite")]
TO_LL = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)
TO_UTM = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)


def features(path, tmp, where=None, encoding=None, layer=None):
    """The features of a shapefile / GeoJSON / OSM layer as (properties, shapely geometry in EPSG:25833)."""
    out = os.path.join(tmp, f"{len(os.listdir(tmp))}.geojson")
    cmd = ["ogr2ogr", "-f", "GeoJSON", "-t_srs", "EPSG:25833", out, path] + ([layer] if layer else [])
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


def esri_polygon(rings):
    """An ArcGIS REST polygon (rings of [x, y]: outer rings clockwise, holes anticlockwise) as one valid shapely geometry (even-odd)."""
    g = None
    for r in rings:
        if len(r) < 4:
            continue
        p = shapely.make_valid(Polygon(r))
        g = p if g is None else g.symmetric_difference(p)
    return shapely.make_valid(g) if g is not None else Polygon()


# the reserve's name on the status line when the car drives in (owner 2026-12-21): "FOKSTUMYRA NATURRESERVAT"
PROTECTED_LABELS = [("Nasjonalpark", "NASJONALPARK"), ("Naturreservat", "NATURRESERVAT"),
                    ("Landskapsvernomraade", "LANDSKAPSVERNOMRÅDE"), ("Dyrefredningsomrade", "DYREFREDNINGSOMRÅDE"),
                    ("PlanteOgDyre", "PLANTE- OG DYRELIVSFREDNING"), ("Dyrelivsfredning", "DYRELIVSFREDNING"),
                    ("Biotopvern", "BIOTOPVERNOMRÅDE")]


def protected_label(name, form):
    """The status-line text of a protected area: its name in capitals and its kind ("FOKSTUMYRA NATURRESERVAT")."""
    name = (name or "").strip().upper()
    kind = next((k for f, k in PROTECTED_LABELS if form.startswith(f)), "")
    return name if not kind or name.endswith(kind) else f"{name} {kind}".strip()


def protected(work):
    """The protected areas, one entry per area: (tag, polygon in EPSG:25833, status-line label), the higher classes first.
    Areas are kept apart (not merged) so each piece knows its name; where two overlap, the lookup takes the first piece, so the
    higher class (and its name) wins."""
    order = {t: i for i, (t, _) in enumerate(PROTECTED_CLASSES)}
    areas = []
    for path in sorted(glob.glob(os.path.join(work, "vern", "vern_*.json"))):
        with open(path, encoding="utf-8") as f:
            d = json.load(f)
        for feat in d["features"]:
            a = feat["attributes"]
            form, plan = a.get("verneform") or "", a.get("verneplan") or ""
            if "Svalbard" in form or "JanMayen" in form:
                continue
            tag = next((t for t, test in PROTECTED_CLASSES if test(form, plan)), None)
            if tag is None or not feat.get("geometry"):
                continue
            areas.append((order[tag], tag, protected_label(a.get("navn"), form), a.get("naturvernId") or "",
                          esri_polygon(feat["geometry"]["rings"])))
    if not areas:
        sys.exit(f"protected: no areas in {os.path.join(work, 'vern')}")
    out, count = [], {t: 0 for t, _ in PROTECTED_CLASSES}
    for _, tag, label, _, g in sorted(areas, key=lambda x: x[:4]):
        g = shapely.make_valid(g.simplify(PROTECTED_TOLERANCE_M, preserve_topology=True))
        for p in polys(g):
            if p.area < PROTECTED_MIN_AREA_M2:
                continue
            out.append((ord(tag), Polygon(p.exterior, [h for h in p.interiors if Polygon(h).area >= PROTECTED_MIN_AREA_M2]), label))
        count[tag] += 1
    for t, n in count.items():
        log(f"protected {t}: {n} areas")
    return out


# place names on the status line when the car drives in (owner 2026-12-21: "place names of major places (suburbs in cities)
# should also be shown"): OSM place nodes by class, each the circle of its class radius cut to its Voronoi cell among the
# places of its class (so the nearest one within the radius wins), the most local class first; mapped areas before all.
PLACE_CLASSES = [("S", ("suburb", "quarter"), 1000), ("V", ("village",), 700), ("T", ("town",), 2000), ("C", ("city",), 5000)]  # S: districts
PLACE_AREAS = ("(boundary='administrative' AND admin_level IN ('9','10')) OR place IN ('suburb','quarter','city','town','village')")
PLACE_TOLERANCE_M = 25


def places(pbf, tmp):
    """Two layers, (places, districts), each a list of (tag, polygon in EPSG:25833, status-line name in capitals); first hit
    wins. places: mapped town / village / city areas (A), then the village, town and city nodes; districts: mapped city
    districts (Oslo's bydeler: admin_level 9/10) and suburb / quarter areas (A), then the suburb and quarter nodes. Two
    layers, so a suburb does not hide its town (the game names both, the town first). Hamlets, farms, neighbourhoods left out."""
    from shapely.geometry import MultiPoint
    from shapely.strtree import STRtree
    town, district = [], []
    areas = [(pr, g) for pr, g in features(pbf, tmp, where=PLACE_AREAS, layer="multipolygons") if (pr.get("name") or "").strip()]
    for pr, g in sorted(areas, key=lambda x: (x[1].area, x[0]["name"])):
        g = shapely.make_valid(g.simplify(PLACE_TOLERANCE_M, preserve_topology=True))
        out = town if pr.get("place") in ("city", "town", "village") else district
        out += [(ord("A"), p, pr["name"].strip().upper()) for p in polys(g) if p.area >= PROTECTED_MIN_AREA_M2]
    log(f"places: {len(areas)} mapped areas")
    kinds = [k for _, ks, _ in PLACE_CLASSES for k in ks]
    nodes = features(pbf, tmp, where="place IN (" + ",".join(f"'{k}'" for k in kinds) + ")", layer="points")
    for tag, ks, radius in PLACE_CLASSES:
        pts = sorted([(g, pr["name"].strip()) for pr, g in nodes if pr.get("place") in ks and (pr.get("name") or "").strip()],
                     key=lambda x: (x[0].x, x[0].y, x[1]))
        if not pts:
            continue
        geoms = [g for g, _ in pts]
        cells = [None] * len(pts)
        if len(pts) > 1:
            tree = STRtree(geoms)
            for cell in shapely.voronoi_polygons(MultiPoint(geoms), extend_to=MultiPoint(geoms).buffer(radius * 2).envelope).geoms:
                hit = tree.query(cell, predicate="contains")
                if len(hit) == 1:
                    cells[int(hit[0])] = cell
        out = district if tag == "S" else town
        for (g, name), cell in zip(pts, cells):
            c = g.buffer(radius, quad_segs=3)
            if cell is not None:
                c = shapely.make_valid(c.intersection(cell))
            out += [(ord(tag), p, name.upper()) for p in polys(c) if p.area >= PROTECTED_MIN_AREA_M2]
        log(f"places {tag}: {len(pts)} nodes, radius {radius} m")
    return town, district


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
    ap.add_argument("--osm", default=os.path.expanduser("~/rally-bake/raw/osm/norway-latest.osm.pbf"),
                    help="Geofabrik norway-latest.osm.pbf, for the place names (layer places)")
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
        layers.append(("protected", protected(a.work)))
        town, district = places(a.osm, tmp)
        layers += [("places", town), ("districts", district)]
    out_layers = []
    for name, pieces in layers:
        cutp = [(e[0], c, e[2] if len(e) > 2 else None) for e in pieces for c in cut(to_ll(e[1]))]
        if name in ("protected", "places", "districts"):   # each piece's name: names[name] (unique, sorted), names[name + "_piece"] (index per piece)
            labels = sorted({lab for _, _, lab in cutp})
            names[name] = labels
            at = {lab: i for i, lab in enumerate(labels)}
            names[name + "_piece"] = [at[lab] for _, _, lab in cutp]
        cutp = [(tag, c) for tag, c, _ in cutp]
        corners = sum(len(c.exterior.coords) - 1 + sum(len(h.coords) - 1 for h in c.interiors) for _, c in cutp)
        km2 = sum(e[1].area for e in pieces) / 1e6
        log(f"{name:13s} {len(pieces):5d} polygons {km2:8.0f} km2 -> {len(cutp):5d} pieces, {corners:6d} corners")
        out_layers.append((name, cutp))
    header = {"version": 1, "tolerance_m": TOLERANCE_M, "names": names, "bear_roam_m": BEAR_ROAM_M,
              "sources": "Landbruksdirektoratet (Reindrift: reinbeiteområde, årstidsbeite), NLOD; Miljødirektoratet "
                         "(Villreinområder, NLOD 2.0; Forvaltningsområder for rovdyr, NLOD; Naturvernområder, NLOD 2.0); "
                         "place names © OpenStreetMap contributors (ODbL)",
              "protected_tolerance_m": PROTECTED_TOLERANCE_M}
    data = encode(header, out_layers)
    os.makedirs(os.path.join(a.out, "wildlife"), exist_ok=True)
    path = os.path.join(a.out, "wildlife", "areas.gtwa")
    with open(path, "wb") as f:
        f.write(data)
    print(f"{path}: {len(data) / 1e3:.0f} kB")


if __name__ == "__main__":
    main()
