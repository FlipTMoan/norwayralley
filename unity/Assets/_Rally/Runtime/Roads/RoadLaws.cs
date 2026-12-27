using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The laws every generated road is held to (owner 2026-12-26: "A criterion to detect one fault is the steepness of the road. Larger roads should have each lane side by side ... They should also not have
    /// sudden breaks in steepness and be relative horizonal"; tasks/plan_20261226_road_laws.md). Pure: reads the pieces of a finished <see cref="RoadNetwork"/> and nothing else, so the national scan, the tests
    /// and the game's log judge alike. The limits come from the surveyed gradients of Norway's roads (NVDB 825 and 640 in 20 m pieces, 26 Dec 2026).
    /// </summary>
    public static class RoadLaws
    {
        public enum Law { Slope, Break, Step, Twin, OnePlane, Level, Clearance, Abreast }
        /// <summary>E and national roads (motorway, trunk), county roads (primary, secondary), municipal ones, private ones (service, track), slip roads.</summary>
        public enum Rank { Main, County, Local, Private, Ramp }
        public enum Place { Plain, Joint, Bridge, Tunnel }

        /// <summary>One fault: the steepest place of the stretch that breaks the law.</summary>
        public struct Fault
        {
            public Law Law; public Rank Rank; public Place Place;
            public long Way, Other;
            public double2 At;
            /// <summary>Metres, or metres a metre, as the law counts; and what it may be.</summary>
            public double Value, Limit;
            /// <summary>Metres of road over the limit; for a slope, what the bare ground does over the same stretch (NaN: not asked).</summary>
            public double Length, Ground, From;
        }

        /// <summary>The length a slope is measured over, as the survey's pieces.</summary>
        public const double Window = 20;
        public static double MaxSlope(Rank r) => r == Rank.Main ? 0.10 : r == Rank.Ramp ? 0.12 : r == Rank.County ? 0.14 : 0.20;
        /// <summary>The most the slope may change from one window to the next.</summary>
        public static double MaxBreak(Rank r) => r == Rank.Main ? 0.08 : r == Rank.County ? 0.10 : 0.12;
        /// <summary>A height that jumps at a joint (m); two carriageways' slopes apart (m a metre); the height between the lanes of one bridge or tube (m); cross slope; the room over a road under a deck (m).</summary>
        public const double MaxStep = 0.1, TwinSlope = 0.02, PlaneGap = 0.3, MaxCross = 0.08, Room = 4.7, MaxAbreast = 0.2;
        /// <summary>Twin carriageways lie at most this far apart (m, centre lines); on one bridge or in one tube at most <see cref="OneDeck"/>.</summary>
        const double TwinReach = 25, OneDeck = 14;

        public static Rank RankOf(Dictionary<string, string> tags)
        {
            tags.TryGetValue("highway", out var h); if (h == null) return Rank.Private;
            if (h.EndsWith("_link", StringComparison.Ordinal)) return Rank.Ramp;
            return h == "motorway" || h == "trunk" ? Rank.Main : h == "primary" || h == "secondary" ? Rank.County : h == "service" || h == "track" ? Rank.Private : Rank.Local;
        }

        /// <summary>A road as it is driven: pieces joined end to end where the road goes on.</summary>
        public sealed class Line
        {
            public Rank Rank;
            public readonly List<double> S = new List<double>(), H = new List<double>(); public readonly List<double2> P = new List<double2>();
            public readonly List<NetPiece> Of = new List<NetPiece>(); public readonly List<bool> Bridge = new List<bool>(), Joint = new List<bool>(), Hidden = new List<bool>();
            public double At(double s, List<double> v) { int i = Index(s); double t = (s - S[i]) / math.max(1e-6, S[i + 1] - S[i]); return math.lerp(v[i], v[i + 1], math.saturate(t)); }
            public double2 Point(double s) { int i = Index(s); return math.lerp(P[i], P[i + 1], math.saturate((s - S[i]) / math.max(1e-6, S[i + 1] - S[i]))); }
            public int Index(double s) { int i = S.BinarySearch(s); if (i < 0) i = ~i - 1; return math.clamp(i, 0, S.Count - 2); }
            public Place PlaceAt(double s0, double s1)
            {
                bool joint = false, bridge = false, tunnel = false;
                for (int i = Index(s0); i < S.Count && S[i] <= s1 + 1e-6; i++) { joint |= Joint[i]; bridge |= Bridge[i]; tunnel |= Of[i].Tunnel != TunnelKind.None; }
                return tunnel ? Place.Tunnel : bridge ? Place.Bridge : joint ? Place.Joint : Place.Plain;
            }
        }

        /// <summary>The pieces joined into the roads they make: at a node, the end that goes on straightest in the same rank (within 35°), each end once. <paramref name="steps"/> gets the heights that differ at a joint.</summary>
        public static List<Line> Lines(IReadOnlyList<NetPiece> pieces, List<Fault> steps = null)
        {
            var ends = new Dictionary<long, List<(int piece, bool start)>>(LongKeys.Comparer);
            long Key(NetPiece p, bool start) => RoadGraph.NodeKey(start ? p.Raw.Nodes[0] : p.Raw.Nodes[p.Raw.Nodes.Count - 1]);
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i]; if (p.Points.Count < 2 || p.Heights == null) continue;
                foreach (bool start in new[] { true, false })
                    if (start ? p.StartsWayEnd : p.EndsWayEnd) { long k = Key(p, start); if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<(int, bool)>(2); l.Add((i, start)); }
            }
            double2 Out(NetPiece p, bool start) { int n = p.Points.Count, a = start ? 0 : n - 1, b = start ? math.min(n - 1, 2) : math.max(0, n - 3); return math.normalizesafe(p.Points[a] - p.Points[b]); }
            var next = new Dictionary<(int, bool), (int, bool)>();
            foreach (var l in ends.Values)
            {
                if (steps != null)
                    for (int a = 1; a < l.Count; a++)
                    {
                        var p = pieces[l[0].piece]; var q = pieces[l[a].piece]; double hp = p.Heights[l[0].start ? 0 : p.Heights.Length - 1], hq = q.Heights[l[a].start ? 0 : q.Heights.Length - 1];
                        if (math.abs(hp - hq) > MaxStep) steps.Add(new Fault { Law = Law.Step, Rank = (Rank)math.min((int)RankOf(p.Raw.Tags), (int)RankOf(q.Raw.Tags)), Place = Of2(p, q), Way = p.Way, Other = q.Way, At = q.Points[l[a].start ? 0 : q.Points.Count - 1], Value = math.abs(hp - hq), Limit = MaxStep });
                    }
                var pairs = new List<(double dot, int a, int b)>();
                for (int a = 0; a < l.Count; a++)
                    for (int b = a + 1; b < l.Count; b++)
                    {
                        var p = pieces[l[a].piece]; var q = pieces[l[b].piece]; if (l[a].piece == l[b].piece || RankOf(p.Raw.Tags) != RankOf(q.Raw.Tags)) continue;
                        double d = -math.dot(Out(p, l[a].start), Out(q, l[b].start)); if (d > 0.819) pairs.Add((d, a, b));
                    }
                pairs.Sort((x, y) => y.dot.CompareTo(x.dot)); var used = new HashSet<int>();
                foreach (var (_, a, b) in pairs) if (used.Add(a)) { if (!used.Add(b)) { used.Remove(a); continue; } next[l[a]] = l[b]; next[l[b]] = l[a]; }
            }
            var lines = new List<Line>(); var done = new HashSet<int>();
            for (int i = 0; i < pieces.Count; i++)
            {
                if (done.Contains(i) || pieces[i].Points.Count < 2 || pieces[i].Heights == null) continue;
                // Back to the first piece of the road, then along it.
                int at = i; bool start = true; var seen = new HashSet<int> { i };
                while (next.TryGetValue((at, start), out var from) && seen.Add(from.Item1)) { at = from.Item1; start = !from.Item2; }
                var line = new Line { Rank = RankOf(pieces[at].Raw.Tags) }; double s0 = 0; bool forward = start;
                for (; ; )
                {
                    if (!done.Add(at)) break;
                    var p = pieces[at]; int n = p.Points.Count;
                    for (int k = 0; k < n; k++)
                    {
                        int j = forward ? k : n - 1 - k; double s = s0 + math.abs(p.S[j] - p.S[forward ? 0 : n - 1]); bool joint = k == 0 && line.S.Count > 0;
                        if (joint) { line.Joint[line.Joint.Count - 1] = true; line.Bridge[line.Bridge.Count - 1] |= p.Bridge[j]; continue; }
                        if (line.S.Count > 0 && s <= line.S[line.S.Count - 1] + 1e-3) continue;
                        line.S.Add(s); line.H.Add(p.Heights[j]); line.P.Add(p.Points[j]); line.Of.Add(p); line.Bridge.Add(p.Bridge != null && p.Bridge[j]); line.Joint.Add(false); line.Hidden.Add(p.Covered != null && p.Covered[j]);
                    }
                    s0 = line.S[line.S.Count - 1];
                    if (!next.TryGetValue((at, !forward), out var to)) break;
                    at = to.Item1; forward = to.Item2;
                }
                if (line.S.Count > 1) lines.Add(line);
            }
            return lines;
            static Place Of2(NetPiece p, NetPiece q) => p.Tunnel != TunnelKind.None || q.Tunnel != TunnelKind.None ? Place.Tunnel : Bridges.IsBridgeTag(p.Raw.Tags) || Bridges.IsBridgeTag(q.Raw.Tags) ? Place.Bridge : Place.Joint;
        }

        /// <summary>Every fault among the pieces of a network; <paramref name="ground"/> (optional) the natural ground, to tell a steep hill from a wrong height.</summary>
        public static List<Fault> Check(IReadOnlyList<NetPiece> pieces, Func<double2, double> ground = null)
        {
            var faults = new List<Fault>(); var lines = Lines(pieces, faults);
            foreach (var l in lines) Along(l, faults, ground);
            foreach (var p in pieces)
                if (p.Bank != null)
                {
                    int worst = -1; for (int i = 0; i < p.Bank.Length; i++) if (math.abs(p.Bank[i]) > MaxCross && (worst < 0 || math.abs(p.Bank[i]) > math.abs(p.Bank[worst]))) worst = i;
                    if (worst >= 0) faults.Add(new Fault { Law = Law.Level, Rank = RankOf(p.Raw.Tags), Place = PlaceOf(p, worst), Way = p.Way, At = p.Points[worst], Value = math.abs(p.Bank[worst]), Limit = MaxCross });
                }
            Beside(lines, faults); Under(pieces, faults); Abreast(pieces, faults);
            return faults;
        }

        static Place PlaceOf(NetPiece p, int i) => p.Tunnel != TunnelKind.None ? Place.Tunnel : p.Bridge != null && p.Bridge[i] ? Place.Bridge : Place.Plain;

        /// <summary>Slope and change of slope, every 5 m along a road; a run over the limit is one fault, at its worst.</summary>
        static void Along(Line l, List<Fault> faults, Func<double2, double> ground)
        {
            int first = faults.Count;
            double end = l.S[l.S.Count - 1]; const double step = 5; double len = math.min(Window, end); if (len < 4) return;
            Run slope = default, turn = default; double maxS = MaxSlope(l.Rank), maxB = MaxBreak(l.Rank);
            for (double s = 0; s + len <= end + 1e-6; s += step)
            {
                double g = (l.At(s + len, l.H) - l.At(s, l.H)) / len; bool hidden = l.Hidden[l.Index(s)] && l.Hidden[l.Index(s + len)];
                slope.Feed(l, Law.Slope, hidden ? 0 : math.abs(g), maxS, s, s + len, step, faults);
                if (s + 2 * len <= end + 1e-6)
                {
                    double g2 = (l.At(s + 2 * len, l.H) - l.At(s + len, l.H)) / len; turn.Feed(l, Law.Break, hidden ? 0 : math.abs(g2 - g), maxB, s, s + 2 * len, step, faults);
                }
            }
            slope.Close(l, Law.Slope, maxS, faults); turn.Close(l, Law.Break, maxB, faults);
            for (int i = first; i < faults.Count; i++)
            {
                var f = faults[i]; f.Ground = double.NaN;
                if (ground != null && f.Law == Law.Slope) { var a = l.Point(f.From); var b = l.Point(f.From + len); f.Ground = math.abs(ground(b) - ground(a)) / len; }
                faults[i] = f;
            }
        }

        struct Run
        {
            double worst, from, to, length; bool open;
            public void Feed(Line l, Law law, double v, double limit, double s0, double s1, double step, List<Fault> faults)
            {
                if (v <= limit) { Close(l, law, limit, faults); return; }
                if (!open) { open = true; worst = 0; length = 0; }
                length += step; if (v > worst) { worst = v; from = s0; to = s1; }
            }
            public void Close(Line l, Law law, double limit, List<Fault> faults)
            {
                if (!open) return; open = false; double mid = (from + to) / 2; int i = l.Index(mid);
                faults.Add(new Fault { Law = law, Rank = l.Rank, Place = l.PlaceAt(from, to), Way = l.Of[i].Way, At = l.Point(mid), Value = worst, Limit = limit, Length = length, From = from });
            }
        }

        static bool OneWay(NetPiece p) => RoadGraph.OnewayOf(p.Raw) != 0;

        /// <summary>The two carriageways of one road: the same slope, neither over the other; on one bridge or in one tube at one height.</summary>
        static void Beside(List<Line> lines, List<Fault> faults)
        {
            const double cell = 40; var near = new Dictionary<(int, int), List<(int line, int k)>>();
            for (int li = 0; li < lines.Count; li++)
            {
                var l = lines[li]; if (l.Rank > Rank.County) continue;
                for (int k = 0; k + 1 < l.S.Count; k++) if (OneWay(l.Of[k])) { var m = (l.P[k] + l.P[k + 1]) / 2; var c = ((int)math.floor(m.x / cell), (int)math.floor(m.y / cell)); if (!near.TryGetValue(c, out var x)) near[c] = x = new List<(int, int)>(); x.Add((li, k)); }
            }
            // The other carriageway's height beside a point: opposite traffic, the same road; NaN when there is none.
            (int line, double gap, double h) Other(int li, double2 p, double2 dir, NetPiece of)
            {
                int best = -1; double bd = TwinReach, bh = double.NaN; var c = ((int)math.floor(p.x / cell), (int)math.floor(p.y / cell));
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                        if (near.TryGetValue((c.Item1 + i, c.Item2 + j), out var x)) foreach (var (o, k) in x)
                            {
                                var l = lines[o]; if (o == li || !RoadNetwork.PairedWays(of.Raw.Tags, l.Of[k].Raw.Tags)) continue;
                                var a = l.P[k]; var ab = l.P[k + 1] - a; double t = math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)); if (t < -0.01 || t > 1.01) continue;
                                double d = math.distance(p, a + ab * t); if (d >= bd || math.abs(math.dot(math.normalizesafe(ab), dir)) < 0.94) continue;
                                bd = d; best = o; bh = math.lerp(l.H[k], l.H[k + 1], t);
                            }
                return (best, bd, bh);
            }
            for (int li = 0; li < lines.Count; li++)
            {
                var l = lines[li]; if (l.Rank > Rank.County) continue; double end = l.S[l.S.Count - 1]; Run twin = default, plane = default;
                for (double s = 0; s + Window <= end; s += 5)
                {
                    int i = l.Index(s), j = l.Index(s + Window); if (!OneWay(l.Of[i]) || !OneWay(l.Of[j]) || l.Hidden[i] || l.Hidden[j]) { twin.Close(l, Law.Twin, TwinSlope, faults); plane.Close(l, Law.OnePlane, PlaneGap, faults); continue; }
                    var p0 = l.Point(s); var p1 = l.Point(s + Window); var dir = math.normalizesafe(p1 - p0); var of = l.Of[i];
                    var a = Other(li, p0, dir, of); var b = Other(li, p1, dir, of);
                    if (a.line < 0 || b.line != a.line || a.line < li) { twin.Close(l, Law.Twin, TwinSlope, faults); plane.Close(l, Law.OnePlane, PlaneGap, faults); continue; }   // each pair once
                    double h0 = l.At(s, l.H) - a.h, h1 = l.At(s + Window, l.H) - b.h;
                    twin.Feed(l, Law.Twin, math.abs(h1 - h0) / Window, TwinSlope, s, s + Window, 5, faults);
                    bool one = a.gap < OneDeck && l.Bridge[i] && l.Bridge[j]; plane.Feed(l, Law.OnePlane, one ? math.abs(h0) : 0, PlaneGap, s, s + Window, 5, faults);
                }
                twin.Close(l, Law.Twin, TwinSlope, faults); plane.Close(l, Law.OnePlane, PlaneGap, faults);
            }
        }

        /// <summary>
        /// Two roads whose carriageways overlap and that go the same way (or opposite) are one surface: <see cref="MaxAbreast"/> at most between them (owner, Oslo 2026-12-27: the car sank up to 1.5 m into the upper one). Over
        /// <see cref="RoadConstants.PassOver"/> one passes over the other. Counted once per stretch, for the lesser road.
        /// </summary>
        static void Abreast(IReadOnlyList<NetPiece> pieces, List<Fault> faults)
        {
            const double cell = 32; var near = new Dictionary<(int, int), List<(int p, int k)>>();
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i]; if (p.Tunnel != TunnelKind.None || p.Heights == null) continue;
                for (int k = 0; k + 1 < p.Points.Count; k++)
                {
                    double2 lo = math.min(p.Points[k], p.Points[k + 1]) - 12, hi = math.max(p.Points[k], p.Points[k + 1]) + 12;
                    for (int x = (int)math.floor(lo.x / cell); x <= (int)math.floor(hi.x / cell); x++) for (int y = (int)math.floor(lo.y / cell); y <= (int)math.floor(hi.y / cell); y++) { if (!near.TryGetValue((x, y), out var l)) near[(x, y)] = l = new List<(int, int)>(); l.Add((i, k)); }
                }
            }
            foreach (var p in pieces)
            {
                if (p.Tunnel != TunnelKind.None || p.Heights == null) continue; int n = p.Points.Count; Fault worst = default; double since = 0;
                void Close(double s) { if (worst.Value > 0) { worst.Length = math.max(5, s - since); faults.Add(worst); } worst = default; }
                for (int i = 0; i < n; i++)
                {
                    double off = 0; NetPiece by = null; var at = p.Points[i]; var dir = math.normalizesafe(p.Points[math.min(n - 1, i + 1)] - p.Points[math.max(0, i - 1)]);
                    if (near.TryGetValue(((int)math.floor(at.x / cell), (int)math.floor(at.y / cell)), out var l))
                        foreach (var (qi, k) in l)
                        {
                            var q = pieces[qi]; if (!RoadNetwork.Abreast(p, at, dir, q, k, out double t, out _)) continue;
                            double d = math.abs(p.Heights[i] - math.lerp(q.Heights[k], q.Heights[k + 1], t)); if (d > off && d < RoadConstants.PassOver) { off = d; by = q; }
                        }
                    if (off <= MaxAbreast) { Close(p.S[i]); continue; }
                    if (worst.Value <= 0) since = p.S[i];
                    if (off > worst.Value) worst = new Fault { Law = Law.Abreast, Rank = RankOf(p.Raw.Tags), Place = PlaceOf(p, i) == Place.Bridge || by.Bridge != null && by.Bridge[0] ? Place.Bridge : Place.Plain, Way = p.Way, Other = by.Way, At = at, Value = off, Limit = MaxAbreast, Ground = double.NaN };
                }
                Close(p.S[n - 1]);
            }
        }

        /// <summary>A deck over another road: its underside at least <see cref="Room"/> over the road (roads that share a node there meet; tubes are on their own level).</summary>
        static void Under(IReadOnlyList<NetPiece> pieces, List<Fault> faults)
        {
            const double cell = 40; var near = new Dictionary<(int, int), List<(int p, int k)>>();
            void Cells(double2 a, double2 b, Action<(int, int)> use) { for (int x = (int)math.floor(math.min(a.x, b.x) / cell); x <= (int)math.floor(math.max(a.x, b.x) / cell); x++) for (int y = (int)math.floor(math.min(a.y, b.y) / cell); y <= (int)math.floor(math.max(a.y, b.y) / cell); y++) use((x, y)); }
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i]; if (p.Tunnel != TunnelKind.None || p.Heights == null) continue; int at = i;
                for (int k = 0; k + 1 < p.Points.Count; k++) if (!(p.Bridge[k] && p.Bridge[k + 1])) { int kk = k; Cells(p.Points[k], p.Points[k + 1], c => { if (!near.TryGetValue(c, out var l)) near[c] = l = new List<(int, int)>(); l.Add((at, kk)); }); }
            }
            var said = new HashSet<(long, long)>();
            foreach (var d in pieces)
            {
                if (d.Bridge == null || d.Heights == null || d.Tunnel != TunnelKind.None) continue; var nodes = new HashSet<long>(LongKeys.Comparer); foreach (var n in d.Raw.Nodes) nodes.Add(RoadGraph.NodeKey(n));
                for (int k = 0; k + 1 < d.Points.Count; k++)
                {
                    if (!(d.Bridge[k] && d.Bridge[k + 1])) continue; var a = d.Points[k]; var u = d.Points[k + 1] - a; int kk = k;
                    Cells(a, d.Points[k + 1], c =>
                    {
                        if (!near.TryGetValue(c, out var l)) return;
                        foreach (var (qi, m) in l)
                        {
                            var q = pieces[qi]; if (q.Way == d.Way || said.Contains((d.Way, q.Way))) continue; var b = q.Points[m]; var v = q.Points[m + 1] - b; double den = u.x * v.y - u.y * v.x; if (math.abs(den) < 1e-9) continue;
                            var w = b - a; double t = (w.x * v.y - w.y * v.x) / den, r = (w.x * u.y - w.y * u.x) / den; if (t < 0 || t > 1 || r < 0 || r > 1) continue;
                            bool meets = false; foreach (var n in q.Raw.Nodes) if (nodes.Contains(RoadGraph.NodeKey(n))) { meets = true; break; }
                            if (meets) continue;
                            double room = math.lerp(d.Heights[kk], d.Heights[kk + 1], t) - RoadConstants.DeckThickness - math.lerp(q.Heights[m], q.Heights[m + 1], r); if (room >= Room - 0.05) continue;
                            said.Add((d.Way, q.Way)); faults.Add(new Fault { Law = Law.Clearance, Rank = RankOf(d.Raw.Tags), Place = Place.Bridge, Way = d.Way, Other = q.Way, At = a + u * t, Value = room, Limit = Room });
                        }
                    });
                }
            }
        }
    }
}
