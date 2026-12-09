"""Prototype meshes for plan_20261209_houses_trees: Norwegian buildings and trees, no Unity.

Writes OBJ (with per-vertex colours, `v x y z r g b`) and PNG previews (a tiny numpy z-buffer rasterizer) next to this file,
and prints a triangle budget table. Units: metres, y up. Every piece is tagged MESH (what Buildings.cs / TreeBuilder.cs
would put in the mesh) or SHADER (detail the Rally/House shader draws; modelled here only so the preview reads).

    python3 -I gen.py            # all models, previews, table
"""
import math, os, sys
import numpy as np
from PIL import Image

OUT = os.path.dirname(os.path.abspath(__file__))
rng = np.random.default_rng(7)


def hexc(h):
    return np.array([(h >> 16) & 255, (h >> 8) & 255, h & 255], float) / 255


class Mesh:
    def __init__(self, name):
        self.name, self.v, self.c, self.t, self.tag = name, [], [], [], []

    def tri(self, a, b, c, col, tag="MESH"):
        i = len(self.v)
        self.v += [np.array(a, float), np.array(b, float), np.array(c, float)]
        self.c += [col] * 3
        self.t.append((i, i + 1, i + 2)); self.tag.append(tag)

    def quad(self, a, b, c, d, col, tag="MESH"):
        self.tri(a, b, c, col, tag); self.tri(a, c, d, col, tag)

    def count(self, tag=None):
        return sum(1 for g in self.tag if tag is None or g == tag)

    def obj(self, path):
        with open(path, "w") as f:
            f.write(f"# {self.name}: {self.count('MESH')} mesh tris, {self.count('SHADER')} shader-detail tris (preview only)\n")
            for p, c in zip(self.v, self.c):
                f.write(f"v {p[0]:.3f} {p[1]:.3f} {p[2]:.3f} {c[0]:.3f} {c[1]:.3f} {c[2]:.3f}\n")
            for a, b, c in self.t:
                f.write(f"f {a + 1} {b + 1} {c + 1}\n")


# ---------------------------------------------------------------- building parts
def box(m, x0, x1, y0, y1, z0, z1, col, tag="MESH", bottom=False):
    P = lambda x, y, z: (x, y, z)
    m.quad(P(x0, y0, z1), P(x1, y0, z1), P(x1, y1, z1), P(x0, y1, z1), col, tag)   # +z
    m.quad(P(x1, y0, z0), P(x0, y0, z0), P(x0, y1, z0), P(x1, y1, z0), col, tag)   # -z
    m.quad(P(x1, y0, z1), P(x1, y0, z0), P(x1, y1, z0), P(x1, y1, z1), col, tag)   # +x
    m.quad(P(x0, y0, z0), P(x0, y0, z1), P(x0, y1, z1), P(x0, y1, z0), col, tag)   # -x
    m.quad(P(x0, y1, z1), P(x1, y1, z1), P(x1, y1, z0), P(x0, y1, z0), col, tag)   # top
    if bottom:
        m.quad(P(x0, y0, z0), P(x1, y0, z0), P(x1, y0, z1), P(x0, y0, z1), col, tag)


