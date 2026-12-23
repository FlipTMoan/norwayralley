#!/usr/bin/env python3
"""
Checks the baked bundle (~/rally-bake/data) against its spec (bake/README.md, tasks/plan_20261208_bundled_data.md):

  - manifest: format, cell size, sources for every downloaded NVDB type, OSM and DTM 10, groups, covered, attribution;
    every group cell has its file and every file is listed.
  - NVDB: every type of download_nvdb.TYPES is DONE in raw/, and each object downloaded with a geometry is in the
    bundle: in the cells, or for 777 / 770 (GLOBAL_ONLY_TYPES) in global/global.gtnd; 343 in both.
    A slimmed bundle (slim_bundle.py, manifest "slim"): the types it drops are nowhere; the types it reads the parsers' way or cuts at the
    cell edges cannot be found by id: verify_slim.py compares them with the bundle it was made from.
  - OSM: layers osmb, osml, osmw, osmp in osm/, roads in roads/; a dictionary for every layer.
  - Terrain: dem/DONE, manifest dem.complete, every covered cell either has a .gtdm or is all sea, every .gtdm decodes;
    every cell is GTDM version bake_terrain.FORMAT (2) with n 401, spacing 20.48, quantum 1; a sample of cells
    re-encoded in versions 1 and 2 decodes to the same heights; no nodata, no spike or pit over 100 m against its 8 neighbours,
    no sea-level sample inland, neighbouring cells equal on their shared edge, every land cell has its file (2026-12-16).
  - Fine ground (2026-12-22, optional group fine, bake_fine.py): every listed block has its file and the other way round, every tile decodes to
    0-2470 m, and neighbouring tiles (across blocks too) have the same heights on their shared edge, exactly.
  - Forest (2026-12-22, optional group cover, bake_cover.py): every listed cell has its file and the other way round, DONE and "complete", every
    tile decodes to species 0-3 and crown 1-10 where wooded, with heights; for a sample, the pixels near the roads are SR16's own (raw/sr16).
  - Binary tables (2026-12-17, when the manifest lists "dicts"): every dict/<name>.json in exactly one dict/<table>.gtsd that
    decodes to the same values (types too); manifest.bin decodes to manifest.json (covered, every group's cells and fields).
  - Speed cameras (2026-12-17): the share of nvdb162 boxes with a control direction that carry "rally:travel" (baked metering).

Prints one line per check and exits 1 if any fails.  Usage:  python3 -I bake/verify_bundle.py [--raw …] [--data …]
"""
import argparse, collections, glob, gzip, json, os, struct, subprocess, sys
from concurrent.futures import ProcessPoolExecutor
import numpy as np
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd, download_nvdb, bake_nvdb, bake_terrain, bake_fine, bake_cover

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


SPIKE_M = 100   # a sample this far above all of its 8 neighbours is a spike, this far below all of them a pit


def dem_scan(f):
    """(spikes, pits, sea holes, nodata, edges) of one terrain cell: samples over SPIKE_M above / below all their neighbours, a 0 (sea,
    nodata) sample with all 8 neighbours over 2 m (a hole down to sea level inland), NaN or negative samples, and the east / north edge
    rows (shared with the next cells: compared in main)."""
    try:
        h = bake_terrain.decode(open(f, "rb").read()).astype(np.float32)
    except Exception:
        return 0, 0, 0, 1, None
    nodata = int(np.count_nonzero(~np.isfinite(h) | (h < 0)))
    c = h[1:-1, 1:-1]
    nb = np.stack([h[1 + dr:h.shape[0] - 1 + dr, 1 + dc:h.shape[1] - 1 + dc] for dr in (-1, 0, 1) for dc in (-1, 0, 1) if dr or dc])
    land = (c > 0.5) & (nb.min(axis=0) > 0.5)   # 0 is sea or outside Norway (the national mask: a cliff at the border, not a hole)
    spikes = int(np.count_nonzero(land & (c - nb.max(axis=0) > SPIKE_M)))   # above all 8 (a steep fjord wall is above some, below others)
    pits = land & (nb.min(axis=0) - c > SPIKE_M)
    # A hole two or three samples wide (2026-12-18, 0_821 after -ovr NONE: 542 and 533 m side by side in 680 m ground) is not
    # below all 8 neighbours: also a land sample SPIKE_M below every sample two away (bake_terrain.fill_pits, the same rule).
    ring = np.stack([h[2 + dr:h.shape[0] - 2 + dr, 2 + dc:h.shape[1] - 2 + dc] for dr in range(-2, 3) for dc in range(-2, 3)
                     if max(abs(dr), abs(dc)) == 2]).min(axis=0)
    pits[1:-1, 1:-1] |= (ring > 0.5) & (ring - h[2:-2, 2:-2] > SPIKE_M)
    pits = int(np.count_nonzero(pits))
    holes = [(int(r) + 1, int(k) + 1) for r, k in np.argwhere((c <= 0.01) & (nb.min(axis=0) > 2))]   # (row, col): main asks the source
    return spikes, pits, holes, nodata, (h[0, :].copy(), h[:, 0].copy(), h[-1, :].copy(), h[:, -1].copy())


