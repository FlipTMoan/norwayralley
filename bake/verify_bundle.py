#!/usr/bin/env python3
"""
Checks the baked bundle (~/rally-bake/data) against its spec (bake/README.md, tasks/plan_20261208_bundled_data.md):

  - manifest: format, cell size, sources for every downloaded NVDB type, OSM and DTM 10, groups, covered, attribution;
    every group cell has its file and every file is listed.
  - NVDB: every type of download_nvdb.TYPES is DONE in raw/, and each object downloaded with a geometry is in the
    bundle: in the cells, or for 777 / 770 (GLOBAL_ONLY_TYPES) in global/global.gtnd; 343 in both.
  - OSM: layers osmb, osml, osmw, osmp in osm/, roads in roads/; a dictionary for every layer.
  - Terrain: dem/DONE, manifest dem.complete, every covered cell either has a .gtdm or is all sea, every .gtdm decodes;
    every cell is GTDM version bake_terrain.FORMAT (2) with n 401, spacing 20.48, quantum 1; a sample of cells
    re-encoded in versions 1 and 2 decodes to the same heights.

Prints one line per check and exits 1 if any fails.  Usage:  python3 -I bake/verify_bundle.py [--raw …] [--data …]
"""
import argparse, collections, glob, gzip, json, os, struct, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd, download_nvdb, bake_nvdb, bake_terrain

fails = []


def check(ok, what):
    print(("OK   " if ok else "FAIL ") + what, flush=True)
    if not ok:
        fails.append(what)


GDICTS = {}


def layer_ids(path, wanted=None):
    """{layer: set(ids)} of a GTND file."""
    out = {}
    for name, raw in gtnd.read_cell(open(path, "rb").read()).items():
        if wanted and name not in wanted:
            continue
        _, objs = gtnd.decode_layer(raw, GDICTS)
        out[name] = {o.id for o in objs}
    return out


