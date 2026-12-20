#!/usr/bin/env python3
"""
Official building types from Kartverket's Matrikkelen – Bygningspunkt (Geonorge, CC BY 4.0) → layer "osmt" of the osm cells
(tasks/plan_20261219_buildings.md, step D3, 2026-12-19; all of Norway from 2026-12-20, 4.7 min).

Joins every OSM building (layer osmb: id = the way id, −id for a relation) to the register through OSM's `ref:bygningsnr` (the
Kartverket building import, ~95 % of Norway's OSM buildings carry it; a list "a;b" takes the first number the register has).

Layer osmt (one object per joined building, keyed like osmb; gtype point, no parts, read without geometry); attrs, byte-sized
codes through the global dictionary dict/osmt.json (code = index + 1 as gtnd does):
  t  bygningstype, the register's 3-digit code (111 detached house … 143 block of flats 5+ floors … 321 shop … 671 church)
  g  næringsgruppe letter (X homes, Y no business, G retail, I hotels and food, …), "" when empty
  u  bruksenheter (units: flats, premises) in buckets 0: 0–1, 1: 2, 2: 3–5, 3: 6–10, 4: 11–30, 5: 31–100, 6: over 100
  f  flags: 1 SEFRAK (built before ~1900), 2 a listed or protected building (harkulturminne)

Input: the county's (or Norway's) FGDB from Geonorge (Basisdata_<nr>_<name>_25833_MatrikkelenBygning_FGDB.gdb, layers bygning and
bruksenhet), and the OSM extract (norway-latest.osm.pbf) for the ids' ref:bygningsnr; both read through `ogr2ogr -f CSV`
(no GDAL Python binding needed). Run with python3 -I.
Output: a TEST copy of the bundle (--out): hard links of --data, the touched osm cells, dict/ and manifest.json real files.

Usage:  python3 -I bake/bake_building_types.py --gdb ~/rally-bake/raw/matrikkel/oslo/Basisdata_03_Oslo_25833_MatrikkelenBygning_FGDB.gdb \\
            --pbf ~/rally-bake/raw/osm/norway-latest.osm.pbf --data ~/rally-bake/data --out ~/rally-bake/work/types-test/data
        python3 -I bake/bake_global.py --tables-only --out ~/rally-bake/work/types-test/data   (dict tables, manifest.bin)
        python3 -I bake/bake_building_types.py --selftest
"""
import argparse, csv, json, os, re, subprocess, sys, tempfile, time
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
from bake_building_heights import link_bundle, write_cell_safely

CELL = 8192
UNIT_EDGES = [1, 2, 5, 10, 30, 100]   # bucket k holds units ≤ UNIT_EDGES[k]; past the last: 6
GROUPS = ["", "A", "B", "C", "D", "E", "F", "G", "H", "I", "J", "K", "L", "M", "N", "O", "P", "Q", "R", "S", "T", "U", "X", "Y", "Z"]
DICT = {"t": list(range(1000)), "g": GROUPS, "u": list(range(7)), "f": list(range(4))}
REF = re.compile(r'"ref:bygningsnr"=>"([^"]+)"')


def unit_bucket(n):
    for k, e in enumerate(UNIT_EDGES):
        if n <= e:
            return k
    return len(UNIT_EDGES)


def encode(rec, units):
    g = rec.get("naringsgruppe") or ""
    return {"t": int(rec["bygningstype"]), "g": g if g in GROUPS else "", "u": unit_bucket(units),
            "f": (1 if rec.get("harsefrakminne") == "1" else 0) | (2 if rec.get("harkulturminne") == "1" else 0)}


def first_known(ref, register):
    """The first number of an OSM ref:bygningsnr ("123", "123;456") the register has, or None."""
    for x in re.split(r"[;, ]+", ref.strip()):
        if x in register:
            return x
    return None