def gable_house(m, L, D, eaves, pitch, wall, roof, trim, plinth=0.5, over_e=0.45, over_g=0.30, thick=0.18,
                win_rows=(), bays=0, win=(1.0, 1.3), door=None, chimney=None):
    """Box L (x) × D (z) with a gable along x. Walls 8 tris + gables 2 + roof slab with overhangs (top 4, under 4, edges 8)."""
    hx, hz = L / 2, D / 2
    rise = hz * math.tan(math.radians(pitch))
    pl = hexc(0x8a8a86)
    # walls: in Unity one quad per face (plinth drawn by the shader); split here at the plinth for the preview
    box(m, -hx, hx, -0.6, plinth, -hz, hz, pl, "SHADER")
    for (a, b, n) in [((-hx, hz), (hx, hz), 1), ((hx, -hz), (-hx, -hz), 1)]:
        m.quad((a[0], plinth, a[1]), (b[0], plinth, b[1]), (b[0], eaves, b[1]), (a[0], eaves, a[1]), wall)
    m.quad((hx, plinth, hz), (hx, plinth, -hz), (hx, eaves, -hz), (hx, eaves, hz), wall)
    m.quad((-hx, plinth, -hz), (-hx, plinth, hz), (-hx, eaves, hz), (-hx, eaves, -hz), wall)
    m.tri((hx, eaves, hz), (hx, eaves, -hz), (hx, eaves + rise, 0), wall)
    m.tri((-hx, eaves, -hz), (-hx, eaves, hz), (-hx, eaves + rise, 0), wall)
    # roof slab: eaves overhang over_e (horizontal), gable overhang over_g, thickness `thick`
    t = math.tan(math.radians(pitch))
    ze, ye = hz + over_e, eaves - over_e * t
    xg = hx + over_g
    for s in (1, -1):
        a, b = (-xg, ye, s * ze), (xg, ye, s * ze)
        c, d = (xg, eaves + rise, 0), (-xg, eaves + rise, 0)
        m.quad(a, b, c, d, roof) if s == 1 else m.quad(b, a, d, c, roof)
        a2, b2 = (a[0], a[1] - thick, a[2]), (b[0], b[1] - thick, b[2])
        c2, d2 = (c[0], c[1] - thick, c[2]), (d[0], d[1] - thick, d[2])
        m.quad(b2, a2, d2, c2, trim)                       # soffit
        m.quad(a2, b2, b, a, trim)                         # fascia (eaves board)
        m.quad((xg, ye - thick, s * ze), (xg, eaves + rise - thick, 0), (xg, eaves + rise, 0), (xg, ye, s * ze), trim)   # vindski
        m.quad((-xg, eaves + rise - thick, 0), (-xg, ye - thick, s * ze), (-xg, ye, s * ze), (-xg, eaves + rise, 0), trim)
    # corner boards (SHADER in Unity)
    for x in (-hx, hx):
        for z in (-hz, hz):
            box(m, x - 0.08, x + 0.08, plinth, eaves, z - 0.08, z + 0.08, trim, "SHADER")
    # windows (SHADER in Unity): dark glass with a white surround on both long sides
    glass = hexc(0x1d2329)
    if bays:
        step = L / bays
        for row_y in win_rows:
            for k in range(bays):
                x = -hx + step * (k + 0.5)
                if door is not None and k == door and row_y < 2:
                    continue
                for s in (1, -1):
                    z = s * (hz + 0.02)
                    w, h = win
                    m.quad((x - w / 2 - .1, row_y - .1, z), (x + w / 2 + .1, row_y - .1, z), (x + w / 2 + .1, row_y + h + .1, z), (x - w / 2 - .1, row_y + h + .1, z), trim, "SHADER") if s == 1 else None
                    zz = z + s * 0.01
                    q = [(x - w / 2, row_y, zz), (x + w / 2, row_y, zz), (x + w / 2, row_y + h, zz), (x - w / 2, row_y + h, zz)]
                    m.quad(*q, glass, "SHADER") if s == 1 else m.quad(q[1], q[0], q[3], q[2], glass, "SHADER")
        if door is not None:
            x = -hx + step * (door + 0.5)
            z = hz + 0.03
            m.quad((x - .55, plinth, z), (x + .55, plinth, z), (x + .55, plinth + 2.1, z), (x - .55, plinth + 2.1, z), hexc(0x3b2a20), "SHADER")
    if chimney is not None:
        cx = chimney
        top = eaves + rise + 0.9
        box(m, cx - 0.35, cx + 0.35, eaves + rise - 1.2, top, -0.6, 0.1, hexc(0x5a5552))
    return rise


def trønderlån():
    m = Mesh("tronderlan")
    L, D = 18.0, 6.6                       # long and one room deep
    eaves = 0.6 + 2 * 2.6                  # plinth + two full storeys
    gable_house(m, L, D, eaves, 32, hexc(0xf2f2ee), hexc(0x47484c), hexc(0xf6f6f2), plinth=0.6,
                win_rows=(1.5, 4.1), bays=8, win=(0.85, 1.25), door=3, chimney=1.8)
    # entrance porch (gang/vindfang) with its own small gable: MESH
    px, pz = -hx_of(L) + L / 8 * 3.5, 3.3
    box(m, px - 1.3, px + 1.3, 0.6, 3.0, pz, pz + 1.8, hexc(0xf2f2ee))
    m.quad((px - 1.5, 3.0, pz + 2.0), (px + 1.5, 3.0, pz + 2.0), (px + 1.5, 3.9, pz + 0.5), (px - 1.5, 3.9, pz + 0.5), hexc(0x47484c))
    return m


def hx_of(L):
    return L / 2


