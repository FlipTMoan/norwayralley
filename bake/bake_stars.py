#!/usr/bin/env python3
"""Bake the Yale Bright Star Catalogue (BSC5, Hoffleit & Warren 1991) into the Unity game's star asset.

Source: NASA HEASARC's copy of the BSC5 (table heasarc_bsc5p, "table_security = public"), one file:
    curl -L -A "Mozilla/5.0 (X11; Linux x86_64)" -o ~/rally-bake/raw/stars/heasarc_bsc5p.tdat.gz \
        https://heasarc.gsfc.nasa.gov/FTP/heasarc/dbase/tdat_files/heasarc_bsc5p.tdat.gz
Run (the download is untrusted data, so isolated mode):
    python3 -I bake/bake_stars.py [raw .tdat.gz] [output .bytes]

Output (little endian), read by Rally.Core.StarCatalog:
    "RSTR"  uint16 version (1)  uint16 count
    count x { uint16 ra (J2000 position moved to epoch 2026.0 by the proper motion; 0..65535 = 0..360 deg),
              int16 dec (-32767..32767 = -90..+90 deg), uint8 vmag ((V + 2) * 20), int8 B-V (* 50, -0.5..2.5) }
Stars to V 6.5, sorted brightest first; those without a position or V magnitude (a few novae and removed entries) are left out.
"""
import gzip, math, os, struct, sys

EPOCH = 2026.0
MAG_LIMIT = 6.5   # naked-eye under a dark sky; the catalogue goes to ~8 for a few entries
raw = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/rally-bake/raw/stars/heasarc_bsc5p.tdat.gz")
out = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(__file__)),
                                                         "../unity/Assets/_Rally/Runtime/World/Resources/Sky/bsc5.bytes")

fields, stars = None, []
with gzip.open(raw, "rt", encoding="latin-1") as f:
    data = False
    for line in f:
        line = line.rstrip("\n")
        if line.startswith("line[1] ="): fields = line.split("=", 1)[1].split()
        elif line == "<DATA>": data = True
        elif line == "<END>": break
        elif data and line:
            v = dict(zip(fields, line.split("|")))
            try: ra, dec, mag = float(v["ra"]), float(v["dec"]), float(v["vmag"])
            except ValueError: continue
            bv = float(v["bv_color"]) if v["bv_color"].strip() else 0.6   # a few have no B-V: sun-like white
            if mag > MAG_LIMIT: continue
            pmra = float(v["pmra"]) if v["pmra"].strip() else 0.0         # arcsec/yr on the sky (mu_ra * cos dec: Arcturus -1.093)
            pmde = float(v["pmdec"]) if v["pmdec"].strip() else 0.0
            dt = EPOCH - 2000.0
            ra = (ra + pmra * dt / 3600.0 / max(0.01, math.cos(math.radians(dec)))) % 360.0
            dec = max(-90.0, min(90.0, dec + pmde * dt / 3600.0))
            stars.append((mag, ra, dec, bv))

stars.sort()
buf = bytearray(b"RSTR" + struct.pack("<HH", 1, len(stars)))
for mag, ra, dec, bv in stars:
    buf += struct.pack("<HhBb", int(round(ra / 360.0 * 65536)) % 65536, int(round(dec / 90.0 * 32767)),
                       max(0, min(255, int(round((mag + 2) * 20)))), max(-25, min(125, int(round(bv * 50)))))
os.makedirs(os.path.dirname(out), exist_ok=True)
with open(out, "wb") as f: f.write(buf)
print(f"{len(stars)} stars, V {stars[0][0]:.2f}..{stars[-1][0]:.2f}, {len(buf)} bytes -> {out}")
