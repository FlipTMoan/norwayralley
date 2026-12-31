using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    public sealed partial class RoadNetwork
    {
        /// <summary>A/B switch for previews, scans and tests: false leaves a tube's arm on OSM's line (before 2026-12-31).</summary>
        public static bool ArmsAside = true;
        /// <summary>From this height (m) between the two floors on an arm stands beside its main tube.</summary>
        const double ArmStep = 0.12;
        /// <summary>An arm moves sideways at most this much (m) per metre along it; from the node, where the way to its own side is short, twice that.</summary>
        const double ArmRate = 0.12, ArmRateNode = 0.24;
        /// <summary>The steepest (m per metre) an arm climbs or dives from there.</summary>
        const double ArmGrade = 0.2, ArmKink = 0.3;
        /// <summary>… and only near the split (m): two tubes that run side by side for longer keep their heights.</summary>
        const double ArmRun = 60;
        /// <summary>The arms moved in the last network built, and by how much at most (surveys, tests).</summary>
        public int ArmsMoved; public double ArmMost;

        /// <summary>
        /// Where a tube splits, OSM draws the arm out of the middle of the main road: for 20 to 40 m its lane lies in the main road's. They have one floor so far as there is way enough to the arm's mouth
        /// (Tunnels.ShareFloors); where the mouth is near, the arm has to climb before the lanes are clear of each other, and its side stood in the main road's lane as a wedge that turned the car over
        /// (Tåsentunnelen's east exit, 59.95329, 10.76168; 30 December 2026: 2.4 m high; 28 such splits in the country). In reality the arm is a lane of its own by then. So from where the floors part it stands
        /// beside the main road, with room for the wall between the two (<see cref="TubeWalls"/>); the main road stays, and both ends of the arm.
        /// </summary>
        static void StandAside(RoadNetwork net)
        {
            net.ArmsMoved = 0; net.ArmMost = 0; if (!ArmsAside) return;
            List<NetPiece> tubes = null; foreach (var pc in net.Pieces) if (pc.Tunnel == TunnelKind.Tube && pc.Points.Count > 2) (tubes ??= new List<NetPiece>()).Add(pc);
            if (tubes == null || tubes.Count < 2) return;
            var ends = new Dictionary<long, List<NetPiece>>(LongKeys.Comparer);
            foreach (var pc in tubes) foreach (var (node, _) in pc.Nodes) if (net.NodeCount.TryGetValue(node, out var c) && c > 1) { if (!ends.TryGetValue(node, out var l)) ends[node] = l = new List<NetPiece>(3); if (!l.Contains(pc)) l.Add(pc); }
            // How near (m) the more important road beside a point of an arm is; the way off it, the height over it, and what a wall between the two needs. One from the arm's node first.
            double Beside(NetPiece arm, int k, List<NetPiece> here, out double off, out double up, out double room)
            {
                double2 p = arm.Points[k], t = math.normalizesafe(arm.Points[k + 1] - arm.Points[k - 1]); double best = double.MaxValue; off = up = room = 0;
                for (int pass = 0; pass < 2 && best == double.MaxValue; pass++)
                    foreach (var main in tubes)
                    {
                        if (main.Way == arm.Way || here.Contains(main) != (pass == 0) || !Leads(main, arm)) continue;
                        for (int i = 0; i + 1 < main.Points.Count; i++)
                        {
                            double2 a = main.Points[i], ab = main.Points[i + 1] - a, o = p - a; if (math.abs(o.x) > 40 || math.abs(o.y) > 40) continue; double l2 = math.lengthsq(ab); if (l2 < 1e-9 || math.abs(math.dot(ab, t)) < 0.8 * math.sqrt(l2)) continue;
                            double u = math.dot(o, ab) / l2; if (u < -0.01 || u > 1.01) continue; u = math.saturate(u); double d = math.distance(p, a + ab * u); if (d >= best) continue;
                            double y = arm.Heights[k] - math.lerp(main.Heights[i], main.Heights[i + 1], u); if (math.abs(y) > 4.5) continue;
                            double2 g = math.dot(ab, t) < 0 ? -ab : ab; best = d; off = math.dot(p - (a + ab * u), new double2(-g.y, g.x) / math.sqrt(l2)); up = y; room = arm.Spec.Half + main.Spec.Half + TubeWalls.NoseGap + 0.1;
                        }
                    }
                return best;
            }
            foreach (var arm in tubes)
            {
                int n = arm.Points.Count; double[] want = null; double side = 0; var from = new List<NetPiece>[2];
                double S(int i) => math.abs(arm.S[i] - arm.S[0]);
                for (int e = 0; e < 2; e++)
                {
                    if (!(e == 0 ? arm.StartsWayEnd : arm.EndsWayEnd)) continue;
                    int first = e == 0 ? 0 : n - 1, step = e == 0 ? 1 : -1; long node = RoadGraph.NodeKey(arm.Raw.Nodes[e == 0 ? 0 : arm.Raw.Nodes.Count - 1]);
                    if (!ends.TryGetValue(node, out var here)) continue;
                    from[e] = here;
                    // Its main road: a more important tube through or from that node that runs the arm's way.
                    for (int k = first + step; k > 0 && k < n - 1; k += step)
                    {
                        double best = Beside(arm, k, here, out double off, out double up, out double room);
                        if (best >= room) break;   // clear of it: a wall stands between them from here on
                        if (math.abs(off) > 0.3 && math.abs(off) > math.abs(side) * 0.01) side = off;   // the side it goes off to
                        if (math.abs(up) < ArmStep) continue;
                        want ??= new double[n]; want[k] = math.max(want[k], room - best);
                    }
                }
                if (want == null || side == 0) continue;
                // Gently there and back, and nothing at either end.
                var move = new double[n];
                for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) if (want[j] > 0) move[i] = math.max(move[i], want[j] - ArmRate * math.abs(S(i) - S(j)));
                double end = S(n - 1); for (int i = 0; i < n; i++) move[i] = math.min(move[i], math.min((from[0] != null ? ArmRateNode : ArmRate) * S(i), (from[1] != null ? ArmRateNode : ArmRate) * (end - S(i))));
                for (int round = 0; round < 4; round++) { double last = move[0]; for (int i = 1; i + 1 < n; i++) { double was = move[i]; move[i] = (last + 2 * was + move[i + 1]) / 4; last = was; } }
                // Not where another way joins it in between, nor into a third tube.
                bool free = true; foreach (var (node, k) in arm.Nodes) if (k > 0 && k < n - 1 && move[k] > 0.1 && net.NodeCount.TryGetValue(node, out var c) && c > 1) free = false;
                var to = new double2[n]; for (int i = 0; i < n; i++) { var t = math.normalizesafe(arm.Points[math.min(n - 1, i + 1)] - arm.Points[math.max(0, i - 1)]); to[i] = arm.Points[i] + new double2(-t.y, t.x) * math.sign(side) * move[i]; }
                foreach (var q in tubes)
                    for (int i = 0; i + 1 < q.Points.Count && free && q != arm; i++)
                    {
                        double2 a = q.Points[i], ab = q.Points[i + 1] - a; double l2 = math.max(1e-9, math.lengthsq(ab));
                        for (int k = 1; k + 1 < n && free; k++)
                        {
                            if (move[k] < 0.1 || math.abs(to[k].x - a.x) > 40 || math.abs(to[k].y - a.y) > 40) continue; double u = math.saturate(math.dot(to[k] - a, ab) / l2); double2 c = a + ab * u; double d = math.distance(to[k], c);
                            if (d < arm.Spec.Half + q.Spec.Half + TubeWalls.NoseGap && d < math.distance(arm.Points[k], c) - 0.05 && math.abs(math.lerp(q.Heights[i], q.Heights[i + 1], u) - arm.Heights[k]) < 7) free = false;
                        }
                    }
                if (!free) { Tunnels.Trace?.Invoke($"arm {arm.Way} stays: no room"); continue; }
                for (int i = 0; i < n; i++) arm.Points[i] = to[i];
                // What is left of the step where the way was too short: one floor as far as the lanes touch, and up or down from there, no steeper than ArmGrade.
                for (int e = 0; e < 2; e++)
                {
                    if (from[e] == null) continue; int first = e == 0 ? 0 : n - 1, step = e == 0 ? 1 : -1, last = -1; var floor = new double[n];
                    for (int k = first + step; k > 0 && k < n - 1; k += step) { double d = Beside(arm, k, from[e], out _, out double up, out double room); if (d >= room - TubeWalls.NoseGap + 0.2) break; floor[k] = arm.Heights[k] - up; if (math.abs(up) > ArmStep) last = k; }
                    if (last < 0 || math.abs(S(last) - S(first)) > ArmRun) continue; int far = n - 1 - first; double y = floor[last], rest = math.abs(S(far) - S(last)), grade = math.max(0.08, math.abs(arm.Heights[far] - y) / math.max(1, rest)); if (grade > ArmGrade) continue;
                    var h = (double[])arm.Heights.Clone();
                    for (int k = first + step; k > 0 && k < n - 1; k += step)
                        if ((k - last) * step <= 0) h[k] = floor[k]; else { double at = grade * math.abs(S(k) - S(last)); h[k] = math.clamp(h[k], y - at, y + at); if (math.abs(h[k] - arm.Heights[k]) < 1e-3) break; }
                    for (int round = 0; round < 3; round++) { double before = h[0]; for (int k = 1; k + 1 < n; k++) { double was = h[k]; if (math.abs(h[k] - arm.Heights[k]) > 1e-3) h[k] = (before + 2 * was + h[k + 1]) / 4; before = was; } }
                    // Not at the price of a slope or a kink the law of its class forbids (RoadLaws): then the step stays.
                    (double slope, double kink) Worst(double[] of)
                    {
                        double a = 0, b = 0, g0 = double.NaN; for (int k = 0; k + 2 < n; k += 1) { double l = S(k + 2) - S(k); if (l < 1) continue; double g = (of[k + 2] - of[k]) / l; a = math.max(a, math.abs(g)); if (k + 4 < n && S(k + 4) - S(k + 2) >= 1) b = math.max(b, math.abs((of[k + 4] - of[k + 2]) / (S(k + 4) - S(k + 2)) - g)); }
                        return (a, b);
                    }
                    var rank = RoadLaws.RankOf(arm.Raw.Tags); var old = Worst(arm.Heights); var now = Worst(h); double step0 = 0; for (int k = 0; k < n; k++) step0 = math.max(step0, math.abs(h[k] - arm.Heights[k]));
                    // (A slip road may take more than the law instead of a wedge of over half a metre in the main road's lane.)
                    bool rather = rank == RoadLaws.Rank.Ramp && step0 > 0.5; double most1 = rather ? ArmGrade : RoadLaws.MaxSlope(rank), most2 = rather ? ArmKink : RoadLaws.MaxBreak(rank);
                    if (now.slope > math.max(old.slope, most1) + 1e-3 || now.kink > math.max(old.kink, most2) + 1e-3) continue;
                    arm.Heights = h;
                }
                double most = 0; for (int i = 0; i < n; i++) most = math.max(most, move[i]);
                net.ArmsMoved++; net.ArmMost = math.max(net.ArmMost, most); Tunnels.Trace?.Invoke(System.FormattableString.Invariant($"arm {arm.Way} aside by {most:0.0} m"));
            }
        }
    }
}
