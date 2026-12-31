using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Vehicle;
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
        sealed class TwinTubes : IRoadQuery, ITubeLevels
        {
            readonly double apart; public TwinTubes(double apart = 9) { this.apart = apart; }
            public bool NearestTubeExcept(Utm33 p, double limit, long exclude, out RoadHit hit) { hit = exclude == 1 ? Tube(p, 2, TubeN - apart) : Tube(p, 1, TubeN); return hit.Distance <= limit; }
            public bool NearestAtLevel(Utm33 p, double limit, RoadLayer layer, float level, out RoadHit hit) => Nearest(p, limit, out hit);
            static RoadHit Tube(Utm33 p, long id, double n) => new RoadHit { Id = id, Distance = math.abs(p.N - n), Point = new double2(p.E, n), Tangent = new double2(1, 0), Half = 3.5f, RoadY = TubeY, Tunnel = true };
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var a = Tube(p, 1, TubeN); var b = Tube(p, 2, TubeN - apart);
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

        /// <summary>
        /// Until 2026-12-27 this test wanted "the post in the wall stays": a tunnel's posts stood 0.4 m behind the wall's face so that no car could hit them (Tåsentunnelen, 2026-12-20), and with them every plate was in
        /// the rock, seen by nobody. Now a plate hangs on the wall's face, over the cars' roofs, with no post: also on the wall that two tubes share, and nowhere where the two are one room.
        /// </summary>
        [Test]
        public void ATubesPlateHangsOnTheWallThereIs()
        {
            var plates = new List<SignPlate> { Plate(1, TubeN - 1.5, 121), Plate(2, TubeN + 1.5, 121) };   // between the two tubes, and on the rock's side
            var posts = SignPlacement.Place(plates, new TwinTubes(9), p => SignCatalog.For(p), Tile, out int skipped, out _);
            Assert.AreEqual(2, posts.Count); Assert.AreEqual(0, skipped);
            var between = posts.Find(p => p.Id == 1); var rock = posts.Find(p => p.Id == 2);
            Assert.AreEqual(TubeN - RoadConstants.WallBetween(3.5f, 2f), between.Position.N, 1e-3, "on the wall between them");
            Assert.AreEqual(TubeN + RoadConstants.TunnelHalf(3.5f), rock.Position.N, 1e-3, "on its own wall");
            Assert.IsTrue(between.OnWall && rock.OnWall);
            // 7.5 m apart their lanes nearly touch: one room, no wall to hang it on
            posts = SignPlacement.Place(plates, new TwinTubes(7.5), p => SignCatalog.For(p), Tile, out skipped, out _);
            Assert.AreEqual(1, posts.Count); Assert.AreEqual(2, posts[0].Id); Assert.AreEqual(1, skipped);
        }

        /// <summary>Over the tube's plan as <see cref="TubeUnderStreet"/> has it: the tube's floor unless a street's prop asks (as the game's PropInTunnel).</summary>
        static bool InTube(IRoadQuery roads, Utm33 p) => math.abs(p.N - TubeN) <= RoadConstants.TunnelHalf(3.5f) + RoadConstants.TunnelWallThick && float.IsNaN(TubeCover.PropLevel(roads, p));

        [Test]
        public void WhatStandsByAStreetOverATubeIsAtTheStreetsLevel()
        {
            var roads = new TubeUnderStreet();
            var over = new Utm33(257000, TubeN + 1);
            roads.Nearest(over, 30, RoadLayer.Ground, out var street);
            Assert.AreEqual(StreetY, TubeCover.Level(roads, over, street, 1), 1e-4, "the car on the street over the tube: the street");
            Assert.AreEqual(StreetY, TubeCover.PropLevel(roads, over), 1e-4);
            var mouth = street; mouth.RoadY = TubeY + 1f;
            Assert.IsNaN(TubeCover.Level(roads, over, mouth, 1), "at a mouth the street and the tube are one road: the ground's own answer");
            var away = new Utm33(257000, TubeN + 30);
            roads.Nearest(away, 40, RoadLayer.Ground, out var far);
            Assert.IsNaN(TubeCover.Level(roads, away, far, TubeCover.PropReach), "no tube under the point");
            var lane = new Utm33(257000, TubeN + 4);   // over the tube, 7 m from the street's centre line
            roads.Nearest(lane, 30, RoadLayer.Ground, out var beside);
            Assert.Greater(beside.Distance, RoadConstants.FlatHalf(3f) + StartSnap.LevelMargin);
            Assert.IsNaN(TubeCover.Level(roads, lane, beside, StartSnap.LevelMargin), "a car goes onto the street only from its flat band");
            Assert.AreEqual(StreetY, TubeCover.Level(roads, lane, beside, TubeCover.PropReach), 1e-4, "a light pole that far out is still the street's");
        }

        [Test]
        public void AStreetsLightAndSpeedCameraOverATubeAreBuiltOnTheStreet()
        {
            var roads = new TubeUnderStreet();
            var set = new LightSet();
            set.Points.Add(new LightPoint { Id = 7, Position = new Utm33(257000, TubeN + 1) });   // north of the street, over the tube's axis
            var posts = LightPlacement.Place(set, roads, Tile, p => InTube(roads, p), out var st);
            Assert.AreEqual(1, posts.Count, $"the street's light stays (deck/tunnel {st.DeckOrTunnel}, on road {st.OnRoad})");
            Assert.Greater(posts[0].Position.N, StreetN + RoadConstants.FlatHalf(3f), "beside the street, outside its flat band");

            var cam = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 9, Position = new Utm33(257100, TubeN + 1) }, roads, p => InTube(roads, p));
            Assert.AreEqual(StreetN, cam.Gate.N, 1e-6, "the street's camera measures the street");
            Assert.IsTrue(cam.Drawn, "and its box is built");
            var tubeCam = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 10, Position = new Utm33(257200, TubeN + 1), InTunnel = true }, roads, p => InTube(roads, p));
            Assert.AreEqual(TubeN, tubeCam.Gate.N, 1e-6, "a camera registered in the tunnel stays the tube's");
        }

        /// <summary>A layered ground over a tube: the tube floor (<see cref="TubeY"/>) for a car with no level or under the roof, the street above it.</summary>
        sealed class Layered : IGround, ILayeredGround
        {
            public float ReferenceY { get; set; } = float.NaN;
            public float HeightAt(float2 xz) => float.IsNaN(ReferenceY) || ReferenceY < TubeY + 6f ? TubeY : StreetY;
            public Surface SurfaceAt(float2 xz) => Surface.Asphalt;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
            public bool TunnelAt(float2 xz, out TunnelSpot spot) { spot = default; return float.IsNaN(ReferenceY) || ReferenceY < TubeY + 6f; }
        }

        [Test]
        public void ACarPutOnAStreetOverATubeStandsOnTheStreet()
        {
            var spec = CarSpec.For(CarKind.Porsche);
            var ground = new Layered();
            var s = CarState.Create(spec, 1);
            CarSim.Reset(ref s, spec, ground, float2.zero, 0f, StreetY);
            Assert.AreEqual(StreetY, s.Pos.y, 1e-4, "a drive link onto the street: on the street");
            Assert.IsNaN(ground.ReferenceY, "the ground's reference is left as it was");
            CarSim.Reset(ref s, spec, ground, float2.zero, 0f);
            Assert.AreEqual(TubeY, s.Pos.y, 1e-4, "no level: the ground's own answer (in the tube's plan its floor), as before");
        }

        /// <summary>
        /// Tåsentunnelen's exit ramp (owner 2026-12-20, "The tunnel is undrivable"): a narrow ramp tube (half 2 m) whose centre line runs
        /// 1.6 m from a wide main tube's (half 4.5 m) and 1.5 m higher. By the distance past the flat band the main tube ranks first everywhere.
        /// </summary>
        sealed class SplitTubes : IRoadQuery, ITubeLevels
        {
            public const double MainN = 6781000, RampN = 6781001.6;
            public const float MainY = 120f, RampY = 121.5f;
            static RoadHit Main(Utm33 p) => new RoadHit { Id = 1, Distance = math.abs(p.N - MainN), Point = new double2(p.E, MainN), Tangent = new double2(1, 0), Half = 4.5f, RoadY = MainY, Tunnel = true };
            static RoadHit Ramp(Utm33 p) => new RoadHit { Id = 2, Distance = math.abs(p.N - RampN), Point = new double2(p.E, RampN), Tangent = new double2(1, 0), Half = 2f, RoadY = RampY, Tunnel = true };
            static double Score(in RoadHit h) => h.Distance - RoadConstants.FlatHalf(h.Half);
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var m = Main(p); var r = Ramp(p);
                hit = Score(m) <= Score(r) ? m : r;   // RoadGraph's ranking
                return hit.Distance <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                if (layer == RoadLayer.Any || layer == RoadLayer.Tunnel) return Nearest(p, limit, out hit);
                hit = default; return false;
            }
            public bool NearestTubeExcept(Utm33 p, double limit, long exclude, out RoadHit hit)
            {
                hit = exclude == 1 ? Ramp(p) : Main(p);
                return hit.Distance <= limit;
            }
            public bool NearestAtLevel(Utm33 p, double limit, RoadLayer layer, float level, out RoadHit hit) { hit = level > 0.5f * (MainY + RampY) ? Ramp(p) : Main(p); return hit.Distance <= limit; }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 2;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        [Test]
        public void ACarOnARampClimbingOutOfATubeReadsTheRampsFloor()
        {
            var world = new TileWorld(null, null) { Roads = new SplitTubes() };
            float2 onRamp = FloatingOrigin.ToWorldXZ(new Utm33(257000, SplitTubes.RampN)), onMain = FloatingOrigin.ToWorldXZ(new Utm33(257000, SplitTubes.MainN));
            float lift = RoadConstants.RoadLift;
            try
            {
                world.ReferenceY = SplitTubes.RampY + lift;
                Assert.IsTrue(world.TunnelAt(onRamp, out var ramp));
                Assert.AreEqual(SplitTubes.RampY, ramp.Floor - lift, 0.5f, "a car up on the ramp, on its centre line: the ramp's floor, not the main tube's 1.5 m under it");
                world.ReferenceY = SplitTubes.MainY + lift;
                Assert.IsTrue(world.TunnelAt(onMain, out var main));
                Assert.AreEqual(SplitTubes.MainY, main.Floor - lift, 0.5f, "a car in the main tube stays on its floor");
                Assert.IsTrue(world.TunnelAt(onRamp, out var under));
                Assert.AreEqual(SplitTubes.MainY, under.Floor - lift, 0.5f, "on the main tube's floor under the ramp's line (1.6 m over): still the main tube (no jump up a step)");
                world.ReferenceY = float.NaN;
                Assert.IsTrue(world.TunnelAt(onRamp, out var placed));
                Assert.AreEqual(SplitTubes.MainY, placed.Floor - lift, 0.5f, "no level (a post, the camera): as before");
                TileWorld.TubeRules = false;
                world.ReferenceY = SplitTubes.RampY + lift;
                Assert.IsTrue(world.TunnelAt(onRamp, out var old));
                Assert.AreEqual(SplitTubes.MainY, old.Floor - lift, 0.5f, "the A/B switch off: the main tube's floor on the ramp (the bug)");
            }
            finally { TileWorld.TubeRules = true; }
        }

        /// <summary>Roads given as hits by layer, ranked as RoadGraph ranks them; a hit's distance is fixed whatever the point.</summary>
        sealed class Hits : IRoadQuery, ITubeLevels, IDeckLevels
        {
            readonly RoadHit[] all; public Hits(params RoadHit[] all) => this.all = all;
            bool Best(double limit, Func<RoadHit, bool> which, out RoadHit hit)
            {
                hit = default; double score = double.PositiveInfinity;
                foreach (var h in all) if (h.Distance <= limit && which(h) && h.Distance - RoadConstants.FlatHalf(h.Half) < score) { score = h.Distance - RoadConstants.FlatHalf(h.Half); hit = h; }
                return !double.IsInfinity(score);
            }
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit) => Best(limit, h => true, out hit);
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Best(limit, h => layer == RoadLayer.Any || layer == RoadLayer.Tunnel && h.Tunnel || layer == RoadLayer.Deck && h.Bridge || layer == RoadLayer.Ground && !h.Tunnel && !h.Bridge, out hit);
            public bool NearestTubeExcept(Utm33 p, double limit, long exclude, out RoadHit hit) => Best(limit, h => h.Tunnel && h.Id != exclude, out hit);
            public bool NearestAtLevel(Utm33 p, double limit, RoadLayer layer, float level, out RoadHit hit) => Best(limit, h => h.Tunnel == (layer == RoadLayer.Tunnel) && h.Bridge == (layer == RoadLayer.Deck) && math.abs(h.RoadY - level) <= RoadConstants.PassOver, out hit);
            public bool HighestDeck(Utm33 p, double limit, float most, float same, out RoadHit hit)
            {
                float top = float.NegativeInfinity; foreach (var h in all) if (h.Bridge && h.RoadY <= most && h.Distance <= RoadConstants.DeckHalf(h.Half)) top = math.max(top, h.RoadY);
                return Best(limit, h => h.Bridge && h.RoadY <= most && h.RoadY >= top - same, out hit);
            }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => Array.FindAll(all, h => h.Bridge).Length;
            public int TunnelSegmentCount => Array.FindAll(all, h => h.Tunnel).Length;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        /// <summary>31 Dec 2026, the E6 at Kværner (59.90342, 10.78315): on the upper of two decks, over the lower one's middle, the car fell 7 m onto that one.</summary>
        [Test]
        public void ACarOnOneOfTwoDecksOverEachOtherStandsOnItsOwn()
        {
            RoadHit Deck(long id, double d, float y) => new RoadHit { Id = id, Distance = d, Tangent = new double2(1, 0), Half = 3f, RoadY = y, Bridge = true };
            foreach (bool upperNearer in new[] { false, true })
            {
                var world = new TileWorld(null, null) { Roads = new Hits(Deck(1, upperNearer ? 1.7 : 0.1, 13.9f), Deck(2, upperNearer ? 0.1 : 1.7, 21.7f)) };
                float low = RoadConstants.DeckTop(13.9f), up = RoadConstants.DeckTop(21.7f);
                foreach (float over in new[] { 0f, 0.4f, 3f }) { world.ReferenceY = up + over; Assert.AreEqual(up, world.HeightAt(0f), 0.3f, $"{over} m over the upper deck, {(upperNearer ? "its own" : "the other's")} middle nearer"); }
                foreach (float over in new[] { 0f, 0.4f, 3f }) { world.ReferenceY = low + over; Assert.AreEqual(low, world.HeightAt(0f), 0.3f, $"{over} m over the lower deck"); }
            }
        }

        /// <summary>27 Dec 2026 (Tools/drivescan), Kristiansand 58.15327, 7.99323: over an exit's loop, two of whose ways rank first and second 9 m below, the car keeps its own floor.</summary>
        [Test]
        public void ACarOverTwoLowerTubesStandsOnItsOwn()
        {
            RoadHit Tube(long id, double d, float y) => new RoadHit { Id = id, Distance = d, Tangent = new double2(1, 0), Half = 2f, RoadY = y, Tunnel = true };
            var world = new TileWorld(null, null) { Roads = new Hits(Tube(1, 0.3, 0.8f), Tube(2, 1.1, 0.8f), Tube(3, 1.4, 10f)) };
            world.ReferenceY = 10.3f; Assert.IsTrue(world.TunnelAt(0f, out var up), "in the upper tube"); Assert.AreEqual(10f, up.Floor, 0.5f);
            world.ReferenceY = 1.1f; Assert.IsTrue(world.TunnelAt(0f, out var low)); Assert.AreEqual(0.8f, low.Floor, 0.5f, "a car on the loop below stays there");
            world.ReferenceY = 40f; Assert.IsFalse(world.TunnelAt(0f, out _), "on the mountain over them: in none");
        }

        /// <summary>
        /// 27 Dec 2026 (Tools/drivescan), E18 59.31435, 10.37010: 0.3 m into a portal a slip road ending there is a hand nearer than the tube, and the main road ranks first from 5 m back. The tube gave
        /// the point to the first and the ground to the second's rule: neither, and the mountain stood across the right lane.
        /// </summary>
        [Test]
        public void ASlipRoadEndingAtAPortalLeavesNoGapInTheLane()
        {
            RoadHit Road(long id, double d, float half, bool tube = false) => new RoadHit { Id = id, Distance = d, Tangent = new double2(0, 1), Half = half, RoadY = 36.7f, Tunnel = tube };
            var world = new TileWorld(null, null) { Roads = new Hits(Road(1, 6.87, 6.75f), Road(2, 4.43, 3f), Road(3, 4.5, 6.25f, true)) };
            world.ReferenceY = 37f; Assert.IsTrue(world.TunnelAt(0f, out var t), "in the tube, or on the road before it"); Assert.AreEqual(36.7f, t.Floor, 0.5f);
            world.Roads = new Hits(Road(1, 4.4, 6.75f), Road(2, 4.43, 3f), Road(3, 4.5, 6.25f, true));
            Assert.IsFalse(world.TunnelAt(0f, out _), "before the portal the road has it"); Assert.AreEqual(36.7f, world.HeightAt(0f), 0.5f);
        }

        /// <summary>27 Dec 2026 (Tools/drivescan), 60.42679, 5.59230: a road runs over a tunnel's mouth, 9 m up; a car on the road into the mouth stands on that one, a car up there on the other.</summary>
        [Test]
        public void ARoadOverATunnelMouthLeavesTheRoadIntoIt()
        {
            RoadHit Road(long id, double d, float half, float y, bool tube = false) => new RoadHit { Id = id, Distance = d, Tangent = new double2(0, 1), Half = half, RoadY = y, Tunnel = tube };
            var world = new TileWorld(null, null) { Roads = new Hits(Road(1, 0.6, 3.3f, 58.4f), Road(2, 2.14, 3.8f, 49f), Road(3, 2.2, 3.9f, 49f, true)) };
            world.ReferenceY = 49.3f; Assert.AreEqual(49f, world.HeightAt(0f), 0.5f, "before the mouth, under the other road"); Assert.IsFalse(world.TunnelAt(0f, out _));
            world.ReferenceY = 58.7f; Assert.AreEqual(58.4f, world.HeightAt(0f), 0.5f, "on the road over it");
        }

        /// <summary>31 Dec 2026 (Tools/drivescan), 59.89961, 10.75749: a slip road 3.1 m higher beside the main road; its band reaches over the main road's lane, and the car was lifted 2.7 m for 3 m of road.</summary>
        [Test]
        public void ACarInItsLaneIsNotLiftedToTheSlipRoadBesideIt()
        {
            RoadHit Road(long id, double d, float half, float y) => new RoadHit { Id = id, Distance = d, Tangent = new double2(0, 1), Half = half, RoadY = y };
            var world = new TileWorld(null, null) { Roads = new Hits(Road(1, 3.4, 3.5f, 13.2f), Road(2, 1.6, 3.5f, 10.3f)) };
            world.ReferenceY = 10.8f; Assert.AreEqual(10.3f, world.HeightAt(0f), 0.5f, "on the main road");
            world.ReferenceY = 13.5f; Assert.AreEqual(13.2f, world.HeightAt(0f), 0.5f, "a car on the slip road stays up there");
        }

        /// <summary>Tåsentunnelen's exit ramp beside a street tube's portal: the ramp (on the ground, half 3 m) 5 m from the tube's line (half 2.75 m), 4.5 m over its road.</summary>
        sealed class RampBesideTube : IRoadQuery
        {
            public const double TubeN = 6781000, RampN = 6781005;
            public const float TubeY = 126f, RampY = 130.5f;
            static RoadHit Tube(Utm33 p) => new RoadHit { Id = 1, Distance = math.abs(p.N - TubeN), Point = new double2(p.E, TubeN), Tangent = new double2(1, 0), Half = 2.75f, RoadY = TubeY, Tunnel = true };
            static RoadHit Ramp(Utm33 p) => new RoadHit { Id = 2, Distance = math.abs(p.N - RampN), Point = new double2(p.E, RampN), Tangent = new double2(1, 0), Half = 3f, RoadY = RampY };
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                var a = Tube(p); var b = Ramp(p);
                hit = a.Distance - RoadConstants.FlatHalf(a.Half) <= b.Distance - RoadConstants.FlatHalf(b.Half) ? a : b;
                return hit.Distance <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                if (layer == RoadLayer.Any) return Nearest(p, limit, out hit);
                hit = layer == RoadLayer.Tunnel ? Tube(p) : layer == RoadLayer.Ground ? Ramp(p) : default;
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

        [Test]
        public void ACarOnARoadBesideATubeAndHighOverItsFloorIsNotInIt()
        {
            var world = new TileWorld(null, null) { Roads = new RampBesideTube() };
            float2 onRamp = FloatingOrigin.ToWorldXZ(new Utm33(257000, RampBesideTube.RampN - 0.5)), inTube = FloatingOrigin.ToWorldXZ(new Utm33(257000, RampBesideTube.TubeN + 1));
            float lift = RoadConstants.RoadLift;
            world.ReferenceY = RampBesideTube.RampY + lift;
            Assert.IsFalse(world.TunnelAt(onRamp, out _), "a car on the ramp, within the tube's wall reach but 4.5 m over its floor: not in the tube");
            Assert.AreEqual(RampBesideTube.RampY, world.HeightAt(onRamp) - lift, 0.5f, "its wheels read the ramp");
            float2 overTube = FloatingOrigin.ToWorldXZ(new Utm33(257000, RampBesideTube.TubeN + 2.5));
            Assert.IsFalse(world.TunnelAt(overTube, out _), "on the ramp's band over the tube's own (the ramp loops over the portal's first metres): on the ramp");
            Assert.AreEqual(RampBesideTube.RampY, world.HeightAt(overTube) - lift, 0.5f);
            world.ReferenceY = RampBesideTube.TubeY + 6f;
            float2 offRamp = FloatingOrigin.ToWorldXZ(new Utm33(257000, RampBesideTube.TubeN - 1));
            Assert.IsFalse(world.TunnelAt(offRamp, out _), "a car 6 m over the tube's floor off every road (the thin cover over a portal's first metres): over the tube, not in it");
            world.ReferenceY = RampBesideTube.TubeY + lift;
            Assert.IsTrue(world.TunnelAt(inTube, out var t), "a car in the tube stays in it");
            Assert.AreEqual(RampBesideTube.TubeY, t.Floor - lift, 0.5f);
            world.ReferenceY = RampBesideTube.TubeY + lift;
            float2 byWall = FloatingOrigin.ToWorldXZ(new Utm33(257000, RampBesideTube.TubeN + RoadConstants.FlatHalf(2.75f) + 0.3));
            Assert.IsTrue(world.TunnelAt(byWall, out _), "a car at the tube's level rubbing its wall, under the ramp's band: stays in the tube");
        }
    }
}
