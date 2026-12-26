#!/usr/bin/env python3
"""
The bundle's manifest and its Norway-wide file (tasks/plan_20261208_bundled_data.md).

  data/manifest.json        format, cell size, build time, sources, the cells present per group (scanned from data/;
                            group dem = bake_terrain.py's .gtdm cells, group far = its 64 km far tiles, I_J = cell // 8,
                            group farice = bake_farice.py's glacier cover on the far tiles,
                            group farwater = bake_farwater.py's lake cover on the far tiles,
                            group fine = bake_fine.py's 2 m ground (.gtfn, keys are 2048 m blocks, not cells),
                            group cover = bake_cover.py's forest (.gtcv, NIBIO SR16; "complete": a covered cell without a file has none),
                            group wildlife = bake_wildlife.py's areas file, its one key "areas" not a cell)
                            group poi = bake_poi.py's OSM scenery points and lines (layer osmf, 2026-12-14: viewpoints, wind
                            turbines, masts, towers, lighthouses, dams, waterfalls, cliffs, bus stops; OpenStreetMap, ODbL)
  data/global/global.gtnd   layers that are small enough to load whole at start, from the NVDB pages:
                              nvdb777 National Tourist Routes (Turistveg), lines
                              nvdb770 ferry connections (Ferjesamband), lines
                              nvdb343 place names (Stedsnavn), points
                            each like a cell layer (EPSG:25833, 0.5 m), origin 0,0; property dictionaries in dict/.
  data/dict/<table>.gtsd    (2026-12-17) every dict/<name>.json again as one binary table per group (gtnd.encode_table), listed in
                            the manifest's "dicts"; the JSON files stay for older game builds
  data/manifest.bin         (2026-12-17) the manifest in binary (gtnd.encode_manifest; cells as bitsets over the covered list);
                            newer game builds read it first, manifest.json stays for older ones
Run after bake_nvdb.py / bake_osm.py.

Usage:  python3 -I bake/bake_global.py [--raw ~/rally-bake/raw] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
        python3 -I bake/bake_global.py --tables-only [--out …]   (tables and manifest.bin for an existing manifest.json)
        python3 -I bake/bake_global.py --fine-only [--out …]     (after bake_fine.py: the group fine in an existing manifest)
        python3 -I bake/bake_global.py --cover-only [--out …]    (after bake_cover.py: the group cover in an existing manifest)
        python3 -I bake/bake_global.py --dem-only [--out …]   (after bake_terrain.py --cells …: more terrain cells)
        python3 -I bake/bake_global.py --houses-only [--out …]   (after bake_houses.py: the layer osmh of the group osm)
        python3 -I bake/bake_global.py --slim-only [--out …]     (slim_bundle.py calls this itself at its end)
"""
import argparse, glob, gzip, json, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
import bake_nvdb

GLOBAL_TYPES = (777, 770, 343)
ATTRIBUTION = ("Terrain: Kartverket DTM 10 and NHM DTM 1 m, house heights NHM DOM (CC BY 4.0). Road data: Statens vegvesen NVDB (NLOD). Map data © OpenStreetMap contributors (ODbL); the OSM cells are "
               "a derived database under the ODbL. Geofabrik extract. Wildlife areas: Landbruksdirektoratet (reindeer herding), "
               "Miljødirektoratet (wild reindeer, carnivore management areas), NLOD. Glaciers: NVE (Norges vassdrags- og energidirektorat), "
               "glacier inventory 2018–19, NLOD. Forest: Skogressurskart SR16 © NIBIO, NLOD.")


