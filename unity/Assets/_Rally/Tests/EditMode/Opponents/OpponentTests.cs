using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Opponents;
using Rally.Vehicle;
using Unity.Mathematics;
using static Rally.Tests.Edit.Opponents.OpponentRoads;

namespace Rally.Tests.Edit.Opponents
{
    /// <summary>
    /// The AI driver of P0 (tasks/plan_20261218_ai_opponents.md §9 P0, §8.1): the racing line stays in the road, the profile never
    /// asks more than the grip, it brakes in time, it stays on synthetic and real roads (Fixtures/race_routes.txt: Strynefjellsvegen
    /// gravel, Rv7 along Eidfjorden with tunnels, Trollstigen's hairpins), its time matches the profile's, the kinematic far model
    /// matches the physics, the handover keeps place and speed, crests and winter roads are respected, and a seed and a fixed dt
    /// give the same trace. Physics drives run at a fixed 60 Hz.
    /// </summary>
    public class OpponentTests
    {
        static readonly Dictionary<string, Run> runs = new Dictionary<string, Run>();

        static Run Cached(string key, Road road, CarKind kind = CarKind.Volvo240, WinterRoad w = WinterRoad.Bare, Tyres t = Tyres.Summer)
        {
            if (!runs.TryGetValue(key, out var r)) runs[key] = r = Drive(road, kind, w, t);
            return r;
        }

        static IEnumerable<string> RealNames() => new[] { "gravel", "fjord", "pass" };

        [Test]
        public void TheRacingLineStaysInsideTheCorridorAndUsesTheWidth()
        {
            foreach (var road in new[] { Synthetic("bends"), Real("pass") })
            {
                var car = Setup(road, CarKind.Volvo240, WinterRoad.Bare, Tyres.Summer, 0.9f);
                car.Place(0f, road.Ground, false);
                float keep = math.max(car.Spec.Body.x * 0.5f, car.Spec.Track * 0.5f + 0.1f) + car.Path.Margin;
                float widest = 0f;
                for (float s = 0f; s < road.Route.Length - 5f; s += 50f)
                {
                    for (int i = car.Path.Lo; i < car.Path.Hi; i++)
                    {
                        var p = car.Path.At(i * PathBuffer.Step);
                        Assert.LessOrEqual(math.abs(p.Offset), p.Half - keep + 1e-3f, $"{road.Name}: offset at {p.S:0} m");
                        Assert.LessOrEqual(math.distance(p.Line, p.Centre), p.Half - keep + 1e-3f, $"{road.Name}: line point at {p.S:0} m");
                        widest = math.max(widest, math.abs(p.Offset));
                    }
                    car.Path.Advance(s);
                }
                Assert.Greater(widest, 0.5f * (road.Half - keep), $"{road.Name}: the line never used the road's width");
            }
        }

        [Test]
        public void TheProfileNeverAsksMoreThanTheGrip([Values("bends", "pass", "ice")] string name)
        {
            var road = name == "pass" ? Real("pass") : Synthetic(name, 3f, Surface.Asphalt);
            var w = name == "ice" ? WinterRoad.Ice : WinterRoad.Bare;
            var car = Setup(road, CarKind.Volvo240, w, Tyres.Studded, 0.9f);
            car.Place(0f, road.Ground, false);
            int checkedSamples = 0;
            for (int i = car.Path.Lo + 4; i < car.Path.Hi - 4; i++)
            {
                var p = car.Path.At(i * PathBuffer.Step);
                var (mu, _) = SpeedProfile.Grip(car.Spec, p.Surface, w, Tyres.Studded);
                float limit = math.sqrt(SpeedProfile.LatShare * mu * CarSim.Gravity * 0.9f / math.max(math.abs(p.Kappa), SpeedProfile.MinKappa));
                Assert.LessOrEqual(p.Speed, math.max(limit, 3f) + 1e-3f, $"{name}: {p.Speed * 3.6f:0} km/h at {p.S:0} m where the grip holds {limit * 3.6f:0}");
                Assert.LessOrEqual(p.Speed, p.Limit + 1e-3f);
                checkedSamples++;
            }
            Assert.Greater(checkedSamples, 300);
        }

