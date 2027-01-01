using System.Collections.Generic;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The road a car in free drive most likely goes on along, for what is loaded and built first. It was a straight line from the car's nose until 1 Jan 2027: in the bends of Bjørvikatunnelen it ran out
    /// of the tube into a square the car never came to, that one was built first, and the car rolled into a stretch of tunnel not drawn yet (59.9066, 10.7440). On at a junction as the GPS mode goes
    /// (<see cref="GpsMatcher.StraightOn"/>); where no road is known (a square's links come with its roads), straight on from its end. Pure, for tests.
    /// </summary>
    public sealed class WayAhead
    {
        readonly RoadGraph roads;
        readonly GpsMatcher matcher;
        readonly List<RoadLink> near = new List<RoadLink>();
        readonly List<GpsLink> walked = new List<GpsLink>();
        public readonly List<Utm33> Points = new List<Utm33>();
        /// <summary>The metres of <see cref="Points"/> that lie on known road.</summary>
        public float Known { get; private set; }

        public WayAhead(RoadGraph roads) { this.roads = roads; matcher = new GpsMatcher(roads); }

        /// <summary>From <paramref name="at"/>, heading <paramref name="dir"/> (unit) at <paramref name="speed"/> m/s on road <paramref name="way"/> (0: the nearest), a point every <paramref name="step"/> m.</summary>
        public void Follow(Utm33 at, double2 dir, float speed, long way, float step, float length)
        {
            Points.Clear(); Known = 0f;
            var q = new double2(at.E, at.N); GpsLink l = null; double s = 0, best = double.PositiveInfinity;
            void Try(GpsLink g)
            {
                double x = g.Project(q, out double off); g.Pose(x, 0, out _, out var t);
                if (off > 15 || math.dot(t, dir) < 0.3) return;
                if (way != 0 && g.Link.Id != way) off += 20;   // (the road over or under it comes after its own)
                if (off < best) { best = off; l = g; s = x; }
            }
            // On one of the links of the last time, as nearly always; else among all (that looks at every link there is).
            foreach (var g in walked) Try(g);
            if (l == null || best > 15)
            {
                roads.LinksNear(q, 15, near);
                foreach (var o in near)
                {
                    Try(matcher.Of(o));
                    if (roads.LinksFrom(o.To) is IReadOnlyList<RoadLink> outs) foreach (var b in outs) if (GpsMatcher.Back(b, o)) Try(matcher.Of(b));
                }
            }
            walked.Clear(); if (l != null) walked.Add(l);
            double2 p = q, d = dir;
            for (float m = 0; m < length; m += step)
            {
                for (int i = 0; l != null && s > l.Length; i++)
                {
                    l.Pose(l.Length, 0, out p, out d); s -= l.Length; l = i < 200 ? matcher.StraightOn(l, speed) : null;
                    if (l != null) walked.Add(l);
                    if (l == null) p += d * s;
                }
                if (l != null) { l.Pose(s, 0, out p, out d); Known = m; }
                Points.Add(new Utm33(p.x, p.y));
                if (l != null) s += step; else p += d * step;
            }
        }
    }
}
