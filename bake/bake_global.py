#!/usr/bin/env python3
"""
The bundle's manifest and its Norway-wide file (tasks/plan_20261208_bundled_data.md).

  data/manifest.json        format, cell size, build time, sources, the cells present per group (scanned from data/)
  data/global/global.gtnd   layers that are small enough to load whole at start, from the NVDB pages:
                              nvdb777 National Tourist Routes (Turistveg), lines
                              nvdb770 ferry connections (Ferjesamband), lines
                              nvdb343 place names (Stedsnavn), points
                            each like a cell layer (EPSG:25833, 0.5 m), origin 0,0; property dictionaries in dict/.
Run after bake_nvdb.py / bake_osm.py.

Usage:  python3 -I bake/bake_global.py [--raw ~/rally-bake/raw] [--work ~/rally-bake/work] [--out ~/rally-bake/data]
"""
import argparse, glob, gzip, json, os, sys, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
import bake_nvdb

GLOBAL_TYPES = (777, 770, 343)
ATTRIBUTION = ("Road data: Statens vegvesen NVDB (NLOD). Map data © OpenStreetMap contributors (ODbL); the OSM cells are "
               "a derived database under the ODbL. Geofabrik extract.")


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
        objs.sort(key=lambda o: (int(o.parts[0][1][0][1] // 4096), o.parts[0][1][0][0]))
        name = f"nvdb{t}"
        gdict = gtnd.build_global_dict(objs, 2)
        os.makedirs(os.path.join(out, "dict"), exist_ok=True)
        with open(os.path.join(out, "dict", name + ".json"), "w", encoding="utf-8") as f:
            json.dump(gdict, f, ensure_ascii=False, separators=(",", ":"))
        layers.append((name, gtnd.encode_layer(objs, "25833", 0.5, 0.1, (0.0, 0.0), {"type": t}, gdict, name)))
        print(f"type {t}: {len(objs)} objects")
    if layers:
        os.makedirs(os.path.join(out, "global"), exist_ok=True)
        size = gtnd.write_cell(os.path.join(out, "global", "global.gtnd"), layers)
        print(f"global.gtnd: {size / 1e6:.2f} MB")


def manifest(raw, out):
    groups = {}
    for group in ("nvdb", "osm", "roads"):
        files = sorted(glob.glob(os.path.join(out, group, "*.gtnd")))
        if not files:
            continue
        layers = set()
        for f in files[:50] + files[-50:]:
            layers.update(gtnd.read_cell(open(f, "rb").read()).keys())
        groups[group] = {"layers": sorted(layers), "cells": [os.path.basename(f)[:-5] for f in files]}
    sources = {}
    for d in glob.glob(os.path.join(raw, "nvdb", "*", "DONE")):
        sources[f"nvdb{os.path.basename(os.path.dirname(d))}"] = open(d).read().strip()
    pbf = os.path.join(raw, "osm", "norway-latest.osm.pbf")
    if os.path.exists(pbf):
        sources["osm"] = time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime(os.path.getmtime(pbf)))
    m = {"format": gtnd.VERSION, "cell": 8192, "built": time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()),
         "sources": sources, "groups": groups, "global": os.path.exists(os.path.join(out, "global", "global.gtnd")),
         "attribution": ATTRIBUTION}
    with open(os.path.join(out, "manifest.json"), "w") as f:
        json.dump(m, f, separators=(",", ":"))
    print("manifest:", {g: len(v["cells"]) for g, v in groups.items()}, "cells")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--work", default=os.path.expanduser("~/rally-bake/work"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/data"))
    a = ap.parse_args()
    bake_global(a.raw, a.work, a.out)
    manifest(a.raw, a.out)


if __name__ == "__main__":
    main()
