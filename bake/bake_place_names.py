#!/usr/bin/env python3
"""The start screen's place names (owner 2026-12-22: the route button shows the closest village of an unnamed spot):
every OpenStreetMap place node of Norway that is a city, town, village, suburb or quarter, as one line "name<TAB>lat<TAB>lon"
(3 decimals, ~100 m) in unity/Assets/_Rally/Runtime/Gameplay/Resources/PlaceNames.txt (Runtime/Gameplay/PlaceNames.cs).
In the build and not in the data bundle: nothing of the map loads before START ENGINE. No download: reads the Geofabrik
extract the other bakes use.

  python3 -I bake/bake_place_names.py [--osm ~/rally-bake/raw/osm/norway-latest.osm.pbf]
"""
import argparse, json, os, subprocess, tempfile

KINDS = ("city", "town", "village", "suburb", "quarter")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "unity/Assets/_Rally/Runtime/Gameplay/Resources/PlaceNames.txt")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--osm", default=os.path.expanduser("~/rally-bake/raw/osm/norway-latest.osm.pbf"))
    a = ap.parse_args()
    with tempfile.TemporaryDirectory() as tmp:
        out = os.path.join(tmp, "p.geojson")
        subprocess.run(["ogr2ogr", "-f", "GeoJSON", out, a.osm, "points", "-where", "place IN (%s)" % ",".join(f"'{k}'" for k in KINDS)], check=True)
        fs = json.load(open(out, encoding="utf-8"))["features"]
    rows = sorted({((f["properties"].get("name") or "").strip(), round(f["geometry"]["coordinates"][1], 3), round(f["geometry"]["coordinates"][0], 3)) for f in fs})
    rows = [r for r in rows if r[0]]
    os.makedirs(os.path.dirname(OUT), exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        f.write("# Place names © OpenStreetMap contributors (ODbL), bake/bake_place_names.py\n")
        f.writelines(f"{n}\t{lat:.3f}\t{lon:.3f}\n" for n, lat, lon in rows)
    print(len(rows), "places,", os.path.getsize(OUT), "bytes")


if __name__ == "__main__":
    main()
