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
            Assert.Greater(BirdRules.Rate(BirdSpecies.Gull, inlandTown, June), 0f, "common gulls inland in summer");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Gull, inlandTown, January), "no gulls inland in winter (migrants gone)");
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
                Assert.IsFalse(BirdRules.Out(g, night), $"{g.Species} out at night");
                if (!BirdRules.Songbird(g.Species)) continue;
                songbirds++;
                Assert.IsFalse(BirdRules.Out(g, midnightSun), $"{g.Species} out at 23:30");
            }
            Assert.Greater(songbirds, 100);
        }

        [Test]
        public void WinterHasResidentsOnlyAndFewerSmallBirdsInTheWoods()
        {
            Assert.IsTrue(BirdRules.Winter(January)); Assert.IsFalse(BirdRules.Winter(June));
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
            foreach (var m in new[] { 1, 2, 3, 4, 10, 11, 12 })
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
                Assert.Greater(jun, jan * 1.2, $"{name}: June {jun:0} vs January {jan:0} birds per km²");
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
            Assert.That(chaffinches, Is.InRange(10.0, 60.0), "chaffinches in the woods");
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

        sealed class TestWorld : IBirdWorld
        {
            public readonly List<FootprintBox> Houses = new List<FootprintBox>();
            public readonly List<double2> Trees = new List<double2>();
            public const float TreeH = 12f, RoadN = 1500f, RoadHalf = 3f;
            public bool AllRoad, LakeFrozen;
            /// <summary>A lake (surface 10.4 m) in E 2200–2600, N 200–600.</summary>
            public static bool InLake(Utm33 p) => p.E > 2200 && p.E < 2600 && p.N > 200 && p.N < 600;
            public TestWorld()
            {
                for (double n = 256 + 12.5; n < 1280; n += 25) for (double e = 12.5; e < 1024; e += 25) Houses.Add(new FootprintBox { Centre = new double2(e, n), HalfLength = 7.5f, HalfWidth = 7.5f, Height = 9f });
                for (double n = 200; n < 1400; n += 30) for (double e = 1100; e < 1600; e += 30) Trees.Add(new double2(e, n));
            }
            public bool Ready(Utm33 p) => true;
            public float Top(Utm33 p) => p.N < 0 ? 0f : 10f;
            public float Natural(Utm33 p) => p.N < 0 ? 0f : 10f;
            public int Sea(Utm33 p) => p.N < 0 ? 1 : 0;
            public int Alpine(Utm33 p) => 0;
            public bool Wet(Utm33 p) => p.N < 0 || InLake(p);
            public bool OpenWater(Utm33 p, out float surface, out bool sea)
            {
                sea = p.N < 0; surface = sea ? Rally.World.Water.SeaLevel : 10.4f;
                return sea || (InLake(p) && !LakeFrozen);
            }
            public float TreeLine(Utm33 p) => 900f;
            public float Forest(Utm33 p, out bool field) { field = p.E > 2000; return p.E > 1100 && p.E < 1600 ? 0.5f : 0.05f; }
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
            public bool OnCarriageway(Utm33 p, out double2 toVerge, out float metres)
            {
                double d = AllRoad ? 0.5 : p.N - RoadN;
                toVerge = new double2(0, d >= 0 ? 1 : -1);
                metres = (float)(RoadHalf - math.abs(d)) + 2f;
                return math.abs(d) <= RoadHalf;
            }
            public bool Tree(Utm33 p, float radius, out double2 trunk, out float groundY, out float height, out float crown)
            {
                trunk = default; groundY = 10f; height = TreeH; crown = TreeH * 0.24f;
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
                                Assert.That(g.y[i] - 10f, Is.InRange(0.4f * TestWorld.TreeH, 0.9f * TestWorld.TreeH), "in the crown");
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

        // --- models ---------------------------------------------------------------------------------------------------------

        [Test]
        public void ModelsAreSmallAndTrueToSize()
        {
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
                for (int p = 0; p < 4; p++)
                {
                    var sp = (BirdSpecies)k; var pose = (BirdPose)p;
                    var m = BirdMesh.Build(sp, pose);
                    try
                    {
                        Assert.Less(m.vertexCount, 200, $"{sp} {pose} low poly");
                        var b = m.bounds;
                        Assert.That(b.size.z, Is.InRange(BirdRules.Length(sp) * 0.8f, BirdRules.Length(sp) * 1.5f), $"{sp} {pose} length");
                        if (pose == BirdPose.Glide) Assert.That(b.size.x, Is.InRange(BirdRules.Span(sp) * 0.8f, BirdRules.Span(sp) * 1.15f), $"{sp} span");
                        if (pose == BirdPose.Folded) { Assert.Less(b.size.x, BirdRules.Span(sp) * 0.5f, $"{sp} folded"); Assert.AreEqual(0f, b.min.y, 0.01f, $"{sp} stands on its feet"); }
                    }
                    finally { UnityEngine.Object.DestroyImmediate(m); }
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
