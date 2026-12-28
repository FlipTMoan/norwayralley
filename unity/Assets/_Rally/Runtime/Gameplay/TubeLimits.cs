using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Which of NVDB's speed limits (105) lie in a road tunnel. The lines have no height here: under a street the nearest one was often the street's (Tåsentunnelen showed 40 for 70, 2026-12-27), and where
    /// OSM's tunnel lies more than <see cref="SpeedLimitRule.MaxDistance"/> beside the real one there was none. A tunnel's limit runs on the register's own tunnel line (67), point for point. Pure, for tests.
    /// </summary>
    public static class TubeLimits
    {
        /// <summary>In a tunnel its own limit is looked for this far off (m): OSM's tunnels are drawn blind.</summary>
        public const double Reach = 30;
        /// <summary>A limit's line lies on a tunnel's within this (m; both are rounded to 0.5 m), in the same direction.</summary>
        public const double On = 1.5;

        /// <summary>The limits, those that run in and out of a tunnel cut at its ends, the pieces inside marked <see cref="SpeedLimitSegment.Tube"/>.</summary>
        public static List<SpeedLimitSegment> Mark(List<SpeedLimitSegment> limits, List<NvdbTubeRun> runs)
        {
            if (limits == null || runs.Count == 0) return limits;
            var marked = new List<SpeedLimitSegment>(limits.Count);
            var cuts = new List<double>();
            foreach (var l in limits)
            {
                var near = l.Tube || l.Points == null || l.Points.Count < 2 ? null : Near(l.Points, runs);
                if (near == null || near.Count == 0) { marked.Add(l); continue; }
                SpeedLimitSegment now = null; int first = marked.Count;
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    double2 a = At(l.Points[i]), ab = At(l.Points[i + 1]) - a; double len = math.length(ab); if (len < 1e-6) continue;
                    // Where a tunnel begins or ends on this piece it is cut.
                    cuts.Clear(); cuts.Add(0); cuts.Add(1);
                    foreach (var r in near)
                        foreach (var e in new[] { r.Points[0].xy, r.Points[r.Points.Count - 1].xy })
                        {
                            double t = math.dot(e - a, ab) / (len * len);
                            if (t * len > 1 && (1 - t) * len > 1 && math.distance(e, a + ab * t) < On) cuts.Add(t);
                        }
                    cuts.Sort();
                    for (int k = 0; k + 1 < cuts.Count; k++)
                    {
                        bool tube = InRun(a + ab * ((cuts[k] + cuts[k + 1]) / 2), ab / len, near);
                        double2 p = a + ab * cuts[k], q = a + ab * cuts[k + 1];
                        if (now == null || now.Tube != tube) marked.Add(now = new SpeedLimitSegment { Kmh = l.Kmh, Tube = tube, Points = new List<Utm33> { new Utm33(p.x, p.y) } });
                        now.Points.Add(new Utm33(q.x, q.y));
                    }
                }
                if (marked.Count == first + 1 && !marked[first].Tube) marked[first] = l;   // none of it: as it was
            }
            return marked;
        }

        static double2 At(Utm33 p) => new double2(p.E, p.N);

        static List<NvdbTubeRun> Near(List<Utm33> line, List<NvdbTubeRun> runs)
        {
            double2 lo = At(line[0]), hi = lo; foreach (var p in line) { lo = math.min(lo, At(p)); hi = math.max(hi, At(p)); }
            return runs.FindAll(r => r.Points.Count >= 2 && math.all(r.Min - On <= hi) && math.all(r.Max + On >= lo));
        }

        static bool InRun(double2 p, double2 dir, List<NvdbTubeRun> runs)
        {
            foreach (var r in runs)
                for (int i = 0; i + 1 < r.Points.Count; i++)
                {
                    double2 a = r.Points[i].xy, ab = r.Points[i + 1].xy - a; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                    if (math.abs(math.dot(ab, dir)) < 0.97 * math.sqrt(l2)) continue;
                    if (math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / l2)) < On) return true;
                }
            return false;
        }
    }
}
