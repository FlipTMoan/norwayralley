using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Tracks as they are laid (owner 2026-12-26: tram tracks "need to be more rounded, not edged like in oslo"): OSM gives a bend as a few points, and a rail straight between them has corners. Here
    /// every corner is an arc that both its sides run into without a kink; on a bend of even points the arcs meet and make one curve. An arc lies inside its corner, so the corner is first moved out by
    /// half of that: the track is nowhere more than <see cref="Most"/> from OSM's line. Ways that go on into each other are smoothed as one; at a switch the branch grows out of the track it leaves.
    /// Pure. Trains run on the same curve (<see cref="RailTracks.Snap"/>).
    /// </summary>
    public sealed class RailCurve
    {
        /// <summary>The farthest from OSM's line (m); a chord of a drawn arc lies this near the arc (m); a corner sharper than this (degrees) is no bend of a track.</summary>
        public const double Most = 0.25, Chord = 0.006, Sharpest = 65;

        readonly Dictionary<long, List<double2>> curves = new Dictionary<long, List<double2>>(LongKeys.Comparer);
        static readonly ConditionalWeakTable<List<RoadWay>, RailCurve> kept = new ConditionalWeakTable<List<RoadWay>, RailCurve>();

        /// <summary>The curves of a tile's tracks, kept as long as the tile's list is.</summary>
        public static RailCurve Of(List<RoadWay> rails) => kept.GetValue(rails, r => new RailCurve(r));

        /// <summary>The way's drawn line: its first to its last node, points only where it bends.</summary>
        public List<double2> Line(RoadWay w) => curves.TryGetValue(w.Id, out var l) ? l : Raw(w);

        struct End { public int Way; public bool Last; }

        public RailCurve(List<RoadWay> rails)
        {
            var ways = new List<RoadWay>(); var pts = new List<List<double2>>(); var seen = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in rails) { if (w.Nodes == null || w.Nodes.Count < 2 || !Track(w) || !seen.Add(w.Id)) continue; var l = Raw(w); if (l.Count < 2) continue; ways.Add(w); pts.Add(l); }
            // where ways end, and where one ends on the middle of another
            var ends = new Dictionary<(long, long), List<End>>(); var through = new Dictionary<(long, long), (int way, int at)>();
            for (int i = 0; i < ways.Count; i++) foreach (bool last in new[] { false, true }) { var k = Key(last ? pts[i][pts[i].Count - 1] : pts[i][0]); if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<End>(2); l.Add(new End { Way = i, Last = last }); }
            for (int i = 0; i < ways.Count; i++) for (int k = 1; k + 1 < pts[i].Count; k++) { var key = Key(pts[i][k]); if (ends.ContainsKey(key)) through[key] = (i, k); }
            double2 Out(End e) { var l = pts[e.Way]; return e.Last ? math.normalizesafe(l[l.Count - 2] - l[l.Count - 1]) : math.normalizesafe(l[1] - l[0]); }   // from the node into the way
            var next = new Dictionary<(int, bool), End>(); var stem = new Dictionary<(int, bool), List<double2>>(); double straight = -math.cos(math.radians(Sharpest));
            foreach (var kv in ends)
            {
                var l = kv.Value; bool on = through.TryGetValue(kv.Key, out var main); var free = new List<End>(l);
                // the two that go on into each other best, first
                while (free.Count > 1)
                {
                    int a = -1, b = -1; double best = straight; for (int i = 0; i < free.Count; i++) for (int j = i + 1; j < free.Count; j++) { double d = math.dot(Out(free[i]), Out(free[j])); if (d < best) { best = d; a = i; b = j; } }
                    if (a < 0) break;
                    next[(free[a].Way, free[a].Last)] = free[b]; next[(free[b].Way, free[b].Last)] = free[a]; free.RemoveAt(b); free.RemoveAt(a);
                }
                foreach (var e in free)
                {
                    // a branch: the two points before the switch on the track it goes on from most evenly
                    double best = straight; List<double2> before = null; var o = Out(e);
                    void Try(List<double2> line, int at, int step) { if (at + step < 0 || at + step >= line.Count) return; double d = math.dot(o, math.normalizesafe(line[at + step] - line[at])); if (d >= best) return; best = d; before = new List<double2> { line[at + step] }; if (at + 2 * step >= 0 && at + 2 * step < line.Count) before.Add(line[at + 2 * step]); }
                    if (on) { Try(pts[main.way], main.at, 1); Try(pts[main.way], main.at, -1); }
                    foreach (var x in l) if (x.Way != e.Way || x.Last != e.Last) Try(pts[x.Way], x.Last ? pts[x.Way].Count - 1 : 0, x.Last ? -1 : 1);
                    if (before != null) stem[(e.Way, e.Last)] = before;
                }
            }
            var done = new bool[ways.Count];
            for (int s = 0; s < ways.Count; s++)
            {
                if (done[s]) continue;
                // back to the chain's beginning (or round a loop to where it started), then along it
                var at = new End { Way = s, Last = false }; bool loop = false;
                while (next.TryGetValue((at.Way, at.Last), out var n)) { at = new End { Way = n.Way, Last = !n.Last }; if (at.Way == s) { loop = at.Last == false; break; } }
                var chain = new List<End>(); var line = new List<double2>(); var starts = new List<int>(); var go = at;
                for (; ; )
                {
                    if (done[go.Way]) break;
                    done[go.Way] = true; chain.Add(go); var l = pts[go.Way]; starts.Add(line.Count == 0 ? 0 : line.Count - 1);
                    for (int k = line.Count == 0 ? 0 : 1; k < l.Count; k++) line.Add(go.Last ? l[l.Count - 1 - k] : l[k]);
                    if (!next.TryGetValue((go.Way, !go.Last), out var n)) break; go = n;
                }
                starts.Add(line.Count - 1);
                // what comes before the first point and after the last: the branch's stem, or round the loop
                List<double2> pre = null, post = null; var tail = chain[chain.Count - 1];
                if (loop && line.Count > 4) { pre = new List<double2> { line[line.Count - 2], line[line.Count - 3] }; post = new List<double2> { line[1], line[2] }; }
                else { stem.TryGetValue((at.Way, at.Last), out pre); stem.TryGetValue((tail.Way, !tail.Last), out post); }
                int lead = pre?.Count ?? 0; var all = new List<double2>(line.Count + 4); for (int k = lead - 1; k >= 0; k--) all.Add(pre[k]); all.AddRange(line); if (post != null) all.AddRange(post);
                bool a0 = lead > 0 && !loop, a1 = post != null && !loop; var curve = Smooth(all, out var mid, out var from, out var to, a0 ? lead : -1, a1 ? all.Count - 1 - post.Count : -1);
                for (int c = 0; c < chain.Count; c++)
                {
                    int i0 = starts[c] + lead, i1 = starts[c + 1] + lead, a = mid[i0], b = mid[i1];
                    if (c == 0 && a0) a = from[i0]; if (c == chain.Count - 1 && a1) b = to[i1];   // a branch is drawn from where it leaves its stem
                    var l = curve.GetRange(a, b - a + 1); if (chain[c].Last) l.Reverse(); curves[ways[chain[c].Way].Id] = l;
                }
            }
        }

        /// <summary>
        /// A line with its corners rounded. For every point of <paramref name="p"/> the index in the result of its arc's middle, beginning and end (the point itself where it has no arc). The first and last
        /// point stay, and so do <paramref name="switchA"/> and <paramref name="switchB"/> (indices; -1 none): a switch lies on the track the branch leaves, so its arc begins on that track.
        /// </summary>
        public static List<double2> Smooth(List<double2> p, out int[] mid, out int[] from, out int[] to, int switchA = -1, int switchB = -1)
        {
            int n = p.Count; mid = new int[n]; from = new int[n]; to = new int[n]; var q = new double2[n]; for (int i = 0; i < n; i++) q[i] = p[i];
            for (int i = 1; i + 1 < n; i++) if (i != switchA && i != switchB && Corner(p[i - 1], p[i], p[i + 1], out var u, out var v, out double turn, out double t)) q[i] = p[i] + math.normalizesafe(u - v) * (0.5 * t * math.tan(turn * 0.25));
            var r = new List<double2>(n * 3) { q[0] }; to[0] = mid[0] = from[0] = 0;
            for (int i = 1; i + 1 < n; i++)
            {
                if (!Corner(q[i - 1], q[i], q[i + 1], out var u, out var v, out double turn, out double t)) { r.Add(q[i]); from[i] = mid[i] = to[i] = r.Count - 1; continue; }
                if (i == switchA || i == switchB) t = math.min(t, Most / math.tan(turn * 0.25));   // all of the arc lies inside the corner here
                double radius = t / math.tan(turn * 0.5), step = 2 * math.acos(math.max(0.5, 1 - Chord / radius)); int half = math.max(1, (int)math.ceil(turn * 0.5 / step));
                double2 a = q[i] - u * t, side = math.normalizesafe(v - u * math.dot(u, v));
                for (int k = 0; k <= 2 * half; k++)
                {
                    double f = turn * k / (2 * half); var x = a + u * (radius * math.sin(f)) + side * (radius * (1 - math.cos(f)));
                    if (k > 0 || math.distance(r[r.Count - 1], x) > 0.02) r.Add(x);
                    if (k == 0) from[i] = r.Count - 1; if (k == half) mid[i] = r.Count - 1;
                }
                to[i] = r.Count - 1;
            }
            r.Add(q[n - 1]); from[n - 1] = mid[n - 1] = to[n - 1] = r.Count - 1;
            return r;
        }

        /// <summary>The directions into and out of a corner, its turn (radians) and how far from it its arc begins (m); false: straight on, or no bend of a track.</summary>
        static bool Corner(double2 a, double2 p, double2 c, out double2 u, out double2 v, out double turn, out double t)
        {
            u = p - a; v = c - p; double lu = math.length(u), lv = math.length(v); turn = t = 0; if (lu < 0.05 || lv < 0.05) return false;
            u /= lu; v /= lv; turn = math.acos(math.clamp(math.dot(u, v), -1, 1)); if (turn < 0.002 || turn > math.radians(Sharpest)) return false;
            t = math.min(0.5 * math.min(lu, lv), 2 * Most / math.tan(turn * 0.25));   // the arc lies t * tan(turn / 4) inside the corner, half of it on each side of OSM's point
            return true;
        }

        static bool Track(RoadWay w) { var k = w.Tag("railway"); return k == "tram" || k == "rail" || k == "narrow_gauge" || k == "light_rail" || k == "subway"; }
        static (long, long) Key(double2 p) => ((long)math.round(p.x * 50), (long)math.round(p.y * 50));
        static List<double2> Raw(RoadWay w)
        {
            var l = new List<double2>(w.Nodes.Count); foreach (var n in w.Nodes) { var p = new double2(n.E, n.N); if (l.Count == 0 || math.distance(l[l.Count - 1], p) > 0.05) l.Add(p); }
            return l;
        }
    }
}