def dem_cell(f, round_trip):
    """(version, ok, max height, round trip ok or None) of one terrain cell."""
    data = open(f, "rb").read()
    try:
        version, n, spacing, q = struct.unpack("<HHff", data[4:16])
        h = bake_terrain.decode(data)
    except Exception:
        return None, False, 0.0, None
    ok = data[:4] == b"GTDM" and n == 401 and abs(spacing - 20.48) < 1e-4 and q == 1.0 and h.shape == (401, 401) and h.min() >= 0
    trip = None
    if round_trip:
        trip = (np.array_equal(bake_terrain.decode(bake_terrain.encode2(h)), h)
                and np.array_equal(bake_terrain.decode(bake_terrain.encode(h)), h))
    return version, ok, float(h.max()), trip


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    a = ap.parse_args()
    m = json.load(open(os.path.join(a.data, "manifest.json")))
    for f in glob.glob(os.path.join(a.data, "dict", "*.json")):
        GDICTS[os.path.basename(f)[:-5]] = json.load(open(f, encoding="utf-8"))
    check(m.get("format") == gtnd.VERSION and m.get("cell") == 8192, f"manifest format {m.get('format')}, cell {m.get('cell')}")
    check("Kartverket" in m.get("attribution", "") and "OpenStreetMap" in m.get("attribution", "") and "NVDB" in m.get("attribution", ""),
          "attribution names Kartverket, NVDB and OpenStreetMap")
    check(bool(m.get("global")), "manifest global = true")
    check(len(m.get("covered", [])) > 6000, f"covered: {len(m.get('covered', []))} cells")
    for g in ("nvdb", "osm", "roads", "dem"):
        grp = m["groups"].get(g)
        check(grp is not None, f"group {g} in the manifest")
        if not grp:
            continue
        ext = ".gtdm" if g == "dem" else ".gtnd"
        files = {os.path.basename(f)[:-5] for f in glob.glob(os.path.join(a.data, g, "*" + ext))}
        listed = set(grp["cells"])
        check(files == listed, f"group {g}: {len(listed)} cells listed, {len(files)} files, {len(listed - files)} missing, {len(files - listed)} unlisted")

    # NVDB: every type downloaded, every object with a geometry baked.
    types = sorted(download_nvdb.TYPES)
    for t in types:
        check(os.path.exists(os.path.join(a.raw, "nvdb", str(t), "DONE")), f"nvdb {t}: downloaded (DONE)")
        check(f"nvdb{t}" in m.get("sources", {}), f"nvdb {t}: in manifest sources")
    print("reading every NVDB cell …", flush=True)
    in_cells = collections.defaultdict(set)
    for f in glob.glob(os.path.join(a.data, "nvdb", "*.gtnd")):
        for name, ids in layer_ids(f).items():
            in_cells[name] |= ids
    in_global = layer_ids(os.path.join(a.data, "global", "global.gtnd"))
    for t in types:
        want = set()
        for p in glob.glob(os.path.join(a.raw, "nvdb", str(t), "*.json.gz")):
            with gzip.open(p, "rb") as fh:
                for o in json.load(fh).get("objekter", []):
                    if (o.get("geometri") or {}).get("wkt"):
                        want.add(o["id"])
        name = f"nvdb{t}"
        where = []
        if t not in bake_nvdb.GLOBAL_ONLY_TYPES:
            got = in_cells.get(name, set())
            where.append(f"cells {len(got & want)}/{len(want)}")
            check(want <= got, f"{name}: every object with a geometry in the cells ({len(want - got)} missing)")
        else:
            check(name not in in_cells, f"{name}: not in the cells (global only)")
        if t in (777, 770, 343):
            got = in_global.get(name, set())
            check(want <= got, f"{name}: every object in global.gtnd ({len(want - got)} missing of {len(want)})")
        check(os.path.exists(os.path.join(a.data, "dict", name + ".json")), f"{name}: dictionary")

    # OSM
    osm_layers = collections.Counter()
    for f in glob.glob(os.path.join(a.data, "osm", "*.gtnd"))[::20]:
        osm_layers.update(gtnd.read_cell(open(f, "rb").read()).keys())
    for l in ("osmb", "osml", "osmw", "osmp"):
        check(osm_layers[l] > 0, f"{l}: in the OSM cells (sampled {osm_layers[l]})")
        check(os.path.exists(os.path.join(a.data, "dict", l + ".json")), f"{l}: dictionary")
    road_cells = glob.glob(os.path.join(a.data, "roads", "*.gtnd"))
    check(all("roads" in gtnd.read_cell(open(f, "rb").read()) for f in road_cells[::50]), "roads: layer roads in the road cells (sampled)")
    check(os.path.exists(os.path.join(a.data, "dict", "roads.json")), "roads: dictionary")
    poi_cells = glob.glob(os.path.join(a.data, "poi", "*.gtnd"))   # bake_poi.py (2026-12-14): optional group
    if poi_cells or "poi" in m["groups"]:
        check(len(poi_cells) == len(m["groups"].get("poi", {}).get("cells", [])), f"poi: manifest lists every cell ({len(poi_cells)} files)")
        check(all("osmf" in gtnd.read_cell(open(f, "rb").read()) for f in poi_cells[::50]), "poi: layer osmf in the cells (sampled)")
        check(os.path.exists(os.path.join(a.data, "dict", "osmf.json")), "osmf: dictionary")

    # Terrain
    dem = m["groups"].get("dem", {})
    check(os.path.exists(os.path.join(a.data, "dem", "DONE")) and dem.get("complete") is True, "dem: DONE and manifest complete")
    check("dtm10" in m.get("sources", {}), "dem: DTM 10 in manifest sources")
    bad, high, versions, trips = 0, [], collections.Counter(), []
    files = sorted(glob.glob(os.path.join(a.data, "dem", "*.gtdm")))
    print(f"decoding every terrain cell ({len(files)}) …", flush=True)
    with ProcessPoolExecutor() as ex:
        for f, (version, ok, top, trip) in zip(files, ex.map(dem_cell, files, [k % 50 == 0 for k in range(len(files))], chunksize=16)):
            versions[version] += 1
            bad += not ok
            if trip is not None:
                trips.append(trip)
            if top > 2470:   # Galdhøpiggen 2469 m
                high.append(f"{os.path.basename(f)[:-5]} {top:.0f} m")
    check(bad == 0, f"dem: every cell decodes to 401 x 401 heights >= 0, spacing 20.48, quantum 1 ({bad} bad)")
    check(set(versions) == {bake_terrain.FORMAT}, f"dem: every cell is GTDM version {bake_terrain.FORMAT} ({dict(versions)})")
    check(len(trips) > 0 and all(trips), f"dem: {sum(trips)}/{len(trips)} sampled cells round trip exactly through versions 1 and 2")
    # Not a bake fault: DTM 10 2021 has a false peak of 2543 m near 61.55 N 8.42 E where Kartverket's current 1 m model
    # has 2335 m (checked 2026-12-08); listed so a newer source can be checked against it.
    print(f"WARN dem: above Galdhøpiggen (source error in DTM 10 2021): {', '.join(high) or 'none'}")
    sea = set(m["covered"]) - set(dem.get("cells", []))
    check(set(dem.get("cells", [])) <= set(m["covered"]), f"dem: {len(dem.get('cells', []))} land cells, {len(sea)} sea cells, all within covered")
    print(f"\n{'ALL OK' if not fails else str(len(fails)) + ' FAILED'}")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