def barn():
    """Låve: red, white trim, high stone/concrete grunnmur (fjøs below), gable 38°, låvebru (earth ramp + bridge) to the hay loft."""
    m = Mesh("barn")
    L, D = 30.0, 13.0
    red, white = hexc(0x9a443c), hexc(0xf2f2f0)
    rise = gable_house(m, L, D, 7.2, 38, red, hexc(0x8e9d9e), white, plinth=2.6, over_e=0.5, over_g=0.4)
    # fjøs windows in the grunnmur and the big loft doors (SHADER in Unity)
    for k in range(7):
        x = -L / 2 + 2.5 + k * 4
        m.quad((x - .6, 1.0, D / 2 + .02), (x + .6, 1.0, D / 2 + .02), (x + .6, 1.9, D / 2 + .02), (x - .6, 1.9, D / 2 + .02), hexc(0x1d2329), "SHADER")
    # låvebru on the back long side (-z): earth ramp up to the loft floor at 2.6 m, then a timber bridge; doors white-framed
    g = hexc(0x6f7a46)
    z0, z1 = -D / 2, -D / 2 - 9.0
    w0, w1 = -3.5, 3.5
    m.quad((w0, 2.6, z0 - 1.5), (w1, 2.6, z0 - 1.5), (w1, 0.0, z1), (w0, 0.0, z1), g)          # ramp top (the earth)
    m.tri((w1, 2.6, z0 - 1.5), (w1, 0.0, z0 - 1.5), (w1, 0.0, z1), g)                             # side walls of the ramp
    m.tri((w0, 0.0, z0 - 1.5), (w0, 2.6, z0 - 1.5), (w0, 0.0, z1), g)
    box(m, w0, w1, 2.45, 2.6, z0 - 1.5, z0, hexc(0x6b5a48))                                       # bridge deck
    m.quad((2.2, 2.6, z0 - .02), (-2.2, 2.6, z0 - .02), (-2.2, 6.4, z0 - .02), (2.2, 6.4, z0 - .02), hexc(0x7d3530), "SHADER")   # loft door
    # gable-end ventilation louvre and a ridge cap: SHADER / omitted
    return m


def stabbur():
    """Stabbur: two storeys of logs on posts (stabber, ~0.7 m) with stone slabs, the upper storey jutting out (oversprang/
    svalgang) all round, steep roof (40°), dark tarred / brown-red; a free stair (MESH) to the door."""
    m = Mesh("stabbur")
    wood, roof, trim = hexc(0x5e3b2c), hexc(0x4a4b50), hexc(0x3c2a20)
    post = 0.75
    for x in (-1.9, 0, 1.9):
        for z in (-1.6, 1.6):
            box(m, x - .15, x + .15, 0, post, z - .15, z + .15, hexc(0x8a8a86))           # stone foot
    box(m, -2.2, 2.2, post, post + 2.1, -1.9, 1.9, wood, bottom=True)                    # ground storey (meat)
    y1 = post + 2.1
    box(m, -2.7, 2.7, y1, y1 + 2.0, -2.4, 2.4, wood, bottom=True)                        # upper storey jutting 0.5 m (grain)
    # roof 40°, long overhang
    hz, hx = 2.4, 2.7
    rise = hz * math.tan(math.radians(40))
    ye = y1 + 2.0
    m.tri((hx, ye, hz), (hx, ye, -hz), (hx, ye + rise, 0), wood)
    m.tri((-hx, ye, -hz), (-hx, ye, hz), (-hx, ye + rise, 0), wood)
    oe, og = 0.55, 0.45
    t = math.tan(math.radians(40))
    for s in (1, -1):
        a, b = (-hx - og, ye - oe * t, s * (hz + oe)), (hx + og, ye - oe * t, s * (hz + oe))
        c, d = (hx + og, ye + rise, 0), (-hx - og, ye + rise, 0)
        m.quad(a, b, c, d, roof) if s == 1 else m.quad(b, a, d, c, roof)
        m.quad((b[0], b[1] - .15, b[2]), (a[0], a[1] - .15, a[2]), (d[0], d[1] - .15, d[2]), (c[0], c[1] - .15, c[2]), trim)
    # detached stair: 4 steps
    for k in range(4):
        box(m, -0.5, 0.5, 0, 0.2 * (k + 1), 1.9 + 0.3 * (3 - k), 1.9 + 0.3 * (4 - k), hexc(0x6b5a48))
    m.quad((-.5, post + .1, 1.92), (.5, post + .1, 1.92), (.5, post + 1.9, 1.92), (-.5, post + 1.9, 1.92), hexc(0x2a1d16), "SHADER")
    return m


