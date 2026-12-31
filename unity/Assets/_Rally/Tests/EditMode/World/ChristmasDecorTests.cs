using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Christmas decorations (World/ChristmasDecor, plan_20261211_christmas_lights): which houses carry window candles, which want a
    /// lit garden spruce, and where it may stand (3–10 m from its house, clear of other houses and roads, never at the tile's edge).
    /// </summary>
    public class ChristmasDecorTests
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

        static FootprintBox House(double e, double n) => new FootprintBox { Centre = new double2(e, n), Yaw = math.PI / 2, HalfLength = 5, HalfWidth = 4, Height = 6 };

        static float Dist(float2 p, FootprintBox b)
        {
            float2 u = new float2(math.sin(b.Yaw), math.cos(b.Yaw));
            return ChristmasDecor.BoxDistance(p, (float2)b.Centre, u, new float2(-u.y, u.x), b.HalfLength, b.HalfWidth);
        }

        [Test]
        public void HomesNotOfficesCarryWindowCandles()
        {
            int decorated = 0;
            for (long id = 1; id <= 4000; id++)
            {
                int v = ChristmasDecor.WindowVariant(id, HouseKind.Detached);
                Assert.That(v, Is.InRange(0, 3));
                if (v > 0) decorated++;
                Assert.That(ChristmasDecor.WindowVariant(id, HouseKind.SmallApartments), Is.InRange(4, 7), "every block has some");
                Assert.AreEqual(0, ChristmasDecor.WindowVariant(id, HouseKind.Commercial));
                Assert.AreEqual(0, ChristmasDecor.WindowVariant(id, HouseKind.Barn));
                Assert.AreEqual(0, ChristmasDecor.WindowVariant(id, HouseKind.Church));
                Assert.AreEqual(ChristmasDecor.WindowVariant(id, HouseKind.Detached), ChristmasDecor.WindowVariant(id, HouseKind.Detached), "seeded");
            }
            Assert.That(decorated / 4000f, Is.InRange(0.17f, 0.23f), "about one house in five");
        }

        [Test]
        public void AFewDetachedHousesWantASpruce()
        {
            int want = 0;
            for (long id = 1; id <= 4000; id++)
            {
                if (ChristmasDecor.WantsSpruce(id, HouseKind.Detached)) want++;
                Assert.IsFalse(ChristmasDecor.WantsSpruce(id, HouseKind.LargeApartments));
                Assert.IsFalse(ChristmasDecor.WantsSpruce(id, HouseKind.Commercial));
            }
            Assert.That(want / 4000f, Is.InRange(0.06f, 0.10f));
        }

        [Test]
        public void TheSpruceStandsInTheGardenClearOfTheRoad()
        {
            var road = new Road();
            var boxes = new List<FootprintBox> { House(500, 500) };
            int placed = 0, front = 0;
            for (long id = 1; id <= 60; id++)
            {
                var output = new List<ChristmasDecor.Spruce>();
                ChristmasDecor.PlaceSpruces(new List<(int, long)> { (0, id) }, boxes, Tile, road, _ => 10f, _ => 0f, output);
                if (output.Count == 0) continue;
                placed++;
                var s = output[0];
                float crown = s.Height * ChristmasDecor.CrownRatio;
                Assert.That(Dist(s.Pos, boxes[0]), Is.InRange(ChristmasDecor.SpruceMinM, ChristmasDecor.SpruceMaxM), $"id {id}: 3–10 m from its house");
                Assert.That(s.Height, Is.InRange(ChristmasDecor.MinHeight, ChristmasDecor.MaxHeight));
                Assert.GreaterOrEqual(math.abs(s.Pos.y - road.N), 3f + RoadConstants.ShoulderOf(3f) + ChristmasDecor.RoadClearM + crown - 1e-3f, $"id {id}: off the road");
                if (s.Pos.y > 504f) front++;
            }
            Assert.GreaterOrEqual(placed, 55, "a lone house on a plot nearly always finds a place");
            Assert.Greater(front, placed / 2, "most in the front garden, towards the road");
        }

        [Test]
        public void NeverOnAnotherHouseOrInTheTilesEdgeBand()
        {
            // A row 15 m apart (5 m gaps: too narrow on the sides) and a house at the tile's corner.
            var boxes = new List<FootprintBox>();
            for (int i = 0; i < 12; i++) boxes.Add(House(300 + 15 * i, 300));
            boxes.Add(House(8, 8));
            var houses = new List<(int, long)>();
            for (int i = 0; i < boxes.Count; i++) houses.Add((i, 1000 + i));
            var output = new List<ChristmasDecor.Spruce>();
            ChristmasDecor.PlaceSpruces(houses, boxes, Tile, null, _ => 10f, _ => 0f, output);
            Assert.Greater(output.Count, 0);
            foreach (var s in output)
            {
                float crown = s.Height * ChristmasDecor.CrownRatio;
                int near = 0;
                foreach (var b in boxes)
                {
                    float d = Dist(s.Pos, b);
                    if (d < ChristmasDecor.SpruceMinM) Assert.GreaterOrEqual(d, crown + ChristmasDecor.HouseClearM - 1e-3f, "clear of the neighbours");
                    if (d <= ChristmasDecor.SpruceMaxM) near++;
                }
                Assert.Greater(near, 0);
                Assert.That(s.Pos.x, Is.InRange(ChristmasDecor.EdgeBandM, Tile.SizeM - ChristmasDecor.EdgeBandM));
                Assert.That(s.Pos.y, Is.InRange(ChristmasDecor.EdgeBandM, Tile.SizeM - ChristmasDecor.EdgeBandM));
            }
            // Steep or wet ground: none.
            output.Clear();
            ChristmasDecor.PlaceSpruces(houses, boxes, Tile, null, _ => 10f, _ => 0.6f, output);
            Assert.AreEqual(0, output.Count, "not on a steep slope");
            ChristmasDecor.PlaceSpruces(houses, boxes, Tile, null, _ => 0.2f, _ => 0f, output);
            Assert.AreEqual(0, output.Count, "not in the fjord");
        }

        [Test]
        public void ATownTileGetsAFewSprucesAndCandleCodes()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            for (int k = 0; k < 400; k++)
            {
                double e = 40 * (k % 20) + 100, n = 40 * (k / 20) + 100;
                var b = new Building { Id = 7000 + k };
                foreach (var d in new[] { new double2(-5, -4), new double2(5, -4), new double2(5, 4), new double2(-5, 4) }) b.Polygon.Add(new Utm33(e + d.x, n + d.y));
                f.Buildings.Add(b);
            }
            var set = Buildings.Build(f, Tile, _ => 10f, _ => 0f, null);
            Assert.AreEqual(400, set.Count);
            int detached = 0, want = 0;
            for (int k = 0; k < set.Count; k++)
                if (set.Styles[k].Kind == HouseKind.Detached) { detached++; if (ChristmasDecor.WantsSpruce(7000 + k, HouseKind.Detached)) want++; }
            Assert.Greater(detached, 300);
            Assert.That(set.Spruces.Count, Is.InRange(math.max(1, want * 3 / 4), want), "most houses that want one find a place on 40 m plots");
            Assert.IsNotNull(set.SpruceMesh);
            Assert.AreEqual(2, set.SpruceMesh.subMeshCount, "trees and their light pools");
            // The walls carry the variant over the old code (dark frames still read as before).
            var uv1 = new List<Vector4>(); set.Faces.Read(set.Mesh, uv1, null);
            var codes = new HashSet<int>();
            foreach (var u in uv1) { int code = (int)math.round(u.x); if (code % 4 == 0) codes.Add(code / 2048); }
            Assert.IsTrue(codes.Contains(0) && (codes.Contains(1) || codes.Contains(2) || codes.Contains(3)));
            set.DestroyMeshes();
            Assert.IsNull(set.SpruceMesh);
        }
    }
}