def csv_of(src, layer, cols, tmp, extra=()):
    out = os.path.join(tmp, layer + ".csv")
    subprocess.run(["ogr2ogr", "-f", "CSV", out, src, layer, "-select", ",".join(cols), *extra], check=True,
                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
    return out


def main():
    ap = argparse.ArgumentParser(description=__doc__.split("\n")[1])
    ap.add_argument("--gdb", required=False)
    ap.add_argument("--pbf", default=os.path.expanduser("~/rally-bake/raw/osm/norway-latest.osm.pbf"))
    ap.add_argument("--data", default=os.path.expanduser("~/rally-bake/data"))
    ap.add_argument("--out", default=os.path.expanduser("~/rally-bake/work/types-test/data"))
    ap.add_argument("--selftest", action="store_true")
    a = ap.parse_args()
    if a.selftest:
        return selftest()
    if not a.gdb:
        raise SystemExit("--gdb is required")
    if os.path.realpath(a.out).startswith(os.path.realpath(a.data)):
        raise SystemExit("--out must not be inside --data")
    from pyproj import Transformer
    to_ll = Transformer.from_crs("EPSG:25833", "EPSG:4326", always_xy=True)
    tmp = tempfile.mkdtemp(prefix="types-")
    t0 = time.time()
    # The register: building number → record; units per building (bruksenhet → bygningid → number).
    bcsv = csv_of(a.gdb, "bygning", ["bygningsnummer", "bygningid", "bygningstype", "bygningsstatus", "harkulturminne",
                                      "harsefrakminne", "naringsgruppe"], tmp, ["-lco", "GEOMETRY=AS_XY"])
    register, by_id, xs, ys = {}, {}, [], []
    for r in csv.DictReader(open(bcsv)):
        if not r["bygningstype"]:
            continue
        register[r["bygningsnummer"]] = r
        by_id[r["bygningid"]] = r["bygningsnummer"]
        xs.append(float(r["X"])); ys.append(float(r["Y"]))
    units = {}
    for r in csv.DictReader(open(csv_of(a.gdb, "bruksenhet", ["bygning_fk"], tmp))):
        nr = by_id.get(r["bygning_fk"])
        if nr:
            units[nr] = units.get(nr, 0) + 1
    print(f"register: {len(register)} buildings, {sum(units.values())} units, {time.time() - t0:.0f} s", flush=True)
    # The register's box in lon/lat (+ 500 m), for the OSM read.
    e0, n0, e1, n1 = min(xs) - 500, min(ys) - 500, max(xs) + 500, max(ys) + 500
    (lo0, la0), (lo1, la1) = to_ll.transform(e0, n0), to_ll.transform(e1, n1)
    ocsv = csv_of(a.pbf, "multipolygons", ["osm_id", "osm_way_id", "other_tags"], tmp,
                  ["-spat", str(lo0), str(la0), str(lo1), str(la1), "-where", "building IS NOT NULL"])
    joined = {}
    for r in csv.DictReader(open(ocsv)):
        m = REF.search(r["other_tags"] or "")
        if not m:
            continue
        nr = first_known(m.group(1), register)
        if nr is None:
            continue
        key = int(r["osm_way_id"]) if r["osm_way_id"] else -int(r["osm_id"])
        joined[key] = encode(register[nr], units.get(nr, 0))
    print(f"OSM: {len(joined)} buildings joined, {time.time() - t0:.0f} s", flush=True)
    # The osm cells over the register's box.
    link_bundle(a.data, a.out)
    gd = {"osmb": json.load(open(os.path.join(a.data, "dict", "osmb.json")))}
    total = 0
    for i in range(int(e0) // CELL, int(e1) // CELL + 1):
        for j in range(int(n0) // CELL, int(n1) // CELL + 1):
            path = os.path.join(a.out, "osm", f"{i}_{j}.gtnd")
            if not os.path.exists(path):
                continue
            layers = gtnd.read_cell(open(path, "rb").read())
            if "osmb" not in layers:   # a cell without buildings (sea, mountains)
                continue
            h, objs = gtnd.decode_layer(layers["osmb"], gd)
            rows = []
            for o in objs:
                if "building" not in o.attrs:
                    continue
                key = -o.id if o.gtype == gtnd.RELATION else o.id
                if key in joined:
                    rows.append(gtnd.Obj(key, gtnd.POINT, [], joined[key]))
            if not rows:
                continue
            rows.sort(key=lambda r: r.id)
            before = os.path.getsize(path)
            raw = gtnd.encode_layer(rows, "4326", h["q"], 0, h["origin"], {"layer": "osmt"}, DICT, "osmt")
            after = write_cell_safely(path, [(n, layers[n]) for n in layers if n != "osmt"] + [("osmt", raw)])
            total += len(rows)
            nb = sum(1 for o in objs if "building" in o.attrs)
            print(f"cell {i}_{j}: {len(rows)} of {nb} buildings typed, {before} → {after} bytes "
                  f"(+{after - before}, {(after - before) / len(rows):.1f} B per building)", flush=True)
    json.dump(DICT, open(os.path.join(a.out, "dict", "osmt.json"), "w"), separators=(",", ":"))
    mp = os.path.join(a.out, "manifest.json")
    man = json.load(open(mp))
    g = man["groups"]["osm"]
    if "osmt" not in g["layers"]:
        g["layers"].append("osmt")
    man["stamps"]["osm"] = man["stamps"]["osm"][:8] + "typ1"
    man["stamps"]["dict"] = man["stamps"]["dict"][:8] + "typ1"
    man["sources"]["matrikkel"] = ("Kartverket Matrikkelen – Bygningspunkt (Geonorge, CC BY 4.0), " + os.path.basename(a.gdb.rstrip("/"))
                                   + ", " + time.strftime("%Y-%m-%dT%H:%M:%SZ", time.gmtime()))
    json.dump(man, open(mp + ".tmp", "w"), separators=(",", ":"))
    os.replace(mp + ".tmp", mp)
    print(f"typed {total} buildings in {time.time() - t0:.0f} s")


def selftest():
    assert [unit_bucket(n) for n in (0, 1, 2, 3, 5, 6, 10, 11, 30, 31, 100, 101, 433)] == [0, 0, 1, 2, 2, 3, 3, 4, 4, 5, 5, 6, 6]
    reg = {"200": {}, "300": {}}
    assert first_known("100;200", reg) == "200" and first_known("300", reg) == "300" and first_known("9", reg) is None
    e = encode({"bygningstype": "143", "naringsgruppe": "G", "harsefrakminne": "1", "harkulturminne": "1"}, 40)
    assert e == {"t": 143, "g": "G", "u": 5, "f": 3}, e
    assert encode({"bygningstype": "111", "naringsgruppe": "Æ"}, 1) == {"t": 111, "g": "", "u": 0, "f": 0}
    print("selftest ok")


if __name__ == "__main__":
    main()
