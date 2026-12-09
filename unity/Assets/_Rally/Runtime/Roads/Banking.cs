using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Banked bends (owner 2026-12-09: "add banking, so that roads are smooth ... sloping turns allowing higher speed driving"):
    /// the cross slope of a network piece per sample (<see cref="NetPiece.Bank"/>, rise per metre to the left of the direction
    /// along the piece; a left-hand bend has a negative bank, its inside lower). Every layer reads it through
    /// <see cref="RoadConstants.BankHeight"/>: the ribbon, the junction rows, the carve and the car's ground.
    /// <list type="bullet">
    /// <item>Target: <see cref="RoadConstants.Superelevation"/> from the bend's radius (the heading change over ±<see cref="CurveReach"/> m
    /// of the centre line) and the design speed (OSM maxspeed, else the class default).</item>
    /// <item>Run-off: the bank reaches its target at the bend and runs off before and after it at most
    /// <see cref="RoadConstants.BankRate"/> per metre (a max-plus dilation of the targets, then a cap by the distance to the
    /// nearest flat point), so the cross section never steps.</item>
    /// <item>Flat (0): at both ends of a piece (a way end, a joint with the next way, a region border: both sides then agree), within
    /// <see cref="RoadConstants.BankJunctionFlat"/> of a public junction node (<see cref="RoadConstants.BankAccessFlat"/> where only a
    /// track or service road meets it), on another road's carriageway, on bridge spans, in
    /// tunnels and galleries, and on roundabout rings.</item>
    /// </list>
    /// A function of the piece only (one network per region), so every tile that draws it gets the same bank.
    /// </summary>
    public static class Banking
    {
        /// <summary>The bend's heading change is measured between the centre line this far behind and ahead (metres).</summary>
        public const float CurveReach = 10f;

        /// <summary>A/B switch for tests: false leaves every road flat (before 2026-12-09). Always true in the game.</summary>
        public static bool Enabled = true;

        public static void Compute(NetPiece pc, HashSet<long> junctions)
        {
            int n = pc.Points.Count;
            var bank = new float[n];
            pc.Bank = bank;
            if (!Enabled || n < 3 || pc.Ring || pc.Tunnel != TunnelKind.None) return;
            var way = pc.Raw;
            int kmh = way != null && way.Maxspeed > 0 ? way.Maxspeed : RoadMarkings.DefaultKmh(way?.Kind);
            var along = new float[n];
            for (int i = 1; i < n; i++) along[i] = along[i - 1] + (float)math.distance(pc.Points[i], pc.Points[i - 1]);
            var flat = new bool[n];
            flat[0] = flat[n - 1] = true;
            for (int i = 0; i < n; i++) if (pc.Bridge[i] || pc.Covered[i]) flat[i] = true;
            // Every node another way shares is a junction of some kind (a way's joint with the next is its end, flat already): flat over
            // BankJunctionFlat at a public junction, over BankAccessFlat where only a track or a service road meets it (its mouth).
            if (pc.Shared != null)
                foreach (var (node, smp) in pc.Shared)
                {
                    if (smp < 0 || smp >= n) continue;
                    float reach = junctions != null && junctions.Contains(node) ? RoadConstants.BankJunctionFlat : RoadConstants.BankAccessFlat;
                    for (int i = smp; i >= 0 && along[smp] - along[i] <= reach; i--) flat[i] = true;
                    for (int i = smp; i < n && along[i] - along[smp] <= reach; i++) flat[i] = true;
                }
            // Targets, split by side: pos = left side up (right-hand bends), neg = right side up (left-hand bends).
            var pos = new float[n]; var neg = new float[n];
            int a = 0, b = 0;
            for (int i = 1; i + 1 < n; i++)
            {
                while (a + 1 < i && along[i] - along[a + 1] >= CurveReach) a++;
                while (b < n - 1 && along[b] - along[i] < CurveReach) b++;
                if (b <= i) b = i + 1;
                double2 d0 = pc.Points[i] - pc.Points[a], d1 = pc.Points[b] - pc.Points[i];
                double l0 = math.length(d0), l1 = math.length(d1);
                if (l0 < 1e-3 || l1 < 1e-3) continue;
                double turn = math.atan2(d0.x * d1.y - d0.y * d1.x, math.dot(d0, d1));   // + left
                double arc = 0.5 * (l0 + l1);
                double radius = math.abs(turn) > 1e-6 ? arc / math.abs(turn) : double.PositiveInfinity;
                float e = RoadConstants.Superelevation((float)radius, kmh);
                if (turn > 0) neg[i] = e; else pos[i] = e;
            }
            Envelope(pos, along, flat);
            Envelope(neg, along, flat);
            for (int i = 0; i < n; i++) bank[i] = pos[i] - neg[i];
        }

        /// <summary>
        /// The run-off in place: each value raised to the targets around it less <see cref="RoadConstants.BankRate"/> per metre (so the
        /// full bank is there where the bend is), then held under the rate times the distance to the nearest flat sample.
        /// </summary>
        static void Envelope(float[] e, float[] along, bool[] flat)
        {
            int n = e.Length;
            float r = RoadConstants.BankRate;
            for (int i = 1; i < n; i++) e[i] = math.max(e[i], e[i - 1] - r * (along[i] - along[i - 1]));
            for (int i = n - 2; i >= 0; i--) e[i] = math.max(e[i], e[i + 1] - r * (along[i + 1] - along[i]));
            var cap = new float[n];
            float c = float.PositiveInfinity;
            for (int i = 0; i < n; i++) { c = flat[i] ? 0f : (i > 0 ? c + r * (along[i] - along[i - 1]) : c); cap[i] = c; }
            c = float.PositiveInfinity;
            for (int i = n - 1; i >= 0; i--) { c = flat[i] ? 0f : (i + 1 < n ? c + r * (along[i + 1] - along[i]) : c); cap[i] = math.min(cap[i], c); }
            for (int i = 0; i < n; i++) e[i] = math.min(e[i], cap[i]);
        }
    }
}
