using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// Sheep, lynx and red foxes (owner 2026-12-17: "We need all the mentioned animals", 2026-12-23: "The mammals would be nice to
    /// include"; tasks/plan_20261217_more_mammals.md): where and when (season, region, height, time of day), groups and moves, determinism,
    /// the sheep as a hazard to slow for, fairness (no animal steps onto the road in the car's last 25 m), the live cap, the lying
    /// pose and the meshes (size, budget, memory). The rates on real routes and the order against moose: WildlifeRateTests.
    /// </summary>
    public class MammalTests
    {
        [SetUp] public void HandDrawnAreas() => WildlifeAreas.Data = null;

        static readonly DateTime July = new DateTime(2026, 7, 15, 12, 0, 0), January = new DateTime(2026, 1, 15, 12, 0, 0);
        static WildTime Day(DateTime t) => new WildTime(t, 30.0);
        static WildTime Dusk(DateTime t) => new WildTime(t, -2.0);
        static WildTime Night(DateTime t) => new WildTime(t, -12.0);

        static readonly WildSite Valdresflye = new WildSite(61.37, 8.82, 1300f);   // Fv51 over the fjell
        static readonly WildSite Hjerkinn = new WildSite(62.22, 9.55, 1000f);      // E6 over Dovrefjell
        static readonly WildSite Askim = new WildSite(59.58, 11.16, 130f);          // Østfold fields
        static readonly WildSite Forde = new WildSite(61.45, 5.86, 20f);            // Sunnfjord
        static readonly WildSite Trysil = new WildSite(61.31, 12.26, 400f);         // forest, bear region, wolf zone
        static readonly WildSite Oslo = new WildSite(59.91, 10.75, 20f);
        static readonly WildSite Karasjok = new WildSite(69.47, 25.51, 130f);

        static readonly ActorKind[] NewKinds = { ActorKind.Sheep, ActorKind.Lynx, ActorKind.Fox };

        // ---- where and when ---------------------------------------------------------------------------------------

        [Test]
        public void SheepAreOutOnlyFromJuneToMidSeptember()
        {
            Assert.IsFalse(WildlifeRules.SheepOut(new DateTime(2026, 5, 31)), "31 May: still at home");
            Assert.IsTrue(WildlifeRules.SheepOut(new DateTime(2026, 6, 1)), "1 June: let out");
            Assert.IsTrue(WildlifeRules.SheepOut(new DateTime(2026, 9, 15)), "15 September: still out");
            Assert.IsFalse(WildlifeRules.SheepOut(new DateTime(2026, 9, 16)), "16 September: fetched home");
            foreach (int month in new[] { 1, 2, 3, 4, 10, 11, 12 })
                Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Sheep, Valdresflye, Day(new DateTime(2026, month, 10, 12, 0, 0))), $"none in month {month}");
            Assert.AreEqual(WildlifeRules.SheepFjellPer100Km, WildlifeRules.Per100Km(ActorKind.Sheep, Valdresflye, Day(July)), 1e-4f, "full on the summer fjell");
            Assert.AreEqual(WildlifeRules.Per100Km(ActorKind.Sheep, Valdresflye, Day(July)), WildlifeRules.Per100Km(ActorKind.Sheep, Valdresflye, Night(July)), 1e-4f, "day and night alike");
        }

        [Test]
        public void SheepKeepToTheFjellAndTheValleys()
        {
            float fjell = WildlifeRules.Per100Km(ActorKind.Sheep, Hjerkinn, Day(July));
            float lowland = WildlifeRules.Per100Km(ActorKind.Sheep, Askim, Day(July));
            Assert.AreEqual(WildlifeRules.SheepFjellPer100Km, fjell, 1e-4f, "Hjerkinn, 1000 m: on the fjell");
            Assert.AreEqual(WildlifeRules.SheepFjellPer100Km * WildlifeRules.SheepLowlandShare, lowland, 1e-4f, "Østfold fields: fenced in");
            Assert.Less(WildlifeRules.Per100Km(ActorKind.Sheep, Karasjok, Day(July)), fjell * 0.35f, "reindeer country: few sheep");
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Sheep, new WildSite(57.0, 2.0, 0f), Day(July)), "not outside Norway");
            Assert.AreEqual(1f, WildlifeRules.SheepHeight(900f, 61.0), 1e-4f, "900 m at 61° N (tree line 1100 m): the summer pastures");
        }

        [Test]
        public void LynxInTheForestAndTheRarestOfAll()
        {
            foreach (var when in new[] { Day(July), Dusk(July), Night(July) })
            {
                float lynx = WildlifeRules.Per100Km(ActorKind.Lynx, Trysil, when);
                Assert.Greater(lynx, 0f);
                Assert.Less(lynx, WildlifeRules.Per100Km(ActorKind.Bear, Trysil, when), "rarer than a bear");
                Assert.Less(lynx, WildlifeRules.Per100Km(ActorKind.Wolf, Trysil, when), "rarer than a wolf in the zone");
                foreach (var kind in new[] { ActorKind.Sheep, ActorKind.RoeDeer, ActorKind.Fox })
                    Assert.Less(lynx, WildlifeRules.Per100Km(kind, kind == ActorKind.Sheep ? Hjerkinn : Askim, when), $"rarer than {kind}");
                Assert.Less(lynx, WildlifeRules.Per100Km(ActorKind.RedDeer, Forde, when), "rarer than red deer");
            }
            Assert.Less(WildlifeRules.Per100Km(ActorKind.Lynx, Valdresflye, Dusk(July)), WildlifeRules.Per100Km(ActorKind.Lynx, Trysil, Dusk(July)) * 0.25f, "above the tree line: few");
            Assert.Greater(WildlifeRules.Per100Km(ActorKind.Lynx, Askim, Dusk(July)), 0f, "across the mainland");
        }

        [Test]
        public void FoxesEverywhereMostlyAtDuskAndAtNight()
        {
            foreach (var site in new[] { Oslo, Askim, Forde, Karasjok, Trysil })
            {
                float dusk = WildlifeRules.Per100Km(ActorKind.Fox, site, Dusk(January));
                Assert.AreEqual(1.5f * WildlifeRules.FoxPer100Km, dusk, 1e-4f, "everywhere below the tree line, towns included");
                Assert.AreEqual(dusk, WildlifeRules.Per100Km(ActorKind.Fox, site, Night(July)), 1e-4f);
                Assert.Less(WildlifeRules.Per100Km(ActorKind.Fox, site, Day(July)), dusk * 0.2f, "seldom by day");
            }
            Assert.AreEqual(0.5f * 1.5f * WildlifeRules.FoxPer100Km, WildlifeRules.Per100Km(ActorKind.Fox, Valdresflye, Dusk(July)), 1e-4f, "half on the fjell");
        }

        // ---- groups, moves, determinism ---------------------------------------------------------------------------

        /// <summary>Many encounters of one kind (a high density at a place where it lives), all its plans.</summary>
        static List<SpawnPlan> Many(ActorKind kind, int sectors = 30)
        {
            var (site, when) = kind switch
            {
                ActorKind.Sheep => (Hjerkinn, Day(July)), ActorKind.Lynx => (Trysil, Dusk(July)), _ => (Askim, Dusk(July)),
            };
            float density = 2f * 30f / WildlifeRules.Per100Km(kind, site, when);   // ~30 encounters per 100 km
            var plans = new List<SpawnPlan>();
            for (int sector = 0; sector < sectors; sector++)
                plans.AddRange(WildlifeRules.Plan(11, sector, 0, 100000, _ => site, when, density).Where(p => p.Kind == kind)
                    .Select(p => { p.S += sector * 200000f; return p; }));   // one road, sector after sector
            return plans;
        }

        [Test]
        public void FlocksPairsAndLoners()
        {
            foreach (var kind in NewKinds)
            {
                var plans = Many(kind);
                Assert.Greater(plans.Count(p => p.Member == 0), 200, $"{kind}: enough encounters");
                foreach (var g in plans.GroupBy(p => p.S))
                {
                    int n = g.Count();
                    var (lo, hi) = kind switch { ActorKind.Sheep => (2, 7), _ => (1, 1) };
                    Assert.That(n, Is.InRange(lo, hi), $"{kind}: group size");
                    Assert.AreEqual(1, g.Select(p => p.Side).Distinct().Count(), "one side of the road");
                    Assert.AreEqual(1, g.Select(p => p.Move).Distinct().Count(), "the group does one thing");
                    Assert.AreEqual(1, g.Count(p => p.Member == 0));
                    if (kind == ActorKind.Sheep)
                    {
                        Assert.IsTrue(g.Any(p => p.Bull), "a grown sheep with every flock");
                        if (g.First().Move == ActorMove.Rest) Assert.IsTrue(g.Any(p => p.Offset <= 0f), "a resting flock has sheep lying on the road");
                    }
                }
                var moves = new HashSet<ActorMove>(plans.Select(p => p.Move));
                var expected = kind == ActorKind.Sheep ? new[] { ActorMove.Rest, ActorMove.WalkAndStand, ActorMove.Graze } : new[] { ActorMove.Walk, ActorMove.Bound, ActorMove.Graze };
                Assert.IsTrue(moves.SetEquals(expected), $"{kind}: {string.Join(",", moves)}");
            }
        }

        [Test]
        public void PlansAreSeededAndTheOlderKindsDoNotMove()
        {
            string Key(IEnumerable<SpawnPlan> l) => string.Join(";", l.Select(p => $"{p.Kind}{p.S:0}/{p.Member}/{p.Offset:0.00}/{p.Move}/{p.Lane:0.00}"));
            var inSeason = new WildTime(new DateTime(2026, 9, 15, 20, 0, 0), -2.0);
            var fetched = new WildTime(new DateTime(2026, 9, 16, 20, 0, 0), -2.0);
            var a = WildlifeRules.Plan(42, 3, 0, 300000, _ => Hjerkinn, inSeason, 20f);
            var b = WildlifeRules.Plan(42, 3, 0, 300000, _ => Hjerkinn, inSeason, 20f);
            Assert.AreEqual(Key(a), Key(b), "same seed, sector, route and time: the same animals");
            Assert.AreNotEqual(Key(a), Key(WildlifeRules.Plan(43, 3, 0, 300000, _ => Hjerkinn, inSeason, 20f)), "another seed");
            Assert.AreNotEqual(Key(a), Key(WildlifeRules.Plan(42, 4, 0, 300000, _ => Hjerkinn, inSeason, 20f)), "another sector");
            foreach (var kind in new[] { ActorKind.Reindeer, ActorKind.Fox })
                Assert.Greater(a.Count(p => p.Kind == kind), 0, $"{kind} planned at Hjerkinn");
            // The sheep go home on 16 September: every other kind stays exactly where it was (each kind has its own stream).
            var c = WildlifeRules.Plan(42, 3, 0, 300000, _ => Hjerkinn, fetched, 20f);
            Assert.Greater(a.Count(p => p.Kind == ActorKind.Sheep), 0);
            Assert.AreEqual(0, c.Count(p => p.Kind == ActorKind.Sheep));
            Assert.AreEqual(Key(a.Where(p => p.Kind != ActorKind.Sheep)), Key(c.Where(p => p.Kind != ActorKind.Sheep)));
        }

        /// <summary>A road along +n with a bend of radius R (0: straight) or a hill, as the planner sees it: 1 s = 1 m.</summary>
        static Func<float, WildSite> RoadShape(float radius, float hillEvery = 0f, float hillM = 0f) => s =>
        {
            double a = radius > 0f ? s / radius : 0.0, n = radius > 0f ? radius * Math.Sin(a) : s, e = radius > 0f ? radius * (1.0 - Math.Cos(a)) : 0.0;
            float h = 1000f + (hillEvery > 0f ? hillM * math.cos(2f * math.PI * s / hillEvery) : 0f);
            return new WildSite(62.22 + n / 111320.0, 9.55 + e / (111320.0 * Math.Cos(62.22 * Math.PI / 180.0)), h);
        };

        [Test]
        public void FlocksLieOnTheRoadOnlyWhereTheDriverSeesThem()
        {
            Assert.IsTrue(WildlifeRules.InSight(RoadShape(0f), 5000f, 0f, 10000f), "straight and flat");
            Assert.IsTrue(WildlifeRules.InSight(RoadShape(500f), 700f, 0f, 1500f), "a gentle bend");
            Assert.IsFalse(WildlifeRules.InSight(RoadShape(80f), 200f, 0f, 400f), "a tight bend");
            Assert.IsFalse(WildlifeRules.InSight(RoadShape(0f, 160f, 4f), 5080f, 0f, 10000f), "in a dip behind a crest");
            foreach (var (shape, clear) in new[] { (RoadShape(0f), true), (RoadShape(0f, 160f, 4f), false) })
            {
                int onRoad = 0, flocks = 0;
                for (int sector = 0; sector < 40; sector++)
                    foreach (var p in WildlifeRules.Plan(3, sector, 0, 9000, shape, Day(July), 40f).Where(p => p.Kind == ActorKind.Sheep))
                    {
                        if (p.Member == 0) flocks++;
                        if (WildlifeRules.InSight(shape, p.S, 0, 9000)) continue;
                        if (p.Offset <= 0f || p.Move == ActorMove.WalkAndStand) onRoad++;
                    }
                Assert.Greater(flocks, 50);
                Assert.AreEqual(0, onRoad, $"no sheep on the road out of sight (clear {clear})");
            }
        }

        [Test]
        public void NoLooseSheepOrLynxInTown()
        {
            var town = new WildSite(62.22, 9.55, 1000f, ReserveKind.None, true);
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Sheep, town, Day(July)));
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Lynx, town, Dusk(July)));
            Assert.Greater(WildlifeRules.Per100Km(ActorKind.Fox, town, Dusk(July)), 0f, "foxes come into town");
            foreach (var k in new[] { ActorKind.Reindeer, ActorKind.RedDeer, ActorKind.Wolf })
                Assert.AreEqual(WildlifeRules.Per100Km(k, Hjerkinn, Dusk(July)), WildlifeRules.Per100Km(k, new WildSite(Hjerkinn.Lat, Hjerkinn.Lon, Hjerkinn.Height, ReserveKind.None, true), Dusk(July)), $"{k}: as before");
            var park = new WildSite(62.22, 9.55, 1000f, ReserveKind.NationalPark);
            Assert.AreEqual(WildlifeRules.SheepFjellPer100Km, WildlifeRules.Per100Km(ActorKind.Sheep, park, Day(July)), 1e-4f, "livestock: no reserve factor");
        }

        // ---- behaviour: the hazard and fairness ------------------------------------------------------------------

        static readonly RoadPoint Road = new RoadPoint(new float2(0, 500), 0f, 3f);
        const float Fast = 80f / 3.6f;

        static CrossingActor RestingSheep(float lane = 0f) => new CrossingActor(ActorSpec.Sheep, new SpawnPlan
        {
            Kind = ActorKind.Sheep, S = 500, Side = 1, Offset = 0, Lane = lane, SpeedFactor = 1, Move = ActorMove.Rest, Trigger = 40, StandTime = 10, Facing = 1f, Bull = true,
        }, Road);

        [Test]
        public void ARestingSheepLiesInTheRoadAndAFastCarHitsIt()
        {
            var sheep = RestingSheep();
            Assert.IsTrue(sheep.OnRoad, "lying on the carriageway from the moment it appears");
            Assert.AreEqual(1f, sheep.LiePhase);
            bool hit = false;
            var car = new float2(0, 150);
            for (int i = 0; i < 2000 && !hit && car.y < 520; i++)
            {
                car.y += Fast / 60f;
                hit = sheep.Update(1f / 60, car, Fast, 1f, new float2(0, Fast));
                if (car.y < 500 - 40) Assert.AreEqual(1f, sheep.LiePhase, "lies until the car is within its trigger");
            }
            Assert.IsTrue(hit, "a car that does not slow hits it: it needs a second to get up and is still in the road");
        }

        [Test]
        public void ACrawlingCarMakesTheSheepGetUpAndWalkOff()
        {
            var flock = new[] { RestingSheep(-0.5f), RestingSheep(0.4f) };
            var car = new float2(0, 440);
            float speed = 2f;
            bool hit = false;
            float t = 0f;
            for (int i = 0; i < 60 * 60 && car.y < 510; i++, t += 1f / 60)
            {
                // Crawl up to 12 m short of them and wait for the road to clear, then drive on at a walk.
                bool clear = flock.All(s => !s.OnRoad);
                float v = car.y < 500 - 12 || clear ? speed : 0f;
                car.y += v / 60f;
                foreach (var s in flock) hit |= s.Update(1f / 60, car, v, 1f, new float2(0, v));
            }
            Assert.IsFalse(hit, "no hit when the car crawls up");
            Assert.Greater(car.y, 505f, "the road cleared and the car went on");
            Assert.IsTrue(flock.All(s => !s.OnRoad && s.LiePhase == 0f), "they got up and walked off the road");
            Assert.Less(t, 40f, "within 40 s");
        }

        /// <summary>
        /// For every planned encounter of the new kinds (many seeds, a high density), a car comes at 80 km/h from 350 m (where the
        /// manager spawns them): the car's distance when the animal first stands on the carriageway. +inf: never in front of the car.
        /// </summary>
        static IEnumerable<(SpawnPlan plan, float at)> EntryDistances(ActorKind kind)
        {
            var spec = ActorSpec.For(kind);
            foreach (var p in Many(kind, 4).Take(600))
            {
                var road = new RoadPoint(new float2(0, p.S), 0f, 3f);
                var a = new CrossingActor(spec, p, road);
                if (a.OnRoad) { yield return (p, 350f); continue; }
                var car = new float2(0, p.S - 350f);
                float at = float.PositiveInfinity;
                for (int i = 0; i < 60 * 30 && car.y < p.S + p.Along + 2f; i++)
                {
                    car.y += Fast / 60f;
                    a.Update(1f / 60, car, Fast, 1f, new float2(0, Fast));
                    if (a.OnRoad) { at = math.distance(car, a.Pos); break; }
                }
                yield return (p, at);
            }
        }

        [Test]
        public void NoAnimalStepsOntoTheRoadInTheCarsLastSecond()
        {
            foreach (var kind in NewKinds)
            {
                var d = EntryDistances(kind).ToList();
                float min = d.Min(x => x.at);
                TestContext.WriteLine($"{kind}: {d.Count} encounters, {d.Count(x => float.IsInfinity(x.at))} never in front of the car, nearest entry {min:0.0} m");
                Assert.GreaterOrEqual(min, CrossingActor.PanicDistance - 1f, $"{kind}: on the road at {min:0.0} m from a car at 80 km/h");
                if (kind == ActorKind.Sheep)
                    foreach (var (p, at) in d.Where(x => x.plan.Move == ActorMove.WalkAndStand))
                        Assert.GreaterOrEqual(at, 100f, "sheep stroll into the road while the car is far off");
            }
        }

        [Test]
        public void AShyAnimalTurnsBackFromAFastCar()
        {
            // A fox trotting over from 8 m off when the car is 60 m away: at 80 km/h the car is within 25 m before it reaches the road.
            var fox = new CrossingActor(ActorSpec.Fox, new SpawnPlan { Kind = ActorKind.Fox, S = 500, Side = 1, Offset = 8, SpeedFactor = 1, Move = ActorMove.Walk, Trigger = 60 }, Road);
            var car = new float2(0, 420);
            float closest = float.MaxValue, fastest = 0f;
            for (int i = 0; i < 400; i++)
            {
                car.y += Fast / 60f;
                Assert.IsFalse(fox.Update(1f / 60, car, Fast, 1f, new float2(0, Fast)), "never hit");
                Assert.IsFalse(fox.OnRoad, "never on the road");
                closest = math.min(closest, math.dot(fox.Pos - Road.Xz, Road.Left) - Road.HalfWidth);
                fastest = math.max(fastest, fox.Speed);
            }
            Assert.Greater(fastest, 5f, "it ran back");
            Assert.Greater(math.dot(fox.Pos - Road.Xz, Road.Left) - Road.HalfWidth, 20f, "away from the road");
            Assert.Greater(closest, 0f);
            // A moose is not shy: the owner's moose still leap into the road.
            Assert.IsFalse(ActorSpec.Moose.Shy);
            Assert.IsTrue(NewKinds.All(k => ActorSpec.For(k).Shy));
        }

        [Test]
        public void HitsCostLittleForSmallAnimals()
        {
            Assert.AreEqual(7f, ActorSpec.Fox.Mass);
            foreach (var k in NewKinds) Assert.AreEqual(k, ActorSpec.For(k).Kind);
            float Loss(float mass)
            {
                var s = new CarState { Yaw = 0f, Vel = CarSim.Forward(0f) * (80f / 3.6f) };
                CarSim.SyncBodyVelocity(ref s);
                CarSim.ApplyAnimalHit(ref s, 1180f, mass, true);
                return 1f - s.SpeedKmh / 80f;
            }
            Assert.Less(Loss(ActorSpec.Fox.Mass), Loss(ActorSpec.Lynx.Mass));
            Assert.Less(Loss(ActorSpec.Lynx.Mass), Loss(ActorSpec.Sheep.Mass));
            Assert.Less(Loss(ActorSpec.Sheep.Mass), Loss(ActorSpec.Moose.Mass));
            var fox = new CarDamage(); fox.ApplyAnimal(80f / 3.6f, ActorSpec.Fox.Mass);
            var moose = new CarDamage(); moose.ApplyAnimal(80f / 3.6f, ActorSpec.Moose.Mass);
            Assert.Less(fox.Total, moose.Total * 0.1f, "a fox barely dents the car");
            foreach (var k in NewKinds) Assert.LessOrEqual(ActorSpec.For(k).PenaltySeconds, ActorSpec.Moose.PenaltySeconds);
        }

        // ---- the cap on live animals --------------------------------------------------------------------------------

        [Test]
        public void TheLiveCapDropsTheSameMembersForEveryone()
        {
            List<string> Run()
            {
                var mgr = new ActorManager(s => new RoadPoint(new float2(0, s), 0f, 3f)) { MaxLive = 5 };
                var plans = new List<SpawnPlan>();
                for (int m = 7; m >= 0; m--) plans.Add(new SpawnPlan { Kind = ActorKind.Sheep, S = 200, Side = 1, Offset = 3, Member = m, SpeedFactor = 1, Move = ActorMove.Graze, Trigger = 50 });
                plans.Add(new SpawnPlan { Kind = ActorKind.Fox, S = 260, Side = 1, Offset = 5, SpeedFactor = 1, Move = ActorMove.Walk, Trigger = 50 });
                mgr.AddPlans(plans);
                mgr.Update(0.02f, 0, float2.zero, 0, 1);
                Assert.AreEqual(5, mgr.Live.Count, "the cap holds");
                Assert.AreEqual(4, mgr.DroppedAtCap, "three sheep and the fox dropped");
                return mgr.Live.Select(a => $"{a.Spec.Kind}{a.Plan.Member}").ToList();
            }
            var first = Run();
            CollectionAssert.AreEqual(new[] { "Sheep0", "Sheep1", "Sheep2", "Sheep3", "Sheep4" }, first, "the flock's first members, in order");
            CollectionAssert.AreEqual(first, Run());
            Assert.AreEqual(32, ActorManager.LiveCap(false, 1f)); Assert.AreEqual(16, ActorManager.LiveCap(true, 1f), "the phone budget");
            Assert.AreEqual(1f, QualityLadder.AnimalShare(0)); Assert.AreEqual(1f, QualityLadder.AnimalShare((int)QualityFeature.FullBirds), "until the birds are halved");
            int birdsOff = (int)QualityFeature.FullBirds + 1;
            Assert.AreEqual(24, ActorManager.LiveCap(false, QualityLadder.AnimalShare(birdsOff))); Assert.AreEqual(12, ActorManager.LiveCap(true, QualityLadder.AnimalShare(QualityLadder.Steps)), "QUALITY LOW on a phone");
            Assert.AreEqual(ActorManager.DefaultMaxLive, new ActorManager(s => default).MaxLive);
        }

        [Test]
        public void SmallAnimalsAreDrawnNearerOnSlowDevicesButNeverASheepLess()
        {
            Assert.IsTrue(AnimalView.InReach(ActorSpec.Fox, 150f, false)); Assert.IsFalse(AnimalView.InReach(ActorSpec.Fox, 170f, false));
            Assert.IsFalse(AnimalView.InReach(ActorSpec.Fox, 100f, true)); Assert.IsTrue(AnimalView.InReach(ActorSpec.Lynx, 100f, true));
            Assert.IsTrue(AnimalView.InReach(ActorSpec.Sheep, ActorManager.SpawnAhead, true), "the hazard on the road is drawn on every machine");
            foreach (var k in new[] { ActorKind.Moose, ActorKind.Muskox, ActorKind.Reindeer, ActorKind.Bear, ActorKind.Wolf, ActorKind.RoeDeer, ActorKind.RedDeer })
                Assert.IsTrue(!ActorSpec.For(k).Shy && float.IsPositiveInfinity(ActorSpec.For(k).DrawM), $"{k}: as before");
        }

        // ---- looks ---------------------------------------------------------------------------------------------------

        [Test]
        public void ALyingSheepRestsOnItsBellyAndGetsUp()
        {
            var rig = AnimalRig.Sheep;
            var gait = AnimalGait.For(ActorKind.Sheep);
            AnimalPose p = default;
            for (int i = 0; i < 120; i++) p = gait.Step(1f / 60, 0f, 0f, -1f, lie: 1f);
            Assert.AreEqual(rig.LieHeight, rig.BodyPivot.y + p.Lift, 0.02f, "the body down on the ground");
            for (int leg = 0; leg < 4; leg++) Assert.That(rig.Foot(p, leg).y, Is.InRange(-0.08f, 0.2f), $"leg {leg} folded under the body, not through the ground");
            for (int i = 0; i < 120; i++) p = gait.Step(1f / 60, 0f, 0f, -1f, lie: 0f);
            float low = float.MaxValue;
            for (int leg = 0; leg < 4; leg++) low = math.min(low, rig.Foot(p, leg).y);
            Assert.AreEqual(0f, low, 1e-3f, "standing again: the hooves on the ground");
            Assert.Greater(p.Lift, -0.05f);
        }

        [TestCase(ActorKind.Sheep, 0.8f)]
        [TestCase(ActorKind.Lynx, 1.2f)]
        [TestCase(ActorKind.Fox, 2f)]
        public void WalkingFeetStayOnTheGround(ActorKind kind, float speed)
        {
            var rig = AnimalRig.For(kind);
            var gait = AnimalGait.For(kind);
            var lifted = new bool[4];
            for (int i = 0; i < 300; i++)
            {
                var p = gait.Step(1f / 60, speed, 0f, -1f);
                float low = float.MaxValue;
                for (int leg = 0; leg < 4; leg++) { float y = rig.Foot(p, leg).y; low = math.min(low, y); if (y > 0.02f) lifted[leg] = true; Assert.Less(y, 0.35f); }
                Assert.AreEqual(0f, low, 1e-4f, "the lowest foot on the ground");
            }
            for (int leg = 0; leg < 4; leg++) Assert.IsTrue(lifted[leg], $"leg {leg} steps");
        }

        [TestCase(ActorKind.Sheep, true, 0.68f, 0.82f)]
        [TestCase(ActorKind.Sheep, false, 0.68f, 0.82f)]
        [TestCase(ActorKind.Lynx, true, 0.56f, 0.68f)]
        [TestCase(ActorKind.Fox, true, 0.38f, 0.47f)]
        public void MeshesAreTheRightSize(ActorKind kind, bool bull, float shoulderMin, float shoulderMax)
        {
            var mesh = AnimalView.MeshFor(kind, bull);
            var v = mesh.vertices;
            Assert.Less(mesh.triangles.Length / 3, 4300, "triangle budget of the near mesh");
            Assert.AreEqual(0f, v.Min(p => p.y), 0.02f, "feet on the ground");
            var rig = AnimalRig.For(kind);
            float fz = rig.HipPivot[0].z;
            float shoulder = v.Where(p => math.abs(p.z - fz) < 0.08f && math.abs(p.x) < 0.05f).Max(p => p.y);
            Assert.That(shoulder, Is.InRange(shoulderMin, shoulderMax), $"{kind} shoulder height");
            foreach (var w in mesh.boneWeights) Assert.Less(math.max(w.boneIndex0, w.boneIndex1), AnimalRig.Bones);
            float top = v.Max(p => p.y);
            if (kind == ActorKind.Sheep)
            {
                bool bell = mesh.colors32.Any(c => c.r > 90 && c.r > 1.5f * c.b);   // the only brown on a sheep: the bell and its strap
                Assert.AreEqual(bull, bell, "grown sheep carry the bell, lambs do not");
            }
            if (kind == ActorKind.Lynx) Assert.Greater(top, 0.77f, "the ear tufts");
            if (kind == ActorKind.Fox) Assert.Less(v.Min(p => p.z), -0.58f, "the long brush");
        }

        /// <summary>
        /// The memory the new animals cost: one shared mesh per kind and sex (built on first use), measured; plus per live animal a
        /// skinned renderer whose GPU skinning keeps its own vertex buffer (position, normal, tangent: up to 40 bytes per vertex).
        /// </summary>
        [Test]
        public void TheNewMeshesAreSmall()
        {
            long total = 0;
            int maxVerts = 0;
            var lines = new List<string>();
            foreach (var kind in NewKinds)
                foreach (bool bull in new[] { false, true })
                {
                    var mesh = AnimalView.MeshFor(kind, bull);
                    long bytes = UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(mesh);
                    total += bytes;
                    maxVerts = math.max(maxVerts, mesh.vertexCount);
                    lines.Add($"{mesh.name}: {mesh.vertexCount} vertices, {mesh.triangles.Length / 3} triangles, {bytes / 1024f:0} KB");
                    Assert.Less(bytes, 512 * 1024, mesh.name);
                }
            Debug.Log($"MammalTests memory: 6 shared meshes {total / 1024f:0} KB; per live animal ≤ {maxVerts * 40 / 1024f:0} KB of skinning buffer; cap {ActorManager.DefaultMaxLive} ({ActorManager.PhoneMaxLive} on phones) → ≤ {ActorManager.PhoneMaxLive * maxVerts * 40 / 1024f:0} KB on a phone\n" + string.Join("\n", lines));
            Assert.Less(total, 2 * 1024 * 1024, "all six meshes under 2 MB");
        }
    }
}
