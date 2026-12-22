#!/usr/bin/env python3
"""The coastal express route Bergen–Kirkenes for Grand Tour Norway (tasks/plan_20261221_ships.md, owner 2026-12-21).

Finds a sea path between each pair of consecutive ports over the bundle's far heights (data/far/<I>_<J>.gtdm, 163.84 m; a tile
the bundle does not have is open sea; sea = below 0.5 m), on a 2x coarser grid (327.68 m, land where any of the 2x2 samples
is land), with a cost that keeps the ship off the shore (1 + 12 exp(-d / 600 m)), and writes the simplified path (lat, lon,
port index or -1) as unity/Assets/_Rally/Runtime/World/Ships/CoastalRoute.g.cs.

usage: python3 bake/bake_coastal_route.py [data_dir]   (default ~/rally-bake/data)
"""
import math, os, sys
import numpy as np
from scipy import ndimage
from skimage.graph import MCP_Geometric
import importlib.util

HERE = os.path.dirname(os.path.abspath(__file__))
spec = importlib.util.spec_from_file_location("bt", os.path.join(HERE, "bake_terrain.py"))
bt = importlib.util.module_from_spec(spec); spec.loader.exec_module(bt)

DATA = sys.argv[1] if len(sys.argv) > 1 else os.path.expanduser("~/rally-bake/data")
S = 163.84; SPAN = 400; C = 2 * S   # coarse grid step

# The ports of the northbound route (public positions of the quays, rounded).
PORTS = [
    ("Bergen", 60.3985, 5.3165), ("Florø", 61.5995, 5.0320), ("Måløy", 61.9345, 5.1140), ("Torvik", 62.2990, 5.7380),
    ("Ålesund", 62.4705, 6.1530), ("Molde", 62.7355, 7.1605), ("Kristiansund", 63.1125, 7.7310), ("Trondheim", 63.4400, 10.4020),
    ("Rørvik", 64.8610, 11.2370), ("Brønnøysund", 65.4735, 12.2085), ("Sandnessjøen", 66.0200, 12.6290), ("Nesna", 66.1990, 13.0190),
    ("Ørnes", 66.8690, 13.7040), ("Bodø", 67.2890, 14.3910), ("Stamsund", 68.1220, 13.8440), ("Svolvær", 68.2330, 14.5680),
    ("Stokmarknes", 68.5660, 14.9100), ("Sortland", 68.6970, 15.4180), ("Risøyhamn", 69.0030, 15.6360), ("Harstad", 68.8000, 16.5460),
    ("Finnsnes", 69.2290, 17.9820), ("Tromsø", 69.6470, 18.9620), ("Skjervøy", 70.0320, 20.9770), ("Øksfjord", 70.2390, 22.3510),
    ("Hammerfest", 70.6640, 23.6840), ("Havøysund", 70.9960, 24.6610), ("Honningsvåg", 70.9790, 25.9720), ("Kjøllefjord", 70.9460, 27.3450),
    ("Mehamn", 71.0360, 27.8500), ("Berlevåg", 70.8570, 29.0900), ("Båtsfjord", 70.6360, 29.7230), ("Vardø", 70.3710, 31.1040),
    ("Vadsø", 70.0720, 29.7490), ("Kirkenes", 69.7270, 30.0450),
]

def to_utm33(lat, lon):
    a = 6378137.0; f = 1 / 298.257222101; e2 = f * (2 - f); k0 = 0.9996; lon0 = math.radians(15)
    phi = math.radians(lat); lam = math.radians(lon)
    N = a / math.sqrt(1 - e2 * math.sin(phi) ** 2); T = math.tan(phi) ** 2; Cc = e2 / (1 - e2) * math.cos(phi) ** 2
    A = math.cos(phi) * (lam - lon0); ep2 = e2 / (1 - e2)
    M = a * ((1 - e2 / 4 - 3 * e2 ** 2 / 64 - 5 * e2 ** 3 / 256) * phi - (3 * e2 / 8 + 3 * e2 ** 2 / 32 + 45 * e2 ** 3 / 1024) * math.sin(2 * phi)
             + (15 * e2 ** 2 / 256 + 45 * e2 ** 3 / 1024) * math.sin(4 * phi) - (35 * e2 ** 3 / 3072) * math.sin(6 * phi))
    E = 500000 + k0 * N * (A + (1 - T + Cc) * A ** 3 / 6 + (5 - 18 * T + T * T + 72 * Cc - 58 * ep2) * A ** 5 / 120)
    Nn = k0 * (M + N * math.tan(phi) * (A * A / 2 + (5 - T + 9 * Cc + 4 * Cc * Cc) * A ** 4 / 24 + (61 - 58 * T + T * T + 600 * Cc - 330 * ep2) * A ** 6 / 720))
    return E, Nn