def naust():
    """Naust/sjøhus: gable end to the water, 5 × 9 m, low walls, 40° roof, tarred/red boards, big gable door."""
    m = Mesh("naust")
    m2 = gable_house(m, 9.0, 5.0, 2.4, 40, hexc(0x7d3530), hexc(0x6f6e66), hexc(0x7d3530), plinth=0.4, over_e=0.25, over_g=0.15)
    m.quad((4.52, 0.4, -1.4), (4.52, 0.4, 1.4), (4.52, 3.6, 1.4), (4.52, 3.6, -1.4), hexc(0x2a1d16), "SHADER")
    return m


def gjenreisning():
    """Gjenreisningshus (Finnmark 1945–60): 1½ storeys on a high grunnmur (~1 m, cellar), compact 8 × 7.5 m, steep 45° gable."""
    m = Mesh("gjenreisning")
    gable_house(m, 8.4, 7.4, 1.1 + 2.6 + 0.8, 45, hexc(0x9fab84), hexc(0x4a4b50), hexc(0xf2f2f0), plinth=1.1, over_e=0.35, over_g=0.25,
                win_rows=(1.9,), bays=3, win=(1.0, 1.25), door=1, chimney=0.0)
    return m


# ---------------------------------------------------------------- trees
def cyl(m, p0, p1, r0, r1, seg, col, tag="MESH"):
    p0, p1 = np.array(p0, float), np.array(p1, float)
    ax = p1 - p0; ax /= np.linalg.norm(ax)
    u = np.cross(ax, [0, 0, 1.0]) if abs(ax[2]) < .9 else np.cross(ax, [1.0, 0, 0]); u /= np.linalg.norm(u)
    v = np.cross(ax, u)
    for k in range(seg):
        a0, a1 = 2 * math.pi * k / seg, 2 * math.pi * (k + 1) / seg
        d0, d1 = u * math.cos(a0) + v * math.sin(a0), u * math.cos(a1) + v * math.sin(a1)
        m.quad(p0 + d0 * r0, p0 + d1 * r0, p1 + d1 * r1, p1 + d0 * r1, col, tag)


def blob(m, c, r, col, squash=1.0, droop=0.0, seg=6, rings=3):
    """Low-poly ellipsoid (crown cluster). droop pulls the lower half down (birch spray)."""
    c = np.array(c, float)
    pts = []
    for i in range(rings + 1):
        th = math.pi * i / rings
        row = []
        for k in range(seg):
            ph = 2 * math.pi * (k + 0.5 * (i % 2)) / seg
            x, y, z = math.sin(th) * math.cos(ph), math.cos(th), math.sin(th) * math.sin(ph)
            jitter = 1 + 0.12 * rng.standard_normal()
            yy = y * squash - (droop * (1 - y) * 0.5)
            row.append(c + np.array([x * r * jitter, yy * r, z * r * jitter]))
        pts.append(row)
    for i in range(rings):
        for k in range(seg):
            a, b = pts[i][k], pts[i][(k + 1) % seg]
            c2, d = pts[i + 1][(k + 1) % seg], pts[i + 1][k]
            shade = col * (0.85 + 0.3 * (1 - i / rings))
            if i == 0:
                m.tri(a, c2, d, shade)
            elif i == rings - 1:
                m.tri(a, b, d, shade)
            else:
                m.tri(a, c2, b, shade); m.tri(a, d, c2, shade)


def spruce(H=22.0):
    """Norway spruce, boreal narrow form: crown width ≈ 0.28 H, live crown to ~1.5 m in an open edge, tiers of drooping skirts."""
    m = Mesh("spruce")
    cyl(m, (0, 0, 0), (0, H, 0), 0.32, 0.03, 5, hexc(0x5b4636))
    tiers, seg = 11, 7
    base, W = 1.4, 0.28 * H / 2
    green = hexc(0x2f4a2c)
    for i in range(tiers):
        f = i / tiers
        y_top = base + (H - base) * (f + 1.15 / tiers)
        y_top = min(y_top, H)
        y_bot = base + (H - base) * f
        r = W * (1 - f) ** 0.9 + 0.25
        droop = 0.35 * r
        ring = []
        for k in range(seg):
            a = 2 * math.pi * (k + 0.5 * (i % 2)) / seg + rng.uniform(-.15, .15)
            rr = r * rng.uniform(0.82, 1.08)
            ring.append(np.array([rr * math.cos(a), y_bot - droop * 0.4, rr * math.sin(a)]))
        apex = np.array([0, y_top, 0])
        col = green * (0.8 + 0.35 * f)
        for k in range(seg):
            m.tri(apex, ring[(k + 1) % seg], ring[k], col)            # the skirt seen from above/side
            m.tri(ring[k], ring[(k + 1) % seg], np.array([0, y_bot + 0.3 * (y_top - y_bot), 0]), col * 0.6)   # underside
    return m


