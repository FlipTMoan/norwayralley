#!/usr/bin/env python3
"""
The heights of Akershus, the Royal Palace and the ramparts of Fredriksten and Vardohus in the game's landmark tables (LandmarkTable.Fortress.cs, LandmarkTable.Palace.cs, LandmarkTable.Akershus.g.cs), read from the height files that
bake_fine.py and fetch_surface.py left on this machine: raw/dom1 (Kartverket's surface model, 1 m) and raw/dtm2 (its terrain model, a sample every 2 m), CC BY 4.0. Nothing is downloaded.

Usage:  python3 -I bake/measure_landmarks.py [--raw ~/rally-bake/raw]           prints each measured height with the file it is in
        python3 -I bake/measure_landmarks.py --walls                            also writes the ramparts' foot and crown (LandmarkTable.<place>.g.cs)
"""
import argparse, gzip, os, re, sys
import numpy as np
HERE = os.path.dirname(os.path.abspath(__file__)); sys.path.insert(0, HERE)
import bake_fine as bf, bake_houses as bh
WORLD = os.path.join(HERE, "../unity/Assets/_Rally/Runtime/World")
X0, Y0, SIDE = 261120, 6648320, 1792
# --walls: the table's name, the south-west corner and side of the square read, the lines (their OSM ways) that stand free on level ground: their crown is the surface model's own height
PLACES = [("Akershus", X0, Y0, SIDE, ()), ("Fredriksten", 293376, 6558464, 768, ("w364096599",)), ("Vardohus", 1096960, 7886592, 768, ())]


def load(raw, X0=X0, Y0=Y0, SIDE=SIDE):
    dom, dtm, files = bh.Surface(X0, Y0, SIDE), bh.Grid(X0, Y0, SIDE), []
    for folder, grid in (("dom1", dom), ("dtm2", dtm)):
        for f, w in bh.windows(raw, folder).items():
            i, j, n, m = w
            if (i + n) * 256 <= X0 or i * 256 >= X0 + SIDE or (j + m) * 256 <= Y0 or j * 256 >= Y0 + SIDE:
                continue
            body = gzip.open(os.path.join(raw, folder, f)).read()
            grid.put(w, bf.read_nc(body, n * 256, m * 256) if folder == "dom1" else bf.read_nc(body, n * 128 + 1, m * 128 + 1))
            files.append((folder, f, i * 256, j * 256, (i + n) * 256, (j + m) * 256))
    return dom, dtm, files


# name, model, what is taken of the box (E0, N0, E1, N1)
SPOTS = [
    ("north wing, ridge", "dom1", "max", (261603, 6648733, 261628, 6648736)), ("north wing, eaves (south)", "dom1", "median", (261614, 6648729, 261628, 6648731)), ("north wing, ground north", "dtm2", "median", (261603, 6648743, 261628, 6648747)),
    ("west wing north part, ridge", "dom1", "median", (261601, 6648703, 261604, 6648726)), ("west wing north part, ground west", "dtm2", "median", (261588, 6648704, 261594, 6648726)),
    ("west wing south part, ridge", "dom1", "median", (261603, 6648680, 261605, 6648697)), ("west wing south part, ground west", "dtm2", "median", (261590, 6648680, 261596, 6648697)),
    ("south wing, ridge", "dom1", "median", (261606, 6648669, 261627, 6648670)), ("south wing, eaves (south)", "dom1", "median", (261603, 6648665, 261628, 6648666)), ("south wing, ground south", "dtm2", "median", (261602, 6648655, 261618, 6648660)),
    ("east range, ridge", "dom1", "median", (261623, 6648710, 261626, 6648727)), ("east range, flat part", "dom1", "median", (261621, 6648692, 261625, 6648705)), ("courtyard", "dtm2", "median", (261609, 6648690, 261615, 6648720)),
    ("Romerikstarnet, in the skirt", "dom1", "max", (261605, 6648724, 261613, 6648731)), ("Blatarnet, in the lantern", "dom1", "max", (261610, 6648674, 261619, 6648682)),
    ("Jomfrutarnet, top", "dom1", "max", (261628, 6648643, 261637, 6648652)), ("Jomfrutarnet, ground east", "dtm2", "median", (261639, 6648643, 261643, 6648652)),
    ("terrace at the south wing", "dom1", "median", (261623, 6648654, 261629, 6648661)), ("Knutstarnet, top", "dom1", "median", (261581, 6648742, 261588, 6648749)),
    ("pier at the south wing's corner", "dom1", "median", (261600, 6648677, 261602, 6648681)),
    ("Munks tarn, top", "dom1", "max", (261628, 6648601, 261636, 6648609)), ("Munks tarn, ground outside", "dtm2", "min", (261624, 6648596, 261630, 6648602)),
    ("Det dobbelte batteri, ridge", "dom1", "median", (261582, 6648820, 261600, 6648822)), ("Det dobbelte batteri, eaves west", "dom1", "median", (261574, 6648808, 261575, 6648824)), ("Det dobbelte batteri, ground west", "dtm2", "median", (261570, 6648808, 261572, 6648824)),
    ("palace main wing, parapet", "dom1", "median", (261232, 6649912, 261236, 6649916)), ("palace main wing, flat roof", "dom1", "median", (261205, 6649890, 261215, 6649900)), ("palace north wing, roof", "dom1", "median", (261195, 6649940, 261210, 6649948)),
    ("palace south wing, roof", "dom1", "median", (261150, 6649868, 261160, 6649876)), ("palace portico, roof", "dom1", "max", (261217, 6649872, 261224, 6649880)), ("palace, ground in front", "dtm2", "median", (261228, 6649868, 261234, 6649876)), ("palace, ground behind", "dtm2", "median", (261182, 6649900, 261190, 6649910)),
    ("monument, top", "dom1", "max", (261277, 6649831, 261289, 6649843)), ("monument, ground", "dtm2", "median", (261290, 6649831, 261294, 6649843)),
    ("terrace edge", "dtm2", "median", (261297, 6649816, 261303, 6649822)), ("foot of the stairs", "dtm2", "median", (261312, 6649814, 261316, 6649818)),
]


