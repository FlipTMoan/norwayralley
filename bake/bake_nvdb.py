#!/usr/bin/env python3
"""
NVDB pages (download_nvdb.py) → GTND cells, group "nvdb" (tasks/plan_20261208_bundled_data.md).

Pass 1, per type: every object of the downloaded pages → layer "nvdb<type>" pieces per 8 km cell, written to
<work>/pieces/<type>/<i>_<j>.raw (so memory holds one type at a time).
Pass 2: the pieces of each cell joined into <out>/nvdb/<i>_<j>.gtnd.

Kept per object: geometry (EPSG:25833 + height, 0.5 m / 0.1 m), the properties the games read (KEEP_PROPS) or, for
the types added on 2026-12-08, every text / number property but bookkeeping ones, a few location values the games
read (as "_side", "_dir", "_tg", "_al" in the attribute set), relations, and for speed cameras the whole location.

Speed cameras (162, 2026-12-17): the traffic direction each box watches, "rally:travel": [dE, dN] in its extra (an empty list when
the lookup gives no direction), from the vegnett lookup the Unity game made live at every start (NvdbSpeedCameras.Meter: the point
0.0005 further along the box's veglenkesekvens, metering direction flipped for a stedfesting MOT it and for "Mot metreringsretning").
Asked once per box (~450, one at a time, 0.5 s apart) and kept in <raw>/nvdb-meter/; a failed lookup leaves the key out, so the
game asks live for that box only.

Usage:  python3 -I bake/bake_nvdb.py [--raw ~/rally-bake/raw] [--work ~/rally-bake/work] [--out ~/rally-bake/data] [--types 96,105] [--join-only]
        [--no-meter] (162 without "rally:travel": no vegnett lookups)
"""
import argparse, glob, gzip, json, os, re, sys, time, collections
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd

CELL = 8192
# Lines and areas: Douglas-Peucker at 1 m and no heights (neither game reads an NVDB line's heights; the JS game reads a
# sign's). Measured on the speed limits 2026-12-08: the full surveyed lines with heights made 105 alone 101 MB;
# 1 m + no heights is 31 % of that.
LINE_SIMPLIFY_M = 1.0
# Line types that keep their surveyed heights (Unity reads them, 2026-12-14): 67 Tunnelløp, the road's height through a tube
# (Rally.Roads.Tunnels.NvdbFloor). Simplified at 1 m in plan like the others; each kept vertex keeps its own height.
Z_LINE_TYPES = {67}
# Properties both games read (unity/Assets/_Rally/Runtime/Geo/Signs/*.cs, legacy-js/src/signs.js, roads.js).
KEEP_PROPS = {9527, 1894, 1958, 1147, 11583, 2021, 1883, 1874, 1272, 1216, 3895, 10020, 1338, 9522, 5128, 7570, 1273,
              1875, 9519, 9520, 5530, 1970, 1714, 1271, 1910, 5556, 9800, 5555, 9537}
EXISTING_TYPES = {96, 105, 241, 838, 583, 87, 181, 86, 89, 90, 91, 162, 823}
FULL_LOCATION_TYPES = {162, 823}
# Long lines read whole from global/global.gtnd (bake_global.py), never per cell: the 18 tourist routes cost 11.6 MB
# copied into each of the 1137 cells along them (2026-12-08); ferry connections likewise.
GLOBAL_ONLY_TYPES = {777, 770}
# The location values each type's parser reads (signs: the side of the road; road lines: road-user group and separated
# carriageways); the new types keep side and direction for later use.
LOC_KEYS = {96: ("_side",), 105: ("_tg", "_al"), 241: ("_tg", "_al"), 838: ("_tg", "_al"), 583: ("_tg", "_al"),
            87: (), 181: (), 86: (), 89: (), 90: (), 91: (), 162: (), 823: ()}
NEW_TYPE_LOC_KEYS = ("_side", "_dir")
DROP_NAME = re.compile(r"Prosjekt|Arkiv|Eier|Vedlikeholdsansvarlig|Vedtaksnummer|Tilleggsinformasjon|Beregningsinfo|"
                       r"\bID\b|_ID|, id|Brutus|^Utgår|Kommentar|Merknad|tidsbegrenset|Etablerings|Registreringsdato|"
                       r"Dokumentasjon|Assosierte|Leverandør|Produsent|Kontrakt", re.I)
KEEP_KIND = ("Tekst", "Flyttall", "Heltall", "Boolsk", "Kortdato")


