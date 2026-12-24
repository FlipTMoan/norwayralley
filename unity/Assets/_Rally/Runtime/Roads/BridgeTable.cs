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
        /// between two carriageways. Truss: 1 the road runs through it, 0 on top of it.</summary>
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
        /// The bridge a deck line runs on: most of its points on the axis and at least half the bridge or half the line covered; null for an
        /// ordinary bridge (or a slip road's deck beside a large one).
        /// </summary>
        public static BridgeSpec Of(IReadOnlyList<double2> pts)
        {
            if (!On || pts.Count < 2) return null;
            var l = Near(pts[pts.Count / 2]);
            if (l == null) return null;
            BridgeSpec best = null; float bestOff = float.MaxValue;
            foreach (var b in l)
            {
                int on = 0; float sum = 0, lo = float.MaxValue, hi = float.MinValue;
                foreach (var p in pts)
                {
                    float s = b.Station(p, out float off); off = math.abs(off - b.Sep / 2);
                    if (off > AxisReach || s < -25 || s > b.Length + 25) continue;
                    on++; sum += off; lo = math.min(lo, s); hi = math.max(hi, s);
                }
                if (on < 0.8f * pts.Count || on < 2) continue;
                if (sum / on < bestOff && hi - lo > 8) { bestOff = sum / on; best = b; }
            }
            return best;
        }

        /// <summary>Metres of run per metre of difference where a deck leaves its old end height for the surveyed curve (<see cref="Crown"/>).</summary>
        public const float EndRun = 40, EndGrade = 0.05f;

        /// <summary>
        /// The road's surveyed heights on a large bridge: <paramref name="h"/> (the deck graded from its two ends as before) becomes the survey's
        /// curve; each end keeps the height it had (the road beyond it does not move) and the difference to the survey fades out along the deck
        /// over <see cref="EndRun"/> m a metre, at most 45 % of it. An end whose old height would need more than <see cref="EndGrade"/> on top of the
        /// survey's grade for that is moved to what the run allows (Gamle Bybro's east end: the 20 m DTM reads the river there, 5.8 m under the
        /// surveyed road on a 94 m bridge), unless it is pinned to a tunnel mouth or a split. Nothing for other bridges.
        /// </summary>
        public static void Crown(IReadOnlyList<double2> pts, double[] st, double[] h, bool pin0 = false, bool pin1 = false)
        {
            var b = Of(pts);
            if (b == null) return;
            int n = h.Length; double total = st[n - 1] - st[0];
            var y = new double[n];
            for (int i = 0; i < n; i++) y[i] = b.RoadY(b.Station(pts[i], out _));
            double c0 = h[0] - y[0], c1 = h[n - 1] - y[n - 1], most = math.max(0.5, EndGrade * 0.45 * total / 1.5);   // a fade is 1.5 × its mean grade at its steepest
            // The axis is the whole chain of OSM's bridge ways: an end inside it is a joint whose other way this region's answer lacks. The survey's height there, as that way's region has it.
            bool Joint(double2 p) { float s = b.Station(p, out _); return s > 20 && s < b.Length - 20; }
            if (!pin0) c0 = Joint(pts[0]) ? 0 : math.clamp(c0, -most, most);
            if (!pin1) c1 = Joint(pts[n - 1]) ? 0 : math.clamp(c1, -most, most);
            double r0 = math.clamp(math.abs(c0) * EndRun, 20, 0.45 * total), r1 = math.clamp(math.abs(c1) * EndRun, 20, 0.45 * total);
            for (int i = 0; i < n; i++) h[i] = y[i] + c0 * Fade((st[i] - st[0]) / r0) + c1 * Fade((st[n - 1] - st[i]) / r1);
        }
        static double Fade(double t) { t = 1 - math.saturate(t); return t * t * (3 - 2 * t); }

        /// <summary>The surveyed road height at a node inside a large bridge (a split of its deck there), else NaN.</summary>
        public static double InsideY(double2 p)
        {
            var l = On ? Near(p) : null;
            if (l != null)
                foreach (var b in l) { float s = b.Station(p, out float off); if (off < AxisReach + b.Sep / 2 && s > 20 && s < b.Length - 20) return b.RoadY(s); }
            return double.NaN;
        }
    }
}