def pine(H=19.0):
    """Scots pine: bare, slightly bent stem to ~0.62 H, orange upper bark, a high flat umbrella of needle clusters."""
    m = Mesh("pine")
    pts = [np.array([0, 0, 0]), np.array([0.25, 0.35 * H, 0.1]), np.array([0.1, 0.62 * H, 0.35]), np.array([0.3, 0.9 * H, 0.2])]
    cols = [hexc(0x5d5149), hexc(0x8a5a3c), hexc(0xb86d3e)]
    radii = [0.30, 0.22, 0.15, 0.06]
    for i in range(3):
        cyl(m, pts[i], pts[i + 1], radii[i], radii[i + 1], 5, cols[i])
    green = hexc(0x3c5232)
    top = pts[3]
    clusters = [(0, 0.97, 0, 2.6), (2.2, 0.90, 0.8, 2.2), (-2.0, 0.89, -0.5, 2.1), (0.5, 0.86, -2.4, 2.0),
                (-0.8, 0.85, 2.3, 2.0), (2.9, 0.80, -1.5, 1.7), (-2.7, 0.79, 1.3, 1.6), (1.2, 0.76, 2.6, 1.4)]
    for x, fy, z, r in clusters:
        c = np.array([x + 0.2, fy * H, z + 0.2])
        cyl(m, top * (0.75 if fy < 0.85 else 1) + np.array([0, -1, 0]), c, 0.08, 0.04, 3, cols[2])   # limb
        blob(m, c, r, green, squash=0.40, seg=7, rings=3)
    return m


def birch(H=15.0):
    """Downy/silver birch: white stem, dark fissured base, often two leaders, oval crown with drooping spray clusters."""
    m = Mesh("birch")
    cyl(m, (0, 0, 0), (0, 1.2, 0), 0.22, 0.18, 6, hexc(0x2b2826))
    cyl(m, (0, 1.2, 0), (0.3, 0.55 * H, 0.1), 0.18, 0.11, 6, hexc(0xe8e6df))
    cyl(m, (0.3, 0.55 * H, 0.1), (0.6, 0.95 * H, 0.0), 0.11, 0.03, 5, hexc(0xe0ddd5))
    cyl(m, (0.3, 0.55 * H, 0.1), (-0.8, 0.85 * H, 0.5), 0.08, 0.03, 4, hexc(0xe0ddd5))
    green = hexc(0x5d8a3a)
    for k in range(13):
        a = rng.uniform(0, 2 * math.pi)
        fy = rng.uniform(0.45, 0.95)
        rad = (0.22 * H) * math.sin(math.pi * (fy - 0.35) / 0.65) * rng.uniform(0.6, 1.0)
        c = np.array([0.3 + rad * math.cos(a), fy * H, rad * math.sin(a)])
        blob(m, c, rng.uniform(1.2, 1.8), green * rng.uniform(0.85, 1.1), squash=0.8, droop=1.0, seg=5, rings=3)
    return m


def aspen(H=17.0):
    """Aspen (osp): grey-green smooth stem, narrow, high, rounded crown; clonal groups along field edges."""
    m = Mesh("aspen")
    cyl(m, (0, 0, 0), (0, 0.9 * H, 0), 0.22, 0.04, 6, hexc(0x9aa08a))
    for k in range(9):
        a = rng.uniform(0, 2 * math.pi); fy = rng.uniform(0.55, 0.95)
        rad = 0.12 * H * math.sin(math.pi * (fy - 0.45) / 0.55)
        blob(m, (rad * math.cos(a), fy * H, rad * math.sin(a)), rng.uniform(1.5, 2.1), hexc(0x6d8f3e), squash=0.9, seg=5, rings=3)
    return m


