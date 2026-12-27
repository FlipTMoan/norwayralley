using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The OSM sights (tasks/plan_20261214_osm_features.md): tag reading, the placement rules and one tile's build on a fake world.</summary>
    public class SightTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 50, 3300);
        static Utm33 At(double e, double n) => Key.Origin + new double2(e, n);
        static Sight Point(SightKind k, Utm33 p, long id = 1, float height = float.NaN) => new Sight { Id = id, Kind = k, Height = height, Points = { p } };

        /// <summary>One straight two-lane road (half 3 m) along N = origin + <see cref="RoadN"/>, ground sloping down east at <see cref="Slope"/>.</summary>
        sealed class World : ISightWorld, IRoadQuery
        {
            public const double RoadN = 1000;
            public const float Half = 3f;
            public float Slope;
            public readonly List<FootprintBox> Boxes = new List<FootprintBox>();
            public Features FeaturesAt(Utm33 p) => null;
            public float Ground(Utm33 p) => 100f - Slope * (float)(p.E - Key.Origin.E);
            public IRoadQuery Roads => this;
            public void Houses(Bounds25833 b, List<FootprintBox> output) => output.AddRange(Boxes);
            /// <summary>NVDB 512 posts (E, N) the sign layer has placed.</summary>
            public readonly List<double2> Nvdb512 = new List<double2>();
            public void BusStopSigns(Bounds25833 b, List<double2> output) { foreach (var q in Nvdb512) if (b.Contains(new Utm33(q.x, q.y))) output.Add(q); }
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double n0 = Key.Origin.N + RoadN, d = math.abs(p.N - n0);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, n0), Tangent = new double2(1, 0), Half = Half };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static float Edge => World.Half + RoadConstants.ShoulderOf(World.Half);

        [Test]
        public void HeightsAreReadInMetresAndUnitsOrJunkAreLeftOut()
        {
            Assert.AreEqual(120f, SightParse.Metres("120"));
            Assert.AreEqual(35.5f, SightParse.Metres("35,5"));
            Assert.AreEqual(80f, SightParse.Metres("80 m"));
            Assert.IsNaN(SightParse.Metres("300'"));
            Assert.IsNaN(SightParse.Metres("tall"));
            Assert.IsNaN(SightParse.Metres(null));
        }

        [Test]
        public void TurbineTipHeightBecomesHubHeight_DefaultsWithoutTags()
        {
            var t = Point(SightKind.Turbine, At(0, 0), height: 150f); t.Rotor = 112f;
            Assert.AreEqual(94f, SightRules.HeightOf(t), 0.01f, "tip 150 m with a 112 m rotor: hub 94 m");
            Assert.AreEqual(SightRules.TurbineHub, SightRules.HeightOf(Point(SightKind.Turbine, At(0, 0))));
            Assert.AreEqual(SightRules.MastDefault, SightRules.HeightOf(Point(SightKind.Mast, At(0, 0))));
            Assert.AreEqual(SightRules.MaxTall, SightRules.HeightOf(Point(SightKind.Mast, At(0, 0), height: 900f)), "clamped");
        }

        /// <summary>The map's height is the blade tip's (the aviation obstacle register): 150 m drawn is 150 m, not 232 (2026-12-27).</summary>
        [Test]
        public void ATurbineOfTheMapReachesItsHeightWithTheBladeTip()
        {
            foreach (float tip in new[] { 100f, 146f, 150f, 200f, 217f })
            {
                var t = Point(SightKind.Turbine, At(0, 0), height: tip); float hub = SightRules.HeightOf(t);
                Assert.AreEqual(tip, hub + SightRules.RotorOf(t, hub) / 2, 0.1f); Assert.That(hub / tip, Is.InRange(0.55f, 0.66f));
            }
        }

        /// <summary>All of Norway's wind parks are in the skyline's table, where they are.</summary>
        [Test]
        public void TheWindParksAreWhereTheyAre()
        {
            var all = WindParks.Read(System.IO.File.ReadAllBytes(System.IO.Path.Combine(Folder(), "../../../Runtime/World/Resources/Sights/WindTurbines.bytes")));
            Assert.Greater(all.Length, 1400);
            int Near(double lat, double lon, double km) { var u = Proj.ToUtm(new LatLon(lat, lon)); int n = 0; foreach (var t in all) if (math.distance(t.At, new double2(u.E, u.N)) < km * 1000) n++; return n; }
            Assert.Greater(Near(63.881, 10.146, 7), 70, "Storheia"); Assert.Greater(Near(63.406, 7.919, 5), 60, "Smøla"); Assert.Greater(Near(69.588, 18.154, 7), 60, "Kvitfjell and Raudfjell"); Assert.AreEqual(0, Near(59.913, 10.752, 25), "Oslo");
            foreach (var t in all) { Assert.That(t.Hub + t.Rotor / 2, Is.InRange(10f, 230f)); Assert.That(t.At.x, Is.InRange(-200000, 1120000)); }
        }
        static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => System.IO.Path.GetDirectoryName(here);

        /// <summary>A turbine on the skyline: light, facing the eye from both sides of its rotor, the tip at its height, and no blade under half a pixel.</summary>
        [TestCase(8000f, 0f)]
        [TestCase(-9000f, 3000f)]
        [TestCase(100f, -25000f)]
        public void AFarTurbineIsLightAndFacesTheEye(float x, float z)
        {
            var m = new SightMesh(); float d = math.length(new float2(x, z)); m.FarTurbine(new float3(x, 300, z), 90, 120, SightLayer.WindYaw, 0, d);
            Assert.AreEqual(36, m.Vertices); Assert.AreEqual(1, m.Lights.Count);
            var c = new List<float3>(m.Corners()); float top = 0; foreach (var p in c) top = math.max(top, p.y);
            Assert.AreEqual(300 + 90 + 60, top, 0.5f, "the upright blade's tip");
            for (int i = 18; i < 36; i += 3) Assert.Greater(math.dot(math.cross(c[i + 1] - c[i], c[i + 2] - c[i]), -c[i]), 0, "a blade seen from behind");
        }

        [Test]
        public void AviationLightsOnTurbinesAndFromSixtyMetres()
        {
            Assert.IsTrue(SightRules.AviationLight(SightKind.Turbine, 30f));
            Assert.IsTrue(SightRules.AviationLight(SightKind.Mast, 60f));
            Assert.IsFalse(SightRules.AviationLight(SightKind.Mast, 59f));
            Assert.IsFalse(SightRules.AviationLight(SightKind.Lighthouse, 80f), "a lighthouse has its own lamp");
            Assert.IsFalse(SightRules.AviationLight(SightKind.BusStop, 100f));
        }

        [Test]
        public void NearDuplicatesOfOneFamilyKeepTheTaller()
        {
            var list = new List<Sight>
            {
                Point(SightKind.Mast, At(100, 100), 1, 50f), Point(SightKind.Tower, At(110, 100), 2, 80f),   // one structure, two nodes
                Point(SightKind.Turbine, At(115, 100), 3),                                                    // another family: kept
                Point(SightKind.Mast, At(300, 100), 4, 50f),                                                  // far: kept
                Point(SightKind.BusStop, At(100, 100), 5),                                                    // not tall: not in the list
            };
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3 }, SightRules.Deduplicate(list));
            var same = new List<Sight> { Point(SightKind.Mast, At(0, 0), 7, 40f), Point(SightKind.Mast, At(5, 0), 6, 40f) };
            CollectionAssert.AreEqual(new[] { 1 }, SightRules.Deduplicate(same), "equal heights: the lower id");
        }

        [Test]
        public void EachTileOwnsAPointOnce()
        {
            var b = Key.Bounds;
            Assert.IsTrue(SightRules.Owns(b, Point(SightKind.Mast, At(0, 0))));
            Assert.IsFalse(SightRules.Owns(b, Point(SightKind.Mast, At(TileScheduler.CoarseSize, 5))), "the east edge belongs to the next tile");
        }

        [Test]
        public void BesideTheRoad_OnTheMappedSideOrTheDirectionsRight_BeyondTheShoulder()
        {
            var w = new World();
            // mapped 6 m north of the road (beside it): north side, facing south (the road)
            w.Nearest(At(500, World.RoadN + 6), 25, out var hit);
            var s = SightRules.Beside(At(500, World.RoadN + 6), hit, 1f, 0, 1);
            Assert.AreEqual(Key.Origin.N + World.RoadN + Edge + 1f, s.Pos.N, 1e-3);
            Assert.AreEqual(math.PI, math.abs(s.Yaw), 1e-3, "faces the road");
            // on the road's line, direction=forward (the way runs east): the right of travel is south
            w.Nearest(At(500, World.RoadN), 25, out hit);
            s = SightRules.Beside(At(500, World.RoadN), hit, 1f, 1, 1);
            Assert.Less(s.Pos.N, Key.Origin.N + World.RoadN - Edge);
            s = SightRules.Beside(At(500, World.RoadN), hit, 1f, -1, 1);
            Assert.Greater(s.Pos.N, Key.Origin.N + World.RoadN + Edge);
        }

        [Test]
        public void BuildPutsNothingOnTheRoad_AndFollowsTheShelterRules()
        {
            var w = new World();
            var sights = new List<Sight>();
            for (int k = 0; k < 40; k++)
            {
                var stop = Point(SightKind.BusStop, At(50 + k * 45, World.RoadN + (k % 3 - 1) * 4), 1000 + k);   // on the line and both sides
                stop.Shelter = k % 2 == 0;
                stop.ShelterMapped = k % 4 == 0;
                stop.Direction = k % 5 == 0 ? 1 : 0;
                sights.Add(stop);
            }
            sights.Add(Point(SightKind.Mast, At(400, World.RoadN + 1), 1, 120f));   // mapped on the road: left out
            sights.Add(Point(SightKind.Mast, At(400, 400), 2, 120f));
            sights.Add(Point(SightKind.Viewpoint, At(800, World.RoadN + 60), 3));
            sights.Add(Point(SightKind.Tower, At(1200, 1200), 592419641));   // Munks tårn: a landmark, drawn as itself
            var m = new SightMesh(); var wm = new WaterfallMesh(); var st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, m, wm, st);
            Assert.AreEqual(0, st.CountOnRoads(w), "no solids on roads or shoulders");
            Assert.AreEqual(40, st.Drawn[(int)SightKind.BusStop], "a sign at every stop");
            Assert.AreEqual(10, st.Shelters, "shelter=yes without a mapped shelter: 20 of 40, half of them mapped");
            Assert.AreEqual(1, st.Drawn[(int)SightKind.Mast]);
            Assert.AreEqual(1, st.RoadSkips, "the mast on the road");
            Assert.AreEqual(0, st.Drawn[(int)SightKind.Tower], "no mast through a landmark's roof");
            Assert.AreEqual(1, st.Lights, "a 120 m mast is lit");
            Assert.AreEqual(1, st.Drawn[(int)SightKind.Viewpoint], "a brown sign at the road");
            foreach (var (p, _) in st.Placed) Assert.IsTrue(Key.Bounds.Contains(p));
        }

        [Test]
        public void AStructureInAMappedBuildingIsLeftToTheHouses_ItsLightKept()
        {
            var w = new World();
            w.Boxes.Add(new FootprintBox { Centre = new double2(Key.Origin.E + 300, Key.Origin.N + 300), HalfLength = 4, HalfWidth = 4, Height = 70f });
            var st = new SightStats();
            var m = new SightMesh();
            SightLayer.Build(Key, new List<Sight> { Point(SightKind.Tower, At(300, 300), 9, 70f) }, w, true, w.Boxes, m, new WaterfallMesh(), st);
            Assert.AreEqual(1, st.HouseSkips);
            Assert.AreEqual(0, st.Drawn[(int)SightKind.Tower]);
            Assert.AreEqual(1, st.Lights);
            Assert.AreEqual(1, m.Lights.Count, "the kept light glows too");
        }

        [Test]
        public void ATowerOnALowBaseBuildingIsDrawn_Tryvann()
        {
            // Tryvannstårnet (120 m) stands on an office building mapped without a height: the house is low, the tower is the sights'.
            var w = new World();
            w.Boxes.Add(new FootprintBox { Centre = new double2(Key.Origin.E + 300, Key.Origin.N + 300), HalfLength = 15, HalfWidth = 10, Height = 9f });
            var st = new SightStats();
            var m = new SightMesh();
            SightLayer.Build(Key, new List<Sight> { Point(SightKind.Tower, At(300, 300), 9, 120f) }, w, true, w.Boxes, m, new WaterfallMesh(), st);
            Assert.AreEqual(0, st.HouseSkips);
            Assert.AreEqual(1, st.Drawn[(int)SightKind.Tower]);
            Assert.AreEqual(1, m.Lights.Count, "its aviation light has a glow sprite");
            var glow = m.FinishGlow("glow");
            Assert.AreEqual(4, glow.vertexCount, "four vertices a light");
            UnityEngine.Object.DestroyImmediate(glow);
        }

        [Test]
        public void SignsAndSheltersGetCollidersClearOfTheRoad()
        {
            var w = new World();
            var sights = new List<Sight>();
            for (int k = 0; k < 40; k++)
            {
                var stop = Point(SightKind.BusStop, At(50 + k * 45, World.RoadN + (k % 3 - 1) * 4), 1000 + k);
                stop.Shelter = true;
                stop.Direction = k % 5 == 0 ? 1 : 0;
                sights.Add(stop);
            }
            sights.Add(Point(SightKind.Viewpoint, At(800, World.RoadN + 60), 3));
            var st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            int boxes = 0, capsules = 0;
            foreach (var s in st.Solids)
            {
                // Every corner of the shape's footprint beyond the shoulder.
                float hx = s.Shape == PropShape.Box ? s.Size.x / 2 : s.Size.x, hz = s.Shape == PropShape.Box ? s.Size.z / 2 : s.Size.x;
                float3 u = new float3(math.cos(s.Yaw), 0, -math.sin(s.Yaw)), f = new float3(math.sin(s.Yaw), 0, math.cos(s.Yaw));
                for (int a = -1; a <= 1; a += 2)
                    for (int b = -1; b <= 1; b += 2)
                    {
                        var c = s.Pos + u * (a * hx) + f * (b * hz);
                        double n = Key.Origin.N + c.z;
                        Assert.Greater(math.abs(n - (Key.Origin.N + World.RoadN)), Edge, "a collider on the road or shoulder");
                    }
                if (s.Shape == PropShape.Box) boxes++; else capsules++;
            }
            Assert.AreEqual(st.Shelters, boxes, "a box a shelter");
            Assert.AreEqual(st.Signs, capsules, "a capsule a sign post");
            Assert.Greater(boxes, 0);
            Assert.Greater(capsules, 40, "the stops' signs and the brown sign");
        }

        /// <summary>
        /// A real place onto the fake road: <paramref name="q"/> (EPSG:25833) measured along and across the real road segment a→b (in its way's
        /// direction), put at that offset from E = 200 on the fake road (tangent +E, left +N).
        /// </summary>
        static double2 OnFakeRoad(double2 a, double2 b, double2 q)
        {
            var u = math.normalize(b - a); var left = new double2(-u.y, u.x);
            var p = At(200 + math.dot(q - a, u), World.RoadN + math.dot(q - a, left));
            return new double2(p.E, p.N);
        }

        static Sight Stop(long id, double2 p, bool shelter) => new Sight { Id = id, Kind = SightKind.BusStop, Shelter = shelter, Points = { new Utm33(p.x, p.y) } };

        [Test]
        public void BesserudT_StopNodesWithNvdb512SignsOnBothSides_NoSightSign()
        {
            // Besserud T, Ankerveien, Oslo (2026-12-18, tasks/test_spots.md): OSM stops 6373814116 / 6373814112 on the road's line, NVDB 512
            // "Holdeplass for buss" posts 5.6 m left and 4.8 m right of it. Before: two blue sight signs 5 m apart on one side, beside NVDB's.
            double2 a = new double2(258544.3, 6654613.5), b = new double2(258580.4, 6654638.4);   // Ankerveien (OSM 82607174)
            var w = new World();
            w.Nvdb512.Add(OnFakeRoad(a, b, new double2(258554.0, 6654627.0)));
            w.Nvdb512.Add(OnFakeRoad(a, b, new double2(258560.0, 6654618.5)));
            var sights = new List<Sight> { Stop(6373814116, OnFakeRoad(a, b, new double2(258557.0, 6654625.7)), false), Stop(6373814112, OnFakeRoad(a, b, new double2(258557.5, 6654620.3)), false) };
            var st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            Assert.AreEqual(0, st.Signs, "NVDB's 512 signs are the stop's signs");
            Assert.Greater(st.ByNvdbSign, 0);
            Assert.AreEqual(0, st.CountOnRoads(w));
            // Without NVDB's posts: at most one sign a side of the road.
            w.Nvdb512.Clear();
            st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            Assert.GreaterOrEqual(st.Signs, 1);
            AssertOneSignASide(st);
        }

        [Test]
        public void Hinnaa_OneStopEachSide_ASignEach_TheShelterOnTheShelterNodesSide()
        {
            // Hinnåa, Vestsideveien, Smøla: 6372454656 (shelter=yes) 2.6 m left of the line, 6372454653 5.0 m right of it. Before: the
            // first, on the line, took the right by its id's hash, so two signs stood 8 m apart on the right and none on the left.
            double2 a = new double2(147348.3, 7044859.8), b = new double2(147344.2, 7044870.1);   // Vestsideveien (OSM 203418399)
            var w = new World();
            var sights = new List<Sight> { Stop(6372454656, OnFakeRoad(a, b, new double2(147342.2, 7044868.1)), true), Stop(6372454653, OnFakeRoad(a, b, new double2(147349.5, 7044870.4)), false) };
            var st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            Assert.AreEqual(2, st.Signs);
            double n0 = Key.Origin.N + World.RoadN;
            Assert.Less((st.SignSpots[0].p.N - n0) * (st.SignSpots[1].p.N - n0), 0, "one sign each side of the road");
            Assert.AreEqual(1, st.Shelters);
            foreach (var s in st.Solids) if (s.Shape == PropShape.Box) Assert.Greater(Key.Origin.N + s.Pos.z, n0, "the shelter on the shelter=yes node's (left) side");
            Assert.AreEqual(0, st.CountOnRoads(w));
        }

        [Test]
        public void TwoNodesOfOneStopOnOneSide_OneSign_TheShelterFollowsTheShelterNode_TheOtherSideKept()
        {
            var w = new World();
            var sights = new List<Sight>
            {
                Stop(10, new double2(Key.Origin.E + 300, Key.Origin.N + World.RoadN + 6), false),     // pole
                Stop(11, new double2(Key.Origin.E + 308, Key.Origin.N + World.RoadN + 6.5), true),    // platform, shelter=yes
                Stop(12, new double2(Key.Origin.E + 304, Key.Origin.N + World.RoadN - 6), false),     // the other direction's stop
            };
            var st = new SightStats();
            SightLayer.Build(Key, sights, w, true, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            Assert.AreEqual(2, st.Signs, "one sign a side");
            Assert.AreEqual(1, st.StopsMerged);
            Assert.AreEqual(1, st.Shelters);
            foreach (var (p, _) in st.SignSpots) if (p.N > Key.Origin.N + World.RoadN) Assert.AreEqual(308, p.E - Key.Origin.E, 0.01, "the sign at the shelter node");
            AssertOneSignASide(st);
        }

        /// <summary>No two bus-stop signs within <see cref="SightRules.StopMergeM"/> m on one side of the fake road.</summary>
        static void AssertOneSignASide(SightStats st)
        {
            double n0 = Key.Origin.N + World.RoadN;
            for (int i = 0; i < st.SignSpots.Count; i++)
                for (int j = i + 1; j < st.SignSpots.Count; j++)
                {
                    var (p, q) = (st.SignSpots[i].p, st.SignSpots[j].p);
                    if ((p.N - n0) * (q.N - n0) > 0) Assert.GreaterOrEqual(math.distance(new double2(p.E, p.N), new double2(q.E, q.N)), SightRules.StopMergeM, "two bus-stop signs on one side");
                }
        }

        [Test]
        public void AWaterfallOnASlopeIsDrawn_OnFlatGroundItIsNot()
        {
            var fall = Point(SightKind.Waterfall, At(300, 300), 5); fall.Dir = 90f;   // flowing east, downhill
            var w = new World { Slope = 0.5f };
            var st = new SightStats(); var wm = new WaterfallMesh();
            SightLayer.Build(Key, new List<Sight> { fall }, w, true, w.Boxes, new SightMesh(), wm, st);
            Assert.AreEqual(1, st.Drawn[(int)SightKind.Waterfall]);
            Assert.Greater(wm.Vertices, 8);
            w.Slope = 0f;
            st = new SightStats(); wm = new WaterfallMesh();
            SightLayer.Build(Key, new List<Sight> { fall }, w, true, w.Boxes, new SightMesh(), wm, st);
            Assert.AreEqual(0, st.Drawn[(int)SightKind.Waterfall]);
        }

        [Test]
        public void AWaterfallFollowsItsStream_EveryPointOnItsOwnGround()
        {
            // A cliff band falling 30 m to the east between 300 and 330 m, leaning to the north; the stream comes in from the west and turns along it.
            float G(Utm33 u) { double x = u.E - Key.Origin.E, y = u.N - Key.Origin.N; return (float)(-math.clamp(x - 300, 0, 30) - y * 0.3); }
            var fall = Point(SightKind.Waterfall, At(312, 303), 5);
            var way = new Waterway { Kind = "stream", Points = new List<Utm33> { At(200, 300), At(300, 300), At(315, 306), At(330, 300), At(420, 300) } };
            var line = SightRules.FallLine(fall, new List<Waterway> { way }, G, out float width);
            Assert.IsNotNull(line);
            Assert.AreEqual(Water.RiverWidth(way), width, 1e-4f);
            Assert.Greater(G(line[0]) - G(line[line.Count - 1]), 20f, "the whole drop");
            foreach (var p in line)
            {
                double best = 1e9;
                for (int i = 1; i < way.Points.Count; i++)
                {
                    double2 a = new double2(way.Points[i - 1].E, way.Points[i - 1].N), b = new double2(way.Points[i].E, way.Points[i].N), q = new double2(p.E, p.N);
                    best = math.min(best, math.distance(q, a + (b - a) * math.saturate(math.dot(q - a, b - a) / math.lengthsq(b - a))));
                }
                Assert.Less(best, 0.01, "on the stream");
            }
            way.Points.Reverse();
            var again = SightRules.FallLine(fall, new List<Waterway> { way }, G, out _);
            Assert.Less(G(again[again.Count - 1]), G(again[0]) - 20f, "mapped the other way round: still downhill");
            Assert.IsNull(SightRules.FallLine(fall, new List<Waterway> { way }, u => (float)(-(u.E - Key.Origin.E) * 0.1), out _), "no real drop, no fall");
            var m = new WaterfallMesh();
            var pts = new List<float3>(); foreach (var u in line) pts.Add(new float3((float)(u.E - Key.Origin.E), G(u), (float)(u.N - Key.Origin.N)));
            m.Strip(pts, 2, 5, 0.3f, q => G(At(q.x, q.y)));
            Assert.AreEqual(line.Count * WaterfallMesh.Columns, m.Vertices);
            foreach (var v in m.Positions) Assert.AreEqual(G(At(v.x, v.z)), v.y, 0.01f, "each point across on its own ground");
        }

        [Test]
        public void TallOnlyTilesSkipTheNearThings()
        {
            var w = new World();
            var st = new SightStats();
            var list = new List<Sight> { Point(SightKind.BusStop, At(100, World.RoadN + 6), 1), Point(SightKind.Turbine, At(500, 500), 2) };
            SightLayer.Build(Key, list, w, false, w.Boxes, new SightMesh(), new WaterfallMesh(), st);
            Assert.AreEqual(0, st.Signs);
            Assert.AreEqual(1, st.Drawn[(int)SightKind.Turbine]);
        }

        [Test]
        public void CliffsBecomeRock_LookoutsAreClearedOfTrees()
        {
            const int res = 64; const float cell = 16f;
            var origin = new Utm33(100000, 6600000);
            var cls = new NativeArray<byte>(res * res, Allocator.Temp);
            var pri = new NativeArray<byte>(res * res, Allocator.Temp);
            var leaf = new NativeArray<byte>(res * res, Allocator.Temp);
            for (int k = 0; k < res * res; k++) { cls[k] = LandcoverSplat.Forest; pri[k] = 1; }
            cls[10 * res + 40] = LandcoverSplat.Water; pri[10 * res + 40] = 9;
            var cliff = new Sight { Kind = SightKind.Cliff, Points = { origin + new double2(8, 168), origin + new double2(1000, 168) } };   // row 10
            var view = new Sight { Kind = SightKind.Viewpoint, Points = { origin + new double2(520, 520) } };
            LandcoverSplat.RasterizeSights(new List<Sight> { cliff, view }, origin, cell, res, cls, pri, leaf);
            Assert.AreEqual(LandcoverSplat.Rock, cls[10 * res + 20], "on the cliff");
            Assert.AreEqual(LandcoverSplat.Water, cls[10 * res + 40], "water stays water");
            Assert.AreEqual(LandcoverSplat.Forest, cls[20 * res + 20], "away from the cliff");
            Assert.AreEqual(LandcoverSplat.Built, cls[32 * res + 32], "the lookout's core");
            Assert.AreEqual(LandcoverSplat.ClearMark, leaf[32 * res + 34], "the clear ring");
            Assert.AreEqual(LandcoverSplat.Forest, cls[32 * res + 34], "ring outside the core keeps its class until the trees are cleared");
            byte c = LandcoverSplat.Forest; int sp = LandcoverSplat.SpeciesSpruce; float crown = 0.7f;
            LandcoverSplat.ClearLookout(ref c, ref sp, ref crown);
            Assert.AreEqual(0f, crown); Assert.AreEqual(LandcoverSplat.Pasture, c);
            cls.Dispose(); pri.Dispose(); leaf.Dispose();
        }
    }
}
