using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Owner 2026-12-26: "Note that in the north the alpine flora goes down to sealevel, not so many flowers and lush grass" (World/HeathLine). The files are read straight from the project, so
    /// the tests run outside the editor too.
    /// </summary>
    public class HeathLineTests
    {
        static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path);
        static byte[] Resource(string name) => File.ReadAllBytes(Path.Combine(Here(), "../../../Runtime/Geo/Resources", name + ".bytes"));
        static readonly byte[] Grid = Resource("heathline"), Climate = Resource("bioclimate");
        static float Share(double lat, double lon) => HeathLine.Share(Grid, Proj.ToUtm(new LatLon(lat, lon)));

        [TestCase(71.169, 25.784, TestName = "Nordkapp")]
        [TestCase(70.982, 25.970, TestName = "Honningsvag")]
        [TestCase(70.541, 30.610, TestName = "Hamningberg")]
        [TestCase(70.371, 31.108, TestName = "Vardo")]
        [TestCase(70.857, 29.090, TestName = "Berlevag")]
        [TestCase(70.946, 27.345, TestName = "Kjollefjord")]
        public void TheOuterCoastOfFinnmarkIsHeathToTheShore(double lat, double lon)
        {
            float share = Share(lat, lon); Assert.Greater(share, 0.85f);
            Assert.Less(HeathLine.Line(LandcoverSplat.TreeLine(lat), share), 0f, "the plants' line is under the sea");
        }

        [TestCase(69.273, 15.962, TestName = "Andoya, Bleik")]
        [TestCase(67.932, 13.089, TestName = "Lofoten, Reine")]
        [TestCase(69.785, 18.050, TestName = "Kvaloya, outer side")]
        public void TheOuterIslandsArePartly(double lat, double lon) => Assert.That(Share(lat, lon), Is.InRange(0.2f, 0.8f));

        [TestCase(70.197, 28.190, TestName = "Tana valley")]
        [TestCase(69.968, 23.271, TestName = "Alta")]
        [TestCase(69.075, 18.540, TestName = "Malselv")]
        [TestCase(68.863, 18.350, TestName = "Bardu")]
        [TestCase(69.650, 18.955, TestName = "Tromso")]
        [TestCase(69.390, 20.270, TestName = "Inner Lyngen")]
        [TestCase(69.518, 17.450, TestName = "Senja, Mefjord (birch woods down to the bays: 23 % of the low ground)")]
        [TestCase(69.450, 29.900, TestName = "Pasvik, by the border")]
        [TestCase(69.472, 25.511, TestName = "Karasjok")]
        public void TheWoodedFjordsAndValleysStayGreen(double lat, double lon) => Assert.Less(Share(lat, lon), 0.25f);

        [TestCase(58.65, 5.64, TestName = "Jaeren")]
        [TestCase(62.22, 9.54, TestName = "Dovre")]
        [TestCase(63.40, 8.00, TestName = "Smola")]
        [TestCase(65.60, 13.00, TestName = "Helgeland")]
        public void TheSouthIsAsItWas(double lat, double lon)
        {
            Assert.AreEqual(0f, Share(lat, lon));
            // … and with a share of 0 nothing goes by the grid: the region, the line and the ground's tone.
            var p = Proj.ToUtm(new LatLon(lat, lon)); float line = LandcoverSplat.TreeLine(lat); Bioclimate.At(Climate, p, out var zone, out var section);
            Assert.AreEqual(line, HeathLine.Line(line, 0f)); Assert.AreEqual(float.PositiveInfinity, HeathLine.Line(float.PositiveInfinity, 0f));
            foreach (float h in new[] { 5f, 300f, line - 50f, line + 50f, line + 400f })
                Assert.AreEqual(VergeRules.RegionFor(zone, section, h, line, p.N), VergeRules.RegionAt(zone, section, h, line, p.N, 0f, LandcoverSplat.Open, 0f, new float2(3f, 7f), 0.5f));
        }

        [Test]
        public void NoStepAnywhere()
        {
            // Along the coast road from Vardo to Tana and across the grid: straight lines between nodes 8 km apart, so at most an eighth a kilometre (the line then moves 60 m, as much as its ragged edge).
            foreach (var (a, b) in new[] { (new LatLon(70.37, 31.10), new LatLon(70.20, 28.19)), (new LatLon(71.17, 25.78), new LatLon(69.97, 23.27)), (new LatLon(69.52, 17.45), new LatLon(69.07, 18.54)), (new LatLon(65.5, 12.5), new LatLon(69.3, 16.1)) })
            {
                Utm33 p = Proj.ToUtm(a), q = Proj.ToUtm(b); int n = (int)(math.distance(new double2(p.E, p.N), new double2(q.E, q.N)) / 1000); float last = HeathLine.Share(Grid, p);
                for (int i = 1; i <= n; i++) { double t = i / (double)n; float s = HeathLine.Share(Grid, new Utm33(p.E + (q.E - p.E) * t, p.N + (q.N - p.N) * t)); Assert.Less(math.abs(s - last), 0.13f, $"{a.Lat} {a.Lon} km {i}"); last = s; }
            }
            // The tone rises evenly with the height at every share, also where the edge is under the sea.
            for (float share = 0; share <= 1f; share += 0.05f) for (float h = 0; h < 600; h += 10) Assert.GreaterOrEqual(HeathLine.Alpine(h + 10, 350, share, 0.5f), HeathLine.Alpine(h, 350, share, 0.5f));
            for (float share = 0; share < 1f; share += 0.05f) Assert.GreaterOrEqual(HeathLine.Alpine(15, 350, share + 0.05f, 0.5f), HeathLine.Alpine(15, 350, share, 0.5f), "more share, more heath");
        }

        [Test]
        public void ThePlantsAndTheColourOfTheGroundAgree()
        {
            // The share of verge points with heath plants against the mean of the ground's heath tone, at every share: the same noise moves both.
            double north = Proj.ToUtm(new LatLon(69.5, 18)).N; float line = LandcoverSplat.TreeLine(69.5), last = -1f;
            for (float share = 0f; share <= 1f; share += 0.1f)
            {
                int plants = 0, n = 0; float tone = 0f;
                for (int i = 0; i < 60; i++) for (int j = 0; j < 60; j++)
                {
                    var q = new float2(i * 23f, j * 23f); float a = HeathLine.Alpine(15f, line, share, VergeRules.VNoise(q + 57.1f, 64f)); tone += a / 0.9f; n++;
                    bool heath = VergeRules.RegionAt(BioZone.NB, BioSection.O1, 15f, line, north, share, LandcoverSplat.Open, 0f, q, VergeRules.Rand(new int2(i, j), 28)) == VergeRegion.ArcticHeath;
                    if (heath) plants++;
                    Assert.IsFalse(heath && a < 0.25f, "heath plants on green ground"); Assert.IsFalse(!heath && a > 0.65f, "a meadow on brown ground");
                }
                Assert.AreEqual(tone / n, plants / (float)n, 0.12f, $"share {share:0.0}");
                Assert.GreaterOrEqual(plants / (float)n, last); last = plants / (float)n;
            }
            Assert.AreEqual(1f, last, 1e-3f);
        }

        [Test]
        public void TheHeathHasLowPlantsAndTheFarmsKeepTheirMeadows()
        {
            var vardo = Proj.ToUtm(new LatLon(70.371, 31.108)); Bioclimate.At(Climate, vardo, out var zone, out var section); float line = LandcoverSplat.TreeLine(70.371), share = HeathLine.Share(Grid, vardo);
            VergeRegion At(int cls, float crown = 0f) => VergeRules.RegionAt(zone, section, 15f, line, vardo.N, share, cls, crown, new float2(100f, 40f), 0.5f);
            Assert.AreEqual(VergeRegion.ArcticHeath, At(LandcoverSplat.Open)); Assert.AreEqual(VergeRegion.ArcticHeath, At(LandcoverSplat.Scrub)); Assert.AreEqual(VergeRegion.ArcticHeath, At(LandcoverSplat.Wetland));
            foreach (int cls in new[] { LandcoverSplat.Field, LandcoverSplat.Pasture, LandcoverSplat.Residential, LandcoverSplat.Built, LandcoverSplat.Forest }) Assert.AreEqual(VergeRegion.North, At(cls), $"class {cls}");
            Assert.AreEqual(VergeRegion.North, At(LandcoverSplat.Open, 0.6f), "a wood stays a wood");
            var pal = VergeRules.Palettes[(int)VergeRegion.ArcticHeath];
            foreach (var (kind, _) in pal.Flowers)
            {
                Assert.LessOrEqual(VergeRules.Kinds[(int)kind].Height, 0.3f, $"{kind} is low");
                CollectionAssert.DoesNotContain(new[] { VergeKind.Lupin, VergeKind.LupinPink, VergeKind.OxeyeDaisy, VergeKind.Buttercup, VergeKind.CowParsley, VergeKind.Fireweed }, kind);
            }
            Assert.Less(VergeRules.Kinds[(int)pal.Tall].Height, 0.2f, "thin low grass");
        }

        /// <summary>The owner's picture of 26 December 2026: 71.07198, 28.24512 by the sea near Gamvik, 15 June: a row of tall spruces, a pine, full-grown trees and knee-high lush grass.</summary>
        [Test]
        public void GamvikHasNoTallTreesByTheSea()
        {
            const double lat = 71.07198; var p = Proj.ToUtm(new LatLon(lat, 28.24512)); float share = HeathLine.Share(Grid, p), latitudeLine = LandcoverSplat.TreeLine(lat), below = HeathLine.Line(latitudeLine, share) - 7.5f;
            Assert.Greater(share, 0.95f);
            int ci = (int)(p.E / 16), cj = (int)(p.N / 16), before = 0, shore = 0, garden = 0;
            for (int i = 0; i < 128; i++) for (int j = 0; j < 128; j++)
            {
                if (LandcoverSplat.OutsideTrees(LandcoverSplat.Open, LandcoverSplat.ByWater, latitudeLine - 7.5f, ci + i, cj + j) > 0f) before++;
                foreach (byte by in new byte[] { 0, LandcoverSplat.ByWater, LandcoverSplat.ByForest }) if (LandcoverSplat.OutsideTrees(LandcoverSplat.Open, by, below, ci + i, cj + j, share) > 0f) shore++;
                if (LandcoverSplat.OutsideTrees(LandcoverSplat.Residential, LandcoverSplat.ByHouse, below, ci + i, cj + j, share) > 0f) garden++;
                Assert.LessOrEqual(LandcoverSplat.OutsideTop(below, ci + i, cj + j), 4.5f, "low trees only");
            }
            Assert.Greater(before, 1500, "as it was"); Assert.AreEqual(0, shore, "none outside the gardens"); Assert.That(garden, Is.InRange(1, 16384 / 20), $"a few in the gardens (of 16384 cells; by water it was {before})");
            for (float g = 0f; g < 1f; g += 0.01f) Assert.AreEqual(LandcoverSplat.SpeciesDeciduous, LandcoverSplat.OutsideSpecies(g, lat, LandcoverSplat.ByHouse), "no spruce, no pine");
            Assert.AreEqual(LandcoverSplat.SpeciesSpruce, LandcoverSplat.OutsideSpecies(0.8f, 61, 0), "the south as it was"); Assert.AreEqual(LandcoverSplat.SpeciesPine, LandcoverSplat.OutsideSpecies(0.95f, 61, 0));
        }

        [Test]
        public void TheCrowberryLeadsTheHeathAndItsFlowersAreShortlyOut()
        {
            var s = new TreeSite { Zone = BioZone.LA, Section = BioSection.O1, Lat = 70, Height = 15, Below = -15, Moist = 0.3f }; var w = GroundHabitat.Shares(s);
            int best = 0; for (int k = 0; k < w.Length; k++) if (w[k] > w[best]) best = k;
            Assert.AreEqual(VergeKind.Crowberry, GroundHabitat.Plants[best]); Assert.Greater(w[best], 0.3f);
            double north = Proj.ToUtm(new LatLon(70.4, 31.1)).N;
            foreach (var k in new[] { VergeKind.MossCampion, VergeKind.MountainAvens }) { Assert.IsFalse(VergeRules.Flowering(k, 160, north, 15f), "9 June"); Assert.IsTrue(VergeRules.Flowering(k, 190, north, 15f), "9 July"); Assert.IsFalse(VergeRules.Flowering(k, 225, north, 15f), "13 August"); }
        }

        [Test]
        public void BushesCreepOnTheHeathByTheSeaAndNowhereElse()
        {
            foreach (var k in new[] { VergeKind.Willow, VergeKind.Juniper, VergeKind.BirchSapling, VergeKind.DwarfBirch }) Assert.AreEqual(1f, VergeRules.Creep(k, 0f), $"{k} in the south");
            Assert.Less(VergeRules.Kinds[(int)VergeKind.Willow].Height * VergeRules.Creep(VergeKind.Willow, 1f), 0.7f); Assert.Less(VergeRules.Kinds[(int)VergeKind.Juniper].Height * VergeRules.Creep(VergeKind.Juniper, 1f), 0.7f);
        }

        /// <summary>Pale lichen read as paper scraps on the shore, junipers squeezed low as small spruces by the houses (Gamvik and Vardø pictures, 2026-12-27).</summary>
        [Test]
        public void NoPaleLichenAndNoColumnsOnTheHeathByTheSea()
        {
            var pal = VergeRules.Palettes[(int)VergeRegion.ArcticHeath]; int found = 0;
            foreach (var (k, _) in pal.Flowers) Assert.AreNotEqual(VergeKind.Lichen, k);
            foreach (var (k, _) in pal.Shrubs) Assert.AreNotEqual(VergeKind.Juniper, k);
            var s = new VergeSite { Edge = 14, Region = VergeRegion.ArcticHeath, Height = 10, Day = 200, Northing = 7900000 };
            for (int i = 0; i < 20000; i++)
            {
                var g = new int2(i % 200, i / 200);
                if (!VergeRules.Floor(s, g, (float2)g, 60, out var kind, out _, out _)) continue;
                found++; Assert.AreNotEqual(VergeKind.Lichen, kind); Assert.AreNotEqual(VergeKind.Juniper, kind);
            }
            Assert.Greater(found, 500);
        }

        [Test]
        public void ThePlantsOfTheAtlasHaveTheCellsTheShaderNames()
        {
            // Verge.shader turns two cells red in autumn: column 6, row 4 from the top and column 5, row 3.
            Assert.AreEqual(38, (int)VergeKind.DwarfBirch); Assert.AreEqual(29, (int)VergeKind.Bearberry); Assert.Less((int)VergeKind.MountainAvens, VergeRules.FirstShrub);
        }
    }
}
