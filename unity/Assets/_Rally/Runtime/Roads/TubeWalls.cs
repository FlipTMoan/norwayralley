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
        /// <summary>The nose: the wall between two tubes begins where their carriageways are this far (m) apart. Their floors are one a little further (<see cref="FloorGap"/>): no ledge
        /// of one floor over the other road's edge before the wall stands between them (Vålerenga, 59.90133, 10.78442).</summary>
        public const float NoseGap = RoadConstants.TubeNose, FloorGap = 1f;
        /// <summary>It stands at least this far (m) from either carriageway: at the nose it is a little thinner.</summary>
        public const float Clear = RoadConstants.TubeWallClear;
        /// <summary>That wall's face stands this far (m) from the middle between the two carriageways.</summary>
        public const float HalfWall = RoadConstants.TubeHalfWall;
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
            readonly Dictionary<int2, List<(long way, double3 a, double3 b, float half)>> cells = new Dictionary<int2, List<(long, double3, double3, float)>>();
            public int Count { get; private set; }

            public void Add(long way, double2 a, double ya, double2 b, double yb, float half = 0)
            {
                var c = (int2)math.floor((a + b) / 2 / Cell);
                if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<(long, double3, double3, float)>(8);
                l.Add((way, new double3(a, ya), new double3(b, yb), half)); Count++;
            }

            /// <summary>How far (m) the centre line of the nearest other tube beside <paramref name="p"/> is, running along <paramref name="t"/> at its level; +∞ for none.</summary>
            public double Apart(long way, double2 p, double2 t, double y)
            {
                double best = double.PositiveInfinity; var c = (int2)math.floor(p / Cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!cells.TryGetValue(c + new int2(dx, dy), out var l)) continue;
                        foreach (var (w, a, b, _) in l)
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

            /// <summary>How far (m) the nearest lane edge is of a road beside <paramref name="p"/> that runs along <paramref name="t"/> more than <paramref name="apart"/> m over or under it; +∞ for none.</summary>
            public double Room(long way, double2 p, double2 t, double y, double apart)
            {
                double best = double.PositiveInfinity; var c = (int2)math.floor(p / Cell);
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!cells.TryGetValue(c + new int2(dx, dy), out var l)) continue;
                        foreach (var (w, a, b, half) in l)
                        {
                            if (w == way) continue;
                            double2 ab = b.xy - a.xy; double along = math.dot(ab, t);
                            if (math.abs(along) < 0.8 * math.length(ab) || math.abs(along) < 1e-6) continue;
                            double u = math.dot(p - a.xy, t) / along;
                            if (u < 0 || u > 1 || math.abs(y - math.lerp(a.z, b.z, u)) < apart) continue;
                            best = math.min(best, math.distance(a.xy + ab * u, p) - half);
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
                    var side = Sides(lines, grid, li, s[i].P, t, s[i].RoadY, W, HalfAt(line, i));
                    if (math.all(side == Own) && walls == null) continue;
                    if (walls == null) { walls = new float2[s.Count]; for (int k = 0; k < walls.Length; k++) walls[k] = Own; }
                    walls[i] = side;
                }
                line.Walls = walls;
            }

            float2 Sides(List<RoadPolyline> all, Dictionary<int2, List<int2>> at, int self, double2 p, double2 t, float y, float W, float half)
            {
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
                            double gap = math.abs(d) - half - oHalf;
                            float wall = gap < NoseGap ? -math.max(half + (float)gap / 2 + HalfWall, 0.01f) : RoadConstants.WallBetween(half, (float)gap); if (wall >= W) continue;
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
