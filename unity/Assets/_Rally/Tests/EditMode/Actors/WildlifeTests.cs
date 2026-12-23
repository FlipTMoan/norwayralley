using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>Reindeer (with December's Rudolphs), bears and wolves (owner 2026-12-11): areas, seasons, rates, determinism, looks, hits.</summary>
    public class WildlifeTests
    {
        static readonly DateTime Winter = new DateTime(2026, 1, 15, 12, 0, 0), Summer = new DateTime(2026, 7, 15, 12, 0, 0), December = new DateTime(2026, 12, 11, 12, 0, 0);
        static WildTime Day(DateTime t) => new WildTime(t, 20.0);
        static WildTime Dusk(DateTime t) => new WildTime(t, -2.0);

        /// <summary>These tests pin the hand-drawn areas (the bundle's official ones: WildlifeDataTests).</summary>
        [SetUp] public void HandDrawnAreas() => WildlifeAreas.Data = null;

        // Densities that plan as many animals as these tests were written for (30 reindeer herds, 1.2 bears per 100 km at
        // density 2): the real rates are far lower (owner 2026-12-17; WildlifeRateTests), and the hazard scales with the density.
        static float ReindeerDense => 2f * 30f / WildlifeRules.ReindeerFinnmarkPer100Km;
        static float BearDense => 2f * 1.2f / WildlifeRules.BearPer100Km;

        // ---- areas ----------------------------------------------------------------------------------------------

        [Test]
        public void ReindeerAreasCoverTheNorthTheSouthernSamiAreasAndTheWildFjell()
        {
            Assert.IsTrue(WildlifeAreas.InFinnmark(69.47, 25.51), "E6 at Karasjok");
            Assert.IsTrue(WildlifeAreas.InFinnmark(69.01, 23.04), "Kautokeino");
            Assert.IsTrue(WildlifeAreas.InFinnmark(70.07, 29.75), "Vadsø, Varanger");
            Assert.IsFalse(WildlifeAreas.InFinnmark(69.65, 18.96), "Tromsø is Troms");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(69.65, 18.96), "Tromsø: herding area");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(67.28, 14.40), "Bodø, Nordland");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(64.47, 11.50), "Steinkjer, Trøndelag");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(62.57, 11.38), "Røros");
            Assert.IsTrue(WildlifeAreas.InReindeerHerding(62.20, 11.85), "Femunden");
            foreach (var (lat, lon, name) in new[] { (59.91, 10.75, "Oslo"), (60.39, 5.32, "Bergen"), (61.115, 10.466, "Lillehammer"), (58.15, 8.0, "Kristiansand"), (58.97, 5.73, "Stavanger") })
                Assert.IsFalse(WildlifeAreas.InReindeerHerding(lat, lon), name);
            Assert.IsTrue(WildlifeAreas.InWildReindeer(60.51, 7.87), "Rv7 at Haugastøl, Hardangervidda");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(60.40, 7.40), "Dyranut, Hardangervidda");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(62.25, 9.50), "Hjerkinn, Snøhetta");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(61.95, 9.90), "Rondane");
            Assert.IsTrue(WildlifeAreas.InWildReindeer(59.05, 7.00), "Suleskarvegen, Setesdal Ryfylke");
            Assert.IsFalse(WildlifeAreas.InWildReindeer(61.115, 10.466), "Lillehammer");
        }

        [Test]
        public void BearRegionsAndTheWolfZone()
        {
            foreach (var (lat, lon, name) in new[] { (69.45, 30.04, "Svanvik, Pasvik"), (69.47, 25.51, "Karasjok"), (68.85, 19.4, "Dividalen"), (66.6, 15.3, "Saltfjellet inland"), (64.33, 13.6, "Lierne"), (61.31, 12.26, "Trysil"), (61.75, 11.96, "Engerdal"), (61.15, 11.4, "Åmot") })
                Assert.IsTrue(WildlifeAreas.InBearRegion(lat, lon), name);
            foreach (var (lat, lon, name) in new[] { (59.91, 10.75, "Oslo"), (60.39, 5.32, "Bergen"), (63.43, 10.39, "Trondheim"), (68.44, 17.43, "Narvik"), (61.115, 10.466, "Lillehammer") })
                Assert.IsFalse(WildlifeAreas.InBearRegion(lat, lon), name);
            foreach (var (lat, lon, name) in new[] { (60.88, 11.56, "Elverum"), (60.19, 12.0, "Kongsvinger"), (61.31, 12.26, "Trysil"), (59.62, 11.6, "Aurskog-Høland"), (59.25, 11.55, "Aremark, Østfold") })
                Assert.IsTrue(WildlifeAreas.InWolfZone(lat, lon), name);
            foreach (var (lat, lon, name) in new[] { (59.91, 10.75, "Oslo"), (60.79, 11.07, "Hamar"), (61.115, 10.466, "Lillehammer"), (69.47, 25.51, "Karasjok") })
                Assert.IsFalse(WildlifeAreas.InWolfZone(lat, lon), name);
        }

        // ---- seasons --------------------------------------------------------------------------------------------

        [Test]
        public void BearsAreNeverSeenInWinterAndDenLongerInTheNorth()
        {
            foreach (double lat in new[] { 59.0, 61.3, 64.3, 66.6, 69.5, 70.5 })
            {
                foreach (int month in new[] { 12, 1, 2, 3 })
                    Assert.IsTrue(WildlifeRules.BearInDen(new DateTime(2026, month, 10), lat), $"{lat}° in month {month}");
                foreach (int month in new[] { 6, 7, 8, 9 })
                    Assert.IsFalse(WildlifeRules.BearInDen(new DateTime(2026, month, 10), lat), $"{lat}° in month {month}");
                Assert.IsTrue(WildlifeRules.BearInDen(new DateTime(2026, 11, 20), lat), $"{lat}° on 20 November");
            }
            var south = WildlifeRules.DenDays(60.0); var north = WildlifeRules.DenDays(70.0);
            Assert.Less(north.enter, south.enter, "in earlier in the north");
            Assert.Greater(north.leave, south.leave, "out later in the north");
            Assert.IsFalse(WildlifeRules.BearInDen(new DateTime(2026, 10, 20), 60.5), "Hedmark: still about on 20 October");
            Assert.IsTrue(WildlifeRules.BearInDen(new DateTime(2026, 10, 20), 69.5), "Finnmark: denned by 20 October");
            Assert.IsFalse(WildlifeRules.BearInDen(new DateTime(2026, 4, 25), 61.3), "Trysil: out by 25 April");
            Assert.IsTrue(WildlifeRules.BearInDen(new DateTime(2026, 4, 25), 69.5), "Pasvik: still in on 25 April");
            Assert.IsFalse(WildlifeRules.BearInDen(new DateTime(2028, 2, 29).AddMonths(5), 61.3), "a leap year date works");
            var trysil = new WildSite(61.31, 12.26, 400f);
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Bear, trysil, Day(Winter)), "no bears in January");
            Assert.Greater(WildlifeRules.Per100Km(ActorKind.Bear, trysil, Day(Summer)), 0f, "bears in July");
        }

        [Test]
        public void ReindeerHerdsAreLowerInSummerAndWildHerdsKeepToTheFjell()
        {
            var karasjok = new WildSite(69.47, 25.51, 130f);
            Assert.Less(WildlifeRules.Per100Km(ActorKind.Reindeer, karasjok, Day(Summer)), WildlifeRules.Per100Km(ActorKind.Reindeer, karasjok, Day(Winter)));
            Assert.AreEqual(WildlifeRules.ReindeerFinnmarkPer100Km, WildlifeRules.Per100Km(ActorKind.Reindeer, karasjok, Day(Winter)), 1e-3f, "the stated rate");
            var tromso = new WildSite(69.65, 18.96, 20f);
            Assert.AreEqual(WildlifeRules.ReindeerHerdingPer100Km, WildlifeRules.Per100Km(ActorKind.Reindeer, tromso, Day(Winter)), 1e-3f);
            var vidda = new WildSite(60.45, 7.6, 1200f);
            var valley = new WildSite(60.45, 7.6, 500f);
            Assert.AreEqual(WildlifeRules.ReindeerWildPer100Km, WildlifeRules.Per100Km(ActorKind.Reindeer, vidda, Day(Winter)), 1e-3f, "above the tree line");
            Assert.Less(WildlifeRules.Per100Km(ActorKind.Reindeer, valley, Day(Winter)), WildlifeRules.ReindeerWildPer100Km * 0.25f, "in the valley");
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Reindeer, new WildSite(59.91, 10.75, 20f), Day(Winter)), "none in Oslo");
        }

        [Test]
        public void WolvesAreRareMostlyAtDuskAndNightAndInTheZone()
        {
            var elverum = new WildSite(60.88, 11.56, 200f);
            var bergen = new WildSite(60.39, 5.32, 20f);
            float zone = WildlifeRules.Per100Km(ActorKind.Wolf, elverum, Dusk(Winter));
            Assert.Greater(zone, WildlifeRules.Per100Km(ActorKind.Wolf, elverum, Day(Winter)) * 3f, "dusk over day");
            Assert.Greater(WildlifeRules.Per100Km(ActorKind.Wolf, elverum, new WildTime(Winter, -30.0)), WildlifeRules.Per100Km(ActorKind.Wolf, elverum, Day(Winter)), "night over day");
            float wanderer = WildlifeRules.Per100Km(ActorKind.Wolf, bergen, Dusk(Winter));
            Assert.Greater(wanderer, 0f, "a wanderer is possible anywhere");
            Assert.Greater(zone, wanderer * 10f);
            Assert.Less(zone, 2f, "a wolf is an event");
            Assert.AreEqual(DayLight.Twilight, WildlifeRules.LightOf(-2));
            Assert.AreEqual(DayLight.Night, WildlifeRules.LightOf(-10));
            Assert.AreEqual(DayLight.Day, WildlifeRules.LightOf(15));
        }

        // ---- Rudolph --------------------------------------------------------------------------------------------

        [Test]
        public void RudolphGlowsOnFivePercentOfTheReindeerInDecemberOnly()
        {
            Assert.IsTrue(WildlifeRules.Rudolph(0.04f, December, false));
            Assert.IsFalse(WildlifeRules.Rudolph(0.06f, December, false));
            Assert.IsFalse(WildlifeRules.Rudolph(0.01f, new DateTime(2026, 11, 30, 23, 0, 0), false), "not in November");
            Assert.IsFalse(WildlifeRules.Rudolph(0.01f, new DateTime(2027, 1, 1, 0, 30, 0), false), "not in January");
            Assert.IsTrue(WildlifeRules.Rudolph(0.9f, Summer, true), "&rudolph forces it");

            var karasjok = new WildSite(69.47, 25.51, 130f);
            int all = 0, red = 0;
            for (int sector = 0; sector < 60; sector++)
                foreach (var p in WildlifeRules.Plan(9, sector, 0, 100000, _ => karasjok, Day(December), ReindeerDense))
                    if (p.Kind == ActorKind.Reindeer) { all++; if (p.RedNose) red++; }
            Assert.Greater(all, 3000, "enough reindeer to count");
            Assert.That(red / (float)all, Is.InRange(0.04f, 0.06f), $"{red} of {all}");
            Assert.IsFalse(WildlifeRules.Plan(9, 0, 0, 100000, _ => karasjok, Day(Winter), ReindeerDense).Any(p => p.RedNose), "no red noses in January");
            Assert.IsTrue(WildlifeRules.Plan(9, 0, 0, 100000, _ => karasjok, new WildTime(Winter, 20, true), ReindeerDense).Where(p => p.Kind == ActorKind.Reindeer).All(p => p.RedNose), "&rudolph: all");
        }

        // ---- rates and determinism ------------------------------------------------------------------------------

        /// <summary>At <paramref name="density"/> (enough animals to count), scaled back to the default density 2.</summary>
        static float EncountersPer100Km(ActorKind kind, WildSite at, WildTime when, int sectors, float density)
        {
            int n = 0;
            for (int sector = 0; sector < sectors; sector++)
                n += WildlifeRules.Plan(17, sector, 0, 100150, _ => at, when, density).Count(p => p.Kind == kind && p.Member == 0);
            return n / (float)sectors * 2f / density;   // each sector plans 100 km (100 .. 100100)
        }

        [Test]
        public void PlannedRatesMatchTheStatedRates()
        {
            var karasjok = new WildSite(69.47, 25.51, 130f);
            Assert.That(EncountersPer100Km(ActorKind.Reindeer, karasjok, Day(Winter), 40, ReindeerDense), Is.InRange(2.5f, 3.5f), "reindeer herds in Finnmark in winter (3)");
            Assert.That(EncountersPer100Km(ActorKind.Reindeer, karasjok, Day(Summer), 40, ReindeerDense), Is.InRange(1.2f, 1.8f), "in summer (1.5)");
            var trysil = new WildSite(61.31, 12.26, 400f);
            Assert.That(EncountersPer100Km(ActorKind.Bear, trysil, Dusk(Summer), 300, BearDense), Is.InRange(0.0375f, 0.0525f), "bears in Trysil at dusk in July (0.045)");
            Assert.AreEqual(0f, EncountersPer100Km(ActorKind.Bear, trysil, Dusk(Winter), 50, BearDense), "no bears in January");
            Assert.That(EncountersPer100Km(ActorKind.Wolf, trysil, Dusk(Winter), 300, BearDense), Is.InRange(0.0238f, 0.0363f), "wolves in the zone at dusk (0.03)");
            Assert.AreEqual(0f, EncountersPer100Km(ActorKind.Reindeer, new WildSite(59.91, 10.75, 20f), Day(Winter), 5, ReindeerDense), "no reindeer in Oslo");
        }

        [Test]
        public void PlansAreSeededAndEachKindHasItsOwnStream()
        {
            var karasjok = new WildSite(69.47, 25.51, 130f);
            string Key(List<SpawnPlan> l) => string.Join(";", l.Select(p => $"{p.Kind}{p.S:0}/{p.Member}/{p.Offset:0.00}/{p.Move}/{p.RedNose}"));
            var a = WildlifeRules.Plan(42, 3, 0, 80000, _ => karasjok, Day(December), ReindeerDense);
            var b = WildlifeRules.Plan(42, 3, 0, 80000, _ => karasjok, Day(December), ReindeerDense);
            var c = WildlifeRules.Plan(43, 3, 0, 80000, _ => karasjok, Day(December), ReindeerDense);
            Assert.AreEqual(Key(a), Key(b), "same seed, sector, route and time: the same animals");
            Assert.AreNotEqual(Key(a), Key(c));
            Assert.AreNotEqual(Key(a), Key(WildlifeRules.Plan(42, 4, 0, 80000, _ => karasjok, Day(December), ReindeerDense)), "another sector");
            // Bears awake (10 October) or denned (25 October) at Karasjok: the reindeer stay exactly where they were.
            var awake = WildlifeRules.Plan(5, 0, 0, 500000, _ => karasjok, new WildTime(new DateTime(2026, 10, 10, 12, 0, 0), 5.0), BearDense).ToList();
            var denned = WildlifeRules.Plan(5, 0, 0, 500000, _ => karasjok, new WildTime(new DateTime(2026, 10, 25, 12, 0, 0), 5.0), BearDense);
            Assert.Greater(awake.Count(p => p.Kind == ActorKind.Bear), 0, "bears about on 10 October");
            Assert.AreEqual(0, denned.Count(p => p.Kind == ActorKind.Bear));
            Assert.AreEqual(Key(awake.Where(p => p.Kind == ActorKind.Reindeer).ToList()), Key(denned.Where(p => p.Kind == ActorKind.Reindeer).ToList()));
            Assert.AreEqual(0, WildlifeRules.Plan(1, 0, 0, 80000, null, Day(Winter), 2f).Count);
            Assert.AreEqual(0, WildlifeRules.Plan(1, 0, 0, 80000, _ => karasjok, Day(Winter), 0f).Count, "density 0");
        }

        [Test]
        public void HerdsPacksAndLoneBears()
        {
            var site = new WildSite(61.31, 12.26, 400f);   // Trysil: bears and wolves
            var finn = new WildSite(69.47, 25.51, 130f);
            var plans = new List<SpawnPlan>();
            var groups = new List<IGrouping<(ActorKind, float), SpawnPlan>>();
            for (int sector = 0; sector < 100; sector++)
                foreach (var one in new[] { WildlifeRules.Plan(3, sector, 0, 100000, _ => site, Dusk(Summer), BearDense), WildlifeRules.Plan(3, sector, 0, 100000, _ => finn, Day(Winter), ReindeerDense) })
                {
                    plans.AddRange(one);
                    groups.AddRange(one.GroupBy(p => (p.Kind, p.S)));
                }
            foreach (var g in groups)
            {
                int n = g.Count();
                var kind = g.Key.Item1;
                if (kind == ActorKind.Reindeer) Assert.That(n, Is.InRange(3, 15), "a reindeer herd of 3-15");
                if (kind == ActorKind.Bear) Assert.AreEqual(1, n, "a bear alone");
                if (kind == ActorKind.Wolf) Assert.That(n, Is.InRange(1, 2), "a wolf alone or a pair");
                Assert.AreEqual(1, g.Select(p => p.Side).Distinct().Count(), "one side of the road");
                Assert.AreEqual(1, g.Count(p => p.Member == 0));
            }
            Assert.IsTrue(plans.Any(p => p.Kind == ActorKind.Wolf && p.Member == 1), "some pairs");
            var moves = new HashSet<ActorMove>(plans.Where(p => p.Kind == ActorKind.Reindeer).Select(p => p.Move));
            Assert.IsTrue(moves.SetEquals(new[] { ActorMove.WalkAndStand, ActorMove.Walk, ActorMove.Graze }), "reindeer stand on the road, cross and graze");
        }

        [Test]
        public void TheRoadKindDoesNotThinThem()
        {
            // Owner 2026-12-11: "Animals should stray where they are distributed independent of roads". Same place, time and seed:
            // the plan is the plan, and every plan passes the game's only filter that is left (not in a tunnel).
            var p = new SpawnPlan { Kind = ActorKind.Reindeer, Side = 1, Offset = 5, SpeedFactor = 1, Trigger = 50 };
            var mgr = new ActorManager(s => new RoadPoint(new float2(0, s), 0f, 3f));
            mgr.AddPlans(new[] { p, new SpawnPlan { Kind = ActorKind.Wolf, S = 10, Side = 1, Offset = 5, SpeedFactor = 1, Trigger = 50 } });
            mgr.Update(0.02f, 0, float2.zero, 0, 1);
            Assert.AreEqual(2, mgr.Live.Count, "no road factor: both spawn");
        }

        // ---- behaviour and hits ---------------------------------------------------------------------------------

        static readonly RoadPoint Road = new RoadPoint(new float2(0, 500), 0f, 3f);

        [Test]
        public void AReindeerHerdWalksIntoTheRoadAndStandsOnTheGround()
        {
            var herd = new List<CrossingActor>();
            for (int m = 0; m < 6; m++)
                herd.Add(new CrossingActor(ActorSpec.Reindeer, new SpawnPlan
                {
                    Kind = ActorKind.Reindeer, S = 500, Side = 1, Offset = 6, Along = m * 3 - 7, Member = m, Lane = (m % 3 - 1) * 0.5f,
                    SpeedFactor = 1, Move = ActorMove.WalkAndStand, Trigger = 250, StandTime = 30,
                }, Road));
            var car = new float2(0, 300);
            for (int i = 0; i < 600; i++)
                foreach (var r in herd)
                {
                    r.Update(1f / 60, car, 0f, 1f);
                    Assert.AreEqual(0f, r.Height, "reindeer do not leap");
                }
            foreach (var r in herd) { Assert.AreEqual(ActorState.Stand, r.State); Assert.IsTrue(r.OnRoad, "standing in the road"); }
            Assert.Greater(herd.Select(r => math.round(r.Pos.x * 10)).Distinct().Count(), 1, "spread across the road, not stacked");
        }

        [Test]
        public void AWolfGallopsAndABearAmblesAcrossOnTheGround()
        {
            foreach (var (spec, move) in new[] { (ActorSpec.Wolf, ActorMove.Bound), (ActorSpec.Bear, ActorMove.Walk) })
            {
                var a = new CrossingActor(spec, new SpawnPlan { Kind = spec.Kind, S = 500, Side = 1, Offset = 6, SpeedFactor = 1, Move = move, Trigger = 200 }, Road);
                float top = 0f;
                for (int i = 0; i < 1200 && a.State != ActorState.Done; i++) { a.Update(1f / 60, new float2(0, 350), 0f, 1f); top = math.max(top, a.Speed); Assert.AreEqual(0f, a.Height); }
                Assert.AreEqual(ActorState.Done, a.State, $"{spec.Kind} crossed");
                Assert.AreEqual(move == ActorMove.Bound ? spec.RunSpeed : spec.WalkSpeed, top, 0.01f);
            }
        }

        [Test]
        public void HitMassesAndSpeedLoss()
        {
            Assert.AreEqual(100f, ActorSpec.Reindeer.Mass);
            Assert.AreEqual(200f, ActorSpec.Bear.Mass);
            Assert.AreEqual(40f, ActorSpec.Wolf.Mass);
            Assert.AreSame(ActorSpec.Reindeer, ActorSpec.For(ActorKind.Reindeer));
            Assert.AreSame(ActorSpec.Bear, ActorSpec.For(ActorKind.Bear));
            Assert.AreSame(ActorSpec.Wolf, ActorSpec.For(ActorKind.Wolf));
            float Loss(float mass)
            {
                var s = new CarState { Yaw = 0f, Vel = CarSim.Forward(0f) * (80f / 3.6f) };
                CarSim.SyncBodyVelocity(ref s);
                CarSim.ApplyAnimalHit(ref s, 1180f, mass, true);
                return 1f - s.SpeedKmh / 80f;
            }
            Assert.Less(Loss(ActorSpec.Wolf.Mass), Loss(ActorSpec.Reindeer.Mass));
            Assert.Less(Loss(ActorSpec.Reindeer.Mass), Loss(ActorSpec.Bear.Mass));
            Assert.Less(Loss(ActorSpec.Bear.Mass), Loss(ActorSpec.Moose.Mass));
            var d = new CarDamage(); d.ApplyAnimal(80f / 3.6f, ActorSpec.Reindeer.Mass);
            var dm = new CarDamage(); dm.ApplyAnimal(80f / 3.6f, ActorSpec.Moose.Mass);
            Assert.Less(d.Total, dm.Total, "a reindeer does less damage than a moose");
            Assert.Greater(d.Total, 0f);
            // The hit event carries the kind's mass and penalty, and a fatal hit scatters the rest of the herd on the ground.
            var mgr = new ActorManager(s => new RoadPoint(new float2(0, s), 0f, 3f));
            ActorHit hit = default;
            mgr.Hit += h => hit = h;
            var herd = new List<SpawnPlan>();
            for (int m = 0; m < 5; m++) herd.Add(new SpawnPlan { Kind = ActorKind.Reindeer, S = 500, Side = 1, Offset = -3, Along = m * 4, Member = m, SpeedFactor = 1, Move = ActorMove.WalkAndStand, Trigger = 400, StandTime = 600 });
            mgr.AddPlans(herd);
            mgr.Update(0.02f, 300, new float2(0, 300), 0f, 1f);
            mgr.Update(0.02f, 499, new float2(0, 499.5f), 22f, 1f, new float2(0, 22f));
            Assert.AreEqual(ActorKind.Reindeer, hit.Kind);
            Assert.AreEqual(100f, hit.Mass);
            Assert.AreEqual(ActorSpec.Reindeer.PenaltySeconds, hit.PenaltySeconds);
            Assert.IsTrue(hit.Fatal);
            for (int i = 0; i < 30; i++) mgr.Update(1f / 60, 499, new float2(0, 499.5f), 0f, 1f);
            Assert.IsTrue(mgr.Live.Where(a => !a.Dead).All(a => a.State == ActorState.Cross && a.Speed > 5f && a.Height == 0f), "the herd gallops off");
        }

        // ---- looks ----------------------------------------------------------------------------------------------

        [TestCase(ActorKind.Reindeer, 1.3f)]
        [TestCase(ActorKind.Bear, 1.1f)]
        [TestCase(ActorKind.Wolf, 2.4f)]
        public void WalkingFeetStayOnTheGround(ActorKind kind, float speed)
        {
            var rig = AnimalRig.For(kind);
            var gait = AnimalGait.For(kind);
            var lifted = new bool[4];
            for (int i = 0; i < 300; i++)
            {
                var p = gait.Step(1f / 60, speed, 0f, -1f);
                float low = float.MaxValue;
                for (int leg = 0; leg < 4; leg++) { float y = rig.Foot(p, leg).y; low = math.min(low, y); if (y > 0.03f) lifted[leg] = true; Assert.Less(y, 0.35f); }
                Assert.AreEqual(0f, low, 1e-4f, "the lowest foot on the ground");
            }
            for (int leg = 0; leg < 4; leg++) Assert.IsTrue(lifted[leg], $"leg {leg} steps");
        }

        [TestCase(ActorKind.Reindeer, true, 1.05f, 1.2f)]
        [TestCase(ActorKind.Reindeer, false, 1.05f, 1.2f)]
        [TestCase(ActorKind.Bear, true, 0.95f, 1.1f)]
        [TestCase(ActorKind.Wolf, true, 0.76f, 0.86f)]
        public void MeshesAreTheRightSize(ActorKind kind, bool bull, float shoulderMin, float shoulderMax)
        {
            var mesh = AnimalView.MeshFor(kind, bull);
            var v = mesh.vertices;
            Assert.Less(mesh.triangles.Length / 3, 4300, "triangle budget");
            Assert.AreEqual(0f, v.Min(p => p.y), 0.02f, "feet on the ground");
            // The shoulder: the highest point of the body over the front legs (antlers, ears and head excluded by x, z).
            var rig = AnimalRig.For(kind);
            float fz = rig.HipPivot[0].z;
            float shoulder = v.Where(p => math.abs(p.z - fz) < 0.08f && math.abs(p.x) < 0.05f).Max(p => p.y);
            Assert.That(shoulder, Is.InRange(shoulderMin, shoulderMax), $"{kind} shoulder height");
            foreach (var w in mesh.boneWeights) Assert.Less(math.max(w.boneIndex0, w.boneIndex1), AnimalRig.Bones);
            if (kind == ActorKind.Reindeer)
            {
                float top = v.Max(p => p.y);
                Assert.Greater(top, bull ? 1.85f : 1.45f, "antlers on both sexes");
                Assert.Less(math.distance((float3)v.OrderByDescending(p => p.z).First(), ReindeerMesh.Nose), 0.05f, "Rudolph's nose at the tip of the muzzle");
            }
        }
    }
}
