using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    public sealed partial class RoadNetwork
    {
        /// <summary>
        /// Paired carriageways (owner 2026-12-15, "the two lanes at 61.24540, 10.43634 seem to be at very different height"; E6 at
        /// Granrudmoen): OSM draws a dual carriageway as two one-way ways, and each was fitted to its own ground with nothing tying the
        /// two across the median. Two one-way ways of one road (<see cref="PairedWays"/>) whose centre lines run opposite ways within
        /// <see cref="PairMaxGap"/> m of each other are graded together: after the first fit each sample is pulled (<see cref="TieWeight"/>)
        /// to the pair's mean height there, kept apart only by what a norm cross section allows (<see cref="PairAllowance"/>).
        /// </summary>
        public const double PairMaxGap = 30;
        /// <summary>One plane across both carriageways: up to this cross slope over their paved widths (N100: at least 2 % on a straight, more in a bank; the
        /// bank in a bend), plus <see cref="PairMedianSlope"/> over the median's ground between their flat bands.</summary>
        public const double PairCrossSlope = 0.02, PairMedianSlope = 0.25;
        /// <summary>Traffic on the two ways runs opposite within this angle.</summary>
        public const double PairMaxTurnDeg = 25;
        /// <summary>Samples of the last build tied to their paired carriageway.</summary>
        public int PairTies;

        /// <summary>How far apart in height (m) two paired carriageways' centre lines may be at <paramref name="gap"/> m apart.</summary>
        public static double PairAllowance(double gap, double halfA, double halfB)
            => PairCrossSlope * (halfA + halfB) + PairMedianSlope * math.max(0, gap - RoadConstants.FlatHalf((float)halfA) - RoadConstants.FlatHalf((float)halfB));

        /// <summary>
        /// One road's two carriageways by their tags: both one-way (not a roundabout), neither a <c>*_link</c>, the same highway class,
        /// the same <c>layer</c>, and the same <c>ref</c> (spaces ignored), else (both without one) the same name.
        /// </summary>
        public static bool PairedWays(IReadOnlyDictionary<string, string> a, IReadOnlyDictionary<string, string> b)
        {
            if (a == null || b == null) return false;
            string Tag(IReadOnlyDictionary<string, string> t, string k) => t.TryGetValue(k, out var v) ? v : null;
            if (Tag(a, "oneway") is not ("yes" or "1" or "true" or "-1") || Tag(b, "oneway") is not ("yes" or "1" or "true" or "-1")) return false;
            if (Tag(a, "junction") is "roundabout" or "circular" || Tag(b, "junction") is "roundabout" or "circular") return false;
            string ha = Tag(a, "highway"), hb = Tag(b, "highway");
            if (ha == null || hb == null || ha.EndsWith("_link", System.StringComparison.Ordinal) || hb.EndsWith("_link", System.StringComparison.Ordinal) || RoadGraph.ClassOf(ha) != RoadGraph.ClassOf(hb)) return false;
            if ((Tag(a, "layer") ?? "0") != (Tag(b, "layer") ?? "0")) return false;   // stacked: one over the other, not side by side
            string ra = Tag(a, "ref")?.Replace(" ", ""), rb = Tag(b, "ref")?.Replace(" ", "");
            if (ra != null || rb != null) return ra == rb;
            string na = Tag(a, "name"), nb = Tag(b, "name");
            return !string.IsNullOrEmpty(na) && na == nb;
        }

        /// <summary>Direction of traffic at sample <paramref name="i"/> of a polyline (unit, plan), <paramref name="oneway"/> ±1.</summary>
        public static double2 TrafficDir(List<double2> pts, int i, int oneway)
            => math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)] - pts[math.max(i - 1, 0)]) * oneway;

        /// <summary>
        /// Every fitted ground sample of a one-way piece with its paired carriageway's segment across the median: (sample variable, the
        /// other's segment variables and where on it, the allowance). Decks, tubes and fixed samples are left out on both sides.
        /// </summary>
        static IEnumerator PairCandidates(RoadNetwork net, SegIndex index, List<int[]> vars, List<double[]> fixedH, List<(int s, int a, int b, double t, double allow)> output, Func<bool> over)
        {
            if (!PairGrading) yield break;
            var near = new List<(int piece, int k)>(256);
            double minCos = math.cos(math.radians(PairMaxTurnDeg));
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; int n = pc.Points.Count;
                if (pc.Tunnel != TunnelKind.None || pc.Ring || pc.Raw == null) continue;   // tubes, lids and galleries keep their own profiles
                int one = RoadGraph.OnewayOf(pc.Raw);
                if (one == 0) continue;
                for (int i = 0; i < n; i++)
                {
                    if (pc.Bridge[i] || !double.IsNaN(fixedH[pi][i])) continue;
                    var p = pc.Points[i]; var dir = TrafficDir(pc.Points, i, one);
                    int bestQ = -1, bestK = 0; double bestD = double.PositiveInfinity, bestT = 0;
                    index.Near(p, PairMaxGap, near);
                    foreach (var (qi, k) in near)
                    {
                        var q = net.Pieces[qi];
                        if (q.Way == pc.Way || q.Tunnel != TunnelKind.None || q.Ring || Layered(q, k) || !PairedWays(pc.Raw.Tags, q.Raw?.Tags)) continue;
                        int qOne = RoadGraph.OnewayOf(q.Raw);
                        double2 a = q.Points[k], ab = q.Points[k + 1] - a;
                        double l2 = math.lengthsq(ab); if (l2 < 1e-12) continue;
                        if (math.dot(dir, ab / math.sqrt(l2) * qOne) > -minCos) continue;   // not running the opposite way
                        double tRaw = math.dot(p - a, ab) / l2;
                        if (tRaw < -0.01 && k == 0 || tRaw > 1.01 && k + 2 == q.Points.Count) continue;   // past the other's end: not across from it
                        double t = math.saturate(tRaw), d = math.distance(p, a + ab * t);
                        if (d <= PairMaxGap && d < bestD) { bestD = d; bestQ = qi; bestK = k; bestT = t; }
                    }
                    if (bestQ < 0) continue;
                    var qv = vars[bestQ]; int va = qv[bestK], vb = qv[bestK + 1], vs = vars[pi][i];
                    if (vs == va || vs == vb) continue;   // the two ways meet here (a crossover's node)
                    output.Add((vs, va, vb, bestT, PairAllowance(bestD, pc.Spec.Half, net.Pieces[bestQ].Spec.Half)));
                    if ((i & 31) == 31 && over()) yield return null;
                }
                if (over()) yield return null;
            }
        }

        /// <summary>The height a paired sample is pulled to: the pair's mean, plus half their first-fit difference clamped to the allowance.</summary>
        public static double PairTarget(double own, double other, double allow) => (own + other) / 2 + math.clamp(own - other, -allow, allow) / 2;

        /// <summary>Off: each carriageway graded alone, as before 2026-12-15 (A/B surveys and tests only).</summary>
        public static bool PairGrading = true;

        /// <summary>
        /// <paramref name="x"/> with every paired sample at its <see cref="PairTarget"/> (the mean of its targets where a shared node is
        /// paired from several pieces); the same array when there are no pairs.
        /// </summary>
        static double[] PairedHeights(double[] x, List<(int s, int a, int b, double t, double allow)> pairs)
        {
            if (pairs.Count == 0) return x;
            var sum = new Dictionary<int, (double h, int n)>();
            foreach (var c in pairs)
            {
                double h = PairTarget(x[c.s], math.lerp(x[c.a], x[c.b], c.t), c.allow);
                sum[c.s] = sum.TryGetValue(c.s, out var e) ? (e.h + h, e.n + 1) : (h, 1);
            }
            var xp = (double[])x.Clone();
            foreach (var kv in sum) xp[kv.Key] = kv.Value.h / kv.Value.n;
            return xp;
        }
    }
}
