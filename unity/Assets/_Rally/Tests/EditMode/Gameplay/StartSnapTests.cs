using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// Where a free-drive or <c>&amp;at=</c> start goes (owner 2026-12-14: "start at closest road, not inside houses and other
    /// structures"; tasks/plan_20261214_start_here.md): the nearest road a car may use, in its right-hand lane, facing along it, on the
    /// right level. A start in a house, on a footpath or a pedestrian street, or in a field lands on the car road. Houses, posts and rails
    /// on the spot: CarController.Place (PlayMode ObstacleTests).
    /// </summary>
    public class StartSnapTests
    {
        /// <summary>A way along north from (e, n0) to (e, n1), nodes every 50 m, with extra tags.</summary>
        static RoadWay Way(long id, string highway, double e, double n0, double n1, params string[] tags)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = highway;
            for (int i = 0; i + 1 < tags.Length; i += 2) w.Tags[tags[i]] = tags[i + 1];
            for (double n = n0; n <= n1 + 1e-6; n += 50) w.Nodes.Add(new Utm33(e, n));
            return w;
        }

        static RoadGraph Graph(params RoadWay[] ways)
        {
            var g = new RoadGraph();
            var data = new RoadGraphData(); data.Ways.AddRange(ways);
            g.SetTile(new TileKey(TileKind.Coarse, 0, 0), data, _ => 100f);
            return g;
        }

        static bool Find(RoadGraph g, double e, double n, double radius, out double2 pos, out float yaw, out RoadHit hit, double2 guide = default)
            => StartSnap.Find(g, new Utm33(e, n), radius, guide, out pos, out yaw, out hit);

        [Test]
        public void ARouteStartsInTheRightHandLane()
        {
            var g = Graph(Way(1, "secondary", 1000, 0, 400), Way(2, "residential", 1300, 0, 400));
            Assert.IsTrue(StartSnap.InLane(g, new Utm33(1000, 200), new double2(0.05, 1), out var north, out _));
            Assert.IsTrue(StartSnap.InLane(g, new Utm33(1000, 200), new double2(0.05, -1), out var south, out _));
            Assert.Greater(north.x, 1000.8, "northwards: the lane east of the middle"); Assert.Less(south.x, 999.2, "southwards: the lane west of it");
            Assert.AreEqual(200, north.y, 0.1); Assert.AreEqual(200, south.y, 0.1);
            Assert.IsFalse(StartSnap.InLane(g, new Utm33(1000, 200), new double2(1, 0), out _, out _), "the nearest road crosses the route: stay on the route's line");
            Assert.IsFalse(StartSnap.InLane(g, new Utm33(1010, 200), new double2(0, 1), out _, out _), "no road under the start");
        }

        /// <summary>The way east from (e0, n) to (e1, n), nodes every 50 m.</summary>
        static RoadWay East(long id, string highway, double n, double e0, double e1)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = highway;
            for (double e = e0; e <= e1 + 1e-6; e += 50) w.Nodes.Add(new Utm33(e, n));
            return w;
        }

        [Test]
        public void AFreeStartInABlindAlleyFacesOut()
        {
            // A long road north-south; a cul-de-sac 200 m east from it, drawn towards its blind end, and one drawn from its end out to the road.
            var g = Graph(Way(1, "secondary", 1000, 0, 1900), East(2, "residential", 800, 1000, 1200), new RoadWay { Id = 3, Tags = { ["highway"] = "residential" }, Nodes = { new Utm33(1200, 1200), new Utm33(1150, 1200), new Utm33(1100, 1200), new Utm33(1050, 1200), new Utm33(1000, 1200) } });
            Assert.IsTrue(Find(g, 1195, 800, 100, out var pos, out float yaw, out var hit));
            Assert.AreEqual(2, hit.Id); Assert.Less(math.sin(yaw), -0.99f, "west, out to the road"); Assert.Less(math.abs(pos.y - 800), 3, "on the street");
            Assert.IsTrue(Find(g, 1195, 1200, 100, out _, out yaw, out _));
            Assert.Less(math.sin(yaw), -0.99f, "the one drawn outwards was right already");
            // The middle of the alley too; the through road keeps its own direction; a guide still wins.
            Assert.IsTrue(Find(g, 1100, 800, 40, out _, out yaw, out _)); Assert.Less(math.sin(yaw), -0.99f);
            Assert.IsTrue(Find(g, 1000, 1000, 40, out _, out yaw, out _)); Assert.Greater(math.cos(yaw), 0.99f);
            Assert.IsTrue(Find(g, 1195, 800, 100, out _, out yaw, out _, new double2(1, 0))); Assert.Greater(math.sin(yaw), 0.99f, "a link that says east");
        }

        [Test]
        public void AFreeStartOnAHousingEstateFacesTheRoadOut()
        {
            // An estate that hangs on one street: a stem of 200 m, then a cross street with two blind arms of 150 m. On the stem the way out is back, though the other side has 300 m of road.
            var g = Graph(Way(1, "secondary", 1000, 0, 1900), East(2, "residential", 800, 1000, 1200), Way(3, "residential", 1200, 650, 950));
            Assert.IsTrue(Find(g, 1150, 800, 40, out _, out float yaw, out _)); Assert.Less(math.sin(yaw), -0.99f, "the stem: out to the road");
            Assert.IsTrue(Find(g, 1200, 940, 40, out _, out yaw, out _)); Assert.Less(math.cos(yaw), -0.99f, "an arm: back to the stem");
            Assert.IsTrue(Find(g, 1200, 660, 40, out _, out yaw, out _)); Assert.Greater(math.cos(yaw), 0.99f, "the other arm");
        }

        [Test]
        public void TheFreeStartStaysOnTheMapWhenTheOriginMoves()
        {
            // 2026-12-25: RECOVER after 5 km of free drive put the car in a field: the start was kept in scene metres and the origin moves every 2 km.
            var before = FloatingOrigin.Origin;
            try
            {
                FloatingOrigin.Set(new Utm33(300000, 6700000));
                var route = new Rally.Track.RoadNetworkRoute(Graph(), new Rally.Track.RoutePose { XZ = new float2(12f, -7f), Y = 130f, Yaw = 0.5f });
                FloatingOrigin.Set(new Utm33(302100, 6703000));
                foreach (var p in new[] { route.StartPose(), route.SampleAtDistance(0f) })
                {
                    var u = FloatingOrigin.ToUtm(p.XZ);
                    Assert.AreEqual(300012, u.E, 0.01); Assert.AreEqual(6699993, u.N, 0.01);
                    Assert.AreEqual(130f, p.Y); Assert.AreEqual(0.5f, p.Yaw);
                }
            }
            finally { FloatingOrigin.Set(before); }
        }

        [Test]
        public void AStartOnAPedestrianStreetGoesToTheNearestCarRoad_InItsRightHandLane()
        {
            var g = Graph(Way(1, "pedestrian", 1000, 0, 1000), Way(2, "residential", 1060, 0, 1000));
            Assert.IsTrue(g.Nearest(new Utm33(1000, 500), 100, out var any) && any.Id == 1, "the pedestrian street is the nearest road of all");
            Assert.IsTrue(Find(g, 1000, 500, 1000, out var pos, out float yaw, out var hit));
            Assert.AreEqual(2, hit.Id, "the residential street, not the pedestrian one");
            Assert.AreEqual(0f, yaw, 1e-4f, "along the way (north)");
            float lane = RoadConstants.IsTwoLane(hit.Half) ? hit.Half * 0.5f : 0f;
            Assert.AreEqual(1060 + lane, pos.x, 1e-6, "the right-hand lane: east of the centre line going north");
            Assert.AreEqual(500, pos.y, 1e-6);
            Assert.IsTrue(Find(g, 1000, 500, 1000, out pos, out yaw, out _, guide: new double2(0, -1)));
            Assert.AreEqual(math.PI, math.abs(yaw), 1e-4f, "a guide (an at= heading) southward turns it round");
            Assert.AreEqual(1060 - lane, pos.x, 1e-6, "and puts it in the other lane");
        }

        [Test]
        public void AStartInAFieldOrAHouseThreeHundredMetresOffGoesToTheRoad_AndTheSearchWidens()
        {
            var g = Graph(Way(1, "tertiary", 300, 0, 2000));
            Assert.IsTrue(Find(g, 600, 1200, 1000, out var pos, out _, out var hit), "a field 300 m from the road");
            Assert.AreEqual(1, hit.Id); Assert.AreEqual(300, hit.Distance, 1e-6);
            Assert.AreEqual(1200, pos.y, 1e-6, "straight across to the road");
            Assert.IsFalse(Find(g, 1900, 1200, 1000, out _, out _, out _), "1.6 km off: nothing within the first ring");
            Assert.IsTrue(Find(g, 1900, 1200, 2500, out _, out _, out hit), "the wider ring finds it");
            Assert.AreEqual(1600, hit.Distance, 1e-6);
            Assert.IsFalse(Find(Graph(Way(1, "footway", 300, 0, 2000), Way(2, "busway", 400, 0, 2000)), 350, 1000, 4000, out _, out _, out _),
                "a footway and a busway only: no start road (the pin, as before)");
        }

        [Test]
        public void OnABridgeTheDeck_OverATunnelTheStreetUnlessTheTunnelIsAllThereIs()
        {
            var bridge = Graph(Way(1, "secondary", 1000, 0, 1000, "bridge", "yes", "layer", "1"), Way(2, "residential", 1012, 0, 1000));
            Assert.Greater(bridge.BridgeSegmentCount, 0, "the fixture has a deck");
            Assert.IsTrue(Find(bridge, 1000, 500, 1000, out _, out _, out var hit));
            Assert.IsTrue(hit.Bridge, "on the bridge: its deck, not the road 12 m beside it under it");
            var tunnel = Graph(Way(1, "secondary", 1000, 0, 1500, "tunnel", "yes", "layer", "-1"), Way(2, "residential", 1040, 0, 1500));
            Assert.Greater(tunnel.TunnelSegmentCount, 0, "the fixture has a tube");
            Assert.IsTrue(Find(tunnel, 1000, 750, 1000, out _, out _, out hit));
            Assert.IsFalse(hit.Tunnel, "over a tunnel with a street 40 m away: the street");
            Assert.AreEqual(2, hit.Id);
            var deep = Graph(Way(1, "secondary", 1000, 0, 1500, "tunnel", "yes", "layer", "-1"), Way(2, "residential", 1200, 0, 1500));
            Assert.IsTrue(Find(deep, 1000, 750, 1000, out _, out _, out hit));
            Assert.IsTrue(hit.Tunnel, "the street 200 m away: the tunnel under the point (HeightAt puts the car on its floor)");
        }
    }
}
