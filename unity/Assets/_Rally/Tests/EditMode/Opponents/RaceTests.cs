using Rally.Core;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Gameplay;
using Rally.Net;
using Rally.Opponents;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using static Rally.Tests.Edit.Opponents.OpponentRoads;

namespace Rally.Tests.Edit.Opponents
{
    /// <summary>
    /// Mode A RACE, slice 1 (tasks/plan_20261218_ai_opponents.md §9 P1): the roster and its seeded pick, the grid with the player last,
    /// following on a narrow road without passing or touching, passing a slower car on a wide road without touching it, and a field
    /// of cars racing the bends course from the grid with no AI–AI overlap. Physics at a fixed 60 Hz (exactly repeatable).
    /// </summary>
    public class RaceTests
    {
        const float Dt = 1f / 60f;

        [Test]
        public void TheRosterHasTwelveDistinctCharactersAndTheSeedPicksTheSameField()
        {
            Assert.AreEqual(12, Roster.All.Length);
            var names = new HashSet<string>();
            foreach (var c in Roster.All) Assert.IsTrue(names.Add(c.Name), c.Name);
            var a = Roster.Pick(0xC0FFEEul, 5);
            CollectionAssert.AreEqual(a, Roster.Pick(0xC0FFEEul, 5), "same seed, same field and order");
            CollectionAssert.AllItemsAreUnique(a);
            Assert.AreEqual(5, a.Length);
            bool differs = false;
            for (ulong s = 1; s < 6 && !differs; s++) differs |= !System.Linq.Enumerable.SequenceEqual(Roster.Pick(s, 5), a);
            Assert.IsTrue(differs, "other seeds give other fields");
            Assert.AreEqual(12, Roster.Pick(1, 40).Length, "never more than the roster");
            Assert.AreEqual(Skill.Hard, Roster.ParseSkill("HARD"));
            Assert.AreEqual(Skill.Normal, Roster.ParseSkill("x"));
            Assert.Less(Roster.GripUse(Skill.Easy, 1f), Roster.GripUse(Skill.Hard, 0f));
        }

        static CarBox Box(OpponentCar c)
        {
            var b = c.Spec.BodySize;
            return new CarBox(c.State.Pos.xz + CarSim.Forward(c.State.Yaw) * c.Spec.BodyZ, c.State.Yaw, b.x, b.z);
        }

        [Test]
        public void TheGridPutsEveryAICarAheadOfThePlayerWithoutOverlap([Values(2.25f, 4f)] float half)
        {
            var road = Make("straight", Course((800f, 0f)), half, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 42ul, 7, Skill.Normal);
            const float playerS = 60f;
            race.PlaceGrid(playerS, road.Ground, _ => true);
            for (int i = 0; i < race.Cars.Length; i++)
            {
                Assert.GreaterOrEqual(race.Cars[i].S, playerS + StartGrid.Gap - 0.01f, $"car {i} is ahead of the player");
                for (int j = i + 1; j < race.Cars.Length; j++)
                {
                    Assert.IsFalse(CarContact.Overlap(Box(race.Cars[i]), Box(race.Cars[j]), out _, out _), $"cars {i} and {j} overlap on the grid");
                    Assert.Greater(race.Cars[i].S, race.Cars[j].S - 0.01f, "pole first");
                }
            }
            Assert.AreEqual(8, race.PlaceOf(playerS), "the player starts last");
        }