def walls(dom, dtm, name="Akershus", free=()):
    src = open(os.path.join(WORLD, "LandmarkTable.Osm.g.cs"), encoding="utf-8").read()
    anchor = np.array([float(x) for x in re.search(name + r"WallsAnchor = new double2\(([\d.]+), ([\d.]+)\)", src).groups()]); k = src.index(name + "WallsLines =")
    out = []
    for t, way in re.findall(r"new\[\] \{([^}]*)\},?\s*(?://\s*(w\d+))?", src[k:src.index("};\n", k)]):
        v = np.array([float(x) for x in re.findall(r"(-?[\d.]+)f", t)]).reshape(-1, 2) + anchor; foot, crown = [], []
        for i in range(len(v)):
            lo, hi = [], []
            for j in (i - 1, i):                       # up to 8 m along each of the point's two walls; the outside is on a wall's right (OSM's rule)
                if not 0 <= j < len(v) - 1:
                    continue
                p, q = v[j], v[j + 1]; L = np.hypot(*(q - p)); d = (q - p) / L; n = np.array([d[1], -d[0]]); s = np.linspace(0.5, min(8, L), 9)[:, None]; m = p + s * d if j == i else q - s * d
                g = lambda a, o: a.at((m + n * o)[:, 0], (m + n * o)[:, 1])
                inside, top = np.median(np.max([g(dtm, -o) for o in (1, 2, 3)], 0)), np.nanmedian(np.max([g(dom, o) for o in (-1, 0, 1)], 0)) if np.isfinite(g(dom, 0)).any() else np.nan
                lo.append(np.median(np.min([g(dtm, o) for o in (2, 3, 4)], 0))); hi.append(top if 0.3 <= top - inside <= 1.8 or way in free else inside + 0.8)   # the parapet; not a tree or a house over the wall
            foot.append(min(lo)); crown.append(max(max(hi), min(lo) + 0.6))
        if not np.isfinite(foot + crown).all():
            print(f"{name} {way}: outside the files, no heights"); foot = crown = None
        out.append((foot, crown))
    row = lambda f: "null" if f is None else "new[] { " + ", ".join(f"{x:.1f}f" for x in f) + " }"
    with open(os.path.join(WORLD, f"LandmarkTable.{name}.g.cs"), "w", encoding="utf-8") as o:
        o.write("// Generated by bake/measure_landmarks.py --walls from Kartverket's surface and terrain models (raw/dom1, raw/dtm2 of 2026-12-22, CC BY 4.0): do not edit.\nnamespace Rally.World\n{\n"
                "    public static partial class LandmarkTable\n    {\n        /// <summary>Metres above the sea at each point of " + name + "WallsLines: the ground outside the wall, and its crown.</summary>\n        static float[][] " + name + "WallsFoot() => new[]\n        {\n"
                + "".join(f"            {row(f)},\n" for f, _ in out) + "        };\n        static float[][] " + name + "WallsCrown() => new[]\n        {\n" + "".join(f"            {row(c)},\n" for _, c in out) + "        };\n    }\n}\n")


def main():
    ap = argparse.ArgumentParser(); ap.add_argument("--raw", default=os.path.expanduser("~/rally-bake/raw")); ap.add_argument("--walls", action="store_true"); a = ap.parse_args()
    dom, dtm, files = load(a.raw)
    for name, model, stat, (e0, n0, e1, n1) in SPOTS:
        e, n = np.meshgrid(np.arange(e0 + .5, e1), np.arange(n0 + .5, n1)); v = (dom if model == "dom1" else dtm).at(e, n)
        f = [x[1] for x in files if x[0] == model and x[2] <= e0 and x[3] <= n0 and x[4] >= e1 and x[5] >= n1]
        print(f"{name:36s} {getattr(np, 'nan' + stat)(v):6.1f}  {stat:6s} {model}/{f[0] if f else 'over two files'}{'' if np.isfinite(v).all() else '  NOT COVERED'}")
    if a.walls:
        for name, x, y, side, free in PLACES:
            walls(*load(a.raw, x, y, side)[:2], name, free)


if __name__ == "__main__":
    main()