def wanted_props(catalog):
    """Per new type the property ids worth keeping (by the catalogue's kind and name)."""
    out = {}
    for t in catalog:
        keep = set()
        for p in t.get("egenskapstyper", []):
            kind = p.get("egenskapstype", "")
            if kind.startswith(KEEP_KIND) and not kind.startswith("Kortdato") and not DROP_NAME.search(p.get("navn", "")):
                keep.add(p["id"])
        out[t["id"]] = keep
    return out


WKT_RE = re.compile(r"^\s*([A-Z]+)\s*(Z|M|ZM)?\s*\(", re.I)


def parse_wkt(wkt):
    """(gtype, parts) of an NVDB WKT in 25833 (+ height)."""
    m = WKT_RE.match(wkt or "")
    if not m:
        return None
    kind = m.group(1).upper()
    body = wkt[m.end() - 1:]

    def ring(s):
        pts = []
        for tup in s.split(","):
            v = tup.split()
            if len(v) < 2:
                continue
            pts.append((float(v[0]), float(v[1]), float(v[2]) if len(v) > 2 else None))
        return pts

    if kind == "POINT":
        return gtnd.POINT, [(0, ring(body.strip("() ")))]
    if kind == "MULTIPOINT":
        # 19 490 of the 50 825 place names (343) are MULTIPOINT, a few metres apart; the games want one position per
        # name, so the first point stands for it (the bundle check found them all missing, 2026-12-08).
        first = re.findall(r"[-0-9.]+(?:\s+[-0-9.]+){1,2}", body)
        return (gtnd.POINT, [(0, ring(first[0]))]) if first else None
    if kind == "LINESTRING":
        return gtnd.LINESTRING, [(0, ring(body.strip("() ")))]
    if kind == "MULTILINESTRING":
        return gtnd.MULTILINESTRING, [(0, ring(s)) for s in re.findall(r"\(([^()]*)\)", body)]
    if kind == "POLYGON":
        rings = re.findall(r"\(([^()]*)\)", body)
        return gtnd.POLYGON, [(0 if k == 0 else 1, ring(s)) for k, s in enumerate(rings)]
    if kind == "MULTIPOLYGON":
        parts = []
        for poly in re.findall(r"\((\([^()]*\)(?:\s*,\s*\([^()]*\))*)\)", body):
            for k, s in enumerate(re.findall(r"\(([^()]*)\)", poly)):
                parts.append((0 if k == 0 else 1, ring(s)))
        return gtnd.MULTIPOLYGON, parts
    return None


def convert(o, type_id, keep):
    geo = parse_wkt((o.get("geometri") or {}).get("wkt"))
    if not geo or not geo[1] or not geo[1][0][1]:
        return None
    attrs = {}
    for e in o.get("egenskaper", []):
        pid, v = e.get("id"), e.get("verdi")
        if v is None or isinstance(v, (dict, list)):
            continue
        if (pid in KEEP_PROPS) if type_id in EXISTING_TYPES else (pid in keep):
            if isinstance(v, str) and v[:5] in ("POINT", "LINES", "POLYG", "MULTI"):
                continue
            attrs[str(pid)] = v
    loc = o.get("lokasjon") or {}
    st = (loc.get("stedfestinger") or [{}])[0]
    if st.get("sideposisjon"):
        attrs["_side"] = st["sideposisjon"]
    if st.get("retning"):
        attrs["_dir"] = st["retning"]
    ref = (loc.get("vegsystemreferanser") or [{}])[0]
    strek = ref.get("strekning") or {}
    if strek.get("trafikantgruppe"):
        attrs["_tg"] = strek["trafikantgruppe"]
    if strek.get("adskilte_løp"):
        attrs["_al"] = strek["adskilte_løp"]
    rels = []
    for side_name, side in (("foreldre", 0), ("barn", 1)):
        for r in (o.get("relasjoner") or {}).get(side_name, []):
            tid = (r.get("type") or {}).get("id")
            ids = [int(i) for i in r.get("vegobjekter", []) if isinstance(i, (int, float))]
            if tid and ids:
                rels.append((side, int(tid), ids))
    for k in [k for k in attrs if k.startswith("_") and k not in LOC_KEYS.get(type_id, NEW_TYPE_LOC_KEYS)]:
        del attrs[k]
    extra = {"lokasjon": loc} if type_id in FULL_LOCATION_TYPES and loc else None
    return gtnd.Obj(int(o["id"]), geo[0], geo[1], attrs, rels, extra)


VEG_URL = "https://nvdbapiles.atlas.vegvesen.no/vegnett/api/v4/veg"
METER_STEP = 0.0005   # NvdbSpeedCameras.MeterStep
CONTROL_PROP = 9527   # Kontrollretning


