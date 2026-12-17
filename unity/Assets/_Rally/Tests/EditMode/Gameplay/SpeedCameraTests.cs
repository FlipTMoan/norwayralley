using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit
{
    /// <summary>
    /// Speed cameras: the 2026 fine table (FOR-1990-06-29-492 § 1 nr. 1) at its band edges with the measuring deduction, the
    /// NVDB 162 / 823 fixtures (real objects, 2026-11-23), the travel direction, the placement against a road, gate
    /// crossings in the covered direction only, a section's average speed, and the webcam list.
    /// </summary>
    public class SpeedCameraTests
    {
        static string Fixture(string name) => File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures", name));

        // ---- deduction and fine table ----

        [TestCase(50, 47)]
        [TestCase(63.99, 60)]
        [TestCase(100, 97)]
        [TestCase(100.5, 97)]     // 100.5 × 0.97 = 97.485
        [TestCase(103, 99)]       // 99.91
        [TestCase(150, 145)]      // 145.5
        public void DeductionIsThreeKmhUpToAHundredThenThreePercent(double measured, int registered)
            => Assert.AreEqual(registered, SpeedFines.Registered(measured));

        [TestCase(60, 63, 0, 0, false)]          // registered 60: no offence
        [TestCase(60, 63.99, 0, 0, false)]
        [TestCase(60, 64, 1250, 0, false)]       // 1 over
        [TestCase(60, 68, 1250, 0, false)]       // 5 over
        [TestCase(60, 69, 3350, 0, false)]       // 6 over
        [TestCase(60, 73, 3350, 0, false)]       // 10
        [TestCase(60, 74, 5950, 2, false)]       // 11: two prikker
        [TestCase(60, 78, 5950, 2, false)]       // 15
        [TestCase(60, 79, 8650, 3, false)]       // 16: three prikker
        [TestCase(60, 83, 8650, 3, false)]       // 20
        [TestCase(60, 84, 13450, 3, false)]      // 21
        [TestCase(60, 88, 13450, 3, false)]      // 25: the last row for ≤ 60
        [TestCase(60, 89, 0, 0, true)]           // 26: anmeldt
        [TestCase(50, 66, 5950, 2, false)]       // 13 over in a 50 zone
        [TestCase(80, 88, 1250, 0, false)]       // 5 over, limit ≥ 70
        [TestCase(80, 94, 5350, 0, false)]       // 11: 5 350 from 70 up
        [TestCase(80, 98, 5350, 0, false)]       // 15: no prikker yet from 70 up
        [TestCase(80, 99, 7450, 2, false)]       // 16
        [TestCase(80, 104, 7450, 2, false)]      // 104 × 0.97 = 100.88 → 100: 20 over
        [TestCase(80, 105, 10100, 3, false)]     // 101.85 → 101: 21
        [TestCase(80, 118, 16050, 3, false)]     // 114.46 → 114: 34
        [TestCase(80, 120, 0, 0, true)]          // 116.4 → 116: 36, not a motorway → anmeldt
        [TestCase(110, 150, 16050, 3, false)]    // 145: 35
        public void FineTableAtTheBandEdges(int limit, double measured, int nok, int points, bool reported)
        {
            var f = SpeedFines.Assess(limit, measured, false);
            Assert.AreEqual(nok, f.Nok, "NOK");
            Assert.AreEqual(points, f.Points, "prikker");
            Assert.AreEqual(reported, f.Reported, "anmeldt");
        }

        [Test]
        public void MotorwayRowQOnlyOnAMotorwayFromNinety()
        {
            Assert.AreEqual(SpeedFines.MotorwayTop, SpeedFines.Assess(110, 155, true).Nok, "150 registered: 40 over on a motorway");
            Assert.IsTrue(SpeedFines.Assess(110, 156, true).Reported, "151: 41 over");
            Assert.IsTrue(SpeedFines.Assess(110, 155, false).Reported, "not a motorway");
            Assert.AreEqual(16700, SpeedFines.Assess(90, 132, true).Nok, "128: 38 over a 90 motorway");
            Assert.IsTrue(SpeedFines.Assess(80, 120, true).Reported, "80 is below the motorway row's 90");
        }

        [Test]
        public void OutcomeTexts()
        {
            Assert.AreEqual("NOK 8 650 · 3 PRIKKER", SpeedFines.Assess(60, 80, false).Outcome);
            Assert.AreEqual("NOK 1 250", SpeedFines.Assess(60, 64, false).Outcome);
            Assert.AreEqual("ANMELDT – FØRERKORTBESLAG", SpeedFines.Assess(50, 90, false).Outcome);
            Assert.AreEqual("", SpeedFines.Assess(50, 52, false).Outcome);
            Assert.AreEqual("", SpeedFines.Assess(0, 200, false).Outcome, "no known limit: nothing");
            Assert.AreEqual("13 450", SpeedFines.Nok(13450));
        }

        // ---- NVDB ----

        static Dictionary<long, AtkPoint> Points()
        {
            var d = new Dictionary<long, AtkPoint>();
            foreach (var o in Json.ParseObject(Fixture("nvdb_162_atk.json")).Arr("objekter"))
            { var p = NvdbSpeedCameras.ParsePoint((Dictionary<string, object>)o); d[p.Id] = p; }
            return d;
        }

        [Test]
        public void AtkPointsParse()
        {
            var d = Points();
            Assert.AreEqual(5, d.Count);
            var ringebu = d[90958426];
            Assert.AreEqual("Ringebu mot Dombås (P1)", ringebu.Name);
            Assert.AreEqual(ControlDirection.With, ringebu.Control);
            Assert.IsFalse(ringebu.AgainstSequence);
            Assert.AreEqual(1060619, ringebu.SequenceId);
            Assert.AreEqual(0.97283441, ringebu.RelPos, 1e-9);
            Assert.AreEqual(242583.239, ringebu.Position.E, 1e-3, "the box's own geometry");
            Assert.AreEqual(242579.076, ringebu.RoadPoint.E, 1e-3, "its point on the centre line");
            Assert.AreEqual(0, ringebu.SectionId);
            Assert.AreEqual(ControlDirection.Against, d[90958422].Control);
            Assert.IsTrue(d[91526225].AgainstSequence, "Gammelgård is placed MOT its sequence");
            Assert.AreNotEqual(0, d[748142420].SectionId, "Hundorptunnelen A1 is a section control's end box");
            Assert.IsTrue(d[764721279].InTunnel, "Teigkamptunnelen B1: I tunnel");
        }

        [Test]
        public void TravelFollowsMeteringObjectAndControlDirection()
        {
            var p = new AtkPoint { RoadPoint = new Utm33(0, 0), Control = ControlDirection.With };
            var along = new Utm33(0, 10);
            Assert.AreEqual(new double2(0, 1), NvdbSpeedCameras.TravelOf(p, along, false).Value);
            Assert.AreEqual(new double2(0, -1), NvdbSpeedCameras.TravelOf(p, along, true).Value, "the lookup went back");
            p.Control = ControlDirection.Against;
            Assert.AreEqual(new double2(0, -1), NvdbSpeedCameras.TravelOf(p, along, false).Value);
            p.AgainstSequence = true;
            Assert.AreEqual(new double2(0, 1), NvdbSpeedCameras.TravelOf(p, along, false).Value, "MOT the sequence and Mot: with it");
            Assert.IsNull(NvdbSpeedCameras.TravelOf(p, new Utm33(0, 0), false));
        }

        /// <summary>
        /// bake_nvdb.travel_of (2026-12-17) against the game's own lookup: for 20 real boxes the URL the game would ask, and the game's
        /// TravelOf on the vegnett answer the bake got for that URL, give the direction the bake stored (World/Fixtures/speed_camera_travel.json).
        /// </summary>
        [Test]
        public void BakedTravelEqualsTheLiveLookup()
        {
            var cams = Json.ParseObject(Fixture("speed_camera_travel.json")).Arr("cameras");
            Assert.AreEqual(20, cams.Count);
            foreach (Dictionary<string, object> c in cams)
            {
                var obj = c.Obj("object");
                var live = NvdbSpeedCameras.ParsePoint(obj);
                Assert.IsFalse(live.Metered, "no baked value: asked live");
                StringAssert.EndsWith(c.Str("url"), NvdbSpeedCameras.MeterUrl(live, out bool back), $"{live.Id}");
                var travel = NvdbSpeedCameras.TravelOf(live, Wkt.Parse(c.Str("along")).Points[0], back);
                var baked = c.Arr("travel");
                Assert.IsTrue(travel.HasValue, $"{live.Id}");
                Assert.AreEqual((double)baked[0], travel.Value.x, 1e-4, $"{live.Id} E");
                Assert.AreEqual((double)baked[1], travel.Value.y, 1e-4, $"{live.Id} N");
                obj[NvdbSpeedCameras.TravelKey] = baked;   // as BundleSource.NvdbObject passes it on
                var fromBundle = NvdbSpeedCameras.ParsePoint(obj);
                Assert.IsTrue(fromBundle.Metered, "baked: no live lookup");
                Assert.AreEqual(travel.Value.x, fromBundle.Travel.Value.x, 1e-4);
                Assert.AreEqual(travel.Value.y, fromBundle.Travel.Value.y, 1e-4);
            }
        }

        [Test]
        public void ABakedLookupWithoutDirectionIsNotAskedAgain()
        {
            var obj = (Dictionary<string, object>)Json.ParseObject(Fixture("speed_camera_travel.json")).Arr("cameras")[0];
            obj = obj.Obj("object");
            obj[NvdbSpeedCameras.TravelKey] = new List<object>();
            var p = NvdbSpeedCameras.ParsePoint(obj);
            Assert.IsTrue(p.Metered);
            Assert.IsNull(p.Travel, "no direction: the placement uses the box's side, as after a failed live lookup");
        }

        [Test]
        public void MeterUrlStepsAlongOrBack()
        {
            var p = Points()[90958426];
            StringAssert.EndsWith("veg?veglenkesekvens=0.97333441@1060619&srid=5973", NvdbSpeedCameras.MeterUrl(p, out bool back));
            Assert.IsFalse(back);
            p.RelPos = 0.9999;
            StringAssert.Contains("veglenkesekvens=0.99940000@", NvdbSpeedCameras.MeterUrl(p, out back));
            Assert.IsTrue(back);
        }

        [Test]
        public void SectionsParseInTheirControlledDirection()
        {
            var objs = Json.ParseObject(Fixture("nvdb_823_section.json")).Arr("objekter");
            var hvaler = NvdbSpeedCameras.ParseSection((Dictionary<string, object>)objs[0]);
            Assert.AreEqual("Hvalertunnelen mot Skjærhalden (S1)", hvaler.Name);
            Assert.AreEqual(267824.925, hvaler.Line[0].E, 1e-3, "Med: the line's own order");
            Assert.Less(hvaler.Line[hvaler.Line.Count - 1].N, hvaler.Line[0].N, "south, towards Skjærhalden");
            var laerdal = NvdbSpeedCameras.ParseSection((Dictionary<string, object>)objs[1]);
            Assert.AreEqual("Lærdalstunnelen mot Oslo (S1)", laerdal.Name);
            Assert.AreEqual(79933.329, laerdal.Line[0].E, 1e-3, "three parts chained, west to east (towards Oslo)");
            Assert.AreEqual(94451.894, laerdal.Line[laerdal.Line.Count - 1].E, 1e-3);
            Assert.That(laerdal.Length, Is.InRange(19000, 20000), "19.5 km of the 24.5 km tunnel");
            for (int i = 1; i < laerdal.Line.Count; i++) Assert.Less(math.length(laerdal.Line[i].Minus(laerdal.Line[i - 1])), 1000, "no jump in the chain (the tunnel has straight pieces of up to ~480 m)");
        }

        [Test]
        public void SectionMotIsReversedAndPartsChainEitherWay()
        {
            var parts = new List<List<Utm33>> { new List<Utm33> { new Utm33(0, 0), new Utm33(100, 0) }, new List<Utm33> { new Utm33(300, 0), new Utm33(100, 0) } };
            var line = NvdbSpeedCameras.Chain(parts);
            Assert.AreEqual(new[] { 0.0, 100, 100, 300 }, line.ConvertAll(u => u.E).ToArray());
            var obj = (Dictionary<string, object>)Json.Parse("{\"id\":1,\"egenskaper\":[{\"id\":9519,\"verdi\":\"Mot metreringsretning\"}],\"geometri\":{\"wkt\":\"LINESTRING Z (0 0 1, 500 0 1)\"}}");
            var s = NvdbSpeedCameras.ParseSection(obj);
            Assert.AreEqual(500, s.Line[0].E, 1e-9);
            Assert.AreEqual(500, s.Length, 1e-9);
        }

        // ---- placement and gates ----

        /// <summary>One straight road along E at N = 0, half width 3.5 (a two-lane road).</summary>
        sealed class StraightRoad : IRoadQuery
        {
            public bool Tunnel;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit) => Nearest(p, limit, RoadLayer.Any, out hit);
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit)
            {
                hit = new RoadHit { Id = 1, Distance = math.abs(p.N), Point = new double2(p.E, 0), Tangent = new double2(1, 0), Half = 3.5f, Tunnel = Tunnel };
                return hit.Distance <= limit;
            }
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 bounds, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int Version => 0;
        }

        [Test]
        public void ABoxMeasuresTheTrafficItStandsOnTheRightOf()
        {
            var road = new StraightRoad();
            var south = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 1, Position = new Utm33(100, -6) }, road, null);
            Assert.AreEqual(new double2(1, 0), south.Travel, "south of an E–W road: eastbound traffic");
            Assert.Less(south.Foot.N, -RoadConstants.FlatHalf(3.5f), "the pole stands beyond the flat band, on that traffic's right");
            Assert.AreEqual(new double2(-1, 0), south.Facing, "the lens looks at the oncoming eastbound cars");
            var north = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 2, Position = new Utm33(100, 6) }, road, null);
            Assert.AreEqual(new double2(-1, 0), north.Travel);
            var middle = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 3, Position = new Utm33(100, 0.5) }, road, null);
            Assert.AreEqual(double2.zero, middle.Travel, "no side, no lookup: both ways");
            var looked = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 4, Position = new Utm33(100, 0), Travel = math.normalize(new double2(-0.99, 0.1)) }, road, null);
            Assert.AreEqual(new double2(-1, 0), looked.Travel, "the metering lookup wins, snapped to the road");
            Assert.Greater(looked.Foot.N, 0, "westbound traffic: the pole on the north side");
            Assert.IsNull(SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 5, Position = new Utm33(100, 40) }, road, null), "no drawn road near");
            road.Tunnel = true;
            Assert.IsFalse(SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 6, Position = new Utm33(100, -6) }, road, null).Drawn, "in a tunnel: measured, not drawn");
        }

        [Test]
        public void GateCountsOnlyItsDirectionAndItsWidth()
        {
            var s = SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 1, Position = new Utm33(100, -6) }, new StraightRoad(), null);
            Assert.IsTrue(SpeedCameraRules.Crossed(new double2(99, -2), new double2(101, -2), s), "eastbound in its lane");
            Assert.IsTrue(SpeedCameraRules.Crossed(new double2(99, 2), new double2(101, 2), s), "eastbound on the other lane still counts");
            Assert.IsFalse(SpeedCameraRules.Crossed(new double2(101, -2), new double2(99, -2), s), "westbound: not its traffic");
            Assert.IsFalse(SpeedCameraRules.Crossed(new double2(99, -20), new double2(101, -20), s), "beyond the gate's reach");
            Assert.IsFalse(SpeedCameraRules.Crossed(new double2(97, -2), new double2(99, -2), s), "not there yet");
            Assert.IsTrue(SpeedCameraRules.Crossed(new double2(99, 0), new double2(100, 0), s), "onto the line");
            Assert.IsFalse(SpeedCameraRules.Crossed(new double2(100, 0), new double2(101, 0), s), "and not again off it");
            s.Travel = double2.zero;
            Assert.IsTrue(SpeedCameraRules.Crossed(new double2(101, -2), new double2(99, -2), s), "both ways");
        }

        /// <summary>Drives a point (no car) along N = 0 from <paramref name="fromE"/> to <paramref name="toE"/> at <paramref name="kmh"/>.</summary>
        static void Drive(SpeedCameraSystem sys, double fromE, double toE, float kmh, float dt = 0.1f)
        {
            double step = kmh / 3.6 * dt * math.sign(toE - fromE);
            for (double e = fromE; step > 0 ? e <= toE : e >= toE; e += step)
                sys.Update(null, null, new Utm33(e, 0), float3.zero, kmh, true, dt);
        }

        [Test]
        public void PointCameraFinesAboveTheLimitInItsDirectionOnly()
        {
            var sys = new SpeedCameraSystem(null, null, _ => 60, null, null);
            sys.AddSite(SpeedCameraPlacement.PlaceOne(new AtkPoint { Id = 7, Name = "Test (P1)", Position = new Utm33(500, -6) }, new StraightRoad(), null));
            SpeedTicket got = null;
            sys.Flashed += t => got = t;
            Drive(sys, 0, 1000, 60);
            Assert.IsNull(got, "at the limit: nothing");
            Drive(sys, 1000, 0, 120);
            Assert.IsNull(got, "against its direction: nothing");
            sys.Update(null, null, new Utm33(-5000, 0), float3.zero, 0, true, 0.1f);   // a reset far away
            Drive(sys, 0, 1000, 80);
            Assert.IsNotNull(got);
            Assert.AreEqual(8650, got.Fine.Nok, "80 in a 60: 77 after the deduction, 17 over");
            Assert.AreEqual(3, got.Fine.Points);
            Assert.AreEqual(8650, sys.TotalNok);
            Assert.Greater(sys.FlashUntil, sys.Clock - 30, "flashed");
            sys.ClearTickets();
            Assert.AreEqual(0, sys.Tickets.Count);
        }

        [Test]
        public void SectionFinesTheAverageBetweenItsEnds()
        {
            var sys = new SpeedCameraSystem(null, null, _ => 80, null, null);
            sys.AddSection(new AtkSection { Id = 9, Name = "Test (S1)", Line = { new Utm33(0, 0), new Utm33(500, 1), new Utm33(1000, 0) }, Length = 1000 });
            Drive(sys, -20, 1020, 80);
            Assert.AreEqual(0, sys.Tickets.Count, "80 on average in an 80 zone");
            Drive(sys, 1020, -20, 140);
            Assert.AreEqual(0, sys.Tickets.Count, "the other way is not controlled");
            Drive(sys, -20, 1020, 100);
            Assert.AreEqual(1, sys.Tickets.Count);
            Assert.IsTrue(sys.Tickets[0].Section);
            Assert.AreEqual(7450, sys.Tickets[0].Fine.Nok, "100 km/h average: 97, 17 over an 80");
            Assert.AreEqual(100, SpeedCameraRules.AverageKmh(1000, 36), 1e-9);
        }

        // ---- webcams ----

        [Test]
        public void WebcamsParseAndTheNearestWorkingOneIsPicked()
        {
            var cams = WebcamList.Parse(Fixture("datex_cctv.json"));
            Assert.AreEqual(3, cams.Count);
            Assert.AreEqual("Seines → Bjerkvik · E6", cams[0].Caption);
            StringAssert.StartsWith("https://kamera.atlas.vegvesen.no/api/images/", cams[0].ImageUrl);
            var tyin = Proj.ToUtm(new LatLon(61.274536, 8.139239));
            Assert.AreEqual("1400224_1", WebcamList.Nearest(cams, new Utm33(tyin.E + 300, tyin.N), out double d).Id);
            Assert.AreEqual(300, d, 1);
            var dalseid = Proj.ToUtm(new LatLon(60.612473, 5.833566));
            Assert.AreNotEqual("3000631_2", WebcamList.Nearest(cams, dalseid, out _, 1e7)?.Id, "a camera without a working image is skipped");
            Assert.IsNull(WebcamList.Nearest(cams, new Utm33(tyin.E + 80000, tyin.N), out _), "none within 50 km");
            StringAssert.EndsWith("#2026-11", WebcamList.Key(new DateTime(2026, 11, 23)));
        }
    }
}
