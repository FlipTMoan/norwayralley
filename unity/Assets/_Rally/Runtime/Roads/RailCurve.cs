using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Tracks as they are laid (owner 2026-12-26: tram tracks "need to be more rounded, not edged like in oslo"). Two things made them edged. The map bundle keeps places to 4e-6 degrees, 0.44 m north and
    /// 0.22 m east: with a point every metre or two, as OSM has them in a town, that turns the line by 20 degrees and more at each of them (Storgata). And a bend of a few points has corners. So first
    /// the rounding is taken out: every point goes onto a curve fitted to those within <see cref="Window"/> m of it, no farther than the rounding can have moved it (<see cref="Rounding"/>). Then every
    /// corner becomes an arc that both its sides run into without a kink, half of it on each side of the corner. Ways that go on into each other are one curve; at a switch the branch grows out of the
    /// finished curve of the track it leaves. Pure. Trains run on the same curve (<see cref="RailTracks.Snap"/>).
    /// </summary>
    public sealed class RailCurve
    {
        /// <summary>The farthest an arc lies from its corner's line (m); a chord of a drawn arc lies this near the arc (m); a corner sharper than this (degrees) is no bend of a track.</summary>
        public const double Most = 0.25, Chord = 0.006, Sharpest = 65;
        /// <summary>How far the bundle's rounding can have moved a point (m), and how far along the line the fitted curve looks (m).</summary>
        public const double Rounding = 0.26, Window = 14;
        /// <summary>A fitted point this near the line between its neighbours says nothing (m): what is left of the rounding there still bends a straight by degrees.</summary>
        public const double Slack = 0.12;

        readonly Dictionary<long, List<double2>> curves = new Dictionary<long, List<double2>>(LongKeys.Comparer);
        static readonly ConditionalWeakTable<List<RoadWay>, RailCurve> kept = new ConditionalWeakTable<List<RoadWay>, RailCurve>();

        /// <summary>The curves of a tile's tracks, kept as long as the tile's list is.</summary>
        public static RailCurve Of(List<RoadWay> rails) => kept.GetValue(rails, r => new RailCurve(r));

        /// <summary>The way's drawn line: its first to its last node, points only where it bends.</summary>
        public List<double2> Line(RoadWay w) => curves.TryGetValue(w.Id, out var l) ? l : Raw(w);

        struct End { public int Way; public bool Last; }
        /// <summary>The track a branch leaves: its way, the point of it at the switch, and which way along its points the branch comes from.</summary>
        struct Stem { public int Way, At, Step; }
        sealed class Chain { public readonly List<End> Ways = new List<End>(); public readonly List<double2> Line = new List<double2>(); public readonly List<int> Starts = new List<int>(); public bool Loop; public int State; }

        readonly List<RoadWay> ways = new List<RoadWay>(); readonly List<List<double2>> pts = new List<List<double2>>(); readonly Dictionary<(int, bool), Stem> stems = new Dictionary<(int, bool), Stem>(); Chain[] chainOf;

        public RailCurve(List<RoadWay> rails)
        {
            var seen = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in rails) { if (w.Nodes == null || w.Nodes.Count < 2 || !Track(w) || !seen.Add(w.Id)) continue; var l = Raw(w); if (l.Count < 2) continue; ways.Add(w); pts.Add(l); }
            // where ways end, and where one ends on the middle of another
            var ends = new Dictionary<(long, long), List<End>>(); var through = new Dictionary<(long, long), (int way, int at)>();
            for (int i = 0; i < ways.Count; i++) foreach (bool last in new[] { false, true }) { var k = Key(last ? pts[i][pts[i].Count - 1] : pts[i][0]); if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<End>(2); l.Add(new End { Way = i, Last = last }); }
            for (int i = 0; i < ways.Count; i++) for (int k = 1; k + 1 < pts[i].Count; k++) { var key = Key(pts[i][k]); if (ends.ContainsKey(key)) through[key] = (i, k); }
            var next = new Dictionary<(int, bool), End>(); double straight = -math.cos(math.radians(Sharpest));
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
                    // a branch: the track it goes on from most evenly
                    double best = straight; var o = Out(e); Stem stem = default; bool any = false;
                    void Try(int way, int at, int step) { if (way == e.Way || at + step < 0 || at + step >= pts[way].Count) return; double d = math.dot(o, Along(pts[way], at, step)); if (d < best) { best = d; stem = new Stem { Way = way, At = at, Step = step }; any = true; } }
                    if (on) { Try(main.way, main.at, 1); Try(main.way, main.at, -1); }
                    foreach (var x in l) Try(x.Way, x.Last ? pts[x.Way].Count - 1 : 0, x.Last ? -1 : 1);
                    if (any) stems[(e.Way, e.Last)] = stem;
                }
            }
            chainOf = new Chain[ways.Count]; var chains = new List<Chain>();
            for (int s = 0; s < ways.Count; s++)
            {
                if (chainOf[s] != null) continue;
                // back to the chain's beginning (or round a loop to where it started), then along it
                var c = new Chain(); var at = new End { Way = s, Last = false };
                while (next.TryGetValue((at.Way, at.Last), out var n)) { at = new End { Way = n.Way, Last = !n.Last }; if (at.Way == s) { c.Loop = !at.Last; break; } }
                for (var go = at; chainOf[go.Way] == null;)
                {
                    chainOf[go.Way] = c; c.Ways.Add(go); var l = pts[go.Way]; c.Starts.Add(c.Line.Count == 0 ? 0 : c.Line.Count - 1);
                    for (int k = c.Line.Count == 0 ? 0 : 1; k < l.Count; k++) c.Line.Add(go.Last ? l[l.Count - 1 - k] : l[k]);
                    if (!next.TryGetValue((go.Way, !go.Last), out var n)) break; go = n;
                }
                c.Starts.Add(c.Line.Count - 1); chains.Add(c);
            }
            foreach (var c in chains) Finish(c);
            chainOf = null; pts.Clear(); ways.Clear(); stems.Clear();   // (kept as long as the tile: only the curves)
        }

        double2 Out(End e) => Along(pts[e.Way], e.Last ? pts[e.Way].Count - 1 : 0, e.Last ? -1 : 1);
        /// <summary>The direction from a point along a line, over some 5 m of it: the next point alone may be a metre off and half a metre wrong.</summary>
        static double2 Along(List<double2> l, int at, int step) { int k = at + step; while (k + step >= 0 && k + step < l.Count && math.distance(l[at], l[k]) < 5) k += step; return math.normalizesafe(l[k] - l[at]); }

        void Finish(Chain c)
        {
            if (c.State != 0) return; c.State = 1; int n = c.Line.Count; var head = c.Ways[0]; var tail = c.Ways[c.Ways.Count - 1];
            List<double2> pre = null, post = null; bool a0 = false, a1 = false; var line = new List<double2>(c.Line);
            if (c.Loop && n > 8) { pre = new List<double2>(); post = new List<double2>(); for (int k = 1; k <= 6; k++) { pre.Add(line[n - 1 - k]); post.Add(line[k]); } }
            else
            {
                if (stems.TryGetValue((head.Way, head.Last), out var s0)) { pre = Before(s0, line[0], out var on); if (a0 = pre != null) line[0] = on; }
                if (stems.TryGetValue((tail.Way, !tail.Last), out var s1)) { post = Before(s1, line[n - 1], out var on); if (a1 = post != null) line[n - 1] = on; }
            }
            int lead = pre?.Count ?? 0; var all = new List<double2>(n + 12); for (int k = lead - 1; k >= 0; k--) all.Add(pre[k]); all.AddRange(line); if (post != null) all.AddRange(post);
            // what lies on the finished track stays where it is
            var fixedAt = new bool[all.Count]; if (a0) for (int k = 0; k <= lead; k++) fixedAt[k] = true; if (a1) for (int k = lead + n - 1; k < all.Count; k++) fixedAt[k] = true;
            all = Fair(all, fixedAt); foreach (int k in c.Starts) fixedAt[k + lead] = true; all = Thin(all, fixedAt, out var at);
            var curve = Smooth(all, out var mid, out var from, out var to, a0 ? at[lead] : -1, a1 ? at[lead + n - 1] : -1);
            for (int k = 0; k < c.Ways.Count; k++)
            {
                int i0 = at[c.Starts[k] + lead], i1 = at[c.Starts[k + 1] + lead], a = mid[i0], b = mid[i1];
                if (k == 0 && a0) a = from[i0]; if (k == c.Ways.Count - 1 && a1) b = to[i1];   // a branch is drawn from where it leaves its track
                var l = curve.GetRange(a, b - a + 1); if (c.Ways[k].Last) l.Reverse(); curves[ways[c.Ways[k].Way].Id] = l;
            }
            c.State = 2;
        }

        /// <summary>Points 3, 6 and 9 m back from a switch on the finished curve of the track a branch leaves, nearest first, and the switch's own place on it; null: that track waits for this one.</summary>
        List<double2> Before(Stem s, double2 at, out double2 on)
        {
            on = at; Finish(chainOf[s.Way]); if (!curves.TryGetValue(ways[s.Way].Id, out var l)) return null;
            double best = 1.5; int seg = -1; for (int i = 0; i + 1 < l.Count; i++) { double2 a = l[i], v = l[i + 1] - a; double q = math.lengthsq(v); if (q < 1e-9) continue; var x = a + v * math.saturate(math.dot(at - a, v) / q); double d = math.distance(x, at); if (d < best) { best = d; on = x; seg = i; } }
            if (seg < 0) return null;
            var r = new List<double2>(3); var was = on; double left = 3; int to = s.Step > 0 ? seg + 1 : seg;
            while (r.Count < 3 && to >= 0 && to < l.Count) { double d = math.distance(was, l[to]); if (d < left) { left -= d; was = l[to]; to += s.Step; continue; } was += (l[to] - was) * (left / d); r.Add(was); left = 3; }
            if (r.Count == 0) { if (math.distance(was, on) < 0.3) return null; r.Add(was); }
            return r;
        }

        /// <summary>A line without the rounding of its points: each on the curve (of the second degree, along the line) that fits those within <see cref="Window"/> m best, the nearest counting most.</summary>
        public static List<double2> Fair(List<double2> p, bool[] fixedAt = null)
        {
            int n = p.Count; var s = new double[n]; for (int i = 1; i < n; i++) s[i] = s[i - 1] + math.distance(p[i - 1], p[i]); var r = new List<double2>(n);
            for (int i = 0; i < n; i++)
            {
                if (i == 0 || i == n - 1 || fixedAt != null && fixedAt[i]) { r.Add(p[i]); continue; }
                // least squares for x = a + b t + c t2 (t metres from here): the normal equations of three unknowns
                double m0 = 0, m1 = 0, m2 = 0, m3 = 0, m4 = 0; double2 y0 = 0, y1 = 0, y2 = 0; int near = 0;
                for (int dir = -1; dir <= 1; dir += 2) for (int k = dir < 0 ? i : i + 1; k >= 0 && k < n && math.abs(s[k] - s[i]) < Window; k += dir)
                {
                    double t = (s[k] - s[i]) / Window, w = 1 - math.abs(t) * t * t; w = w * w * w; if (fixedAt != null && fixedAt[k]) w *= 20; var v = p[k] - p[i]; near++;
                    m0 += w; m1 += w * t; m2 += w * t * t; m3 += w * t * t * t; m4 += w * t * t * t * t; y0 += w * v; y1 += w * t * v; y2 += w * t * t * v;
                }
                double det = m0 * (m2 * m4 - m3 * m3) - m1 * (m1 * m4 - m2 * m3) + m2 * (m1 * m3 - m2 * m2);
                if (near < 4 || math.abs(det) < 1e-7) { r.Add(p[i]); continue; }   // points far apart: their rounding turns the line by a degree or two only
                double2 a = (y0 * (m2 * m4 - m3 * m3) - m1 * (y1 * m4 - y2 * m3) + m2 * (y1 * m3 - y2 * m2)) / det; double off = math.length(a); r.Add(p[i] + (off > Rounding ? a * (Rounding / off) : a));
            }
            return r;
        }

        /// <summary>The line without the points nearer than <see cref="Slack"/> to it, the kept ones aside; <paramref name="at"/>: where a kept point is now.</summary>
        static List<double2> Thin(List<double2> p, bool[] keep, out int[] at)
        {
            int n = p.Count; var on = new bool[n]; on[0] = on[n - 1] = true; at = new int[n];
            void Split(int a, int b)
            {
                if (b - a < 2) return; double2 v = p[b] - p[a]; double q = math.lengthsq(v), worst = Slack; int w = -1;
                for (int i = a + 1; i < b; i++) { double d = q < 1e-9 ? math.distance(p[i], p[a]) : math.distance(p[i], p[a] + v * math.saturate(math.dot(p[i] - p[a], v) / q)); if (d > worst) { worst = d; w = i; } }
                if (w < 0) return; on[w] = true; Split(a, w); Split(w, b);
            }
            int from = 0; for (int i = 1; i < n; i++) if (keep[i] || i == n - 1) { on[i] = true; Split(from, i); from = i; }
            var r = new List<double2>(); for (int i = 0; i < n; i++) if (on[i]) { at[i] = r.Count; r.Add(p[i]); }
            return r;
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
