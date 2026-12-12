using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>The near scenery (tasks/plan_20261212_shores.md): shore weights, boulder / reed / fence rules, power line placement, the cell builder on a fake world.</summary>
    public class SceneryTests
    {
        // ---- rules ----------------------------------------------------------------------------------------------------

        [Test]
        public void LakeShoreIsWetAtTheWaterlineStonyInlandAndNothingFarOrHigh()
        {
            Assert.Greater(SceneryRules.LakeShore(0.5f, 0.05f).x, 0.8f, "wet at the waterline");
            Assert.Greater(SceneryRules.LakeShore(0.5f, -0.2f).x, 0.5f, "the wet band runs on under the water's edge");
            Assert.Greater(SceneryRules.LakeShore(3f, 0.8f).y, 0.5f, "a stony rim a few metres in");
            Assert.Less(SceneryRules.LakeShore(3f, 0.8f).x, 0.05f, "dry 0.8 m over the lake");
            Assert.AreEqual(0f, math.cmax(SceneryRules.LakeShore(12f, 0.2f)), "nothing 12 m from the shore");
            Assert.AreEqual(0f, math.cmax(SceneryRules.LakeShore(2f, 4f)), "nothing up a steep bank");
            Assert.AreEqual(0f, math.cmax(SceneryRules.LakeShore(2f, -2f)), "nothing deep under the water");
        }

        [Test]
        public void SeaShoreHasATidalBandAndARockRimByHeight()
        {
            Assert.Greater(SceneryRules.SeaShore(0.4f).x, 0.8f);
            Assert.Greater(SceneryRules.SeaShore(1.8f).y, 0.3f);
            Assert.Less(SceneryRules.SeaShore(1.8f).x, 0.05f);
            Assert.AreEqual(0f, math.cmax(SceneryRules.SeaShore(5f)));
            Assert.AreEqual(0f, math.cmax(SceneryRules.SeaShore(1.0f, 0.01f)), "a flat field 1 m over the sea is ~100 m from it: no band");
            Assert.Greater(SceneryRules.SeaShore(0.3f, 0.05f).x, 0.3f, "a gentle beach is wet near the water");
        }

        [Test]
        public void BouldersFollowLandCoverSlopeAndShore()
        {
            float rock = SceneryRules.BoulderChance(LandcoverSplat.Rock, 0.2f, 500, 1000, 0);
            float forest = SceneryRules.BoulderChance(LandcoverSplat.Forest, 0.2f, 500, 1000, 0);
            float field = SceneryRules.BoulderChance(LandcoverSplat.Field, 0.2f, 500, 1000, 0);
            Assert.Greater(rock, forest); Assert.Greater(forest, field); Assert.Greater(field, 0f);
            Assert.AreEqual(0f, SceneryRules.BoulderChance(LandcoverSplat.Glacier, 0.2f, 500, 1000, 1));
            Assert.AreEqual(0f, SceneryRules.BoulderChance(LandcoverSplat.Water, 0.2f, 500, 1000, 0), "none out in a lake");
            Assert.Greater(SceneryRules.BoulderChance(LandcoverSplat.Open, 0.2f, 1200, 1000, 0), SceneryRules.BoulderChance(LandcoverSplat.Open, 0.2f, 500, 1000, 0), "more above the tree line");
            Assert.Greater(SceneryRules.BoulderChance(LandcoverSplat.Forest, 0.7f, 500, 1000, 0), forest, "more on a slope");
            Assert.Less(SceneryRules.BoulderChance(LandcoverSplat.Forest, 2.5f, 500, 1000, 0), SceneryRules.BoulderChance(LandcoverSplat.Forest, 0.7f, 500, 1000, 0), "fewer on a cliff");
            Assert.Greater(SceneryRules.BoulderChance(LandcoverSplat.Pasture, 0.1f, 500, 1000, 1), 0.05f, "shore stones");
            Assert.LessOrEqual(SceneryRules.BoulderChance(LandcoverSplat.Rock, 0.8f, 1500, 1000, 1), 0.2f, "the builder's early-out assumes at most 0.2");
            for (float u = 0; u <= 1; u += 0.1f)
            {
                Assert.That(SceneryRules.BoulderRadius(u, 0.5f, LandcoverSplat.Forest, 0), Is.InRange(0.2f, 1.9f));
                Assert.That(SceneryRules.BoulderRadius(u, 0.005f, LandcoverSplat.Forest, 0), Is.InRange(1.6f, 2.7f), "an erratic");
            }
        }

        [Test]
        public void ReedsGrowOnlyInCalmShallowGentleWaterBelowTheTreeLineAwayFromRoads()
        {
            Assert.IsTrue(SceneryRules.Reed(-0.2f, 0.03f, 200, 1000, 20, 1f, 0.1f));
            Assert.IsFalse(SceneryRules.Reed(-0.9f, 0.03f, 200, 1000, 20, 1f, 0.1f), "too deep");
            Assert.IsFalse(SceneryRules.Reed(0.6f, 0.03f, 200, 1000, 20, 1f, 0.1f), "on dry land");
            Assert.IsFalse(SceneryRules.Reed(-0.2f, 0.3f, 200, 1000, 20, 1f, 0.1f), "a steep shore");
            Assert.IsFalse(SceneryRules.Reed(-0.2f, 0.03f, 980, 1000, 20, 1f, 0.1f), "near the tree line");
            Assert.IsFalse(SceneryRules.Reed(-0.2f, 0.03f, 200, 1000, 1, 1f, 0.1f), "by a road");
            Assert.IsFalse(SceneryRules.Reed(-0.2f, 0.03f, 200, 1000, 20, 0.2f, 0.1f), "between the clumps");
        }

        [Test]
        public void FencedFieldsAreAStableShare()
        {
            int meadow = 0, farm = 0;
            for (long id = 1; id <= 20000; id++) { if (SceneryRules.Fenced(id * 7919, "meadow")) meadow++; if (SceneryRules.Fenced(id * 7919, "farmland")) farm++; }
            Assert.That(meadow / 20000f, Is.InRange(0.72f, 0.78f));
            Assert.That(farm / 20000f, Is.InRange(0.37f, 0.43f));
            Assert.IsFalse(SceneryRules.Fenced(12345, "forest"));
            Assert.AreEqual(SceneryRules.Fenced(98765432101, "meadow"), SceneryRules.Fenced(98765432101, "meadow"));
        }

        [Test]
        public void WiresSagAFewPercentOfTheSpan()
        {
            Assert.AreEqual(1.5f, SceneryRules.Sag(60, false), 1e-4f);
            Assert.AreEqual(9f, SceneryRules.Sag(300, true), 1e-4f);
            Assert.AreEqual(12f, SceneryRules.Sag(900, true), 1e-4f, "capped");
            Assert.AreEqual(3, SceneryRules.Spans(200, false));
            Assert.AreEqual(1, SceneryRules.Spans(200, true));
        }

        // ---- power lines ----------------------------------------------------------------------------------------------

        [Test]
        public void PowerPolesAndSpansAreDrawnOnceAcrossTiles()
        {
            var a = new Utm33(262144 + 1000, 6649088 + 500);
            var f = new Features();
            f.PowerLines.Add(new PowerLine { Id = 1, Kind = "minor_line", Points = new List<Utm33> { a, a + new double2(1500, 300), a + new double2(2600, 1200) } });
            f.PowerLines.Add(new PowerLine { Id = 2, Kind = "line", Points = new List<Utm33> { a + new double2(0, 100), a + new double2(3000, 100) } });
            var poles = new List<PowerPole>(); var wires = new List<WireSpan>();
            int minor = 0, line = 0, spans = 0;
            float longestMinor = 0;
            foreach (var t in new[] { new TileKey(TileKind.Coarse, 128, 3246), new TileKey(TileKind.Coarse, 129, 3246), new TileKey(TileKind.Coarse, 128, 3247), new TileKey(TileKind.Coarse, 129, 3247) })
            {
                PowerLines.Build(f, t.Origin, t.SizeM, poles, wires);
                foreach (var p in poles) { if (p.Tower) line++; else minor++; Assert.AreEqual(1f, math.length(p.Across), 1e-3f); }
                spans += wires.Count;
                foreach (var w in wires) if (w.Radius < 0.01f) longestMinor = math.max(longestMinor, math.distance(w.RootA, w.RootB));
            }
            int minorExpected = SceneryRules.Spans(math.length(new float2(1500, 300)), false) + SceneryRules.Spans(math.length(new float2(1100, 900)), false) + 1;
            int lineExpected = SceneryRules.Spans(3000, true) + 1;
            Assert.AreEqual(minorExpected, minor, "every H-pole once");
            Assert.AreEqual(lineExpected, line, "every tower once");
            Assert.AreEqual(3 * (minorExpected - 1) + 3 * (lineExpected - 1), spans, "three conductors a span, each span once");
            Assert.LessOrEqual(longestMinor, SceneryRules.MinorSpan + 0.01f);
        }

        // ---- the cell builder on a fake world -------------------------------------------------------------------------

        static readonly Utm33 Origin = new Utm33(262144, 6649088);   // a multiple of 128 (and of 2048 in E)

        sealed class FakeWorld : ISceneryWorld
        {
            public readonly List<(double2 a, double2 b, float half)> Roads = new List<(double2, double2, float)>();
            public byte Cls = LandcoverSplat.Open;
            public float Level = 100f;
            public double2 LakeMin, LakeMax;   // a square lake
            public bool Lake;
            public Features Features = new Features();
            public int GroundReads;
            public bool Ready(Utm33 p) => true;
            public void Segments(Bounds25833 b, Utm33 o, List<CarveSegment> output)
            {
                foreach (var (a, bb, half) in Roads)
                    output.Add(new CarveSegment { A = (float2)(a - new double2(o.E, o.N)), B = (float2)(bb - new double2(o.E, o.N)), Ha = Level + 1, Hb = Level + 1, HalfWidth = RoadConstants.FlatHalf(half) + RoadConstants.CarveApron, Shoulder = 2f });
            }
            public bool InLake(Utm33 p) => Lake && p.E > LakeMin.x && p.E < LakeMax.x && p.N > LakeMin.y && p.N < LakeMax.y;
            public float Ground(Utm33 p)
            {
                GroundReads++;
                if (InLake(p)) return Level - 0.5f;
                if (!Lake) return Level + 5;
                double dx = math.max(0, math.max(LakeMin.x - p.E, p.E - LakeMax.x)), dy = math.max(0, math.max(LakeMin.y - p.N, p.N - LakeMax.y));
                return Level + 0.05f + 0.03f * (float)math.sqrt(dx * dx + dy * dy);
            }
            public Color32 Cover(Utm33 p) => new Color32(0, 0, (byte)((InLake(p) ? LandcoverSplat.Water : Cls) * LandcoverSplat.ClassStep), 255);
            public float TreeLine(Utm33 p) => 1000f;
            public float SnowLine(Utm33 p) => 2000f;
            public void Obstacles(Bounds25833 b, List<double3> output) { }
            public void Houses(Bounds25833 b, List<FootprintBox> output) { }
            public Features FeaturesAt(Utm33 p) => Features;
            public void Shores(Bounds25833 b, Utm33 anchor, List<ShoreEdge> output)
            {
                if (!Lake) return;
                var c = new[] { LakeMin, new double2(LakeMax.x, LakeMin.y), LakeMax, new double2(LakeMin.x, LakeMax.y) };
                for (int i = 0; i < 4; i++)
                    output.Add(new ShoreEdge { A = (float2)(c[i] - new double2(anchor.E, anchor.N)), B = (float2)(c[(i + 1) % 4] - new double2(anchor.E, anchor.N)), Level = Level, Calm = true });
            }
        }

        static float DistToBox(double2 p, double2 lo, double2 hi)
        {
            bool inside = p.x > lo.x && p.x < hi.x && p.y > lo.y && p.y < hi.y;
            if (inside) return (float)math.min(math.min(p.x - lo.x, hi.x - p.x), math.min(p.y - lo.y, hi.y - p.y));
            double dx = math.max(0, math.max(lo.x - p.x, p.x - hi.x)), dy = math.max(0, math.max(lo.y - p.y, p.y - hi.y));
            return (float)math.sqrt(dx * dx + dy * dy);
        }

        [Test]
        public void ALakeGetsAShoreBandReedsAndShoreStonesButNotOnTheRoad()
        {
            var w = new FakeWorld { Lake = true, Cls = LandcoverSplat.Pasture, LakeMin = new double2(Origin.E + 30, Origin.N + 40), LakeMax = new double2(Origin.E + 100, Origin.N + 110) };
            w.Roads.Add((new double2(Origin.E - 100, Origin.N + 20), new double2(Origin.E + 300, Origin.N + 20), 3f));
            var o = new SceneryCellData();
            SceneryBuilder.Build(w, Origin, SceneryLayer.CellM, o, new SceneryBuilder.Scratch());
            Assert.Greater(o.ShoreIdx.Count, 300, "a shore patch around the lake");
            foreach (var v in o.ShoreVerts)
            {
                var p = new double2(Origin.E + v.Pos.x, Origin.N + v.Pos.y);
                if (v.W.r > 0 || v.W.g > 0) Assert.Less(DistToBox(p, w.LakeMin, w.LakeMax), SceneryRules.ShoreSearch + 0.01f);
                if (math.abs(p.y - (Origin.N + 20)) < RoadConstants.FlatHalf(3f) - 0.5) Assert.AreEqual(0, v.W.r + v.W.g, "nothing on the road");
            }
            Assert.Greater(o.Reeds.Count, 10, "reeds at the calm, shallow edge");
            foreach (var r in o.Reeds)
                Assert.Less(DistToBox(new double2(Origin.E + r.Pos.x, Origin.N + r.Pos.y), w.LakeMin, w.LakeMax), 4.01f);
            foreach (var b in o.Boulders)
            {
                float edge = math.abs(b.Pos.y - 20f) - RoadConstants.FlatHalf(3f);
                Assert.Greater(edge, b.Radius + 1.49f, "no boulder on or by the road");
            }
        }

        [Test]
        public void ACellBuiltInStepsIsTheSameAsAtOnceAndEachStepIsSmall()
        {
            // A lake with reeds and shore stones, a road and a fenced field crossing the cell: every phase has work.
            var w = new FakeWorld { Lake = true, Cls = LandcoverSplat.Pasture, LakeMin = new double2(Origin.E + 30, Origin.N + 40), LakeMax = new double2(Origin.E + 100, Origin.N + 110) };
            w.Roads.Add((new double2(Origin.E - 100, Origin.N + 20), new double2(Origin.E + 300, Origin.N + 20), 3f));
            long id = 1; while (!SceneryRules.Fenced(id, "meadow")) id++;
            w.Features.Areas.Add(new Area { Kind = "meadow", Id = id, Rings = new List<List<Utm33>> { new List<Utm33> { new Utm33(Origin.E - 50, Origin.N + 26), new Utm33(Origin.E + 200, Origin.N + 26), new Utm33(Origin.E + 200, Origin.N + 36), new Utm33(Origin.E - 50, Origin.N + 36) } } });
            var whole = new SceneryCellData();
            SceneryBuilder.Build(w, Origin, SceneryLayer.CellM, whole, new SceneryBuilder.Scratch());
            var sliced = new SceneryCellData();
            var steps = SceneryBuilder.Steps(w, Origin, SceneryLayer.CellM, sliced, new SceneryBuilder.Scratch());
            int n = 0, mostReads = 0;
            for (;;)
            {
                w.GroundReads = 0;
                bool more = steps.MoveNext();
                mostReads = math.max(mostReads, w.GroundReads);
                if (!more) break;
                n++;
            }
            Assert.Greater(n, 100, "a shore cell takes many small steps");
            Assert.LessOrEqual(mostReads, 33, "at most one row of the height lattice in one step");
            Assert.Greater(whole.Boulders.Count + whole.Reeds.Count, 10);
            Assert.Greater(whole.Posts.Count, 5);
            Assert.AreEqual(whole.ShoreVerts.Count, sliced.ShoreVerts.Count);
            CollectionAssert.AreEqual(whole.ShoreIdx, sliced.ShoreIdx);
            Assert.AreEqual(whole.Boulders.Count, sliced.Boulders.Count);
            for (int i = 0; i < whole.Boulders.Count; i++) Assert.AreEqual(whole.Boulders[i].Pos, sliced.Boulders[i].Pos);
            Assert.AreEqual(whole.Reeds.Count, sliced.Reeds.Count);
            Assert.AreEqual(whole.Posts.Count, sliced.Posts.Count);
            Assert.AreEqual(whole.Wires.Count, sliced.Wires.Count);
            for (int i = 0; i < whole.Posts.Count; i++) Assert.AreEqual(whole.Posts[i].Pos, sliced.Posts[i].Pos);

            // Power lines: the same poles and spans in steps as at once.
            var f = new Features();
            var a = new Utm33(262144 + 100, 6649088 + 100);
            for (int l = 0; l < 6; l++) f.PowerLines.Add(new PowerLine { Id = l, Kind = "minor_line", Points = new List<Utm33> { a + new double2(0, l * 50), a + new double2(1800, l * 50 + 300) } });
            var tile = new TileKey(TileKind.Coarse, 128, 3246);
            var p1 = new List<PowerPole>(); var w1 = new List<WireSpan>(); var p2 = new List<PowerPole>(); var w2 = new List<WireSpan>();
            PowerLines.Build(f, tile.Origin, tile.SizeM, p1, w1);
            var ps = PowerLines.Steps(f, tile.Origin, tile.SizeM, p2, w2);
            while (ps.MoveNext()) { }
            Assert.AreEqual(p1.Count, p2.Count); Assert.AreEqual(w1.Count, w2.Count);
            for (int i = 0; i < p1.Count; i++) Assert.AreEqual(p1[i].Pos, p2[i].Pos);
        }

        [Test]
        public void BouldersAreDenseOnBareRockAndTheSameEveryBuild()
        {
            var w = new FakeWorld { Cls = LandcoverSplat.Rock };
            var a = new SceneryCellData(); var b = new SceneryCellData();
            SceneryBuilder.Build(w, Origin, SceneryLayer.CellM, a, new SceneryBuilder.Scratch());
            SceneryBuilder.Build(w, Origin, SceneryLayer.CellM, b, new SceneryBuilder.Scratch());
            Assert.Greater(a.Boulders.Count, 40);
            Assert.AreEqual(a.Boulders.Count, b.Boulders.Count);
            for (int i = 0; i < a.Boulders.Count; i++) Assert.AreEqual(a.Boulders[i].Pos, b.Boulders[i].Pos);
            var f = new FakeWorld { Cls = LandcoverSplat.Field };
            var c = new SceneryCellData();
            SceneryBuilder.Build(f, Origin, SceneryLayer.CellM, c, new SceneryBuilder.Scratch());
            Assert.Less(c.Boulders.Count, 5, "fields are cleared of stones");
            Assert.AreEqual(0, c.ShoreIdx.Count, "no water, no shore");
        }

        [Test]
        public void AFencedFieldNearARoadGetsPostsAndWiresOnceAcrossCellsAndAGapAtTheRoad()
        {
            var w = new FakeWorld { Cls = LandcoverSplat.Field };
            w.Roads.Add((new double2(Origin.E + 60, Origin.N - 100), new double2(Origin.E + 60, Origin.N + 400), 3f));   // a road north-south through the field
            long id = 1; while (!SceneryRules.Fenced(id, "meadow")) id++;
            var ring = new List<Utm33> { new Utm33(Origin.E + 20, Origin.N + 30), new Utm33(Origin.E + 230, Origin.N + 30), new Utm33(Origin.E + 230, Origin.N + 90), new Utm33(Origin.E + 20, Origin.N + 90), new Utm33(Origin.E + 20, Origin.N + 30) };
            w.Features.Areas.Add(new Area { Kind = "meadow", Id = id, Rings = new List<List<Utm33>> { ring } });
            // the same border again as a second field (shared edge: drawn once)
            w.Features.Areas.Add(new Area { Kind = "meadow", Id = id, Rings = new List<List<Utm33>> { new List<Utm33> { ring[1], ring[0], new Utm33(Origin.E + 20, Origin.N + 10), new Utm33(Origin.E + 230, Origin.N + 10) } } });
            var spans = new HashSet<(int, int, int, int, int)>();
            int posts = 0, wires = 0;
            foreach (var dx in new[] { 0, 128 })
            {
                var o = new SceneryCellData();
                var origin = new Utm33(Origin.E + dx, Origin.N);
                SceneryBuilder.Build(w, origin, SceneryLayer.CellM, o, new SceneryBuilder.Scratch());
                posts += o.Posts.Count;
                foreach (var p in o.Posts)
                {
                    double e = origin.E + p.Pos.x;
                    Assert.Greater(math.abs(e - (Origin.E + 60)) - RoadConstants.FlatHalf(3f), 0.99, "no post on the road");
                    Assert.Less(math.abs(e - (Origin.E + 60)) - RoadConstants.FlatHalf(3f), SceneryRules.FenceRoadReach + 0.01, "only near the road");
                }
                foreach (var s in o.Wires)
                {
                    wires++;
                    var a = new double2(origin.E + s.A.x, origin.N + s.A.y); var b = new double2(origin.E + s.B.x, origin.N + s.B.y);
                    Assert.IsTrue(spans.Add(((int)math.round(a.x * 10), (int)math.round(a.y * 10), (int)math.round(b.x * 10), (int)math.round(b.y * 10), (int)(s.Ha * 100))), "a span drawn twice");
                    Assert.LessOrEqual(math.distance(a, b), SceneryRules.FenceStep + 0.01);
                }
            }
            Assert.Greater(posts, 20);
            Assert.AreEqual(wires, spans.Count);
        }

        [Test]
        public void AWideLakesCutAtTheTileBorderIsNotAShore()
        {
            var lake = new WaterBodies.Lake { Ring = new List<float2> { new float2(0, 100), new float2(500, 100), new float2(500, 600), new float2(0, 600) }, Level = 50, Min = new float2(0, 100), Max = new float2(500, 600) };
            var list = new List<ShoreEdge>();
            TileSceneryWorld.AddShores(lake, TileScheduler.CoarseSize, new float2(-10, -10), new float2(2100, 2100), float2.zero, list);
            Assert.AreEqual(3, list.Count, "the edge along x = 0 is the tile's cut");
            Assert.IsTrue(list.TrueForAll(e => e.Calm && e.Level == 50));
        }

        [Test]
        public void MappedFencesComeFromTheBundlesPowerLayer()
        {
            const string answer = "{\"elements\":[{\"type\":\"way\",\"id\":7,\"tags\":{\"barrier\":\"fence\"},\"geometry\":[{\"lat\":59.0,\"lon\":6.0},{\"lat\":59.001,\"lon\":6.001}]},"
                + "{\"type\":\"way\",\"id\":8,\"tags\":{\"power\":\"minor_line\"},\"geometry\":[{\"lat\":59.0,\"lon\":6.0},{\"lat\":59.01,\"lon\":6.01}]}]}";
            var chunk = OverpassSource.Parse(Json.ParseObject(answer).Arr("elements"));
            Assert.AreEqual(1, chunk.Features.Fences.Count);
            Assert.AreEqual(7, chunk.Features.Fences[0].Id);
            Assert.AreEqual(2, chunk.Features.Fences[0].Points.Count);
            Assert.AreEqual(1, chunk.Features.PowerLines.Count);
            Assert.AreEqual(0, chunk.Features.Areas.Count, "a fence is not an area");
        }

        [Test]
        public void MeshesPutEverythingOnItsRoot()
        {
            var boulders = new List<Boulder> { new Boulder { Pos = new float2(10, 20), Radius = 1, Squash = 0.6f, Stretch = 1.2f, Seed = 5, Tint = Color.gray } };
            var posts = new List<FencePost> { new FencePost { Pos = new float2(30, 40), Height = 1.2f } };
            var poles = new List<PowerPole> { new PowerPole { Pos = new float2(50, 60), Across = new float2(1, 0), Tower = true } };
            var m = SceneryMesh.Props(boulders, posts, poles, 128, 0, 10, "t", true);
            Assert.IsNotNull(m);
            var uv = new List<Vector4>(); m.GetUVs(0, uv);
            var v = new List<Vector3>(); m.GetVertices(v);
            for (int i = 0; i < v.Count; i++)
                Assert.Less(math.distance(new float2(v[i].x, v[i].z), new float2(uv[i].x, uv[i].y)), 9.5f, "a vertex far from its root");
            Object.DestroyImmediate(m);
            var wm = SceneryMesh.Wires(new List<WireSpan> { new WireSpan { A = 0, B = new float2(60, 0), RootA = 0, RootB = new float2(60, 0), Ha = 9, Hb = 9, Sag = 1.5f, Radius = 0.01f, Segments = 6 } }, 128, 0, 10, 10, "w", true);
            Assert.AreEqual(14, wm.vertexCount);
            Assert.AreEqual(36, wm.triangles.Length);
            Object.DestroyImmediate(wm);
        }
    }
}