        [Test]
        public void ItBrakesBeforeAnR25BendFrom120WithoutLeavingTheRoad()
        {
            var road = Make("r25", Course((600f, 0f), (math.PI / 2f * 25f, 25f), (300f, 0f)), 3f, null, _ => Surface.Asphalt);
            var car = Setup(road, CarKind.Porsche, WinterRoad.Bare, Tyres.Summer, 0.9f);
            car.Place(150f, road.Ground, false);
            car.KinSpeed = 120f / 3.6f;
            // Into the bend: never faster than its racing line allows there (the line uses the road's width: more than R 25's own limit).
            float worst = 0f, inBend = 0f, over = 0f;
            for (int f = 0; f < 60 * 40 && !car.Finished; f++)
            {
                car.Step(1f / 60f, road.Ground, road.Route, true, false);
                worst = math.max(worst, road.Route.Nearest(car.State.Pos.xz, 60f).Distance);
                if (car.S >= 590f && car.S <= 600f + math.PI / 4f * 25f)   // the braking zone's end to the apex (out of it, it may lift early)
                {
                    if (car.S >= 600f) inBend = math.max(inBend, car.State.Speed);
                    over = math.max(over, car.State.Speed / car.Path.At(car.S).Limit);
                }
            }
            Assert.Less(over, 1.05f, $"through the bend at up to {over:0.00} × its line's limit there");
            Assert.Less(inBend * 3.6f, 0.7f * 120f, $"in the bend at {inBend * 3.6f:0} km/h: it never braked from 120");
            Assert.LessOrEqual(worst, road.Half, $"the car came {worst:0.00} m from the centre line on a {road.Half} m half road");
            Assert.AreEqual(0f, car.OffroadMetres);
        }

        [Test]
        public void ItStaysOnSyntheticRoads([Values("gravel", "asphalt", "narrow")] string name)
        {
            var road = Synthetic(name, name == "narrow" ? 1.6f : 3f, name == "asphalt" ? Surface.Asphalt : Surface.Gravel);
            var r = Cached("syn " + name, road);
            Assert.IsTrue(r.Finished, $"{name}: not at the end after {r.Time:0} s");
            Assert.AreEqual(0f, r.OffroadMetres, $"{name}: {r.OffroadMetres:0.0} m off the road");
            Assert.AreEqual(0f, r.StuckSeconds);
        }

        [Test]
        public void ItStaysOnRealStages([ValueSource(nameof(RealNames))] string name)
        {
            var r = Cached(name, Real(name));
            Assert.IsTrue(r.Finished, $"{name}: not at the end after {r.Time:0} s");
            Assert.AreEqual(0f, r.OffroadMetres, $"{name}: {r.OffroadMetres:0.0} m off the road");
            Assert.AreEqual(0f, r.StuckSeconds);
            Assert.IsFalse(r.Wrecked);
        }

        [Test]
        public void ItsTimeIsWithinFivePercentOfTheProfile([ValueSource(nameof(RealNames))] string name)
        {
            var road = Real(name);
            var r = Cached(name, road);
            float reference = DriveKinematic(road, k: 1f);
            Assert.That(r.Time / reference, Is.InRange(0.95f, 1.05f), $"{name}: {r.Time:0.0} s against the profile's {reference:0.0} s");
        }

        [Test]
        public void TheKinematicModelIsWithinThreePercentOfThePhysics([ValueSource(nameof(RealNames))] string name)
        {
            var road = Real(name);
            var r = Cached(name, road);
            float kin = DriveKinematic(road);
            Assert.That(kin / r.Time, Is.InRange(0.97f, 1.03f), $"{name}: kinematic {kin:0.0} s, physics {r.Time:0.0} s");
        }

        [Test]
        public void TheHandoverKeepsPlaceAndSpeed()
        {
            var road = Synthetic("bends", 3f, Surface.Asphalt);
            var car = Setup(road, CarKind.Volvo240, WinterRoad.Bare, Tyres.Summer, 0.9f);
            car.Place(20f, road.Ground, false);
            for (int f = 0; f < 60 * 12; f++) car.Step(1f / 60f, road.Ground, road.Route, false, false);
            Assert.IsFalse(car.Physics);
            var pos = car.State.Pos.xz; float v = car.KinSpeed;
            Assert.Greater(v, 15f);
            car.Step(1f / 60f, road.Ground, road.Route, true, false);   // far → near
            Assert.IsTrue(car.Physics);
            Assert.Less(math.distance(pos, car.State.Pos.xz), 0.5f + v / 60f, "far → near moved the car");
            Assert.Less(math.abs(car.State.Speed - v) * 3.6f, 1f, "far → near changed the speed");
            for (int f = 0; f < 60 * 3; f++) car.Step(1f / 60f, road.Ground, road.Route, true, false);
            pos = car.State.Pos.xz; v = car.State.Speed; float s = car.S;
            car.Step(1f / 60f, road.Ground, road.Route, false, false);   // near → far
            Assert.IsFalse(car.Physics);
            Assert.Less(math.distance(pos, car.State.Pos.xz), 0.5f + v / 60f, "near → far moved the car");
            Assert.Less(math.abs(car.KinSpeed - v) * 3.6f, 1f, "near → far changed the speed");
            Assert.Less(math.abs(car.S - s), 0.5f + v / 60f);
            Assert.AreEqual(2, car.Handovers);
        }

