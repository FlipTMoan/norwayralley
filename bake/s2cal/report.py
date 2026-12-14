"""s2_stats.json + the game palette -> markdown tables for the calibration report (plan §8).

  env -u PROJ_DATA ~/rally-bake/venv-s2/bin/python bake/s2cal/report.py s2_stats.json > tables.md
"""
import json, sys
import numpy as np
from s2cal import swatch, lab, de2000
from game_palette import palette, TARGETS

SEASONS = {"spring": (4, 5), "summer": (6, 7, 8), "autumn": (9, 10), "march": (3,)}


def hexs(c): return "#" + "".join(f"{int(round(v * 255)):02x}" for v in swatch(c))


def main(path):
    rows = json.load(open(path)); pal = palette()
    agg = {}
    for r in rows:
        for s, ms in SEASONS.items():
            if r["month"] in ms:
                agg.setdefault((r["class"], s), []).append(r)
                agg.setdefault((r["class"], s, r["region"]), []).append(r)

    def med(rs):   # pixel-weighted median of per-(area,month) medians
        w = np.array([r["pixels"] for r in rs], float); m = np.array([r["median"] for r in rs])
        return np.array([np.average(m[:, i], weights=w) for i in range(3)]), sum(r["pixels"] for r in rs), len({r["area"] for r in rs})

    print("## Summer (Jun-Aug), all regions: Sentinel-2 vs game (linear albedo)\n")
    print("| S-2 class | areas | pixels | S-2 median R,G,B | NDVI | game colour | game R,G,B | lum game/S-2 | ΔE2000 (lit, ACES) |")
    print("|---|---|---|---|---|---|---|---|---|")
    for c in TARGETS:
        rs = agg.get((c, "summer"))
        if not rs: continue
        m, n, a = med(rs); nd = np.median([r["ndvi"] for r in rs])
        for g in TARGETS[c]:
            gv = np.array(pal[g]); lum = lambda v: v @ [0.2126, 0.7152, 0.0722]
            print(f"| {c} | {a} | {n} | {m.round(3).tolist()} {hexs(m)} | {nd:.2f} | {g} | {gv.round(3).tolist()} {hexs(gv)} | {lum(gv) / lum(m):.2f} | {de2000(lab(swatch(m)), lab(swatch(gv))):.1f} |")
    print("\n## By season (all regions), S-2 median R,G,B\n")
    print("| class | " + " | ".join(SEASONS) + " |"); print("|---" * (len(SEASONS) + 1) + "|")
    for c in TARGETS:
        cells = []
        for s in SEASONS:
            rs = agg.get((c, s)); cells.append(f"{med(rs)[0].round(3).tolist()} {hexs(med(rs)[0])}" if rs else "–")
        print(f"| {c} | " + " | ".join(cells) + " |")
    print("\n## Summer by region, S-2 median R,G,B (pixels)\n")
    regs = ["south", "west", "mountains", "trondelag", "nordland", "finnmark"]
    print("| class | " + " | ".join(regs) + " |"); print("|---" * (len(regs) + 1) + "|")
    for c in TARGETS:
        cells = []
        for g in regs:
            rs = agg.get((c, "summer", g)); cells.append(f"{med(rs)[0].round(3).tolist()} ({med(rs)[1]})" if rs else "–")
        print(f"| {c} | " + " | ".join(cells) + " |")


if __name__ == "__main__":
    main(sys.argv[1])
