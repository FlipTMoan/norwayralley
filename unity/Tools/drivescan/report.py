#!/usr/bin/env python3
# report.py OUT [NEW]... [-v] [-e] : what the survey counted per km, per driver and frame rate, with the spread; -v: per place; -e: the places of the events
# The spread is a bootstrap over the runs (each a fixed start on a fixed route): 90 % of the resampled means. "change": the same runs side by side; a star: the 90 % range leaves out no change.
import sys, collections, random
S = '/media/pc/SSD2/rally-build/drive1-runs/out/'
names = [a for a in sys.argv[1:] if a[0] != '-']; random.seed(1)
KINDS = [('left', ['left']), ('out', ['out']), ('stuck', ['stuck']), ('stuckend', ['stuckend']), ('lost', ['lost']), ('speedlost', ['speedlost']), ('slide', ['slide']), ('yaw', ['yaw']), ('shift', ['shift']), ('jolt', ['jolt']), ('air', ['air']), ('rail', ['rail']), ('hit', ['hit'])]
def read(n):
    runs = {}; ev = collections.defaultdict(list)
    for l in open(S + n + '.txt'):
        f = l.split()
        if f[0] == 'RUN': runs[(f[1], f[2], int(f[3]))] = {k: float(v) for k, v in (x.split('=') for x in f[4:])}
        if f[0] == 'EV': ev[(f[1], f[2], int(f[3]))].append(('out' if f[4] == 'left' and float(f[5]) < 6 else f[4], float(f[5]), f[6], ' '.join(f[7:])))
    for k, r in runs.items(): r['left'], r['out'] = (sum(e[0] == x for e in ev[k]) for x in ('left', 'out'))
    return runs, ev
data = [read(n) for n in names]; keys = set(data[0][0])
for d in data[1:]: keys &= set(d[0])
def rate(r, ks, c): return sum(r[k].get(x, 0) for k in ks for x in c) / max(1e-9, sum(r[k]['km'] for k in ks))
def boot(f, ks, n=600): v = sorted(f([random.choice(ks) for _ in ks]) for _ in range(n)); return v[int(0.05 * n)], v[int(0.95 * n) - 1]
def table(label, ks, spread):
    ks = sorted(ks)
    for i, (n, (r, _)) in enumerate(zip(names, data)):
        km = sum(r[k]['km'] for k in ks); s = sum(r[k]['s'] for k in ks); line = f"{label:24s} {n:12s} {len(ks):4d} {km:6.0f} {3600 * km / s:5.0f} "
        for _, c in KINDS:
            v = rate(r, ks, c); lo, hi = boot(lambda q: rate(r, q, c), ks) if spread else (0, 0); line += f" {v:4.2f}" + (f" {lo:4.2f}-{hi:4.2f}" if spread else '')
        print(line)
        if i and spread:
            r0 = data[0][0]; line = f"{'':24s} {'change':12s} {'':4s} {'':6s} {'':5s} "
            for _, c in KINDS:
                d = rate(r, ks, c) - rate(r0, ks, c); lo, hi = boot(lambda q: rate(r, q, c) - rate(r0, q, c), ks); line += f" {d:+5.2f}{'*' if lo > 0 or hi < 0 else ' '}        "
            print(line)
spread = True
print(f"{'events per km driven':24s} {'run':12s} {'runs':>4s} {'km':>6s} {'km/h':>5s}  " + ' '.join(f"{n:>14s}"[:14].ljust(14) for n, _ in KINDS))
for g in sorted({(k[1], k[2]) for k in keys}): table(f"{g[0]} {g[1]} fps", [k for k in keys if k[1:] == g], True)
for n, (r, _) in zip(names, data):
    for w in sorted({k[1] for k in r}):
        ks = [k for k in r if k[1] == w]; b, sl, d, h, t, wr = (sum(r[k].get(x, 0) for k in ks) for x in ('bends', 'slowed', 'drop', 'held', 's', 'wrong'))
        if b: print(f"{n} {w}: LEARNER slowed for {sl:.0f} of {b:.0f} bends ({100 * sl / b:.0f} %), by {d / max(sl, 1):.0f} km/h on average; held back {100 * h / t:.0f} % of the time; left of the middle of a two-way road {100 * wr / t:.1f} %")
if '-v' in sys.argv:
    print()
    for p in sorted({k[0].split('/')[0] for k in keys}):
        for g in sorted({k[1] for k in keys}): table(f"{p[:17]} {g}", [k for k in keys if k[0].split('/')[0] == p and k[1] == g], False)
if '-e' in sys.argv:
    for n, (_, ev) in zip(names, data):
        for kind in ('left', 'lost', 'stuck', 'stuckend', 'speedlost'):
            for k in sorted(keys):
                for e in ev[k]:
                    if e[0] == kind: print(n, kind, *k, e[1], e[2], e[3])
