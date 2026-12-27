#!/usr/bin/env python3
"""
The passenger trains of an ordinary week as a small approximate table (owner 2026-12-26: "create a compressed approximate version. No need to use so much space").

Source: Entur, NeTEx per operator (NLOD 2.0), rb_{vyg,sjn,flt,goa,sjv,snt,sam}-aggregated-netex.zip, 11.6 MB, fetched 26 Dec 2026 to raw/entur-rail-20261226/ (not in the repository).
Week 11-17 January 2027: from 25 January buses replace many trains round Oslo.

Kept: line code, operator, the stations in order, whole minutes between them (one median timetable per run of stations: the approximation), start minute, and whether it runs on
weekdays (3 of 5 at least), Saturdays, Sundays. Left out: buses for trains, changes for works that week (the ordinary train runs), platforms, trains wholly outside Norway, trains that ran only once or twice in the five weekdays.

Format (all numbers LEB128 varints, z = zigzag): "GTTT" 1 | stations: n, then name (length, utf-8), dLat z, dLon z in 1e-4 degrees from the last one | lines: n, code, name, operator |
patterns: n, then per pattern line, stops, first station, per next stop station, run minutes, dwell minutes, and its trips: n, then (start minute - last one) and a day mask (1 weekdays, 2 Saturday, 4 Sunday).
A trip after midnight keeps the day it started on: minutes go on past 1440.

python3 -I bake/bake_trains.py --raw ~/rally-bake/raw/entur-rail-20261226 --out unity/Assets/_Rally/Resources/... [--dump trains.txt]
"""
import argparse, collections, glob, os, re, statistics, xml.etree.ElementTree as ET, zipfile
NS = "{http://www.netex.org.uk/netex}"; GML = "{http://www.opengis.net/gml/3.2}"
APART = 1
WEEK = [f"2027-01-{d:02d}" for d in range(11, 18)]


def uvar(n, o):
    while n > 127: o.append(n & 127 | 128); n >>= 7
    o.append(n)
def svar(n, o): uvar(n * 2 if n >= 0 else -n * 2 - 1, o)
def text(s, o): b = s.encode(); uvar(len(b), o); o += b


def read(raw):
    """[(line code, line name, operator, day index, ((station, arrive, leave), ...))] in minutes from the day's midnight, {station: (lat, lon)}"""
    trips = []; seen = collections.defaultdict(list); stats = collections.Counter()
    for path in sorted(glob.glob(os.path.join(raw, "rb_*.zip"))):
        z = zipfile.ZipFile(path); names = z.namelist(); op = os.path.basename(path)[3:6]
        shared = ET.fromstring(z.read(next(n for n in names if "shared" in n)))
        stop = {e.get("id"): e.findtext(NS + "Name") for e in shared.iter(NS + "ScheduledStopPoint")}
        day = {e.get("id"): e.findtext(NS + "CalendarDate") for e in shared.iter(NS + "OperatingDay")}
        for l in shared.iter(NS + "ServiceLink"):
            g = next(l.iter(GML + "posList"), None)
            if g is None: continue
            v = [float(x) for x in g.text.split()]
            seen[stop.get(l.find(NS + "FromPointRef").get("ref"), "?")].append(v[:2]); seen[stop.get(l.find(NS + "ToPointRef").get("ref"), "?")].append(v[-2:])
        for n in names:
            if "shared" in n: continue  # (stop points of buses may be missing from it: "?")
            x = ET.fromstring(z.read(n))
            days = dict(day); days.update({e.get("id"): e.findtext(NS + "CalendarDate") for e in x.iter(NS + "OperatingDay")})
            line = {e.get("id"): (e.findtext(NS + "PublicCode") or e.findtext(NS + "PrivateCode") or "?", e.findtext(NS + "Name") or "") for e in x.iter(NS + "Line")}
            code = next(iter(line.values()))
            at = {}
            for p in x.iter(NS + "StopPointInJourneyPattern"): at[p.get("id")] = stop.get(p.find(NS + "ScheduledStopPointRef").get("ref"), "?")
            sj = {}
            for j in x.iter(NS + "ServiceJourney"):
                if (j.findtext(NS + "TransportMode") or "rail") != "rail": stats["bus"] += 1; continue
                s = []
                for t in j.iter(NS + "TimetabledPassingTime"):
                    def m(k):
                        v = t.findtext(NS + k + "Time")
                        if v is None: return None
                        return int(v[:2]) * 60 + int(v[3:5]) + int(v[6:8] or 0) / 60 + 1440 * int(t.findtext(NS + k + "DayOffset") or 0)
                    a, d = m("Arrival"), m("Departure"); a = d if a is None else a; d = a if d is None else d
                    s.append((at[t.find(NS + "StopPointInJourneyPatternRef").get("ref")], a, d))
                sj[j.get("id")] = tuple(s)
            for d in x.iter(NS + "DatedServiceJourney"):
                r = d.find(NS + "ServiceJourneyRef"); o = d.find(NS + "OperatingDayRef")
                if r is None or o is None or r.get("ref") not in sj: continue
                date = days.get(o.get("ref"))
                if date not in WEEK: continue
                # The ordinary timetable: a train cancelled or replaced because of works that week runs, and what replaces it does not.
                stats[d.findtext(NS + "ServiceAlteration") or "as planned"] += 1
                if d.find(NS + "replacedJourneys") is not None: stats["replacement left out"] += 1; continue
                trips.append((code[0], code[1], op, WEEK.index(date), sj[r.get("ref")]))
    pos = {k: tuple(statistics.median(p[i] for p in v) for i in (0, 1)) for k, v in seen.items() if v and k != "?"}
    return trips, pos, stats


