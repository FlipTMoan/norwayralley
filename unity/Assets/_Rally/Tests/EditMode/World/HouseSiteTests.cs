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
        sealed class Road : IRoadQuery
        {
            public double N = 1000; public float Half = 3f, Y = 5f;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - N);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, N), Tangent = new double2(1, 0), Half = Half, RoadY = Y };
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
    }
}