def travel_of(o, cache_dir):
    """NvdbSpeedCameras.Meter + TravelOf at bake time: [dE, dN] (unit) of the traffic the box watches, [] when the lookup gives no
    direction, None when the box has no control direction or placement (the game skips those too) or the lookup failed."""
    import math, urllib.request, download_nvdb
    ctl = next((e.get("verdi") for e in o.get("egenskaper", []) if e.get("id") == CONTROL_PROP), None)
    if not isinstance(ctl, str) or not (ctl.startswith("Med") or ctl.startswith("Mot")):
        return None
    loc = o.get("lokasjon") or {}
    st = (loc.get("stedfestinger") or [{}])[0]
    seq, rel = st.get("veglenkesekvensid"), st.get("relativPosisjon")
    road = parse_wkt((loc.get("geometri") or {}).get("wkt")) or parse_wkt((o.get("geometri") or {}).get("wkt"))
    if not seq or rel is None or not road or road[0] != gtnd.POINT:
        return None
    back = rel + METER_STEP > 1
    at = f"{(rel - METER_STEP if back else rel + METER_STEP):.8f}@{int(seq)}"
    path = os.path.join(cache_dir, at.replace("@", "_") + ".json")
    if not os.path.exists(path):
        try:
            req = urllib.request.Request(f"{VEG_URL}?veglenkesekvens={at}&srid=5973", headers=download_nvdb.HEADERS)
            with urllib.request.urlopen(req, timeout=30) as r:
                body = r.read()
            json.loads(body)
        except Exception as e:
            print(f"  speed camera {o.get('id')}: metering lookup failed ({e})", flush=True)
            return None
        os.makedirs(cache_dir, exist_ok=True)
        with open(path, "wb") as f:
            f.write(body)
        time.sleep(0.5)
    along = parse_wkt((json.load(open(path, encoding="utf-8")).get("geometri") or {}).get("wkt"))
    if not along:
        return None
    (x0, y0, _), (x1, y1, _) = road[1][0][1][0], along[1][0][1][0]
    dx, dy = x1 - x0, y1 - y0
    n = math.hypot(dx, dy)
    if n < 1e-3:
        return []
    sign = (-1 if back else 1) * (-1 if st.get("retning") == "MOT" else 1) * (-1 if ctl.startswith("Mot") else 1)
    return [round(sign * dx / n, 5), round(sign * dy / n, 5)]


def cells_of(obj):
    xs = [p[0] for _, pts in obj.parts for p in pts]
    ys = [p[1] for _, pts in obj.parts for p in pts]
    i0, j0 = gtnd.cell_of(min(xs), min(ys), CELL)
    i1, j1 = gtnd.cell_of(max(xs), max(ys), CELL)
    return [(i, j) for i in range(i0, i1 + 1) for j in range(j0, j1 + 1)]