        [Test]
        public void ACrestIsNotTakenFasterThanTheTakeOffSpeed()
        {
            var road = Crest(40f);
            var r = Drive(road, CarKind.Porsche);
            Assert.IsTrue(r.Finished);
            Assert.Less(r.MaxAir, 0.05f, $"the AI car flew {r.MaxAir:0.00} s over the crest");
            // The crest does launch a car that ignores it: a cruise at 110 km/h leaves the ground.
            var spec = CarSpec.For(CarKind.Porsche);
            var s = CarState.Create(spec, 1);
            CarSim.Reset(ref s, spec, road.Ground, road.Route);
            var drv = new ScriptedDriver { TargetKmh = 110f };
            float air = 0f;
            for (int f = 0; f < 60 * 40 && s.Pos.z < 900f; f++)
            {
                CarSim.Step(ref s, spec, drv.Drive(s, road.Route), road.Ground, road.Route, default, 1f / 60f);
                air = math.max(air, s.AirTime);
            }
            Assert.Greater(air, 0.1f, "the test crest does not launch a fast car: it proves nothing");
        }

        [Test]
        public void WinterRoadsAreSlowerAndItStaysOnThem([Values(WinterRoad.PackedSnow, WinterRoad.Ice)] WinterRoad w)
        {
            var road = Synthetic("bends", 3f, Surface.Asphalt);
            var bare = Cached("syn asphalt", Synthetic("asphalt", 3f, Surface.Asphalt));
            var r = Drive(road, CarKind.Volvo240, w, Tyres.Studded);
            Assert.IsTrue(r.Finished);
            Assert.AreEqual(0f, r.OffroadMetres, $"{w}: {r.OffroadMetres:0.0} m off the road");
            Assert.Greater(r.Time, bare.Time * 1.1f, $"{w}: {r.Time:0.0} s, bare {bare.Time:0.0} s");
        }

        [Test]
        public void TheSameSeedAndAFixedStepGiveTheSameTrace()
        {
            var road = Synthetic("gravel", 3f, Surface.Gravel);
            var a = new List<float3>(); var b = new List<float3>();
            Drive(road, each: c => a.Add(c.State.Pos), maxSeconds: 60f);
            Drive(road, each: c => b.Add(c.State.Pos), maxSeconds: 60f);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) Assert.AreEqual(a[i], b[i], $"frame {i}");
        }

        [Test]
        public void PhysicsNearKinematicFarWithHysteresis()
        {
            Assert.IsTrue(OpponentCar.WantPhysics(false, 250f, true, false));
            Assert.IsFalse(OpponentCar.WantPhysics(false, 350f, true, true));
            Assert.IsTrue(OpponentCar.WantPhysics(true, 350f, true, false), "inside the gap a physics car stays physics");
            Assert.IsFalse(OpponentCar.WantPhysics(true, 450f, true, false));
            Assert.IsTrue(OpponentCar.WantPhysics(true, 450f, true, true), "never handed over in view");
            Assert.IsFalse(OpponentCar.WantPhysics(true, 100f, false, true), "no physics where the ground is not loaded");
        }

        [Test]
        public void TheLinkAsksForOpponents()
        {
            Assert.AreEqual(0, GameController.OpponentsFromQuery("?drive=59.9,10.7"));
            Assert.AreEqual(1, GameController.OpponentsFromQuery("?route=osrm:1,2;3,4&opp=1"));
            Assert.AreEqual(5, GameController.OpponentsFromQuery("?opp=5&skill=hard"));
            Assert.AreEqual(GameController.MaxOpponents, GameController.OpponentsFromQuery("?opp=12"));
            Assert.AreEqual(GameController.MaxOpponentsPhone, GameController.OpponentsFromQuery("?opp=7", phone: true), "phones race at most 3");
            Assert.AreEqual(0, GameController.OpponentsFromQuery("?opp=0&seed=beef"));
            Assert.AreEqual(0, GameController.OpponentsFromQuery("?oppx=3"));
            Assert.AreEqual(GameController.DefaultOpponents, GameController.OpponentsFromQuery("?route=x&mode=race"));
            Assert.AreEqual(5, GameController.OpponentsFromQuery("?mode=race&opp=5"));
            Assert.AreEqual(0, GameController.OpponentsFromQuery("?mode=free&opp=5"), "free drive has no race");
            Assert.AreEqual(Skill.Hard, GameController.SkillFromQuery("?opp=5&skill=hard"));
            Assert.AreEqual(Skill.Normal, GameController.SkillFromQuery("?opp=5"));
        }

