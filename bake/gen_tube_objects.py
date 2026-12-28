"""What stands on the walls of the road tunnels -> unity/Assets/_Rally/Runtime/Geo/Signs/TubeObjectTable.g.cs

python3 bake/gen_tube_objects.py DATA [RAW]    (the map bundle's folder; RAW: ~/rally-bake/raw, from bake/download_nvdb.py --types 500,801,209,67; ~2 min, nothing is fetched)
NVDB 500 Nødstasjon (in a cabinet or a kiosk), 801 Nødutgang and 209 Hydrant, those within a tube's walls (NVDB 67): what the register ties to a tube, up to 25 m from its line and not past its end,
whatever height it has; the others within 12 m of a line, at its height. Many twin tubes have one line in the middle for both: there the side an object lies on is its tube, and one on the middle line
goes to the side of its tube's other objects, or is left out. One that has its registered sign (96: 600, 605, 606, U604; 570.1) within 30 m in the
same tube is that sign's: only its form is kept, where it is a kiosk. The others get a sign from the game (stations and exits) or none (hydrants: there is no road sign for them).
"""
import sys, glob, json, math, collections, os, gzip, re, base64
from multiprocessing import Pool
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import gtnd
HERE = os.path.dirname(os.path.abspath(__file__)); D = sys.argv[1].rstrip('/') + '/'; RAW = sys.argv[2] if len(sys.argv) > 2 else os.path.expanduser('~/rally-bake/raw')
G = {os.path.basename(p)[:-5]: json.load(open(p)) for p in glob.glob(D + 'dict/*.json')}
G.update({k + '.json': v for k, v in list(G.items())})
OUT = os.path.join(HERE, '..', 'unity/Assets/_Rally/Runtime/Geo/Signs/TubeObjectTable.g.cs')
STATION, KIOSK, EXIT, HYDRANT, KIOSK_AT_SIGN = range(5)
SIGN, SAME, WALL, TIED = 30, 8, 12, 25   # a sign and its object; two objects that are one; from the tube's middle at most, and if the register ties it to the tube (m)
TILE = 2048


def cell(f):
    plates = {}
    for name, raw in gtnd.read_cell(open(f, 'rb').read()).items():
        if name != 'nvdb96':
            continue
        for x in gtnd.decode_layer(raw, G)[1]:
            for _, p in x.parts:
                code = str(x.attrs.get('5530', '')).split(' ')[0]
                if p and (code[:3] in ('600', '605', '606') or code.startswith(('U604', '570.1'))):
                    plates[x.id] = (code.startswith('570'), p[0])
    return plates


def objects(t):
    for f in sorted(glob.glob(f'{RAW}/nvdb/{t}/*.json.gz')):
        for o in json.load(gzip.open(f))['objekter']:
            wkt = (o.get('geometri') or {}).get('wkt')
            if not wkt: continue
            p = [float(v) for v in re.search(r'\(([^)]*)\)', wkt)[1].split()]
            side = {'V': 1, 'H': 2}.get((o.get('lokasjon', {}).get('stedfestinger') or [{}])[0].get('sideposisjon', '')[:1], 0)
            yield o['id'], p, side, {e['id']: e.get('verdi') for e in o.get('egenskaper', [])}, [v for r in (o.get('relasjoner') or {}).get('foreldre', []) if r['type']['id'] == 67 for v in r['vegobjekter']]


