using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Gameplay;
using Rally.Roads;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The closed booms where a road leaves Norway (owner 2026-12-27; Roads/BorderBooms, bake/make_border_crossings.py).</summary>
    public class BorderBoomTests
    {
        static readonly double2 O = new double2(300000, 6600000);
        static RoadWay Way(long id, string kind, params double[] xy)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = kind;
            for (int i = 0; i < xy.Length; i += 2) w.Nodes.Add(new Utm33(O.x + xy[i], O.y + xy[i + 1]));
            return w;
        }
        static RoadGraph Graph(params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways); var g = new RoadGraph(); g.SetTile(TileKey.At(TileKind.Coarse, new Utm33(O.x, O.y)), d, _ => 100f); return g;
        }
        const string Line = "7\t3000000\t66001000\t0\t75\tsecondary\tS\tGrensevegen\n";

        [Test]
        public void ALineOfTheTableIsRead()
        {
            var rows = BorderBooms.Parse(Line + "broken\t1\n\n8\t3000000\t66001000\t90\t32\ttrack\tF\t\n");
            Assert.AreEqual(2, rows.Length, "a broken line is left out");
            Assert.AreEqual(7, rows[0].Way); Assert.AreEqual(6600100, rows[0].At.y, 1e-6); Assert.AreEqual(1, rows[0].Out.y, 1e-9, "north"); Assert.AreEqual(7.5f, rows[0].Width, 1e-4f);
            Assert.AreEqual('S', rows[0].Country); Assert.AreEqual("Grensevegen", rows[0].Name); Assert.AreEqual(1, rows[1].Out.x, 1e-9, "east"); Assert.AreEqual("", rows[1].Name);
            Assert.AreEqual(0, BorderBooms.Parse(null).Length);
        }

        [Test]
        public void TheBoomGoesRightAcrossAndItsPostsStandOffTheRoad()
        {
            var row = BorderBooms.Parse(Line)[0];
            foreach (float half in new[] { 1.4f, 2.75f, 4.5f })
            {
                float band = half + RoadConstants.ShoulderOf(half);
                var b = BorderBooms.Plan(row, row.At, new double2(0, -1), half, _ => true);   // the way runs the other way
                Assert.AreEqual(1, b.Out.y, 1e-9, "out of Norway"); Assert.Greater(b.Post.x, row.At.x, "right of the traffic out");
                Assert.Greater(math.distance(b.Post, row.At), band + 0.3); Assert.Greater(math.distance(b.Rest, row.At), band + 0.3); Assert.IsTrue(b.RestStands);
                Assert.AreEqual(math.distance(b.Post, b.Rest), b.Length, 1e-4, "from post to rest");
                var plate = BorderBooms.PlateOf(b.Length); Assert.Less(plate.x, b.Length); Assert.GreaterOrEqual(plate.x, 3f - 1e-3f, "letters over half a metre high on every road"); Assert.Less(plate.y / 2, BorderBooms.BoomY - 0.5f, "off the ground");
            }
            // another carriageway on the right: the post on the left; on both sides: no rest, and the boom ends at the shoulder
            var left = BorderBooms.Plan(row, row.At, row.Out, 3f, p => p.x < row.At.x); Assert.Less(left.Post.x, row.At.x); Assert.IsFalse(left.RestStands);
            Assert.Less(left.Length, 2 * (3f + RoadConstants.ShoulderOf(3f) + BorderBooms.Beside)); Assert.Greater(left.Length, 2 * 3f + RoadConstants.ShoulderOf(3f), "over the whole carriageway");
        }

        /// <summary>E18 at Ørje: two lanes 5 m apart, closed both, and the wide road on the other side: no room for a post by its own road.</summary>
        [Test]
        public void InAYardOfLanesThePostStandsBeyondTheNextLane()
        {
            var g = Graph(Way(7, "service", 0, -200, 0, 300), Way(2, "service", 4, -200, 4, 300), Way(3, "secondary", -7, -200, -7, 300));
            var b = BorderBooms.Placed(g, BorderBooms.Parse(Line)[0]); Assert.IsTrue(b.PostStands);
            foreach (var p in b.RestStands ? new[] { b.Post, b.Rest } : new[] { b.Post }) Assert.IsTrue(BorderBooms.Free(g, p), "on no road and no shoulder");
            Assert.Greater(b.Post.x, O.x + 5.5, "beyond the next lane"); Assert.Greater(b.Length, math.distance(b.Post, b.At) + b.Half, "over its own lane");
            // a wide road whose middle is farther off than a narrow one's still counts
            var h = Graph(Way(2, "track", 0, -200, 0, 300), Way(3, "motorway", 9, -200, 9, 300)); Assert.IsFalse(BorderBooms.Free(h, O + new double2(4.2, 0)));
        }

        /// <summary>
        /// Both posts of all 176 booms against the drawn width of every road near (live map data and NVDB's measured widths, built as the game builds them; counted outside Unity on 2026-12-28): none on a
        /// carriageway or shoulder. Here the rule behind that count: whatever lies about, a post that is drawn stands free.
        /// </summary>
        [Test]
        public void NoPostEverStandsOnARoadOrShoulder()
        {
            var row = BorderBooms.Parse(Line)[0]; var r = new RallyRandom(28122026UL); int posts = 0;
            for (int n = 0; n < 60; n++)
            {
                var ways = new List<RoadWay> { Way(7, "secondary", 0, -200, 0, 300) }; int more = r.Range(0, 5);
                for (int k = 0; k < more; k++) { double e = r.Range(-14f, 14f), f = e + r.Range(-6f, 6f); ways.Add(Way(20 + k, new[] { "service", "track", "unclassified", "trunk" }[r.Range(0, 4)], e, -200, f, 300)); }
                var g = Graph(ways.ToArray()); var b = BorderBooms.Placed(g, row); if (b == null) continue;
                if (b.PostStands) { posts++; Assert.IsTrue(BorderBooms.Free(g, b.Post), "post, case " + n); }
                if (b.RestStands) { posts++; Assert.IsTrue(BorderBooms.Free(g, b.Rest), "rest, case " + n); }
            }
            Assert.Greater(posts, 60);
        }

        [Test]
        public void LearnerStopsBeforeItFromBothSides()
        {
            var row = BorderBooms.Parse(Line)[0]; var b = BorderBooms.Plan(row, row.At, row.Out, 3.25f, _ => true);
            foreach (float way in new[] { 1f, -1f })
            {
                var fwd = new double2(0, way); double s = -200; float v = 25f;   // metres before the boom, 90 km/h
                for (int i = 0; i < 4000 && v > 0.05f; i++)
                {
                    float cap = LevelCrossings.Cap(b.Lines, row.At + fwd * s + new double2(1.6 * way, 0), fwd);
                    v = math.max(0f, v - (v > cap ? LevelCrossings.Brake : 0f) * 0.02f); s += v * 0.02;
                    if (s > 0) break;
                }
                Assert.That(s, Is.InRange(-9.0, -2.3), "the car's nose before the boom, going " + (way > 0 ? "out" : "in"));
            }
            Assert.IsTrue(float.IsPositiveInfinity(LevelCrossings.Cap(b.Lines, row.At + new double2(0, 8), new double2(0, 1))), "past it: nothing holds the car");
        }

        [Test]
        public void TheBoomIsSmallAndItsPlateIsOnBothFaces()
        {
            var m = new ShopMesh(); var plate = new SignAtlas.Face { Design = BorderBooms.Plate(), Page = 0 };
            BorderBooms.ArmInto(m, 9f, plate, null);
            Assert.Less(m.Vertices, 700); int faces = 0; float lo = 9, hi = 0;
            for (int i = 0; i < m.V.Count; i++) { if (m.C[i].a > 0.5f) faces++; if (m.V[i].z > 0) { lo = math.min(lo, m.V[i].z); hi = math.max(hi, m.V[i].z); } }
            Assert.AreEqual(8, faces, "GRENSE on both sides"); Assert.AreEqual(9f, hi, 1e-3f, "across the road");
            TestContext.WriteLine($"boom of 9 m: {m.Vertices} vertices");
        }

        [Test]
        public void NoTrafficStartsTowardsAClosedBoomOrComesFromIt()
        {
            // A main road east to west; from its middle a side road north, split into two ways, over the boom at N 100 and on abroad; a street south.
            var g = Graph(Way(1, "secondary", -200, 0, 0, 0), Way(2, "secondary", 0, 0, 200, 0), Way(6, "tertiary", 0, 0, 0, 60), Way(7, "tertiary", 0, 60, 0, 100, 0, 180), Way(8, "tertiary", 0, 0, 0, -150));
            var rows = BorderBooms.Parse(Line); var near = new List<int>(); BorderBooms.Near(rows, O, near); Assert.AreEqual(1, near.Count);
            HashSet<long> Driven(System.Func<int, bool> open) { var net = new TrafficNet { Shut = l => BorderBooms.Shuts(rows, near, l, open) }; net.Build(g); var ids = new HashSet<long>(); foreach (var l in net.Lanes) ids.Add(l.Link.Id); return ids; }
            var shut = Driven(null);
            Assert.IsFalse(shut.Contains(7), "the way with the boom"); Assert.IsFalse(shut.Contains(6), "and the one that leads only there");
            foreach (long id in new long[] { 1, 2, 8 }) Assert.IsTrue(shut.Contains(id), "way " + id + " stays");
            var up = Driven(_ => true); Assert.IsTrue(up.Contains(6) && up.Contains(7), "raised: traffic as on any road");
            BorderBooms.Near(rows, O + 50_000, near); Assert.AreEqual(0, near.Count, "far away nothing is looked at");
        }

        [Test]
        public void OnlyTheStageThatGoesThroughRaisesTheBoom()
        {
            FloatingOrigin.Set(new Utm33(O.x, O.y));
            Rally.Track.StageRoute Stage(params double[] xy) { var l = new List<Utm33>(); for (int i = 0; i < xy.Length; i += 2) l.Add(new Utm33(O.x + xy[i], O.y + xy[i + 1])); return new Rally.Track.StageRoute(l, new FlatGround()); }
            var row = BorderBooms.Parse(Line)[0];
            Assert.IsTrue(GameController.StageThrough(Stage(0, -200, 0, 0, 0, 200, 0, 400), row.At, row.Out)); Assert.IsTrue(GameController.StageThrough(Stage(0, 400, 0, 200, 0, 0, 0, -200), row.At, row.Out), "the way in");
            Assert.IsFalse(GameController.StageThrough(Stage(0, -300, 0, -100, 0, 60), row.At, row.Out), "it ends before the boom"); Assert.IsFalse(GameController.StageThrough(Stage(-200, 100, 0, 100, 200, 100), row.At, row.Out), "it crosses the road there");
            Assert.IsFalse(GameController.StageThrough(Stage(30, -200, 30, 200), row.At, row.Out), "the other carriageway");
        }

        [Test]
        public void ARoadBesideTheBoomIsNotShut()
        {
            var g = Graph(Way(1, "secondary", 20, 0, 20, 200), Way(2, "secondary", -80, 100, 80, 100));
            var rows = BorderBooms.Parse(Line); var near = new List<int> { 0 };
            foreach (long n in new List<long>(g.LinkNodes)) foreach (var l in g.LinksFrom(n)) if (l.Id == 1) Assert.IsFalse(BorderBooms.Shuts(rows, near, l, null), "20 m to the side"); else Assert.IsFalse(BorderBooms.Shuts(rows, near, l, null), "square to it");
        }

        [Test]
        public void TheTableHoldsTheCountrysCrossings()
        {
            var t = BorderBooms.Table; Assert.AreEqual(172, t.Length);
            int At(double lat, double lon, double m) { var u = Proj.ToUtm(new LatLon(lat, lon)); int n = 0; foreach (var r in t) if (math.distance(r.At, new double2(u.E, u.N)) < m) n++; return n; }
            Assert.AreEqual(2, At(59.0967, 11.2511, 60), "E6 Svinesund: a boom for each carriageway"); Assert.AreEqual(1, At(59.0990, 11.2696, 60), "the old bridge");
            Assert.AreEqual(1, At(59.9309, 12.2405, 40), "Magnor"); Assert.AreEqual(2, At(63.3363, 12.0592, 20), "Storlien: the E14 and the small road beside it"); Assert.AreEqual(1, At(69.1119, 20.7495, 60), "E8"); Assert.AreEqual(1, At(69.6577, 30.2042, 60), "Storskog");
            foreach (long way in BorderBooms.ThroughRoads) Assert.AreEqual(0, System.Array.FindAll(t, r => r.Way == way).Length, "open, the owner 2026-12-30: " + way);
            Assert.AreEqual(172, BorderBooms.Closed(t, false).Length, "the two roads through Sweden and back open");
            var by = new Dictionary<char, int>(); foreach (var r in t) { by[r.Country] = by.TryGetValue(r.Country, out int n) ? n + 1 : 1; Assert.AreEqual(1, math.length(r.Out), 1e-9); Assert.That(r.Width, Is.InRange(2f, 20f)); }
            Assert.AreEqual(124, by['S']); Assert.AreEqual(43, by['F']); Assert.AreEqual(5, by['R']);
            for (int i = 0; i < t.Length; i++) for (int j = 0; j < i; j++) Assert.IsFalse(math.distance(t[i].At, t[j].At) < 3 && math.dot(t[i].Out, t[j].Out) > 0.5, "two booms in one place: " + t[i].Way);
        }
    }
}
