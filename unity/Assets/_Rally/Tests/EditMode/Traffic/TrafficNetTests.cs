using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Rally.Traffic;
using Unity.Mathematics;

namespace Rally.Tests.Traffic
{
    /// <summary>The lane graph traffic drives on (tasks/plan_20261212_traffic.md P0): directions, lane sides, rebuild on a graph change.</summary>
    public class TrafficNetTests
    {
        static float Flat(Utm33 p) => 100f;

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraph Graph(TileKey key, params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways);
            var g = new RoadGraph(); g.SetTile(key, d, Flat);
            return g;
        }

        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        [Test]
        public void OneWayIsNeverOfferedAgainstItsDirection()
        {
            // A T: a one-way street east from (500, 500) to (700, 500), a two-way street from (300, 500) to it and one north from its start.
            var one = Way(1, "residential", 500, 500, 600, 500, 700, 500); one.Tags["oneway"] = "yes";
            var g = Graph(Key, one, Way(2, "residential", 300, 500, 400, 500, 500, 500), Way(3, "residential", 500, 500, 500, 600, 500, 700),
                Way(4, "residential", 700, 500, 700, 600, 700, 700));
            var net = new TrafficNet(); net.Build(g);
            int oneLanes = 0;
            foreach (var l in net.Lanes)
            {
                Assert.GreaterOrEqual(l.Link.Oneway, 0, "no lane against a one-way");
                if (l.Link.Id == 1) { oneLanes++; Assert.Greater(l.Link.Points[l.Link.Points.Count - 1].x, l.Link.Points[0].x, "the one-way runs east"); }
                foreach (int j in l.Next) Assert.GreaterOrEqual(net.Lanes[j].Link.Oneway, 0);
            }
            Assert.AreEqual(1, oneLanes);
            // From the two-way street's eastbound lane: on into the one-way, or north; not back west (no U-turn).
            var east = net.Lanes[net.Find(Find(g, 300, 500, 2))];
            Assert.AreEqual(2, east.Next.Length);
            foreach (int j in east.Next) Assert.AreNotEqual(2L, net.Lanes[j].Link.Id);
            // Coming south down street 3: west, or east along the one-way.
            Assert.AreEqual(2, net.Lanes[net.Find(Find(g, 500, 700, 3))].Next.Length);
            // Coming south down street 4 to the one-way's end: going west would be against it, so it is a dead end.
            Assert.AreEqual(0, net.Lanes[net.Find(Find(g, 700, 700, 4))].Next.Length);
        }

        static RoadLink Find(RoadGraph g, double e, double n, long id)
        {
            foreach (var l in g.LinksFrom(RoadGraph.NodeKey(new Utm33(e, n)))) if (l.Id == id) return l;
            return null;
        }

        [Test]
        public void LanesKeepRightInEastNorth()
        {
            var w = Way(1, "secondary", 300, 500, 500, 500, 700, 500); w.Tags["width"] = "7";
            var g = Graph(Key, w);
            var net = new TrafficNet(); net.Build(g);
            var east = net.Lanes[net.Find(Find(g, 300, 500, 1))];
            var west = net.Lanes[net.Find(Find(g, 700, 500, 1))];
            east.Pose(100, out var pe, out var te);
            west.Pose(100, out var pw, out var tw);
            Assert.Greater(te.x, 0.99); Assert.Less(tw.x, -0.99);
            Assert.AreEqual(500 - 1.75, pe.y, 0.01, "eastbound drives south of the centre line, mid lane of a 7 m road");
            Assert.AreEqual(500 + 1.75, pw.y, 0.01, "westbound north of it");
            Assert.AreEqual(400, pe.x, 0.01); Assert.AreEqual(600, pw.x, 0.01);
            // A one-way road with two lanes spreads them over the whole width; a two-way road with lanes=4 has two each way.
            var lm = new RoadLink { Oneway = 1, Half = 3.5f, Lanes = 2 };
            Assert.AreEqual(2, TrafficNet.LanesOf(lm));
            Assert.AreEqual(-1.75f, TrafficNet.LaneOffset(lm, 0), 1e-4f);
            Assert.AreEqual(1.75f, TrafficNet.LaneOffset(lm, 1), 1e-4f);
            var four = new RoadLink { Oneway = 0, Half = 7f, Lanes = 4 };
            Assert.AreEqual(2, TrafficNet.LanesOf(four));
            Assert.AreEqual(-5.25f, TrafficNet.LaneOffset(four, 0), 1e-4f);
            Assert.AreEqual(-1.75f, TrafficNet.LaneOffset(four, 1), 1e-4f);
            Assert.AreEqual(-1.8f, TrafficNet.LaneOffset(new RoadLink { Oneway = 1, Half = 3f, Roundabout = true }, 0), 1e-4f, "ring lane 0.4·Half from the outer edge");
        }

        [Test]
        public void PrivateBusOnlyAndTracksCarryNoTraffic()
        {
            var priv = Way(1, "service", 300, 500, 500, 500); priv.Tags["access"] = "private";
            var g = Graph(Key, priv, Way(2, "busway", 500, 500, 700, 500), Way(3, "track", 500, 500, 500, 700), Way(4, "motorway", 500, 500, 500, 300));
            var net = new TrafficNet(); net.Build(g);
            Assert.AreEqual(1, net.Lanes.Count, "only the motorway, one way");
            Assert.AreEqual(4L, net.Lanes[0].Link.Id);
        }

        [Test]
        public void RebuildsWhenTheGraphChangesAndReleasesDroppedTiles()
        {
            var g = Graph(Key, Way(1, "residential", 300, 500, 500, 500));
            var net = new TrafficNet();
            Assert.IsTrue(net.Stale(g));
            net.Build(g);
            Assert.IsFalse(net.Stale(g));
            Assert.AreEqual(2, net.Lanes.Count);
            var other = new TileKey(TileKind.Coarse, 40, 40);
            var d = new RoadGraphData(); d.Ways.Add(Way(2, "residential", 82220, 82220, 82420, 82220));
            g.SetTile(other, d, Flat);
            Assert.IsTrue(net.Stale(g), "a new tile changes the version");
            // Sliced: the old net serves until the new one is swapped in.
            var it = net.BuildSteps(g, () => false);
            Assert.IsTrue(it.MoveNext());
            Assert.AreEqual(2, net.Lanes.Count, "the old net while building");
            while (it.MoveNext()) { }
            Assert.AreEqual(4, net.Lanes.Count);
            g.RemoveTile(other);
            net.Build(g);
            Assert.AreEqual(2, net.Lanes.Count, "the dropped tile's lanes go");
            foreach (var l in net.Lanes) Assert.AreEqual(1L, l.Link.Id);
        }
    }
}