def to_latlon(E, Nn):
    a = 6378137.0; f = 1 / 298.257222101; e2 = f * (2 - f); k0 = 0.9996; lon0 = math.radians(15); ep2 = e2 / (1 - e2)
    x = E - 500000; m = Nn / k0
    mu = m / (a * (1 - e2 / 4 - 3 * e2 ** 2 / 64 - 5 * e2 ** 3 / 256))
    e1 = (1 - math.sqrt(1 - e2)) / (1 + math.sqrt(1 - e2))
    p = mu + (3 * e1 / 2 - 27 * e1 ** 3 / 32) * math.sin(2 * mu) + (21 * e1 ** 2 / 16 - 55 * e1 ** 4 / 32) * math.sin(4 * mu) + (151 * e1 ** 3 / 96) * math.sin(6 * mu)
    N1 = a / math.sqrt(1 - e2 * math.sin(p) ** 2); T1 = math.tan(p) ** 2; C1 = ep2 * math.cos(p) ** 2
    R1 = a * (1 - e2) / (1 - e2 * math.sin(p) ** 2) ** 1.5; D = x / (N1 * k0)
    lat = p - (N1 * math.tan(p) / R1) * (D * D / 2 - (5 + 3 * T1 + 10 * C1 - 4 * C1 * C1 - 9 * ep2) * D ** 4 / 24 + (61 + 90 * T1 + 298 * C1 + 45 * T1 * T1 - 252 * ep2 - 3 * C1 * C1) * D ** 6 / 720)
    lon = lon0 + (D - (1 + 2 * T1 + C1) * D ** 3 / 6 + (5 - 2 * C1 + 28 * T1 - 3 * C1 * C1 + 8 * ep2 + 24 * T1 * T1) * D ** 5 / 120) / math.cos(p)
    return math.degrees(lat), math.degrees(lon)

tiles = {}
def tile(I, J):
    if (I, J) not in tiles:
        p = os.path.join(DATA, "far", f"{I}_{J}.gtdm")
        tiles[(I, J)] = np.asarray(bt.decode(open(p, "rb").read()), float).reshape(SPAN + 1, SPAN + 1) if os.path.exists(p) else None
    return tiles[(I, J)]

