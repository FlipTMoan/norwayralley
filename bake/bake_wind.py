#!/usr/bin/env python3
"""Every wind turbine in Norway as a small table for the skyline (World/Sights/WindParks.cs), from the OSM extract that is here already.

    python3 bake/bake_wind.py ~/rally-bake/raw/osm/norway-latest.osm.pbf unity/Assets/_Rally/Runtime/World/Resources/Sights/WindTurbines.bytes

Points with generator:source=wind and a height. Rows of 12 bytes, little endian: E, N (EPSG:25833, int32 metres), height and rotor diameter (uint16 decimetres, 0 unknown).
The height is the tip's: 1,417 of 1,434 carry ref:hinder, the aviation obstacle register, which measures to the highest point (2026-12-27)."""
import csv, os, re, struct, subprocess, sys

csv.field_size_limit(10**8)
src, out = sys.argv[1], sys.argv[2]
p = subprocess.Popen(["ogr2ogr", "-f", "CSV", "/vsistdout/", src, "points", "-t_srs", "EPSG:25833", "-lco", "GEOMETRY=AS_XY", "-where", "other_tags LIKE '%\"wind\"%'"],
                     stdout=subprocess.PIPE, text=True, env=dict(os.environ, OGR_INTERLEAVED_READING="YES"))
rows = []
for r in csv.DictReader(p.stdout):
    t = dict(re.findall(r'"([^"]*)"=>"([^"]*)"', r["other_tags"]))
    if t.get("generator:source") != "wind" or "height" not in t:   # four without a height: small ones, no skyline
        continue
    num = lambda k: float(m.group(0)) if (m := re.match(r"[\d.]+", t.get(k, ""))) else 0
    e, n = round(float(r["X"])), round(float(r["Y"]))
    if any(abs(e - a[0]) < 20 and abs(n - a[1]) < 20 for a in rows):
        continue
    rows.append((e, n, round(num("height") * 10), round(num("rotor:diameter") * 10)))
if p.wait() or len(rows) < 1000:
    sys.exit(f"only {len(rows)} turbines read")
rows.sort()
with open(out, "wb") as f:
    f.write(b"".join(struct.pack("<iiHH", *r) for r in rows))
print(len(rows), "turbines,", os.path.getsize(out), "bytes")
