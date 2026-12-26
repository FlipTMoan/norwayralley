using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>What carries a large bridge. Portal: Gamle Bybro's timber deck between its two red gates.</summary>
    public enum BridgeKind : byte { Suspension, CableStayed, Box, Arch, Truss, Portal }

    /// <summary>
    /// One large bridge (bake/gen_bridges.py from NVDB 60 "Bru" and OSM): its axis (EPSG:25833, west to east), the road's surveyed height along
    /// it (a uniform cubic B-spline), the stations of the towers or main piers and of the approach piers.
    /// </summary>
    public sealed class BridgeSpec
    {
        public readonly string Name, Src;
        public readonly BridgeKind Kind;
        /// <summary>Suspension: 1 A-shaped towers, 2 a stiffening truss. Cable-stayed: 1 A-shaped pylons. Box: 1 twin-legged main piers (Tromsø).
        /// Arch: 0 under the deck, 1 half through, 2 the deck hangs in it; + 4 a trussed rib, + 8 crossing hangers (network arch), + 16 one rib
        /// between two carriageways. Truss: 1 the road runs through it, 0 on top of it. + 32 on any: it floats, pontoons for piers. + 256 on any: the road stays as graded (too few surveyed heights, or no room for the roads up to it).
        /// + 512, + 1024: its first or last end keeps the graded height, the survey begins further out.</summary>
        public readonly int Form;
        /// <summary>Main span, half the structure's width, the gap between two carriageways' axes (0: one deck), the axis' length (m).</summary>
        public readonly float Span, Half, Sep, Length;
        public readonly double2 Origin;
        public readonly float2[] Axis;
        readonly float[] at;
        readonly float step;
        readonly float[] z;
        /// <summary>Stations of the towers / main piers / springings, and of the approach piers.</summary>
        public readonly float[] Supports, Piers;
        /// <summary>Tower tops (one per support) or the arch's crown, m a.s.l.</summary>
        public readonly float[] Tops;
        public readonly uint Colour;
        public readonly double2 Min, Max;

        public BridgeSpec(string name, BridgeKind kind, int form, float span, float half, float sep, double2 origin, float[] xy, float step, float[] z, float[] supports, float[] tops, float[] piers, uint colour, string src)
        {
            Name = name; Kind = kind; Form = form; Span = span; Half = half; Sep = sep; Origin = origin; this.step = step; this.z = z; Supports = supports; Tops = tops;
            Piers = piers ?? new float[0]; Colour = colour; Src = src;
            Axis = new float2[xy.Length / 2]; at = new float[Axis.Length];
            float2 lo = float.MaxValue, hi = float.MinValue;
            for (int i = 0; i < Axis.Length; i++)
            {
                Axis[i] = new float2(xy[2 * i], xy[2 * i + 1]);
                if (i > 0) at[i] = at[i - 1] + math.distance(Axis[i], Axis[i - 1]);
                lo = math.min(lo, Axis[i]); hi = math.max(hi, Axis[i]);
            }
            Length = at[at.Length - 1]; Min = origin + lo; Max = origin + hi;
        }

        /// <summary>The surveyed road height at station <paramref name="s"/> (held level past the ends).</summary>
        public float RoadY(float s)
        {
            int n = z.Length - 3; float u = math.clamp(s / step, 0, n - 1e-4f); int k = (int)u; float t = u - k, q = 1 - t;
            return (z[k] * q * q * q + z[k + 1] * (3 * t * t * t - 6 * t * t + 4) + z[k + 2] * (-3 * t * t * t + 3 * t * t + 3 * t + 1) + z[k + 3] * t * t * t) / 6;
        }

        /// <summary>The axis at station <paramref name="s"/> (metres from <see cref="Origin"/>; straight on past the ends) and its direction.</summary>
        public float2 At(float s, out float2 dir)
        {
            int i = 0; while (i + 2 < at.Length && s > at[i + 1]) i++;
            dir = math.normalize(Axis[i + 1] - Axis[i]);
            return Axis[i] + dir * (s - at[i]);
        }

        /// <summary>The station of <paramref name="p"/> (EPSG:25833) and its distance from the axis (past an end: of the end segment carried on).</summary>
        public float Station(double2 p, out float off)
        {
            var q = (float2)(p - Origin); off = float.MaxValue; float best = 0;
            for (int i = 0; i + 1 < Axis.Length; i++)
            {
                float l = at[i + 1] - at[i]; if (l < 1e-3f) continue;
                var u = (Axis[i + 1] - Axis[i]) / l; float t = math.dot(q - Axis[i], u);
                if (i > 0) t = math.max(0, t);
                if (i + 2 < Axis.Length) t = math.min(l, t);
                float d = math.distance(q, Axis[i] + u * t);
                if (d < off) { off = d; best = at[i] + t; }
            }
            return best;
        }
    }

    /// <summary>
    /// Norway's large bridges with a superstructure of their own (<see cref="BridgeShapes"/>) and the road's real vertical curve on them
    /// (<see cref="Crown"/>, asked by the network fit's deck grading: the car's ground, the ribbon and the drawn structure all take it from there).
    /// </summary>
    public static partial class BridgeTable
    {
        /// <summary>A/B switch for previews and tests: false grades and draws every deck as before 2026-12-24.</summary>
        public static bool On = true;

        /// <summary>A graded deck belongs to a bridge of the table when its points lie within this (m) of the axis (half <see cref="BridgeSpec.Sep"/> more).</summary>
        public const float AxisReach = 9;
        const double Cell = 2000;
        static Dictionary<(int, int), List<BridgeSpec>> cells;

        static List<BridgeSpec> Near(double2 p)
        {
            if (cells == null)
            {
                var c = new Dictionary<(int, int), List<BridgeSpec>>();
                foreach (var b in All)
                    for (int x = (int)math.floor((b.Min.x - 50) / Cell); x <= (int)math.floor((b.Max.x + 50) / Cell); x++)
                        for (int y = (int)math.floor((b.Min.y - 50) / Cell); y <= (int)math.floor((b.Max.y + 50) / Cell); y++)
                        { if (!c.TryGetValue((x, y), out var l)) c[(x, y)] = l = new List<BridgeSpec>(); l.Add(b); }
                cells = c;
            }
            return cells.TryGetValue(((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var r) ? r : null;
        }

        /// <summary>
        /// The bridge a deck line runs on: most of its points on the axis, or most of the axis under it (a chain of decks that goes on past the
        /// bridge: Svinesund's approaches, 2026-12-24); null for an ordinary bridge (or a slip road's deck beside a large one).
        /// </summary>
        public static BridgeSpec Of(IReadOnlyList<double2> pts) => Of(pts, out _, out _);

        /// <param name="i0">the first and <paramref name="i1"/> the last of the points on the bridge</param>
        public static BridgeSpec Of(IReadOnlyList<double2> pts, out int i0, out int i1)
        {
            i0 = 0; i1 = pts.Count - 1;
            if (!On || pts.Count < 2) return null;
            var l = new List<BridgeSpec>();
            for (int k = 0; k <= 4; k++) { var at = Near(pts[(pts.Count - 1) * k / 4]); if (at != null) foreach (var b in at) if (!l.Contains(b)) l.Add(b); }
            BridgeSpec best = null; float bestOff = float.MaxValue;
            foreach (var b in l)
            {
                int on = 0, first = -1, last = -1; float sum = 0, lo = float.MaxValue, hi = float.MinValue;
                for (int i = 0; i < pts.Count; i++)
                {
                    float s = b.Station(pts[i], out float off); off = math.abs(off - b.Sep / 2);
                    if (off > AxisReach || s < -2 || s > b.Length + 2) continue;
                    if (first < 0) first = i;
                    last = i; on++; sum += off; lo = math.min(lo, s); hi = math.max(hi, s);
                }
                if (on < 2 || hi - lo <= 8 || on < 0.8f * pts.Count && hi - lo < 0.8f * b.Length) continue;
                if (sum / on < bestOff) { bestOff = sum / on; best = b; i0 = first; i1 = last; }
            }
            return best;
        }

        /// <summary>
        /// The large bridge whose structure carries this deck beside its own lanes: most of it runs parallel to the axis in one stretch, within 6 m of the edge (the walkway
        /// with a service road on Varoddbrua sør, graded on its own 1 to 2 m under the lanes, the girder standing over it). Null for a slip road, which leaves the axis.
        /// </summary>
        static BridgeSpec Beside(IReadOnlyList<double2> pts, out int i0, out int i1)
        {
            i0 = 0; i1 = pts.Count - 1; if (!On || pts.Count < 3) return null;
            var l = Near(pts[pts.Count / 2]); BridgeSpec best = null; float bestOff = float.MaxValue;
            if (l != null) foreach (var b in l)
            {
                float lo = float.MaxValue; int first = -1, last = -1, on = 0; var offs = new float[pts.Count];
                for (int i = 0; i < pts.Count; i++) { float s = b.Station(pts[i], out offs[i]); if (s < -2 || s > b.Length + 2) offs[i] = float.MaxValue; lo = math.min(lo, offs[i]); }
                for (int i = 0; i < pts.Count; i++) if (offs[i] < lo + 2) { if (first < 0) first = i; last = i; on++; }
                if (lo < b.Half + b.Sep / 2 + 6 && on == last - first + 1 && on > 0.6f * pts.Count && lo < bestOff) { best = b; bestOff = lo; i0 = first; i1 = last; }
            }
            return best;
        }

        /// <summary>Metres of run per metre of difference where a deck's pinned end leaves the surveyed curve (<see cref="Crown"/>).</summary>
        public const float EndRun = 40;
        /// <summary>A deck chain that reaches at most this far (m) past the axis' end ends there with the bridge.</summary>
        const double EndSlack = 30;

        /// <summary>
        /// The road's surveyed heights on a large bridge: <paramref name="h"/> (the deck graded from its two ends as before) becomes the survey's
        /// curve, ends included. The old ends stood on the terrain model's ground at the abutments, which the sea, the river or the slope beside
        /// a narrow embankment pulls down (Storseisundbrua: 6 m; the deck climbed 12.8 % where the real one climbs 9, 2026-12-25); the
        /// approach roads come up to the deck in the network fit, as the real embankments do. An end that meets a tunnel mouth or a split
        /// (<paramref name="pin0"/>, <paramref name="pin1"/>) keeps its height, the difference fading out over <see cref="EndRun"/> m a metre, at most 45 % of the deck.
        /// A deck that goes on past the bridge (Svinesund's viaduct, 250 m) comes to the survey's height there, as far as its own length allows. Nothing for other bridges.
        /// </summary>
        public static void Crown(IReadOnlyList<double2> pts, double[] st, double[] h, bool pin0 = false, bool pin1 = false)
        {
            var b = Of(pts, out int i0, out int i1) ?? Beside(pts, out i0, out i1);
            if (b == null || (b.Form & 256) != 0) return;
            bool forward = b.Station(pts[i1], out _) > b.Station(pts[i0], out _);
            pin0 |= (b.Form & (forward ? 512 : 1024)) != 0; pin1 |= (b.Form & (forward ? 1024 : 512)) != 0;   // an end that keeps its height (bake/gen_bridges.py KEEP)
            int n = h.Length;
            if (st[i0] - st[0] < EndSlack) i0 = 0;
            if (st[n - 1] - st[i1] < EndSlack) i1 = n - 1;
            double total = st[i1] - st[i0];
            var y = new double[n];
            for (int i = i0; i <= i1; i++) y[i] = b.RoadY(b.Station(pts[i], out _));
            double Beyond(int at, int end)
            {
                int d = end > at ? 1 : -1; double c = h[at] - y[at], rest = math.abs(st[end] - st[at]), most = math.max(0.5, 0.05 * rest / 1.5), lift = math.clamp(-c, -most, most), run = math.min(rest, math.max(20, math.abs(lift) * EndRun));
                for (int i = at + d; i != end + d; i += d) h[i] += lift * Fade(math.abs(st[i] - st[at]) / run);
                return c + lift;
            }
            double c0 = i0 > 0 ? Beyond(i0, 0) : pin0 ? h[0] - y[0] : 0, c1 = i1 < n - 1 ? Beyond(i1, n - 1) : pin1 ? h[n - 1] - y[n - 1] : 0;
            double r0 = math.min(0.45 * total, math.max(80, math.abs(c0) * EndRun)), r1 = math.min(0.45 * total, math.max(80, math.abs(c1) * EndRun));
            for (int i = i0; i <= i1; i++) h[i] = y[i] + c0 * Fade((st[i] - st[i0]) / r0) + c1 * Fade((st[i1] - st[i]) / r1);
            for (int pass = 0; pass < 12; pass++)   // no kink where the deck goes on
                foreach (int m in new[] { i0, i1 })
                {
                    double was = h[math.max(0, m - 7)];
                    for (int i = math.max(1, m - 6); m > 0 && m < n - 1 && i <= math.min(n - 2, m + 6); i++) { double own = h[i]; h[i] = (was + 2 * own + h[i + 1]) / 4; was = own; }
                }
        }
        static double Fade(double t) { t = 1 - math.saturate(t); return t * t * (3 - 2 * t); }

        /// <summary>The surveyed road height at a large bridge's end when <paramref name="p"/> is that end (either carriageway's), else NaN.</summary>
        public static double EndY(double2 p)
        {
            var l = On ? Near(p) : null;
            if (l != null)
                foreach (var b in l)
                {
                    if ((b.Form & 256) != 0) continue;
                    if ((b.Form & 512) == 0 && math.distance(p, b.Origin + (double2)b.Axis[0]) < b.Sep / 2 + 1.5f) return b.RoadY(0);
                    if ((b.Form & 1024) == 0 && math.distance(p, b.Origin + (double2)b.Axis[b.Axis.Length - 1]) < b.Sep / 2 + 1.5f) return b.RoadY(b.Length);
                }
            return double.NaN;
        }

        /// <summary>The surveyed height at a large bridge's end for a node beside it: the other carriageway of a deck that forks just before the end (Breviksbrua, Loftesnesbrui: 5 and 7 m to the side), else NaN.</summary>
        public static double EndBeside(double2 p)
        {
            var l = On ? Near(p) : null;
            if (l != null)
                foreach (var b in l)
                {
                    if ((b.Form & 256) != 0) continue;
                    float s = b.Station(p, out float off); if (off > b.Half + b.Sep / 2 + 6) continue;
                    if ((b.Form & 512) == 0 && math.abs(s) < 4) return b.RoadY(0);
                    if ((b.Form & 1024) == 0 && math.abs(s - b.Length) < 4) return b.RoadY(b.Length);
                }
            return double.NaN;
        }

        /// <summary>The surveyed road height at a node inside a large bridge (a split of its deck there), over <paramref name="margin"/> m from its ends, else NaN.</summary>
        public static double InsideY(double2 p, float margin = 20)
        {
            var l = On ? Near(p) : null;
            if (l != null)
                foreach (var b in l) { if ((b.Form & 256) != 0) continue; float s = b.Station(p, out float off); if (off < AxisReach + b.Sep / 2 && s > margin && s < b.Length - margin) return b.RoadY(s); }
            return double.NaN;
        }
    }
}