# ---------------------------------------------------------------- rasterizer
def render(m, path, yaw=35, pitch=18, size=(480, 360), dist=1.0):
    V = np.array(m.v); C = np.array(m.c); T = np.array(m.t)
    ctr = (V.max(0) + V.min(0)) / 2
    V = V - ctr
    cy, sy = math.cos(math.radians(yaw)), math.sin(math.radians(yaw))
    cp, sp = math.cos(math.radians(pitch)), math.sin(math.radians(pitch))
    R = np.array([[cy, 0, -sy], [0, 1, 0], [sy, 0, cy]]) @ np.eye(3)
    V = V @ R.T
    V = V @ np.array([[1, 0, 0], [0, cp, sp], [0, -sp, cp]]).T
    W, Hh = size
    ext = np.abs(V[:, :2]).max() * 1.12 * dist
    sc = min(W, Hh) / 2 / ext
    X = V[:, 0] * sc + W / 2; Y = Hh / 2 - V[:, 1] * sc; Z = V[:, 2]
    img = np.zeros((Hh, W, 3)); img[:] = np.linspace([0.78, 0.86, 0.94], [0.93, 0.95, 0.97], Hh)[:, None, :]
    zb = np.full((Hh, W), np.inf)
    light = np.array([-0.4, 0.8, -0.45]); light /= np.linalg.norm(light)
    Vw = np.array(m.v)
    for (a, b, c), col in zip(T, C[T[:, 0]]):
        n = np.cross(Vw[b] - Vw[a], Vw[c] - Vw[a]); nn = np.linalg.norm(n)
        if nn < 1e-9: continue
        n /= nn
        shade = 0.45 + 0.55 * abs(n @ light)
        xs, ys = X[[a, b, c]], Y[[a, b, c]]
        x0, x1 = int(max(0, xs.min())), int(min(W - 1, xs.max() + 1))
        y0, y1 = int(max(0, ys.min())), int(min(Hh - 1, ys.max() + 1))
        if x1 < x0 or y1 < y0: continue
        gx, gy = np.meshgrid(np.arange(x0, x1 + 1) + .5, np.arange(y0, y1 + 1) + .5)
        d = (ys[1] - ys[2]) * (xs[0] - xs[2]) + (xs[2] - xs[1]) * (ys[0] - ys[2])
        if abs(d) < 1e-9: continue
        l0 = ((ys[1] - ys[2]) * (gx - xs[2]) + (xs[2] - xs[1]) * (gy - ys[2])) / d
        l1 = ((ys[2] - ys[0]) * (gx - xs[2]) + (xs[0] - xs[2]) * (gy - ys[2])) / d
        l2 = 1 - l0 - l1
        inside = (l0 >= 0) & (l1 >= 0) & (l2 >= 0)
        z = l0 * Z[a] + l1 * Z[b] + l2 * Z[c]
        sub = zb[y0:y1 + 1, x0:x1 + 1]
        upd = inside & (z < sub)
        sub[upd] = z[upd]
        img[y0:y1 + 1, x0:x1 + 1][upd] = np.clip(col * shade, 0, 1)
    Image.fromarray((img * 255).astype(np.uint8)).save(path)


def main():
    models = [trønderlån(), barn(), stabbur(), naust(), gjenreisning(), spruce(), pine(), birch(), aspen()]
    rows = []
    for m in models:
        m.obj(os.path.join(OUT, m.name + ".obj"))
        render(m, os.path.join(OUT, m.name + ".png"), yaw=215 if m.name in ("tronderlan", "gjenreisning") else 35,
               pitch=8 if m.name in ("spruce", "pine", "birch", "aspen") else 18)
        V = np.array(m.v)
        size = V.max(0) - V.min(0)
        rows.append((m.name, m.count("MESH"), m.count("SHADER"), size))
    # contact sheet
    ims = [Image.open(os.path.join(OUT, m.name + ".png")) for m in models]
    sheet = Image.new("RGB", (480 * 3, 360 * 3), "white")
    for i, im in enumerate(ims):
        sheet.paste(im, ((i % 3) * 480, (i // 3) * 360))
    sheet.save(os.path.join(OUT, "sheet.png"))
    print(f"{'model':14s} {'mesh tris':>9s} {'shader-detail tris':>18s}  size x × y × z (m)")
    for n, a, b, s in rows:
        print(f"{n:14s} {a:9d} {b:18d}  {s[0]:.1f} × {s[1]:.1f} × {s[2]:.1f}")


if __name__ == "__main__":
    main()