        /// <summary>A closed level crossing (owner: trains): the car stands before its stop line, near the player and far off, and drives on when it opens; one too near when the lamps begin goes on.</summary>
        [Test]
        public void AClosedCrossingStopsTheField([Values] bool physics)
        {
            var road = Make("straight", Course((1600f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 3ul, 3, Skill.Hard); race.PlaceGrid(20f, road.Ground, _ => physics);
            float line = race.Cars[0].S + 500f; race.Stops.Add((line, true));
            for (int f = 0; f < 60 * 40; f++) { race.Step(Dt, road.Ground, road.Route, default, false, _ => physics, false); foreach (var c in race.Cars) Assert.Less(c.S + 0.5f * c.Spec.BodySize.z, line, "over the line"); }
            float first = float.MinValue; foreach (var c in race.Cars) { first = math.max(first, c.S); Assert.Less(c.Speed, 0.5f, "stands"); Assert.AreEqual(0, c.Recoveries, "waiting is not being stuck"); }
            Assert.Greater(first, line - 12f, "waits at the line, not far before it");
            race.Stops.Clear(); for (int f = 0; f < 60 * 12; f++) race.Step(Dt, road.Ground, road.Route, default, false, _ => physics, false);
            foreach (var c in race.Cars) Assert.Greater(c.S, line, "drives on");
            // the lamps begin 15 m before a fast car: it drives on; 200 m before, it stops
            var me = race.Cars[0]; float v = me.Speed; Assert.Greater(v, 20f);
            me.Driver.SpeedCap = float.PositiveInfinity; RaceTraffic.StopAt(me, me.S + 15f, false); Assert.AreEqual(float.PositiveInfinity, me.Driver.SpeedCap); RaceTraffic.StopAt(me, me.S + 15f, true); Assert.Less(me.Driver.SpeedCap, v);
        }

        /// <summary>One AI car behind a slower scripted car on the centre of a straight: the closest gap, whether it got by, and whether they touched.</summary>
        static (float minGap, bool passed, bool touched) BehindASlowCar(float half, bool learner = false)
        {
            var road = Make("straight", Course((1600f, 0f)), half, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 3ul, 1, Skill.Normal) { LearnerPlayer = learner };
            race.PlaceGrid(20f, road.Ground, _ => true);
            var me = race.Cars[0];
            float slowS = me.S + 60f, slow = 12f;
            float minGap = float.MaxValue; bool touched = false;
            for (float t = 0f; t < 120f && slowS < road.Route.Length - 100f; t += Dt)
            {
                var player = new RaceCar { S = slowS, Lat = 0f, Speed = slow, HalfLength = 2.1f, HalfWidth = 0.9f };
                race.Step(Dt, road.Ground, road.Route, player, true, _ => true, false);
                slowS += slow * Dt;
                var a = RaceCar.Of(me);
                float ds = math.abs(a.S - player.S) - a.HalfLength - player.HalfLength;
                float dl = math.abs(a.Lat - player.Lat) - a.HalfWidth - player.HalfWidth;
                if (ds < 0f && dl < 0f) touched = true;
                if (a.S < player.S) minGap = math.min(minGap, ds);
            }
            return (minGap, me.S > slowS + 10f, touched);
        }

        /// <summary>Owner 26 Dec 2026: "In the hard skill level against opponents, they should not be restricted". No speed limit was ever set, but HARD held back.</summary>
        [Test]
        public void HardRacesFastCarsWithTheFastestOnPoleAndStaysOnTheRoad()
        {
            for (ulong seed = 1; seed < 40; seed++)
            {
                var who = Roster.Pick(seed, 5, Skill.Hard);
                CollectionAssert.AllItemsAreUnique(who); Assert.AreEqual(5, who.Length);
                foreach (int i in who) Assert.GreaterOrEqual(SpeedProfile.TopSpeed(CarSpec.For(Roster.All[i].Car)), Roster.FastCar, Roster.All[i].Name);
                CollectionAssert.AreEqual(Roster.Pick(seed, 5), Roster.Pick(seed, 5, Skill.Normal));
            }
            float Time(Skill s) { var r = Real("pass"); var car = Setup(r, CarKind.Carrera, WinterRoad.Bare, Tyres.Summer, Roster.GripUse(s, 0.75f)); car.Path.Attack = Roster.AttackOf(s); car.Place(0f, r.Ground, true); float t = 0f; for (; t < 600f && !car.Finished; t += Dt) car.Step(Dt, r.Ground, r.Route, true, false); Assert.AreEqual(0f, car.OffroadMetres, 0.5f, s.ToString()); return t; }
            Assert.Less(Time(Skill.Hard), 0.96f * Time(Skill.Normal));
        }

        /// <summary>A bridge 12 m over a valley that the stage line's own height follows down (Fetsund bru, owner 26 Dec 2026: "the team racing cars dissapear under the bridge level").</summary>
        sealed class BridgeGround : IGround, ILayeredGround
        {
            public float ReferenceY { get; set; } = float.NaN;
            public static float Valley(float z) => 100f - (z > 200f && z < 700f ? 12f : 0f);
            public static bool Deck(float z) => z > 180f && z < 720f;
            public float HeightAt(float2 p) => Deck(p.y) && (float.IsNaN(ReferenceY) || ReferenceY >= 99f) ? 100f : Valley(p.y);
            public Surface SurfaceAt(float2 p) => Surface.Asphalt;
            public WaterSample WaterAt(float2 p) => WaterSample.Dry;
            public bool Loaded = true;
            public bool IsLoaded(float2 p) => Loaded;
            public bool TunnelAt(float2 p, out TunnelSpot spot) { spot = default; return false; }
        }

        [Test]
        public void OpponentsStayOnABridge([Values(true, false)] bool physics, [Values(true, false)] bool roadsLate)
        {
            var road = Make("bridge", Course((1000f, 0f)), 3.5f, i => BridgeGround.Valley(i * 5f), _ => Surface.Asphalt);
            for (int i = 0; i < road.Route.Samples.Length; i++) { ref var s = ref road.Route.Samples[i]; s.RoadY = s.Y = BridgeGround.Valley((float)s.S); }
            var ground = new BridgeGround(); var car = Setup(road, CarKind.Carrera, WinterRoad.Bare, Tyres.Summer, 0.95f);
            bool roads = !roadsLate;
            car.Path.LevelAt = (c, dir, near) => { if (!roads) return float.NaN; float best = float.NaN; double least = double.MaxValue;
                if (BridgeGround.Deck(c.y)) GameController.TakeLevel(new RoadHit { Distance = 0.5, Half = 3.5f, Tangent = new double2(0, 1), RoadY = 100f }, dir, near, ref best, ref least);
                GameController.TakeLevel(new RoadHit { Distance = 0.2, Half = 3.5f, Tangent = new double2(1, 0), RoadY = 88f }, dir, near, ref best, ref least);   // a road crossing under it
                return best; };
            car.Place(60f, ground, physics); float low = 200f;
            for (int f = 0; f < 60 * 60 && car.S < 900f; f++) { if (car.S > 120f) roads = true; car.Step(1f / 60f, ground, road.Route, physics && car.S < 400f, false); if (car.S > 185f && car.S < 715f) low = math.min(low, car.State.Pos.y); }
            Assert.Greater(car.S, 890f); Assert.Greater(low, 99.5f, $"lowest on the bridge {low:0.0} m, the deck is at 100");
        }

        [Test]
        public void ASlowDeviceDoesNotSlowTheField()
        {
            float At(float fps) { var road = Synthetic("bends", 3.5f, Rally.Core.Surface.Asphalt); var race = new OpponentRace(road.Route, 7ul, 1, Skill.Hard); race.PlaceGrid(40f, road.Ground, _ => true); for (float t = 0f; t < 20f; t += 1f / fps) race.Frame(1f / fps, road.Ground, road.Route, default, false, _ => true, false); return race.Cars[0].S; }
            Assert.AreEqual(At(60f), At(12f), 0.04f * At(60f), "metres driven in 20 s");
        }

        [Test]
        public void OnANarrowRoadItFollowsAtAHeadwayAndNeverPasses()
        {
            var (minGap, passed, touched) = BehindASlowCar(2.25f);
            Assert.IsFalse(touched, "it ran into the car ahead");
            Assert.IsFalse(passed, "it passed on a one-lane road");
            Assert.Greater(minGap, 1f, "following gap");
            Assert.Less(minGap, 20f, "it caught up and followed close");
        }

        [Test]
        public void OnAWideRoadItPassesTheSlowerCarWithoutTouchingIt()
        {
            var (_, passed, touched) = BehindASlowCar(4.5f);
            Assert.IsTrue(passed, "it stayed behind on a wide straight");
            Assert.IsFalse(touched, "it touched the car it passed");
        }

        [Test]
        public void AFieldRacesTheBendsCourseFromTheGridWithoutAIOverlap()
        {
            var road = Synthetic("bends", 3.5f, Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 0xBEEFul, 4, Skill.Easy);
            race.PlaceGrid(40f, road.Ground, _ => true);
            int overlaps = 0; bool all = false;
            var offroad = new float[race.Cars.Length];
            var places = new int[race.Cars.Length]; int passes = 0;   // up to the line (past it the stage line ends: the car brakes off its end)
            for (float t = 0f; t < 400f && !all; t += Dt)
            {
                race.Step(Dt, road.Ground, road.Route, default, false, _ => true, t < 2f);
                all = true;
                for (int i = 0; i < race.Cars.Length; i++)
                {
                    if (!race.Cars[i].Finished) offroad[i] = race.Cars[i].OffroadMetres;
                    all &= race.Cars[i].Finished;
                    int place = race.PlaceOf(race.Cars[i].S, i);
                    if (t > 0f && place != places[i]) passes++;
                    places[i] = place;
                    for (int j = i + 1; j < race.Cars.Length; j++)
                        if (!race.Cars[i].Finished && !race.Cars[j].Finished && CarContact.Overlap(Box(race.Cars[i]), Box(race.Cars[j]), out _, out _)) overlaps++;
                }
            }
            Assert.IsTrue(all, "every car finished");
            Assert.AreEqual(0, overlaps, "frames with two AI cars overlapping");
            foreach (var m in offroad) Assert.AreEqual(0f, m, 0.5f, "off-road metres");
            TestContext.WriteLine($"order changes (passes) {passes}");
        }

        // ---- slice 2: contact and damage ----

        [Test]
        public void AContactPushesBothApartAndTheImpactConservesMomentum()
        {
            var a = new CarBox(new float2(0f, 0f), 0f, 1.8f, 4.2f);
            var b = new CarBox(new float2(0f, 3.9f), 0f, 1.8f, 4.2f);   // a's nose 0.3 m into b's tail
            Assert.IsTrue(OpponentContact.Resolve(a, new float2(0f, 30f), 1300f, b, new float2(0f, 20f), 1100f, true, out var hit));
            Assert.IsTrue(hit.New);
            Assert.Less(hit.PushA.y, 0f, "a goes back"); Assert.Greater(hit.PushB.y, 0f, "b goes forward");
            Assert.Less(hit.DvA.y, 0f); Assert.Greater(hit.DvB.y, 0f);
            Assert.AreEqual(0f, math.length(hit.DvA * 1300f + hit.DvB * 1100f), 1e-2f, "momentum");
            Assert.AreEqual(10f, hit.Closing, 1e-3f);
            Assert.IsTrue(OpponentContact.Resolve(a, new float2(0f, 30f), 1300f, b, new float2(0f, 20f), 1100f, false, out var still));
            Assert.IsFalse(still.New, "a lasting contact is no second impact");
            Assert.IsFalse(OpponentContact.Resolve(a, default, 1300f, new CarBox(new float2(0f, 4.5f), 0f, 1.8f, 4.2f), default, 1100f, true, out _), "apart");
        }

        /// <summary>A cyclist at the right edge and a walker coming at the cars on it (owner 2026-12-25): the AI drivers never touch them and get by where the road is wide enough.</summary>
        [Test]
        public void AIDriversPassTheOddCyclistAndWalker([Values(3f, 4f)] float half, [Values(true, false)] bool physics)
        {
            var road = Make("straight", Course((900f, 0f)), half, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 9ul, 3, Skill.Hard);
            race.PlaceGrid(40f, road.Ground, _ => physics);
            var player = new RaceCar { S = 20f, HalfLength = 2f, HalfWidth = 0.9f };
            race.PeopleCount = 2;
            float cyc = 250f, walk = 520f, near = 99f;
            for (float t = 0f; t < 60f && race.Cars.Any(c => c.S < 700f); t += Dt)
            {
                cyc += RoadPersonCycle * Dt; walk -= 1.4f * Dt;
                race.People[0] = new RaceCar { S = cyc, Lat = half - 0.5f, Speed = RoadPersonCycle, HalfLength = 0.9f, HalfWidth = 0.3f };
                race.People[1] = new RaceCar { S = walk, Lat = half + 0.3f, Speed = -1.4f, HalfLength = 0.25f, HalfWidth = 0.3f };
                race.Step(Dt, road.Ground, road.Route, player, true, _ => physics, false);
                foreach (var c in race.Cars)
                    for (int k = 0; k < 2; k++)
                    {
                        var a = RaceCar.Of(c); var p = race.People[k];
                        if (math.abs(a.S - p.S) < a.HalfLength + p.HalfLength) near = math.min(near, math.abs(a.Lat - p.Lat) - a.HalfWidth - p.HalfWidth);
                    }
            }
            TestContext.WriteLine($"half {half} physics {physics}: nearest {near:0.00} m, cars at {string.Join(", ", race.Cars.Select(c => c.S.ToString("0")))} m");
            Assert.Greater(near, 0f, "nobody is touched");
            Assert.IsTrue(race.Cars.All(c => c.S > 700f), "all of them got by");
        }
        const float RoadPersonCycle = 5f;

        [Test]
        public void TwoAICarsThatTouchBothTakeTheImpactAndTheDamageOnce()
        {
            var road = Make("straight", Course((600f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 9ul, 2, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => true);
            var front = race.Cars[0]; var back = race.Cars[1];
            // The back car right into the front one's tail at 15 m/s more.
            back.State.Pos = front.State.Pos - new float3(0f, 0f, 4f); back.State.Yaw = front.State.Yaw;
            back.State.Vel = new float2(0f, 15f); back.State.VisualPos = back.State.Pos;
            CarSim.SyncBodyVelocity(ref back.State);
            var book = new ContactBook();
            race.Collide(book, 1.0);
            Assert.AreEqual(1, race.Contacts);
            Assert.Greater(front.State.Vel.y, 1f, "the front car is shoved");
            Assert.Less(back.State.Vel.y, 15f, "the back car loses speed");
            Assert.Greater(front.State.Damage.Total, 0f, "damage front");
            Assert.Greater(back.State.Damage.Total, 0f, "damage back");
            race.Collide(book, 1.05);
            Assert.AreEqual(1, race.Contacts, "the same contact is one impact");
        }

        [Test]
        public void AKinematicCarTakesAHitAlongTheLine()
        {
            var road = Make("straight", Course((600f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 9ul, 1, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => false);
            var c = race.Cars[0];
            Assert.IsFalse(c.Physics);
            c.KinSpeed = 20f;
            float extra = c.Driver.Extra;   // its grid slot's side
            c.TakeHit(new float2(0.3f, 0f), new float2(0f, -5f), new float2(0f, -1f), 5f, 600f, true);
            Assert.AreEqual(15f, c.KinSpeed, 1e-3f);
            Assert.AreEqual(extra + 0.3f, c.Driver.Extra, 1e-3f, "pushed right");
        }

        [Test]
        public void AWreckIsOutOfTheRaceAfterStandingStill()
        {
            var road = Make("straight", Course((800f, 0f)), 2.25f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 5ul, 2, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => true);
            race.Cars[0].State.Damage.Wrecked = true;
            float t = 0f;
            for (; t < 30f && !race.Cars[0].Out; t += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
            Assert.IsTrue(race.Cars[0].Dnf);
            Assert.IsTrue(race.Cars[0].Out, "taken off the road");
            Assert.Less(t, 10f);
            float s0 = race.Cars[1].S;
            for (float u = 0f; u < 10f; u += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
            Assert.Greater(race.Cars[1].S, s0 + 100f, "the other car drives on past the wreck's place");
        }

        /// <summary>A mountain road's hairpins and a town corner (long legs), and the stage line the game makes of it (simplified, corners cut).</summary>
        static (Road road, Rally.Track.StageRoute stage, RoadLine line) CutCorners()
        {
            var pts = Course((250f, 0f), (math.PI * 7f, -7f), (180f, 0f), (math.PI * 7f, 7f), (200f, 0f), (math.PI / 2f * 4f, 4f), (200f, 0f));
            var road = Make("hairpins", pts, 2.25f, null, _ => Rally.Core.Surface.Asphalt);
            var utm = new List<Utm33>();
            foreach (var p in pts) utm.Add(FloatingOrigin.ToUtm(p));
            var stage = Rally.Track.StageRoute.Make(utm, road.Ground);
            for (int i = 0; i < stage.Samples.Length; i++) { stage.Samples[i].Y = stage.Samples[i].RoadY = 100f; stage.Samples[i].HasRoadY = true; }
            return (road, stage, new RoadLine(utm));
        }

        [Test]
        public void ThePathFollowsTheRoadWhereTheStageLineCutsItsHairpins()
        {
            var (road, stage, line) = CutCorners();
            float cut = 0f;
            foreach (var s in stage.Samples) cut = math.max(cut, road.Route.Nearest(s.World, 40f).Distance);
            Assert.Greater(cut, 2.25f, "the stage line leaves the road");
            var path = new PathBuffer(stage) { Spec = CarSpec.For(CarKind.Carrera), Road = line };
            path.Reset(0f);
            float worst = 0f;
            for (float s = 0f; s <= stage.Length; s += 2.5f)
            {
                while (path.Advance(s)) { }
                worst = math.max(worst, road.Route.Nearest(path.At(s).Centre, 40f).Distance);
            }
            TestContext.WriteLine($"stage line up to {cut:0.0} m off the road, the path {worst:0.0} m");
            Assert.Less(worst, 1.6f, "the AI's centre line stays on the road");
        }

        [Test]
        public void ItDrivesTheRoadsHairpinsNotTheStageLinesCuts()
        {
            var (road, stage, line) = CutCorners();
            var c = new OpponentCar(CarKind.Carrera, stage);
            c.Path.Road = line; c.Path.Skill = 0.9f; c.Path.Tyres = Tyres.Summer;
            c.Path.HalfAt = _ => 2.25f; c.Path.SurfaceAt = road.Ground.SurfaceAt;
            c.Place(0f, road.Ground, true);
            float t = 0f;
            for (; t < 200f && !c.Finished; t += Dt) c.Step(Dt, road.Ground, stage, true, false);
            Assert.IsTrue(c.Finished);
            Assert.AreEqual(0f, c.OffroadMetres, 1f, "off the drawn road (m)");
            Assert.AreEqual(0f, c.StuckSeconds);
        }

        [Test]
        public void ATurnBackIsFoundAndAHairpinIsNot()
        {
            RoadLine Of(params float2[] p) { var u = new List<Utm33>(); foreach (var q in p) u.Add(FloatingOrigin.ToUtm(q)); return new RoadLine(u); }
            var (_, _, hairpins) = CutCorners();
            Assert.AreEqual(hairpins.Length, hairpins.FirstTurnBack(), 1e-6, "hairpins of R 7 m and a town corner of R 4 m are bends");
            Assert.AreEqual(300.0, Of(new float2(0, 0), new float2(0, 300), new float2(0, 10)).FirstTurnBack(), 0.1, "round in a dead end");
            Assert.AreEqual(300.0, Of(new float2(0, 0), new float2(0, 300), new float2(100, 200)).FirstTurnBack(), 0.1, "into a road behind (135 degrees)");
            var right = Of(new float2(0, 0), new float2(0, 300), new float2(100, 300));
            Assert.AreEqual(right.Length, right.FirstTurnBack(), 1e-6, "a right angle can be driven");
        }

        [Test]
        public void ThePlayerIsFollowedPastTheStartWhereTheStageComesBackToIt()
        {
            // A loop that runs along its own start road again (an endless stage in a town): the nearest point of the whole line jumped to
            // the second lap and the race was won after 10 s (browser 2026-12-22).
            var pts = Course((200f, 0f), (math.PI * 60f, 60f), (300f, 0f), (math.PI * 60f, 60f), (400f, 0f));
            var road = Make("loop", pts, 3f, null, _ => Rally.Core.Surface.Asphalt);
            var path = new PathBuffer(road.Route) { Spec = CarSpec.For(CarKind.Carrera) };
            float s = path.Follow(road.Route.SampleAtDistance(20f).XZ, float.NaN, 780f);
            Assert.AreEqual(20f, s, 1f, "the start, though another lap lies there too");
            for (float at = 20f; at < road.Route.Length - 5f; at += 0.5f)
            {
                s = path.Follow(road.Route.SampleAtDistance(at).XZ, s, 780f);
                Assert.AreEqual(at, s, 3f);
            }
            Assert.AreEqual(500f, path.Follow(road.Route.SampleAtDistance(500f).XZ, float.NaN, 498f), 3f, "a start part way");
        }

        [Test]
        public void TheRaceEndsBeforeTheRoadTurnsBack()
        {
            var road = Make("straight", Course((2000f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 5ul, 2, Skill.Normal) { Length = 1500f };
            race.PlaceGrid(40f, road.Ground, _ => true);
            Assert.AreEqual(1540f, race.FinishAt);
            race.RoadEnd = 900f;
            Assert.AreEqual(900f, race.FinishAt); Assert.AreEqual(900f, race.Cars[1].FinishAt);
        }

        [Test]
        public void ItStopsBehindACarStandingRoundTheRoad([Values(WinterRoad.Bare, WinterRoad.PackedSnow)] WinterRoad winter)
        {
            var road = Make("straight", Course((900f, 0f)), 2.25f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 3ul, 1, Skill.Hard);
            race.Cars[0].Path.Winter = winter;
            race.PlaceGrid(20f, road.Ground, _ => true);
            var me = race.Cars[0];
            float top = 0f, gap = float.MaxValue;
            for (float t = 0f; t < 60f; t += Dt)
            {
                race.Step(Dt, road.Ground, road.Route, new RaceCar { S = 600f, Lat = 0f, Speed = 0f, HalfLength = 2.1f, HalfWidth = 0.9f }, true, _ => true, false);
                top = math.max(top, me.Speed);
                var a = RaceCar.Of(me);
                gap = math.min(gap, 600f - 2.1f - a.S - a.HalfLength);
            }
            TestContext.WriteLine($"{winter}: top {top * 3.6f:0} km/h, stopped {gap:0.0} m behind");
            Assert.Greater(top, 15f);
            Assert.Greater(gap, 0.3f, "it ran into the standing car");
        }

        [Test]
        public void ItStaysOnANarrowGravelRoadOutOfABend([Values(25f, 40f, 60f, 100f)] float radius)
        {
            // The browser's spot (2026-12-22, Flekkefjord): half 1.6 m, gravel, full throttle out of a bend, 2.5 m off the centre.
            var road = Make("lane", Course((250f, 0f), (math.PI / 3f * radius, -radius), (15f, 0f), (math.PI / 3f * radius, radius), (300f, 0f)), 1.6f, null, _ => Rally.Core.Surface.Gravel);
            float worst = 0f, worstS = 0f, v = 0f;
            var run = Drive(road, CarKind.Carrera, skill: 0.9f, each: c =>
            {
                float lat = math.abs(RaceCar.Of(c).Lat);
                if (lat > worst) { worst = lat; worstS = c.S; v = c.Speed; }
            });
            TestContext.WriteLine($"R {radius}: {worst:0.00} m from the centre at {worstS:0} m, {v * 3.6f:0} km/h; off-road {run.OffroadMetres:0.0} m, {run.Time:0.0} s");
            Assert.IsTrue(run.Finished);
            Assert.Less(worst, 1.5f, "m from the centre");
            Assert.AreEqual(0f, run.OffroadMetres, 0.5f);
        }

        [Test]
        public void ARestartGivesARepairedFieldWithoutPenalties()
        {
            var road = Make("straight", Course((800f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 5ul, 2, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => true);
            race.Cars[0].State.Damage.Wrecked = true; race.Cars[0].State.Damage.Engine = 1f;
            race.Cars[1].RanRedLight();
            for (float t = 0f; t < 12f; t += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
            Assert.IsTrue(race.Cars[0].Out);
            race.PlaceGrid(40f, road.Ground, _ => true);   // RESTART
            Assert.IsFalse(race.Cars[0].Dnf, "repaired");
            Assert.IsFalse(race.Cars[0].Out, "back on the grid");
            Assert.AreEqual(0f, race.Cars[1].Penalty, "last run's red light does not count");
            Assert.AreEqual(0f, race.Clock);
        }

        [Test]
        public void PhonesAndTheQualityLadderLowerTheFieldsCost()
        {
            int far = (int)QualityFeature.FarTraffic;
            Assert.AreEqual((4, 600f), GameController.OpponentLimits(false, 0), "a desktop with everything on");
            Assert.AreEqual((4, 600f), GameController.OpponentLimits(false, far), "still on");
            Assert.AreEqual((1, 300f), GameController.OpponentLimits(false, far + 1), "far traffic off: one physics car, drawn to 300 m");
            Assert.AreEqual((1, 300f), GameController.OpponentLimits(true, 0), "a phone");
            Assert.AreEqual((1, 300f), GameController.OpponentLimits(true, QualityLadder.Steps));
            Assert.AreEqual(60f, GameController.ShadowMetres(false, 0)); Assert.AreEqual(25f, GameController.ShadowMetres(true, 0));
            Assert.AreEqual(25f, GameController.ShadowMetres(false, (int)QualityFeature.LongShadows + 1), "far shadows off");
        }

        // ---- slice 3: place and gaps ----

        [Test]
        public void TheGapIsTheTimeTheCarAheadWasWhereYouAreNow()
        {
            var splits = new RaceSplits(2);
            splits.Clear();
            float t = 0f;
            for (; t < 20f; t += 0.05f) { splits.Record(0, 100f + 20f * t, t); splits.Record(1, 60f + 20f * t, t); }   // 40 m = 2 s behind
            Assert.AreEqual(2f, splits.Gap(0, 100f + 20f * t, 60f + 20f * t, 20f, t), 0.06f);
            // Before the car ahead has been where the one behind is (the grid), distance over speed.
            var fresh = new RaceSplits(2); fresh.Clear();
            fresh.Record(0, 100f, 0f); fresh.Record(1, 60f, 0f);
            Assert.AreEqual(4f, fresh.Gap(0, 100f, 60f, 10f, 0f), 1e-3f);
        }

        [Test]
        public void ThePlaceCountsTheCarsAheadOnAScriptedOvertake()
        {
            var road = Make("straight", Course((900f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 11ul, 3, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => false);
            var (place, ahead, _, behind, _) = race.Around(40f, 0f);
            Assert.AreEqual(4, place, "last on the grid");
            Assert.AreEqual(2, ahead, "the car in the slot ahead is the last AI car");
            Assert.AreEqual(-1, behind);
            float mid = (race.Cars[1].S + race.Cars[2].S) * 0.5f;   // past the last AI car, behind the next
            (place, ahead, _, behind, _) = race.Around(mid, 10f);
            Assert.AreEqual(3, place);
            Assert.AreEqual(1, ahead); Assert.AreEqual(2, behind);
            (place, ahead, _, _, _) = race.Around(race.Cars[0].S + 5f, 10f);
            Assert.AreEqual(1, place, "past the pole car: leading");
            Assert.AreEqual(-1, ahead);
            Assert.AreEqual("P3/4", GameController.RacePlaceText(3, 4));
            Assert.AreEqual("NILS +1.8 s\nKARI -0.6 s", GameController.RaceGapsText("NILS", 1.84f, "KARI", 0.6f));
            Assert.AreEqual("KARI -0.6 s", GameController.RaceGapsText(null, 0f, "KARI", 0.6f));
        }

        // ---- blocking and courtesy ----

        static ulong SeedFor(System.Func<Roster.Character, bool> want)
        {
            for (ulong seed = 1; seed < 500; seed++) if (want(Roster.All[Roster.Pick(seed, 1)[0]])) return seed;
            throw new System.Exception("no seed");
        }

        /// <summary>One AI car on a long wide straight with the player <paramref name="gap"/> m behind at its speed (+<paramref name="faster"/>), weaving when asked: how many lateral moves it made and whether it gave way.</summary>
        static (int moves, bool yielded, float slowest) Defending(ulong seed, Skill skill, bool learner, float gap, float faster, bool weave)
        {
            var road = Make("straight", Course((2500f, 0f)), 4.5f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, seed, 1, skill) { LearnerPlayer = learner };
            race.PlaceGrid(40f, road.Ground, _ => true);
            var me = race.Cars[0];
            int moves = 0; float last = float.NaN; bool yielded = false; float atYield = 0f, slowest = 1f;
            for (float t = 0f; t < 25f; t += Dt)
            {
                var a = RaceCar.Of(me);
                float lat = weave ? (((int)(t / 2f)) % 2 == 0 ? 1.5f : -1.5f) : 0f;
                var player = new RaceCar { S = a.S - a.HalfLength - 2.1f - gap, Lat = lat, Speed = a.Speed + faster, HalfLength = 2.1f, HalfWidth = 0.9f };
                race.Step(Dt, road.Ground, road.Route, player, true, _ => true, t < 0.5f);
                float lt = me.Driver.LatTarget;
                if (!float.IsNaN(lt) && !(lt == last)) moves++;
                last = lt;
                if (me.Driver.Yield > 0f) { if (!yielded) atYield = me.Speed; yielded = true; slowest = math.min(slowest, me.Speed / math.max(atYield, 1f)); }
            }
            return (moves, yielded, slowest);
        }

        [Test]
        public void BlockingMakesOneMoveOnlyAndNeverAgainstALearner()
        {
            ulong seed = SeedFor(c => c.Aggression > 0.5f);
            var (moves, _, _) = Defending(seed, Skill.Normal, false, 5f, 1f, true);
            Assert.AreEqual(1, moves, "one move toward the attacker, held");
            (moves, _, _) = Defending(seed, Skill.Normal, true, 5f, 1f, true);
            Assert.AreEqual(0, moves, "no blocking against a learner");
            (moves, _, _) = Defending(seed, Skill.Easy, false, 5f, 1f, true);
            Assert.AreEqual(0, moves, "never on EASY");
        }

        [Test]
        public void CourtesyLetsThePlayerBy()
        {
            ulong seed = SeedFor(c => c.Aggression < 0.3f);
            var (_, yielded, slowest) = Defending(seed, Skill.Normal, false, 8f, 0f, false);
            Assert.IsTrue(yielded, "a careful driver gives way after 6 s with the player right behind");
            Assert.Less(slowest, 0.95f, "and lifts");
            (_, yielded, _) = Defending(seed, Skill.Hard, false, 8f, 0f, false);
            Assert.IsFalse(yielded, "no courtesy on HARD");
        }

        // ---- finish: projected times and the result table ----

        [Test]
        public void AProjectedFinishIsWithin3PercentOfTheFullPhysicsRun()
        {
            var road = Real("gravel");
            float Run(bool project)
            {
                var race = new OpponentRace(road.Route, 21ul, 1, Skill.Normal);
                race.PlaceGrid(10f, road.Ground, _ => true);
                for (float t = 0f; t < 900f && float.IsNaN(race.FinishTime[0]); t += Dt)
                {
                    race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
                    if (project && race.Cars[0].S > road.Route.Length * 0.4f) { race.ProjectRest(); Assert.IsTrue(race.Projected[0]); break; }
                }
                return race.FinishTime[0];
            }
            float full = Run(false), projected = Run(true);
            Assert.IsFalse(float.IsNaN(full));
            Assert.AreEqual(full, projected, full * 0.03f, $"physics {full:0.0} s, projected {projected:0.0} s");
        }

        [Test]
        public void ARaceLengthPutsTheFinishPartWayAlongTheStage()
        {
            Assert.AreEqual(GameController.DefaultRaceKm, GameController.RaceLengthKm("?seed=1"));
            Assert.AreEqual(4.5f, GameController.RaceLengthKm("?seed=1&len=4.5"));
            Assert.AreEqual(100f, GameController.RaceLengthKm("?len=900"));
            Assert.AreEqual(GameController.DefaultRaceKm, GameController.RaceLengthKm("?len=-3"));
            Assert.AreEqual("  6.2 KM", GameController.RaceLeftText(6240f));
            var road = Real("gravel");
            var race = new OpponentRace(road.Route, 21ul, 2, Skill.Normal) { Length = 1000f };
            race.PlaceGrid(10f, road.Ground, _ => true);
            Assert.AreEqual(1010f, race.FinishAt);
            for (float t = 0f; t < 300f && float.IsNaN(race.FinishTime[0]); t += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
            Assert.IsFalse(float.IsNaN(race.FinishTime[0]), "the car finished at the race length");
            Assert.That(race.Cars[0].S, Is.InRange(1010f, 1250f), "it brakes to a stop past the line, far from the stage's end");
            Assert.Greater(road.Route.Length, 2000f);
            race.ProjectRest();
            Assert.IsFalse(float.IsNaN(race.FinishTime[1]), "the other car's time projected to the same line");
            Assert.Less(race.FinishTime[1], 300f);
        }

        [Test]
        public void ARedLightCostsTheAIWhatItCostsThePlayer()
        {
            Assert.AreEqual(GameFlow.RedLightPenaltySeconds, OpponentCar.RedLightPenalty, "the rules equal for both (plan §6.2)");
            var road = Real("gravel");
            var race = new OpponentRace(road.Route, 21ul, 1, Skill.Normal) { Length = 500f };
            race.PlaceGrid(10f, road.Ground, _ => false);
            var c = race.Cars[0];
            Assert.IsTrue(double.IsNaN(c.LastUtm.x), "a placement crosses no stop line");
            c.RanRedLight();
            Assert.AreEqual(1, c.RedLights);
            for (float t = 0f; t < 200f && float.IsNaN(race.FinishTime[0]); t += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => false, false);
            var clean = new OpponentRace(road.Route, 21ul, 1, Skill.Normal) { Length = 500f };
            clean.PlaceGrid(10f, road.Ground, _ => false);
            for (float t = 0f; t < 200f && float.IsNaN(clean.FinishTime[0]); t += Dt) clean.Step(Dt, road.Ground, road.Route, default, false, _ => false, false);
            Assert.AreEqual(clean.FinishTime[0] + GameFlow.RedLightPenaltySeconds, race.FinishTime[0], 0.01f, "the 10 s are on its time");
        }

        [Test]
        public void TheResultTableIsByTimeWithDnfLast()
        {
            var (table, place) = GameController.RaceResultText(new[]
            {
                ("KARI", 260.1f, true, false), ("NILS", float.NaN, false, false), ("OLA", 252.3f, false, false), ("YOU", 255f, false, true),
            });
            Assert.AreEqual(2, place);
            Assert.AreEqual("1 OLA 4:12.30\n2 YOU 4:15.00\n3 KARI ~4:20.10\n4 NILS DNF", table);
        }

        [Test]
        public void ALearnerGetsTwoMetresMoreRoom()
        {
            var (normal, _, _) = BehindASlowCar(2.25f);
            var (learner, passed, touched) = BehindASlowCar(2.25f, true);
            Assert.IsFalse(touched); Assert.IsFalse(passed);
            Assert.Greater(learner, normal + 1.8f, $"following gap {normal:0.0} m, behind a learner {learner:0.0} m");
        }

        [Test]
        public void ARecoverPutsTheCarBackOnItsLineWithTheSamePenaltyAsThePlayer()
        {
            Assert.AreEqual(Rally.Gameplay.Recovery.PenaltySeconds, OpponentCar.RecoverPenalty);
            var road = Make("straight", Course((600f, 0f)), 4f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 9ul, 1, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => true);
            var c = race.Cars[0];
            float s0 = c.S;
            c.State.Pos.x += 6f;   // off to the side
            Assert.IsFalse(c.WantsRecover, "only when stuck");
            c.Recover(road.Ground);
            Assert.AreEqual(s0 + 5f, c.S, 0.01f);
            Assert.Less(math.distance(c.State.Pos.xz, c.Path.At(c.S).Line), 2.5f, "back on its line");
            Assert.AreEqual(5f, c.Penalty); Assert.AreEqual(1, c.Recoveries);
            for (float t = 0f; t < 120f && float.IsNaN(race.FinishTime[0]); t += Dt) race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
            Assert.Greater(race.FinishTime[0], 5f, "the penalty is in its time");
        }

        [Test]
        public void ACarHeldByAWallIsStuckThoughItCreepsAndTheOneWaitingBehindItIsNot()
        {
            var road = Make("straight", Course((600f, 0f)), 2.25f, null, _ => Rally.Core.Surface.Asphalt);
            var race = new OpponentRace(road.Route, 9ul, 2, Skill.Normal);
            race.PlaceGrid(40f, road.Ground, _ => true);
            var c = race.Cars[0];
            float t = 0f, wall = c.S + 30f;
            for (; t < 40f && !c.WantsRecover; t += Dt)
            {
                race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
                if (c.S > wall) { c.State.Pos.xz = c.Path.At(wall).Line; c.State.Vel *= 0.5f; }   // pushed out of a house each frame, still creeping
            }
            Assert.IsTrue(c.WantsRecover, "no progress for 4 s");
            Assert.Less(t, 15f);
            for (float u = 0f; u < 8f; u += Dt)
            {
                race.Step(Dt, road.Ground, road.Route, default, false, _ => true, false);
                if (c.S > wall) { c.State.Pos.xz = c.Path.At(wall).Line; c.State.Vel *= 0.5f; }
            }
            Assert.IsFalse(race.Cars[1].WantsRecover, "it waits behind the first");
            Assert.GreaterOrEqual(c.StuckFor, OpponentCar.StuckInViewSeconds, "long enough to be put back in view too");
        }

        [Test]
        public void BunchedCarsShowTheNearestNameOnly()
        {
            var tags = new[] { new float3(0.50f, 0.6f, 40f), new float3(0.51f, 0.605f, 25f), new float3(0.8f, 0.6f, 60f), new float3(0f, 0f, -1f) };
            GameController.HideOverlappingTags(tags, 0.06f, 0.03f);
            Assert.Less(tags[0].z, 0f, "the farther of two stacked tags goes");
            Assert.AreEqual(25f, tags[1].z, "the nearer stays");
            Assert.AreEqual(60f, tags[2].z, "a tag elsewhere stays");
        }

        [Test]
        public void ItTakesASharpTownJunctionCornerWithoutCuttingTheInside()
        {
            // A 90° left turn at a T-junction in town (R 4 m, 3.6 m wide), the shape of the browser run's off-road spot.
            var road = Make("junction", Course((250f, 0f), (math.PI / 2f * 4f, -4f), (250f, 0f)), 1.8f, null, _ => Rally.Core.Surface.Asphalt);
            float worst = 0f, worstS = 0f, worstLat = 0f, worstV = 0f, worstProfile = 0f, entryV = 0f;
            var run = Drive(road, CarKind.Carrera, skill: 0.9f, each: c =>
            {
                var p = c.Path.At(c.S);
                float lat = math.dot(c.State.Pos.xz - p.Centre, new float2(p.Tangent.y, -p.Tangent.x));
                float d = math.distance(p.Line, c.State.Pos.xz);
                if (c.S > 240f && entryV == 0f) entryV = c.State.Speed;
                if (d > worst) { worst = d; worstS = c.S; worstLat = lat; worstV = c.State.Speed; worstProfile = p.Speed; }
            });
            TestContext.WriteLine($"corner at 250 m: entry {entryV * 3.6f:0} km/h; worst {worst:0.00} m off its line at {worstS:0} m, {worstLat:+0.00;-0.00} m right of the centre, {worstV * 3.6f:0} km/h (profile {worstProfile * 3.6f:0}); off-road {run.OffroadMetres:0.0} m");
            Assert.IsTrue(run.Finished);
            Assert.AreEqual(0f, run.OffroadMetres, 0.5f, "off-road metres");
            Assert.Less(run.MaxLineError, 2.5f, "the most it strayed from its line (m)");
        }
    }
}