if __name__ == '__main__':
    plates = {}
    with Pool(3) as pool:
        for a in pool.imap_unordered(cell, glob.glob(D + 'nvdb/*.gtnd'), 16): plates.update(a)
    # The tubes' lines as the register has them: the bundle's are thinned in plan, and their heights then up to 60 m wrong between the points left (Sløverfjordtunnelen).
    tubes = {(o['id'], k): [[float(v) for v in q.split()] for q in g.split(',')] for f in sorted(glob.glob(f'{RAW}/nvdb/67/*.json.gz')) for o in json.load(gzip.open(f))['objekter']
             for k, g in enumerate(re.findall(r'\(([^()]+)\)', (o.get('geometri') or {}).get('wkt') or ''))}
    grid = collections.defaultdict(list)
    for (i, _), l in sorted(tubes.items()):
        for s, t in zip(l, l[1:]):
            n = int(math.dist(s[:2], t[:2]) // 20) + 1
            for c in {(int((s[0] + (t[0] - s[0]) * k / n) // 50), int((s[1] + (t[1] - s[1]) * k / n) // 50)) for k in range(n + 1)}: grid[c].append((i, s, t))

    def tube(p, reach=WALL):
        """The tube a point is in: (id, how far off its middle, the road's height there)."""
        best = None
        for x in (-1, 0, 1):
            for y in (-1, 0, 1):
                for i, s, t in grid.get((int(p[0] // 50) + x, int(p[1] // 50) + y), ()):
                    u = (t[0] - s[0], t[1] - s[1]); q = u[0] ** 2 + u[1] ** 2
                    f = max(0, min(1, ((p[0] - s[0]) * u[0] + (p[1] - s[1]) * u[1]) / q)) if q else 0
                    z = s[2] + (t[2] - s[2]) * f if len(s) > 2 and len(t) > 2 and min(s[2], t[2]) > -9000 else None
                    if len(p) > 2 and p[2] > -9000 and z is not None and not -6 < p[2] - z < 9: continue   # the road over the tunnel
                    d = math.hypot(p[0] - s[0] - u[0] * f, p[1] - s[1] - u[1] * f)
                    if best is None or d < best[1]: best = (i, d, z)
        return best if best and best[1] <= reach else None

    parts = collections.defaultdict(list)
    for (i, _), l in tubes.items(): parts[i].append(l)

    def foot(p, i):
        """The nearest point of a tube's line: (how far, the road's height, to the left (+) of its direction by, the direction, whether it is past the end, the point); the direction is the same for lines on each other."""
        best = None
        for l in parts.get(i, ()):
            for k, (s, t) in enumerate(zip(l, l[1:])):
                u = (t[0] - s[0], t[1] - s[1]); q = math.hypot(*u)
                if q < 0.01: continue
                f = ((p[0] - s[0]) * u[0] + (p[1] - s[1]) * u[1]) / q / q; past = (f < 0 and k == 0) or (f > 1 and k == len(l) - 2); f = max(0, min(1, f))
                x = (s[0] + u[0] * f, s[1] + u[1] * f); d = math.dist(p[:2], x)
                if best is None or d < best[0]:
                    z = s[2] + (t[2] - s[2]) * f if len(s) > 2 and len(t) > 2 and min(s[2], t[2]) > -9000 else None
                    n = (u[0] / q, u[1] / q) if (u[0], u[1]) > (0, 0) else (-u[0] / q, -u[1] / q)
                    best = (d, z, n[0] * (p[1] - x[1]) - n[1] * (p[0] - x[0]), n, past, x)
        return best

    def twin(i, x, n):
        """Another tube's line lies on this one's at x."""
        for a in (-1, 0, 1):
            for b in (-1, 0, 1):
                for j, s, t in grid.get((int(x[0] // 50) + a, int(x[1] // 50) + b), ()):
                    if j == i: continue
                    u = (t[0] - s[0], t[1] - s[1]); q = math.hypot(*u)
                    if q < 0.01 or abs(u[0] * n[0] + u[1] * n[1]) < 0.97 * q: continue
                    f = max(0, min(1, ((x[0] - s[0]) * u[0] + (x[1] - s[1]) * u[1]) / q / q))
                    if math.dist(x, (s[0] + u[0] * f, s[1] + u[1] * f)) < 3: return True
        return False

    close = collections.defaultdict(list)
    for exit_, p in plates.values():
        at = tube(p, TIED)
        if at: close[exit_, int(p[0] // SIGN), int(p[1] // SIGN)].append((p, at[2], at[0]))

    def theirs(sign, z, own, p, at, f, two):
        """A sign is an object's: near it, at its road's height, in its tube; of two tubes on one line, on its side."""
        d = math.dist(sign[:2], p[:2])
        if d > SIGN or z is not None and at[2] is not None and abs(z - at[2]) > 4: return False
        if not two: return own == at[0] or d <= SAME + 2   # (or the tube beside: which one a line's point is in is a matter of metres)
        g = foot(sign, at[0]); return g is not None and (abs(g[2]) < 2 or (g[2] > 0) == (f[2] > 0))
    said = collections.Counter(); kept = []; near = collections.defaultdict(list)
    everything = {t: sorted(objects(t), key=lambda o: o[0]) for t in (500, 801, 209)}
    # Where a tube's own objects lie beside its line, for those on the line itself.
    sides = collections.defaultdict(list)
    for t, all_ in everything.items():
        for _, p, _, _, tied in all_:
            for i in tied:
                f = foot(p, i)
                if f and 2 <= f[0] <= TIED and not f[4]: sides[t, i].append(f[2])
    for t, name in ((500, 'stations'), (801, 'exits'), (209, 'hydrants')):
        for i, p, side, e, tied in everything[t]:
            said[name] += 1
            if t == 209 and (str(e.get(3736, '')).startswith('Utend') or e.get(3736) is None and not tied): said[name + ' outdoors or not said'] += 1; continue
            if t == 500 and e.get(12095) == 'Nei': said[name + ' outside the tunnel, by the register'] += 1; continue
            of = sorted((f, k) for k in tied if (f := foot(p, k)) and f[0] <= TIED and not f[4]); at = (of[0][1], of[0][0][0], of[0][0][1]) if of else tube(p)
            if at is None: said[name + " not in a tube"] += 1; continue
            f = of[0][0] if of else foot(p, at[0])
            two = twin(at[0], f[5], f[3])
            if two and abs(f[2]) < 2:
                all_ = sides[t, at[0]] if of else []; left = sum(v > 0 for v in all_)
                if len(all_) < 3 or max(left, len(all_) - left) < 0.8 * len(all_): said[name + ' between two tubes, whose is not said' + (', a sign beside it' if any(theirs(o, z, own, p, at, f, False) for v in close.values() for o, z, own in v if math.dist(o[:2], p[:2]) <= SAME + 2) else '')] += 1; continue
                to = sorted(v for v in all_ if (v > 0) == (2 * left > len(all_))); by = to[len(to) // 2] - f[2]
                p = [p[0] - f[3][1] * by, p[1] + f[3][0] * by] + p[2:]; f = foot(p, at[0]); said[name + ' on the line of two tubes, by their tube to its side'] += 1
            if f[0] > WALL: said[name + ' 12 to 25 m from the line, in by their tube'] += 1
            if any(math.dist(o, p[:2]) < SAME for o in near[t, at[0]]): said[name + ' twice'] += 1; continue
            near[t, at[0]].append(p[:2]); kiosk = 'kiosk' in str(e.get(4001, '')).lower()
            kind = HYDRANT if t == 209 else EXIT if t == 801 else KIOSK if kiosk else STATION
            if t != 209 and any(theirs(o, z, own, p, at, f, two) for x in (-1, 0, 1) for y in (-1, 0, 1) for o, z, own in close.get((t == 801, int(p[0] // SIGN) + x, int(p[1] // SIGN) + y), ())):
                said[name + ' with their sign'] += 1
                if not kiosk: continue
                kind = KIOSK_AT_SIGN
            else: said[name + ' kept: ' + ('no sign for them' if t == 209 else 'sign made')] += 1
            z = at[2] if at[2] is not None else p[2] if len(p) > 2 and p[2] > -9000 else None
            if z is None: said['no height'] += 1; continue
            kept.append((p[0], p[1], z, kind, side))
    tiles = collections.defaultdict(list)
    for e, n, z, kind, side in sorted(kept):
        i, j = int(e // TILE), int(n // TILE); v = int((e - i * TILE) * 2) | int((n - j * TILE) * 2) << 12 | max(0, min(2047, round(z) + 400)) << 24 | kind << 35 | side << 38
        tiles[i, j].append(base64.b64encode(v.to_bytes(6, 'big'))[1:].decode())
    text = ';'.join(f'{i},{j}:' + ''.join(l) for (i, j), l in sorted(tiles.items()))
    open(OUT, 'w').write('''// Generated by bake/gen_tube_objects.py from NVDB 500, 801, 209, 96 and 67 (NLOD, Statens vegvesen); do not edit.
namespace Rally.Geo
{
    public static partial class TubeObjects
    {
        /// <summary>%d objects in %d tiles: "I,J:" and seven base64 digits for each (<see cref="At"/>).</summary>
        const string Table =
%s;
    }
}
''' % (len(kept), len(tiles), ' +\n'.join('            "' + text[k:k + 180] + '"' for k in range(0, len(text), 180))))
    for k, v in said.items(): print(f'{v:6} {k}')
    print(collections.Counter(k[3] for k in kept), len(text), 'characters,', os.path.getsize(OUT), 'bytes')
