using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// A house on a slope stands on a plinth that reaches the lowest ground under its walls (owner 2026-12-16: a barn by Nupsveien,
    /// 68.82363 16.41861, hung half in the air): the natural ground round the ring, not one slope read at the centre, and a road's cut
    /// beside it.
    /// </summary>
    public class HouseSiteTests
    {
        /// <summary>One straight road along N = <see cref="N"/>, carriageway half <see cref="Half"/>, graded at <see cref="Y"/>.</summary>
        sealed class Road : IRoadQuery, IDrivableRoads
        {
            public double N = 1000; public float Half = 3f, Y = 5f; public bool Bridge, Car = true, Street;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - N);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, N), Tangent = new double2(1, 0), Half = Half, RoadY = Y, Bridge = Bridge };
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
            public bool CarWay(long way) => Car;
            public bool StreetWay(long way) => Street;
            public bool PatchAt(Utm33 p, out bool closedToCars) { closedToCars = false; return false; }
        }

        static BuildingSet Build(System.Func<Utm33, float> ground, IRoadQuery roads, double e0, double n0, double w = 12, double d = 8)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var f = new Features();
            var b = new Building { Id = 7 };
            b.Polygon.Add(new Utm33(e0, n0)); b.Polygon.Add(new Utm33(e0 + w, n0)); b.Polygon.Add(new Utm33(e0 + w, n0 + d)); b.Polygon.Add(new Utm33(e0, n0 + d));
            f.Buildings.Add(b);
            // The slope the game passes is the carved grid's: flat (0) where a road's band runs, whatever the ground under the corners.
            return Buildings.Build(f, new TileKey(TileKind.Coarse, 0, 0), ground, _ => 0f, roads);
        }

        [Test]
        public void PlinthReachesTheDownhillCorner()
        {
            // 12 × 8 m on a 30 % slope rising north: 2.4 m from the low wall to the high one.
            var set = Build(p => 20f + 0.3f * (float)(p.N - 500), null, 500, 500);
            Assert.AreEqual(1, set.Count);
            Assert.LessOrEqual(set.Plinths[0], 20f - 0.3f, "the plinth reaches the ground under the low wall");
        }

        [Test]
        public void PlinthReachesDownIntoTheRoadCut()
        {
            // A road 5 m under the natural ground, the house's wall 4 m beyond its carriageway: the cut slope runs down beside the wall.
            var road = new Road { Y = 15f };
            var set = Build(_ => 20f, road, 500, road.N + 7);
            Assert.AreEqual(1, set.Count);
            Assert.LessOrEqual(set.Plinths[0], road.Y - RoadBody.DeepDepth, "down to the road's ditch");
            var flat = Build(_ => 20f, null, 500, road.N + 7);
            Assert.AreEqual(20f - 0.4f, flat.Plinths[0], 1e-3f, "on level ground away from roads the plinth is as before");
        }

        [Test]
        public void PlinthReachesTheCliffFootBetweenGridNodes()
        {
            // A cliff edge just south of the house (owner 2026-12-16, two houses in Lofoten): every ring point reads the bench (20 m),
            // the coarse grid's node 1.5 m south of the wall the cliff's foot (12 m). The foundation wall reaches the foot.
            var set = Build(p => p.N < 505 ? 12f : 20f, null, 500, 505.5);
            Assert.AreEqual(1, set.Count);
            Assert.LessOrEqual(set.Plinths[0], 12f - 0.3f, "down to the cliff's foot");
            Assert.AreEqual(20f, set.Floors[0], 1e-3f, "the floor stays on the bench");
        }

        [Test]
        public void PlinthReachesDownToARailwayBed()
        {
            // The garage by Hovedbanen (59.94851, 10.91904, OSM 182086140; 28 Dec 2026): natural ground 156.7 m, its foot 154.1 m, the drawn ground 149.1 m, dug for the railway 16 m away.
            const string dir = "Assets/_Rally/Runtime/World/Resources/Trains/"; var was = RailLines.InUse;
            var rail = new RailLines(System.IO.File.ReadAllBytes(dir + "Lines.bytes"), System.IO.File.ReadAllBytes(dir + "Timetable.bytes"));
            var ring = new List<float2> { new float2(-3, -3), new float2(3, -3), new float2(3, 3), new float2(-3, 3) };
            float Low(Utm33 at, float ground) => Buildings.GroundUnderRing(ring, at, _ => ground, null);
            try
            {
                var garage = new Utm33(272116, 6652706.1);
                RailLines.InUse = null; Assert.AreEqual(156.7f, Low(garage, 156.7f), 1e-3f, "without the table as before");
                RailLines.InUse = rail; Assert.That(Low(garage, 156.7f), Is.InRange(146f, 149.1f), "down to the bed, not through it");
                Assert.AreEqual(140f, Low(garage, 140f), 1e-3f, "a railway on a bank over the house digs nothing");

                // Beside every kind of stretch of the table: only one on the ground digs.
                int ground = 0, other = 0;
                for (int l = 0; l < rail.Links.Length && (ground < 20 || other < 20); l++)
                {
                    float s = rail.Links[l].Length / 2; byte kind = rail.KindAt(l, s); if (kind == RailLines.Ground ? ground >= 20 : other >= 20) continue;
                    var on = rail.At(l, s, out var along); var at = on + new double2(-along.y, along.x) * 12; float y = rail.Height(l, s) + 8f;
                    bool alone = true; for (int k = 0; k < 24; k++) { double a = k * math.PI_DBL / 12; if (rail.Nearest(at + new double2(math.cos(a), math.sin(a)) * 9, default, 45, out int m, out float ms, out _) && rail.KindAt(m, ms) != kind) alone = false; }
                    if (!alone) continue;
                    float low = Low(new Utm33(at.x, at.y), y);
                    if (kind == RailLines.Ground) { ground++; Assert.Less(low, y - 5f, $"link {l}"); } else { other++; Assert.AreEqual(y, low, 1e-3f, $"link {l}: a bridge or a tunnel digs nothing"); }
                }
                Assert.Greater(ground, 10); Assert.Greater(other, 3);
            }
            finally { RailLines.InUse = was; }
        }

        [Test]
        public void NoHouseOnARoadBand()
        {
            // Road half 3 m, shoulder 1 m: the band reaches 4 m from the centre line. Houses 12 × 10 m, centres 8 m or more away.
            var road = new Road();
            var on = Build(_ => 10f, road, 500, road.N + 3.0, 12, 10);
            Assert.AreEqual(0, on.Count, "a wall 1 m into the band: not built");
            Assert.AreEqual(1, on.OnRoadDropped);
            Assert.AreEqual(1, Build(_ => 10f, road, 500, road.N + 3.8, 12, 10).Count, "a 0.2 m graze (width noise): kept");
            Assert.AreEqual(1, Build(_ => 10f, new Road { Bridge = true }, 500, road.N + 3.0, 12, 10).Count, "a deck over it is not an overlap");
            Assert.AreEqual(1, Build(_ => 10f, new Road { Car = false }, 500, road.N + 3.0, 12, 10).Count, "a pedestrian street is not a drivable road");
        }

        [Test]
        public void TownStreetHasNoShoulderForHouses()
        {
            // Owner 2026-12-17: a town street has kerbs and walls at its edge, no rural shoulder. Half 3 m: the carriageway and kerb end 3.15 m out.
            // Houses 12 × 16 m: their centres stay over 8 m from the centre line (closer ones are left out by another rule).
            var street = new Road { Street = true };
            Assert.AreEqual(1, Build(_ => 10f, street, 500, street.N + 3.2, 12, 16).Count, "a wall on the pavement only: kept in town");
            Assert.AreEqual(1, Build(_ => 10f, street, 500, street.N + 2.9, 12, 16).Count, "a 0.25 m graze of carriageway and kerb (width noise): kept");
            var into = Build(_ => 10f, street, 500, street.N + 2.0, 12, 16);
            Assert.AreEqual(0, into.Count, "a wall 1 m into the carriageway: not built");
            Assert.AreEqual(1, into.OnRoadDropped);
            Assert.AreEqual(0, Build(_ => 10f, new Road(), 500, street.N + 3.0, 12, 16).Count, "a rural road keeps its shoulder clear");
        }
    }
}