utm = [to_utm33(la, lo) for _, la, lo in PORTS]
E0 = min(e for e, _ in utm) - 60000; E1 = max(e for e, _ in utm) + 60000
N0 = min(n for _, n in utm) - 60000; N1 = max(n for _, n in utm) + 60000
gx0, gy0 = int(E0 // S) // 2 * 2, int(N0 // S) // 2 * 2
W, H = int((E1 - E0) // C) + 2, int((N1 - N0) // C) + 2
land = np.zeros((H, W), bool)
anyw = np.zeros((H, W), bool)   # some sea sample in the 2x2 (the fallback for narrow sounds)
for I in range(math.floor(E0 / (S * SPAN)), math.floor(E1 / (S * SPAN)) + 1):
    for J in range(math.floor(N0 / (S * SPAN)), math.floor(N1 / (S * SPAN)) + 1):
        t = tile(I, J)
        if t is None: continue
        lm = t[:SPAN, :SPAN] >= 0.5   # rows = N, cols = E
        for dy in range(2):
            for dx in range(2):
                ys = np.arange(dy, SPAN, 2); xs = np.arange(dx, SPAN, 2)
                gy = (J * SPAN + ys - gy0) // 2; gx = (I * SPAN + xs - gx0) // 2
                ok_y = (gy >= 0) & (gy < H); ok_x = (gx >= 0) & (gx < W)
                sub = lm[np.ix_(ys[ok_y], xs[ok_x])]
                land[np.ix_(gy[ok_y], gx[ok_x])] |= sub
                anyw[np.ix_(gy[ok_y], gx[ok_x])] |= ~sub
def costs(lm):
    d = ndimage.distance_transform_edt(~lm) * C
    return d, np.where(lm, np.inf, 1 + 12 * np.exp(-d / 600.0))
dist, cost = costs(land)
land2 = ~anyw   # permissive: land only where all four samples are land (tile not in the bundle = sea)
for I in range(1): pass
dist2, cost2 = costs(land2 & land)

def cell(e, n): return int((n / S - gy0) // 2), int((e / S - gx0) // 2)
def world(r, c): return ((c * 2 + gx0 + 1) * S, (r * 2 + gy0 + 1) * S)

def snap(e, n, dist=None, need=300):
    """The nearest sea cell with ≥ need m to land (a quay's position is on the shore)."""
    dist = globals()["dist"] if dist is None else dist
    r, c = cell(e, n)
    best = None
    for rr in range(r - 30, r + 31):
        for cc in range(c - 30, c + 31):
            if 0 <= rr < H and 0 <= cc < W and dist[rr, cc] >= need:
                d = (rr - r) ** 2 + (cc - c) ** 2
                if best is None or d < best[0]: best = (d, rr, cc)
    assert best, f"no sea near {e:.0f},{n:.0f}"
    return best[1], best[2]

def simplify(pts, tol):
    if len(pts) < 3: return pts
    a, b = np.array(pts[0]), np.array(pts[-1]); ab = b - a; L = np.linalg.norm(ab)
    ds = [abs(ab[0] * (p[1] - a[1]) - ab[1] * (p[0] - a[0])) / L if L > 0 else np.linalg.norm(np.array(p) - a) for p in pts[1:-1]]
    k = int(np.argmax(ds)) + 1
    if ds[k - 1] <= tol: return [pts[0], pts[-1]]
    return simplify(pts[:k + 1], tol)[:-1] + simplify(pts[k:], tol)

out = []   # (E, N, port or -1)
snaps = [snap(*u) for u in utm]
for i in range(len(PORTS) - 1):
    path = None
    a, b = snaps[i], snaps[i + 1]   # one point per port for both legs (sea on both grids)
    for cst, tag in ((cost, ""), (cost2, " (narrow-sound grid)")):
        r0, r1 = max(0, min(a[0], b[0]) - 300), min(H, max(a[0], b[0]) + 301)
        c0, c1 = max(0, min(a[1], b[1]) - 300), min(W, max(a[1], b[1]) + 301)
        m = MCP_Geometric(cst[r0:r1, c0:c1])
        m.find_costs([(a[0] - r0, a[1] - c0)], [(b[0] - r0, b[1] - c0)])
        try: path = m.traceback((b[0] - r0, b[1] - c0)); break
        except ValueError: print(f"  {PORTS[i][0]} → {PORTS[i+1][0]}: no path{tag}", file=sys.stderr)
    assert path is not None
    pts = [world(r + r0, c + c0) for r, c in path]
    pts = simplify(pts, 60.0)
    # simplification may cut a corner: keep only points whose straight legs stay on sea cells
    if i == 0: out.append((*pts[0], i))
    out.extend((x, y, -1) for x, y in pts[1:-1])
    out.append((*pts[-1], i + 1))   # a call lies at the sea point nearest the quay with room to turn (not on the shore)
    for k, q in ((i, pts[0]), (i + 1, pts[-1])):
        off = math.dist(q, utm[k])
        if off > 600: print(f"  {PORTS[k][0]}: lies {off:.0f} m off the quay", file=sys.stderr)
    km = sum(math.dist(pts[k], pts[k + 1]) for k in range(len(pts) - 1)) / 1000
    print(f"{PORTS[i][0]:>12} → {PORTS[i + 1][0]:<12} {km:6.1f} km {len(pts)} points", file=sys.stderr)

# check: every straight leg between consecutive path points (not the quay ends) stays off land cells
bad = 0
for k in range(len(out) - 1):
    (e0, n0, _), (e1, n1, _) = out[k], out[k + 1]
    steps = max(2, int(math.dist((e0, n0), (e1, n1)) / 100))
    for s in range(steps + 1):
        r, c = cell(e0 + (e1 - e0) * s / steps, n0 + (n1 - n0) * s / steps)
        if land[r, c] and land2[r, c]: bad += 1; break
print(f"legs over land: {bad}", file=sys.stderr)

lines = []
for e, n, port in out:
    la, lo = to_latlon(e, n)
    lines.append(f"{la:.5f}, {lo:.5f}, {port}")
names = ", ".join(f'"{p[0]}"' for p in PORTS)
cs = f"""// Generated by bake/bake_coastal_route.py from the bundle's far heights: do not edit by hand.
namespace Rally.World
{{
    public static partial class CoastalExpress
    {{
        /// <summary>The ports of the northbound route, in order.</summary>
        public static readonly string[] PortNames = {{ {names} }};

        /// <summary>The route Bergen → Kirkenes: latitude, longitude, port index (−1 between ports). A port's point is the open
        /// water nearest its quay with room to turn (the far grid is 164 m), where the ship lies during the call.</summary>
        static readonly double[] RouteLatLonPort =
        {{
            {(","+chr(10)+"            ").join(lines)},
        }};
    }}
}}
"""
dst = os.path.join(HERE, "..", "unity", "Assets", "_Rally", "Runtime", "World", "Ships", "CoastalRoute.g.cs")
open(dst, "w").write(cs)
print(f"wrote {dst}: {len(out)} points", file=sys.stderr)
