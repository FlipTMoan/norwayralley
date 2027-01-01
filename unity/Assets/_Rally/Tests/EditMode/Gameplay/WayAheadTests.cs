using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Gameplay
{
    /// <summary>1 Jan 2027, Bjørvikatunnelen: what is built first is what the road goes into, and the car stops before a gap in a tunnel.</summary>
    public class WayAheadTests
    {
        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraph Graph(params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways); var g = new RoadGraph();
            foreach (var w in ways) foreach (var n in w.Nodes) { var k = TileKey.At(TileKind.Coarse, n); if (!g.HasTile(k)) g.SetTile(k, d, _ => 100f); }
            return g;
        }

        /// <summary>A road that turns from east to north, one going straight on off it at the bend's start, and back again the other way.</summary>
        [Test]
        public void ItFollowsTheRoadRoundItsBends([Values(true, false)] bool there)
        {
            var at = new double[40]; for (int i = 0; i < 20; i++) { double a = math.PI_DBL / 2 * i / 19; at[2 * i] = 1400 + 300 * math.sin(a); at[2 * i + 1] = 1300 - 300 * math.cos(a); }
            var main = new double[44]; main[0] = 1000; main[1] = 1000; Array.Copy(at, 0, main, 2, 40); main[42] = 1700; main[43] = 1900;
            var g = Graph(Way(1, "trunk", main), Way(2, "service", 1400, 1000, 1900, 1000));
            var way = new WayAhead(g); way.Follow(there ? new Utm33(1100, 999) : new Utm33(1701, 1800), there ? new double2(1, 0) : new double2(0, -1), 25, 1, 50, 1200);
            Assert.AreEqual(24, way.Points.Count); var end = way.Points[23];
            if (there) { Assert.AreEqual(1700, end.E, 3); Assert.Greater(end.N, 1300); } else { Assert.AreEqual(1000, end.N, 3); Assert.Less(end.E, 1500); }
            for (int i = 1; i < 24; i++) Assert.That(math.distance(new double2(way.Points[i].E, way.Points[i].N), new double2(way.Points[i - 1].E, way.Points[i - 1].N)), Is.InRange(40.0, 51.0));
            Assert.AreEqual(1150, way.Known, 1);
        }

        [Test]
        public void PastTheRoadsEndAndWithNoRoadStraightOn()
        {
            var way = new WayAhead(Graph(Way(1, "trunk", 1000, 1000, 1200, 1200)));
            way.Follow(new Utm33(1100, 1100), math.normalize(new double2(1, 1)), 25, 0, 50, 500);
            Assert.AreEqual(way.Points[9].E, way.Points[9].N, 1); Assert.Greater(way.Points[9].E, 1400); Assert.Less(way.Known, 150);
            way.Follow(new Utm33(1500, 1000), new double2(0, 1), 25, 0, 50, 500); Assert.AreEqual(1500, way.Points[9].E, 0.01); Assert.AreEqual(1450, way.Points[9].N, 0.01);
        }

        [Test]
        public void TheSquareTheRoadGoesIntoComesBeforeTheOneBesideIt()
        {
            const double No = double.NaN;
            double own = StreamGovernor.Turn(true, 0, true, 0, No, 0), into = StreamGovernor.Turn(false, 600, true, 600, No, 0), later = StreamGovernor.Turn(false, 1500, false, 1500, No, 0), beside = StreamGovernor.Turn(false, No, true, 50, No, 300),
                route = StreamGovernor.Turn(false, No, false, 5000, 4000, 0), rest = StreamGovernor.Turn(false, No, false, 3000, No, 2000), far = StreamGovernor.Turn(false, 2900, false, 2900, No, 900);
            Assert.Less(own, into); Assert.Less(into, later); Assert.Less(later, beside); Assert.Less(beside, route); Assert.Less(route, rest); Assert.Less(far, rest);
        }
    }
}
