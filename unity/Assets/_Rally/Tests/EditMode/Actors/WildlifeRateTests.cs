using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// How often a driver meets each animal on real Norwegian roads (owner 2026-12-17: "There are way to many moose showing at
    /// dovrefjell. A typical 2 hour ride would show 1-2", "same with muskox, they are even more rare than moose", "do this for all
    /// animals"; tasks/plan_20261217_animal_rates.md). The routes (Fixtures/wildlife_routes.txt, make_wildlife_routes.py) carry
    /// the real NVDB 291 stretches, the muskox range and heights every 25 m; the seeded planners run over many seeds at the default
    /// density 2. A 2-hour drive is 140 km.
    /// </summary>
    public class WildlifeRateTests
    {
        const float TwoHoursKm = 140f;
        const float Density = 2f;

        sealed class Route
        {
            public string Flags;
            public readonly List<WildSite> Pts = new List<WildSite>();
            public float Length => Flags.Length * 25f;
            public float Km => Length / 1000f;
            public int Flag(float s) { int i = (int)Math.Round(s / 25f); return i >= 0 && i < Flags.Length ? Flags[i] - '0' : 0; }
            public bool Stretch(float s) => (Flag(s) & 1) != 0;
            public bool MuskoxRange(float s) => (Flag(s) & 2) != 0;
            public float RangeKm => Flags.Count(c => ((c - '0') & 2) != 0) * 0.025f;
            public WildSite Site(float s)
            {
                float k = s / 250f; int i = Mathf.Clamp((int)k, 0, Pts.Count - 1), j = Math.Min(i + 1, Pts.Count - 1); float t = Mathf.Clamp01(k - i);
                WildSite a = Pts[i], b = Pts[j];
                return new WildSite(a.Lat + (b.Lat - a.Lat) * t, a.Lon + (b.Lon - a.Lon) * t, a.Height + (b.Height - a.Height) * t);
            }
        }

        static Dictionary<string, Route> routes;

        static Route R(string name)
        {
            if (routes == null)
            {
                routes = new Dictionary<string, Route>();
                Route r = null;
                foreach (var line in File.ReadLines(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Actors/Fixtures/wildlife_routes.txt")))
                {
                    if (line.StartsWith("route ")) routes[line.Split(' ')[1]] = r = new Route();
                    else if (line.StartsWith("flags ")) r.Flags = line.Substring(6);
                    else if (line.StartsWith("pts "))
                        foreach (var p in line.Substring(4).Split(' '))
                        {
                            var f = p.Split(',');
                            r.Pts.Add(new WildSite(double.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture), float.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture)));
                        }
                }
            }
            return routes[name];
        }

        /// <summary>These rates are for the hand-drawn areas (the bundle's official ones agree to a few km at these places).</summary>
        [SetUp] public void HandDrawnAreas() => WildlifeAreas.Data = null;

        /// <summary>Moose per drive (and those inside the muskox range), muskox herds per drive, share of drives without a muskox, over seeds 1..n.</summary>
        static (double moose, double mooseInRange, double herds, double noMuskox) MooseAndMuskox(Route r, int seeds)
        {
            double moose = 0, inRange = 0, herds = 0, none = 0;
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
            {
                var m = SpawnRules.Plan(seed, 0, 0, r.Length, r.Stretch, Density);
                moose += m.Count;
                inRange += m.Count(p => r.MuskoxRange(p.S));
                int h = SpawnRules.PlanMuskox(seed, 0, 0, r.Length, r.MuskoxRange, Density).Count(p => p.Member == 0);
                herds += h;
                if (h == 0) none++;
            }
            return (moose / seeds, inRange / seeds, herds / seeds, none / seeds);
        }

        /// <summary>Encounters (a herd, a bear, a wolf or a pair) per 100 km of the route, over seeds 1..n.</summary>
        static double Per100Km(Route r, ActorKind kind, WildTime when, int seeds)
        {
            double n = 0;
            for (ulong seed = 1; seed <= (ulong)seeds; seed++)
                n += WildlifeRules.Plan(seed, 0, 0, r.Length, r.Site, when, Density).Count(p => p.Kind == kind && p.Member == 0);
            return n / seeds / r.Km * 100.0;
        }

        static readonly WildTime JanuaryDay = new WildTime(new DateTime(2026, 1, 15, 12, 0, 0), 5.0);
        static readonly WildTime JulyDusk = new WildTime(new DateTime(2026, 7, 15, 23, 0, 0), -2.0);

        [Test]
        public void MooseOneOrTwoPerTwoHourDriveOnDovrefjell()
        {
            var dovre = R("dovre");
            var (moose, _, _, _) = MooseAndMuskox(dovre, 2000);
            double per100 = moose / dovre.Km * 100, per2h = per100 * TwoHoursKm / 100;
            Assert.That(per2h, Is.InRange(1.0, 2.0), $"E6 over Dovrefjell: {per100:0.00} moose per 100 km, {per2h:0.00} per 2-hour drive (was ~62 per 100 km)");
            foreach (var name in new[] { "gudbrand", "vidda", "trysil" })
            {
                var r = R(name);
                double p = MooseAndMuskox(r, 1000).moose / r.Km * 100;
                Assert.That(p * TwoHoursKm / 100, Is.LessThanOrEqualTo(2.0), $"{name}: {p:0.00} moose per 100 km");
            }
            Assert.AreEqual(0.0, MooseAndMuskox(R("finnmark"), 50).moose, "no NVDB stretch on the E6 Alta-Karasjok: no moose");
            // Seeded: the same animals for every player in a room.
            var a = SpawnRules.Plan(77, 0, 0, dovre.Length, dovre.Stretch, Density).Concat(SpawnRules.PlanMuskox(77, 0, 0, dovre.Length, dovre.MuskoxRange, 50f * Density)).ToList();
            var b = SpawnRules.Plan(77, 0, 0, dovre.Length, dovre.Stretch, Density).Concat(SpawnRules.PlanMuskox(77, 0, 0, dovre.Length, dovre.MuskoxRange, 50f * Density)).ToList();
            Assert.AreEqual(string.Join(";", a.Select(p => $"{p.Kind}{p.S}/{p.Move}/{p.Offset}")), string.Join(";", b.Select(p => $"{p.Kind}{p.S}/{p.Move}/{p.Offset}")));
        }

        [Test]
        public void MuskoxAreRarerThanMooseEvenInTheirRange()
        {
            var dovre = R("dovre");
            var (_, mooseInRange, herds, none) = MooseAndMuskox(dovre, 4000);
            double musk100 = herds / dovre.RangeKm * 100, moose100 = mooseInRange / dovre.RangeKm * 100;
            string report = $"E6 over Dovrefjell ({dovre.RangeKm:0.0} km in the range): {herds:0.000} herds per crossing, {none:P0} of crossings without, {musk100:0.00} herds vs {moose100:0.00} moose per 100 km in the range (was ~33 herds per crossing)";
            Assert.That(herds, Is.InRange(0.05, 0.2), report);
            Assert.GreaterOrEqual(none, 0.8, "most crossings show no muskox: " + report);
            Assert.Less(musk100, moose100, "muskox rarer than moose inside the range: " + report);
            Assert.Less(herds / dovre.Km * 100 * TwoHoursKm / 100, MooseAndMuskox(dovre, 2000).moose / dovre.Km * 100 * TwoHoursKm / 100, "and per 2-hour drive");
            Assert.AreEqual(0.0, MooseAndMuskox(R("gudbrand"), 50).herds, "none outside Dovrefjell");
        }

        [Test]
        public void ReindeerBearsAndWolvesAreRareAndInOrder()
        {
            var finnmark = R("finnmark");
            double reindeer = Per100Km(finnmark, ActorKind.Reindeer, JanuaryDay, 200);
            Assert.That(reindeer, Is.InRange(2.5, 4.5), $"reindeer herds on the E6 in Finnmark in January: {reindeer:0.00} per 100 km (was ~36)");
            Assert.GreaterOrEqual(reindeer * TwoHoursKm / 100, 3.0, "fairly common: a few herds a 2-hour drive");
            double wild = Per100Km(R("vidda"), ActorKind.Reindeer, JanuaryDay, 400);
            Assert.That(wild, Is.InRange(0.05, 0.4), $"wild reindeer on Rv7 over Hardangervidda: {wild:0.00} per 100 km (was ~1.9)");

            var trysil = R("trysil");
            double bear = Per100Km(trysil, ActorKind.Bear, JulyDusk, 2000), wolf = Per100Km(trysil, ActorKind.Wolf, JulyDusk, 2000);
            Assert.That(bear, Is.InRange(0.02, 0.07), $"bears on Rv25 to Trysil at dusk in July: {bear:0.000} per 100 km (was ~1.6)");
            Assert.That(wolf, Is.InRange(0.015, 0.05), $"wolves in the wolf zone at dusk: {wolf:0.000} per 100 km (was ~1.2)");
            Assert.Less(bear * TwoHoursKm / 100, 0.1, "most players never see a bear");
            Assert.Less(wolf * TwoHoursKm / 100, 0.1, "nor a wolf");
            Assert.Less(WildlifeRules.Per100Km(ActorKind.Wolf, R("gudbrand").Site(50000), JulyDusk), 0.005f, "a wanderer outside the zone");

            var dovre = R("dovre");
            var mm = MooseAndMuskox(dovre, 2000);
            double moose = mm.moose / dovre.Km * 100, muskox = mm.herds / dovre.RangeKm * 100;
            string order = $"reindeer (Finnmark) {reindeer:0.00} > moose (Dovrefjell) {moose:0.00} > muskox (in range) {muskox:0.00} > bear {bear:0.000}, wolf {wolf:0.000} per 100 km";
            Assert.Greater(reindeer, moose, order);
            Assert.Greater(moose, muskox, order);
            Assert.Greater(muskox, Math.Max(bear, wolf), order);
        }

        // ---- 2026-12-23: sheep, lynx and red foxes (tasks/plan_20261217_more_mammals.md) ----

        static readonly WildTime JulyDay = new WildTime(new DateTime(2026, 7, 15, 13, 0, 0), 40.0);
        static readonly WildTime OctoberDusk = new WildTime(new DateTime(2026, 10, 15, 18, 0, 0), -2.0);

        /// <summary>The stated rate averaged along the route (every 25 m): exact, for kinds too rare to count by planning.</summary>
        static double MeanPer100Km(Route r, ActorKind kind, WildTime when)
        {
            double sum = 0; int n = 0;
            for (float s = 0; s < r.Length; s += 25f, n++) sum += WildlifeRules.Per100Km(kind, r.Site(s), when);
            return sum / n;
        }

        [Test]
        public void SheepLynxAndFoxesAtRealRates()
        {
            Route dovre = R("dovre"), valley = R("gudbrand"), trysil = R("trysil");
            double sheep = Per100Km(dovre, ActorKind.Sheep, JulyDay, 400), sheepValley = Per100Km(valley, ActorKind.Sheep, JulyDay, 400);
            double fox = Per100Km(valley, ActorKind.Fox, JulyDusk, 400), foxDay = MeanPer100Km(valley, ActorKind.Fox, JulyDay);
            double moose = MooseAndMuskox(dovre, 2000).moose / dovre.Km * 100, muskox = MooseAndMuskox(dovre, 2000).herds / dovre.RangeKm * 100;
            string report = $"per 100 km: sheep flocks on the E6 over Dovrefjell in July {sheep:0.00}, in Gudbrandsdalen {sheepValley:0.00}; fox in Gudbrandsdalen at dusk {fox:0.00}, by day {foxDay:0.00}; moose {moose:0.00}, muskox {muskox:0.00}";
            TestContext.WriteLine(report);
            Assert.That(sheep, Is.InRange(2.5, 4.5), "sheep common on the summer fjell: " + report);
            Assert.Less(sheepValley, sheep, "fewer in the valleys: " + report);
            Assert.That(fox, Is.InRange(1.7, 2.8), "foxes fairly common at dusk: " + report);
            Assert.Less(foxDay, 0.5, "seldom by day: " + report);
            Assert.Greater(sheep, moose, report);
            foreach (var name in new[] { "dovre", "gudbrand", "vidda", "finnmark", "trysil" })
                foreach (var when in new[] { JanuaryDay, OctoberDusk })
                    Assert.AreEqual(0.0, MeanPer100Km(R(name), ActorKind.Sheep, when), $"no sheep out in winter or late autumn ({name})");
            foreach (var when in new[] { JanuaryDay, JulyDay, JulyDusk })
            {
                double lynx = MeanPer100Km(trysil, ActorKind.Lynx, when), bear = MeanPer100Km(trysil, ActorKind.Bear, when), wolf = MeanPer100Km(trysil, ActorKind.Wolf, when);
                if (when.Local.Month == 7) Assert.Less(lynx, bear, $"lynx {lynx:0.0000} < bear {bear:0.0000} on Rv25 (bears den in winter)");
                Assert.Less(lynx, wolf, $"lynx {lynx:0.0000} < wolf {wolf:0.0000} on Rv25");
                Assert.Less(lynx, muskox, "rarer than the muskox in its range");
                Assert.Greater(lynx, 0.0);
            }
        }

        /// <summary>
        /// Every animal of the older kinds on the five routes, as planned before sheep, lynx and foxes came (counted on main 3c70fa4): kind,
        /// place, member, side, move and sex, hashed. A new kind has its own stream and must not move another kind's animals.
        /// </summary>
        [TestCaseSource(nameof(OlderAnimals))]
        public void TheOlderAnimalsStandWhereTheyStood(string name, string expected)
        {
            var r = R(name);
            uint h = 2166136261u; int n = 0;
            foreach (var when in new[] { JanuaryDay, JulyDusk })
                for (ulong seed = 1; seed <= 20; seed++)
                    foreach (var p in WildlifeRules.Plan(seed, 0, 0, r.Length, r.Site, when, 8f))
                    {
                        if (p.Kind > ActorKind.RedDeer) continue;
                        n++;
                        foreach (int x in new[] { (int)p.Kind, Mathf.RoundToInt(p.S), p.Member, p.Side > 0f ? 1 : 0, (int)p.Move, p.Bull ? 1 : 0 }) h = (h ^ (uint)x) * 16777619u;
                    }
            Assert.AreEqual(expected, $"{n} {h:x8}");
        }

        static readonly object[] OlderAnimals =
        {
            new object[] { "dovre", "1533 74dd0402" },
            new object[] { "gudbrand", "8051 36b51327" },
            new object[] { "vidda", "4930 28c40748" },
            new object[] { "finnmark", "11108 de6984be" },
            new object[] { "trysil", "3470 3797c233" },
        };
    }
}
