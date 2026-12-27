"""What stands on the walls of the road tunnels -> unity/Assets/_Rally/Runtime/Geo/Signs/TubeObjectTable.g.cs

python3 bake/gen_tube_objects.py DATA [RAW]    (the map bundle's folder; RAW: ~/rally-bake/raw, from bake/download_nvdb.py --types 500,801,209; ~2 min, nothing is fetched)
NVDB 500 Nødstasjon (in a cabinet or a kiosk), 801 Nødutgang and 209 Hydrant, those within a tube's walls (NVDB 67). One that has its registered sign (96: 600, 605, 606, U604; 570.1) within 25 m in the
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
SIGN, SAME, WALL = 25, 8, 12   # a sign and its object; two objects that are one; from the tube's middle at most (m)
TILE = 2048


def cell(f):
    plates, tubes = {}, {}
    for name, raw in gtnd.read_cell(open(f, 'rb').read()).items():
        if name not in ('nvdb96', 'nvdb67'):
            continue
        for x in gtnd.decode_layer(raw, G)[1]:
            for _, p in x.parts:
                code = str(x.attrs.get('5530', '')).split(' ')[0]
                if name == 'nvdb96' and p and (code[:3] in ('600', '605', '606') or code.startswith(('U604', '570.1'))):
                    plates[x.id] = (code.startswith('570'), p[0])
                elif name == 'nvdb67' and len(p) > 1:
                    tubes[(x.id, p[0][0], p[0][1])] = p
    return plates, tubes


def objects(t):
    for f in sorted(glob.glob(f'{RAW}/nvdb/{t}/*.json.gz')):
        for o in json.load(gzip.open(f))['objekter']:
            wkt = (o.get('geometri') or {}).get('wkt')
            if not wkt: continue
            p = [float(v) for v in re.search(r'\(([^)]*)\)', wkt)[1].split()]
            side = {'V': 1, 'H': 2}.get((o.get('lokasjon', {}).get('stedfestinger') or [{}])[0].get('sideposisjon', '')[:1], 0)
            yield o['id'], p, side, {e['id']: e.get('verdi') for e in o.get('egenskaper', [])}, any(r['type']['id'] == 67 for r in (o.get('relasjoner') or {}).get('foreldre', []))


if __name__ == '__main__':
    plates, tubes = {}, {}
    with Pool(3) as pool:
        for a, b in pool.imap_unordered(cell, glob.glob(D + 'nvdb/*.gtnd'), 16):
            plates.update(a); tubes.update(b)
    grid = collections.defaultdict(list)
    for (i, _, _), l in sorted(tubes.items()):
        for s, t in zip(l, l[1:]):
            n = int(math.dist(s[:2], t[:2]) // 20) + 1
            for c in {(int((s[0] + (t[0] - s[0]) * k / n) // 50), int((s[1] + (t[1] - s[1]) * k / n) // 50)) for k in range(n + 1)}: grid[c].append((i, s, t))

    def tube(p):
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
        return best if best and best[1] <= WALL else None

    signs = collections.defaultdict(list); close = collections.defaultdict(list)
    for exit_, p in plates.values():
        at = tube(p)
        if at: signs[exit_, at[0]].append(p); close[exit_, int(p[0] // SIGN), int(p[1] // SIGN)].append((p, at[2]))
    said = collections.Counter(); kept = []; near = collections.defaultdict(list)
    for t, name in ((500, 'stations'), (801, 'exits'), (209, 'hydrants')):
        for i, p, side, e, tied in sorted(objects(t), key=lambda o: o[0]):
            said[name] += 1; at = tube(p)
            if t == 209 and str(e.get(3736, '')).startswith('Utend') or t == 209 and e.get(3736) is None and not tied: said[name + ' outdoors or not said'] += 1; continue
            if t == 500 and e.get(12095) == 'Nei': said[name + ' outside the tunnel, by the register'] += 1; continue
            if at is None: said[name + ' not within a tube\'s walls'] += 1; continue
            if any(math.dist(o, p[:2]) < SAME for o in near[t, at[0]]): said[name + ' twice'] += 1; continue
            near[t, at[0]].append(p[:2]); kiosk = 'kiosk' in str(e.get(4001, '')).lower()
            kind = HYDRANT if t == 209 else EXIT if t == 801 else KIOSK if kiosk else STATION
            beside = [o for x in (-1, 0, 1) for y in (-1, 0, 1) for o, z in close.get((t == 801, int(p[0] // SIGN) + x, int(p[1] // SIGN) + y), ())
                      if math.dist(o[:2], p[:2]) <= SAME + 2 and (z is None or at[2] is None or abs(z - at[2]) < 3)]   # (or in the tube beside: which one a line's point is in is a matter of metres)
            if t != 209 and (beside or any(math.dist(o[:2], p[:2]) <= SIGN for o in signs[t == 801, at[0]])):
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
