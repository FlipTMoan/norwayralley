using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Tests.Edit.World
{
    /// <summary>Tracks are round (owner 2026-12-26: tram tracks "need to be more rounded, not edged like in oslo"): <see cref="RailCurve"/>.</summary>
    public class RailCurveTests
    {
        static RoadWay Way(long id, params double2[] p) { var w = new RoadWay { Id = id }; w.Tags["railway"] = "tram"; foreach (var q in p) w.Nodes.Add(new Utm33(500000 + q.x, 6600000 + q.y)); return w; }
        static double2 On(double r, double deg) => new double2(r * math.sin(math.radians(deg)), r * (1 - math.cos(math.radians(deg))));

        /// <summary>The largest turn at a point (degrees), and how far the line is from the given points' polyline at most (m).</summary>
        static (double turn, double off) Shape(List<double2> l, List<double2> raw)
        {
            double turn = 0, off = 0; for (int i = 1; i + 1 < l.Count; i++) turn = math.max(turn, math.degrees(math.acos(math.clamp(math.dot(math.normalize(l[i] - l[i - 1]), math.normalize(l[i + 1] - l[i])), -1, 1))));
            foreach (var p in l) { double d = 1e9; for (int i = 0; i + 1 < raw.Count; i++) { double2 a = raw[i], v = raw[i + 1] - a; d = math.min(d, math.distance(p, a + v * math.saturate(math.dot(p - a, v) / math.lengthsq(v)))); } off = math.max(off, d); }
            return (turn, off);
        }

        [Test]
        public void ABendOfAFewPointsIsRoundAndNearThem([Values(18, 25, 60, 300)] int radius, [Values(5, 10, 25)] int spacing)
        {
            double step = math.degrees((double)spacing / radius); if (step > 60) Assert.Ignore("a corner, no bend"); var p = new List<double2> { new double2(-60, 0), new double2(-20, 0) };
            for (double a = 0; a <= 90; a += step) p.Add(On(radius, a)); var end = p[p.Count - 1]; double last = math.floor(90 / step) * step; p.Add(end + 30 * new double2(math.cos(math.radians(last)), math.sin(math.radians(last))));
            var l = RailCurve.Smooth(p, out _, out _, out _); var (turn, off) = Shape(l, p);
            Assert.Less(turn, 5, "no corner to be seen"); Assert.LessOrEqual(off, RailCurve.Most + 0.03, "near OSM's line"); Assert.Less(math.distance(l[0], p[0]) + math.distance(l[l.Count - 1], p[p.Count - 1]), 1e-6);
        }

        [Test]
        public void WaysThatGoOnAreOneCurveAndMeet()
        {
            var a = Way(1, new double2(-40, 0), On(25, 0), On(25, 20)); var b = Way(2, On(25, 60), On(25, 40), On(25, 20)); var both = new RailCurve(new List<RoadWay> { b, a });   // the second is drawn the other way round
            var la = both.Line(a); var lb = both.Line(b); Assert.Less(math.distance(la[la.Count - 1], lb[lb.Count - 1]), 1e-6, "they meet");
            var one = new List<double2>(la); for (int i = lb.Count - 2; i >= 0; i--) one.Add(lb[i]); Assert.Less(Shape(one, la).turn, 5, "no corner where they meet");
        }

        [Test]
        public void ABranchGrowsOutOfItsTrack([Values] bool joined)
        {
            // a straight track, whole or cut at the switch, and a branch that leaves it at 8 degrees
            var s = new double2(0, 0); var ways = new List<RoadWay>(); if (joined) ways.Add(Way(1, new double2(-50, 0), s, new double2(50, 0))); else { ways.Add(Way(1, new double2(-50, 0), s)); ways.Add(Way(2, s, new double2(50, 0))); }
            var branch = Way(3, s, new double2(20, 2.8), new double2(38, 8)); ways.Add(branch); var c = new RailCurve(ways); var l = c.Line(branch); var o = new double2(500000, 6600000);
            Assert.Less(l[0].x - o.x, -1, "it begins before the switch"); Assert.Less(math.abs(l[0].y - o.y), 0.03, "on the track it leaves"); var d = math.normalize(l[1] - l[0]); Assert.Less(math.abs(d.y), math.sin(math.radians(3)), "along it");
            foreach (var w in ways) if (w.Id != 3) foreach (var p in c.Line(w)) Assert.Less(math.abs(p.y - o.y), 1e-6, "the track itself stays straight");
        }

        [Test]
        public void ALoopHasNoCorner()
        {
            var p = new List<double2>(); for (int a = 0; a <= 360; a += 24) p.Add(On(20, a)); var w = Way(1, p.ToArray()); var l = new RailCurve(new List<RoadWay> { w }).Line(w);
            var (turn, _) = Shape(l, l); Assert.Less(turn, 5); Assert.Less(math.distance(l[0], l[l.Count - 1]), 0.3); double join = math.dot(math.normalize(l[1] - l[0]), math.normalize(l[l.Count - 1] - l[l.Count - 2])); Assert.Greater(join, math.cos(math.radians(8)));
        }
    }
}
