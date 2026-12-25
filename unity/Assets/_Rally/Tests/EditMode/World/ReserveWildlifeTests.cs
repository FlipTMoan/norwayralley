using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// More birds and wildlife in protected areas, and species by place and season (tasks/plan_20261221_reserve_wildlife.md):
    /// the reserve factors, the new birds' places, seasons and hours, the multiplier in the plans (and nothing moved outside a
    /// reserve), determinism, the draw cap, the reserve moose stream, and the baked protected-area layer.
    /// </summary>
    public class ReserveWildlifeTests
    {
        static readonly DateTime June = new DateTime(2026, 6, 15, 12, 0, 0), January = new DateTime(2026, 1, 15, 12, 0, 0),
            April = new DateTime(2026, 4, 10, 12, 0, 0), September = new DateTime(2026, 9, 20, 12, 0, 0), December = new DateTime(2026, 12, 15, 12, 0, 0);

        [SetUp, TearDown] public void NoData() => WildlifeAreas.Data = null;

        static BirdSite Site(double lat = 61, float ground = 100, float sea = BirdRules.FarSea, float forest = 0.1f, int houses = 0, int around = 0,
            bool field = false, bool water = false, float treeLine = 900f, float wet = -1f, float seaShare = -1f, ReserveKind reserve = ReserveKind.None)
            => new BirdSite { Lat = lat, GroundM = ground, SeaM = sea, Forest = forest, Houses = houses, HousesAround = around, Field = field, Water = water, TreeLineM = treeLine,
                WaterShare = wet >= 0f ? wet : water ? 1f : 0f, SeaShare = seaShare >= 0f ? seaShare : water && sea <= 0f ? 1f : 0f, Reserve = reserve };

        static BirdSite Mountain => Site(ground: 1200);
        static BirdSite Forest => Site(forest: 0.7f);
        static BirdSite Bog => Site(forest: 0.1f);
        static BirdSite CoastFarm => Site(lat: 59.3, ground: 10, sea: 800, field: true, houses: 1, around: 3);
        static BirdSite Shore => Site(lat: 59.3, ground: 5, sea: 100);
        static BirdSite SouthLake => Site(lat: 60.8, ground: 125, sea: 40000, water: true, wet: 1f, seaShare: 0f);
        static BirdSite NorthLake => Site(lat: 69.0, ground: 400, sea: 40000, water: true, wet: 1f, seaShare: 0f, treeLine: 500f);
        static BirdSite Sea => Site(lat: 63.7, ground: 0, sea: 0, water: true);

        // ---- the factors ----------------------------------------------------------------------------------------------

        [Test]
        public void ReserveFactorsRaiseTheWildOnesOnly()
        {
            Assert.AreEqual(ReserveKind.Seabird, NatureReserve.FromTag((byte)'S'));
            Assert.AreEqual(ReserveKind.Wetland, NatureReserve.FromTag((byte)'W'));
            Assert.AreEqual(ReserveKind.NationalPark, NatureReserve.FromTag((byte)'N'));
            Assert.AreEqual(ReserveKind.Forest, NatureReserve.FromTag((byte)'F'));
            Assert.AreEqual(ReserveKind.Reserve, NatureReserve.FromTag((byte)'R'));
            Assert.AreEqual(ReserveKind.Landscape, NatureReserve.FromTag((byte)'L'));
            Assert.AreEqual(ReserveKind.None, NatureReserve.FromTag(0));
            Assert.AreEqual(ReserveKind.None, NatureReserve.FromTag((byte)'Q'));
            foreach (ReserveKind r in Enum.GetValues(typeof(ReserveKind)))
                foreach (WildGuild g in Enum.GetValues(typeof(WildGuild)))
                {
                    float f = NatureReserve.Factor(r, g);
                    if (r == ReserveKind.None || g == WildGuild.Town) Assert.AreEqual(1f, f, $"{r} {g}");
                    else Assert.That(f, Is.InRange(1f, 5f), $"{r} {g}");
                }
            Assert.AreEqual(5f, NatureReserve.Factor(ReserveKind.Wetland, WildGuild.Water), "bird sanctuaries: many more water birds");
            Assert.AreEqual(5f, NatureReserve.Factor(ReserveKind.Seabird, WildGuild.Water));
            Assert.Greater(NatureReserve.Factor(ReserveKind.Forest, WildGuild.Forest), NatureReserve.Factor(ReserveKind.Forest, WildGuild.Water), "forest reserves: forest birds");
            Assert.AreEqual(2f, NatureReserve.Factor(ReserveKind.NationalPark, WildGuild.Mammal), "national parks: twice the animals");
            Assert.AreEqual(WildGuild.Town, BirdRules.Guild(BirdSpecies.Pigeon));
            Assert.AreEqual(WildGuild.Water, BirdRules.Guild(BirdSpecies.WhooperSwan));
            Assert.AreEqual(WildGuild.Raptor, BirdRules.Guild(BirdSpecies.GoldenEagle));
        }

        // ---- species by place, season and hour ----------------------------------------------------------------------

        [Test]
        public void PtarmiganIsWhiteInWinterBrownInSummerOnTheMountain()
        {
            Assert.Greater(BirdRules.Rate(BirdSpecies.Ptarmigan, Mountain, June), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.PtarmiganWhite, Mountain, June), "no white bird in June");
            Assert.Greater(BirdRules.Rate(BirdSpecies.PtarmiganWhite, Mountain, January), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Ptarmigan, Mountain, January), "no brown bird in January");
            Assert.Greater(BirdRules.Rate(BirdSpecies.PtarmiganWhite, Mountain, December), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Ptarmigan, Forest, June), "not in the lowland woods");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Ptarmigan, SouthLake, June));
            Assert.Greater(BirdRules.Rate(BirdSpecies.GoldenPlover, Mountain, June), 0f, "golden plover on the summer heath");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.GoldenPlover, Mountain, January));
        }

        [Test]
        public void GeeseAndCranesCome_InSpringFlyOverOnTheWayAndLeaveInAutumn()
        {
            Assert.Greater(BirdRules.Rate(BirdSpecies.GreylagGoose, CoastFarm, June), 0f, "geese on the coastal fields in summer");
            Assert.Greater(BirdRules.Rate(BirdSpecies.GreylagGoose, CoastFarm, April), BirdRules.Rate(BirdSpecies.GreylagGoose, CoastFarm, June), "more on the way in spring");
            foreach (var m in new[] { 1, 2, 11, 12 })
            {
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.GreylagGoose, CoastFarm, new DateTime(2026, m, 15)), $"geese in month {m}");
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Crane, Bog, new DateTime(2026, m, 15)), $"cranes in month {m}");
                Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Oystercatcher, Shore, new DateTime(2026, m, 15)), $"oystercatchers in month {m}");
            }
            Assert.Greater(BirdRules.Rate(BirdSpecies.Crane, Bog, June), 0f, "cranes on the bogs in summer");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Crane, Mountain, June), "not on the bare fjell");
            // flocks on the move fly in a V; in summer they graze
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 3000; i++) BirdRules.PlanCell(i, 1, CoastFarm, September, 5f, groups);
            var geese = groups.FindAll(g => g.Species == BirdSpecies.GreylagGoose);
            Assert.IsTrue(geese.Exists(g => g.Mode == BirdMode.Flying && g.Count >= 15), "migrating flocks in September");
            groups.Clear();
            for (int i = 0; i < 3000; i++) BirdRules.PlanCell(i, 1, CoastFarm, June, 5f, groups);
            geese = groups.FindAll(g => g.Species == BirdSpecies.GreylagGoose);
            Assert.Greater(geese.Count, 0);
            Assert.IsFalse(geese.Exists(g => g.Mode == BirdMode.Flying), "no migration in June");
        }

        [Test]
        public void SwansWinterInTheSouthAndBreedInTheNorth()
        {
            Assert.Greater(BirdRules.Rate(BirdSpecies.WhooperSwan, SouthLake, January), 0f, "on open water in the south in winter");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.WhooperSwan, SouthLake, June), "gone north in summer");
            Assert.Greater(BirdRules.Rate(BirdSpecies.WhooperSwan, NorthLake, June), 0f, "breeding on northern lakes");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.WhooperSwan, NorthLake, January), "not in the frozen north in winter");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.WhooperSwan, Forest, January), "only on water");
            Assert.IsTrue(BirdRules.FreshWater(BirdSpecies.WhooperSwan) && BirdRules.FreshWater(BirdSpecies.GreylagGoose));
            Assert.IsFalse(BirdRules.FreshWater(BirdSpecies.Cormorant), "cormorants at sea");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Cormorant, Sea, January), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Cormorant, SouthLake, June));
        }

        [Test]
        public void HeronsAtTheWaterGrouseInTheWoodsAndBusiestAtDusk()
        {
            Assert.Greater(BirdRules.Rate(BirdSpecies.GreyHeron, Shore, January), 0f, "herons on the coast all year");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.GreyHeron, Mountain, June));
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.GreyHeron, Forest, June), "no water: no heron");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.GreyHeron, Site(lat: 70.5, ground: 5, sea: 100), June), "not in the far north");
            Assert.Greater(BirdRules.Rate(BirdSpecies.Capercaillie, Forest, January), 0f, "capercaillie in the forest all year");
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.Capercaillie, Bog, June), "not on the open bog");
            Assert.Greater(BirdRules.Rate(BirdSpecies.BlackGrouse, Bog, June), 0f);
            Assert.AreEqual(0f, BirdRules.Rate(BirdSpecies.BlackGrouse, Mountain, June), "not above the trees");
            foreach (var sp in new[] { BirdSpecies.BlackGrouse, BirdSpecies.Capercaillie, BirdSpecies.Crane, BirdSpecies.GreyHeron })
            {
                Assert.Greater(BirdRules.Activity(sp, 0f, 5), BirdRules.Activity(sp, 40f, 12), $"{sp}: more at dawn than at noon");
                Assert.AreEqual(0f, BirdRules.Activity(sp, -15f, 1), $"{sp} in the dark");
            }
            // black grouse cocks gather at the lek in spring
            var groups = new List<BirdGroup>();
            for (int i = 0; i < 4000; i++) BirdRules.PlanCell(i, 2, Bog, new DateTime(2026, 4, 25, 5, 0, 0), 5f, groups);
            Assert.IsTrue(groups.Exists(g => g.Species == BirdSpecies.BlackGrouse && g.Count >= 6), "a lek in April");
        }

        [Test]
        public void NewSpeciesModelsHaveNecksLegsAndRealSizes()
        {
            foreach (var sp in new[] { BirdSpecies.WhooperSwan, BirdSpecies.GreyHeron, BirdSpecies.Crane })
            {
                var m = BirdMesh.Build(sp, BirdPose.Folded);
                try { Assert.Greater(m.bounds.size.y, BirdRules.Length(sp) * 0.5f, $"{sp} stands tall"); }
                finally { UnityEngine.Object.DestroyImmediate(m); }
            }
            var g = BirdMesh.Build(BirdSpecies.Ptarmigan, BirdPose.Folded);
            try { Assert.Less(g.bounds.size.y, 0.4f, "a ptarmigan is small"); }
            finally { UnityEngine.Object.DestroyImmediate(g); }
        }

        // ---- the multiplier in the plans ------------------------------------------------------------------------------

        static Dictionary<BirdSpecies, int> Count(BirdSite s, DateTime day, int cells)
        {
            var groups = new List<BirdGroup>();
            var n = new Dictionary<BirdSpecies, int>();
            for (int i = 0; i < cells; i++)
            {
                groups.Clear();
                BirdRules.PlanCell(i, 7, s, day, 1f, groups);
                foreach (var gr in groups) n[gr.Species] = (n.TryGetValue(gr.Species, out int c) ? c : 0) + 1;
            }
            return n;
        }

        static int Of(Dictionary<BirdSpecies, int> n, BirdSpecies s) => n.TryGetValue(s, out int c) ? c : 0;

        [Test]
        public void AWetlandReserveHasFarMoreWaterBirdsAndTheSameTownBirds()
        {
            var lake = Site(lat: 59.3, ground: 5, sea: 2000, water: true, wet: 1f, seaShare: 0f);
            var reserve = lake; reserve.Reserve = ReserveKind.Wetland;
            var a = Count(lake, June, 4000); var b = Count(reserve, June, 4000);
            int wa = Of(a, BirdSpecies.Mallard) + Of(a, BirdSpecies.GreylagGoose), wb = Of(b, BirdSpecies.Mallard) + Of(b, BirdSpecies.GreylagGoose);
            TestContext.WriteLine($"water birds on 4000 lake cells: {wa} outside, {wb} in a wetland reserve");
            Assert.Greater(wb, wa * 3.5, "about five times the water birds");
            Assert.AreEqual(Of(a, BirdSpecies.HoodedCrow), Of(b, BirdSpecies.HoodedCrow), "crows (people's birds) as many as outside");
            // the forest reserve: forest birds three times
            var forest = Forest; var fr = Forest; fr.Reserve = ReserveKind.Forest;
            var c = Count(forest, June, 4000); var d = Count(fr, June, 4000);
            Assert.Greater(Of(d, BirdSpecies.Chaffinch), Of(c, BirdSpecies.Chaffinch) * 2.2, "chaffinches in a forest reserve");
            Assert.Greater(Of(d, BirdSpecies.Capercaillie), Of(c, BirdSpecies.Capercaillie), "capercaillie in a forest reserve");
        }

        [Test]
        public void ReservePlansAreDeterministicAndNoneLeavesThePlansAsTheyWere()
        {
            var s = Forest; s.Reserve = ReserveKind.NationalPark;
            var a = new List<BirdGroup>(); var b = new List<BirdGroup>();
            for (int i = 0; i < 300; i++) { BirdRules.PlanCell(i, 3, s, June, 1f, a); BirdRules.PlanCell(i, 3, s, June, 1f, b); }
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].Seed, b[i].Seed); Assert.AreEqual(a[i].Mode, b[i].Mode); Assert.AreEqual(a[i].Count, b[i].Count); }
            // a species' stream does not depend on the others: the town birds of a reserve cell are those of the same cell outside
            var o = new List<BirdGroup>(); var r = new List<BirdGroup>();
            var village = Site(houses: 3, around: 20); var vr = village; vr.Reserve = ReserveKind.Landscape;
            for (int i = 0; i < 300; i++) { BirdRules.PlanCell(i, 4, village, June, 1f, o); BirdRules.PlanCell(i, 4, vr, June, 1f, r); }
            var oc = o.FindAll(g => BirdRules.Guild(g.Species) == WildGuild.Town); var rc = r.FindAll(g => BirdRules.Guild(g.Species) == WildGuild.Town);
            Assert.AreEqual(oc.Count, rc.Count);
            for (int i = 0; i < oc.Count; i++) Assert.AreEqual(oc[i].Seed, rc[i].Seed);
        }

        [Test]
        public void EaglesMoreOftenOverAReserve()
        {
            var coast = Site(lat: 63.7, ground: 20, sea: 500);
            var sr = coast; sr.Reserve = ReserveKind.Seabird;
            int a = 0, b = 0;
            for (long slot = 0; slot < 4000; slot++)
            {
                if (BirdRules.PlanEagle(1, 2, slot, coast, 1f, out _)) a++;
                if (BirdRules.PlanEagle(1, 2, slot, sr, 1f, out _)) b++;
            }
            Assert.Greater(b, a * 2, $"sea eagles: {a} outside, {b} over a seabird reserve");
        }

        // ---- mammals --------------------------------------------------------------------------------------------------

        [Test]
        public void MammalsAreMoreCommonInANationalParkAndMooseHaveTheirOwnStream()
        {
            var when = new WildTime(new DateTime(2026, 1, 15, 15, 30, 0), 0.0);   // dusk
            var hv = new WildSite(60.4, 7.4, 1100f); var hvn = new WildSite(60.4, 7.4, 1100f, ReserveKind.NationalPark);
            float r0 = WildlifeRules.Per100Km(ActorKind.Reindeer, hv, when), r1 = WildlifeRules.Per100Km(ActorKind.Reindeer, hvn, when);
            Assert.Greater(r0, 0f, "wild reindeer on Hardangervidda");
            Assert.AreEqual(r0 * 2f, r1, 1e-4f, "twice as often in the national park");
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Moose, new WildSite(61.0, 10.5, 300f), when), "no reserve: no reserve moose");
            Assert.Greater(WildlifeRules.Per100Km(ActorKind.Moose, new WildSite(61.0, 10.5, 300f, ReserveKind.NationalPark), when), 0f, "moose in a wooded national park");
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Moose, new WildSite(61.0, 10.5, 1400f, ReserveKind.NationalPark), when), "none above the tree line");
            Assert.AreEqual(0f, WildlifeRules.Per100Km(ActorKind.Moose, new WildSite(61.0, 10.5, 300f, ReserveKind.Seabird), when), "none on a seabird islet");
            Assert.Greater(WildlifeRules.LightFactor(ActorKind.Moose, DayLight.Twilight), WildlifeRules.LightFactor(ActorKind.Moose, DayLight.Day), "moose at dusk");

            // a 60 km road through a national park meets moose; the same road outside meets none of this stream, and the other kinds stay
            WildSite Inside(float s) => new WildSite(61.0 + s * 1e-6, 10.5, 400f, ReserveKind.NationalPark);
            WildSite Outside(float s) => new WildSite(61.0 + s * 1e-6, 10.5, 400f);
            int moose = 0;
            for (int sector = 0; sector < 20; sector++)
            {
                var a = WildlifeRules.Plan(42, sector, 0f, 60000f, Inside, when, 2f);
                var b = WildlifeRules.Plan(42, sector, 0f, 60000f, Inside, when, 2f);
                Assert.AreEqual(a.Count, b.Count, "deterministic");
                for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].S, b[i].S); Assert.AreEqual(a[i].Kind, b[i].Kind); }
                moose += a.FindAll(p => p.Kind == ActorKind.Moose).Count;
                Assert.IsFalse(WildlifeRules.Plan(42, sector, 0f, 60000f, Outside, when, 2f).Exists(p => p.Kind == ActorKind.Moose), "no reserve moose outside");
            }
            TestContext.WriteLine($"reserve moose in 20 × 60 km of national park at dusk: {moose}");
            Assert.That(moose, Is.InRange(5, 40), "about one per 100 km at dusk");
        }

        /// <summary>Deer groups (and those grazing in view) per 10 km along <paramref name="km"/> of road at one place and time.</summary>
        static (double groups, double grazing) DeerPer10Km(ActorKind kind, WildSite at, WildTime when, int km = 400)
        {
            int groups = 0, grazing = 0;
            for (int sector = 0; sector < km / 10; sector++)
                foreach (var p in WildlifeRules.Plan(7, sector, 0f, 10150f, _ => at, when, WildlifeRules.DefaultDensity))
                    if (p.Kind == kind && p.Member == 0) { groups++; if (p.Move == ActorMove.Graze) grazing++; }
            return (groups * 10.0 / km, grazing * 10.0 / km);
        }

        [Test]
        public void RedDeerCountryShowsSeveralDeerPer10KmAtDusk()
        {
            // owner 2026-12-21: "seeing very few red deer and other mammals" — a 20–30 min drive in red deer country at dusk shows several
            var dusk = new WildTime(new DateTime(2026, 5, 20, 22, 30, 0), 0.0);
            var day = new WildTime(new DateTime(2026, 5, 20, 13, 0, 0), 45.0);
            var sunnfjord = new WildSite(61.45, 5.85, 60f);   // Førde
            var (red, redGrazing) = DeerPer10Km(ActorKind.RedDeer, sunnfjord, dusk);
            var (redDay, _) = DeerPer10Km(ActorKind.RedDeer, sunnfjord, day);
            TestContext.WriteLine($"Sunnfjord at dusk: {red:0.00} red deer groups per 10 km ({redGrazing:0.00} grazing in view), by day {redDay:0.00}");
            Assert.GreaterOrEqual(red, 1.5, "at least 1.5 red deer groups per 10 km at dusk in Sunnfjord");
            Assert.GreaterOrEqual(redGrazing, 1.0, "most of them seen grazing beside the road");
            Assert.Less(redDay, red * 0.6, "fewer by day");
            var vestfold = new WildSite(59.3, 10.2, 50f);
            var (roe, roeGrazing) = DeerPer10Km(ActorKind.RoeDeer, vestfold, dusk);
            TestContext.WriteLine($"Vestfold at dusk: {roe:0.00} roe deer groups per 10 km ({roeGrazing:0.00} grazing)");
            Assert.GreaterOrEqual(roe, 1.0, "roe deer on the farmland of Vestfold at dusk");
            Assert.Less(DeerPer10Km(ActorKind.RedDeer, vestfold, dusk).groups, red * 0.3, "red deer are a western animal");
            Assert.Less(DeerPer10Km(ActorKind.RedDeer, new WildSite(69.9, 23.3, 50f), dusk).groups, 0.1, "hardly any in Finnmark");
            Assert.AreEqual(0.0, DeerPer10Km(ActorKind.RoeDeer, new WildSite(61.0, 9.0, 1200f), dusk).groups, "no roe deer on the high fjell");
            var inPark = new WildSite(61.45, 5.85, 60f, ReserveKind.NationalPark);
            Assert.Greater(DeerPer10Km(ActorKind.RedDeer, inPark, dusk).groups, red * 1.5, "more in a national park");
            // the same plans for everyone; the crossings are a minority
            var a = WildlifeRules.Plan(3, 1, 0f, 10150f, _ => sunnfjord, dusk, 2f); var b = WildlifeRules.Plan(3, 1, 0f, 10150f, _ => sunnfjord, dusk, 2f);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].S, b[i].S); Assert.AreEqual(a[i].Move, b[i].Move); }
        }

        // ---- the baked layer --------------------------------------------------------------------------------------------

        static string BakedFile()
        {
            string f = Environment.GetEnvironmentVariable("RALLY_WILDLIFE");
            return !string.IsNullOrEmpty(f) ? f : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "rally-bake", "data", "wildlife", "areas.gtwa");
        }

        [Test]
        public void TheBakedProtectedAreasKnowTheRealReserves()
        {
            string path = BakedFile();
            if (!File.Exists(path)) Assert.Ignore($"no baked wildlife file at {path}");
            var map = WildlifeMap.Parse(File.ReadAllBytes(path));
            if (!map.Has("protected")) Assert.Ignore($"{path} has no protected layer yet (bake/bake_wildlife.py, 2026-12-21)");
            WildlifeAreas.Data = map;
            Assert.AreEqual(ReserveKind.Wetland, WildlifeAreas.Reserve(62.1419, 9.3096), "Fokstumyra (wetland reserve by the E6 at Dombås)");
            Assert.AreEqual(ReserveKind.Wetland, WildlifeAreas.Reserve(59.2767, 10.3865), "Ilene, Tønsberg");
            Assert.AreEqual(ReserveKind.Wetland, WildlifeAreas.Reserve(60.7881, 11.0983), "Åkersvika, Hamar");
            Assert.AreEqual(ReserveKind.Seabird, WildlifeAreas.Reserve(70.3922, 31.1421), "Hornøya, Vardø");
            Assert.AreEqual(ReserveKind.NationalPark, WildlifeAreas.Reserve(62.29, 9.27), "Dovrefjell-Sunndalsfjella");
            Assert.AreEqual(ReserveKind.NationalPark, WildlifeAreas.Reserve(60.15, 7.5), "Hardangervidda");
            Assert.AreEqual(ReserveKind.None, WildlifeAreas.Reserve(59.913, 10.75), "Oslo centre");
            Assert.AreEqual(ReserveKind.None, WildlifeAreas.Reserve(60.39, 5.32), "Bergen centre");
            // the names for the status line, from the header (as GameController.LoadWildlifeAreasOnce)
            map.SetPieceNames("protected", Rally.Gameplay.GameController.PieceNames(map.Header, "protected"));
            Assert.AreEqual("FOKSTUMYRA NATURRESERVAT", WildlifeAreas.ReserveName(62.1419, 9.3096));
            Assert.AreEqual("ÅKERSVIKA NATURRESERVAT", WildlifeAreas.ReserveName(60.7881, 11.0983));
            Assert.AreEqual("DOVREFJELL-SUNNDALSFJELLA NASJONALPARK", WildlifeAreas.ReserveName(62.29, 9.27));
            Assert.AreEqual("HARDANGERVIDDA NASJONALPARK", WildlifeAreas.ReserveName(60.15, 7.5));
            Assert.IsNull(WildlifeAreas.ReserveName(59.913, 10.75), "Oslo centre");
        }

        [Test]
        public void TheBakedPlacesNameTownsAndCityDistrictsByClassRadius()
        {
            string path = BakedFile();
            if (!File.Exists(path)) Assert.Ignore($"no baked wildlife file at {path}");
            var map = WildlifeMap.Parse(File.ReadAllBytes(path));
            if (!map.Has("places")) Assert.Ignore($"{path} has no places layer yet (bake/bake_wildlife.py, 2026-12-21)");
            foreach (var named in new[] { "places", "districts" }) map.SetPieceNames(named, Rally.Gameplay.GameController.PieceNames(map.Header, named));
            WildlifeAreas.Data = map;
            Assert.AreEqual("GRÜNERLØKKA", WildlifeAreas.DistrictName(59.9233, 10.7590), "an Oslo bydel (admin_level 9 area)");
            Assert.AreEqual("OSLO", WildlifeAreas.PlaceName(59.9233, 10.7590));
            Assert.AreEqual("SANDVIKA", WildlifeAreas.PlaceName(59.8890, 10.5240), "a town node, 2 km");
            Assert.AreEqual("LILLEHAMMER", WildlifeAreas.PlaceName(61.1150, 10.4660));
            Assert.AreEqual("DOMBÅS", WildlifeAreas.PlaceName(62.0740, 9.1260), "a village node, 700 m");
            Assert.IsNull(WildlifeAreas.PlaceName(62.0740 + 0.015, 9.1260), "1.7 km from a village: outside its radius");
            Assert.IsNull(WildlifeAreas.PlaceName(61.0, 8.5), "the open fjell");
            Assert.IsNull(WildlifeAreas.DistrictName(61.0, 8.5));
        }

        [Test]
        public void AnAreaIsNamedOncePerEntryNotOnAShortReEntryAndNotAtEveryBorderWobble()
        {
            // owner 2026-12-21: "FOKSTUMYRA NATURRESERVAT" on the status line for a few seconds, once per entry
            var w = new EntryWatch();
            Assert.IsNull(w.Step(null, 0f), "outside: nothing");
            Assert.AreEqual("FOKSTUMYRA NATURRESERVAT", w.Step("FOKSTUMYRA NATURRESERVAT", 10f), "driving in names it at once");
            for (int i = 0; i < 20; i++) Assert.IsNull(w.Step("FOKSTUMYRA NATURRESERVAT", 10f), "not again while inside");
            // a road along the border: out and in every 30 m does not count as leaving (settles over 100 m)
            for (int i = 0; i < 10; i++) { Assert.IsNull(w.Step(null, 30f)); Assert.IsNull(w.Step("FOKSTUMYRA NATURRESERVAT", 30f)); }
            Assert.IsNull(w.Step(null, 50f));
            Assert.IsNull(w.Step(null, 100f), "left for good after 150 m");
            Assert.IsNull(w.Step(null, 300f));
            Assert.IsNull(w.Step("FOKSTUMYRA NATURRESERVAT", 100f), "back in after 500 m: not a new entry");
            Assert.IsNull(w.Step(null, 10f));
            Assert.IsNull(w.Step(null, 200f));
            Assert.AreEqual("DOVREFJELL-SUNNDALSFJELLA NASJONALPARK", w.Step("DOVREFJELL-SUNNDALSFJELLA NASJONALPARK", 10f), "another area: named at once");
            Assert.IsNull(w.Step(null, 10f));
            Assert.IsNull(w.Step(null, EntryWatch.ReEntryM + 200f));
            Assert.AreEqual("DOVREFJELL-SUNNDALSFJELLA NASJONALPARK", w.Step("DOVREFJELL-SUNNDALSFJELLA NASJONALPARK", 10f), "back after more than 1 km: named again");
            // straight from one district into the next: named once the new one has held 100 m
            var d = new EntryWatch();
            Assert.AreEqual("SAGENE", d.Step("SAGENE", 0f));
            Assert.IsNull(d.Step("GRÜNERLØKKA", 50f));
            Assert.AreEqual("GRÜNERLØKKA", d.Step("GRÜNERLØKKA", 100f), "100 m after the border");
        }

        [Test]
        public void ATownComesBeforeItsDistrictAndADistrictBeforeAReserveEachForItsSeconds()
        {
            // owner 2026-12-21: "place names of major places (suburbs in cities) should also be shown"; place first, reserve after
            var e = new EntryNames(3);
            e.Step(0f, "OSLO", "GRÜNERLØKKA", "AKERSELVA MILJØPARK");
            Assert.AreEqual("OSLO", e.Next(10f));
            Assert.IsNull(e.Next(12f), "the first one still shown");
            Assert.AreEqual("GRÜNERLØKKA", e.Next(10f + EntryNames.ShowSeconds));
            Assert.AreEqual("AKERSELVA MILJØPARK", e.Next(10f + 2 * EntryNames.ShowSeconds));
            Assert.IsNull(e.Next(100f), "nothing waits");
            e.Step(200f, "OSLO", "GRÜNERLØKKA", "AKERSELVA MILJØPARK");
            Assert.IsNull(e.Next(200f), "still inside all three: nothing new");
        }

        [Test]
        public void PieceNamesComeFromTheHeaderAndAnOlderBundleHasNone()
        {
            var names = Rally.Gameplay.GameController.PieceNames(
                "{\"names\":{\"wild\":[\"Rondane\"],\"protected\":[\"A NASJONALPARK\",\"B NATURRESERVAT\"],\"protected_piece\":[1,0,1]}}", "protected");
            CollectionAssert.AreEqual(new[] { "B NATURRESERVAT", "A NASJONALPARK", "B NATURRESERVAT" }, names);
            Assert.IsNull(Rally.Gameplay.GameController.PieceNames("{\"names\":{\"wild\":[\"Rondane\"]}}", "protected"), "older bundle");
            Assert.IsNull(Rally.Gameplay.GameController.PieceNames(null, "protected"));
        }
    }
}
