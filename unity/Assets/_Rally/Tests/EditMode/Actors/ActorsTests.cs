using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Actors
{
    public class SpawnRulesTests
    {
        // A wildlife danger stretch (NVDB 291) from 5 to 15 km of a 20 km sector.
        static bool Zone(float s) => s >= 5000 && s < 15000;

        // The densities that plan 3 moose per km of stretch and 0.7 muskox herds per km, the rates these tests count at. The real
        // rates are far lower (owner 2026-12-17; WildlifeRateTests), and the planners scale with the density.
        static float Dense => 3f / SpawnRules.ZoneDensity;
        static float MuskoxDense => 0.7f / SpawnRules.MuskoxDensity;

        [Test]
        public void OnlyMooseAndOnlyOnTheWildlifeStretches()
        {
            // Owner 2026-12-08: no more placeholder animals or people; moose in the wildlife zones, nothing elsewhere.
            var plans = SpawnRules.Plan(11, 2, 0, 20000, Zone, Dense);
            Assert.That(plans.Count, Is.InRange(15, 50), "about 3 a km over 10 km");
            foreach (var p in plans)
            {
                Assert.AreEqual(ActorKind.Moose, p.Kind);
                Assert.IsTrue(Zone(p.S), $"moose at {p.S} outside the stretch");
                Assert.That(p.Trigger, Is.InRange(45f, 160f));
            }
            for (int i = 1; i < plans.Count; i++) Assert.GreaterOrEqual(plans[i].S - plans[i - 1].S, SpawnRules.MinGap, "the gap");
            var moves = new HashSet<ActorMove>();
            foreach (var p in SpawnRules.Plan(5, 0, 0, 60000, _ => true, Dense)) moves.Add(p.Move);
            Assert.AreEqual(4, moves.Count, "walks, bounds, leaps in and walks in all happen");
        }

        [Test]
        public void NoStretchNoMoose()
        {
            Assert.AreEqual(0, SpawnRules.Plan(11, 2, 0, 20000, null, 2).Count, "no data (NVDB / bundle unavailable)");
            Assert.AreEqual(0, SpawnRules.Plan(11, 2, 0, 20000, _ => false, 2).Count, "no stretch along the sector");
            Assert.AreEqual(0, SpawnRules.Plan(11, 2, 0, 20000, Zone, 0).Count, "density 0");
        }

        [Test]
        public void PlansAreDeterministicPerSeedAndSector()
        {
            var a = SpawnRules.Plan(42, 1, 0, 20000, Zone, Dense);
            var b = SpawnRules.Plan(42, 1, 0, 20000, Zone, Dense);
            var c = SpawnRules.Plan(43, 1, 0, 20000, Zone, Dense);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].S, b[i].S); Assert.AreEqual(a[i].Move, b[i].Move); Assert.AreEqual(a[i].Side, b[i].Side);
                Assert.AreEqual(a[i].Trigger, b[i].Trigger); Assert.AreEqual(a[i].Bull, b[i].Bull);
            }
            Assert.IsFalse(a.Count == c.Count && a[0].S == c[0].S, "another seed gives another plan");
        }

        [Test]
        public void EncountersStayInsideTheSector()
        {
            var plans = SpawnRules.Plan(1, 3, 1000, 6000, _ => true, 2f * Dense);
            Assert.Greater(plans.Count, 5);
            foreach (var p in plans) { Assert.GreaterOrEqual(p.S, 1100f); Assert.LessOrEqual(p.S, 5950f); }
        }

        [Test]
        public void WildlifeStretchFromNvdb()
        {
            var w = Rally.Geo.NvdbSource.ParseWildlife(Rally.Geo.Json.ParseObject(
                "{\"id\":1,\"geometri\":{\"wkt\":\"LINESTRING Z (262000 6649000 10, 262500 6649100 12)\"},\"egenskaper\":[{\"id\":2221,\"verdi\":\"Elg\"}]}"));
            Assert.AreEqual("Elg", w.Species);
            Assert.AreEqual(2, w.Points.Count);
        }

        [Test]
        public void TheMuskoxRangeIsDovrefjell()
        {
            Assert.IsTrue(SpawnRules.InMuskoxArea(219440, 6910398), "E6 at Hjerkinn");
            Assert.IsTrue(SpawnRules.InMuskoxArea(220701, 6919245), "Kongsvoll");
            Assert.IsTrue(SpawnRules.InMuskoxArea(221960, 6928092), "E6 down towards Drivstua");
            Assert.IsFalse(SpawnRules.InMuskoxArea(217397, 6885951), "Dombås, south of the fjell");
            Assert.IsFalse(SpawnRules.InMuskoxArea(262000, 6649000), "Oslo");
            Assert.IsFalse(SpawnRules.InMuskoxArea(-30000, 6700000), "Bergen side");
        }

        [Test]
        public void MuskoxComeInHerdsOnlyInsideTheirRange()
        {
            // Owner 2026-12-09: muskox in the Dovre mountains; route s 2-12 km of 20 km inside the range.
            bool area(float s) => s >= 2000 && s < 12000;
            var plans = SpawnRules.PlanMuskox(7, 0, 0, 20000, area, MuskoxDense);
            Assert.Greater(plans.Count, 6);
            foreach (var p in plans) { Assert.AreEqual(ActorKind.Muskox, p.Kind); Assert.IsTrue(area(p.S), $"muskox at {p.S} outside Dovrefjell"); }
            var herds = plans.GroupBy(p => p.S).ToList();
            Assert.That(herds.Count, Is.InRange(3, 15), "about one herd every 1.4 km");
            foreach (var h in herds)
            {
                int n = h.Count();
                Assert.IsTrue(n == 1 || (n >= 3 && n <= 10), $"herd of {n}");
                Assert.AreEqual(1, h.Select(p => p.Side).Distinct().Count(), "a herd is on one side");
                Assert.AreEqual(1, h.Select(p => p.Move).Distinct().Count(), "a herd does one thing");
                Assert.IsTrue(h.Select(p => p.Member).OrderBy(m => m).SequenceEqual(Enumerable.Range(0, n)));
            }
            var moves = new HashSet<ActorMove>(SpawnRules.PlanMuskox(3, 0, 0, 200000, _ => true, MuskoxDense).Select(p => p.Move));
            Assert.IsTrue(moves.SetEquals(new[] { ActorMove.Graze, ActorMove.Walk, ActorMove.WalkAndStand }), "grazing, crossing, a bull in the road");
            var again = SpawnRules.PlanMuskox(7, 0, 0, 20000, area, MuskoxDense);
            Assert.AreEqual(plans.Count, again.Count);
            for (int i = 0; i < plans.Count; i++) { Assert.AreEqual(plans[i].S, again[i].S); Assert.AreEqual(plans[i].Offset, again[i].Offset); Assert.AreEqual(plans[i].Move, again[i].Move); }
            Assert.AreEqual(0, SpawnRules.PlanMuskox(7, 0, 0, 20000, _ => false, 2).Count, "outside Dovrefjell: none");
            Assert.AreEqual(0, SpawnRules.PlanMuskox(7, 0, 0, 20000, null, 2).Count);
            Assert.IsFalse(SpawnRules.Plan(7, 0, 0, 20000, _ => true, Dense).Exists(p => p.Kind == ActorKind.Muskox), "no muskox on moose stretches");
        }
    }

    public class CrossingActorTests
    {
        static RoadPoint Road => new RoadPoint(new float2(0, 500), 0f, 3f); // heading north, 6 m wide

        static CrossingActor Make(ActorMove move, float side = 1)
        {
            var plan = new SpawnPlan { Kind = ActorKind.Moose, S = 500, Side = side, Offset = 6, SpeedFactor = 1, Move = move, Trigger = 100, StandTime = 4 };
            return new CrossingActor(ActorSpec.Moose, plan, Road);
        }

        /// <summary>Runs with a parked car 80 m back (inside the trigger) until Done; calls back every frame.</summary>
        static void Run(CrossingActor a, System.Action each = null, int frames = 3000)
        {
            for (int i = 0; i < frames && a.State != ActorState.Done; i++) { a.Update(1f / 60, new float2(0, 420), 0f, 1f); each?.Invoke(); }
        }

        [Test]
        public void WaitsInTheTreesThenWalksAcross()
        {
            var moose = Make(ActorMove.Walk);
            Assert.Less(moose.Pos.x, -3f, "starts on the left verge (left is −x when heading +z)");
            moose.Update(1f, new float2(0, 0), 20f, 1f);
            Assert.AreEqual(ActorState.Idle, moose.State, "car 500 m away: still waiting");
            float maxH = 0;
            Run(moose, () => maxH = math.max(maxH, moose.Height));
            Assert.AreEqual(ActorState.Done, moose.State);
            Assert.Greater(moose.Pos.x, 3f, "ends on the right verge");
            Assert.AreEqual(0f, maxH, "a walk stays on the ground");
        }

        [Test]
        public void ALeapFollowsAnArcAndLandsInTheRoad()
        {
            var moose = Make(ActorMove.LeapAndStand);
            float maxH = 0, minH = 0, prevPhase = -1; bool rose = false, stood = false;
            Run(moose, () =>
            {
                maxH = math.max(maxH, moose.Height); minH = math.min(minH, moose.Height);
                float ph = moose.LeapPhase;
                if (ph > 0 && ph < 0.5f && prevPhase >= 0 && ph > prevPhase) rose = true;
                // The parabola: h = 4·apex·p·(1−p) through the leap.
                if (ph >= 0) Assert.AreEqual(4f * CrossingActor.BigLeapApex * ph * (1 - ph), moose.Height, 1e-3f);
                prevPhase = ph;
                if (moose.State == ActorState.Stand && !stood)
                {
                    stood = true;
                    Assert.AreEqual(0f, moose.Height, "landed");
                    Assert.IsTrue(moose.OnRoad, "landed in the road");
                }
            });
            Assert.IsTrue(rose);
            Assert.AreEqual(CrossingActor.BigLeapApex, maxH, 0.02f, "the leap's apex");
            Assert.AreEqual(0f, minH, "never below the ground");
            Assert.IsTrue(stood, "stood in the road after the leap");
            Assert.AreEqual(ActorState.Done, moose.State, "walked on when its stand time ran out");
            Assert.Greater(moose.Pos.x, 3f);
        }

        [Test]
        public void BoundsAcrossInSeveralLeaps()
        {
            var moose = Make(ActorMove.Bound, side: -1);
            int landings = 0; bool air = false;
            Run(moose, () =>
            {
                if (moose.Height > 0.05f) air = true;
                else if (air && moose.Height == 0f) { landings++; air = false; }
            });
            Assert.GreaterOrEqual(landings, 2, "a bounding gallop, not a slide");
            Assert.AreEqual(ActorState.Done, moose.State);
            Assert.Less(moose.Pos.x, -3f, "from the right verge to the left");
            Assert.AreEqual(0f, moose.Height);
        }

        [Test]
        public void ACloseFastCarMakesAWalkingMooseBolt()
        {
            var moose = Make(ActorMove.Walk);
            for (int i = 0; i < 300; i++) moose.Update(1f / 60, new float2(0, 420), 0f, 1f);
            Assert.AreEqual(ActorState.Cross, moose.State);
            moose.Update(1f / 60, new float2(0, 485), 30f, 1f);
            Assert.AreEqual(ActorState.Bound, moose.State);
            Assert.AreEqual(ActorSpec.Moose.RunSpeed, moose.Speed, 1.5f);
        }

        [Test]
        public void ANudgeAtWalkingPaceStaggersTheMooseAndItLeavesTheRoad()
        {
            var moose = Make(ActorMove.WalkAndStand);
            moose.Pos = new float2(0, 500);
            Assert.IsTrue(moose.Update(1f / 60, new float2(0, 498.5f), 3f, 1f, new float2(0, 3f)));
            Assert.AreEqual(ActorState.Hit, moose.State, "11 km/h is under the kill speed");
            Assert.AreEqual(3f, moose.HitSpeed);
            for (int i = 0; i < 20; i++) moose.Update(1f / 60, new float2(0, 498.5f), 0f, 1f);
            Assert.Greater(moose.Pos.y, 500.2f, "pushed a step along the car's travel");
            for (int i = 0; i < 600; i++) Assert.IsFalse(moose.Update(1f / 60, new float2(0, 498.5f), 0f, 1f), "no second hit");
            Assert.AreEqual(ActorState.Done, moose.State);
            Assert.IsFalse(moose.OnRoad);
        }

        /// <summary>Strikes an animal standing at (0, 500) facing east with a car from the south at <paramref name="kmh"/>, then parks the car far away for 6 s.</summary>
        static CrossingActor Strike(CrossingActor a, float kmh, float carX = 0f)
        {
            a.Pos = new float2(0, 500); a.Heading = math.PI / 2;
            float v = kmh / 3.6f;
            Assert.IsTrue(a.Update(1f / 60, new float2(carX, 498.5f), v, 1f, new float2(0, v)), "the hit");
            for (int i = 0; i < 360; i++) Assert.IsFalse(a.Update(1f / 60, new float2(0, 0), 0f, 1f), "no second hit");
            return a;
        }

        [Test]
        public void AFastHitKillsItAndThrowsItAheadOntoTheGroundWhereItStays()
        {
            var moose = Make(ActorMove.WalkAndStand);
            moose.Pos = new float2(0, 500); moose.Heading = math.PI / 2;
            Assert.IsTrue(moose.Update(1f / 60, new float2(0.3f, 498.5f), 80f / 3.6f, 1f, new float2(0, 80f / 3.6f)));
            Assert.AreEqual(ActorState.Dead, moose.State);
            Assert.AreEqual(0f, moose.FallPhase, 0.01f);
            float peak = 0f;
            for (int i = 0; i < 360; i++) { moose.Update(1f / 60, new float2(0, 0), 0f, 1f); peak = math.max(peak, moose.Height); }
            Assert.AreEqual(ActorState.Dead, moose.State, "it does not get up");
            Assert.IsTrue(moose.Resting);
            Assert.AreEqual(1f, moose.FallPhase);
            Assert.AreEqual(0f, moose.Height);
            Assert.That(peak, Is.InRange(0.2f, 0.6f), "a short hop, not a flight");
            Assert.That(moose.Pos.y - 500f, Is.InRange(8f, 20f), "thrown ahead along the car's travel");
            Assert.Less(moose.Pos.x, -2f, "struck by the car's left half: thrown out to the left");
            var at = moose.Pos;
            for (int i = 0; i < 6000; i++) moose.Update(1f / 60, new float2(0, 0), 0f, 1f);
            Assert.AreEqual(at, moose.Pos, "lies there");
            Assert.AreEqual(ActorState.Dead, moose.State);
        }

        [Test]
        public void TheThrowGrowsWithSpeedAndShrinksWithMass()
        {
            float Throw(CrossingActor a, float kmh) => math.distance(Strike(a, kmh).Pos, new float2(0, 500));
            float moose30 = Throw(Make(ActorMove.WalkAndStand), 30f), moose60 = Throw(Make(ActorMove.WalkAndStand), 60f), moose100 = Throw(Make(ActorMove.WalkAndStand), 100f);
            float muskox60 = Throw(Muskox(ActorMove.WalkAndStand, 0), 60f);
            Assert.Greater(moose60, moose30 * 2f, "faster: much further");
            Assert.Greater(moose100, moose60);
            Assert.Greater(muskox60, moose60, "a 380 kg muskox flies further than a 500 kg moose");
            Assert.Less(moose100, 25f, "capped: not a cartoon");
            Assert.AreNotEqual(ActorState.Dead, Strike(Make(ActorMove.WalkAndStand), 14f).State, "14 km/h does not kill");
            Assert.AreEqual(ActorState.Dead, Strike(Make(ActorMove.WalkAndStand), 16f).State);
        }

        [Test]
        public void ItFallsOntoTheSideItIsThrownTo()
        {
            // Facing east, struck by a car going north: thrown to its left, lands on its left side (+1); facing west: right (−1).
            Assert.AreEqual(1f, Strike(Make(ActorMove.WalkAndStand), 70f).FallSide);
            var west = Make(ActorMove.WalkAndStand);
            west.Pos = new float2(0, 500); west.Heading = -math.PI / 2;
            west.Update(1f / 60, new float2(0, 498.5f), 20f, 1f, new float2(0, 20f));
            Assert.AreEqual(-1f, west.FallSide);
        }

        [Test]
        public void TheBodyBumpsACarDrivingIntoItOncePerPass()
        {
            var moose = Strike(Make(ActorMove.WalkAndStand), 70f);
            var body = moose.Pos;
            int bumps = 0;
            void Drive(float speed)
            {
                for (float y = body.y - 20f; y < body.y + 20f; y += speed / 60f)
                {
                    moose.Update(1f / 60, new float2(body.x, y), speed, 1f, new float2(0, speed));
                    if (moose.Bumped) bumps++;
                }
            }
            Drive(15f);
            Assert.AreEqual(1, bumps, "one bump driving over it");
            Drive(15f);
            Assert.AreEqual(2, bumps, "and one more on the next pass");
            Drive(1.5f);
            Assert.AreEqual(2, bumps, "crawling over it is no bump");
            Assert.AreEqual(ActorState.Dead, moose.State);
        }

        static CrossingActor Muskox(ActorMove move, int member, float herd = 40f, float delay = 0f)
        {
            var plan = new SpawnPlan { Kind = ActorKind.Muskox, S = 500, Side = 1, Herd = herd, Offset = herd + (member % 2 == 0 ? 5f : -5f), Along = member * 3f - 6f, Member = member,
                SpeedFactor = 1, Move = move, Trigger = 150, Delay = delay, StandTime = 10, Facing = 1f };
            return new CrossingActor(ActorSpec.Muskox, plan, Road);
        }

        [Test]
        public void AGrazingHerdBunchesUpFacesTheCarAndFleesAFastOne()
        {
            var herd = Enumerable.Range(0, 5).Select(m => Muskox(ActorMove.Graze, m)).ToList();
            Assert.IsTrue(herd.TrueForAll(a => a.Grazing), "grazing until alerted");
            var car = new float2(0, 400);
            for (int i = 0; i < 1200; i++) foreach (var a in herd) a.Update(1f / 60, car, 0f, 1f);
            var centre = new float2(-(3f + 40f), 500);
            foreach (var a in herd)
            {
                Assert.AreEqual(ActorState.Graze, a.State);
                Assert.Less(math.distance(a.Pos, centre), 4f, "bunched round the herd's centre");
                float toCar = math.atan2(car.x - a.Pos.x, car.y - a.Pos.y);
                Assert.Less(math.abs(math.atan2(math.sin(a.Heading - toCar), math.cos(a.Heading - toCar))), 0.05f, "faces the car");
            }
            float before = herd[0].Pos.x;
            var fast = new float2(centre.x + 20f, 500);
            for (int i = 0; i < 180; i++) herd[0].Update(1f / 60, fast, 20f, 1f);
            Assert.Less(herd[0].Pos.x, before - 10f, "galloped away from the road");
            Assert.AreEqual(0f, herd[0].Height, "a muskox does not leap");
        }

        [Test]
        public void ACrossingHerdGoesOneAfterAnother()
        {
            var first = Muskox(ActorMove.Walk, 0, 15f, 0f);
            var third = Muskox(ActorMove.Walk, 2, 15f, 2.5f);
            for (int i = 0; i < 60; i++) { first.Update(1f / 60, new float2(0, 420), 0f, 1f); third.Update(1f / 60, new float2(0, 420), 0f, 1f); }
            Assert.AreEqual(ActorState.Cross, first.State);
            Assert.AreEqual(ActorState.Idle, third.State, "still waiting its turn");
            for (int i = 0; i < 3000 && third.State != ActorState.Done; i++) third.Update(1f / 60, new float2(0, 420), 0f, 1f);
            Assert.AreEqual(ActorState.Done, third.State);
            Assert.Greater(third.Pos.x, 3f, "crossed to the far side");
        }
    }

    public class AnimalGaitTests
    {
        static float Lowest(AnimalRig rig, in AnimalPose p, out int nearGround)
        {
            float low = float.MaxValue; nearGround = 0;
            for (int leg = 0; leg < 4; leg++) { float y = rig.Foot(p, leg).y; low = math.min(low, y); if (y < 0.08f) nearGround++; }
            return low;
        }

        [TestCase(ActorKind.Moose, 1.6f)]
        [TestCase(ActorKind.Muskox, 1.1f)]
        public void WalkingFeetStayNearTheGround(ActorKind kind, float speed)
        {
            var rig = AnimalRig.For(kind);
            var gait = AnimalGait.For(kind);
            var lifted = new bool[4];
            for (int i = 0; i < 300; i++)
            {
                var p = gait.Step(1f / 60, speed, 0f, -1f);
                float low = Lowest(rig, p, out int near);
                Assert.AreEqual(0f, low, 1e-4f, "the lowest hoof is on the ground");
                Assert.GreaterOrEqual(near, 2, "at least two hooves on or near the ground");
                for (int leg = 0; leg < 4; leg++)
                {
                    float y = rig.Foot(p, leg).y;
                    Assert.Less(y, 0.4f, "a step, not a kick");
                    if (y > 0.04f) lifted[leg] = true;
                }
                Assert.That(p.Lift, Is.InRange(-0.15f, 0.02f), "the body bobs a little, never floats");
            }
            for (int leg = 0; leg < 4; leg++) Assert.IsTrue(lifted[leg], $"leg {leg} lifts its hoof");
        }

        [Test]
        public void StandingOnAllFourAndWatchingTheCar()
        {
            var rig = AnimalRig.Moose;
            var gait = AnimalGait.For(ActorKind.Moose);
            AnimalPose p = default;
            for (int i = 0; i < 240; i++) p = gait.Step(1f / 60, 0f, 0f, -1f, 0.8f);
            for (int leg = 0; leg < 4; leg++) Assert.AreEqual(0f, rig.Foot(p, leg).y, 0.01f);
            Assert.AreEqual(0.8f, p.NeckYaw + p.HeadYaw, 0.05f, "the head turns to the car");
        }

        [Test]
        public void AGrazingMuskoxHasItsMuzzleInTheGrass()
        {
            var rig = AnimalRig.Muskox;
            var gait = AnimalGait.For(ActorKind.Muskox);
            AnimalPose p = default;
            for (int i = 0; i < 240; i++) p = gait.Step(1f / 60, 0f, 0f, -1f, 0f, true);
            Assert.Less(rig.HeadPoint(p, new float3(0f, 0.46f, 1.32f)).y, 0.25f, "muzzle down at the grass");
            for (int leg = 0; leg < 4; leg++) Assert.AreEqual(0f, rig.Foot(p, leg).y, 0.01f);
        }

        [TestCase(ActorKind.Moose, 1f)]
        [TestCase(ActorKind.Moose, -1f)]
        [TestCase(ActorKind.Muskox, 1f)]
        public void ADeadAnimalLiesOnItsSideWithItsHeadOnTheGround(ActorKind kind, float side)
        {
            var rig = AnimalRig.For(kind);
            var gait = AnimalGait.For(kind);
            AnimalPose p = default;
            for (int i = 0; i < 30; i++) p = gait.Step(1f / 60, 0f, 0f, -1f);   // standing
            float minFeet = float.MaxValue;
            for (int i = 0; i <= 42; i++)                                          // the fall, 0.7 s
            {
                p = gait.Step(1f / 60, 0f, 0f, -1f, 0f, false, i / 42f, side);
                for (int leg = 0; leg < 4; leg++) minFeet = math.min(minFeet, rig.Foot(p, leg).y);
                Assert.GreaterOrEqual(rig.BodyPivot.y + p.Lift, rig.SideRest - 1e-3f, "the body never sinks into the ground");
            }
            for (int i = 0; i < 120; i++) p = gait.Step(1f / 60, 0f, 0f, -1f, 0f, false, 1f, side);
            Assert.GreaterOrEqual(minFeet, -1e-3f, "no hoof through the ground while falling");
            Assert.AreEqual(side * math.PI / 2, p.Roll, 1e-4f, "on its side");
            Assert.AreEqual(rig.SideRest, rig.BodyPivot.y + p.Lift, 1e-3f, "resting on its flank");
            for (int leg = 0; leg < 4; leg++) Assert.That(rig.Foot(p, leg).y, Is.InRange(0f, 1f), "legs out to the side, limp");
            float head = rig.HeadPoint(p, rig.NeckPivot + new float3(0f, -0.05f, kind == ActorKind.Moose ? 0.8f : 0.6f)).y;
            Assert.That(head, Is.InRange(0.03f, 0.3f), "the head down on the ground");
        }

        [Test]
        public void InALeapTheHoovesClearTheGroundByTheLeapHeight()
        {
            var plan = new SpawnPlan { Kind = ActorKind.Moose, S = 500, Side = 1, Offset = 6, SpeedFactor = 1, Move = ActorMove.LeapAndStand, Trigger = 100, StandTime = 4 };
            var moose = new CrossingActor(ActorSpec.Moose, plan, new RoadPoint(new float2(0, 500), 0f, 3f));
            var rig = AnimalRig.Moose;
            var gait = AnimalGait.For(ActorKind.Moose);
            float peak = 0;
            for (int i = 0; i < 600 && moose.State != ActorState.Stand; i++)
            {
                moose.Update(1f / 60, new float2(0, 420), 0f, 1f);
                var p = gait.Step(1f / 60, moose.Speed, moose.Height, moose.LeapPhase);
                float low = Lowest(rig, p, out _);
                Assert.AreEqual(moose.Height, low, 1e-3f);
                peak = math.max(peak, low);
            }
            Assert.Greater(peak, 1f, "clears the ditch");
            Assert.AreEqual(ActorState.Stand, moose.State);
            Assert.AreEqual(0f, Lowest(rig, gait.Step(1f / 60, moose.Speed, moose.Height, moose.LeapPhase), out _), 1e-3f, "landed");
        }
    }

    public class AnimalMeshTests
    {
        static (float minY, float maxY, float withers, float rump, float head) Measure(UnityEngine.Mesh mesh)
        {
            var v = mesh.vertices; var w = mesh.boneWeights;
            float minY = float.MaxValue, maxY = 0, withers = 0, rump = 0, head = 0;
            for (int i = 0; i < v.Length; i++)
            {
                minY = math.min(minY, v[i].y); maxY = math.max(maxY, v[i].y);
                bool body = w[i].boneIndex0 == 0 && w[i].weight0 > 0.999f;
                if (body && v[i].z > 0.2f) withers = math.max(withers, v[i].y);
                if (body && v[i].z < -0.6f) rump = math.max(rump, v[i].y);
                if (w[i].boneIndex0 == AnimalRig.Head && w[i].weight0 > 0.999f && v[i].z > 1.45f && math.abs(v[i].x) < 0.2f) head = math.max(head, v[i].y);
            }
            return (minY, maxY, withers, rump, head);
        }

        [Test]
        public void TheMooseHasAMooseSilhouette()
        {
            foreach (bool bull in new[] { false, true })
            {
                var mesh = AnimalLooks.Build(ActorKind.Moose, bull, false, AnimalLooks.AntlersOf(ActorKind.Moose, bull, 9), 0);
                int tris = mesh.triangles.Length / 3;
                Assert.That(tris, Is.InRange(1500, 4300), "smooth but cheap");
                Assert.AreEqual(mesh.vertexCount, mesh.boneWeights.Length);
                Assert.AreEqual(AnimalRig.Bones, mesh.bindposes.Length);
                var m = Measure(mesh);
                Assert.AreEqual(0f, m.minY, 0.015f, "hooves on the ground");
                Assert.AreEqual(2.0f, m.withers, 0.1f, "about 2 m at the withers");
                Assert.Greater(m.withers - m.rump, 0.15f, "the hump clearly above the rump");
                Assert.Less(m.head, m.withers - 0.1f, "the head carried below the withers");
                if (bull) Assert.Greater(m.maxY, 2.2f, "antlers"); else Assert.Less(m.maxY, 2.1f, "no antlers");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }

        [Test]
        public void TheMuskoxIsLowAndShaggy()
        {
            foreach (bool bull in new[] { false, true })
            {
                var mesh = AnimalLooks.Build(ActorKind.Muskox, bull, false, Antlers.None, 0);
                int tris = mesh.triangles.Length / 3;
                Assert.That(tris, Is.InRange(1000, 4300));
                Assert.AreEqual(mesh.vertexCount, mesh.boneWeights.Length);
                var m = Measure(mesh);
                Assert.AreEqual(0f, m.minY, 0.015f, "hooves on the ground");
                Assert.AreEqual(1.45f, m.withers, 0.1f, "about 1.4 m at the shoulder (hair to 1.5)");
                // The skirt: body vertices hang to ~0.3 m.
                var v = mesh.vertices; var w = mesh.boneWeights;
                float hem = float.MaxValue;
                for (int i = 0; i < v.Length; i++) if (w[i].boneIndex0 == 0 && w[i].weight0 > 0.999f && math.abs(v[i].z) < 0.5f) hem = math.min(hem, v[i].y);
                Assert.That(hem, Is.InRange(0.2f, 0.4f), "the hair skirt hangs to the lower legs");
                UnityEngine.Object.DestroyImmediate(mesh);
            }
        }
    }

    public class ActorManagerTests
    {
        [Test]
        public void SpawnsAheadRetiresBehindAndReportsHits()
        {
            var mgr = new ActorManager(s => new RoadPoint(new float2(0, s), 0f, 3f));
            int spawned = 0, retired = 0, hits = 0;
            mgr.Spawned += _ => spawned++;
            mgr.Retired += _ => retired++;
            mgr.Hit += h => { hits++; Assert.AreEqual(ActorKind.Moose, h.Kind); Assert.AreEqual(500f, h.Mass); };
            mgr.AddPlans(new[] { new SpawnPlan { Kind = ActorKind.Moose, S = 1000, Side = 1, Offset = 2, SpeedFactor = 1, Trigger = 100 } });
            mgr.Update(1f / 60, 0, new float2(0, 0), 20, 1);
            Assert.AreEqual(0, spawned, "1000 m ahead is beyond SpawnAhead");
            mgr.Update(1f / 60, 700, new float2(0, 700), 20, 1);
            Assert.AreEqual(1, spawned);
            var a = mgr.Live[0];
            a.Pos = new float2(0, 1000);
            mgr.Update(1f / 60, 1000, new float2(0, 1000), 20, 1);
            Assert.AreEqual(1, hits);
            mgr.Update(1f / 60, 1200, new float2(0, 1200), 20, 1);
            Assert.AreEqual(0, retired, "a dead moose stays on the road behind the car");
            mgr.Update(1f / 60, 1000 + ActorManager.DeadKeepBehind + 10, new float2(0, 2600), 20, 1);
            Assert.AreEqual(1, retired);
            Assert.AreEqual(0, mgr.Live.Count);
        }

        [Test]
        public void AFatalHitScattersTheHerdAndTheBodyReportsBumps()
        {
            var mgr = new ActorManager(s => new RoadPoint(new float2(0, s), 0f, 3f));
            var plans = new List<SpawnPlan> { new SpawnPlan { Kind = ActorKind.Muskox, S = 500, Side = 1, Offset = -3, SpeedFactor = 1, Move = ActorMove.WalkAndStand, Trigger = 400, StandTime = 600, Bull = true } };
            for (int m = 1; m <= 4; m++)
                plans.Add(new SpawnPlan { Kind = ActorKind.Muskox, S = 500, Side = 1, Herd = 16, Member = m, Offset = 12 + 3 * m, Along = m * 4 - 10, SpeedFactor = 1, Move = ActorMove.Graze, Trigger = 200, Facing = m });
            mgr.AddPlans(plans);
            ActorHit? hit = null; int bumps = 0;
            mgr.Hit += h => hit = h;
            mgr.Bump += _ => bumps++;
            mgr.Update(1f / 60, 300, new float2(0, 300), 0, 1);
            for (int i = 0; i < 600; i++) mgr.Update(1f / 60, 300, new float2(0, 300), 0, 1);   // the herd bunches up, the bull stands in the road
            var bull = mgr.Live.First(a => a.Plan.Member == 0);
            var herd = mgr.Live.Where(a => a != bull).ToList();
            var hitAt = bull.Pos;
            var before = herd.Select(a => math.distance(a.Pos, hitAt)).ToList();
            // Strike the bull at 70 km/h from the south.
            float v = 70f / 3.6f;
            mgr.Update(1f / 60, bull.Pos.y - 1.5f, bull.Pos - new float2(0, 1.5f), v, 1, new float2(0, v));
            Assert.IsTrue(hit.HasValue && hit.Value.Fatal && hit.Value.Actor == bull);
            Assert.AreEqual(ActorState.Dead, bull.State);
            for (int i = 0; i < 180; i++) mgr.Update(1f / 60, 300, new float2(0, 300), 0, 1);
            for (int k = 0; k < herd.Count; k++)
                Assert.Greater(math.distance(herd[k].Pos, hitAt), before[k] + 8f, $"member {herd[k].Plan.Member} gallops away");
            // Drive over the body.
            var body = bull.Pos;
            for (float y = body.y - 15f; y < body.y + 15f; y += 0.25f) mgr.Update(1f / 60, y, new float2(body.x, y), 15f, 1, new float2(0, 15f));
            Assert.AreEqual(1, bumps);
        }
    }
}
