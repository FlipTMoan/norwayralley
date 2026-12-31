using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Signs registered inside a tunnel (owner 2026-12-27, "Other signs in tunnels sos, telephone , speed limits, no passing should all be included in tunnels").</summary>
    public class TubePlateTests
    {
        const double TubeN = 6781000; const float TubeY = 118f;

        /// <summary>One tube along E.</summary>
        sealed class OneTube : IRoadQuery
        {
            /// <summary>Its mouth (E); the road outside is not in this fake.</summary>
            public double From = 0;
            RoadHit Tube(Utm33 p) { double e = math.max(p.E, From); return new RoadHit { Id = 1, Distance = math.length(new double2(p.E - e, p.N - TubeN)), Point = new double2(e, TubeN), Tangent = new double2(1, 0), Half = 3.5f, RoadY = TubeY, Tunnel = true, Depth = From > 0 ? (float)(e - From) : 500 }; }
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit) { hit = Tube(p); return hit.Distance <= limit; }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) { hit = Tube(p); return (layer == RoadLayer.Any || layer == RoadLayer.Tunnel) && hit.Distance <= limit; }
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 1;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static readonly Bounds25833 Tile = new TileKey(TileKind.Coarse, 125, 3311).Bounds;

        static SignPlate Registered(string code, SignFacing facing, double side = 4, SignSize size = SignSize.Medium, string text = "150 m", long id = 1)
            => new SignPlate { Id = id, Code = code, Number = code, Text = text, Position = new Utm33(257040, TubeN + side), Facing = facing, Side = side > 0 ? RoadSide.Left : RoadSide.Right, Height = TubeY + 2, Size = size };

        static SignMesh.PlateInfo[] Drawn(params SignPlate[] plates)
        {
            var posts = SignPlacement.Place(new List<SignPlate>(plates), new OneTube(), x => SignCatalog.For(x), Tile, out _, out _);
            var info = new List<SignMesh.PlateInfo>(); var face = new SignAtlas.Face { UvPerMm = new UnityEngine.Vector2(1e-4f, -1e-4f) };
            for (var steps = SignMesh.BuildSteps(posts, new Utm33(257000, TubeN), (_, level) => level, _ => face, new List<int>(), null, null, info); ;)
                try { if (!steps.MoveNext()) break; } catch (System.NullReferenceException) { break; } catch (System.Security.SecurityException) { break; }   // (the plates are listed before the mesh is made; none is made here)
            return info.ToArray();
        }

        /// <summary>Every kind and size: in front of the wall's face, clear of the lane, over the cars' roofs or flat on the wall.</summary>
        [Test]
        public void ARegisteredPlateInATubeIsSeenAndClearOfTheLane([Values("605", "606", "600", "601", "U604", "555", "570.1H", "570.2V", "362.80", "364.60", "334", "335", "336", "914H", "916")] string code,
            [Values(SignSize.Small, SignSize.Medium, SignSize.Large)] SignSize size, [Values(SignFacing.With, SignFacing.Against, SignFacing.Both, SignFacing.TowardRoad, SignFacing.AwayFromRoad)] SignFacing facing, [Values(4.0, -4.0)] double side)
        {
            var p = Registered(code, facing, side, size, code == "600" ? "@605@@606@" : code == "916" ? "3 km 1" : code == "601" ? "Radio P1 88,7" : "150 m");
            var d = Drawn(p); Assert.AreEqual(1, d.Length); var q = d[0];
            float wall = RoadConstants.TunnelHalf(3.5f), lane = 3.5f - RoadConstants.EdgeInset(3.5f), across = math.abs(q.Normal.x) * q.Width / 2, at = math.abs(q.Centre.z);
            Assert.AreEqual(math.sign(side), math.sign(q.Centre.z), "on its own side");
            Assert.Less(at + across, wall, "in front of the wall's face"); Assert.Greater(at - across, lane + 0.05f, "clear of the lane");
            float bottom = q.Centre.y - q.Height / 2 - TubeY, top = q.Centre.y + q.Height / 2 - TubeY;
            Assert.Less(top, RoadConstants.TunnelWall, "on the straight wall");
            if (math.abs(q.Normal.z) > 0.9) { Assert.Less(wall - at, 0.1f, "flat on the wall"); Assert.Less(q.Normal.z * q.Centre.z, 0, "faces the road"); }
            else if (code != "914H") Assert.GreaterOrEqual(bottom, 1.99f, "over a car's roof");
        }

        [Test]
        public void TheWayToTheExitHangsLeftAndRightOfOnePoint()
        {
            var d = Drawn(Registered("570.2V", SignFacing.TowardRoad, 4, SignSize.Medium, "150 m", 1), Registered("570.2H", SignFacing.TowardRoad, 4, SignSize.Medium, "100 m", 2));
            Assert.AreEqual(2, d.Length); Assert.AreEqual(d[0].Centre.y, d[1].Centre.y, 1e-4, "side by side");
            var v = System.Array.Find(d, x => x.Key == "570.2V"); var h = System.Array.Find(d, x => x.Key == "570.2H");
            Assert.Less(v.Centre.x, h.Centre.x, "the reader looks north: the arrow to the left is on the left"); Assert.GreaterOrEqual(h.Centre.x - v.Centre.x, v.Width);
            foreach (var q in d) { Assert.GreaterOrEqual(q.Centre.y - q.Height / 2 - TubeY, 1f); Assert.LessOrEqual(q.Centre.y + q.Height / 2 - TubeY, 1.5f, "N300: 1.0 to 1.5 m up"); }
        }

        /// <summary>All the distances of a long tunnel share two faces and the strip of digits, not a face each.</summary>
        [Test]
        public void DistancesToTheExitShareOneFace()
        {
            var keys = new HashSet<string>();
            for (int m = 25; m <= 1200; m += 25) foreach (var side in new[] { "V", "H" }) { var d = SignCatalog.For(Registered("570.2" + side, SignFacing.TowardRoad, 4, SignSize.Medium, m + " m")); keys.Add(SignAtlas.KeyOf(d)); Assert.AreEqual(m + " m", d.Letters); }
            Assert.AreEqual(2, keys.Count);
            Assert.AreEqual("150 m", SignCatalog.For(Registered("570.2V", SignFacing.TowardRoad, 4, SignSize.Medium, "150mV")).Letters); Assert.AreEqual("75 m", SignCatalog.For(Registered("570.2V", SignFacing.TowardRoad, 4, SignSize.Medium, "75")).Letters);
            Assert.IsNull(SignCatalog.For(Registered("570.2V", SignFacing.TowardRoad, 4, SignSize.Medium, "200 - 300")).Letters, "two distances: neither is made up");
        }

        /// <summary>The exit's figure runs towards the wall it hangs on, and a marker's bars fall from it, whatever letter the register has.</summary>
        [Test]
        public void AFigureRunsTowardsTheWallItHangsOn([Values("570.1V", "570.1H", "914V", "914H")] string code, [Values(4.0, -4.0)] double side)
        {
            foreach (var facing in new[] { SignFacing.With, SignFacing.Against })
            {
                var q = Drawn(Registered(code, facing, side))[0];
                // The reader looks along -normal: his right is (look.z, -look.x).
                var look = -q.Normal; float right = look.z * 0 - look.x * (float)math.sign(side);   // the wall's direction (0, side) on his right hand
                Assert.IsTrue(q.Key.EndsWith(right > 0 ? "H" : "V"), $"{code} {facing}: {q.Key}, the wall on his {(right > 0 ? "right" : "left")}");
            }
        }

        /// <summary>A plate registered outside the mouth stands on the shoulder of the road there, on a post.</summary>
        [Test]
        public void APlateBeforeTheMouthStandsOutside()
        {
            var p = Registered("362.80", SignFacing.With); p.Position = new Utm33(257040, TubeN + 5);
            var posts = SignPlacement.Place(new List<SignPlate> { p }, new OneTube { From = 257050 }, x => SignCatalog.For(x), Tile, out _, out _);
            Assert.AreEqual(1, posts.Count); Assert.IsFalse(posts[0].OnWall);
            Assert.GreaterOrEqual(posts[0].Position.N - TubeN, RoadConstants.FlatHalf(3.5f) + SignPlacement.PostSetback - 1e-3);
        }

        /// <summary>The register's objects are known by their numbers, in Bergen's tiles too: west of E = 0 a number came out above FirstId, and the object passed for one of NVDB's own plates.</summary>
        [Test]
        public void EveryRegisteredObjectIsKnownByItsNumber()
        {
            int west = 0; var ids = new HashSet<long>();
            for (int i = -40; i < 560; i++) for (int j = 3190; j < 3950; j++)
                foreach (var p in TubeObjects.At(i, j)) { Assert.LessOrEqual(p.Id, TubeObjects.FirstId, $"tile {i},{j}"); ids.Add(p.Id); if (i < 0) west++; }
            Assert.Greater(west, 500); Assert.Greater(ids.Count, 4000);
        }

        /// <summary>A hydrant or a station that lies by an open road (the tunnel's mouth is drawn further in) is left out, and the tile's other signs are placed (Bergen, 2026-12-31: a hydrant without a plate broke off the whole step).</summary>
        [Test]
        public void ARegisteredObjectBesideAnOpenRoadIsLeftOut_TheOtherSignsStand([Values(-7_000_000_001L, -6_999_999_999L)] long id)
        {
            var valve = Registered(TubeObjects.Valve, SignFacing.Both); valve.Id = id; valve.Position = new Utm33(257040, TubeN + 5);
            var sign = Registered("362.80", SignFacing.With); sign.Position = new Utm33(257030, TubeN + 5);
            var posts = SignPlacement.Place(new List<SignPlate> { valve, sign }, new OneTube { From = 257050 }, x => SignCatalog.For(x), Tile, out int skipped, out _);
            Assert.AreEqual(1, posts.Count); Assert.AreEqual("362.80", posts[0].Plates[0].Design.Key); Assert.AreEqual(1, skipped);
        }

        [Test]
        public void AServiceSignWithoutATextIsAStationInATunnelOnly()
        {
            var p = Registered("600", SignFacing.Both, 4, SignSize.Medium, null);
            Assert.IsNull(SignCatalog.For(p)); Assert.AreEqual("600|605,606", Drawn(p)[0].Key);
            Assert.IsNull(SignCatalog.For(Registered("600", SignFacing.Both, 4, SignSize.Medium, "@650.40@@650.11@@622@ Setran Gård 800 m")), "a farm's sign is not a station");
            Assert.AreEqual("600|606,605", SignCatalog.For(Registered("600", SignFacing.Both, 4, SignSize.Medium, "@ 606@605")).Key);
        }

        [Test]
        public void KilometresToTheMouthsAreReadAsRegistered([Values("3 km 1", "@34@3@@km@@44@1", "3@@km@@1")] string text) => Assert.AreEqual("916|3|1", SignCatalog.For(Registered("916", SignFacing.With, 4, SignSize.Medium, text)).Key);

        [Test]
        public void KilometresAreNotMadeUp([Values(null, "km", "3 km")] string text) => Assert.IsNull(SignCatalog.For(Registered("916", SignFacing.With, 4, SignSize.Medium, text)));

        static readonly List<SpeedLimitSegment> Eighty = new List<SpeedLimitSegment> { new SpeedLimitSegment { Kmh = 80, Points = { new Utm33(256000, TubeN), new Utm33(258000, TubeN) } } };

        /// <summary>A speed plate in a tunnel names the limit in the player's display; one that is registered with another gets it, and what was registered is told.</summary>
        [Test]
        public void ASpeedPlateInATunnelNamesTheGamesLimit([Values("362.50", "362.80", "366.50")] string code, [Values(SignFacing.With, SignFacing.Against)] SignFacing facing)
        {
            var posts = SignPlacement.Place(new List<SignPlate> { Registered(code, facing) }, new OneTube(), x => SignCatalog.For(x, 50), Tile, out _, out _); var told = new List<string>();
            int changed = Rally.Gameplay.TubeSpeedPlates.Agree(posts, Eighty, _ => RoadConstants.TunnelHalf(3.5f), told);
            Assert.AreEqual(code == "362.80" ? 0 : 1, changed); Assert.AreEqual(changed, told.Count);
            Assert.AreEqual(code.Substring(0, 3) + ".80", posts[0].Plates[0].Design.Key);
            Assert.AreEqual(0, Rally.Gameplay.TubeSpeedPlates.Agree(posts, Eighty, _ => RoadConstants.TunnelHalf(3.5f)), "once is enough");
        }

        [Test]
        public void AWrongSpeedPlateGoesWhereTheRightOneHangs_AnUnknownLimitLeavesIt()
        {
            var a = Registered("362.50", SignFacing.With, 4, SignSize.Medium, null, 1); var b = Registered("362.80", SignFacing.With, 4, SignSize.Medium, null, 2); b.Position = new Utm33(257050, TubeN + 4);
            var posts = SignPlacement.Place(new List<SignPlate> { a, b }, new OneTube(), x => SignCatalog.For(x), Tile, out _, out _);
            Rally.Gameplay.TubeSpeedPlates.Agree(posts, Eighty, _ => RoadConstants.TunnelHalf(3.5f));
            Assert.AreEqual(1, posts.Count); Assert.AreEqual(2, posts[0].Plates[0].Plate.Id);
            posts = SignPlacement.Place(new List<SignPlate> { a }, new OneTube(), x => SignCatalog.For(x), Tile, out _, out _);
            Assert.AreEqual(0, Rally.Gameplay.TubeSpeedPlates.Agree(posts, new List<SpeedLimitSegment>(), _ => 5)); Assert.AreEqual("362.50", posts[0].Plates[0].Design.Key);
        }

        /// <summary>A straight tube of <paramref name="length"/> m in 5 m pieces, its mouths at both ends.</summary>
        static List<TubeStretch> Straight(double length, int oneway = 0, bool noStation = true)
        {
            var l = new List<TubeStretch>();
            for (double s = 0; s < length; s += 5) { float D(double x) => (float)math.min(x, length - x); l.Add(new TubeStretch { A = new double2(256500 + s, TubeN), B = new double2(256505 + s, TubeN), Ya = TubeY, Yb = TubeY, Da = D(s), Db = D(s + 5), Oneway = oneway, NoStation = noStation }); }
            return l;
        }

        /// <summary>By rule: a station every 125 m from either mouth, on alternate walls, only where none is registered; never an exit, a hydrant or a ban on overtaking.</summary>
        [Test]
        public void StationsStandEvery125MetresWhereNoneIsRegistered()
        {
            var made = TubeEquipment.Plates(Straight(2000), new List<SignPlate>(), (_, __) => 80);
            Assert.IsTrue(made.TrueForAll(p => p.Code == "600")); Assert.IsEmpty(TubeEquipment.Plates(Straight(2000, 0, false), new List<SignPlate>(), (_, __) => 80));
            made.Sort((a, b) => a.Position.E.CompareTo(b.Position.E)); Assert.AreEqual(15, made.Count);
            Assert.AreEqual(256625, made[0].Position.E, 1); int left = 0;
            for (int i = 0; i + 1 < made.Count; i++) { double d = made[i + 1].Position.E - made[i].Position.E; Assert.Greater(d, TubeEquipment.StationClear); Assert.Less(d, 150, "N500: at most 150 m"); }
            foreach (var p in made) if (p.Position.N > TubeN) left++; Assert.Greater(left, 5); Assert.Less(left, 10);
            var posts = SignPlacement.Place(made, new OneTube(), x => SignCatalog.For(x), new Bounds25833(256000, 6780000, 260000, 6783000), out int skipped, out _); Assert.AreEqual(made.Count, posts.Count); Assert.AreEqual(0, skipped);
            foreach (var p in posts) { Assert.IsTrue(p.OnWall && p.Cabinet && !p.Door); Assert.IsTrue(p.Plates[0].TwoSided, "605 and 606 are read from both sides"); }
        }

        /// <summary>70 and less every 500 m on the driver's right, each way he may drive, 90 and more every 5 km, 80 not; none near a registered one, and always the game's limit.</summary>
        [Test]
        public void TheLimitIsRepeatedByTheRule()
        {
            var made = TubeEquipment.Plates(Straight(2400, 0, false), new List<SignPlate>(), (_, __) => 60);
            Assert.AreEqual(8, made.Count); Assert.IsTrue(made.TrueForAll(p => p.Code == "362.60")); Assert.AreEqual(4, made.FindAll(p => p.Position.N < TubeN).Count, "driving east the right is south");
            Assert.AreEqual(4, TubeEquipment.Plates(Straight(2400, 1, false), new List<SignPlate>(), (_, __) => 60).Count, "one-way: one way");
            Assert.IsEmpty(TubeEquipment.Plates(Straight(2400, 0, false), new List<SignPlate>(), (_, __) => 80)); Assert.IsEmpty(TubeEquipment.Plates(Straight(2400, 0, false), new List<SignPlate>(), (_, __) => 100));
            Assert.AreEqual(4, TubeEquipment.Plates(Straight(12000, 0, false), new List<SignPlate>(), (_, __) => 100).Count);
            var real = new List<SignPlate> { new SignPlate { Id = 1, Number = "362.60", Code = "362.60", Position = new Utm33(257010, TubeN + 3) } };
            Assert.AreEqual(6, TubeEquipment.Plates(Straight(2400, 0, false), real, (_, __) => 60).Count, "one hangs there already");
            var posts = SignPlacement.Place(made, new OneTube(), x => SignCatalog.For(x), new Bounds25833(256000, 6780000, 260000, 6783000), out _, out _);
            foreach (var p in posts) { double driving = -p.Plates[0].Face.x; Assert.AreEqual(driving > 0 ? -1 : 1, math.sign(p.Position.N - TubeN), "on the reader's right"); }
        }

        /// <summary>The phone and the extinguisher of one station share a cabinet; an exit has a door. Nothing low on the wall stands out more than a hand's breadth.</summary>
        [Test]
        public void OneCabinetAStationOneDoorAnExit()
        {
            var a = Registered("605", SignFacing.Both, 4, SignSize.Medium, null, 1); var b = Registered("606", SignFacing.Both, 4, SignSize.Medium, null, 2); b.Position = new Utm33(257043, TubeN + 4);
            var c = Registered("570.1H", SignFacing.Both, 4, SignSize.Medium, null, 3); c.Position = new Utm33(257080, TubeN + 4); var far = Registered("570.2H", SignFacing.TowardRoad, 4, SignSize.Medium, "50 m", 4); far.Position = new Utm33(257120, TubeN + 4);
            var posts = SignPlacement.Place(new List<SignPlate> { a, b, c, far }, new OneTube(), x => SignCatalog.For(x), Tile, out _, out _);
            Assert.AreEqual(4, posts.Count); Assert.AreEqual(1, posts.FindAll(p => p.Cabinet).Count); Assert.AreEqual(1, posts.FindAll(p => p.Door).Count); Assert.IsTrue(posts.Find(p => p.Id == 3).Door);
            Assert.LessOrEqual(SignMesh.Proud, 0.1f);
        }

        /// <summary>The register's own stations, exits and hydrants (bake/gen_tube_objects.py): the table reads whole, and each kind hangs as what it is.</summary>
        [Test]
        public void TheRegistersObjectsHangOnTheWall()
        {
            // Lærdalstunnelen's tile and all the others: every object in its tile, at a height a road can have.
            var kinds = new Dictionary<string, int>(); int n = 0;
            for (int i = -40; i < 540; i++) for (int j = 3150; j < 3960; j++)
                foreach (var p in TubeObjects.At(i, j))
                {
                    n++; string k = p.Label == TubeObjects.Kiosk ? "made kiosk" : p.Code; kinds[k] = kinds.TryGetValue(k, out int c) ? c + 1 : 1;
                    Assert.IsTrue(p.Position.E >= i * 2048.0 && p.Position.E < (i + 1) * 2048.0 && p.Position.N >= j * 2048.0 && p.Position.N < (j + 1) * 2048.0 && p.Height > -400 && p.Height < 1400);
                }
            Assert.Greater(n, 4000); Assert.AreEqual(5, kinds.Count); Assert.Greater(kinds[TubeObjects.Valve], 1000); Assert.Greater(kinds[TubeObjects.Kiosk], 1500);
            SignPlate At(long id, double e, string code, string label = null) => new SignPlate { Id = id, Number = code, Code = code, Label = label, Text = code == "600" ? "@605@@606@" : null, Facing = SignFacing.Both, Position = new Utm33(e, TubeN + 4) };
            var phone = Registered("605", SignFacing.Both, 4, SignSize.Medium, null, 1);   // at 257040: its station is a kiosk 10 m on; a hydrant half a metre from it
            var posts = SignPlacement.Place(new List<SignPlate> { phone, At(-2, 257050, TubeObjects.Kiosk), At(-3, 257040.5, TubeObjects.Valve), At(-4, 257100, "600", TubeObjects.Kiosk), At(-5, 257160, "600"), At(-6, 257200, "570.1V") },
                new OneTube(), x => SignCatalog.For(x), Tile, out int skipped, out _);
            Assert.AreEqual(0, skipped); Assert.AreEqual(5, posts.Count); SignPost Of(long id) => posts.Find(p => p.Id == id);
            Assert.IsTrue(Of(1).Kiosk && Of(1).Cabinet && Of(-4).Kiosk && Of(-5).Cabinet && !Of(-5).Kiosk && Of(-6).Door);
            var valve = Of(-3); Assert.IsTrue(valve.Valve && valve.Plates.Count == 0); Assert.Greater(math.abs(valve.Position.E - Of(1).Position.E), 1.7, "beside the kiosk"); Assert.Less(math.abs(valve.Position.E - 257040), 3);
        }

        /// <summary>A hydrant is drawn, beside a sign whose page it borrows and where there is no sign at all (28 December 2026: placed, counted and not drawn).</summary>
        [Test]
        public void AHydrantIsDrawnWithoutAnyPlate([Values(false, true)] bool alone)
        {
            var hydrant = new SignPlate { Id = -3, Number = TubeObjects.Valve, Code = TubeObjects.Valve, Facing = SignFacing.Both, Position = new Utm33(257100, TubeN + 4) };
            var list = new List<SignPlate> { hydrant }; if (!alone) list.Add(Registered("362.80", SignFacing.Both)); var strip = SignAtlas.KeyOf(SignCatalog.Digits);
            var posts = SignPlacement.Place(list, new OneTube(), x => SignCatalog.For(x), Tile, out _, out _);
            // As the layer gives them: the strip only where a hydrant asked for it.
            UnityEngine.Mesh Of(List<SignPost> p) => SignMesh.Build(p, new Utm33(257000, TubeN), (_, y) => y, d => alone == (SignAtlas.KeyOf(d) == strip) ? new SignAtlas.Face { Page = 0, UvPerMm = new UnityEngine.Vector2(1e-4f, -1e-4f) } : null, new List<int>());
            var mesh = Of(posts); Assert.IsNotNull(mesh); int near = 0; foreach (var v in mesh.vertices) if (math.abs(v.x - 100) < 0.6f && v.y - TubeY > 0.4f && v.y - TubeY < 1.4f) near++;
            Assert.AreEqual(72, near, "its three boxes"); UnityEngine.Object.DestroyImmediate(mesh);
        }

        /// <summary>The light a face gets goes by its vertex alpha (Rally/Sign). On a tunnel's wall every painted face has <see cref="SignMesh.InTube"/>; a post in the open has 1 and 0 (metal) as always, so no sign outside
        /// changes by day or night.</summary>
        [Test]
        public void OnlyFacesInATubeAreLitEvenly([Values("605", "570.1H", "570.2V", "362.80", "914H", "334")] string code, [Values(false, true)] bool outside)
        {
            var p = Registered(code, SignFacing.Both); if (outside) p.Position = new Utm33(257040, TubeN + 5);
            var post = SignPlacement.Place(new List<SignPlate> { p }, new OneTube { From = outside ? 257050 : 0 }, x => SignCatalog.For(x), Tile, out _, out _);
            Assert.AreEqual(outside, !post[0].OnWall);
            var mesh = SignMesh.Build(post, new Utm33(257000, TubeN), (_, y) => y, _ => new SignAtlas.Face { UvPerMm = new UnityEngine.Vector2(1e-4f, -1e-4f) }, new List<int>());
            int lit = 0; foreach (var c in mesh.colors) { if (UnityEngine.Mathf.Abs(c.a - SignMesh.InTube) < 0.01f) lit++; else Assert.IsTrue(c.a == 0f || outside && c.a == 1f || !outside && UnityEngine.Mathf.Abs(c.a - SignMesh.FittingInTube) < 0.01f, $"alpha {c.a}"); }
            Assert.AreEqual(outside, lit == 0); UnityEngine.Object.DestroyImmediate(mesh);
            foreach (float taken in new[] { 0f, 0.75f, 0.85f, 1f }) Assert.IsFalse(taken > 0.3f && taken < 0.7f, "the shader's range is its own");
        }

        /// <summary>One phone at a station, however often the register has it; the other wall, another reader and the next station have their own.</summary>
        [Test]
        public void ASignHangsOnceAtAPlace()
        {
            SignPlate At(long id, double e, SignFacing f, double side = 4) { var p = Registered("605", f, side, SignSize.Medium, null, id); p.Position = new Utm33(e, TubeN + side); return p; }
            int Count(params SignPlate[] p) { int n = 0; foreach (var post in SignPlacement.Place(new List<SignPlate>(p), new OneTube(), x => SignCatalog.For(x), Tile, out _, out _)) n += post.Plates.Count; return n; }
            Assert.AreEqual(1, Count(At(1, 257040, SignFacing.Both), At(2, 257041.5, SignFacing.Both), At(3, 257044, SignFacing.With)), "two-sided: both readers have it");
            Assert.AreEqual(2, Count(At(1, 257040, SignFacing.With), At(2, 257042, SignFacing.Against)), "one for each way"); Assert.AreEqual(2, Count(At(1, 257040, SignFacing.Both), At(2, 257040, SignFacing.Both, -4)), "one on each wall");
            Assert.AreEqual(2, Count(At(1, 257040, SignFacing.Both), At(2, 257050, SignFacing.Both)));
        }
    }
}
