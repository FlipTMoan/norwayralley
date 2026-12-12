using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Flagpoles in house yards (World/Flagpoles, plan_20261212_flagpoles): which houses have one (10 % of detached houses, farmhouses
    /// and cabins, fixed by the OSM id), and where it may stand (a few metres from its house, clear of other buildings, roads and the
    /// tile's edge).
    /// </summary>
    public class FlagpolesTests
    {
        /// <summary>One straight road along N = <see cref="N"/> with a 3 m half width.</summary>
        sealed class Road : IRoadQuery
        {
            public double N = 520;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - N);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, N), Tangent = new double2(1, 0), Half = 3f };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => math.abs(p.N - N) <= limit;
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static readonly TileKey Tile = new TileKey(TileKind.Coarse, 0, 0);
        static readonly List<ChristmasDecor.Spruce> NoSpruces = new List<ChristmasDecor.Spruce>();

        static FootprintBox House(double e, double n) => new FootprintBox { Centre = new double2(e, n), Yaw = math.PI / 2, HalfLength = 5, HalfWidth = 4, Height = 6 };

        static float Dist(float2 p, FootprintBox b)
        {
            float2 u = new float2(math.sin(b.Yaw), math.cos(b.Yaw));
            return ChristmasDecor.BoxDistance(p, (float2)b.Centre, u, new float2(-u.y, u.x), b.HalfLength, b.HalfWidth);
        }

        [Test]
        public void OneHouseInTenOfTheRightKindsAndAlwaysTheSame()
        {
            foreach (var kind in new[] { HouseKind.Detached, HouseKind.Farmhouse, HouseKind.Cabin })
            {
                int want = 0;
                for (long id = 1; id <= 10000; id++)
                {
                    bool w = Flagpoles.WantsPole(id, kind);
                    if (w) want++;
                    Assert.AreEqual(w, Flagpoles.WantsPole(id, kind));
                }
                Assert.That(want / 10000f, Is.InRange(0.085f, 0.115f), kind.ToString());
            }
            for (long id = 1; id <= 4000; id++)
                foreach (var kind in new[] { HouseKind.Terraced, HouseKind.SmallApartments, HouseKind.LargeApartments, HouseKind.Commercial, HouseKind.Barn, HouseKind.Shed, HouseKind.Church })
                    Assert.IsFalse(Flagpoles.WantsPole(id, kind), $"{kind} {id}");
            // The pick is frozen: a friends room, a reload and the next build of the game see the same houses with a pole.
            var first = new List<long>();
            for (long id = 1; first.Count < 5; id++) if (Flagpoles.WantsPole(id, HouseKind.Detached)) first.Add(id);
            CollectionAssert.AreEqual(new long[] { 13, 19, 35, 47, 53 }, first);
            for (long id = 1; id <= 2000; id++)
            {
                Assert.That(Flagpoles.HeightFor(id, HouseKind.Detached), Is.InRange(Flagpoles.MinHeight, Flagpoles.MaxHeight));
                Assert.That(Flagpoles.HeightFor(id, HouseKind.Farmhouse), Is.InRange(Flagpoles.FarmMinHeight, Flagpoles.FarmMaxHeight));
            }
        }

        [Test]
        public void ThePoleStandsInTheYardClearOfTheRoad()
        {
            var road = new Road();
            var boxes = new List<FootprintBox> { House(500, 500) };
            int placed = 0, front = 0;
            for (long id = 1; id <= 60; id++)
            {
                var output = new List<Flagpoles.Pole>();
                Flagpoles.Place(new List<(int, long, HouseKind)> { (0, id, HouseKind.Detached) }, boxes, Tile, road, _ => 10f, _ => 0f, NoSpruces, output);
                if (output.Count == 0) continue;
                placed++;
                var p = output[0];
                Assert.That(Dist(p.Pos, boxes[0]), Is.InRange(math.max(Flagpoles.MinGapM, p.FlagLength + Flagpoles.FlagClearM) - 1e-3f, Flagpoles.MaxGapM), $"id {id}: a few metres from its house");
                Assert.GreaterOrEqual(math.abs(p.Pos.y - road.N), 3f + RoadConstants.ShoulderOf(3f) + Flagpoles.RoadClearM - 1e-3f, $"id {id}: off the road and its shoulder");
                Assert.AreEqual(10f, p.Ground);
                if (p.Pos.y > 504f) front++;
            }
            Assert.GreaterOrEqual(placed, 55, "a lone house on a plot nearly always finds a place");
            Assert.Greater(front, placed / 2, "most in front, towards the road");
        }

        [Test]
        public void NeverOnAnotherBuildingASpruceOrTheTilesEdge()
        {
            // A row 15 m apart (5 m gaps: too narrow on the sides for a flag), a house at the tile's corner, a spruce in a garden.
            var boxes = new List<FootprintBox>();
            for (int i = 0; i < 12; i++) boxes.Add(House(300 + 15 * i, 300));
            boxes.Add(House(8, 8));
            var houses = new List<(int, long, HouseKind)>();
            for (int i = 0; i < boxes.Count; i++) houses.Add((i, 1000 + i, i % 3 == 0 ? HouseKind.Farmhouse : HouseKind.Detached));
            var spruces = new List<ChristmasDecor.Spruce> { new ChristmasDecor.Spruce { Pos = new float2(305, 309), Height = 3f } };
            var output = new List<Flagpoles.Pole>();
            Flagpoles.Place(houses, boxes, Tile, null, _ => 10f, _ => 0f, spruces, output);
            Assert.Greater(output.Count, 0);
            for (int a = 0; a < output.Count; a++)
            {
                var p = output[a];
                int own = 0;
                foreach (var b in boxes)
                {
                    float d = Dist(p.Pos, b);
                    if (d >= p.FlagLength + Flagpoles.FlagClearM - 1e-3f) continue;
                    own++;   // only its own house may be nearer than the flag's length (and then by the yard's own rule)
                }
                Assert.LessOrEqual(own, 1, "the flag clears the neighbours");
                Assert.GreaterOrEqual(math.distance(p.Pos, spruces[0].Pos), 3f * ChristmasDecor.CrownRatio + Flagpoles.SpruceClearM - 1e-3f, "not in the spruce");
                for (int b = a + 1; b < output.Count; b++) Assert.GreaterOrEqual(math.distance(p.Pos, output[b].Pos), p.FlagLength + output[b].FlagLength - 1e-3f, "two flags never touch");
                Assert.That(p.Pos.x, Is.InRange(Flagpoles.EdgeBandM, Tile.SizeM - Flagpoles.EdgeBandM));
                Assert.That(p.Pos.y, Is.InRange(Flagpoles.EdgeBandM, Tile.SizeM - Flagpoles.EdgeBandM));
            }
            output.Clear();
            Flagpoles.Place(houses, boxes, Tile, null, _ => 10f, _ => 0.6f, spruces, output);
            Assert.AreEqual(0, output.Count, "not on a steep slope");
            Flagpoles.Place(houses, boxes, Tile, null, _ => 0.2f, _ => 0f, spruces, output);
            Assert.AreEqual(0, output.Count, "not in the fjord");
        }

        [Test]
        public void ATownTileGetsAboutOnePoleInTenHouses()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            for (int k = 0; k < 400; k++)
            {
                double e = 40 * (k % 20) + 100, n = 40 * (k / 20) + 100;
                var b = new Building { Id = 9000 + k };
                foreach (var d in new[] { new double2(-5, -4), new double2(5, -4), new double2(5, 4), new double2(-5, 4) }) b.Polygon.Add(new Utm33(e + d.x, n + d.y));
                f.Buildings.Add(b);
            }
            var set = Buildings.Build(f, Tile, _ => 10f, _ => 0f, null);
            int want = 0;
            for (int k = 0; k < set.Count; k++) if (Flagpoles.WantsPole(9000 + k, set.Styles[k].Kind)) want++;
            Assert.AreEqual(want, set.PolesWanted);
            Assert.That(want, Is.InRange(25, 55), "about 10 % of 400 houses");
            Assert.That(set.Poles.Count, Is.InRange(want * 3 / 4, want), "most find a place on 40 m plots");
            Assert.IsNotNull(set.PoleMesh);
            Assert.IsNotNull(set.PoleCollider);
            Assert.AreEqual(set.Poles.Count * 8, set.PoleCollider.vertexCount, "a thin prism per pole");
            set.DestroyMeshes();
            Assert.IsNull(set.PoleMesh);
            Assert.IsNull(set.PoleCollider);
        }
    }
}
