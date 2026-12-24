using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Where two road tubes run side by side nearer than their own widths (a ramp leaving its main tube, two one-way halves on their way to one portal),
    /// each keeps to its side (owner 2026-12-24, "smooth an tubelike"): while the lanes touch they are one open room, and from where there is a wall's width
    /// between the carriageways (<see cref="NoseGap"/>) one wall stands between them, from the nose on, with a face to each. Before, each tube was as wide
    /// as if it were alone and the two cut windows, ledges and slivers into each other for a hundred metres.
    /// </summary>
    public static class TubeWalls
    {
        /// <summary>The nose: the wall between two tubes begins where their carriageways are this far (m) apart.</summary>
        public const float NoseGap = 1f;
        /// <summary>Where their floors part by more than <see cref="Ledge"/> m at the next sample it begins this near already: no ledge of one floor beside the other road's lane.</summary>
        public const float NoseGapLedge = 0.6f, Ledge = 0.2f;
        /// <summary>That wall's face stands this far (m) from the middle between the two carriageways.</summary>
        public const float HalfWall = 0.2f;
        /// <summary>In <see cref="RoadPolyline.Walls"/>: the tube's own wall.</summary>
        public const float Own = float.PositiveInfinity;
        /// <summary>In <see cref="RoadPolyline.Walls"/>: no wall on this side, the tube is one room with the next one (any negative value: minus how far out, m, the
        /// two roads meet half way: <see cref="RibbonMesh"/>'s asphalt leaves no bare floor between them).</summary>
        public const float Open = -1f;

        /// <summary>A/B switch for previews and tests: false leaves every tube its own width.</summary>
        public static bool On = true;

        /// <summary>The tube pieces round a tile, to ask how far off the next tube runs (<see cref="RoadGraph"/>: no road is wider than leaves room for the wall).</summary>
        public sealed class Pieces
        {
            const double Cell = 25;
            readonly Dictionary<int2, List<(long way, double3 a, double3 b)>> cells = new Dictionary<int2, List<(long, double3, double3)>>();
            public int Count { get; private set; }

            public void Add(long way, double2 a, double ya, double2 b, double yb)
            {
                var c = (int2)math.floor((a + b) / 2 / Cell);
                if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<(long, double3, double3)>(8);
                l.Add((way, new double3(a, ya), new double3(b, yb))); Count++;
            }

            /// <summary>How far (m) the centre line of the nearest other tube beside <paramref name="p"/> is, running along <paramref name="t"/> at its level; +∞ for none.</summary>
            public double Apart(long way, double2 p, double2 t, double y)
            {
                double best = double.PositiveInfinity; var c = (int2)math.floor(p / Cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!cells.TryGetValue(c + new int2(dx, dy), out var l)) continue;
                        foreach (var (w, a, b) in l)
                        {
                            if (w == way) continue;
                            double2 ab = b.xy - a.xy; double along = math.dot(ab, t);
                            if (math.abs(along) < 0.7 * math.length(ab) || math.abs(along) < 1e-6) continue;
                            double u = math.dot(p - a.xy, t) / along;
                            if (u < 0 || u > 1 || math.abs(math.lerp(a.z, b.z, u) - y) > 5) continue;
                            best = math.min(best, math.distance(a.xy + ab * u, p));
                        }
                    }
                return best;
            }
        }

        /// <summary>
        /// Every tube run's walls per sample (<see cref="RoadPolyline.Walls"/>: metres from the centre line to the left and the right face,
        /// <see cref="Own"/> or <see cref="Open"/>), null where no other tube comes near.
        /// </summary>
        public static void Set(List<RoadPolyline> lines)
        {
            const double cell = 20;
            var grid = new Dictionary<int2, List<int2>>();
            var widest = new Dictionary<int2, float>();   // per run end: the widest road that meets there (a nose does not stand where the wider one tapers off)
            int2 End(double2 p) => (int2)math.round(p * 20);
            for (int li = 0; li < lines.Count; li++)
            {
                lines[li].Walls = null;
                var s = lines[li].Samples;
                if (!On || s == null) continue;
                foreach (int e in new[] { 0, s.Count - 1 }) if (s[e].Tunnel) { var k = End(s[e].P); widest[k] = math.max(widest.TryGetValue(k, out float w) ? w : 0f, lines[li].Lanes.Half); }
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (!s[i].Tunnel || !s[i + 1].Tunnel) continue;
                    var c = (int2)math.floor((s[i].P + s[i + 1].P) / 2 / cell);
                    if (!grid.TryGetValue(c, out var l)) grid[c] = l = new List<int2>(4);
                    l.Add(new int2(li, i));
                }
            }
            if (grid.Count == 0) return;
            float HalfAt(RoadPolyline line, int i)
            {
                var s = line.Samples; float half = line.Lanes.Half;
                if (i <= 1 && math.abs(s[i].S - s[0].S) < 5.5f && widest.TryGetValue(End(s[0].P), out float a)) half = math.max(half, a);
                if (i >= s.Count - 2 && math.abs(s[s.Count - 1].S - s[i].S) < 5.5f && widest.TryGetValue(End(s[s.Count - 1].P), out float b)) half = math.max(half, b);
                return half;
            }
            for (int li = 0; li < lines.Count; li++)
            {
                var line = lines[li]; var s = line.Samples;
                if (s == null) continue;
                float W = RoadConstants.TunnelHalf(line.Lanes.Half, line.Lanes.Tube); float2[] walls = null;
                for (int i = 0; i < s.Count; i++)
                {
                    if (!s[i].Tunnel || !(i > 0 && s[i - 1].Tunnel || i + 1 < s.Count && s[i + 1].Tunnel)) continue;
                    var t = math.normalizesafe(s[math.min(i + 1, s.Count - 1)].P - s[math.max(i - 1, 0)].P);
                    var side = Sides(lines, grid, li, i, t, W, HalfAt(line, i));
                    if (math.all(side == Own) && walls == null) continue;
                    if (walls == null) { walls = new float2[s.Count]; for (int k = 0; k < walls.Length; k++) walls[k] = Own; }
                    walls[i] = side;
                }
                line.Walls = walls;
            }

            // The road's height d m along from sample i.
            float YAlong(List<RoadSample> s, int i, double d)
            {
                while (d < 0 && i > 0 && s[i - 1].Tunnel) { i--; d += math.distance(s[i].P, s[i + 1].P); }
                double len = math.distance(s[i].P, s[i + 1].P);
                while (d > len && i + 2 < s.Count && s[i + 2].Tunnel) { d -= len; i++; len = math.distance(s[i].P, s[i + 1].P); }
                return math.lerp(s[i].RoadY, s[i + 1].RoadY, (float)math.clamp(d / math.max(len, 1e-3), 0, 1));
            }

            float2 Sides(List<RoadPolyline> all, Dictionary<int2, List<int2>> at, int self, int i, double2 t, float W, float half)
            {
                var s = all[self].Samples; double2 p = s[i].P; float y = s[i].RoadY;
                var sides = new float2(Own, Own); var n = new double2(-t.y, t.x); float crown = RoadConstants.TunnelCrown(all[self].Lanes.Half, all[self].Lanes.Tube);
                var c = (int2)math.floor(p / cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!at.TryGetValue(c + new int2(dx, dy), out var l)) continue;
                        foreach (var q in l)
                        {
                            if (q.x == self) continue;
                            var o = all[q.x]; RoadSample a = o.Samples[q.y], b = o.Samples[q.y + 1];
                            double2 ab = b.P - a.P; double len = math.length(ab);
                            if (len < 1e-3 || math.abs(math.dot(ab, t)) < 0.7 * len) continue;   // across: a junction or a crossing
                            // The line across this tube meets the other one's centre line at d (left positive), u of the way from a to b.
                            double u = math.dot(p - a.P, t) / math.dot(ab, t);
                            if (u < 0 || u > 1) continue;
                            double d = math.dot(a.P + ab * u - p, n);
                            float oy = math.lerp(a.RoadY, b.RoadY, (float)u), oHalf = math.max(HalfAt(o, q.y), HalfAt(o, q.y + 1));
                            if (oy > y + crown || y > oy + RoadConstants.TunnelCrown(oHalf, o.Lanes.Tube)) continue;   // one over the other
                            if (math.abs(d) < 0.5)
                            {
                                if (u > 0.02 && u < 0.98) sides = Open;   // the same line for a few metres past the node; at an end the tube goes on
                                continue;
                            }
                            double gap = math.abs(d) - half - oHalf; bool parts = false; double way = math.sign(math.dot(ab, t));
                            for (int k = math.max(i - 1, 0); k <= math.min(i + 1, s.Count - 1); k++) parts |= s[k].Tunnel && math.abs(YAlong(o.Samples, q.y, u * len + way * math.dot(s[k].P - p, t)) - s[k].RoadY) > Ledge;
                            float wall = gap < (parts ? NoseGapLedge : NoseGap) ? -math.max(half + (float)gap / 2 + HalfWall, 0.01f) : half + (float)gap / 2 - HalfWall; if (wall >= W) continue;
                            if (d > 0) sides.x = math.min(sides.x, wall); else sides.y = math.min(sides.y, wall);
                        }
                    }
                return sides;
            }
        }

        /// <summary>A run's walls between samples <paramref name="i"/> and i + 1, at the first and the second: to the left (x) and the right (y); <see cref="Own"/> also where it is open to the next tube.</summary>
        public static (float2 a, float2 b) Of(RoadPolyline line, int i)
        {
            if (line.Walls == null) return (Own, Own);
            float2 a = line.Walls[i], b = line.Walls[i + 1]; var open = a < 0f | b < 0f;
            return (math.select(a, Own, open), math.select(b, Own, open));
        }
    }
}