def norway(p):   # rough: enough to leave out trains that never enter the country
    lat, lon = p
    return lon < 11.5 or (lat > 59.4 and lon < 12.2) or (lat > 60.5 and lon < 12.6) or (lat > 63 and lon < 14.2) or (lat > 64.5 and lon < 15.6) or (lat > 67 and lon < 18.15)


def main():
    a = argparse.ArgumentParser(); a.add_argument("--raw", required=True); a.add_argument("--out", required=True); a.add_argument("--dump"); a = a.parse_args()
    trips, pos, stats = read(a.raw)
    runs = collections.defaultdict(lambda: collections.defaultdict(set)); prof = collections.defaultdict(list); names = {}; dropped = collections.Counter(); first = collections.defaultdict(dict); lost = collections.Counter()
    for code, name, op, day, s in trips:
        if any(x[0] not in pos for x in s): dropped["no position"] += 1; lost.update(x[0] for x in s if x[0] not in pos); s = tuple(x for x in s if x[0] in pos)
        s = tuple(x for i, x in enumerate(s) if i == 0 or x[0] != s[i - 1][0])
        if len(s) < 2 or not any(norway(pos[x[0]]) for x in s): dropped["abroad"] += 1; continue
        k = (code, op, tuple(x[0] for x in s)); names[(code, op)] = name
        # one timetable for all trains that are within APART minutes of it at every stop
        rel = [x[1] - s[0][2] for x in s[1:]]
        for v in range(99):
            if v not in first[k] or max(abs(p - q) for p, q in zip(first[k][v], rel)) <= APART: first[k].setdefault(v, rel); break
        k = k + (v,); t0 = s[0][2]; runs[k][round(t0)].add(day)
        prof[k].append([(s[i][1] - s[i - 1][2], s[i][2] - s[i][1]) for i in range(1, len(s))])
    lines = sorted(names); st = sorted({x for k in runs for x in k[2]}, key=lambda x: (round(pos[x][0]), pos[x][1])); si = {x: i for i, x in enumerate(st)}
    o = bytearray(b"GTTT\x01"); uvar(len(st), o); la = lo = 0
    for x in st:
        text(x, o); q = [round(v * 1e4) for v in pos[x]]; svar(q[0] - la, o); svar(q[1] - lo, o); la, lo = q
    uvar(len(lines), o)
    for l in lines: text(l[0], o); text(names[l], o); text(l[1], o)
    pats = []
    for k in sorted(runs, key=lambda k: (lines.index((k[0], k[1])), k[2])):
        ts = []
        for t, days in sorted(runs[k].items()):
            m = (1 if len([d for d in days if d < 5]) >= 3 else 0) | (2 if 5 in days else 0) | (4 if 6 in days else 0)
            if m: ts.append((t, m))
            else: dropped["runs one or two weekdays only"] += len(days)
        if ts: pats.append((k, ts))
    uvar(len(pats), o); err = []; dump = []; perday = [0, 0, 0]
    for k, ts in pats:
        P = prof[k]; med = [(max(1, round(statistics.median(p[i][0] for p in P))), max(0, round(statistics.median(p[i][1] for p in P)))) for i in range(len(k[2]) - 1)]
        for p in P:
            x = y = 0
            for i in range(len(med)): x += p[i][0]; y += med[i][0]; err.append(abs(x - y)); x += p[i][1]; y += med[i][1]
        uvar(lines.index((k[0], k[1])), o); uvar(len(k[2]), o); uvar(si[k[2][0]], o)
        for i, s in enumerate(k[2][1:]): uvar(si[s], o); uvar(med[i][0], o); uvar(med[i][1], o)
        uvar(len(ts), o); last = 0
        for t, m in ts: uvar(t - last, o); uvar(m, o); last = t; [perday.__setitem__(b, perday[b] + (m >> b & 1)) for b in range(3)]
        dump.append(f"{k[0]:5} {k[1]} {len(ts):4} {k[2][0]} - {k[2][-1]} ({len(k[2])} stops, {sum(a + b for a, b in med)} min) " + " ".join(f"{t // 60:02d}{t % 60:02d}{'' if m == 1 else '/' + str(m)}" for t, m in ts[:12]))
    open(a.out, "wb").write(o); err.sort()
    print(f"{len(trips)} dated trains in the week, {dict(stats)}, dropped {dict(dropped)}\n{len(st)} stations, {len(lines)} lines, {len(pats)} patterns, trips weekday/Saturday/Sunday {perday}")
    print(f"{len(o)} bytes; minutes off at a stop: median {err[len(err) // 2]:.1f}, 95 % {err[int(len(err) * .95)]:.1f}, most {err[-1]:.1f}")
    print("no position:", lost.most_common(12))
    if a.dump: open(a.dump, "w").write("\n".join(dump) + "\n" + "\n".join(f"{x} {pos[x][0]:.4f} {pos[x][1]:.4f}" for x in st))


if __name__ == "__main__": main()
