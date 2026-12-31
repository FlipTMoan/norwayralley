using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>Short dead ends are gravel (the baked mark, Roads/DeadEnds) and every road end is closed (RibbonMesh.Ends). Owner 2026-12-26.</summary>
    public class DeadEndTests
    {
        static RoadWay Way(long id, string kind, string surface, string dead, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            if (surface != null) w.Tags["surface"] = surface;
            if (dead != null) w.Tags[DeadEnds.Tag] = dead;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        // ---- the mark ----

        [Test]
        public void TheMarkIsReadAsStretchesOfTheWay()
        {
            var whole = DeadEnds.Of(Way(1, "residential", null, "1", 0, 0, 100, 0));
            Assert.IsTrue(DeadEnds.At(whole, 0f) && DeadEnds.At(whole, 50f) && DeadEnds.At(whole, 100f), "the whole way, its ends too");
            var tail = DeadEnds.Of(Way(1, "residential", null, "1-3", 0, 0, 100, 0, 150, 0, 200, 0));
            Assert.IsFalse(DeadEnds.At(tail, 60f)); Assert.IsFalse(DeadEnds.At(tail, 100f), "the junction it begins at keeps the road's surface");
            Assert.IsTrue(DeadEnds.At(tail, 101f) && DeadEnds.At(tail, 200f));
            var both = DeadEnds.Of(Way(1, "residential", null, "0-1,2-3", 0, 0, 100, 0, 150, 0, 200, 0));
            Assert.IsTrue(DeadEnds.At(both, 0f)); Assert.IsFalse(DeadEnds.At(both, 125f)); Assert.IsTrue(DeadEnds.At(both, 200f));
        }

        [Test]
        public void TheAsphaltRunsOnIntoTheMouth()
        {
            var way = DeadEnds.Of(Way(1, "residential", null, "1<", 0, 0, 100, 0));
            Assert.IsTrue(DeadEnds.InApron(way, 0f) && DeadEnds.InApron(way, 10f)); Assert.IsFalse(DeadEnds.InApron(way, 15f)); Assert.IsFalse(DeadEnds.InApron(way, 100f));
            var tail = DeadEnds.Of(Way(1, "residential", null, "0-1>,2-3<>", 0, 0, 100, 0, 150, 0, 168, 0));
            Assert.IsTrue(DeadEnds.InApron(tail, 95f)); Assert.IsFalse(DeadEnds.InApron(tail, 50f)); Assert.IsTrue(DeadEnds.InApron(tail, 155f)); Assert.IsFalse(DeadEnds.InApron(tail, 159f), "a third of a short one at most");
            Assert.IsFalse(DeadEnds.InApron(DeadEnds.Of(Way(1, "residential", null, "1", 0, 0, 100, 0)), 0f));
            var g = new RoadGraph();
            var lines = g.SetTile(Key, Data(Way(1, "secondary", "asphalt", null, 300, 500, 500, 500, 700, 500), Way(2, "residential", null, "1<", 500, 500, 500, 800)), Flat);
            int gravel = 0;
            foreach (var l in lines)
                if (l.Id == 2 && l.Paved) { Assert.AreEqual(10f, l.Samples[l.Samples.Count - 1].S, 0.6f); Assert.AreEqual(0, l.Style & RoadMarkings.KerbBit, "the mouth has no kerb of its own"); Assert.AreNotEqual(0, l.Style & RoadMarkings.UnmarkedBit); }
                else if (l.Id == 2) { gravel++; Assert.Greater(l.Length, 280f); }
            Assert.AreEqual(1, gravel);
        }

        [Test]
        public void ATaggedSurfaceGoesBeforeTheMarkAndABadMarkIsNone()
        {
            Assert.IsNull(DeadEnds.Of(Way(1, "residential", "asphalt", "1", 0, 0, 100, 0)));
            Assert.IsNull(DeadEnds.Of(Way(1, "residential", null, null, 0, 0, 100, 0)));
            foreach (var bad in new[] { "", "x", "3-1", "0-9", "1-", "-1", "<" }) Assert.IsNull(DeadEnds.Of(Way(1, "residential", null, bad, 0, 0, 100, 0)), bad);
            Assert.IsFalse(DeadEnds.At(null, 5f));
        }

        // ---- in the road graph ----

        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        [Test]
        public void AMarkedStreetIsGravelWithoutKerbOrLines()
        {
            var g = new RoadGraph();
            var lines = g.SetTile(Key, Data(Way(1, "secondary", "asphalt", null, 300, 500, 500, 500, 700, 500), Way(2, "residential", null, "1", 500, 500, 500, 800),
                Way(3, "residential", null, null, 600, 500, 600, 800)), Flat);
            foreach (var l in lines)
            {
                if (l.Id == 2) { Assert.IsFalse(l.Paved, "marked"); Assert.AreEqual(0, l.Style & RoadMarkings.KerbBit, "no kerb"); }
                else Assert.IsTrue(l.Paved, $"way {l.Id} keeps its asphalt");
            }
            Assert.IsTrue(g.Nearest(new Utm33(500, 700), 5, RoadLayer.Ground, out var h)); Assert.AreEqual(Surface.Gravel, h.Surface, "driven as gravel");
            Assert.IsTrue(g.Nearest(new Utm33(600, 700), 5, RoadLayer.Ground, out h)); Assert.AreEqual(Surface.Asphalt, h.Surface);
        }

        [Test]
        public void ARegisteredSurfaceGoesBeforeTheMark()
        {
            var nvdb = new RoadSurfaceLine { Kind = Surface.Asphalt, Points = new List<Utm33> { new Utm33(500, 500), new Utm33(500, 800) } };
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, "secondary", "asphalt", null, 300, 500, 500, 500, 700, 500), Way(2, "residential", null, "1", 500, 500, 500, 800)), Flat, new List<RoadSurfaceLine> { nvdb });
            foreach (var l in lines) if (l.Id == 2) Assert.IsTrue(l.Paved, "NVDB has asphalt there");
        }

        // ---- ends closed ----

        /// <summary>Edges of the drawn mesh with one triangle only, but the ends' and skirts' own foot (UV0.x at the skirt: buried): (either end, height).</summary>
        static List<(double2 at, float y)> OpenEdges(Mesh m, Utm33 origin)
        {
            var v = m.vertices; var uv = RoadVertex.UVs(m, 0); var uv1 = RoadVertex.UVs(m, 1);
            // Vertices at one place are one: seams between a ribbon and its end are no openings.
            var ids = new Dictionary<(int, int, int), int>(); var id = new int[v.Length];
            for (int i = 0; i < v.Length; i++) { var k = ((int)math.round(v[i].x * 200), (int)math.round(v[i].y * 200), (int)math.round(v[i].z * 200)); if (!ids.TryGetValue(k, out id[i])) ids[k] = id[i] = ids.Count; }
            var edges = new Dictionary<(int, int), (int n, int a, int b)>();
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var t = m.GetTriangles(s);
                for (int i = 0; i < t.Length; i += 3)
                    for (int k = 0; k < 3; k++)
                    {
                        int a = t[i + k], b = t[i + (k + 1) % 3]; var key = id[a] < id[b] ? (id[a], id[b]) : (id[b], id[a]);
                        if (key.Item1 == key.Item2) continue;
                        edges[key] = edges.TryGetValue(key, out var e) ? (e.n + 1, e.a, e.b) : (1, a, b);
                    }
            }
            var open = new List<(double2, float)>();
            foreach (var e in edges.Values)
                if (e.n == 1) foreach (int i in new[] { e.a, e.b }) open.Add((new double2(origin.E + v[i].x, origin.N + v[i].z), v[i].y));   // both ends: an edge may be 60 m long (RibbonMesh.Thin)
            return open;
        }

        static int OverTheGround(Mesh m, float ground)
        {
            int n = 0;
            foreach (var (_, y) in OpenEdges(m, Key.Origin)) if (y > ground + 0.02f) n++;
            return n;
        }

        [TestCase("residential", 0.0)] [TestCase("track", 0.0)] [TestCase("unclassified", 0.12)]
        public void ABlindEndIsRoundedDownIntoTheGround(string kind, double grade)
        {
            float Slope(Utm33 p) => 100f + (float)(grade * (p.E - 500));
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, kind, null, null, 500, 500, 600, 500)), Slope);
            var mesh = RibbonMesh.Build(lines, Key.Origin);
            Assert.AreEqual(2, RibbonMesh.LastRoundEnds); Assert.AreEqual(0, RibbonMesh.LastFlatEnds);
            float half = lines[0].Lanes.Half, y1 = lines[0].Samples[lines[0].Samples.Count - 1].RoadY;
            foreach (var (at, y) in OpenEdges(mesh, Key.Origin))
            {
                float road = math.lerp(lines[0].Samples[0].RoadY, y1, (float)math.saturate((at.x - 500) / 100));
                Assert.Less(y, road + RoadConstants.RoadLift, $"an open edge over the ground at {at}");
            }
            // The drawn end is the surface the car stands on there: the ribbon's cross section by the distance to the end point.
            foreach (var p in mesh.vertices)
            {
                double2 q = new double2(Key.Origin.E + p.x, Key.Origin.N + p.z); double d = math.distance(q, new double2(600, 500));
                if (q.x < 600.01 || d > RoadConstants.FlatHalf(half) + 0.01 || half > RibbonMesh.EndReach) continue;
                Assert.AreEqual(y1 + RoadConstants.RoadLift + RoadConstants.SurfaceLift((float)d, half), p.y, 0.011f, $"{d:0.00} m from the end");
            }
            Assert.Greater(mesh.bounds.max.x + Key.Origin.E, 600 + math.min(half, RibbonMesh.EndReach) + RoadConstants.ShoulderOf(half), "it reaches past the way's end");
            RibbonMesh.CloseEnds = false;
            try { Assert.Greater(OverTheGround(RibbonMesh.Build(lines, Key.Origin), 100.1f + (float)(grade * 100)), 0, "before: an open edge"); } finally { RibbonMesh.CloseEnds = true; }
        }

        [Test]
        public void TheSkirtReachesTheGroundWhereItFallsAway()
        {
            // The ground falls 1 : 1 south of the road from 3 m off its line, and is level to the north.
            float Ground(Utm33 p) => 100f - (float)math.max(0, 497 - p.N);
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, "track", null, null, 400, 500, 600, 500)), Flat);
            float edge = lines[0].Lanes.Half + RoadConstants.ShoulderOf(lines[0].Lanes.Half); int feet = 0;
            foreach (var p in RibbonMesh.Build(lines, Key.Origin, null, null, null, Ground).vertices)
            {
                double n = Key.Origin.N + p.z, e = Key.Origin.E + p.x;
                if (e < 401 || e > 599 || n > 500 - edge - 0.1) continue;
                feet++; Assert.Less(p.y, Ground(new Utm33(e, n)) - 0.3f, "the foot is in the ground");
            }
            Assert.Greater(feet, 0);
        }

        [Test]
        public void RoadsThatGoOnGetNoRoundEnd()
        {
            // Two ways end to end, the second of another surface: two blind ends in all, nothing between them stands open.
            var mesh = RibbonMesh.Build(new RoadGraph().SetTile(Key, Data(Way(1, "residential", "asphalt", null, 400, 500, 500, 500), Way(2, "residential", "gravel", null, 500, 500, 600, 500)), Flat), Key.Origin);
            Assert.AreEqual(2, RibbonMesh.LastRoundEnds);
            Assert.AreEqual(0, OverTheGround(mesh, 100f + RoadConstants.RoadLift));
        }

        [Test]
        public void EndsThatNearlyMeetGetNoMoundBetweenThem()
        {
            // One node in the map, 0.22 m apart in the network (Michael Krohns gate, Bergen).
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, "primary", "asphalt", null, 400, 500, 500, 500), Way(2, "primary", "asphalt", null, 500.2, 500.1, 600, 500)), Flat);
            RibbonMesh.Build(lines, Key.Origin);
            Assert.AreEqual(2, RibbonMesh.LastRoundEnds, "the two far ends only");
        }

        [Test]
        public void ARoundEndStaysOffALowerRoadsLane()
        {
            // A pedestrian street ends 6.7 m from the middle of a street 1.6 m lower (Allehelgens gate, Bergen).
            float Terrace(Utm33 p) => p.N > 504.5 ? 101.6f : 100f;
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, "primary", "asphalt", null, 400, 500, 600, 500), Way(2, "pedestrian", "asphalt", null, 500, 506.7, 500, 540)), Terrace);
            float half = 0; foreach (var l in lines) if (l.Id == 1) half = l.Lanes.Half;
            var mesh = RibbonMesh.Build(lines, Key.Origin, null, null, null, Terrace);
            var v = mesh.vertices; var t = mesh.triangles; int over = 0;
            for (int i = 0; i < t.Length; i += 3)
                for (int k = 1; k < 10; k++) for (int j = 1; j + k < 10; j++)
                {
                    var p = v[t[i]] + (v[t[i + 1]] - v[t[i]]) * (k / 10f) + (v[t[i + 2]] - v[t[i]]) * (j / 10f);
                    if (math.abs(Key.Origin.N + p.z - 500) < half - 0.1 && math.abs(Key.Origin.E + p.x - 500) < 15 && p.y > 101f) over++;   // the street itself lies 0.8 m over this ground
                }
            Assert.AreEqual(0, over, "nothing of the end stands over the street");
        }

        [Test]
        public void ATilesBorderIsClosedToo()
        {
            var lines = new RoadGraph().SetTile(Key, Data(Way(1, "residential", null, null, 400, 500, 600, 500)), Flat);
            var mesh = RibbonMesh.Build(lines, Key.Origin, new Bounds25833(0, 0, 500, 1000));
            Assert.AreEqual(1, RibbonMesh.LastRoundEnds); Assert.AreEqual(1, RibbonMesh.LastFlatEnds, "straight down where the next tile goes on");
            Assert.AreEqual(0, OverTheGround(mesh, 100f + RoadConstants.RoadLift));
        }

        [Test]
        public void AnEndInACarParkIsNotRounded()
        {
            var park = new RoadArea { Id = 5, Kind = "parking" }; park.Tags["amenity"] = "parking";
            foreach (var (e, n) in new[] { (590.0, 480.0), (630.0, 480.0), (630.0, 520.0), (590.0, 520.0), (590.0, 480.0) }) park.Outer.Add(new Utm33(e, n));
            RibbonMesh.Build(new RoadGraph().SetTile(Key, Data(Way(1, "service", null, null, 500, 500, 600, 500)), Flat), Key.Origin, null, null, new List<RoadArea> { park }, Flat);
            Assert.AreEqual(1, RibbonMesh.LastRoundEnds, "the other end only");
        }
    }
}