def bake_global(raw, work, out):
    catalog = json.load(open(os.path.join(raw, "catalog", "vegobjekttyper.json")))
    keep = bake_nvdb.wanted_props(catalog)
    layers = []
    for t in GLOBAL_TYPES:
        pages = sorted(glob.glob(os.path.join(raw, "nvdb", str(t), "*.json.gz")))
        if not pages or not os.path.exists(os.path.join(raw, "nvdb", str(t), "DONE")):
            print(f"type {t}: not downloaded yet, skipped")
            continue
        objs, seen = [], set()
        for p in pages:
            with gzip.open(p, "rb") as f:
                for o in json.load(f).get("objekter", []):
                    if o.get("id") in seen:
                        continue
                    seen.add(o.get("id"))
                    obj = bake_nvdb.convert(o, t, keep.get(t, set()))
                    if obj:
                        objs.append(obj)
        zq = 0.1
        if t != 343:   # routes and ferries: listed and used for their ends; 5 m and no heights is plenty
            import shapely
            zq = 0
            for o in objs:
                o.parts = [(role, [tuple(c) for c in shapely.LineString([(p[0], p[1]) for p in pts]).simplify(5.0, preserve_topology=False).coords])
                           if len(pts) > 2 else (role, [(p[0], p[1]) for p in pts]) for role, pts in o.parts]
        objs.sort(key=lambda o: (int(o.parts[0][1][0][1] // 4096), o.parts[0][1][0][0]))
        name = f"nvdb{t}"
        gdict = gtnd.build_global_dict(objs, 2)
        os.makedirs(os.path.join(out, "dict"), exist_ok=True)
        with open(os.path.join(out, "dict", name + ".json"), "w", encoding="utf-8") as f:
            json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
        layers.append((name, gtnd.encode_layer(objs, "25833", 0.5, zq, (0.0, 0.0), {"type": t}, gdict, name)))
        print(f"type {t}: {len(objs)} objects")
    if layers:
        os.makedirs(os.path.join(out, "global"), exist_ok=True)
        size = gtnd.write_cell(os.path.join(out, "global", "global.gtnd"), layers)
        print(f"global.gtnd: {size / 1e6:.2f} MB")


COVER_BUFFER_M = 12000   # the sea beside the coast and the fjords: covered, nothing there


def covered_cells(repo_outline):
    """
    Every cell within COVER_BUFFER_M of Norway's outline (legacy-js/src/norway-outline.json, [lat, lon] rings), land or sea.
    The readers answer such a cell empty when a group has nothing there; without the list a box touching one open-sea cell
    went to Overpass, which every coastal road does (Atlanterhavsvegen, 2026-12-08).
    """
    import shapely
    from pyproj import Transformer
    t = Transformer.from_crs("EPSG:4326", "EPSG:25833", always_xy=True)
    polys = []
    for ring in json.load(open(repo_outline)):
        xs, ys = t.transform([p[1] for p in ring], [p[0] for p in ring])
        if len(xs) >= 3:
            polys.append(shapely.Polygon(list(zip(xs, ys))).buffer(0))
    area = shapely.unary_union(polys).buffer(COVER_BUFFER_M, quad_segs=4)
    prep = shapely.prepared.prep(area)
    x0, y0, x1, y1 = area.bounds
    out = []
    for i in range(int(x0 // 8192), int(x1 // 8192) + 1):
        for j in range(int(y0 // 8192), int(y1 // 8192) + 1):
            if prep.intersects(shapely.box(i * 8192, j * 8192, (i + 1) * 8192, (j + 1) * 8192)):
                out.append(f"{i}_{j}")
    return out


def stamps(out):
    """
    A content hash per folder of the bundle (nvdb, osm, roads, dem, far, dict, global). The games key their cached copy of a file
    with its folder's stamp, so a re-bake of one part (the lakes in osm/) makes players fetch only that part again; with the
    one build time every re-bake fetched all 785 MB anew (owner, 2026-12-08: download once, keep it).
    """
    import hashlib
    out_stamps = {}
    for folder in ("nvdb", "osm", "roads", "poi", "shop", "dem", "far", "farice", "farwater", "fine", "cover", "wildlife", "dict", "global"):
        files = sorted(glob.glob(os.path.join(out, folder, "*.*")))
        if not files:
            continue
        h = hashlib.sha1()
        for f in files:
            h.update(os.path.basename(f).encode())
            with open(f, "rb") as fh:
                h.update(hashlib.sha1(fh.read()).digest())
        out_stamps[folder] = h.hexdigest()[:12]
    return out_stamps


def write_tables(out, groups):
    """dict/<table>.gtsd: the dictionaries of each group's layers in one table per group (nvdb, osm, roads, poi, shop; the rest, e.g. the
    global file's nvdb777 / nvdb770, in "global"), so a start fetches 3-5 tables instead of ~22 JSON files. The manifest's "dicts"."""
    names = sorted(os.path.basename(f)[:-5] for f in glob.glob(os.path.join(out, "dict", "*.json")))
    tables = {}
    for name in names:
        table = next((g for g in ("nvdb", "osm", "roads", "poi", "shop") if name in groups.get(g, {}).get("layers", [])), "global")
        tables.setdefault(table, []).append(name)
    for f in glob.glob(os.path.join(out, "dict", "*.gtsd")):
        os.remove(f)
    for table, members in tables.items():
        dicts = {n: json.load(open(os.path.join(out, "dict", n + ".json"), encoding="utf-8")) for n in members}
        data = gtnd.encode_table(dicts)
        with open(os.path.join(out, "dict", table + ".gtsd"), "wb") as f:
            f.write(data)
        print(f"dict/{table}.gtsd: {len(members)} dictionaries, {len(data)} bytes")
    return {"version": gtnd.TABLE_VERSION, "tables": tables}


def write_manifest(out, m):
    """manifest.json and manifest.bin. New files, never written through: a copy made with hard links (cp -al) shares them with the bundle it was made from."""
    for name in ("manifest.json", "manifest.bin"):
        path = os.path.join(out, name)
        if os.path.exists(path):
            os.unlink(path)
    with open(os.path.join(out, "manifest.json"), "w") as f:
        json.dump(m, f, separators=(",", ":"))
    data = gtnd.encode_manifest(m)
    back = gtnd.decode_manifest(data)
    assert set(back["covered"]) == set(m["covered"]) and all(set(back["groups"][g]["cells"]) == set(v["cells"]) for g, v in m["groups"].items())
    with open(os.path.join(out, "manifest.bin"), "wb") as f:
        f.write(data)
    print(f"manifest.bin: {len(data)} bytes (manifest.json {os.path.getsize(os.path.join(out, 'manifest.json'))})")


def tables_only(out):
    """Tables and manifest.bin for a bundle whose manifest.json is there: "dicts" and the stamps (content hashes) updated, nothing else."""
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    m["dicts"] = write_tables(out, m.get("groups", {}))
    m["stamps"] = stamps(out)
    write_manifest(out, m)


def fine_group(out):
    """The manifest group of bake_fine.py's 2 m ground (fine/<I>_<J>.gtfn, keys are 2048 m blocks, not cells); None without files."""
    files = sorted(glob.glob(os.path.join(out, "fine", "*.gtfn")))
    return {"layers": ["fine"], "cells": [os.path.basename(f)[:-5] for f in files]} if files else None


def fine_only(out):
    """The fine group, its stamp and manifest.bin for a bundle whose manifest.json is there (after bake_fine.py): nothing else changes."""
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    m["groups"].pop("fine", None)
    if fine_group(out):
        m["groups"]["fine"] = fine_group(out)
    m["stamps"] = stamps(out)
    m["attribution"] = ATTRIBUTION
    write_manifest(out, m)


def cover_group(out):
    """The manifest group of bake_cover.py's forest (cover/<i>_<j>.gtcv); None without files. Complete: its DONE is written after the last window."""
    files = sorted(glob.glob(os.path.join(out, "cover", "*.gtcv")))
    return {"layers": ["cover"], "cells": [os.path.basename(f)[:-5] for f in files], "complete": os.path.exists(os.path.join(out, "cover", "DONE"))} if files else None


def cover_source(out):
    return "NIBIO Skogressurskart SR16 (WMS SRRTRESLAG, SRRKRONEDEK, SRRHOYDEO), baked " + open(os.path.join(out, "cover", "DONE")).read().strip()


def cover_only(out):
    """The forest group, its source, stamp and manifest.bin for a bundle whose manifest.json is there (after bake_cover.py): nothing else changes."""
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    m["groups"].pop("cover", None)
    if cover_group(out):
        m["groups"]["cover"] = cover_group(out)
        if m["groups"]["cover"]["complete"]:
            m["sources"]["sr16"] = cover_source(out)
    m["stamps"] = stamps(out)
    m["attribution"] = ATTRIBUTION
    write_manifest(out, m)


def dem_only(out):
    """After bake_terrain.py --cells … (and --far) into an existing bundle: the group dem / far's cells, the stamps and manifest.bin; nothing else
    changes. The islands outside the covered list (Værøy, Røst, Træna, Utsira …) have roads and houses, and the reader counts a cell with map
    data as covered: without a terrain file they were drawn as sea at 0 m with their roads on viaducts (2026-12-23)."""
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    for g in ("dem", "far"):
        m["groups"][g]["cells"] = [os.path.basename(f)[:-5] for f in sorted(glob.glob(os.path.join(out, g, "*.gtdm")))]
    covered = set(m["covered"])
    new = {tuple(map(int, c.split("_"))) for c in m["groups"]["dem"]["cells"] if c not in covered}
    # And the sea round them (2 cells, 16 km: the view and the road regions reach that far): a cell off the list is asked live, and the start waits for it.
    m["covered"] = sorted(covered | {f"{i + di}_{j + dj}" for i, j in new for di in range(-2, 3) for dj in range(-2, 3)})
    m["stamps"] = stamps(out)
    write_manifest(out, m)


def houses_only(out):
    """After bake_houses.py: layer osmh in the group osm, its source, the dictionary tables, the stamps and manifest.bin; nothing else changes."""
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    if "osmh" not in m["groups"]["osm"]["layers"]:
        m["groups"]["osm"]["layers"].append("osmh")
    m["sources"]["dom"] = "Kartverket NHM DOM - DTM at 2 m (WCS), baked " + time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime())
    m["dicts"] = write_tables(out, m["groups"])
    m["stamps"] = stamps(out)
    m["attribution"] = ATTRIBUTION
    write_manifest(out, m)


def slim_only(out):
    """
    After slim_bundle.py: the cells left in nvdb, osm and roads, the layers and dictionaries without the NVDB types it drops, "slim", the
    stamps and manifest.bin; nothing else changes. A cell with nothing left has no file and goes from its group's list; it stays (or
    comes) on the covered list, so the games answer it empty instead of asking NVDB or Overpass.
    """
    import slim_bundle
    m = json.load(open(os.path.join(out, "manifest.json"), encoding="utf-8"))
    covered = set(m["covered"])
    for group in slim_bundle.GROUPS:
        g = m["groups"][group]
        files = {os.path.basename(f)[:-5] for f in glob.glob(os.path.join(out, group, "*.gtnd"))}
        gone = [c for c in g["cells"] if c not in files]
        m["covered"] += [c for c in gone if c not in covered]
        covered.update(gone)
        g["cells"] = [c for c in g["cells"] if c in files]
        g["layers"] = [l for l in g["layers"] if l not in slim_bundle.DROPPED_LAYERS]
        print(f"{group}: {len(g['cells'])} cells, {len(gone)} with nothing left")
    for name in slim_bundle.DROPPED_LAYERS - {f"nvdb{t}" for t in GLOBAL_TYPES}:   # 343 stays in global.gtnd: its dictionary and source too
        m["sources"].pop(name, None)
        if os.path.exists(os.path.join(out, "dict", name + ".json")):
            os.unlink(os.path.join(out, "dict", name + ".json"))
    for name, tags in slim_bundle.DROPPED_TAGS.items():
        path = os.path.join(out, "dict", name + ".json")
        d = json.load(open(path, encoding="utf-8")) if os.path.exists(path) else {}
        if tags & d.keys():
            os.unlink(path)
            with open(path, "w", encoding="utf-8") as f:
                json.dump({k: v for k, v in d.items() if k not in tags}, f, ensure_ascii=False, separators=(",", ":"))
    m["slim"] = slim_bundle.marker()
    m["dicts"] = write_tables(out, m["groups"])
    m["stamps"] = stamps(out)
    write_manifest(out, m)


def manifest(raw, out):
    groups = {}
    for group in ("nvdb", "osm", "roads", "poi", "shop"):   # poi: bake_poi.py (2026-12-14), OSM scenery points and lines; shop: bake_shops.py (2026-12-21)
        files = sorted(glob.glob(os.path.join(out, group, "*.gtnd")))
        if not files:
            continue
        layers = set()
        for f in files[:50] + files[-50:]:
            layers.update(gtnd.read_cell(open(f, "rb").read()).keys())
        groups[group] = {"layers": sorted(layers), "cells": [os.path.basename(f)[:-5] for f in files]}
    dem = sorted(glob.glob(os.path.join(out, "dem", "*.gtdm")))   # bake_terrain.py: coarse terrain, not GTND
    if dem:
        groups["dem"] = {"layers": ["dem"], "cells": [os.path.basename(f)[:-5] for f in dem],
                         # every covered cell was baked (bake_terrain.py writes DONE): the readers take a missing cell as sea
                         "complete": os.path.exists(os.path.join(out, "dem", "DONE"))}
    far = sorted(glob.glob(os.path.join(out, "far", "*.gtdm")))   # bake_terrain.py --far: 64 km tiles at 163.84 m (keys are tiles, not cells)
    if far:
        groups["far"] = {"layers": ["far"], "cells": [os.path.basename(f)[:-5] for f in far]}
    farice = sorted(glob.glob(os.path.join(out, "farice", "*.gtdm")))   # bake_farice.py: glacier cover on the far tiles' grid (keys are tiles)
    if farice:
        groups["farice"] = {"layers": ["farice"], "cells": [os.path.basename(f)[:-5] for f in farice]}
    farwater = sorted(glob.glob(os.path.join(out, "farwater", "*.gtdm")))   # bake_farwater.py: lake cover on the far tiles' grid (keys are tiles)
    if farwater:
        groups["farwater"] = {"layers": ["farwater"], "cells": [os.path.basename(f)[:-5] for f in farwater]}
    if fine_group(out):
        groups["fine"] = fine_group(out)
    if cover_group(out):
        groups["cover"] = cover_group(out)
    if os.path.exists(os.path.join(out, "wildlife", "areas.gtwa")):   # bake_wildlife.py: reindeer, bear and wolf areas (one file)
        groups["wildlife"] = {"layers": ["wildlife"], "cells": ["areas"]}
    sources = {}
    for d in glob.glob(os.path.join(raw, "nvdb", "*", "DONE")):
        sources[f"nvdb{os.path.basename(os.path.dirname(d))}"] = open(d).read().strip()
    if os.path.exists(os.path.join(raw, "dtm10", "DONE")):
        sources["dtm10"] = "Kartverket DTM 10 UTM33 2021, " + open(os.path.join(raw, "dtm10", "DONE")).read().strip()
    if os.path.exists(os.path.join(raw, "nve-glacier", "DONE")):   # bake_osm.py --glaciers / bake_farice.py --nve
        sources["nveglacier"] = "NVE glacier outlines 2018-19 (Bre2 layer 15), " + open(os.path.join(raw, "nve-glacier", "DONE")).read().strip()
    if os.path.isdir(os.path.join(raw, "s2cal")):   # bake/s2cal: ground palette calibration only, no imagery in the bundle
        sources["s2cal"] = "Contains modified Copernicus Sentinel data 2023-2025 (Sentinel-2 L2A, Element84 Earth Search; ground colour calibration only)"
    if groups.get("cover", {}).get("complete"):
        sources["sr16"] = cover_source(out)
    pbf = os.path.join(raw, "osm", "norway-latest.osm.pbf")
    if os.path.exists(pbf):
        sources["osm"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(os.path.getmtime(pbf)))
    import shapely.prepared  # noqa: F401  (covered_cells)
    outline = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "legacy-js", "src", "norway-outline.json")
    covered = covered_cells(outline)
    dicts = write_tables(out, groups)   # before the stamps: the dict stamp covers the tables
    m = {"format": gtnd.VERSION, "cell": 8192, "built": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
         "stamps": stamps(out), "sources": sources, "groups": groups, "covered": covered, "global": os.path.exists(os.path.join(out, "global", "global.gtnd")),
         "attribution": ATTRIBUTION, "dicts": dicts}
    write_manifest(out, m)
    print("manifest:", {g: len(v["cells"]) for g, v in groups.items()}, "cells,", len(covered), "covered")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--tables-only", action="store_true")
    ap.add_argument("--fine-only", action="store_true")
    ap.add_argument("--cover-only", action="store_true")
    ap.add_argument("--houses-only", action="store_true")
    ap.add_argument("--dem-only", action="store_true")
    ap.add_argument("--slim-only", action="store_true")
    a = ap.parse_args()
    if a.fine_only:
        fine_only(a.out)
        return
    if a.cover_only:
        cover_only(a.out)
        return
    if a.dem_only:
        dem_only(a.out)
        return
    if a.houses_only:
        houses_only(a.out)
        return
    if a.slim_only:
        slim_only(a.out)
        return
    if a.tables_only:
        tables_only(a.out)
        return
    bake_global(a.raw, a.work, a.out)
    manifest(a.raw, a.out)


if __name__ == "__main__":
    main()