        [Test]
        public void TheStartScreensRaceChoiceIsSavedAndALinkWinsForTheVisit()
        {
            GameController.RaceChoice("?route=x", null, null, null, out bool on, out int n, out Skill sk);
            Assert.IsFalse(on, "nothing saved, no link: FREE");
            Assert.AreEqual(GameController.DefaultOpponents, n);
            Assert.AreEqual(Skill.Normal, sk);
            GameController.RaceChoice("?route=x", "race", "5", "hard", out on, out n, out sk);
            Assert.IsTrue(on); Assert.AreEqual(5, n); Assert.AreEqual(Skill.Hard, sk);
            GameController.RaceChoice("?route=x&mode=free", "race", "5", "hard", out on, out n, out sk);
            Assert.IsFalse(on, "the link's FREE wins over the saved RACE"); Assert.AreEqual(5, n, "the saved field stays for later");
            GameController.RaceChoice("?route=x&opp=2&skill=easy", "free", "5", "hard", out on, out n, out sk);
            Assert.IsTrue(on); Assert.AreEqual(2, n); Assert.AreEqual(Skill.Easy, sk);
            GameController.RaceChoice("?route=x", "race", "40", null, out on, out n, out _);
            Assert.AreEqual(GameController.MaxOpponents, n, "a stored count is clamped");
            Assert.AreEqual(1, GameController.StepCount(5, 1, GameController.MaxOpponentsPhone), "a phone shows 3 for a saved 5: the next click is 1");
            Assert.AreEqual(6, GameController.StepCount(5, 1, GameController.MaxOpponents));
            Assert.AreEqual(1, GameController.StepCount(7, 1, GameController.MaxOpponents));
            Assert.AreEqual(7, GameController.StepCount(1, -1, GameController.MaxOpponents));
        }

        [Test]
        public void AStageWithAFerryLegIsMeasuredForTheRefusal()
        {
            var samples = new Rally.Track.RouteSample[801];
            for (int i = 0; i < samples.Length; i++) samples[i] = new Rally.Track.RouteSample { E = 1000.0 + 2.5 * i, N = 7000000.0, S = 2.5f * i };
            float ferry = GameController.FerryMetres(samples, u => u.E >= 1500.0 && u.E <= 2100.0);
            Assert.AreEqual(600f, ferry, 5f);
            Assert.GreaterOrEqual(ferry, GameController.FerryRefuseMetres, "a crossing refuses the race");
            Assert.Less(GameController.FerryMetres(samples, u => u.E >= 1500.0 && u.E <= 1560.0), GameController.FerryRefuseMetres, "a road down to a quay does not");
        }

        [Test]
        public void ALinkCarriesTheRace()
        {
            var link = new ShareLinks.Link(ShareLinks.Kind.Free, new LatLon(60.0, 10.0), default, null, 0);
            string race = ShareLinks.Compose(link, new ShareLinks.State { Opponents = 4, Skill = Skill.Hard });
            StringAssert.EndsWith("&mode=race&opp=4&skill=hard", race);
            StringAssert.DoesNotContain("mode=", ShareLinks.Compose(link, new ShareLinks.State { Opponents = 0, Skill = Skill.Hard }), "FREE is the default: not in the address bar");
            StringAssert.EndsWith("&mode=race&opp=3", ShareLinks.Compose(link, new ShareLinks.State { Opponents = 3, Skill = Skill.Normal }));
            Assert.AreEqual(race, ShareLinks.Address("?mode=free&opp=1&skill=easy&probe", race).Replace("&probe", ""), "the address bar replaces a link's race keys");
            GameController.RaceChoice(race, null, null, null, out bool on, out int n, out Skill sk);
            Assert.IsTrue(on); Assert.AreEqual(4, n); Assert.AreEqual(Skill.Hard, sk);
        }
    }
}