def bake_type(type_id, raw_dir, work, keep, meter=True):
    pages = sorted(glob.glob(os.path.join(raw_dir, "nvdb", str(type_id), "*.json.gz")))
    if not pages:
        return 0, 0
    by_cell = collections.defaultdict(list)
    seen, n = set(), 0
    for p in pages:
        with gzip.open(p, "rb") as f:
            data = json.load(f)
        for o in data.get("objekter", []):
            if o.get("id") in seen:
                continue
            seen.add(o.get("id"))
            obj = convert(o, type_id, keep)
            if obj is None:
                continue
            if type_id == 162 and meter and obj.extra is not None:
                travel = travel_of(o, os.path.join(raw_dir, "nvdb-meter"))
                if travel is not None:
                    obj.extra["rally:travel"] = travel
            n += 1
            for c in cells_of(obj):
                by_cell[c].append(obj)
    # Point layers keep heights; line / area layers are simplified and flat (decided by what most of the type's objects are).
    everyone_list = list({o.id: o for objs in by_cell.values() for o in objs}.values())
    points = sum(1 for o in everyone_list if o.gtype == gtnd.POINT)
    zq = 0.1 if points * 2 >= len(everyone_list) or type_id in Z_LINE_TYPES else 0
    if not zq or type_id in Z_LINE_TYPES:
        import shapely
        for o in everyone_list:
            parts = []
            for role, pts in o.parts:
                if len(pts) > 2:
                    g = shapely.LineString([(p[0], p[1]) for p in pts]).simplify(LINE_SIMPLIFY_M, preserve_topology=False)
                    new = [tuple(c) for c in g.coords]
                    if type_id in Z_LINE_TYPES:   # the kept vertices are original ones: take their heights back
                        zs = {(p[0], p[1]): p[2] for p in pts}
                        new = [(c[0], c[1], zs.get((c[0], c[1]))) for c in new]
                    if o.gtype not in gtnd.ROLED or len(new) >= 4:
                        pts = new
                parts.append((role, [tuple(p) if zq else (p[0], p[1]) for p in pts]))
            o.parts = parts
    d = os.path.join(work, "pieces", str(type_id))
    os.makedirs(d, exist_ok=True)
    for f in glob.glob(os.path.join(d, "*.raw")):
        os.remove(f)
    # One dictionary of the common values per layer for all of Norway (fetched once by the games); rare values stay in the cell.
    everyone = {o.id: o for objs in by_cell.values() for o in objs}.values()
    gdict = gtnd.build_global_dict(everyone, 2)
    ddir = os.path.join(work, "dict")
    os.makedirs(ddir, exist_ok=True)
    with open(os.path.join(ddir, f"nvdb{type_id}.json"), "w", encoding="utf-8") as f:
        json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
    total = 0
    for (i, j), objs in by_cell.items():
        objs.sort(key=lambda o: (int(o.parts[0][1][0][1] // 256), o.parts[0][1][0][0]))
        raw = gtnd.encode_layer(objs, "25833", 0.5, zq, (i * CELL, j * CELL), {"type": type_id}, gdict, f"nvdb{type_id}")
        with open(os.path.join(d, f"{i}_{j}.raw"), "wb") as f:
            f.write(raw)
        total += len(raw)
    return n, len(by_cell)


def join(work, out):
    cells = collections.defaultdict(list)
    for f in glob.glob(os.path.join(work, "pieces", "*", "*.raw")):
        t = os.path.basename(os.path.dirname(f))
        cells[os.path.basename(f)[:-4]].append((int(t), f))
    d = os.path.join(out, "nvdb")
    os.makedirs(d, exist_ok=True)
    sizes = collections.Counter()
    total = 0
    for key, layers in cells.items():
        layers.sort()
        blobs = [(f"nvdb{t}", open(f, "rb").read()) for t, f in layers]
        total += gtnd.write_cell(os.path.join(d, key + ".gtnd"), blobs)
        for name, raw in blobs:   # packed size per layer, for the report
            import zlib
            c = zlib.compressobj(9, zlib.DEFLATED, -15, 9)
            sizes[name] += len(c.compress(raw) + c.flush())
    return len(cells), total, sizes


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--types", default="")
    ap.add_argument("--join-only", action="store_true")
    ap.add_argument("--no-meter", action="store_true")
    a = ap.parse_args()
    catalog = json.load(open(os.path.join(a.raw, "catalog", "vegobjekttyper.json")))
    keep = wanted_props(catalog)
    if not a.join_only:
        done = [int(os.path.basename(os.path.dirname(f))) for f in glob.glob(os.path.join(a.raw, "nvdb", "*", "DONE"))]
        types = [int(t) for t in a.types.split(",")] if a.types else sorted(set(done) - GLOBAL_ONLY_TYPES)
        for t in types:
            t0 = time.time()
            n, c = bake_type(t, a.raw, a.work, keep.get(t, set()), not a.no_meter)
            print(f"type {t}: {n} objects in {c} cells, {time.time() - t0:.0f}s", flush=True)
    n, total, sizes = join(a.work, a.out)
    import shutil, zlib
    os.makedirs(os.path.join(a.out, "dict"), exist_ok=True)
    dict_bytes = 0
    # Only the dictionaries of the layers just joined (nvdb<type> with pieces): the work folder also holds other bakes' dictionaries
    # (roads, osm*, nvdb343 from bake_global), and copying an older one over the bundle's broke every road cell (2026-12-15).
    joined = {"nvdb" + os.path.basename(d) for d in glob.glob(os.path.join(a.work, "pieces", "*"))}
    for f in glob.glob(os.path.join(a.work, "dict", "*.json")):
        if os.path.basename(f)[:-5] not in joined:
            continue
        shutil.copy(f, os.path.join(a.out, "dict", os.path.basename(f)))
        dict_bytes += len(zlib.compress(open(f, "rb").read(), 9))
    print(f"{n} cells, {total / 1e6:.1f} MB, dictionaries {dict_bytes / 1e6:.2f} MB packed")
    for name, s in sorted(sizes.items(), key=lambda kv: -kv[1]):
        print(f"  {name:10s} {s / 1e6:7.2f} MB")


if __name__ == "__main__":
    main()
