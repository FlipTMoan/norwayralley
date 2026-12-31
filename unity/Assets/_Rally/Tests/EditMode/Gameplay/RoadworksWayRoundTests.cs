using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Gameplay;
using Rally.Opponents;
using Rally.Roads;
using Rally.Tests.Edit.Opponents;
using Rally.Tests.World;
using Rally.Track;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>Everybody is led round a closed lane: learner mode's kerbs, the road arrow, the race cars' line; and the test link.</summary>
    public class RoadworksWayRoundTests
    {
        static readonly double2 Zero = new double2(1000, 1000);
        static double2 Utm(float2 xz) => Zero + new double2(xz.x, xz.y);
        static RoadworksSite Site(float length = 60f, double2? way = null) => RoadworksTests.Site(RoadworksTests.Graph(null, RoadworksTests.Straight()), length, 1000, way);

        sealed class Ground : IGround
        {
            public Func<float2, bool> On;
            public float HeightAt(float2 xz) => 100f;
            public Surface SurfaceAt(float2 xz) => On(xz) ? Surface.Asphalt : Surface.Offroad;
            public WaterSample WaterAt(float2 xz) => WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        [TestCase(30f, 0f)]
        [TestCase(50f, 0f)]
        [TestCase(80f, 0f)]
        [TestCase(30f, 1f)]
        [TestCase(50f, 1f)]
        [TestCase(80f, 1f)]
        public void LearnerModeKeepsTheCarOutOfTheClosedLane(float kmh, float steerRight)
        {
            var s = Site();
            float edge = s.Half + s.Shoulder;
            bool Open(float2 p) => math.abs(p.y) <= edge && !s.Closed(Utm(p));
            var ground = new Ground { On = p => math.abs(p.y) <= edge };
            var route = StageRoute.Make(new[] { new Utm33(-900, 0), new Utm33(900, 0) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var spec = CarSpec.For(CarKind.Porsche);
            var car = CarState.Create(spec, 42);
            CarSim.Reset(ref car, spec, ground, new float2(-330f, -s.Half * 0.5f), math.PI / 2);   // eastbound in the right-hand lane, whose works are ahead
            var guide = new LearnerGuide();
            LearnerGround Probe(float2 p) => Open(p) ? LearnerGround.Drivable : LearnerGround.Blocked;
            float key = 0f, worst = 0f, reached = -330f; int inside = 0;
            const float dt = 1f / 60f;
            for (float t = 0f; t < 60f && car.Pos.x < 120f; t += dt)
            {
                key = CarController.RampKeySteer(key, car.Pos.x > -120f ? steerRight : 0f, car.Speed, dt);
                var input = new CarInput { Throttle = car.SpeedKmh < kmh ? 0.6f : 0f, Steer = key, GripMode = SlideMode.Minimal };
                input = CarController.LearnerInput(guide, ref car, spec, input, Probe, dt, out var before);
                CarSim.Step(ref car, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
                CarController.LearnerKerb(guide, ref car, spec, before, Probe, dt);
                reached = math.max(reached, car.Pos.x);
                for (int w = 0; w < 4; w++)
                {
                    var u = Utm(LearnerGuide.Wheel(CarController.GuideView(car, spec, 0f), car.Pos.xz, car.Yaw, w));
                    if (!s.Closed(u)) continue;
                    s.Project(u, out float at, out float lat); inside++; worst = math.max(worst, lat - s.ClosedEdge(at));
                }
            }
            Console.WriteLine($"learner {kmh} km/h, steer {steerRight}: reached {reached:0} m, wheel at most {worst:0.00} m into the closed lane ({inside} wheel frames)");
            Assert.Less(worst, 0.25f, "a wheel may touch the edge, no more");
            if (steerRight == 0f) Assert.Greater(reached, 100f, "led past the works with the wheel let go");
        }

        /// <summary>30 Dec 2026: with its own lane kept LEARNER drove into the cones at 176 km/h. Both ways: the closed lane is the eastbound one's, the westbound keeps the lane it has.</summary>
        [TestCase(true, 60f)]
        [TestCase(true, 100f)]
        [TestCase(false, 60f)]
        [TestCase(false, 100f)]
        public void LearnerKeepingItsOwnLaneIsLedRoundTheClosedOne(bool east, float kmh)
        {
            var s = Site(); float dir = east ? 1f : -1f, edge = s.Half + s.Shoulder;
            var ground = new Ground { On = p => math.abs(p.y) <= edge };
            var route = StageRoute.Make(new[] { new Utm33(-900, 0), new Utm33(900, 0) }, new FlatGround { Height = _ => 100f }, roadWidth: 7f, surface: Surface.Asphalt);
            var spec = CarSpec.For(CarKind.Porsche); var car = CarState.Create(spec, 42);
            CarSim.Reset(ref car, spec, ground, new float2(-330f * dir, -s.Half * 0.5f * dir), math.PI / 2 * dir);
            var line = new LearnerBends(); var guide = new LearnerGuide { Ahead = line };
            LearnerGround Probe(float2 p) => math.abs(p.y) <= edge && !s.Closed(Utm(p)) ? LearnerGround.Drivable : LearnerGround.Blocked;
            bool Narrow(float2 c, float2 t, ref float half, out float shift, out float speed) => s.Narrow(Utm(c), t, ref half, out shift, out speed);
            float worst = 0f; const float dt = 1f / 60f; float t = 0f;
            for (; t < 60f && car.Pos.x * dir < 200f; t += dt)
            {
                line.Clear(); line.TwoWay = true;
                for (int i = 0; i < 25; i++) line.Add(new float2(car.Pos.x + dir * 6f * i, 0f), new float2(dir, 0f), s.Half);
                line.Narrow(Narrow);
                var input = new CarInput { Throttle = car.SpeedKmh < kmh ? 0.6f : 0f, GripMode = SlideMode.Minimal };
                input = CarController.LearnerInput(guide, ref car, spec, input, Probe, dt, out var before);
                CarSim.Step(ref car, spec, input, ground, route, ReadOnlySpan<WallBox>.Empty, dt);
                CarController.LearnerKerb(guide, ref car, spec, before, Probe, dt);
                for (int w = 0; w < 4; w++)
                {
                    var u = Utm(LearnerGuide.Wheel(CarController.GuideView(car, spec, 0f), car.Pos.xz, car.Yaw, w));
                    if (s.Closed(u)) { s.Project(u, out float at, out float lat); worst = math.max(worst, lat - s.ClosedEdge(at)); }
                }
            }
            Console.WriteLine($"own lane, {(east ? "the closed one" : "the free one")}, {kmh} km/h: {t:0} s, wheel at most {worst:0.00} m into the closed lane, at the end {-car.Pos.z * dir:0.0} m right of the middle");
            Assert.GreaterOrEqual(car.Pos.x * dir, 200f, "past the works");
            Assert.Less(worst, 0.05f, "no wheel in the closed lane");
            Assert.Greater(-car.Pos.z * dir, 0.5f, "back in its own lane after them");
        }

        [Test]
        public void TheRoadArrowGoesOverIntoTheFreeLaneAndBack()
        {
            var s = Site();
            float2 Round(float2 p) => (float2)(s.Round(Utm(p)) - Zero);
            var points = new List<float2>(); var tangents = new List<float2>();
            for (int i = 0; i < 120; i++) { points.Add(new float2(-90 + i * 1.5f, 0f)); tangents.Add(new float2(1, 0)); }
            RoadArrow.LeadRound(Round, points, tangents);
            float turned = 0f;
            for (int i = 0; i < points.Count; i++)
            {
                Assert.IsFalse(s.Closed(Utm(points[i] + new float2(tangents[i].y, -tangents[i].x) * RoadArrow.HeadHalf * 0.9f)), $"the arrow's head at {points[i].x:0} m");
                Assert.AreEqual(1f, math.length(tangents[i]), 1e-3f);
                turned = math.max(turned, math.abs(tangents[i].y));
            }
            Assert.Greater(turned, 0.02f, "its direction follows"); Assert.Less(turned, 0.4f);
            Assert.AreEqual(0f, points[0].y, 1e-3f); Assert.AreEqual(0f, points[119].y, 0.01f);
        }

        [TestCase(1, 60f)]
        [TestCase(-1, 60f)]
        [TestCase(1, 120f)]
        public void RaceCarsDrivePastTheWorksInTheFreeLane(int way, float length)
        {
            var s = Site(length, new double2(way, 0));
            var pts = new List<float2>(); for (float e = -700; e <= 700; e += 2) pts.Add(new float2(e, 0));
            var road = OpponentRoads.Make("works", pts, s.Half, null, _ => Surface.Asphalt);
            foreach (var kind in new[] { CarKind.Volvo240, CarKind.Porsche })
            {
                var car = OpponentRoads.Setup(road, kind, WinterRoad.Bare, Tyres.Summer, 0.9f);
                car.Path.Margin = 0.5f;
                double2 U(float2 xz) { var u = FloatingOrigin.ToUtm(xz); return Zero + new double2(u.E, u.N) - Origin(); }
                car.Path.Narrow = (float2 c, float2 t, ref float half, out float shift, out float speed) => s.Narrow(U(c), t, ref half, out shift, out speed);
                car.Place(0f, road.Ground, true);
                float fastest = 0f, before = 0f; int inside = 0; double worst = 0;
                for (float t = 0f; t < 200f && !car.Finished; t += 1f / 60f)
                {
                    car.Step(1f / 60f, road.Ground, road.Route, true, false);
                    var p = U(car.State.Pos.xz); var f = (double2)CarSim.Forward(car.State.Yaw); var r = new double2(f.y, -f.x); var b = car.Spec.BodySize;
                    if (!s.Project(p, out float at, out _)) continue;
                    if (at > -300f && at < -150f) before = math.max(before, car.Speed);
                    if (at > -20f && at < s.Length + 20f) fastest = math.max(fastest, car.Speed);
                    foreach (float x in new[] { -0.5f, 0.5f }) foreach (float y in new[] { -0.5f, 0.5f })
                    {
                        var c = p + f * (car.Spec.BodyZ + b.z * x) + r * (b.x * y);
                        if (!s.Closed(c)) continue;
                        s.Project(c, out float ca, out float cl); inside++; worst = math.max(worst, cl - s.ClosedEdge(ca));
                    }
                }
                Console.WriteLine($"{kind} {(way > 0 ? "closed lane" : "free lane")} side, works {length} m: finished {car.Finished}, {before * 3.6f:0} km/h before, {fastest * 3.6f:0} beside, corner frames in the closed lane {inside}, worst {worst:0.00} m, off road {car.OffroadMetres:0.0} m");
                Assert.IsTrue(car.Finished); Assert.AreEqual(0, inside, "no corner of the car in the works"); Assert.AreEqual(0f, car.OffroadMetres, 0.5f);
                Assert.Less(fastest * 3.6f, 72f);
            }
        }
        [Test]
        public void AFieldOfRaceCarsGetsPastTheWorksOneBehindTheOther()
        {
            var s = Site(60f);
            var pts = new List<float2>(); for (float e = -700; e <= 700; e += 2) pts.Add(new float2(e, 0));
            var road = OpponentRoads.Make("works", pts, s.Half, null, _ => Surface.Asphalt);
            double2 U(float2 xz) { var u = FloatingOrigin.ToUtm(xz); return Zero + new double2(u.E, u.N) - Origin(); }
            ulong seed = 1; while (Array.Exists(Roster.Pick(seed, 6), i => Roster.All[i].Car == CarKind.Buggy)) seed++;   // the buggy has no prefab in the garage: never raced
            var race = new OpponentRace(road.Route, seed, 6, Skill.Hard);
            foreach (var c in race.Cars) c.Path.Narrow = (float2 p, float2 t, ref float half, out float shift, out float speed) => s.Narrow(U(p), t, ref half, out shift, out speed);
            race.PlaceGrid(40f, road.Ground, _ => true);
            var book = new Rally.Net.ContactBook();
            int inside = 0; float worst = 0f, tt = 0f;
            for (; tt < 240f; tt += 1f / 60f)
            {
                race.Step(1f / 60f, road.Ground, road.Route, default, false, _ => true, false);
                race.Collide(book, tt);
                bool all = true;
                foreach (var c in race.Cars)
                {
                    all &= c.Finished;
                    var p = U(c.State.Pos.xz); var f = (double2)CarSim.Forward(c.State.Yaw); var r = new double2(f.y, -f.x); var b = c.Spec.BodySize;
                    foreach (float x in new[] { -0.5f, 0.5f }) foreach (float y in new[] { -0.5f, 0.5f })
                    {
                        var q = p + f * (c.Spec.BodyZ + b.z * x) + r * (b.x * y);
                        if (!s.Closed(q)) continue;
                        s.Project(q, out float at, out float lat); inside++; worst = math.max(worst, lat - s.ClosedEdge(at));
                    }
                }
                if (all) break;
            }
            Console.WriteLine($"six race cars past the works in {tt:0} s: contacts {race.Contacts}, corner frames in the closed lane {inside}, worst {worst:0.00} m");
            foreach (var c in race.Cars) Assert.IsTrue(c.Finished, $"at {c.S:0} m, stuck {c.StuckFor:0} s");
            Assert.Less(worst, 0.45f, "at most a brush with the row of cones and boards");
        }

        static double2 Origin() { var u = FloatingOrigin.ToUtm(float2.zero); return new double2(u.E, u.N); }

        [Test]
        public void TheCrewStandsInTheClosedLaneAndARunOverWorkerGetsUpClearOfTheRoad()
        {
            foreach (float length in new[] { 40f, 60f, 85f, 120f })
                foreach (var way in new[] { new double2(1, 0), new double2(-1, 0) })
                {
                    var s = Site(length, way);
                    var solids = s.Solids();
                    var places = RoadworksCrew.Places(s, 4);
                    Assert.GreaterOrEqual(places.Count, 2); Assert.LessOrEqual(places.Count, 4); Assert.AreEqual(2, RoadworksCrew.Places(s, 2).Count);
                    foreach (var c in places)
                    {
                        var path = RoadworksCrew.Path(s, c);
                        var person = new RoadPerson(new PersonPlan { Kind = PersonKind.Walker, SpeedFactor = 0.7f }, path) { Work = c.Work };
                        for (int i = 0; i < 60 * 30; i++)
                        {
                            Assert.IsFalse(person.Step(1f / 30f, new List<RoadUser>()));
                            Assert.IsTrue(s.Project(person.Pos, out float at, out float lat));
                            Assert.Greater(lat - RoadPerson.HalfWidth, s.FreeEdge + RoadworksSite.LooseIn, $"{c.Work} at {at:0} m of {length}: out of the free lane");
                            Assert.IsTrue(at > 0f && at < length, $"{c.Work} at {at:0.0}");
                            foreach (var b in solids) Assert.IsFalse(math.abs(b.S - at) < b.HalfLength && math.abs(b.Lat - lat) < b.HalfWidth, $"{c.Work} at {at:0.0} stands in {b.Kind} ({length} m)");
                        }
                        // the player's car through the closed lane at 50 km/h: one hit, he lands past the road's edge and stands up again
                        s.Project(person.Pos, out float s0, out float l0);
                        var car = new RoadUser { Forward = s.Tangent(s0), Velocity = s.Tangent(s0) * 13.9, HalfLength = 2.2f, HalfWidth = 0.9f, Y = person.Level, Player = true };
                        int hits = 0;
                        for (int i = 0; i < 60 * 12; i++) { s.Project(person.Pos, out _, out float li); car.Position = s.At(s0 - 10f + i * 13.9f / 60f, hits == 0 ? li : l0); if (person.Step(1f / 60f, new List<RoadUser> { car })) hits++; }
                        Assert.AreEqual(1, hits); Assert.AreEqual(PersonState.Stand, person.State);
                        s.Project(person.Pos, out _, out float lies); Assert.Greater(lies, s.Half + s.Shoulder, "clear of the road");
                    }
                }
        }

        [Test]
        public void DiggingBothHandsHoldTheShovel()
        {
            for (float t = 0f; t < 3.4f; t += 0.1f)
            {
                var p = PersonPose.Working(PersonWork.Dig, t, 0f);
                var (grip, blade) = PersonPose.Shovel(t);
                Assert.AreEqual(PersonPose.ShovelLength, math.distance(grip, blade), 1e-3f);
                Assert.Greater(blade.y, -0.05f, $"the blade bites into the gravel, no more, at {t:0.0}"); Assert.Less(blade.y, 1.1f);
                foreach (var a in new[] { p.Arm[0], p.Arm[1] }) Assert.IsTrue(math.all(math.isfinite(a)));
            }
        }

        [Test]
        public void EverybodyInARoomSeesTheSamePhase()
        {
            var s = Site();
            // a guest whose page has been open 47.3 minutes less than the host's, answered over a line of 40 to 90 ms
            const double ahead = 47.3 * 60000; var clock = new Rally.Net.ClockSync(); var r = new RallyRandom(5);
            for (int i = 0; i < 16; i++) { double sent = 10000 + i * 1000, there = r.Range(20f, 45f), back = r.Range(20f, 45f); clock.OnReply(sent, sent + there + ahead, sent + there + back); }
            int same = 0, asked = 0;
            for (double now = 30000; now < 400000; now += 97)
            {
                double host = GameController.RoomSeconds(true, default, now + ahead), guest = GameController.RoomSeconds(false, clock, now);
                Assert.AreEqual(host, guest, 0.02);
                asked++; if (SignalCycle.Vehicle(s.LightA, 0, host) == SignalCycle.Vehicle(s.LightA, 0, guest)) same++;
            }
            Assert.Greater(same, asked - 5, "but for the instant of a change");
            Assert.AreEqual(Site().LightA.Offset, s.LightA.Offset, "the same site, the same place in the cycle");
        }

        /// <summary>31 Dec 2026, Fetsund: LEARNER came from the open side at 122 to 150 km/h and ran the red light at 50.</summary>
        [Test]
        public void AFastCarStopsAtTheRedLight([Values(true, false)] bool withAxis, [Values(50f, 90f, 122f, 149f)] float kmh, [Values(20, 60)] int fps)
        {
            var site = Site(); const float Most = 7.5f; float v = kmh / 3.6f, dt = 1f / fps, left = 150f, hardest = 0f;
            float At(float ahead) => withAxis ? site.LineA - ahead : site.LineB + ahead;
            for (int i = 0; i < 60 * fps && v > 0.05f; i++)
            {
                float cap = math.min(site.SpeedCap(At(left), withAxis, site.Kmh / 3.6f, RoadworksSite.RaceBrake), site.RedCap(At(left), withAxis, v, Most, out float pull));
                pull = math.max(LevelCrossings.Brake, pull); hardest = math.max(hardest, pull); if (v > cap) v = math.max(cap, v - pull * dt); left -= v * dt;
            }
            Assert.That(left, Is.InRange(2f, 5f), "the car's middle before the line, its nose behind it"); Assert.LessOrEqual(hardest, Most);
        }

        [Test]
        public void TooNearToStopItDrivesOn()
        {
            var site = Site(); Assert.IsFalse(float.IsPositiveInfinity(site.RedCap(site.LineA - 57.6f, true, 91 / 3.6f, 6f, out _)), "amber at 57.6 m and 91 km/h (Fetsund, 31 Dec 2026)"); Assert.IsTrue(float.IsPositiveInfinity(site.RedCap(site.LineA - 15f, true, 50 / 3.6f, 6f, out _)));
            Assert.IsTrue(float.IsPositiveInfinity(site.RedCap(site.LineA - 8f, true, 50 / 3.6f, 7.5f, out _)));
            Assert.IsTrue(float.IsPositiveInfinity(site.RedCap(site.LineA + 3f, true, 5f, 7.5f, out _)), "past the line"); Assert.Less(site.RedCap(site.LineA - 8f, true, 5f, 7.5f, out _), 6f);
        }

        [Test]
        public void TheTestLink()
        {
            Assert.IsNull(GameController.WorksFromQuery("?drive=1,2"));
            Assert.IsFalse(GameController.WorksFromQuery("?works=0").Value.on);
            Assert.IsTrue(GameController.WorksFromQuery("?a=b&works=on").Value.on);
            Assert.AreEqual(400f, GameController.WorksFromQuery("?works=400").Value.ahead);
            Assert.AreEqual(-600f, GameController.WorksFromQuery("?works=-600").Value.ahead);
            Assert.IsNull(GameController.WorksFromQuery("?works=x"));
        }
    }
}
