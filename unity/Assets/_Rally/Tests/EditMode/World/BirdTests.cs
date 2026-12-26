using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Birds (tasks/plan_20261217_birds.md): eagles only where they belong, pigeons and sparrows only in built-up places, no
    /// songbirds at night, the season, rate bands per species, determinism, the placement in a made-up world (never in a house or
    /// the water, tits in real trees, gulls on the sea), take-offs from the car, and the models.
    /// </summary>
    public class BirdTests
    {
        static readonly DateTime June = new DateTime(2026, 6, 15, 12, 0, 0), January = new DateTime(2026, 1, 15, 12, 0, 0);

        static BirdSite Site(double lat = 61, float ground = 100, float sea = BirdRules.FarSea, float forest = 0.1f, int houses = 0, int around = 0,
            float share = 0f, bool field = false, bool water = false, float relief = 0f, float treeLine = 900f, float wet = -1f, float seaShare = -1f)
            => new BirdSite { Lat = lat, GroundM = ground, SeaM = sea, Forest = forest, Houses = houses, HousesAround = around, BuiltShare = share, Field = field, Water = water, ReliefM = relief, TreeLineM = treeLine,
                WaterShare = wet >= 0f ? wet : water ? 1f : 0f, SeaShare = seaShare >= 0f ? seaShare : water && sea <= 0f ? 1f : 0f };

        static BirdSite City => Site(lat: 59.91, ground: 10, houses: 12, around: 90, share: 0.35f);
        static BirdSite Village => Site(houses: 3, around: 20, share: 0.06f);
        static BirdSite Farm => Site(houses: 2, around: 4, share: 0.02f, field: true);
        static BirdSite Forest => Site(forest: 0.7f);
        static BirdSite Field => Site(field: true);
        static BirdSite Mountain => Site(ground: 1300, relief: 400);
        static BirdSite Sea => Site(ground: 0, sea: 0, water: true);
        static BirdSite Lake => Site(ground: 120, sea: 30000, water: true, wet: 1f, seaShare: 0f);

        // --- where: eagles -------------------------------------------------------------------------------------------------

        [Test]
        public void WhiteTailedEaglesOnlyNearTheCoast()
        {
            Assert.Greater(BirdRules.SeaEagleChance(Site(lat: 68.1, ground: 40, sea: 400)), 0f, "Lofoten shore");
            Assert.Greater(BirdRules.SeaEagleChance(Site(lat: 60.4, ground: 80, sea: 1500)), 0f, "west coast");
            Assert.AreEqual(0f, BirdRules.SeaEagleChance(Site(lat: 68.1, ground: 300, sea: 8000)), "inland");
            Assert.AreEqual(0f, BirdRules.SeaEagleChance(Site(lat: 61.5, ground: 1200, sea: 2000)), "high mountain by a fjord");
            Assert.Greater(BirdRules.SeaEagleChance(Site(lat: 68, sea: 300, ground: 20)), BirdRules.SeaEagleChance(Site(lat: 59.0, sea: 300, ground: 20)), "commoner in the north than on the Skagerrak");
            // whatever the slot, an inland cell never gets a white-tailed eagle (density 50 so eagles are common)
            var inland = Site(lat: 62, ground: 700, sea: 30000, relief: 500);
            int golden = 0;
            for (long slot = 0; slot < 5000; slot++)
                if (BirdRules.PlanEagle(10, 20, slot, inland, 50f, out var e))
                {
                    Assert.AreNotEqual(BirdSpecies.WhiteTailedEagle, e.Species, "white-tailed eagle inland");
                    golden++;
                }
            Assert.Greater(golden, 0);
        }

        [Test]
        public void GoldenEaglesInlandAndInTheMountains()
        {
            Assert.Greater(BirdRules.GoldenEagleChance(Mountain), 0f, "inland mountains");
            Assert.Greater(BirdRules.GoldenEagleChance(Site(ground: 250, relief: 600, sea: 20000)), 0f, "a deep inland valley (relief)");
            Assert.Greater(BirdRules.GoldenEagleChance(Site(lat: 69.5, ground: 450, sea: 1200, relief: 500)), 0f, "the north's coastal mountains");
            Assert.AreEqual(0f, BirdRules.GoldenEagleChance(Site(lat: 60.4, ground: 20, sea: 300)), "coastal lowland in the south");
            Assert.AreEqual(0f, BirdRules.GoldenEagleChance(Site(lat: 60, ground: 120, sea: 20000, relief: 60)), "flat inland lowland");
            Assert.AreEqual(0f, BirdRules.GoldenEagleChance(Site(lat: 61, ground: 400, sea: 20000, houses: 10, around: 80, share: 0.3f)), "a city");
            var coast = Site(lat: 63.4, ground: 15, sea: 200);
            for (long slot = 0; slot < 5000; slot++)
                if (BirdRules.PlanEagle(3, 4, slot, coast, 50f, out var e)) Assert.AreEqual(BirdSpecies.WhiteTailedEagle, e.Species, "golden eagle on a coastal lowland");
        }

        // --- where: town birds -------------------------------------------------------------------------------------------

        [Test]
        public void PigeonsAndSparrowsOnlyInBuiltUpAreas()
        {
            foreach (var (name, s) in new[] { ("forest", Forest), ("field", Field), ("mountain", Mountain), ("sea", Sea), ("open", Site()) })
            {
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Pigeon, s, June), name + " pigeons");
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Sparrow, s, June), name + " sparrows");
                var groups = new List<BirdGroup>();
                for (int i = 0; i < 2000; i++) BirdRules.PlanCell(i, 7, s, June, 50f, groups);
                foreach (var g in groups)
                    Assert.IsTrue(g.Species != BirdSpecies.Pigeon && g.Species != BirdSpecies.Sparrow, $"{name}: {g.Species}");
            }
            Assert.Greater(BirdRules.Rate(BirdSpecies.Pigeon, City, June), 0f, "pigeons in the city");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Pigeon, Village, June), "no pigeons in a village");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Sparrow, Village, June), 0f, "sparrows in a village");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Sparrow, Farm, June), 0f, "sparrows at a farm");
            Assert.AreEqual(BirdHabitat.City, BirdRules.HabitatOf(City));
            Assert.AreEqual(BirdHabitat.Town, BirdRules.HabitatOf(Village));
        }

        [Test]
        public void TitsInGardensAndWoodsNotAboveTheTreeLine()
        {
            Assert.Greater(BirdRules.Rate(BirdSpecies.Tit, Village, June), BirdRules.Rate(BirdSpecies.Tit, Forest, June), "gardens over woods");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Tit, Forest, June), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Tit, Mountain, June), "bare mountain");
        }

        [Test]
        public void GullsOnTheCoastInlandOnlyInSummer()
        {
            var shore = Site(lat: 68.1, ground: 5, sea: 100, houses: 2, around: 14);
            var inlandTown = Village;
            Assert.Greater(BirdRules.Rate(BirdSpecies.Gull, shore, June), 5f * BirdRules.Rate(BirdSpecies.Gull, inlandTown, June), "coast first");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Gull, shore, January), 0f, "coastal gulls stay all year");
            Assert.Greater(BirdRules.Rate(BirdSpecies.CommonGull, inlandTown, June), 0f, "common gulls inland in summer");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Gull, inlandTown, June), "not herring gulls");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.CommonGull, inlandTown, January), "no gulls inland in winter (migrants gone)");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Gull, Forest, June), "none in the woods");
        }

        // --- when ---------------------------------------------------------------------------------------------------------

        [Test]
        public void NoSongbirdsAtNight()
        {
            foreach (var sp in new[] { BirdSpecies.Tit, BirdSpecies.Sparrow, BirdSpecies.Pigeon, BirdSpecies.Chaffinch, BirdSpecies.Fieldfare, BirdSpecies.Wagtail, BirdSpecies.Swallow })
            {
                Assert.AreEqual(0f, BirdRules.Activity(sp, -20f, 1), $"{sp} in the dark");
                Assert.AreEqual(0f, BirdRules.Activity(sp, -10f, 18), $"{sp} after dusk");
                Assert.AreEqual(0f, BirdRules.Activity(sp, 4f, 0), $"{sp} at midnight under the midnight sun");
                Assert.AreEqual(1f, BirdRules.Activity(sp, 30f, 12), $"{sp} at noon");
            }
            Assert.AreEqual(0f, BirdRules.Activity(BirdSpecies.HoodedCrow, -12f, 2), "crows roost at night");
            Assert.AreEqual(0f, BirdRules.Activity(BirdSpecies.GoldenEagle, -1f, 9), "eagles soar only with the sun up");
            Assert.Greater(BirdRules.Activity(BirdSpecies.HoodedCrow, 4f, 0), 0f, "crows about under the midnight sun");
            // every planned songbird group is in at night, whatever its wake threshold
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 500; i++) BirdRules.PlanCell(i, 1, Village, June, 20f, groups);
            var night = new BirdTime(new DateTime(2026, 12, 15, 1, 0, 0), -45f);
            var midnightSun = new BirdTime(new DateTime(2026, 6, 21, 23, 30, 0), 3.5f);
            int songbirds = 0;
            foreach (var g in groups)
            {
                if (!BirdRules.Owl(g.Species)) Assert.IsFalse(BirdRules.Out(g, night), $"{g.Species} out at night");
                if (!BirdRules.Songbird(g.Species)) continue;
                songbirds++;
                Assert.IsFalse(BirdRules.Out(g, midnightSun), $"{g.Species} out at 23:30");
            }
            Assert.Greater(songbirds, 100);
        }

        [Test]
        public void WinterHasResidentsOnlyAndFewerSmallBirdsInTheWoods()
        {
            Assert.IsTrue(BirdRules.Winter(Village, January)); Assert.IsFalse(BirdRules.Winter(Village, June));
            foreach (var sp in new[] { BirdSpecies.HoodedCrow, BirdSpecies.Pigeon, BirdSpecies.Sparrow, BirdSpecies.Tit })
                Assert.Greater(BirdRules.Rate(sp, City, January), 0f, $"{sp} stays in winter");
            Assert.Less(BirdRules.Rate(BirdSpecies.Tit, Forest, January), BirdRules.Rate(BirdSpecies.Tit, Forest, June), "fewer tits in the winter woods");
            Assert.Less(BirdRules.Rate(BirdSpecies.HoodedCrow, Site(lat: 69.5, sea: 60000), January), BirdRules.Rate(BirdSpecies.HoodedCrow, Site(lat: 69.5, sea: 60000), June), "inland north crows leave in winter");
            Assert.Greater(BirdRules.SeaEagleChance(Site(lat: 67, sea: 100, ground: 10)), 0f, "eagles stay (no season in the chance)");
        }

        // --- the owner's second list: kestrel, more passerines, ducks ------------------------------------------------------

        [Test]
        public void KestrelOnlyInSummerOverOpenLand()
        {
            var farm = Site(field: true, houses: 1, around: 2);
            Assert.Greater(BirdRules.Rate(BirdSpecies.Kestrel, farm, June), 0f, "farmland in June");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Kestrel, Mountain, June), 0f, "moorland in June");
            foreach (var m in new[] { 1, 2, 3, 10, 11, 12 })   // the first arrive in April (2026-12-23: by latitude and height)
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Kestrel, farm, new DateTime(2026, m, 15)), $"kestrel in month {m}");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Kestrel, City, June), "not over the city");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Kestrel, Forest, June), "not over the closed forest");
            Assert.AreEqual(0f, BirdRules.Activity(BirdSpecies.Kestrel, -3f, 22), "hunts by daylight");
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 3000; i++) BirdRules.PlanCell(i, 3, farm, January, 50f, groups);
            Assert.IsFalse(groups.Exists(g => g.Species == BirdSpecies.Kestrel), "no kestrel planned in January");
            groups.Clear();
            for (int i = 0; i < 3000; i++) BirdRules.PlanCell(i, 3, farm, June, 50f, groups);
            Assert.IsTrue(groups.Exists(g => g.Species == BirdSpecies.Kestrel && g.Mode == BirdMode.Hovering), "kestrels hover in June");
        }

        [Test]
        public void SummerVisitorsGoneInWinterResidentsStay()
        {
            var farm = Site(field: true, houses: 2, around: 4);
            foreach (var sp in new[] { BirdSpecies.Chaffinch, BirdSpecies.Fieldfare, BirdSpecies.Wagtail, BirdSpecies.Swallow, BirdSpecies.Kestrel })
            {
                float summer = math.max(BirdRules.Rate(sp, farm, June), math.max(BirdRules.Rate(sp, Forest, June), BirdRules.Rate(sp, Village, June)));
                Assert.Greater(summer, 0f, $"{sp} in June");
                foreach (var s in new[] { farm, Forest, Village, City })
                    Assert.AreEqual(0f, BirdRules.Rate(sp, s, January), $"{sp} in January (a migrant)");
            }
            Assert.Greater(BirdRules.Rate(BirdSpecies.Magpie, Village, January), 0f, "magpies all year");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Mallard, Lake, January), 0f, "mallards all year (on open water)");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Eider, Sea, January), 0f, "eiders all year");
            // summer is the busiest season: every kind of place has more birds in June than in January
            foreach (var (name, s) in new[] { ("village", Village), ("farm", farm), ("forest", Forest) })
            {
                double jun = 0, jan = 0;
                for (int k = 0; k < BirdRules.SpeciesCount; k++)
                {
                    var sp = (BirdSpecies)k;
                    var (lo, hi) = BirdRules.GroupSize(sp, s, false);
                    jun += BirdRules.Rate(sp, s, June) * (lo + hi) * 0.5;
                    var (wlo, whi) = BirdRules.GroupSize(sp, s, true);
                    jan += BirdRules.Rate(sp, s, January) * (wlo + whi) * 0.5;
                }
                Assert.Greater(jun, jan * 1.19,   /* 1.2 until the hawks and owls of 2026-12-24 came to the villages in winter */
                    $"{name}: June {jun:0.0} vs January {jan:0.0} birds per km²");
            }
        }

        [Test]
        public void MagpiesOnlyNearHouses()
        {
            foreach (var s in new[] { Forest, Field, Mountain, Sea, Site() })
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Magpie, s, June));
            Assert.Greater(BirdRules.Rate(BirdSpecies.Magpie, Village, June), 0f);
        }

        [Test]
        public void DucksOnlyOnWaterEidersOnlyOnTheSea()
        {
            foreach (var s in new[] { Village, Forest, Field, Mountain, City })
            {
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Mallard, s, June), "mallard on land");
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Eider, s, June), "eider on land");
            }
            Assert.Greater(BirdRules.Rate(BirdSpecies.Mallard, Lake, June), BirdRules.Rate(BirdSpecies.Mallard, Sea, June), "mallards on lakes first");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Eider, Lake, June), "no eiders on a lake");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Eider, Sea, June), 0f, "eiders at sea");
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 500; i++) BirdRules.PlanCell(i, 9, Lake, June, 10f, groups);
            Assert.IsTrue(groups.Exists(g => g.Species == BirdSpecies.Mallard));
            foreach (var g in groups) if (BirdRules.Duck(g.Species)) Assert.AreEqual(BirdMode.Water, g.Mode, "ducks sit on the water");
        }

        // --- rates --------------------------------------------------------------------------------------------------------

        /// <summary>Mean birds of a species in the cells of a strip <paramref name="widthM"/> wide along <paramref name="km"/> of road, over days.</summary>
        static double MeanBirds(BirdSpecies sp, BirdSite s, DateTime from, double km, float widthM, int days)
        {
            int across = (int)math.ceil(widthM / BirdRules.Cell), along = (int)math.ceil(km * 1000 / BirdRules.Cell);
            long total = 0;
            var groups = new List<BirdGroup>();
            for (int d = 0; d < days; d++)
                for (int j = 0; j < along; j++)
                    for (int i = 0; i < across; i++)
                    {
                        groups.Clear();
                        BirdRules.PlanCell(i, j, s, from.AddDays(d), 1f, groups);
                        foreach (var g in groups) if (g.Species == sp) total += g.Count;
                    }
            return total / (double)days * (widthM / (across * BirdRules.Cell));   // the strip's share of the whole cells counted
        }

        [Test]
        public void RateBandsPerSpecies()
        {
            // 10 km through a village, birds within the species' draw range on both sides of the road
            double crows = MeanBirds(BirdSpecies.HoodedCrow, Village, June, 10, 2 * BirdRules.DrawM(BirdSpecies.HoodedCrow), 30);
            double sparrows = MeanBirds(BirdSpecies.Sparrow, Village, June, 10, 2 * BirdRules.DrawM(BirdSpecies.Sparrow), 30);
            double tits = MeanBirds(BirdSpecies.Tit, Village, June, 10, 2 * BirdRules.DrawM(BirdSpecies.Tit), 30);
            double pigeons = MeanBirds(BirdSpecies.Pigeon, City, June, 2, 2 * BirdRules.DrawM(BirdSpecies.Pigeon), 30);
            double woodCrows = MeanBirds(BirdSpecies.HoodedCrow, Forest, June, 10, 2 * BirdRules.DrawM(BirdSpecies.HoodedCrow), 30);
            TestContext.WriteLine($"10 km village: {crows:0.0} crows, {sparrows:0.0} sparrows, {tits:0.0} tits; 2 km city: {pigeons:0.0} pigeons; 10 km forest: {woodCrows:0.0} crows");
            Assert.That(crows, Is.InRange(10.0, 60.0), "crows passed in 10 km of village");
            Assert.That(sparrows, Is.InRange(10.0, 80.0), "sparrows passed in 10 km of village");
            Assert.That(tits, Is.InRange(3.0, 40.0), "tits passed in 10 km of village");
            Assert.That(pigeons, Is.InRange(20.0, 150.0), "pigeons passed in 2 km of city");
            Assert.That(woodCrows, Is.InRange(0.5, 10.0), "crows passed in 10 km of forest");
            var farm = Site(field: true, houses: 2, around: 4);
            double kestrels = MeanBirds(BirdSpecies.Kestrel, farm, June, 10, 2 * BirdRules.DrawM(BirdSpecies.Kestrel), 60);
            double fieldfares = MeanBirds(BirdSpecies.Fieldfare, farm, June, 10, 2 * BirdRules.DrawM(BirdSpecies.Fieldfare), 30);
            double chaffinches = MeanBirds(BirdSpecies.Chaffinch, Forest, June, 10, 2 * BirdRules.DrawM(BirdSpecies.Chaffinch), 30);
            double mallards = MeanBirds(BirdSpecies.Mallard, Lake, June, 1, 1000, 30);
            double eiders = MeanBirds(BirdSpecies.Eider, Sea, June, 1, 1000, 30);
            TestContext.WriteLine($"10 km farmland: {kestrels:0.0} kestrels, {fieldfares:0.0} fieldfares; 10 km forest: {chaffinches:0.0} chaffinches; per km² of lake {mallards:0.0} mallards, of sea {eiders:0.0} eiders");
            Assert.That(kestrels, Is.InRange(0.2, 3.0), "kestrels are uncommon");
            Assert.That(fieldfares, Is.InRange(15.0, 120.0), "fieldfares on the fields in summer");
            Assert.That(chaffinches, Is.InRange(6.0, 30.0), "chaffinches in the woods (they share them with warblers, robins and others since 2026-12-23)");
            Assert.That(mallards, Is.InRange(5.0, 40.0), "mallards per km² of lake");
            Assert.That(eiders, Is.InRange(10.0, 100.0), "eiders per km² of coastal sea");
        }

        /// <summary>Share of one-hour drives (60 km at 60 km/h, a 2 km eagle cell every 2 min, random start time) with an eagle in a cell passed.</summary>
        static double DrivesWithEagle(BirdSite s, BirdSpecies sp, int drives = 2000)
        {
            int with = 0;
            var r = new RallyRandom(77);
            for (int d = 0; d < drives; d++)
            {
                double t0 = r.Range(0f, 3e7f);
                bool seen = false;
                for (int c = 0; c < 30 && !seen; c++)
                {
                    long slot = (long)math.floor((t0 + c * 120.0) / BirdRules.EagleSlot);
                    seen = BirdRules.PlanEagle(1000 + d * 31 + c, 5000 + d, slot, s, 1f, out var e) && e.Species == sp;
                }
                if (seen) with++;
            }
            return with / (double)drives;
        }

        [Test]
        public void EaglesAreRareMostDrivesShowNone()
        {
            double lofoten = DrivesWithEagle(Site(lat: 68.1, ground: 30, sea: 500), BirdSpecies.WhiteTailedEagle);
            double south = DrivesWithEagle(Site(lat: 58.9, ground: 30, sea: 500), BirdSpecies.WhiteTailedEagle);
            double mountain = DrivesWithEagle(Site(lat: 61.5, ground: 1000, sea: 40000, relief: 500), BirdSpecies.GoldenEagle);
            double lowland = DrivesWithEagle(Site(lat: 60.5, ground: 150, sea: 40000, relief: 80), BirdSpecies.GoldenEagle);
            TestContext.WriteLine($"an hour's drive with an eagle: Lofoten coast {lofoten:P0} (white-tailed), Skagerrak {south:P0}, mountains {mountain:P0} (golden), inland lowland {lowland:P0}");
            Assert.That(lofoten, Is.InRange(0.30, 0.70), "a coastal drive in the north may show one white-tailed eagle");
            Assert.That(south, Is.LessThan(lofoten / 2), "rarer on the Skagerrak");
            Assert.That(mountain, Is.InRange(0.08, 0.35), "most mountain drives show no golden eagle");
            Assert.AreEqual(0.0, lowland, "no golden eagles over flat lowland");
        }

        // --- determinism --------------------------------------------------------------------------------------------------

        [Test]
        public void PlansAreDeterministic()
        {
            var a = new List<BirdGroup>(); var b = new List<BirdGroup>(); var c = new List<BirdGroup>();
            for (int i = 0; i < 300; i++) { BirdRules.PlanCell(i, -3, Village, June, 3f, a); BirdRules.PlanCell(i, -3, Village, June, 3f, b); BirdRules.PlanCell(i, -3, Village, June.AddDays(1), 3f, c); }
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].Seed, b[i].Seed); Assert.AreEqual(a[i].U, b[i].U); Assert.AreEqual(a[i].Count, b[i].Count); Assert.AreEqual(a[i].Mode, b[i].Mode); }
            Assert.IsTrue(a.Count != c.Count || a[0].Seed != c[0].Seed, "another day, other birds");
            // eagles from the cell and the slot alone
            var coast = Site(lat: 66, sea: 100, ground: 10);
            for (long s = 0; s < 200; s++)
            {
                bool x = BirdRules.PlanEagle(7, 9, s, coast, 10f, out var e1), y = BirdRules.PlanEagle(7, 9, s, coast, 10f, out var e2);
                Assert.AreEqual(x, y);
                if (x) { Assert.AreEqual(e1.Seed, e2.Seed); Assert.AreEqual(e1.From, e2.From); }
            }
        }

        [Test]
        public void EaglesDriftInFromAfarAndOut()
        {
            var coast = Site(lat: 66, sea: 100, ground: 10);
            int checkedPlans = 0;
            for (long s = 0; s < 3000 && checkedPlans < 20; s++)
            {
                if (!BirdRules.PlanEagle(1, 2, s, coast, 50f, out var e)) continue;
                checkedPlans++;
                Assert.IsTrue(BirdRules.EagleCentre(e, e.Start + 0.01f, out var first));
                Assert.Greater(math.length(first), 1200f, "enters from afar");
                Assert.IsTrue(BirdRules.EagleCentre(e, e.Start + e.Length * 0.5f, out var mid));
                Assert.Less(math.length(mid), 700f, "circles near its cell in the middle of the slot");
                Assert.IsFalse(BirdRules.EagleCentre(e, e.Start - 1f, out _));
                Assert.LessOrEqual(e.Start + e.Length, BirdRules.EagleSlot, "gone before the slot ends");
            }
            Assert.AreEqual(20, checkedPlans);
        }

        // --- the layer in a made-up world ---------------------------------------------------------------------------------

        /// <summary>
        /// Sea south of N 0; land at 10 m north of it; a town of 15 m houses every 25 m in E 0–1024, N 256–1280; a road along N 1500
        /// (half width 3 m); a birch every 30 m in E 1100–1600, N 200–1400.
        /// </summary>
        // 2026-12-21 QUALITY ladder: the full-birds step draws half the groups (the same half: by seed) and half the cap.
        [Test]
        public void HalfTheBirdsFromTheFullBirdsStep()
        {
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 500; i++) BirdRules.PlanCell(i, 5, Village, June, 20f, groups);
            int kept = 0;
            foreach (var g in groups) { Assert.IsTrue(BirdRules.Kept(g, 1f)); if (BirdRules.Kept(g, 0.5f)) kept++; }
            Assert.Greater(groups.Count, 200);
            Assert.AreEqual(0.5, kept / (double)groups.Count, 0.08, "about half kept");
            Assert.AreEqual(BirdLayer.MaxDrawn, BirdLayer.DrawCap(false, 1f));
            Assert.AreEqual(BirdLayer.MaxDrawn / 2, BirdLayer.DrawCap(false, Rally.Core.QualityLadder.BirdShare((int)Rally.Core.QualityFeature.FullBirds + 1)));
            Assert.AreEqual(BirdLayer.NearMaxDrawn / 2, BirdLayer.DrawCap(true, 0.5f));
        }

        internal sealed class TestWorld : IBirdWorld
        {
            public readonly List<FootprintBox> Houses = new List<FootprintBox>();
            public readonly List<double2> Trees = new List<double2>();
            public const float TreeH = 12f, RoadN = 1500f, RoadHalf = 3f;
            public bool AllRoad, LakeFrozen, Conifers;
            /// <summary>A lake (surface 10.4 m) in E 2200–2600, N 200–600.</summary>
            public static bool InLake(Utm33 p) => p.E > 2200 && p.E < 2600 && p.N > 200 && p.N < 600;
            public TestWorld()
            {
                for (double n = 256 + 12.5; n < 1280; n += 25) for (double e = 12.5; e < 1024; e += 25) Houses.Add(new FootprintBox { Centre = new double2(e, n), HalfLength = 7.5f, HalfWidth = 7.5f, Height = 9f });
                for (double n = 200; n < 1400; n += 30) for (double e = 1100; e < 1600; e += 30) Trees.Add(new double2(e, n));
            }
            /// <summary>The tiles in the south, with the sea, are still loading.</summary>
            public bool SouthLate;
            public bool Ready(Utm33 p) => !(SouthLate && p.N < 0);
            /// <summary>The heights have not come: all is sea.</summary>
            public bool Flooded;
            public float Top(Utm33 p) => p.N < 0 || Flooded ? 0f : 10f;
            public float Natural(Utm33 p) => p.N < 0 || Flooded ? 0f : 10f;
            public int Sea(Utm33 p) => !Ready(p) ? -1 : p.N < 0 || Flooded ? 1 : 0;
            public int Alpine(Utm33 p) => 0;
            public bool Wet(Utm33 p) => p.N < 0 || Flooded || InLake(p);
            public bool OpenWater(Utm33 p, out float surface, out bool sea)
            {
                sea = p.N < 0 || Flooded; surface = sea ? Rally.World.Water.SeaLevel : 10.4f;
                return sea || (InLake(p) && !LakeFrozen);
            }
            public float TreeLine(Utm33 p) => 900f;
            public float Forest(Utm33 p, out bool field) { field = p.E > 2000; return p.E > 1100 && p.E < 1600 ? 0.5f : 0.05f; }
            public int Stand(Utm33 p) => LandcoverSplat.SpeciesSpruce;
            public bool HouseCell(long cx, long cy, out int count, out float area)
            {
                count = 0; area = 0f;
                foreach (var h in Houses)
                    if ((long)math.floor(h.Centre.x / BirdRules.Cell) == cx && (long)math.floor(h.Centre.y / BirdRules.Cell) == cy) { count++; area += 4 * h.HalfLength * h.HalfWidth; }
                return true;
            }
            public bool InHouse(Utm33 p, float margin)
            {
                foreach (var h in Houses) if (math.abs(p.E - h.Centre.x) < h.HalfLength + margin && math.abs(p.N - h.Centre.y) < h.HalfWidth + margin) return true;
                return false;
            }
            public float RoofsOnRing(Utm33 c, float radius, float half)
            {
                float top = float.MinValue;
                foreach (var h in Houses) if (math.abs(math.distance(h.Centre, new double2(c.E, c.N)) - radius) <= half + math.length(new float2(h.HalfLength, h.HalfWidth))) top = math.max(top, 10f + h.Height);
                return top;
            }
            public float Roof(Utm33 p)
            {
                foreach (var h in Houses) if (math.abs(p.E - h.Centre.x) < h.HalfLength + 1 && math.abs(p.N - h.Centre.y) < h.HalfWidth + 1) return 10f + h.Height;
                return float.NaN;
            }
            public bool OnRoad(Utm33 p) => AllRoad || math.abs(p.N - RoadN) <= RoadHalf + 1.5f;
            public bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres)
            {
                double d = AllRoad ? 0.5 : p.N - RoadN;
                toVerge = new double2(0, d >= 0 ? 1 : -1);
                metres = (float)(RoadHalf - math.abs(d)) + 2f;
                return math.abs(d) <= RoadHalf;
            }
            public bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown, bool broadleaf = false)
            {
                trunk = default; groundY = 10f; height = TreeH; crown = TreeH * 0.24f;
                if (broadleaf && Conifers) return false;
                double best = (double)radius * radius; bool found = false;
                foreach (var t in Trees) { double d = math.distancesq(t, new double2(p.E, p.N)); if (d <= best) { best = d; trunk = t; found = true; } }
                return found;
            }
        }

        static List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)> Plan(BirdLayer layer, Utm33 focus)
        {
            layer.SetDate(June);
            layer.Update(focus, 1000, new Utm33(-99999, -99999), 0f, timed: false);
            var groups = new List<(BirdSpecies, BirdMode, double2, BirdHabitat, BirdSite, double2[], float[])>();
            layer.Groups(groups);
            return groups;
        }

        [Test]
        public void LayerPlacesBirdsNeverInHousesOrWaterTitsInTreesGullsOnTheSea()
        {
            var w = new TestWorld();
            var layer = new BirdLayer(w) { Density = 25f };
            try
            {
                var all = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                foreach (var f in new[] { new Utm33(500, 700), new Utm33(1300, 800), new Utm33(500, 50), new Utm33(2400, 400) })
                {
                    layer.Dispose();
                    layer = new BirdLayer(w) { Density = 25f };
                    all.AddRange(Plan(layer, f));
                }
                var seen = new int[BirdRules.SpeciesCount];
                foreach (var g in all)
                {
                    seen[(int)g.species] += g.pos.Length;
                    for (int i = 0; i < g.pos.Length; i++)
                    {
                        var p = new Utm33(g.pos[i].x, g.pos[i].y);
                        switch (g.mode)
                        {
                            case BirdMode.Ground:
                                Assert.IsFalse(w.InHouse(p, 0f), $"{g.species} in a house at {p.E:0},{p.N:0}");
                                Assert.IsFalse(w.Wet(p), $"{g.species} standing in the water");
                                Assert.AreEqual(10f, g.y[i], 1e-3f);
                                break;
                            case BirdMode.Water:
                                Assert.IsTrue(w.OpenWater(p, out float surf, out bool sea), $"{g.species} on open water");
                                Assert.AreEqual(surf, g.y[i], 1e-3f, "on the surface");
                                if (!BirdRules.FreshWater(g.species)) Assert.IsTrue(sea, $"{g.species} on the sea");   // mallards, geese, swans also on lakes
                                break;
                            case BirdMode.Perched:
                                Assert.IsTrue(w.Tree(p, 4f, out _, out _, out _, out _), $"{g.species} perched with no tree near");
                                if (BirdRules.OnTrunk(g.species))   // the treecreeper: on the bark under the crown
                                {
                                    Assert.IsTrue(w.Tree(p, 0.3f, out _, out _, out _, out _), $"{g.species} on the trunk"); Assert.That(g.y[i] - 10f, Is.InRange(0.05f * TestWorld.TreeH, 0.4f * TestWorld.TreeH), "on the trunk");
                                    break;
                                }
                                Assert.That(g.y[i] - 10f, Is.InRange(0.4f * TestWorld.TreeH, (BirdRules.OnTheCrown(g.species) ? 1f : 0.9f) * TestWorld.TreeH), "in the crown");
                                break;
                        }
                        if (g.species == BirdSpecies.Tit) Assert.AreEqual(BirdMode.Perched, g.mode, "tits keep to the trees");
                        if (g.species == BirdSpecies.Pigeon) Assert.AreEqual(BirdHabitat.City, g.habitat, "pigeons only in the city");
                        if (g.species == BirdSpecies.Sparrow) Assert.IsTrue(BirdRules.BuiltUp(g.site), "sparrows only where houses are");
                    }
                }
                TestContext.WriteLine("birds placed: " + string.Join(", ", Enumerable(seen)));
                Assert.Greater(seen[(int)BirdSpecies.Pigeon], 0, "pigeons in the town of the test world");
                Assert.Greater(seen[(int)BirdSpecies.Tit], 0, "tits in its wood");
                Assert.Greater(seen[(int)BirdSpecies.Gull], 0, "gulls on its shore");
                Assert.Greater(seen[(int)BirdSpecies.HoodedCrow], 0, "crows");
                Assert.Greater(seen[(int)BirdSpecies.Mallard], 0, "mallards on its lake");
                Assert.Greater(seen[(int)BirdSpecies.Eider], 0, "eiders on its sea");
                Assert.Greater(seen[(int)BirdSpecies.Chaffinch], 0, "chaffinches in June");
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void NoDucksOnAFrozenLake()
        {
            var w = new TestWorld { LakeFrozen = true };
            var layer = new BirdLayer(w) { Density = 40f };
            try
            {
                foreach (var g in Plan(layer, new Utm33(2400, 400)))
                    for (int i = 0; i < g.pos.Length; i++)
                        if (g.mode == BirdMode.Water) Assert.IsFalse(TestWorld.InLake(new Utm33(g.pos[i].x, g.pos[i].y)), $"{g.species} on the ice");
                Assert.Greater(layer.Stats.Unplaced, 0, "the lake's ducks found no open water");
            }
            finally { layer.Dispose(); }
        }

        static IEnumerable<string> Enumerable(int[] seen) { for (int k = 0; k < seen.Length; k++) yield return $"{BirdRules.Name((BirdSpecies)k)} {seen[k]}"; }

        [Test]
        public void SameWorldSameDaySameBirds()
        {
            var w = new TestWorld();
            var a = new BirdLayer(w) { Density = 10f }; var b = new BirdLayer(w) { Density = 10f };
            try
            {
                var ga = Plan(a, new Utm33(400, 600)); var gb = Plan(b, new Utm33(400, 600));
                Assert.Greater(ga.Count, 10);
                Assert.AreEqual(ga.Count, gb.Count);
                var ka = new List<string>(); var kb = new List<string>();
                foreach (var g in ga) ka.Add($"{g.species} {g.mode} {g.anchor.x:0.000},{g.anchor.y:0.000} {g.pos.Length}");
                foreach (var g in gb) kb.Add($"{g.species} {g.mode} {g.anchor.x:0.000},{g.anchor.y:0.000} {g.pos.Length}");
                ka.Sort(StringComparer.Ordinal); kb.Sort(StringComparer.Ordinal);
                CollectionAssert.AreEqual(ka, kb);
            }
            finally { a.Dispose(); b.Dispose(); }
        }

        [Test]
        public void GroundFlocksTakeOffFromTheCarAndLandClear()
        {
            var w = new TestWorld();
            var layer = new BirdLayer(w) { Density = 30f };
            try
            {
                var focus = new Utm33(500, 700);
                var groups = Plan(layer, focus);
                var ground = groups.Find(g => g.mode == BirdMode.Ground && BirdRules.FlushM(g.species) > 0f);
                Assert.IsNotNull(ground.pos, "a ground flock in the town");
                var before = (double2[])ground.pos.Clone();
                var car = new Utm33(ground.pos[0].x + 1, ground.pos[0].y);
                layer.Update(focus, 1000, car, 12f, timed: false);
                Assert.Greater(layer.Stats.Flushes, 0, "took off");
                var time = new BirdTime(June, 40f);
                var eye = FloatingOrigin.ToWorld(new Utm33(ground.anchor.x, ground.anchor.y), 12f);   // the flock in the nearest cells, under the cap
                layer.Draw(eye, 1001, time, draw: false);   // in the air
                layer.Draw(eye, 1030, time, draw: false);   // landed
                var after = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                layer.Groups(after);
                var moved = after.Find(g => g.anchor.Equals(ground.anchor) && g.species == ground.species);
                int away = 0;
                for (int i = 0; i < moved.pos.Length; i++)
                {
                    if (math.distance(moved.pos[i], before[i]) > 5) away++;
                    Assert.IsFalse(w.InHouse(new Utm33(moved.pos[i].x, moved.pos[i].y), 0f), "landed in a house");
                }
                Assert.Greater(away, 0, "the flock moved away from the car");
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void CrowsOnTheRoadHopOffToTheVerge()
        {
            var w = new TestWorld { AllRoad = true };
            w.Houses.Clear();
            var layer = new BirdLayer(w) { Density = 40f };
            try
            {
                var focus = new Utm33(3000, 3000);
                var groups = Plan(layer, focus);
                int crows = 0;
                foreach (var g in groups)
                {
                    if (g.species != BirdSpecies.HoodedCrow || g.mode != BirdMode.Ground) continue;
                    crows += g.pos.Length;
                    layer.Update(focus, 1000, new Utm33(g.pos[0].x, g.pos[0].y), 12f, timed: false);
                }
                Assert.Greater(crows, 10);
                Assert.Greater(layer.Stats.Hops, 0, "some crows hop to the verge");
                Assert.Greater(layer.Stats.Flushes, 0, "others fly");
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void NearPlansFewerCellsThanFull()
        {
            var w = new TestWorld();
            var full = new BirdLayer(w); var near = new BirdLayer(w) { Near = true };
            try
            {
                Plan(full, new Utm33(5000, 5000)); Plan(near, new Utm33(5000, 5000));
                Assert.Less(near.CellCount, full.CellCount * 0.7f);
                Assert.Less(BirdLayer.NearMaxDrawn, BirdLayer.MaxDrawn);
            }
            finally { full.Dispose(); near.Dispose(); }
        }

        [Test]
        public void DrawCapsTheBirdsAndKeepsSongbirdsInAtNight()
        {
            var w = new TestWorld();
            var layer = new BirdLayer(w) { Density = 50f };
            try
            {
                var focus = new Utm33(500, 700);
                Plan(layer, focus);
                var cam = FloatingOrigin.ToWorld(focus, 12f);
                layer.Draw(cam, 1000, new BirdTime(June, 40f), draw: false);
                Assert.AreEqual(BirdLayer.MaxDrawn, layer.DrawnLast, "capped");
                layer.Draw(cam, 1000, new BirdTime(new DateTime(2026, 6, 15, 1, 0, 0), -10f), draw: false);
                Assert.AreEqual(0, layer.Stats.Drawn[(int)BirdSpecies.Tit] + layer.Stats.Drawn[(int)BirdSpecies.Sparrow] + layer.Stats.Drawn[(int)BirdSpecies.Pigeon], "songbirds at night");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                for (int i = 0; i < 200; i++) layer.Draw(cam, 1000 + i * 0.016, new BirdTime(June, 40f), draw: false);
                TestContext.WriteLine($"pose {BirdLayer.MaxDrawn} birds: {sw.Elapsed.TotalMilliseconds / 200:0.000} ms per frame (editor)");
            }
            finally { layer.Dispose(); }
        }

        [Test]
        public void WhenThereAreMoreBirdsThanDrawnThoseInViewComeFirst()
        {
            var layer = new BirdLayer(new TestWorld()) { Density = 50f };
            try
            {
                var focus = new Utm33(500, 100);   // the sea to the south, houses to the north
                Plan(layer, focus);
                var cam = FloatingOrigin.ToWorld(focus, 12f);
                int GardenBirds(float north)
                {
                    layer.Draw(cam, 1000, new BirdTime(June, 40f), draw: false, look: new float3(0f, 0f, north));
                    Assert.AreEqual(BirdLayer.MaxDrawn, layer.DrawnLast, "as many as ever");
                    return layer.Stats.Drawn[(int)BirdSpecies.Sparrow] + layer.Stats.Drawn[(int)BirdSpecies.SparrowHen] + layer.Stats.Drawn[(int)BirdSpecies.Tit] + layer.Stats.Drawn[(int)BirdSpecies.Chaffinch] + layer.Stats.Drawn[(int)BirdSpecies.Magpie];
                }
                int village = GardenBirds(1f), sea = GardenBirds(-1f);
                TestContext.WriteLine($"garden birds drawn: {village} looking at the village, {sea} looking out to sea");
                Assert.Greater(village, 2 * sea + 4);
            }
            finally { layer.Dispose(); }
        }

        // --- names ----------------------------------------------------------------------------------------------------------

        [Test]
        public void EverySpeciesHasItsOwnNames()
        {
            Assert.AreEqual(BirdRules.SpeciesCount, Enum.GetValues(typeof(BirdSpecies)).Length);
            var no = new HashSet<string>(); var en = new HashSet<string>(); int species = 0;
            foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
            {
                var (n, e) = BirdNames.Of(s);
                Assert.IsFalse(string.IsNullOrWhiteSpace(n) || string.IsNullOrWhiteSpace(e), $"{s} has no name");
                if (BirdNames.SpeciesOf(s) != s) { Assert.AreEqual(BirdNames.Of(BirdNames.SpeciesOf(s)), (n, e), $"{s} is one species with {BirdNames.SpeciesOf(s)}"); continue; }
                species++;
                Assert.IsTrue(no.Add(n.ToLowerInvariant()), $"{s}: {n} is another's"); Assert.IsTrue(en.Add(e.ToLowerInvariant()), $"{s}: {e} is another's");
            }
            Assert.AreEqual(161, species); Assert.AreEqual(species, BirdNames.Count, "the count comes from the code");
        }

        // --- more birds of prey (2026-12-24: "Add more raptors. Hawk an pygmy owls at daytime in winter") ----------------------

        [Test]
        public void HawksAndPygmyOwlsHuntByDayInWinter()
        {
            BirdSite wood = At(Forest, 60.5, 11), farm = At(Farm, 60.8, 11), village = At(Village, 59.95, 10.8), north = At(Forest, 67.3, 15), fell = At(Site(ground: 1300), 62.3, 9.6), jaeren = At(Site(ground: 20, sea: 800, field: true, houses: 1, around: 3), 58.75, 5.6);
            foreach (var sp in new[] { BirdSpecies.PygmyOwl, BirdSpecies.Sparrowhawk, BirdSpecies.Goshawk })
            {
                foreach (var s in new[] { wood, farm, village }) Assert.Greater(Rate(sp, s, 1), 0.03f, $"{sp} in winter");
                foreach (var s in new[] { farm, village }) Assert.Greater(Rate(sp, s, 1), 1.5f * Rate(sp, s, 7), $"{sp}: nearer people in winter");
                Assert.AreEqual(1f, BirdRules.Activity(sp, 6f, 12), "at noon in January in Oslo"); Assert.Greater(BirdRules.Activity(sp, -3f, 12), 0.5f, "and in the north's blue noon"); Assert.AreEqual(0f, BirdRules.Activity(sp, -12f, 20), "not at night");
            }
            Assert.Greater(Rate(BirdSpecies.PygmyOwl, north, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.PygmyOwl, fell, 1));
            Assert.Greater(Rate(BirdSpecies.Gyrfalcon, fell, 1), 0f); Assert.Greater(Rate(BirdSpecies.HenHarrier, fell, 6, 20), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.HenHarrier, fell, 1)); Assert.Greater(Rate(BirdSpecies.Merlin, fell, 6), 0f); Assert.Greater(Rate(BirdSpecies.Merlin, jaeren, 1), 0f);
            Assert.Greater(Rate(BirdSpecies.Hobby, farm, 7), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Hobby, farm, 1)); Assert.Greater(Rate(BirdSpecies.GreatGreyOwl, At(Forest, 61.2, 12), 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.GreatGreyOwl, At(Forest, 60.5, 7), 1));
            // seen from the car: within 300 m of 10 km of road (6 km²)
            foreach (var (name, s, m) in new[] { ("wood, January", wood, 1), ("farms, January", farm, 1), ("farms, June", farm, 6), ("fell, June", fell, 6) })
            {
                float all = 0f; for (int k = 0; k < BirdRules.SpeciesCount; k++) if (BirdRules.Raptor((BirdSpecies)k) && !BirdRules.Eagle((BirdSpecies)k) || BirdRules.WinterHunter((BirdSpecies)k)) all += Rate((BirdSpecies)k, s, m);
                TestContext.WriteLine($"{name}: {6f * all:0.0} birds of prey along 10 km"); Assert.That(6f * all, Is.InRange(1.5f, 9f), name);
            }
        }

        // --- models ---------------------------------------------------------------------------------------------------------

        [Test]
        public void ModelsAreSmallAndTrueToSize()
        {
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
                for (int p = 0; p < BirdMesh.Poses; p++)
                {
                    var sp = (BirdSpecies)k; var pose = (BirdPose)p;
                    var m = BirdMesh.Build(sp, pose);
                    try
                    {
                        Assert.LessOrEqual(m.vertexCount, sp == BirdSpecies.GreatGreyOwl ? 540 : BirdRules.Owl(BirdNames.SpeciesOf(sp)) ? 270 : 200, $"{sp} {pose} low poly");   // the owls have a face, the great grey owl a face of rings
                        var b = m.bounds;
                        Assert.That(b.size.z, Is.InRange(BirdRules.Length(sp) * 0.8f, BirdRules.Length(sp) * 1.5f), $"{sp} {pose} length");
                        if (pose == BirdPose.Glide) Assert.That(b.size.x, Is.InRange(BirdRules.Span(sp) * 0.8f, BirdRules.Span(sp) * 1.15f), $"{sp} span");
                        if (pose == BirdPose.Folded) { Assert.Less(b.size.x, BirdRules.Span(sp) * 0.5f, $"{sp} folded"); Assert.AreEqual(0f, b.min.y, 0.01f, $"{sp} stands on its feet"); }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(m); }
                }
        }

        // --- the seasons' birds (2026-12-23: "Maybe also add more bird species reflecting seasonal changes") -------------------

        static DateTime On(int month, int day) => new DateTime(2026, month, day, 12, 0, 0);
        static BirdSite At(BirdSite s, double lat, double lon) { s.Lat = lat; s.Lon = lon; s.TreeLineM = LandcoverSplat.TreeLine(lat); return s; }
        /// <summary>The ordinary rate: without what a bird watching site adds (BirdPlaceTests).</summary>
        static float Rate(BirdSpecies sp, BirdSite s, int month, int day = 15) => BirdRules.Rate(sp, s, On(month, day)) - BirdRules.PlaceRate(sp, s, On(month, day));
        static DateTime FirstDay(BirdSpecies sp, BirdSite s) { for (var d = On(1, 1); d.Year == 2026; d = d.AddDays(1)) if (BirdRules.Rate(sp, s, d) > 0f) return d; return DateTime.MaxValue; }
        static DateTime LastDay(BirdSpecies sp, BirdSite s) { for (var d = On(12, 31); d.Year == 2026; d = d.AddDays(-1)) if (BirdRules.Rate(sp, s, d) > 0f) return d; return DateTime.MinValue; }

        [Test]
        public void SummerVisitorsComeLaterAndLeaveEarlierToTheNorthAndUpTheFell()
        {
            foreach (var sp in new[] { BirdSpecies.Swallow, BirdSpecies.Chaffinch, BirdSpecies.Wagtail, BirdSpecies.Fieldfare, BirdSpecies.Starling, BirdSpecies.Redwing })
            {
                BirdSite south = At(Farm, 59.5, 10.8), north = At(Farm, 69, 18), up = At(Site(ground: 600, houses: 2, around: 4, field: true), 59.9, 9);
                TestContext.WriteLine($"{sp}: Østfold {FirstDay(sp, south):d MMM} – {LastDay(sp, south):d MMM}, Troms {FirstDay(sp, north):d MMM} – {LastDay(sp, north):d MMM}, 600 m {FirstDay(sp, up):d MMM} – {LastDay(sp, up):d MMM}");
                Assert.That((FirstDay(sp, north) - FirstDay(sp, south)).TotalDays, Is.InRange(14, 35), $"{sp}: spring in Troms");
                Assert.Greater(LastDay(sp, south), LastDay(sp, north), $"{sp}: autumn in Troms");
                Assert.Greater(FirstDay(sp, up), FirstDay(sp, south), $"{sp}: spring at 600 m");
                foreach (var s in new[] { south, north, up }) Assert.AreEqual(1f, BirdRules.Season(sp, s, On(6, 25)), $"{sp}: full numbers at midsummer");
            }
            Assert.Less(Rate(BirdSpecies.Swallow, At(Farm, 59.9, 10.8), 5, 3), 0.5f * Rate(BirdSpecies.Swallow, At(Farm, 59.9, 10.8), 6), "only the first swallows in early May");
            // the winter rules last longer in the north and on the fell
            Assert.IsFalse(BirdRules.Winter(At(Village, 59.9, 10.8), On(4, 15))); Assert.IsTrue(BirdRules.Winter(At(Village, 69.6, 19), On(4, 15)));
            // the ptarmigan is one bird: white or brown, never both, never neither
            for (var d = On(1, 1); d.Year == 2026; d = d.AddDays(1))
                Assert.AreNotEqual(BirdRules.Rate(BirdSpecies.Ptarmigan, Mountain, d) > 0f, BirdRules.Rate(BirdSpecies.PtarmiganWhite, Mountain, d) > 0f, $"{d:d MMM}");
        }

        [Test]
        public void TheNewBirdsWhereAndWhenTheyAre()
        {
            BirdSite oslo = At(Village, 59.95, 10.8), osloCity = At(City, 59.91, 10.75), troms = At(Village, 69.65, 18.96), jaeren = At(Site(ground: 30, sea: 2500, houses: 1, around: 3, field: true), 58.75, 5.65);
            // winter: bullfinches at the feeders, waxwings in the rowans (the north first; they thin out until March, as the records say: 2026-12-25), long-tailed ducks on the sea
            Assert.Greater(Rate(BirdSpecies.Bullfinch, oslo, 1), 5f * Rate(BirdSpecies.Bullfinch, oslo, 6), "bullfinches in the gardens in winter");
            Assert.Greater(Rate(BirdSpecies.Waxwing, oslo, 12, 23), 0.3f, "waxwings in Oslo before Christmas");
            Assert.AreEqual(0f, Rate(BirdSpecies.Waxwing, oslo, 6)); Assert.AreEqual(0f, Rate(BirdSpecies.Waxwing, oslo, 9));
            Assert.Greater(Rate(BirdSpecies.Waxwing, troms, 10, 5), Rate(BirdSpecies.Waxwing, oslo, 10, 5), "the north has them first");
            Assert.Less(Rate(BirdSpecies.Waxwing, troms, 2, 20), 0.5f * Rate(BirdSpecies.Waxwing, troms, 11), "fewer after New Year"); Assert.AreEqual(0f, Rate(BirdSpecies.Waxwing, troms, 4));
            BirdSite lofoten = At(Sea, 68.15, 14.2);
            Assert.Greater(Rate(BirdSpecies.LongTailedDuck, lofoten, 1), Rate(BirdSpecies.LongTailedDuck, At(Sea, 58.75, 5.5), 1), "more long-tailed ducks in the north");
            Assert.AreEqual(0f, Rate(BirdSpecies.LongTailedDuck, lofoten, 7)); Assert.AreEqual(0f, Rate(BirdSpecies.LongTailedDuck, Lake, 1), "on the sea only");
            Assert.Greater(Rate(BirdSpecies.Goldeneye, Lake, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Goldeneye, lofoten, 6)); Assert.Greater(Rate(BirdSpecies.Goldeneye, lofoten, 1), 0f, "goldeneyes on the fjords in winter");
            // the coast's summer
            Assert.Greater(Rate(BirdSpecies.ArcticTern, lofoten, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.ArcticTern, lofoten, 4)); Assert.AreEqual(0f, Rate(BirdSpecies.ArcticTern, lofoten, 9));
            BirdSite runde = At(Sea, 62.40, 5.62), vardo = At(Sea, 70.37, 31.1);
            foreach (var s in new[] { runde, vardo })
            {
                Assert.Greater(Rate(BirdSpecies.Puffin, s, 6), 1f, "puffins on the sea by their cliff");
                Assert.AreEqual(0f, Rate(BirdSpecies.Puffin, s, 1)); Assert.AreEqual(0f, Rate(BirdSpecies.Puffin, s, 9)); Assert.Greater(Rate(BirdSpecies.Kittiwake, s, 6), 1f);
            }
            foreach (var s in new[] { At(Sea, 59.88, 10.7), At(Sea, 60.4, 5.2), At(Sea, 63.45, 10.4), lofoten }) Assert.AreEqual(0f, Rate(BirdSpecies.Puffin, s, 6), $"no puffins far from the cliffs ({s.Lat}, {s.Lon})");
            Assert.AreEqual(0f, Rate(BirdSpecies.Kittiwake, At(Site(sea: 100, ground: 10, forest: 0.6f), 63.77, 11.42), 6), "no kittiwakes over a wood by the fjord (Levanger survey)");
            // farmland and towns
            Assert.Greater(Rate(BirdSpecies.Starling, jaeren, 1), 0f, "starlings winter on Jæren"); Assert.AreEqual(0f, Rate(BirdSpecies.Starling, At(Farm, 60.1, 11.2), 1));
            Assert.Greater(Rate(BirdSpecies.Lapwing, jaeren, 4), 2f * Rate(BirdSpecies.Lapwing, At(Farm, 60.1, 11.2), 4), "Jæren is the lapwings' country");
            Assert.Greater(Rate(BirdSpecies.Swift, osloCity, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Swift, osloCity, 5, 5)); Assert.AreEqual(0f, Rate(BirdSpecies.Swift, osloCity, 9)); Assert.AreEqual(0f, Rate(BirdSpecies.Swift, Forest, 6));
            Assert.Greater(Rate(BirdSpecies.BlackThroatedDiver, Lake, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.BlackThroatedDiver, lofoten, 6)); Assert.AreEqual(0f, Rate(BirdSpecies.BlackThroatedDiver, Lake, 1));
            BirdSite inner = At(Site(ground: 30, sea: 2500, houses: 1, around: 3, field: true), 63.75, 11.35);
            Assert.Greater(Rate(BirdSpecies.PinkFootedGoose, inner, 5, 1), 0.3f); Assert.Greater(Rate(BirdSpecies.PinkFootedGoose, inner, 9, 25), 0.3f); Assert.AreEqual(0f, Rate(BirdSpecies.PinkFootedGoose, inner, 7)); Assert.AreEqual(0f, Rate(BirdSpecies.PinkFootedGoose, At(Farm, 60.1, 11.2), 5, 1));
            // snow buntings: the fell in summer, the lowland on the way, later in spring to the north
            BirdSite dovre = At(Site(ground: 1300), 62.3, 9.6), varanger = At(Site(ground: 60, sea: 1500), 70.3, 30.5);
            Assert.Greater(Rate(BirdSpecies.SnowBunting, dovre, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.SnowBunting, dovre, 1));
            Assert.Greater(Rate(BirdSpecies.SnowBunting, jaeren, 3, 20), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.SnowBunting, varanger, 3, 20)); Assert.Greater(Rate(BirdSpecies.SnowBunting, varanger, 4, 25), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.SnowBunting, jaeren, 7));
            for (int m = 1; m <= 12; m++) Assert.Greater(Rate(BirdSpecies.Raven, Forest, m), 0f, "ravens all year");
            for (int m = 1; m <= 12; m++) foreach (var s in new[] { oslo, lofoten, Lake, Forest }) foreach (BirdSpecies hen in Enum.GetValues(typeof(BirdSpecies))) if (BirdRules.Hen(hen)) Assert.AreEqual(0f, Rate(hen, s, m), "the hens are models, not groups of their own");
        }

        /// <summary>The plans of the species before 2026-12-23 in high summer and midwinter: number of groups and a hash of all they are.</summary>
        [TestCase(6, 20, 2311, 0xFEF159BCD5960841UL)]
        [TestCase(1, 15, 1265, 0xE52C831E4987ED5EUL)]
        public void TheOldSpeciesAreWhereTheyWereInHighSummerAndMidwinter(int month, int day, int count, ulong hash)
        {
            var sites = new[] { Village, Farm, Forest, Mountain, Site(), Sea, Site(ground: 120, water: true, wet: 1f, seaShare: 0f), Site(lat: 59.91, ground: 10, sea: 800, houses: 12, around: 90, share: 0.35f) };
            ulong x = 1469598103934665603UL; int n = 0;
            var groups = new List<BirdGroup>();
            for (int k = 0; k < sites.Length; k++)
                for (int i = 0; i < 300; i++)
                {
                    groups.Clear();
                    BirdRules.PlanCell(i, k, sites[k], new DateTime(2026, month, day), 3f, groups, shared: false);
                    foreach (var g in groups)
                    {
                        if (g.Species >= BirdSpecies.Raven) continue;
                        n++;
                        foreach (ulong v in new[] { (ulong)g.Species, (ulong)g.Mode, g.Count, (ulong)math.asuint(g.U), (ulong)math.asuint(g.V), (ulong)math.asuint(g.Wake), g.Seed }) { x ^= v; x *= 1099511628211UL; }
                    }
                }
            Assert.AreEqual(count, n, "groups"); Assert.AreEqual(hash, x, "species, modes, places, sizes and seeds");
        }

        // --- the common birds (2026-12-23, evening: "add 25 most common missing birds to the collection") ----------------------

        static IEnumerable<(string name, BirdSite site)> Places()
        {
            yield return ("city", City); yield return ("village", Village); yield return ("farm", Farm); yield return ("forest", Forest); yield return ("open", Site());
            yield return ("mountain", Mountain); yield return ("sea", Sea); yield return ("lake", Lake);
            yield return ("Finnskogen", At(Site(ground: 300, forest: 0.7f), 60.7, 12.3));
            yield return ("Dovre birch", At(Site(ground: 900, forest: 0.5f), 62.2, 9.55)); yield return ("Karasjok", At(Site(ground: 150, forest: 0.5f), 69.47, 25.5));
            yield return ("Varanger heath", At(Site(ground: 60, sea: 1500), 70.4, 30.5)); yield return ("Lofoten village", At(Site(ground: 5, sea: 100, houses: 3, around: 20, share: 0.06f), 68.15, 14.2));
            yield return ("Jæren shore", At(Site(ground: 5, sea: 100), 58.75, 5.55)); yield return ("Lofoten shore", At(Site(ground: 5, sea: 100), 68.15, 14.2)); yield return ("Oslofjord sea", At(Sea, 59.7, 10.6)); yield return ("Runde sea", At(Sea, 62.42, 5.6));
            yield return ("Oslo by the fjord", At(Site(ground: 10, sea: 800, houses: 12, around: 90, share: 0.35f), 59.91, 10.75)); yield return ("Hedmark lake", At(Lake, 60.8, 11.2)); yield return ("Dovre bog", At(Site(ground: 950), 62.3, 9.6));
            yield return ("Valdres brook", At(Site(forest: 0.5f, wet: 0.2f, seaShare: 0f), 61.5, 9)); yield return ("Karasjok river", At(Site(ground: 150, forest: 0.5f, wet: 0.3f, seaShare: 0f), 69.47, 25.5)); yield return ("Salten lake", At(Lake, 67.3, 14.8)); yield return ("Varanger sea", At(Sea, 70.1, 30));
            yield return ("Innherred farm", At(Site(ground: 30, sea: 2500, field: true, houses: 1, around: 3), 63.75, 11.35)); yield return ("Vestfold town", At(Site(ground: 30, sea: 1000, houses: 4, around: 25, share: 0.08f), 59.3, 10.4));
            yield return ("Dovre fell", At(Site(ground: 1250), 62.3, 9.6)); yield return ("Vestfold farm", At(Site(ground: 60, field: true, houses: 1, around: 3), 59.3, 10.2)); yield return ("Helgeland farm", At(Site(ground: 10, sea: 800, field: true, houses: 1, around: 3), 66, 12.5));
        }

        /// <summary>The 25 take over some of the older species' groups: as many groups as before, in the same places; the others are untouched.</summary>
        [Test]
        public void CommonBirdsShareTheGroupsThereWere()
        {
            var a = new List<BirdGroup>(); var b = new List<BirdGroup>();
            var seen = new HashSet<BirdSpecies>();
            foreach (var (name, s) in Places())
                foreach (var day in new[] { On(1, 15), On(4, 25), On(6, 20), On(10, 5) })
                    for (int i = 0; i < 400; i++)
                    {
                        a.Clear(); b.Clear();
                        BirdRules.PlanCell(i, 3, s, day, 4f, a, shared: false); BirdRules.PlanCell(i, 3, s, day, 4f, b);
                        Assert.AreEqual(a.Count, b.Count, name);
                        for (int k = 0; k < a.Count; k++)
                        {
                            Assert.AreEqual(a[k].Seed, b[k].Seed); Assert.AreEqual(a[k].U, b[k].U); Assert.AreEqual(a[k].V, b[k].V); Assert.AreEqual(a[k].Wake, b[k].Wake);
                            if (BirdRules.Shares(b[k].Species)) seen.Add(b[k].Species);
                            else { Assert.AreEqual(a[k].Species, b[k].Species); Assert.AreEqual(a[k].Count, b[k].Count); Assert.AreEqual(a[k].Mode, b[k].Mode); }
                        }
                    }
            for (var sp = BirdSpecies.WillowWarbler; sp <= BirdSpecies.GreatBlackBackedGull; sp++)
                if (sp != BirdSpecies.CommonSandpiper) Assert.IsTrue(seen.Contains(sp), $"{sp} is planned somewhere");
            Assert.AreEqual(25, BirdSpecies.GreatBlackBackedGull - BirdSpecies.WillowWarbler + 1);
        }

        /// <summary>The rates the survey and the tables read are what the plans do.</summary>
        [Test]
        public void RatesOfTheCommonBirdsMatchThePlans()
        {
            var groups = new List<BirdGroup>();
            foreach (var (name, s) in Places())
                foreach (var day in new[] { On(1, 15), On(6, 20) })
                {
                    groups.Clear();
                    const int cells = 3000; const float density = 4f;
                    for (int i = 0; i < cells; i++) BirdRules.PlanCell(i, 5, s, day, density, groups);
                    var n = new int[BirdRules.SpeciesCount];
                    foreach (var g in groups) n[(int)g.Species]++;
                    for (int k = 0; k < BirdRules.SpeciesCount; k++)
                    {
                        if (BirdRules.Eagle((BirdSpecies)k)) continue;
                        double want = BirdRules.Rate((BirdSpecies)k, s, day) * BirdRules.CellKm2 * density * cells;
                        Assert.That(n[k], Is.InRange(want - 5 * Math.Sqrt(want) - 1, want + 5 * Math.Sqrt(want) + 1), $"{(BirdSpecies)k} at {name} on {day:d MMM}");
                    }
                }
        }

        // --- the typical birds (2026-12-23, night: "Keep adding typical norwegian bird species...") ----------------------------

        [Test]
        public void EveryTypicalBirdHasItsPlaceAndSeason()
        {
            for (var sp = BirdSpecies.Guillemot; sp <= BirdSpecies.Redshank; sp++)
            {
                if (sp == BirdSpecies.Dipper) continue;   // below
                float best = 0f; string where = "";
                foreach (var (name, s) in Places()) for (int m = 1; m <= 12; m++) { float r = Rate(sp, s, m); if (r > best) { best = r; where = $"{name}, month {m}"; } }
                TestContext.WriteLine($"{sp}: {best:0.000} per km² at {where}");
                Assert.Greater(best, 0.005f, $"{sp} is somewhere"); Assert.Less(best, 1.6f, $"{sp} is nowhere a crowd");
            }
            // no host gives away more than it has
            foreach (var (name, s) in Places()) for (int m = 1; m <= 12; m++) for (int k = 0; k < BirdRules.SpeciesCount; k++) Assert.GreaterOrEqual(Rate((BirdSpecies)k, s, m), 0f);
        }

        [Test]
        public void TheTypicalBirdsWhereAndWhenTheyAre()
        {
            BirdSite river = At(Site(forest: 0.5f, wet: 0.2f, seaShare: 0f), 61.5, 9), fell = At(Site(ground: 1250), 62.3, 9.6), east = At(Forest, 60.5, 11), taiga = At(Site(ground: 150, forest: 0.6f), 69.47, 25.5);
            BirdSite outer = At(Sea, 62.42, 5.6), fjord = At(Sea, 59.7, 10.6), shore = At(Site(ground: 5, sea: 100), 68.15, 14.2);
            for (int m = 1; m <= 12; m++) { Assert.Greater(Rate(BirdSpecies.Dipper, river, m), 0f, "the national bird all year at running water"); Assert.AreEqual(0f, Rate(BirdSpecies.Dipper, east, m)); }
            Assert.Greater(Rate(BirdSpecies.Gannet, outer, 6), 5f * Rate(BirdSpecies.Gannet, At(Sea, 68.15, 14.2), 6) * 0.5f, "gannets off Runde"); Assert.AreEqual(0f, Rate(BirdSpecies.Gannet, fjord, 6), "none in the Oslofjord"); Assert.AreEqual(0f, Rate(BirdSpecies.Gannet, outer, 1));
            Assert.Greater(Rate(BirdSpecies.BlackGuillemot, At(Sea, 68.15, 14.2), 6), Rate(BirdSpecies.BlackGuillemot, fjord, 6), "the black guillemot is the north's");
            Assert.Greater(Rate(BirdSpecies.PurpleSandpiper, shore, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.PurpleSandpiper, shore, 7)); Assert.Greater(Rate(BirdSpecies.Turnstone, shore, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Turnstone, shore, 1));
            Assert.Greater(Rate(BirdSpecies.SiberianJay, taiga, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Jay, taiga, 1)); Assert.Greater(Rate(BirdSpecies.Jay, east, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.SiberianJay, At(Site(forest: 0.7f, sea: 1000), 60.5, 5.5), 1), "no Siberian jays in the west");
            foreach (var sp in new[] { BirdSpecies.RoughLeggedBuzzard, BirdSpecies.LongTailedSkua, BirdSpecies.Dotterel }) { Assert.Greater(Rate(sp, fell, 6, 20), 0f, $"{sp} on the fell"); Assert.AreEqual(0f, Rate(sp, fell, 1)); Assert.AreEqual(0f, Rate(sp, At(Farm, 59.3, 10.2), 6)); }
            Assert.Greater(Rate(BirdSpecies.BarnacleGoose, At(Site(ground: 10, sea: 800, houses: 12, around: 90, share: 0.35f), 59.91, 10.75), 6), 0f, "barnacle geese in Oslo's parks");
            Assert.AreEqual(0f, Rate(BirdSpecies.MuteSwan, At(Sea, 68.15, 14.2), 6)); Assert.Greater(Rate(BirdSpecies.MuteSwan, fjord, 6), 0f); Assert.Greater(Rate(BirdSpecies.Osprey, At(Lake, 60.8, 11.2), 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Osprey, At(Lake, 60.8, 11.2), 12));
        }

        // --- 51 more (2026-12-23, late: "make 50 more species", "Make it 150 species") -----------------------------------------

        [Test]
        public void EveryOneOfTheNewestBirdsHasItsPlaceAndSeason()
        {
            for (var sp = BirdSpecies.Razorbill; (int)sp < BirdRules.SpeciesCount; sp++)
            {
                if (BirdRules.ModelOnly(sp)) continue;
                float best = 0f; string where = "";
                foreach (var (name, s) in Places()) for (int m = 1; m <= 12; m++) { float r = Rate(sp, s, m); if (r > best) { best = r; where = $"{name}, month {m}"; } }
                TestContext.WriteLine($"{sp}: {best:0.000} per km² at {where}");
                Assert.Greater(best, 0.004f, $"{sp} is somewhere"); Assert.Less(best, 1.6f, $"{sp} is nowhere a crowd");
            }
        }

        [Test]
        public void TheNewestBirdsWhereAndWhenTheyAre()
        {
            BirdSite fell = At(Site(ground: 1300), 62.3, 9.6), lowFarm = At(Farm, 59.3, 10.2), innherred = At(Site(ground: 30, sea: 2500, field: true, houses: 1, around: 3), 63.75, 11.35), west = At(Site(forest: 0.7f, sea: 1000), 60.5, 5.5), east = At(Forest, 60.5, 11);
            BirdSite skagerrak = At(Sea, 58.9, 9.6), fjord = At(Sea, 59.7, 10.6), lofoten = At(Sea, 68.15, 14.2), stad = At(Sea, 62.1, 5.2);
            Assert.Greater(Rate(BirdSpecies.CommonTern, At(Site(ground: 5, sea: 100, wet: 0.3f), 59.7, 10.6), 6), 0f); BirdSite lofotenShore = At(Site(ground: 5, sea: 100, wet: 0.3f), 68.15, 14.2); Assert.Less(Rate(BirdSpecies.CommonTern, lofotenShore, 6), 0.4f * Rate(BirdSpecies.ArcticTern, lofotenShore, 6), "the Arctic tern's north"); Assert.AreEqual(0f, Rate(BirdSpecies.CommonTern, fjord, 12));
            Assert.Greater(Rate(BirdSpecies.LesserBlackBackedGull, skagerrak, 6), 3f * Rate(BirdSpecies.LesserBlackBackedGull, lofoten, 6), "the south's gull"); Assert.AreEqual(0f, Rate(BirdSpecies.LesserBlackBackedGull, skagerrak, 1), "winters in Africa");
            Assert.Greater(Rate(BirdSpecies.Shag, stad, 1), Rate(BirdSpecies.Shag, fjord, 1), "the outer coast's");
            Assert.Greater(Rate(BirdSpecies.RockPtarmigan, fell, 7), 0f); Assert.Greater(Rate(BirdSpecies.RockPtarmigan, fell, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.RockPtarmigan, At(Site(ground: 1010), 62.3, 9.6), 7), "not down among the willows");
            Assert.AreEqual(BirdSpecies.PtarmiganWhite, BirdRules.ModelOf(BirdSpecies.RockPtarmigan, 0, 3, January)); Assert.AreEqual(BirdSpecies.RockPtarmigan, BirdRules.ModelOf(BirdSpecies.RockPtarmigan, 0, 3, June));
            Assert.Greater(Rate(BirdSpecies.HazelGrouse, east, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.HazelGrouse, west, 1));
            Assert.Greater(Rate(BirdSpecies.Rook, innherred, 5), 0f); foreach (var s in new[] { lowFarm, At(Farm, 61, 8), At(Farm, 69, 18) }) Assert.AreEqual(0f, Rate(BirdSpecies.Rook, s, 5), "rooks in their few districts only");
            Assert.Greater(Rate(BirdSpecies.Skylark, lowFarm, 5), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.Skylark, lowFarm, 12)); Assert.AreEqual(0f, Rate(BirdSpecies.Skylark, east, 5));
            Assert.Greater(Rate(BirdSpecies.LaplandBunting, fell, 6, 20), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.LaplandBunting, fell, 1));
            // winter visitors of the north's sea
            foreach (var sp in new[] { BirdSpecies.KingEider, BirdSpecies.GlaucousGull }) { Assert.Greater(Rate(sp, At(Sea, 70.1, 30), 1), 0f, $"{sp} in Varanger"); Assert.AreEqual(0f, Rate(sp, At(Sea, 70.1, 30), 7)); Assert.AreEqual(0f, Rate(sp, fjord, 1), $"{sp} far south"); }
            Assert.Greater(Rate(BirdSpecies.LittleAuk, lofoten, 12), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.LittleAuk, lofoten, 6)); Assert.AreEqual(0f, Rate(BirdSpecies.Fulmar, fjord, 6), "none in the Oslofjord"); Assert.Greater(Rate(BirdSpecies.Fulmar, stad, 6), 0f);
            // lakes, bogs, farmland
            BirdSite pond = At(Site(ground: 130, sea: 30000, water: true, wet: 1f, seaShare: 0f), 60.8, 11.1), northLake = At(Site(ground: 100, sea: 30000, water: true, wet: 1f, seaShare: 0f), 67.3, 14.8), bog = At(Site(ground: 950), 62.3, 9.6);
            foreach (var sp in new[] { BirdSpecies.GreatCrestedGrebe, BirdSpecies.Coot, BirdSpecies.Moorhen }) { Assert.Greater(Rate(sp, pond, 6), 0f, $"{sp}"); Assert.AreEqual(0f, Rate(sp, northLake, 6), $"{sp} north"); Assert.AreEqual(0f, Rate(sp, fjord, 6), $"{sp} on the sea"); }
            Assert.Greater(Rate(BirdSpecies.SlavonianGrebe, northLake, 6), 0f); Assert.Greater(Rate(BirdSpecies.SlavonianGrebe, pond, 6), 0f, "by Mjøsa too (2026-12-25)"); Assert.AreEqual(0f, Rate(BirdSpecies.SlavonianGrebe, At(Lake, 59.9, 11), 6));
            foreach (var sp in new[] { BirdSpecies.ReedBunting, BirdSpecies.Snipe, BirdSpecies.Whinchat, BirdSpecies.YellowWagtail, BirdSpecies.ShortEaredOwl }) { Assert.Greater(Rate(sp, bog, 6, 20), 0f, $"{sp} on the bog"); Assert.AreEqual(0f, Rate(sp, bog, 1)); }
            Assert.AreEqual(0f, Rate(BirdSpecies.YellowWagtail, At(Farm, 60.5, 5.5), 6), "not in the west"); Assert.Greater(Rate(BirdSpecies.TreeSparrow, lowFarm, 1), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.TreeSparrow, At(Farm, 69, 18), 1));
            BirdSite brook = At(Site(forest: 0.5f, wet: 0.2f, seaShare: 0f), 61.5, 9); Assert.Greater(Rate(BirdSpecies.GreyWagtail, brook, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.GreyWagtail, brook, 1)); Assert.Greater(Rate(BirdSpecies.Dipper, brook, 6), Rate(BirdSpecies.GreyWagtail, brook, 6));
            // the woodcock displays in the dusk, the owl is out then too: the woodcock neither by day nor in the dark
            Assert.AreEqual(0f, BirdRules.Activity(BirdSpecies.Woodcock, 20f, 12)); Assert.AreEqual(1f, BirdRules.Activity(BirdSpecies.Woodcock, -3f, 22)); Assert.AreEqual(0f, BirdRules.Activity(BirdSpecies.Woodcock, -20f, 1));
            Assert.AreEqual(0.25f, BirdRules.Activity(BirdSpecies.TawnyOwl, 20f, 12)); Assert.AreEqual(1f, BirdRules.Activity(BirdSpecies.TawnyOwl, -5f, 21)); Assert.AreEqual(0.6f, BirdRules.Activity(BirdSpecies.TawnyOwl, -20f, 1));
        }

        /// <summary>A new place asks for many models at once: they are built over some frames, and all come.</summary>
        [Test]
        public void ModelsAreBuiltOverSomeFrames()
        {
            var layer = new BirdLayer(new TestWorld()) { Density = 30f };
            try
            {
                var focus = new Utm33(1050, 700);
                Plan(layer, focus);
                var cam = FloatingOrigin.ToWorld(focus, 12f);
                int wanted = 0;
                for (int i = 0; i < 80; i++) { layer.Draw(cam, 1000, new BirdTime(June, 40f)); wanted = layer.BatchesLast; }
                if (wanted == 0) Assert.Ignore("no birds' material here");
                Assert.Greater(wanted, 5); Assert.AreEqual(wanted, layer.ModelCount, "every model asked for is there");
            }
            finally { layer.Dispose(); }
        }

        /// <summary>Gulls fly over a wood by the sea, they do not stand in it (Levanger survey 2026-12-23).</summary>
        [Test]
        public void NoGullsOnTheForestFloor()
        {
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 1500; i++) BirdRules.PlanCell(i, 2, At(Site(sea: 100, ground: 10, forest: 0.6f), 63.77, 11.42), June, 2f, groups);
            int gulls = 0;
            foreach (var g in groups) if (BirdRules.IsGull(g.Species)) { gulls++; Assert.AreEqual(BirdMode.Flying, g.Mode, $"{g.Species}"); }
            Assert.Greater(gulls, 50);
        }

        [Test]
        public void TheCommonBirdsWhereAndWhenTheyAre()
        {
            BirdSite southWood = At(Forest, 60, 10.7), northWood = At(Site(ground: 150, forest: 0.5f), 69.47, 25.5), town = At(Village, 59.95, 10.8), fell = At(Site(ground: 1200), 62.3, 9.6), farm = At(Farm, 60.1, 11.2);
            Assert.Greater(Rate(BirdSpecies.WillowWarbler, southWood, 6), 2f); Assert.AreEqual(0f, Rate(BirdSpecies.WillowWarbler, southWood, 4)); Assert.AreEqual(0f, Rate(BirdSpecies.WillowWarbler, southWood, 10));
            Assert.Greater(Rate(BirdSpecies.Chaffinch, southWood, 6), Rate(BirdSpecies.Chaffinch, northWood, 6), "chaffinches in the south"); Assert.AreEqual(0f, Rate(BirdSpecies.Brambling, southWood, 6)); Assert.Greater(Rate(BirdSpecies.Brambling, northWood, 6), 1.5f, "bramblings in the north");
            Assert.Greater(Rate(BirdSpecies.Brambling, farm, 10, 1), 0f, "flocks on the fields in autumn");
            Assert.Greater(Rate(BirdSpecies.MeadowPipit, fell, 6), Rate(BirdSpecies.Fieldfare, fell, 6), "the fell's bird"); Assert.AreEqual(0f, Rate(BirdSpecies.MeadowPipit, fell, 1)); Assert.Greater(Rate(BirdSpecies.Wheatear, fell, 6), 0f);
            Assert.Greater(Rate(BirdSpecies.Bluethroat, At(Site(ground: 950), 62.3, 9.6), 6), 0f, "bluethroats at the tree line"); Assert.AreEqual(0f, Rate(BirdSpecies.Bluethroat, southWood, 6));
            foreach (int m in new[] { 1, 6 }) { Assert.Greater(Rate(BirdSpecies.BlueTit, town, m), 1f, "blue tits all year"); Assert.Greater(Rate(BirdSpecies.Goldcrest, southWood, m), 0f); Assert.Greater(Rate(BirdSpecies.Yellowhammer, farm, m), 0f); }
            Assert.AreEqual(0f, Rate(BirdSpecies.BlueTit, northWood, 6), "no blue tits in inner Finnmark"); Assert.Greater(Rate(BirdSpecies.WillowTit, northWood, 1), Rate(BirdSpecies.Tit, northWood, 1), "willow tits there");
            Assert.Greater(Rate(BirdSpecies.Blackbird, town, 6), Rate(BirdSpecies.Blackbird, town, 1)); Assert.Greater(Rate(BirdSpecies.Blackbird, town, 1), 0f, "some blackbirds winter in the south's towns");
            Assert.Greater(Rate(BirdSpecies.HouseMartin, town, 7), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.HouseMartin, town, 10)); Assert.AreEqual(0f, Rate(BirdSpecies.Jackdaw, At(Village, 69.65, 18.96), 6), "no jackdaws in Tromsø");
            Assert.Greater(Rate(BirdSpecies.Gull, Sea, 6), Rate(BirdSpecies.GreatBlackBackedGull, Sea, 6)); Assert.Less(Rate(BirdSpecies.CommonGull, Sea, 1), Rate(BirdSpecies.CommonGull, Sea, 6), "common gulls leave");
            var river = Site(forest: 0.5f, wet: 0.2f, seaShare: 0f);
            Assert.Greater(Rate(BirdSpecies.CommonSandpiper, river, 6), 0f); Assert.AreEqual(0f, Rate(BirdSpecies.CommonSandpiper, river, 10)); Assert.AreEqual(0f, Rate(BirdSpecies.CommonSandpiper, Forest, 6), "by water only");
        }

        [Test]
        public void MoreSpeciesNotMoreBirds()
        {
            // groups per km² of all species against the old species alone, at an ordinary place (no bird cliff)
            foreach (var (name, s) in new[] { ("city", City), ("village", Village), ("farm", Farm), ("forest", Forest), ("open", Site()), ("mountain", Mountain), ("sea", Sea), ("lake", Lake) })
                foreach (int m in new[] { 1, 6 })
                {
                    float old = 0f, all = 0f;
                    for (int k = 0; k < BirdRules.SpeciesCount; k++) { float r = Rate((BirdSpecies)k, s, m); all += r; if (k < (int)BirdSpecies.Raven || BirdRules.Shares((BirdSpecies)k)) old += r; }
                    TestContext.WriteLine($"{name}, month {m}: {old:0.0} → {all:0.0} groups per km²");
                    Assert.LessOrEqual(all, old * 1.12f + 0.4f, $"{name} in month {m}");
                }
            Assert.AreEqual(160, BirdLayer.MaxDrawn); Assert.AreEqual(70, BirdLayer.NearMaxDrawn);
        }

        // --- the owls (2026-12-25: "Eagle owl, great gray owl, ural owl are large owls needed in addition to tengmalms etc . Make sure they are distributed correctly") ---------------------------

        static BirdSite Land(BirdSite s, float steep, float drop) { s.SteepM = steep; s.DropM = drop; return s; }
        static readonly BirdSpecies[] Owls = { BirdSpecies.EagleOwl, BirdSpecies.UralOwl, BirdSpecies.GreatGreyOwl, BirdSpecies.TengmalmsOwl, BirdSpecies.TawnyOwl, BirdSpecies.LongEaredOwl, BirdSpecies.ShortEaredOwl, BirdSpecies.HawkOwl, BirdSpecies.PygmyOwl, BirdSpecies.SnowyOwl };

        [Test]
        public void OwlsWhereTheyLive()
        {
            const BirdSpecies eagle = BirdSpecies.EagleOwl, ural = BirdSpecies.UralOwl, grey = BirdSpecies.GreatGreyOwl, tengmalm = BirdSpecies.TengmalmsOwl, tawny = BirdSpecies.TawnyOwl, longEared = BirdSpecies.LongEaredOwl,
                shortEared = BirdSpecies.ShortEaredOwl, hawk = BirdSpecies.HawkOwl, pygmy = BirdSpecies.PygmyOwl, snowy = BirdSpecies.SnowyOwl;
            var winter = new[] { 1, 2, 3 }; var summer = new[] { 6, 7 }; var year = new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 };
            var table = new (string name, BirdSite s, int[] months, BirdSpecies[] there, BirdSpecies[] never)[]
            {
                ("Hitra, coast heath with crags", Land(At(Site(ground: 60, sea: 500), 63.55, 8.8), 80, 60), year, new[] { eagle }, new[] { ural, grey, hawk, pygmy, tengmalm, snowy }),
                ("Trysil, old forest", At(Site(ground: 700, forest: 0.7f), 61.3, 12.3), year, new[] { ural, grey, tengmalm, pygmy, hawk }, new[] { eagle, tawny, snowy, shortEared }),
                ("Pasvik, forest", At(Site(ground: 80, forest: 0.5f), 69.3, 29.3), year, new[] { grey, hawk, tengmalm }, new[] { eagle, ural, tawny, pygmy }),
                ("Hardangervidda, summer", Land(At(Site(ground: 1250), 60.2, 7.6), 40, 30), summer, new[] { shortEared }, new[] { eagle, ural, grey, tengmalm, tawny, longEared, pygmy, snowy }),
                ("Hardangervidda, winter", Land(At(Site(ground: 1250), 60.2, 7.6), 40, 30), winter, new BirdSpecies[0], Owls),
                ("Oslo, the woods north of the city", At(Site(ground: 300, forest: 0.7f), 60.05, 10.7), year, new[] { tengmalm, pygmy, tawny }, new[] { eagle, ural, snowy }),
                ("Oslo, the city", At(City, 59.91, 10.75), year, new BirdSpecies[0], Owls),
                ("Lofoten, shore", Land(At(Site(ground: 5, sea: 100), 68.15, 14.2), 100, 20), year, new BirdSpecies[0], new[] { ural, grey, tawny, tengmalm, hawk, pygmy }),
                ("Jæren, farmland, summer", At(Site(ground: 30, sea: 2500, field: true, houses: 1, around: 3), 58.75, 5.65), summer, new[] { longEared }, new[] { ural, grey, tengmalm, hawk, snowy }),
                ("Finnmark, the high fell", At(Site(ground: 700), 70.3, 27), summer, new[] { snowy, shortEared }, new[] { eagle, ural, tengmalm, tawny, pygmy, grey }),
                ("Dovre, the high fell", At(Site(ground: 1300), 62.3, 9.6), year, new BirdSpecies[0], new[] { snowy, eagle, tawny, pygmy }),
                ("Bergen, western woods", At(Site(ground: 150, sea: 1000, forest: 0.7f), 60.4, 5.4), year, new[] { tawny, pygmy, tengmalm }, new[] { ural, grey, snowy, hawk }),
            };
            foreach (var (name, s, months, there, never) in table)
            {
                foreach (var o in Owls) { float most = 0f; foreach (int m in year) most = math.max(most, Rate(o, s, m)); if (most > 0f) TestContext.WriteLine($"{name}: {o} up to {most:0.0000} per km²"); }
                foreach (int m in months) { foreach (var o in there) Assert.Greater(Rate(o, s, m), 0f, $"{o} at {name}, month {m}"); foreach (var o in never) Assert.AreEqual(0f, Rate(o, s, m), $"no {o} at {name}, month {m}"); }
            }
        }

        /// <summary>The great grey owl's face (owner 2026-12-25: "should have the charactistic face"): a round disc wider than the body behind it, dark rings on grey, white crescents between small yellow eyes, black chin.</summary>
        [Test]
        public void TheGreatGreyOwlHasItsFace()
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            BirdModels.Build(BirdSpecies.GreatGreyOwl, BirdPose.Folded, p, n, c, t);
            float body = 0f, face = 0f, low = 9f, high = 0f; for (int i = 0; i < 36; i++) body = math.max(body, p[i].x);
            int white = 0, yellow = 0, black = 0, rings = 0; float front = 0f; foreach (var v in p) front = math.max(front, v.z);
            for (int i = 66; i < p.Count; i++)
            {
                if (p[i].z < front - 0.13f) continue;   // the face only
                face = math.max(face, p[i].x); low = math.min(low, p[i].y); high = math.max(high, p[i].y);
                if (c[i].r > 0.7f && c[i].b > 0.6f) white++; else if (c[i].r > 0.7f && c[i].b < 0.2f) yellow++; else if (c[i].r < 0.01f) black++;
                if (i > 66 && math.abs(c[i].r - c[i - 1].r) > 0.02f) rings++;
            }
            Assert.Greater(face, body, "wider than the body"); Assert.AreEqual(2f * face, high - low, 0.35f * face, "round");
            Assert.Greater(white, 16); Assert.Greater(yellow, 8); Assert.Greater(black, 6); Assert.Greater(rings, 6);
        }

        [Test]
        public void TheEagleOwlOfTheCoastAndRarelyOfTheBigValleys()
        {
            float R(BirdSite s, float steep, float drop) => Rate(BirdSpecies.EagleOwl, Land(s, steep, drop), 3);
            float cliff = R(At(Site(ground: 60, sea: 400), 59.0, 5.8), 90, 60), valley = R(At(Site(ground: 420, forest: 0.6f), 61.6, 9.8), 190, 230);
            TestContext.WriteLine($"coast cliff {cliff:0.0000}, valley side {valley:0.0000} per km²");
            Assert.Greater(cliff, 4f * valley, "clearly rarer inland"); Assert.Greater(valley, 0f, "but found, on the sides of a big valley");
            foreach (var (lat, lon) in new[] { (61.6, 9.8), (61.8, 11.0), (60.95, 9.0), (60.6, 9.1), (60.0, 9.2), (58.95, 7.5), (59.5, 8.6) }) Assert.Greater(R(At(Site(ground: 420, forest: 0.6f), lat, lon), 190, 230), 0f, $"valley side at {lat}, {lon}");
            Assert.AreEqual(0f, R(At(Site(ground: 420, forest: 0.6f), 61.6, 9.8), 35, 40), "flat inland forest"); Assert.AreEqual(0f, R(At(Site(ground: 420, forest: 0.6f), 61.6, 9.8), 190, 30), "a hill with no valley below");
            Assert.AreEqual(0f, R(At(Site(ground: 1200), 60.2, 7.6), 40, 20), "the high plateau"); Assert.AreEqual(0f, R(At(Site(ground: 1300), 61.6, 9.8), 300, 400), "above the tree line");
            Assert.AreEqual(0f, R(At(Village, 61.6, 9.8), 190, 230), "not among houses"); Assert.AreEqual(0f, R(At(Site(ground: 60, sea: 400), 70, 25), 90, 60), "none in Finnmark");
        }

        [Test]
        public void OwlsAreRareAndMostSitStillByDay()
        {
            // along 10 km of road, 300 m each side
            foreach (var (name, s) in Places())
            {
                float all = 0f, large = 0f; foreach (var o in Owls) { float r = 6f * Rate(o, s, 3); all += r; if (BirdRules.Length(o) > 0.5f) large += r; }
                Assert.Less(all, 2.5f, name); Assert.Less(large, 0.25f, $"{name}: a large owl is an event");
            }
            float hedmark = Rate(BirdSpecies.UralOwl, At(Forest, 61, 12.2), 3), valley = Rate(BirdSpecies.UralOwl, At(Forest, 61, 9.5), 3); Assert.Greater(hedmark, 0f); Assert.AreEqual(0f, valley); Assert.Less(hedmark, 0.01f);
            Assert.Less(BirdRules.RodentYear(BirdSpecies.HawkOwl, 61, 2024), 0.5f * BirdRules.RodentYear(BirdSpecies.HawkOwl, 61, 2022), "hardly any in the years between");
            var noon = new BirdTime(On(6, 20), 50f); var dusk = new BirdTime(On(6, 20), -4f);
            foreach (var o in Owls)
            {
                var g = new BirdGroup { Species = o, Mode = BirdMode.Flying, Wake = 0.1f };
                Assert.AreEqual(!BirdRules.NightOwl(o), BirdRules.Out(g, noon), $"{o} on the wing at noon"); Assert.IsTrue(BirdRules.Out(g, dusk), $"{o} at dusk");
                g.Mode = BirdMode.Perched; Assert.IsTrue(BirdRules.Out(g, noon), $"{o} on its branch");
            }
        }

        /// <summary>The plans of all species but the owls as they were before the females and the new owls (2026-12-25): number of groups, birds and a hash of all they are; the numbers are those after the
        /// ranges of BirdRules.Range.cs (the same day; before: 2968, 4799, 6152 and 3977 groups).</summary>
        [TestCase(1, 15, 2989, 15086, 0x7F1F34763B0DA8A5UL)]
        [TestCase(4, 20, 4774, 18334, 0x2EBF6DACF463C919UL)]
        [TestCase(6, 20, 6148, 20730, 0xC4658EAC33CEAE4UL)]
        [TestCase(10, 5, 4002, 18375, 0xE2FD13E1776C870FUL)]
        public void ThePlansAreAsTheyWereBeforeTheFemales(int month, int day, int count, int birds, ulong hash)
        {
            ulong x = 1469598103934665603UL; int n = 0, b = 0, k = 0;
            var groups = new List<BirdGroup>();
            foreach (var (_, site) in Places())
            {
                k++; groups.Clear();
                for (int i = 0; i < 200; i++) BirdRules.PlanCell(i, k, site, new DateTime(2026, month, day), 3f, groups);
                foreach (var g in groups)
                {
                    if (g.Place) continue;   // a bird watching site's own (BirdPlaceTests)
                    if (BirdRules.Owl(g.Species) || g.Species == BirdSpecies.HoodedCrow || g.Species == BirdSpecies.Kestrel) continue;   // the owls moved, and gave some of their shares back to these two
                    n++; b += g.Count;
                    foreach (ulong v in new[] { (ulong)g.Species, (ulong)g.Mode, g.Count, (ulong)math.asuint(g.U), (ulong)math.asuint(g.V), (ulong)math.asuint(g.Wake), g.Seed }) { x ^= v; x *= 1099511628211UL; }
                }
            }
            TestContext.WriteLine($"PLAN {month}, {day}, {n}, {b}, 0x{x:X}UL");
            Assert.AreEqual((count, birds, hash), (n, b, x), "groups, birds; species, modes, places, sizes and seeds");
        }

        // --- females and fingers (2026-12-25: "wings should be rounded off with fingers. Also for ducks and passerines make sure to have female versions in addition. Flocks typically contain both") ---

        static readonly BirdSpecies[] WithHens =
        {
            BirdSpecies.Mallard, BirdSpecies.Eider, BirdSpecies.LongTailedDuck, BirdSpecies.Goldeneye, BirdSpecies.Merganser, BirdSpecies.VelvetScoter, BirdSpecies.Goosander, BirdSpecies.TuftedDuck, BirdSpecies.Wigeon, BirdSpecies.CommonScoter, BirdSpecies.Teal, BirdSpecies.KingEider,
            BirdSpecies.Sparrow, BirdSpecies.Chaffinch, BirdSpecies.Brambling, BirdSpecies.Bullfinch, BirdSpecies.Greenfinch, BirdSpecies.Siskin, BirdSpecies.Linnet, BirdSpecies.Redpoll, BirdSpecies.Crossbill, BirdSpecies.Yellowhammer, BirdSpecies.ReedBunting, BirdSpecies.SnowBunting, BirdSpecies.LaplandBunting,
            BirdSpecies.Blackbird, BirdSpecies.RingOuzel, BirdSpecies.Redstart, BirdSpecies.Wheatear, BirdSpecies.Whinchat, BirdSpecies.Bluethroat, BirdSpecies.PiedFlycatcher, BirdSpecies.Blackcap, BirdSpecies.GreyWagtail, BirdSpecies.YellowWagtail,
            BirdSpecies.SnowyOwl,
        };

        [Test]
        public void EveryDuckAndEverySongbirdWithUnlikeSexesHasAFemale()
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var c2 = new List<Color>(); var t = new List<int>();
            foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
            {
                var hen = BirdNames.HenOf(s);
                if (BirdRules.Duck(s)) Assert.AreNotEqual(s, hen, $"{s} is a duck");
                Assert.AreEqual(Array.IndexOf(WithHens, s) >= 0, hen != s, $"{s}");
                if (hen == s) continue;
                Assert.IsTrue(BirdRules.Hen(hen) && !BirdRules.Hen(s)); Assert.AreEqual(s, BirdNames.SpeciesOf(hen)); Assert.AreEqual(BirdNames.Of(s), BirdNames.Of(hen));
                Assert.AreEqual(BirdRules.Length(s), BirdRules.Length(hen)); Assert.AreEqual(BirdRules.Span(s), BirdRules.Span(hen)); Assert.AreEqual(BirdRules.Swimmer(s), BirdRules.Swimmer(hen));
                p.Clear(); n.Clear(); c.Clear(); t.Clear(); BirdModels.Build(s, BirdPose.Folded, p, n, c, t);
                p.Clear(); n.Clear(); c2.Clear(); t.Clear(); BirdModels.Build(hen, BirdPose.Folded, p, n, c2, t);
                int other = 0; for (int i = 0; i < 66; i++) if (math.abs(c[i].r - c2[i].r) + math.abs(c[i].g - c2[i].g) + math.abs(c[i].b - c2[i].b) > 0.02f) other++;
                Assert.Greater(other, 12, $"{hen}: body and head in a plumage of its own");
            }
        }

        [Test]
        public void FlocksHoldBothSexesInTheirShares()
        {
            foreach (var sp in WithHens)
                for (int m = 1; m <= 12; m++)
                {
                    int hens = 0, mixed = 0; const int flocks = 300, size = 10;
                    for (ulong f = 0; f < flocks; f++)
                    {
                        ulong seed = BirdRules.Hash(f, (ulong)sp); int h = 0;
                        for (int i = 0; i < size; i++)
                        {
                            bool hen = BirdRules.Female(sp, i, seed, On(m, 15)); if (hen) h++;
                            Assert.AreEqual(hen, BirdRules.Female(sp, i, seed, On(m, 15)), "the same for all in a room");
                            if (hen) Assert.AreEqual(BirdNames.HenOf(sp), BirdRules.ModelOf(sp, i, seed, On(m, 15)));
                        }
                        hens += h; if (h > 0 && h < size) mixed++;
                    }
                    Assert.AreEqual(BirdRules.HenShare(sp, On(m, 15)), hens / (float)(flocks * size), 0.03f, $"{sp} in month {m}"); Assert.That(BirdRules.HenShare(sp, On(m, 15)), Is.InRange(0.3f, 0.65f));
                    Assert.AreEqual(flocks, mixed, $"{sp} in month {m}: ten birds, both sexes");
                }
            foreach (var sp in new[] { BirdSpecies.Goldeneye, BirdSpecies.Bullfinch, BirdSpecies.SnowBunting }) for (ulong f = 0; f < 50; f++) Assert.AreNotEqual(BirdRules.Female(sp, 0, f, On(5, 20)), BirdRules.Female(sp, 1, f, On(5, 20)), "two in spring are a pair");
            foreach (var sp in new[] { BirdSpecies.Teal, BirdSpecies.Goosander }) for (int i = 0; i < 6; i++) Assert.AreEqual(BirdNames.HenOf(sp), BirdRules.ModelOf(sp, i, 3, On(8, 15)), "drakes in eclipse");
            foreach (var sp in new[] { BirdSpecies.Robin, BirdSpecies.Magpie, BirdSpecies.Shelduck, BirdSpecies.MuteSwan }) for (int i = 0; i < 6; i++) Assert.AreEqual(sp, BirdRules.ModelOf(sp, i, 3, January), "the sexes look alike");
            Assert.AreEqual(BirdSpecies.GreatNorthernDiver, BirdRules.ModelOf(BirdSpecies.GreatNorthernDiver, 0, 3, January)); Assert.AreEqual(BirdSpecies.GreatNorthernDiverSummer, BirdRules.ModelOf(BirdSpecies.GreatNorthernDiver, 0, 3, On(5, 5)));
        }

        /// <summary>The outline of the spread wing's outer sixth, seen from above: how many separate feathers a line along the bird crosses there.</summary>
        static int Fingers(BirdSpecies s, BirdPose pose)
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            BirdModels.Build(s, pose, p, n, c, t);
            float tip = 0f; foreach (var v in p) tip = math.max(tip, v.x);
            int most = 0;
            for (float share = 0.88f; share < 0.97f; share += 0.01f)
            {
                var cuts = new List<(float a, float b)>();
                for (int i = 0; i < t.Count; i += 3)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < 3; k++) { Vector3 a = p[t[i + k]], b = p[t[i + (k + 1) % 3]]; float x = tip * share; if ((a.x - x) * (b.x - x) < 0f) { float z = math.lerp(a.z, b.z, (x - a.x) / (b.x - a.x)); lo = math.min(lo, z); hi = math.max(hi, z); } }
                    if (hi > lo) cuts.Add((lo, hi));
                }
                cuts.Sort((a, b) => a.a.CompareTo(b.a));
                int parts = 0; float end = float.MinValue; foreach (var (a, b) in cuts) { if (a > end + 0.002f * tip) parts++; end = math.max(end, b); }
                most = math.max(most, parts);
            }
            return most;
        }

        [Test]
        public void EaglesAndHawksHaveFingersFalconsPointedWings()
        {
            foreach (var pose in new[] { BirdPose.Glide, BirdPose.Up, BirdPose.Down })
            {
                foreach (var (sp, least) in new[] { (BirdSpecies.GoldenEagle, 4), (BirdSpecies.WhiteTailedEagle, 4), (BirdSpecies.CommonBuzzard, 3), (BirdSpecies.RoughLeggedBuzzard, 3), (BirdSpecies.Goshawk, 3), (BirdSpecies.Sparrowhawk, 3), (BirdSpecies.HenHarrier, 3), (BirdSpecies.Osprey, 3), (BirdSpecies.Raven, 3), (BirdSpecies.Crane, 3) })
                { int f = Fingers(sp, pose); if (pose == BirdPose.Glide) TestContext.WriteLine($"{sp}: {f}"); Assert.GreaterOrEqual(f, least, $"{sp} {pose}"); }
                foreach (var sp in new[] { BirdSpecies.Gyrfalcon, BirdSpecies.Peregrine, BirdSpecies.Merlin, BirdSpecies.Hobby, BirdSpecies.Kestrel }) Assert.AreEqual(1, Fingers(sp, pose), $"{sp} {pose}: a pointed wing");
            }
        }

        /// <summary>A standing bird's legs are seen from the side as from the front.</summary>
        [Test]
        public void LegsAreSeenFromTheSide()
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            foreach (var sp in new[] { BirdSpecies.Robin, BirdSpecies.HoodedCrow, BirdSpecies.Crane, BirdSpecies.GoldenEagle })
            {
                p.Clear(); n.Clear(); c.Clear(); t.Clear(); BirdModels.Build(sp, BirdPose.Folded, p, n, c, t);
                float2 x = new float2(9f, -9f), z = new float2(9f, -9f);
                foreach (var v in p) if (v.x > 0f && v.y < 0.001f) { x = new float2(math.min(x.x, v.x), math.max(x.y, v.x)); z = new float2(math.min(z.x, v.z), math.max(z.y, v.z)); }
                Assert.Greater(z.y - z.x, 0.002f, $"{sp}"); Assert.AreEqual(x.y - x.x, z.y - z.x, 1e-4f, $"{sp}: as wide from the side");
            }
        }

        [Test]
        public void HensAmongTheDrakesAndAllBrownInLateSummer()
        {
            foreach (var (sp, hen) in new[] { (BirdSpecies.Mallard, BirdSpecies.MallardHen), (BirdSpecies.Eider, BirdSpecies.EiderHen) })
            {
                int hens = 0;
                for (int i = 0; i < 10; i++) { if (BirdRules.ModelOf(sp, i, 3, January) == hen) hens++; Assert.AreEqual(hen, BirdRules.ModelOf(sp, i, 3, On(8, 15)), "drakes in eclipse"); }
                Assert.AreEqual(5, hens, $"half the {sp}s in January");
            }
            Assert.AreEqual(BirdSpecies.Gull, BirdRules.ModelOf(BirdSpecies.Gull, 1, 3, January));
        }

        [Test]
        public void TheNewBirdsKeepOffRoadsAndClearOfRoofs()
        {
            int ground = 0, loops = 0;
            foreach (var (day, lat) in new[] { (On(6, 15), 0), (On(12, 15), 0), (On(10, 10), 0) })
                foreach (var f in new[] { new Utm33(500, 700), new Utm33(500, 50), new Utm33(3000, 1500), new Utm33(2400, 400) })
                {
                    var w = new TestWorld();
                    var layer = new BirdLayer(w) { Density = 40f };
                    try
                    {
                        layer.SetDate(day);
                        layer.Update(f, 1000, new Utm33(-99999, -99999), 0f, timed: false);
                        var groups = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                        layer.Groups(groups);
                        foreach (var g in groups)
                            if (g.mode == BirdMode.Ground && BirdRules.KeepsOffRoads(g.species))
                                foreach (var p in g.pos) { ground++; Assert.IsFalse(w.OnRoad(new Utm33(p.x, p.y)), $"{g.species} on the road"); }
                        var fly = new List<(BirdSpecies species, double2 anchor, float anchorY, float radius, float height, float spread)>();
                        layer.Loops(fly);
                        foreach (var l in fly)
                        {
                            loops++;
                            for (int i = 0; i < 24; i++)
                            {
                                float a = i * math.PI / 12f;
                                var p = new Utm33(l.anchor.x + l.radius * math.sin(a), l.anchor.y + l.radius * math.cos(a));
                                float roof = w.Roof(p);
                                if (!float.IsNaN(roof)) Assert.Greater(l.anchorY + l.height, roof + 2f, $"{l.species} flies through a house");
                                if (BirdRules.OverWater(l.species)) Assert.IsTrue(w.Wet(p), $"{l.species} keeps over the water");
                            }
                        }
                    }
                    finally { layer.Dispose(); }
                }
            Assert.Greater(ground, 20); Assert.Greater(loops, 50);
        }

        /// <summary>A tile's trees are scattered again when its houses and roads land: no bird is left sitting in the air (Oslo survey 2026-12-23).</summary>
        [Test]
        public void PerchedBirdsMoveWhenTheirTreeIsGone()
        {
            var w = new TestWorld();
            var layer = new BirdLayer(w) { Density = 30f };
            try
            {
                var focus = new Utm33(1300, 800);
                Plan(layer, focus);
                for (int i = 0; i < w.Trees.Count; i++) w.Trees[i] += new double2(11, 7);
                w.Trees.RemoveRange(0, w.Trees.Count / 2);
                for (int i = 0; i < layer.CellCount; i++) layer.Update(focus, 1000, new Utm33(-99999, -99999), 0f, timed: false);
                var groups = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                layer.Groups(groups);
                int perched = 0;
                foreach (var g in groups)
                    if (g.mode == BirdMode.Perched) { perched++; Assert.IsTrue(w.Tree(new Utm33(g.anchor.x, g.anchor.y), 0.1f, out _, out _, out _, out _), $"{g.species} sits where a tree was"); }
                Assert.Greater(perched, 20);
            }
            finally { layer.Dispose(); }
        }

        /// <summary>Cells and eagles planned before the tile with the sea was in: when it comes they are as if it had been there at once, and the birds that were right stay (Reine 2026-12-25: no sea eagles).</summary>
        [Test]
        public void TheSeaInTheNextTileBringsItsBirdsWhenItComes()
        {
            var w = new TestWorld { SouthLate = true };
            BirdLayer late = new BirdLayer(w) { Density = 30f }, right = new BirdLayer(new TestWorld()) { Density = 30f };
            try
            {
                var focus = new Utm33(3500, 500);
                List<string> Keys(BirdLayer layer)
                {
                    var l = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>(); layer.Groups(l);
                    var k = new List<string>(); foreach (var g in l) if (g.anchor.y > 0.0) k.Add($"{g.species} {g.mode} {g.anchor.x:0.0},{g.anchor.y:0.0}");
                    var e = new List<(long cx, long cy, EaglePlan plan, BirdSite site)>(); layer.Eagles(e); foreach (var x in e) k.Add($"{x.plan.Species} {x.cx},{x.cy}");
                    k.Sort(StringComparer.Ordinal); return k;
                }
                Plan(late, focus); Plan(right, focus);
                var before = Keys(late); var want = Keys(right);
                CollectionAssert.AreNotEqual(want, before, "without the sea");
                w.SouthLate = false;
                for (int i = 0; i < 4 * right.CellCount; i++) late.Update(focus, 1000, new Utm33(-99999, -99999), 0f, timed: false);
                CollectionAssert.AreEqual(want, Keys(late), "as if the sea had been there at once");
                int eagles = 0;
                for (int slot = 1; slot <= 60; slot++)
                {
                    foreach (var l in new[] { late, right }) l.Update(focus, 1000 + slot * BirdRules.EagleSlot, new Utm33(-99999, -99999), 0f, timed: false);
                    CollectionAssert.AreEqual(Keys(right), Keys(late), $"half hour {slot}"); if (Keys(late).Exists(x => x.StartsWith("WhiteTailedEagle"))) eagles++;
                }
                Assert.Greater(eagles, 0, "sea eagles by the sea");
                int planned = late.Stats.Cells; for (int i = 0; i < 2 * right.CellCount; i++) late.Update(focus, 1000, new Utm33(-99999, -99999), 0f, timed: false);
                Assert.AreEqual(planned, late.Stats.Cells, "and no cell is planned over and over");
            }
            finally { late.Dispose(); right.Dispose(); }
        }

        /// <summary>Cells planned as sea before the real heights came are planned again as the land they are (Værøy survey 2026-12-23).</summary>
        [Test]
        public void CellsPlannedBeforeTheHeightsCameArePlannedAgain()
        {
            var w = new TestWorld { Flooded = true };
            BirdLayer late = new BirdLayer(w) { Density = 20f }, right = new BirdLayer(new TestWorld()) { Density = 20f };
            try
            {
                var focus = new Utm33(3500, 2500);
                Plan(late, focus);
                Assert.Greater(late.Stats.Groups[(int)BirdSpecies.Eider], 0, "planned as sea");
                w.Flooded = false;
                for (int i = 0; i < 4 * late.CellCount; i++) late.Update(focus, 1000, new Utm33(-99999, -99999), 0f, timed: false);
                List<string> Keys(List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)> l)
                { var k = new List<string>(); foreach (var g in l) k.Add($"{g.species} {g.habitat} {g.anchor.x:0.0},{g.anchor.y:0.0}"); k.Sort(StringComparer.Ordinal); return k; }
                var a = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                late.Groups(a);
                var b = Plan(right, focus);
                Assert.Greater(b.Count, 20);
                CollectionAssert.AreEqual(Keys(b), Keys(a), "as if the heights had been there at once");
            }
            finally { late.Dispose(); right.Dispose(); }
        }

        [Test]
        public void WaxwingsSitInBroadleafTreesOnly()
        {
            foreach (bool conifers in new[] { false, true })
            {
                var layer = new BirdLayer(new TestWorld { Conifers = conifers }) { Density = 50f };
                try
                {
                    layer.SetDate(On(12, 1));
                    layer.Update(new Utm33(1060, 760), 1000, new Utm33(-99999, -99999), 0f, timed: false);
                    var groups = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
                    layer.Groups(groups);
                    int perched = groups.FindAll(g => g.species == BirdSpecies.Waxwing && g.mode == BirdMode.Perched).Count;
                    if (conifers) Assert.AreEqual(0, perched, "no berries in a spruce");
                    else Assert.Greater(perched, 0, "a flock in the birches by the town");
                    Assert.IsTrue(groups.Exists(g => g.species == BirdSpecies.Waxwing && g.mode == BirdMode.Flying), "a flock on the wing");
                    Assert.Greater(layer.Stats.Groups[(int)BirdSpecies.Bullfinch], 0, "bullfinches in either");
                }
                finally { layer.Dispose(); }
            }
        }

        /// <summary>
        /// Rally/Boats turns the normal of a face seen from behind, so a face wound against its normals is lit from the wrong side: the gulls had one black wing
        /// (Vardø picture 2026-12-23).
        /// </summary>
        [Test]
        public void FacesAreWoundTheWayTheirNormalsPoint()
        {
            var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>(); var t = new List<int>();
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
                for (int pose = 0; pose < BirdMesh.Poses; pose++)
                {
                    p.Clear(); n.Clear(); c.Clear(); t.Clear();
                    BirdModels.Build((BirdSpecies)k, (BirdPose)pose, p, n, c, t);
                    for (int i = 0; i < t.Count; i += 3)
                    {
                        var face = Vector3.Cross(1000f * (p[t[i + 1]] - p[t[i]]), 1000f * (p[t[i + 2]] - p[t[i]]));
                        Assert.GreaterOrEqual(Vector3.Dot(face, n[t[i]] + n[t[i + 1]] + n[t[i + 2]]), -1e-3f, $"{(BirdSpecies)k} {(BirdPose)pose}, triangle {i / 3}");
                    }
                }
        }

        [Test]
        public void BirdsLinkParameter()
        {
            Assert.AreEqual(1f, Rally.Gameplay.GameController.BirdDensity("?drive=59.9,10.7"));
            Assert.AreEqual(0f, Rally.Gameplay.GameController.BirdDensity("?drive=59.9,10.7&birds=0"));
            Assert.AreEqual(10f, Rally.Gameplay.GameController.BirdDensity("?birds=10&t=dusk"));
            Assert.AreEqual(50f, Rally.Gameplay.GameController.BirdDensity("&birds=500"));
        }
    }
}
