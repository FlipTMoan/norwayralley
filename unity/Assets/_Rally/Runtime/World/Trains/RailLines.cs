using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The railway tracks the timetable's trains use (bake/bake_rail_lines.py, from OSM; heights from Kartverket's DTM 10): links between switches in EPSG:25833, within 1.2 m
    /// of OSM's line, with their heights, bridges, tunnels and level crossings, and the ways a train may go on. A <b>state</b> is link * 2 + direction (1: with the link's points).
    /// The game draws the railways from OSM's own tiles; this table says which of them carry trains, how high they lie, and where a train goes. Pure but for <see cref="Load"/>.
    /// </summary>
    public sealed class RailLines
    {
        public const byte Ground = 0, Bridge = 1, Tunnel = 2;
        public struct Link { public int First, Count, Span0, Spans, Cross0, Crosses, Knot0, Knots; public float Length; public bool Siding, Electric; public double2 Lo, Hi; }
        public struct Span { public byte Kind; public float From, To; }
        public struct Crossing { public float S; public int Site; public int Link; }

        const double Q = 0.25;
        public readonly Link[] Links;
        public readonly Span[] Spans;
        public readonly Crossing[] Crossings;
        /// <summary>Level crossings by place: what OSM says stands there (0 not known, 1 nothing, 2 lamps, 3 half barriers, 4 full barriers) and where (the middle of its nodes).</summary>
        public readonly byte[] SiteKind; public readonly double2[] SiteAt;
        /// <summary>Per station of the timetable its tracks: (link, metres along it).</summary>
        public readonly (int link, float s)[][] Places;
        readonly int[] pe, pn; readonly float[] ps, ks, kz;
        readonly int[] wayAt, ways;

        /// <summary>
        /// Buildings (OSM way ids) that stand on a train's track where the track is the surer of the two: not drawn (Buildings). 949820484: a 31 m² garage by Bergensbanen near Dale
        /// (60.59375, 5.81797), 4.3 m of a mapped railway bridge run through it. Left standing, their track is drawn too coarsely to say who is wrong: the house 1041647867 on Randsfjordbanen
        /// (60.09407, 10.12733: 0.2 m from the track's middle, a point every 70 m) and the hall 1185580162 at Sarpsborg (59.28186, 11.12748: a corner of it). Station roofs and snow sheds stay.
        /// </summary>
        public static readonly HashSet<long> HousesInTheWay = new HashSet<long> { 949820484 };

        static RailLines data; static bool tried;
        /// <summary>The game's table; null when it is missing.</summary>
        public static RailLines Data
        {
            get
            {
                if (data != null || tried) return data;
                tried = true;
                var a = Resources.Load<TextAsset>("Trains/Lines"); var t = Resources.Load<TextAsset>("Trains/Timetable");
                if (a == null || t == null) return null;
                data = new RailLines(a.bytes, t.bytes);
                Resources.UnloadAsset(a); Resources.UnloadAsset(t);   // read: the files need not stay in memory
                return data;
            }
        }
        /// <summary>The table the drawn tracks follow (Roads/RailTracks sets it with the game's world); null: none.</summary>
        public static RailLines InUse;

        /// <summary>A train's track lies under a place in the open, or less than <paramref name="clear"/> m from its sleepers: no fence, stone or pole there.</summary>
        public static bool OnBed(double2 p, double clear) => InUse != null && InUse.Nearest(p, default, 1.3 + clear, out int link, out float s, out _) && InUse.KindAt(link, s) != Tunnel;

        /// <summary>The timetable read with it.</summary>
        public readonly TrainTable Table;

        internal sealed class Reader
        {
            public readonly byte[] B; public int I;
            public Reader(byte[] b, string magic) { B = b; for (int k = 0; k < 4; k++) if (b[k] != magic[k]) throw new FormatException(magic); if (b[4] != 1) throw new FormatException(magic + " version"); I = 5; }
            public int U() { int s = 0, v = 0; for (; ; ) { int c = B[I++]; v |= (c & 127) << s; s += 7; if (c < 128) return v; } }
            public int Z() { int v = U(); return (v & 1) != 0 ? -((v + 1) >> 1) : v >> 1; }
            public string Text() { int n = U(); var s = System.Text.Encoding.UTF8.GetString(B, I, n); I += n; return s; }
        }

        public RailLines(byte[] bytes, byte[] timetable)
        {
            Table = new TrainTable(timetable);
            var r = new Reader(bytes, "GRLN");
            Links = new Link[r.U()];
            var e = new List<int>(60000); var n = new List<int>(60000); var spans = new List<Span>(); var cross = new List<Crossing>(); var knotS = new List<float>(20000); var knotZ = new List<float>(20000);
            int le = 0, ln = 0;
            for (int i = 0; i < Links.Length; i++)
            {
                ref var l = ref Links[i];
                l.First = e.Count;
                le += r.Z(); ln += r.Z(); l.Count = r.U(); e.Add(le); n.Add(ln);
                double x = le, y = ln; double2 d = new double2(r.Z(), r.Z()); x += d.x; y += d.y; Add(x, y); d = math.normalize(d);
                for (int k = 2; k < l.Count; k++)
                {
                    double f = r.U() * (k == l.Count - 1 ? 1 : 8), g = r.Z(); var s = d * f + new double2(-d.y, d.x) * g;
                    x += s.x; y += s.y; Add(x, y); d = math.normalizesafe(s, d);
                }
                void Add(double ax, double ay) { e.Add((int)math.round(ax * 16)); n.Add((int)math.round(ay * 16)); }
                e[l.First] = le * 16; n[l.First] = ln * 16;   // kept in 1/16 of the step: the reader's rounding never shows
                l.Lo = new double2(double.MaxValue); l.Hi = new double2(double.MinValue); double2 was = default; float len = 0;
                for (int k = l.First; k < e.Count; k++) { var p = new double2(e[k], n[k]) * (Q / 16); if (k > l.First) len += (float)math.distance(p, was); was = p; l.Lo = math.min(l.Lo, p); l.Hi = math.max(l.Hi, p); }
                l.Length = len;
                int flags = r.U(); l.Siding = (flags & 1) != 0; l.Electric = (flags & 2) != 0;
                l.Span0 = spans.Count; l.Spans = r.U(); float at = 0;
                for (int k = 0; k < l.Spans; k++) { byte kind = (byte)r.U(); float a = at + r.U(); at = a + r.U(); spans.Add(new Span { Kind = kind, From = a, To = at }); }
                l.Cross0 = cross.Count; l.Crosses = r.U(); at = 0;
                for (int k = 0; k < l.Crosses; k++) { at += r.U(); cross.Add(new Crossing { S = at, Site = r.U(), Link = i }); }
                int parts = r.U(), part = 0, z = 0; l.Knot0 = knotS.Count;
                for (int k = 0; k == 0 || part < parts; k++) { part += r.U(); z += r.Z(); knotS.Add(len * part / parts); knotZ.Add(z * 0.1f); }
                l.Knots = knotS.Count - l.Knot0;
            }
            pe = e.ToArray(); pn = n.ToArray(); ps = new float[pe.Length]; Spans = spans.ToArray(); Crossings = cross.ToArray(); ks = knotS.ToArray(); kz = knotZ.ToArray();
            foreach (var l in Links) for (int k = 1; k < l.Count; k++) ps[l.First + k] = ps[l.First + k - 1] + (float)math.distance(Point(l.First + k), Point(l.First + k - 1));
            SiteKind = new byte[r.U()]; for (int i = 0; i < SiteKind.Length; i++) SiteKind[i] = (byte)r.U();
            SiteAt = new double2[SiteKind.Length]; var nodes = new int[SiteKind.Length];
            foreach (var c in Crossings) { SiteAt[c.Site] += At(c.Link, c.S, out _); nodes[c.Site]++; }
            for (int i = 0; i < SiteAt.Length; i++) SiteAt[i] /= math.max(1, nodes[i]);
            wayAt = new int[Links.Length * 2 + 1]; var w = new List<int>(6000);
            for (int i = 0; i < Links.Length * 2; i++) { wayAt[i] = w.Count; int m = r.U(); for (int k = 0; k < m; k++) { int v = r.U(); int d = v >> 1; d = (d & 1) != 0 ? -((d + 1) >> 1) : d >> 1; w.Add((i / 2 + d) * 2 + (v & 1)); } }
            wayAt[Links.Length * 2] = w.Count; ways = w.ToArray();
            Places = new (int, float)[Table.Stations.Length][];
            for (int i = 0; i < Places.Length; i++) { var p = new (int, float)[r.U()]; int link = 0; for (int k = 0; k < p.Length; k++) { link += r.Z(); p[k] = (link, r.U()); } Places[i] = p; }
            Table.ReadWays(this, r);
            if (r.I != bytes.Length) throw new FormatException("GRLN length");
        }

        double2 Point(int i) => new double2(pe[i], pn[i]) * (Q / 16);
        public int WaysOn(int state) => wayAt[state + 1] - wayAt[state];
        public int WayOn(int state, int k) => ways[wayAt[state] + k];

        /// <summary>The link's points (tests, drawing).</summary>
        public double2 PointOf(int link, int k, out float s) { int i = Links[link].First + k; s = ps[i]; return Point(i); }

        /// <summary>The place <paramref name="s"/> metres along a link and its direction there (unit, with the points).</summary>
        public double2 At(int link, float s, out double2 dir)
        {
            ref var l = ref Links[link];
            int lo = l.First, hi = l.First + l.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (ps[m] <= s) lo = m; else hi = m; }
            var a = Point(lo); var b = Point(hi); float d = ps[hi] - ps[lo];
            dir = math.normalizesafe(b - a, new double2(0, 1));
            return a + dir * (s - ps[lo]);   // straight on past the ends
        }

        /// <summary>The rail bed's height over the sea (m).</summary>
        public float Height(int link, float s)
        {
            ref var l = ref Links[link];
            int lo = l.Knot0, hi = l.Knot0 + l.Knots - 1;
            if (s <= ks[lo] || hi == lo) return kz[lo];
            if (s >= ks[hi]) return kz[hi];
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (ks[m] <= s) lo = m; else hi = m; }
            return math.lerp(kz[lo], kz[hi], (s - ks[lo]) / math.max(1e-3f, ks[hi] - ks[lo]));
        }

        /// <summary>On the ground, on a bridge or in a tunnel there.</summary>
        public byte KindAt(int link, float s)
        {
            ref var l = ref Links[link];
            for (int k = l.Span0; k < l.Span0 + l.Spans; k++) if (s >= Spans[k].From && s <= Spans[k].To) return Spans[k].Kind;
            return Ground;
        }

        // ---- which of the tracks near a place: links by 256 m cells -------------------------------------------------------------------

        const double Cell = 256; const int Off = 1 << 14;
        // Packed (0.3 MB; a list for every cell took 2.9): the cells in order, where each one's runs begin, and the runs: the first segment's first point * 64 + how many more follow.
        uint[] cells; int[] runAt; int[] runs;
        static uint Key(int x, int y) => (uint)(x + Off) << 16 | (uint)(y + Off);

        void Index()
        {
            var all = new List<ulong>(90000);
            foreach (var l in Links)
                for (int a = l.First; a + 1 < l.First + l.Count; a++)
                {
                    // every cell within 2 m of the segment, by the boxes of pieces of it (a cell it only cuts a corner of counts too)
                    double2 p = Point(a), q = Point(a + 1); int n = (int)(math.distance(p, q) / 64) + 1;
                    for (int j = 0; j < n; j++)
                    {
                        double2 c = math.lerp(p, q, (double)j / n), f = math.lerp(p, q, (j + 1.0) / n), lo = math.min(c, f) - 2, hi = math.max(c, f) + 2;
                        for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                            for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++) all.Add((ulong)Key(x, y) << 32 | (uint)a);
                    }
                }
            all.Sort();
            var keys = new List<uint>(20000); var at = new List<int>(20000); var run = new List<int>(30000); int was = -9;
            foreach (ulong v in all)
            {
                uint key = (uint)(v >> 32); int a = (int)(uint)v;
                if (keys.Count == 0 || keys[keys.Count - 1] != key) { keys.Add(key); at.Add(run.Count); was = -9; }
                if (a == was) continue;
                if (a == was + 1 && (run[run.Count - 1] & 63) < 63) run[run.Count - 1]++; else run.Add(a << 6);
                was = a;
            }
            at.Add(run.Count); runAt = at.ToArray(); runs = run.ToArray(); cells = keys.ToArray();
        }

        int LinkOf(int point)
        {
            int lo = 0, hi = Links.Length;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (Links[m].First <= point) lo = m; else hi = m; }
            return lo;
        }

        /// <summary>The nearest track within <paramref name="reach"/> m that runs along <paramref name="dir"/> (either way; zero: any).</summary>
        public bool Nearest(double2 p, double2 dir, double reach, out int link, out float s, out double off)
        {
            if (cells == null) Index();
            int best = -1; s = 0; off = reach;
            int x0 = (int)math.floor((p.x - reach) / Cell), x1 = (int)math.floor((p.x + reach) / Cell), y0 = (int)math.floor((p.y - reach) / Cell), y1 = (int)math.floor((p.y + reach) / Cell);
            for (int x = x0; x <= x1; x++)
                for (int y = y0; y <= y1; y++)
                {
                    int c = Array.BinarySearch(cells, Key(x, y)); if (c < 0) continue;
                    for (int k = runAt[c]; k < runAt[c + 1]; k++) for (int i = runs[k] >> 6, end = i + (runs[k] & 63); i <= end; i++)
                    {
                        double2 a = Point(i), d = Point(i + 1) - a; double l2 = math.lengthsq(d); if (l2 < 1e-9) continue;
                        double t = math.saturate(math.dot(p - a, d) / l2), o = math.distance(p, a + d * t);
                        if (o >= off || math.lengthsq(dir) > 0.5 && math.abs(math.dot(d, dir)) < 0.94 * math.sqrt(l2)) continue;
                        off = o; best = i; s = ps[i] + (float)(t * math.sqrt(l2));
                    }
                }
            link = best < 0 ? -1 : LinkOf(best);
            return best >= 0;
        }

        /// <summary>Do trains of the timetable run on this OSM track? (most of its length, or 45 m of it, lies on a link of the table)</summary>
        public bool Carries(List<Utm33> nodes)
        {
            if (nodes == null || nodes.Count < 2) return false;
            double on = 0, all = 0;
            for (int i = 0; i + 1 < nodes.Count; i++)
            {
                double2 a = new double2(nodes[i].E, nodes[i].N), b = new double2(nodes[i + 1].E, nodes[i + 1].N); double len = math.distance(a, b); if (len < 0.01) continue;
                all += len; if (Nearest((a + b) * 0.5, (b - a) / len, Near, out _, out _, out _)) on += len;
            }
            return on > all * 0.5 || on > 45;   // (a way that only leaves a train's track at a switch runs along it for less)
        }

        /// <summary>A point of OSM's track lies within this of its link (the table's points are within 1.2 m of OSM's; two tracks lie 4 m and more apart).</summary>
        public const double Near = 1.9;
    }
}