def fine_block(f):
    """(ok, highest m, {tile: its four edges in mm}) of one block of the fine ground."""
    try:
        i, j = map(int, os.path.basename(f)[:-5].split("_"))
        tiles = {(i * 8 + c, j * 8 + r): bake_fine.decode_tile(d) for (r, c), d in bake_fine.decode_block(open(f, "rb").read()).items()}
    except Exception:
        return False, 0, {}
    top = max(int(h.max()) for h in tiles.values()) if tiles else 0
    ok = bool(tiles) and top < 2470000 and all(int(h.min()) >= 0 for h in tiles.values())
    return ok, top / 1000, {t: (h[0].copy(), h[:, 0].copy(), h[-1].copy(), h[:, -1].copy()) for t, h in tiles.items()}


def cover_cell(job):
    """(ok, wooded share, share of its pixels with SR16's own species or None without the raw picture) of one forest cell."""
    f, raw = job
    try:
        i, j = map(int, os.path.basename(f)[:-5].split("_"))
        packed, tall = bake_cover.decode_cell(open(f, "rb").read())
        tiles = [bake_cover.decode_tile(d, tall) for d in packed]
        s, c = (np.block([[tiles[r * 4 + k][p] for k in range(4)] for r in range(4)]) for p in (0, 1))
    except Exception:
        return False, 0, None
    ok = tall and bool(s.any()) and s.max() <= 3 and np.array_equal(s > 0, c > 0) and c.max() <= 10
    path = bake_cover.raw_path(raw, i // 4, j // 4, "SRRTRESLAG") if raw else ""
    if not os.path.exists(path):
        return ok, (s > 0).mean(), None
    want = bake_cover.classify(bake_cover.png(path)[j % 4 * 512:(j % 4 + 1) * 512, i % 4 * 512:(i % 4 + 1) * 512], bake_cover.SPECIES, 89)
    return ok, (s > 0).mean(), (s == want).mean()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw"))
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--vrt", default=os.path.expanduser("~/rally-bake/work/dem/dtm10.vrt"), help="DTM 10 (bake_terrain.py's VRT): is a 0 sample real?")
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
    slim = m.get("slim", {})
    dropped, changed = set(slim.get("dropped", [])), set(slim.get("read_only", [])) | set(slim.get("cut", []))
    for t in types:
        check(os.path.exists(os.path.join(a.raw, "nvdb", str(t), "DONE")), f"nvdb {t}: downloaded (DONE)")
        if f"nvdb{t}" in dropped and t != 343:
            check(f"nvdb{t}" not in m.get("sources", {}) and not os.path.exists(os.path.join(a.data, "dict", f"nvdb{t}.json")), f"nvdb {t}: dropped by slim_bundle.py")
            continue
        check(f"nvdb{t}" in m.get("sources", {}), f"nvdb {t}: in manifest sources")
    print("reading every NVDB cell …", flush=True)
    in_cells = collections.defaultdict(set)
    for f in glob.glob(os.path.join(a.data, "nvdb", "*.gtnd")):
        for name, ids in layer_ids(f).items():
            in_cells[name] |= ids
    in_global = layer_ids(os.path.join(a.data, "global", "global.gtnd"))
    check(not dropped & in_cells.keys(), f"slim: no dropped type in the cells ({', '.join(sorted(dropped & in_cells.keys())) or 'none'})")
    for t in types:
        if f"nvdb{t}" in dropped and t != 343:
            continue
        want = set()
        for p in glob.glob(os.path.join(a.raw, "nvdb", str(t), "*.json.gz")):
            with gzip.open(p, "rb") as fh:
                for o in json.load(fh).get("objekter", []):
                    if (o.get("geometri") or {}).get("wkt"):
                        want.add(o["id"])
        name = f"nvdb{t}"
        where = []
        if name in dropped:   # 343: in global.gtnd only
            pass
        elif name in changed:
            check(len(in_cells.get(name, ())) > 0.5 * len(want), f"{name}: {len(in_cells.get(name, ()))} objects in the cells for {len(want)} downloaded (slimmed: see verify_slim.py)")
        elif t not in bake_nvdb.GLOBAL_ONLY_TYPES:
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
    # Every road cell holds roads or roadx (2026-12-18: 35 cells hold only paths / pedestrian areas, no drivable road, e.g. 93_941;
    # the games skip a missing layer). Before, a sample of every 50th cell had to hold roads and failed on 93_941.
    road_layers = collections.Counter(tuple(sorted(gtnd.read_cell(open(f, "rb").read()))) for f in road_cells)
    allowed = set(m["groups"].get("roads", {}).get("layers", ["roads"]))
    bad = sum(n for k, n in road_layers.items() if not k or not set(k) <= allowed)
    only_x = sum(n for k, n in road_layers.items() if "roads" not in k)
    check(not bad, f"roads: every road cell holds roads or roadx, nothing else ({bad} bad, {only_x} of {len(road_cells)} roadx only)")
    check(len(road_cells) - only_x >= 0.95 * len(road_cells), f"roads: layer roads in >= 95 % of the road cells ({len(road_cells) - only_x})")
    check(os.path.exists(os.path.join(a.data, "dict", "roads.json")), "roads: dictionary")
    poi_cells = glob.glob(os.path.join(a.data, "poi", "*.gtnd"))   # bake_poi.py (2026-12-14): optional group
    if poi_cells or "poi" in m["groups"]:
        check(len(poi_cells) == len(m["groups"].get("poi", {}).get("cells", [])), f"poi: manifest lists every cell ({len(poi_cells)} files)")
        check(all("osmf" in gtnd.read_cell(open(f, "rb").read()) for f in poi_cells[::50]), "poi: layer osmf in the cells (sampled)")
        check(os.path.exists(os.path.join(a.data, "dict", "osmf.json")), "osmf: dictionary")

    fine_files = sorted(glob.glob(os.path.join(a.data, "fine", "*.gtfn")))   # bake_fine.py (2026-12-22): optional group
    if fine_files or "fine" in m["groups"]:
        listed, files = set(m["groups"].get("fine", {}).get("cells", [])), {os.path.basename(f)[:-5] for f in fine_files}
        check(files == listed, f"fine: manifest lists every block ({len(files)} files, {len(listed - files)} missing, {len(files - listed)} unlisted)")
        edges, bad, top = {}, 0, 0
        with ProcessPoolExecutor() as ex:
            for ok, high, ed in ex.map(fine_block, fine_files, chunksize=16):
                bad += not ok
                top = max(top, high)
                edges.update(ed)
        off = sum(not np.array_equal(e[3], edges[(i + 1, j)][1]) for (i, j), e in edges.items() if (i + 1, j) in edges)
        off += sum(not np.array_equal(e[2], edges[(i, j + 1)][0]) for (i, j), e in edges.items() if (i, j + 1) in edges)
        check(bad == 0, f"fine: every block decodes to 0-2470 m ({len(edges)} tiles, highest {top:.0f} m, {bad} bad)")
        check(off == 0, f"fine: neighbouring tiles have the same shared edge ({off} differ)")

    cover_files = sorted(glob.glob(os.path.join(a.data, "cover", "*.gtcv")))   # bake_cover.py (2026-12-22): optional group
    if cover_files or "cover" in m["groups"]:
        grp, files = m["groups"].get("cover", {}), {os.path.basename(f)[:-5] for f in cover_files}
        listed = set(grp.get("cells", []))
        check(files == listed, f"cover: manifest lists every cell ({len(files)} files, {len(listed - files)} missing, {len(files - listed)} unlisted)")
        check(grp.get("complete") is True and os.path.exists(os.path.join(a.data, "cover", "DONE")) and "sr16" in m.get("sources", {}), "cover: DONE, complete, SR16 in the sources")
        check(listed <= set(m["groups"]["dem"]["cells"]) and "NIBIO" in m.get("attribution", ""), "cover: land cells only, NIBIO in the attribution")
        with ProcessPoolExecutor() as ex:
            got = list(ex.map(cover_cell, [(f, a.raw if k % 25 == 0 else "") for k, f in enumerate(cover_files)], chunksize=8))
        check(all(g[0] for g in got), f"cover: every cell decodes ({sum(not g[0] for g in got)} bad; {np.mean([g[1] for g in got]):.0%} wooded)")
        same = [g[2] for g in got if g[2] is not None]
        check(not same or np.mean(same) > 0.9 and min(same) > 0.8, f"cover: the species of SR16 ({len(same)} cells, {np.mean(same or [0]):.1%} of the pixels, worst {min(same or [0]):.1%})")

    # Binary dictionary tables and manifest (2026-12-17)
    if "dicts" in m or os.path.exists(os.path.join(a.data, "manifest.bin")):
        tables = m.get("dicts", {}).get("tables", {})
        check(m.get("dicts", {}).get("version") == gtnd.TABLE_VERSION, f"dicts: table version {m.get('dicts', {}).get('version')}")
        listed = [n for names in tables.values() for n in names]
        check(sorted(listed) == sorted(GDICTS) and len(set(listed)) == len(listed),
              f"dicts: every dict/*.json in exactly one table ({len(GDICTS)} JSON, {len(listed)} listed in {len(tables)} tables)")
        bad = []
        for t, names in tables.items():
            try:
                got = gtnd.decode_table(open(os.path.join(a.data, "dict", t + ".gtsd"), "rb").read())
            except Exception as e:
                bad.append(f"{t}: {e}")
                continue
            for n in names:
                want = GDICTS.get(n)
                if got.get(n) != want or any(type(x) is not type(y) for k in want for x, y in zip(want[k], got[n][k])):
                    bad.append(f"{t}.{n}")
        check(not bad, f"dicts: the tables decode to the JSON dictionaries ({', '.join(bad[:5]) or 'all equal'})")
        try:
            mb = gtnd.decode_manifest(open(os.path.join(a.data, "manifest.bin"), "rb").read())
            same = (set(mb["covered"]) == set(m["covered"]) and list(mb["groups"]) == list(m["groups"])
                    and all(set(mb["groups"][g]["cells"]) == set(v["cells"]) and {k: x for k, x in mb["groups"][g].items() if k != "cells"}
                            == {k: x for k, x in v.items() if k != "cells"} for g, v in m["groups"].items())
                    and all(mb.get(k) == m.get(k) for k in m if k not in ("covered", "groups")))
        except Exception as e:
            same = False
            print("     manifest.bin:", e)
        check(same, f"manifest.bin: decodes to manifest.json ({os.path.getsize(os.path.join(a.data, 'manifest.bin')) if os.path.exists(os.path.join(a.data, 'manifest.bin')) else 0} bytes)")

    # Speed cameras: the baked metering lookup (bake_nvdb.travel_of)
    boxes, metered = set(), set()
    for f in glob.glob(os.path.join(a.data, "nvdb", "*.gtnd")):
        cell = gtnd.read_cell(open(f, "rb").read())
        if "nvdb162" not in cell:
            continue
        for o in gtnd.decode_layer(cell["nvdb162"], GDICTS)[1]:
            if (o.attrs or {}).get(str(bake_nvdb.CONTROL_PROP)) is not None:
                boxes.add(o.id)
                if "rally:travel" in (o.extra or {}):
                    metered.add(o.id)
    print(f"INFO speed cameras: {len(metered)}/{len(boxes)} boxes with a control direction carry rally:travel"
          f"{' (bundle baked before 2026-12-17: the game looks them up live)' if not metered else ''}")
    if metered:
        check(len(metered) >= 0.95 * len(boxes), f"speed cameras: >= 95 % of the boxes with a control direction carry rally:travel ({len(metered)}/{len(boxes)})")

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
    # Holes, spikes and seams in the heights (owner 2026-12-16: "no holes in the ground"): every cell scanned.
    print("scanning every terrain cell for spikes, pits, sea-level holes, nodata and seams …", flush=True)
    tot = collections.Counter(); worst = []; edges = {}; hole_at = []
    with ProcessPoolExecutor() as ex:
        for f, (sp, pt, ho, nd, ed) in zip(files, ex.map(dem_scan, files, chunksize=16)):
            name = os.path.basename(f)[:-5]
            tot["spikes"] += sp; tot["pits"] += pt; tot["holes"] += len(ho); tot["nodata"] += nd
            if sp or pt or ho or nd:
                worst.append((sp + pt + len(ho) + nd, name, sp, pt, len(ho), nd))
            i_, j_ = (int(v) for v in name.split("_"))
            hole_at += [(name, bake_terrain.CELL * i_ + bake_terrain.SPACING * k, bake_terrain.CELL * j_ + bake_terrain.SPACING * r) for r, k in ho]
            if ed is not None:
                edges[tuple(int(v) for v in name.split("_"))] = ed
    seams = []
    def off(a, b): return float(np.abs(a - b)[(a > 0.5) & (b > 0.5)].max(initial=0))   # on land on both sides (the mask may differ by a sample)
    for (i, j), (south, west, north, east) in edges.items():
        e = edges.get((i + 1, j)); n_ = edges.get((i, j + 1))
        if e is not None and off(east, e[1]) > 1.01: seams.append(f"{i}_{j}|{i + 1}_{j} {off(east, e[1]):.0f} m")
        if n_ is not None and min(off(north, n_[0]), off(south, n_[2])) > 1.01: seams.append(f"{i}_{j}|{i}_{j + 1} {min(off(north, n_[0]), off(south, n_[2])):.0f} m")   # rows north- or south-first
    worst.sort(reverse=True)
    for w in worst[:10]:
        print(f"  dem {w[1]}: spikes {w[2]}, pits {w[3]}, sea holes {w[4]}, nodata {w[5]}")
    check(tot["nodata"] == 0, f"dem: no nodata or negative samples ({tot['nodata']})")
    check(tot["spikes"] == 0 and tot["pits"] == 0, f"dem: no sample over {SPIKE_M} m above / below its neighbours ({tot['spikes']} spikes, {tot['pits']} pits)")
    # A 0 sample whose 8 neighbours are over 2 m is a hole only where DTM 10 has no height (nodata read as 0). Where DTM 10 has
    # heights at all four quarters of the sample's box (averaging 0.5 m or less: a tidal pool, a narrow inlet; 6 shore samples once
    # the 10 m pixels are averaged, 2026-12-18) it is real ground at sea level. Without the VRT every such sample counts.
    unknown = []
    for name, e, n in hole_at:
        pts = [(e + dx, n + dy) for dx in (-5, 5) for dy in (-5, 5)]
        out = (subprocess.run(["gdallocationinfo", "-valonly", "-geoloc", a.vrt], input="\n".join(f"{x:.1f} {y:.1f}" for x, y in pts),
                              capture_output=True, text=True).stdout.split("\n") if os.path.exists(a.vrt) else [])[:4]
        if len(out) < 4 or any(not v.strip() or float(v) < -1000 for v in out):
            unknown.append(f"{name} {e:.0f} {n:.0f}")
    print(f"INFO dem: {len(hole_at) - len(unknown)} inland samples at sea level where DTM 10 has them so (real shore ground)")
    check(not unknown, f"dem: no sea-level (0) sample inland, all 8 neighbours over 2 m, where DTM 10 has no height ({len(unknown)}: {', '.join(unknown[:8])})")
    check(not seams, f"dem: neighbouring cells agree on their shared edge within 1 m on land ({len(seams)} seams of {len(edges)} cells: {', '.join(seams[:8])})")
    missing = [c for c in dem.get("cells", []) if not os.path.exists(os.path.join(a.data, "dem", f"{c}.gtdm"))]
    check(not missing, f"dem: every land cell of the manifest has its file ({len(missing)} missing: {', '.join(missing[:8])})")
    sea = set(m["covered"]) - set(dem.get("cells", []))
    check(set(dem.get("cells", [])) <= set(m["covered"]), f"dem: {len(dem.get('cells', []))} land cells, {len(sea)} sea cells, all within covered")
    print(f"\n{'ALL OK' if not fails else str(len(fails)) + ' FAILED'}")
    sys.exit(1 if fails else 0)


if __name__ == "__main__":
    main()
