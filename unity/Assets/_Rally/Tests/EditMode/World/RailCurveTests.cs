using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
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

        /// <summary>The map bundle keeps a place to 0.44 m north and 0.22 m east; with a point every metre and a half that made a track snake (Storgata, Oslo). It is taken out: straight is straight, a bend one bend.</summary>
        [Test]
        public void TheBundlesRoundingIsTakenOut([Values(0, 25, 80)] int radius)
        {
            var exact = new List<double2>(); for (double s = 0; s < 60; s += 1.5) exact.Add(radius == 0 ? new double2(s * 0.8, s * 0.6) : s < 30 ? new double2(s, 0) : new double2(30, 0) + On(radius, math.degrees((s - 30) / radius)));
            var p = new List<double2>(); foreach (var q in exact) p.Add(math.round(q / new double2(0.22, 0.44)) * new double2(0.22, 0.44)); var w = Way(1, p.ToArray()); var l = new RailCurve(new List<RoadWay> { w }).Line(w); var o = new double2(500000, 6600000);
            Assert.Greater(Shape(p, p).turn, 15, "the rounding alone"); double most = 0, back = 0, all = 0;
            for (int i = 2; i + 2 < l.Count; i++) { double2 u = l[i] - l[i - 1], v = l[i + 1] - l[i]; double t = math.degrees(math.atan2(u.x * v.y - u.y * v.x, math.dot(u, v))); most = math.max(most, math.abs(t)); all += t; back += math.min(0, t); }
            Assert.Less(most, 5, "no corner"); Assert.Less(math.abs(radius == 0 ? all : back), 5, "never bends back"); foreach (var q in l) { double d = 1e9; for (int i = 0; i + 1 < exact.Count; i++) { double2 a = exact[i], v = exact[i + 1] - a; d = math.min(d, math.distance(q - o, a + v * math.saturate(math.dot(q - o - a, v) / math.lengthsq(v)))); } Assert.Less(d, 0.35, "near the exact line"); }
        }

        /// <summary>The rails of a bend in a street: 7 cm heads one gauge apart all the way, no gap or corner between their pieces, and few vertices on a straight.</summary>
        [Test]
        public void TheRailsOfABendJoinAndKeepTheirGauge()
        {
            var key = new TileKey(TileKind.Coarse, 250, 3300); var o = new double2(key.Origin.E + 300, key.Origin.N + 300); RoadWay At(params double2[] p) { var w = new RoadWay { Id = 1 }; w.Tags["railway"] = "tram"; foreach (var q in p) w.Nodes.Add(new Utm33(o.x + q.x, o.y + q.y)); return w; }
            var bend = At(new double2(-60, 0), On(25, 0), On(25, 22), On(25, 45), On(25, 67), On(25, 90), On(25, 90) + new double2(0, 60)); var rails = new List<RoadWay> { bend };
            float Flat(double2 p, out bool street) { street = true; return 100f; } var mesh = RailMesh.Build(rails, key.Origin, key.Bounds, Flat, out float metres); var straight = RailMesh.Build(new List<RoadWay> { At(new double2(0, 0), new double2(200, 0)) }, key.Origin, key.Bounds, Flat, out _);
            try
            {
                Assert.AreEqual(159, metres, 3); Assert.AreEqual(2, mesh.subMeshCount); Assert.AreEqual(0u, mesh.GetIndexCount(0), "nothing stands"); Assert.Less(straight.vertexCount, 8 * 20, "a straight is a few long pieces"); Assert.Less(mesh.vertexCount, 8 * 90);
                // the inner edges of the two heads lie half a gauge from the curve, everywhere along the strips
                var line = new RailCurve(rails).Line(bend); var v = mesh.vertices; var tri = mesh.GetTriangles(1); var uv = mesh.uv; int n = 0;
                double Off(double2 p) { double d = 1e9; for (int i = 0; i + 1 < line.Count; i++) { double2 a = line[i], u = line[i + 1] - a; d = math.min(d, math.distance(p, a + u * math.saturate(math.dot(p - a, u) / math.lengthsq(u)))); } return d; }
                for (int k = 0; k < tri.Length; k += 3) { var m = (v[tri[k]] + v[tri[k + 1]] + v[tri[k + 2]]) / 3f; double d = Off(new double2(m.x + key.Origin.E, m.z + key.Origin.N)); Assert.That(d, Is.InRange(RailMesh.Gauge * 0.5 - RailMesh.GrooveWidth - 0.02, RailMesh.Gauge * 0.5 + RailMesh.HeadWidth + 0.02)); n++; }
                Assert.Greater(n, 100); foreach (var q in v) Assert.AreEqual(100f + RailMesh.Lift, q.y, 1e-3f); foreach (var q in uv) Assert.That(math.length((float2)q), Is.InRange(0.01f, 0.07f), "its place across the rail");
            }
            finally { UnityEngine.Object.DestroyImmediate(mesh); UnityEngine.Object.DestroyImmediate(straight); }
        }
    }
}
