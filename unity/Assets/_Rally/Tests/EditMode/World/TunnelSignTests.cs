using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Sign posts of a street over a shallow tube (owner 2026-12-20, Tåsentunnelen, Ring 3, Oslo: "The tunnel is undrivable"):
    /// Bergrådveien and Kaj Munks vei run over the tube, their plates took the tube as their road and their posts stood on its
    /// floor at the shoulder, where the car stuck. A plate belongs to the street unless NVDB's height puts it under it, and a post
    /// stands at its road's level (tasks/test_spots.md).
    /// </summary>
    public class TunnelSignTests
    {
        const double TubeN = 6781000, StreetN = 6780997;
        const float TubeY = 118f, StreetY = 130f;

        /// <summary>A tube along N = <see cref="TubeN"/> (graded <see cref="TubeY"/>) and a street on the ground 3 m south of it (<see cref="StreetY"/>).</summary>
        sealed class TubeUnderStreet : IRoadQuery
        {
            static RoadHit Tube(Utm33 p) => new RoadHit { Id = 1, Distance = math.abs(p.N - TubeN), Point = new double2(p.E, TubeN), Tangent = new double2(1, 0), Half = 3.5f, RoadY = TubeY, Tunnel = true };
            static RoadHit Street(Utm33 p) => new RoadHit { Id = 2, Distance = math.abs(p.N - StreetN), Point = new double2(p.E, StreetN), Tangent = new double2(1, 0), Half = 3f, RoadY = StreetY };
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var t = Tube(p); var s = Street(p);
                hit = t.Distance <= s.Distance ? t : s;
                return hit.Distance <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                if (layer == RoadLayer.Any) return Nearest(p, limit, out hit);
                hit = layer == RoadLayer.Tunnel ? Tube(p) : Street(p);
                return layer != RoadLayer.Deck && hit.Distance <= limit;
            }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 1;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        /// <summary>Two one-way tubes 9 m apart (Tåsentunnelen's are 8–10 m), one room with no wall between them.</summary>
        sealed class TwinTubes : IRoadQuery
        {
            static RoadHit Tube(Utm33 p, long id, double n) => new RoadHit { Id = id, Distance = math.abs(p.N - n), Point = new double2(p.E, n), Tangent = new double2(1, 0), Half = 3.5f, RoadY = TubeY, Tunnel = true };
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var a = Tube(p, 1, TubeN); var b = Tube(p, 2, TubeN - 9);
                hit = a.Distance <= b.Distance ? a : b;
                return hit.Distance <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                if (layer == RoadLayer.Any || layer == RoadLayer.Tunnel) return Nearest(p, limit, out hit);
                hit = default; return false;
            }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 2;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static readonly Bounds25833 Tile = new TileKey(TileKind.Coarse, 125, 3311).Bounds;

        static SignPlate Plate(long id, double n, double height) => new SignPlate
        {
            Id = id, Code = "362.50", Number = "362.50", Position = new Utm33(257000 + id * 40, n), Facing = SignFacing.With, Side = RoadSide.Right, Height = height,
        };

        [Test]
        public void AStreetPlateOverATubeBelongsToTheStreet()
        {
            var roads = new TubeUnderStreet();
            // 1 m north of the tube's line, 4 m from the street's: the tube is nearer
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(1, TubeN + 1, double.NaN), out var a));
            Assert.IsFalse(a.Tunnel, "no height: the street on the ground");
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(2, TubeN + 1, -99999), out var b));
            Assert.IsFalse(b.Tunnel, "NVDB's -99999 is no height");
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(3, TubeN + 1, 129), out var c));
            Assert.IsFalse(c.Tunnel, "at the street's height");
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(4, TubeN + 1, 121), out var d));
            Assert.IsTrue(d.Tunnel, "well under the street: the tunnel's own plate (an emergency exit sign)");
            // nearer the street's line, but NVDB has it down in the tube
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(5, StreetN - 1, 121), out var e));
            Assert.IsTrue(e.Tunnel, "the tunnel's own plate under the street stays in the tunnel");
            Assert.IsTrue(SignPlacement.RoadOf(roads, Plate(6, StreetN - 1, double.NaN), out var f));
            Assert.IsFalse(f.Tunnel);
        }

        [Test]
        public void PostsStandAtTheirRoadsLevel()
        {
            var roads = new TubeUnderStreet();
            var plates = new List<SignPlate> { Plate(1, TubeN + 1, double.NaN), Plate(2, TubeN + 1, 121) };
            var posts = SignPlacement.Place(plates, roads, p => SignCatalog.For(p), Tile, out _, out _);
            Assert.AreEqual(2, posts.Count);
            var street = posts.Find(p => p.Id == 1); var tube = posts.Find(p => p.Id == 2);
            Assert.AreEqual(StreetY, street.Level, 1e-4, "the street's post at the street's level");
            Assert.AreEqual(TubeY, tube.Level, 1e-4, "the tube's post at the tube's level");
            // the street's post on the street's shoulder (north of it, towards the plate), not on the tube's
            double setback = RoadConstants.FlatHalf(3f) + SignPlacement.PostSetback;
            Assert.AreEqual(StreetN + setback, street.Position.N, 1e-6);
        }

        [Test]
        public void ATubesPostDoesNotStandInTheOtherTubesRoom()
        {
            var roads = new TwinTubes();
            // south of the north tube, between the two: set back into its wall, which is not there (the south tube's room)
            var between = Plate(1, TubeN - 1.5, 121);
            // north of the north tube: into its wall, the rock
            var outside = Plate(2, TubeN + 1.5, 121);
            var posts = SignPlacement.Place(new List<SignPlate> { between, outside }, roads, p => SignCatalog.For(p), Tile, out int skipped, out _);
            Assert.AreEqual(1, posts.Count);
            Assert.AreEqual(2, posts[0].Id, "the post in the wall stays");
            Assert.AreEqual(1, skipped, "the post on the other tube's floor is not built");
        }
    }
}
