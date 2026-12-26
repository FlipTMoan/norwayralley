using System;
using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Snow on the ground and bare deciduous trees by date and place (tasks/winter_look_20261210.md).</summary>
    public class SnowCoverTests
    {
        static DateTime D(int y, int m, int d) => new DateTime(y, m, d);
        const double Lil = 61.115, Ber = 60.39, Sogn = 61.56, Tro = 69.65;

        [Test]
        public void LillehammerIsWhiteInJanuaryAndGreenAtMidsummer()
        {
            Assert.AreEqual(1f, SnowCover.Ground(D(2026, 1, 15), Lil, 200f, false), 1e-4f);
            Assert.AreEqual(1f, SnowCover.Leafless(D(2026, 1, 15), Lil, 200f, false), 1e-4f);
            Assert.AreEqual(0f, SnowCover.Ground(D(2026, 6, 21), Lil, 200f, false), 1e-4f);
            Assert.AreEqual(0f, SnowCover.Leafless(D(2026, 6, 21), Lil, 200f, false), 1e-4f);
        }

        [Test]
        public void SummerGroundIsBareEvenOnTheMountainsUnderTheSnowLine()
        {
            foreach (var date in new[] { D(2026, 7, 15), D(2026, 8, 15), D(2026, 9, 15) })
            {
                Assert.AreEqual(0f, SnowCover.Ground(date, Sogn, 1400f, false), 1e-4f, $"Sognefjellet {date:d}");
                Assert.AreEqual(0f, SnowCover.Ground(date, Tro, 20f, false), 1e-4f, $"Tromsø {date:d}");
            }
        }

        [Test]
        public void MountainsStayWhiteLongerThanTheirRoadAndTheValley()
        {
            var may = D(2026, 5, 15);
            Assert.AreEqual(1f, SnowCover.Ground(may, Sogn, 1400f, false), 1e-3f, "Sognefjellet in mid-May");
            Assert.Less(WinterRoads.SnowCover(may, Sogn, 1400f, false), 1f, "its road is melting");
            Assert.AreEqual(0f, SnowCover.Ground(may, Lil, 200f, false), 0.05f, "Lillehammer valley in mid-May");
            var june = D(2026, 6, 15);
            float c = SnowCover.Ground(june, Sogn, 1400f, false);
            Assert.That(c, Is.InRange(0.05f, 0.95f), "patchy in mid-June");
        }

        [Test]
        public void TheGroundIsNeverLessWhiteThanTheRoad()
        {
            for (int day = 0; day < 365; day += 3)
                foreach (var (lat, h, coast) in new[] { (Lil, 200f, false), (Ber, 20f, true), (Sogn, 1400f, false), (Tro, 20f, false), (59.0, 0f, true) })
                {
                    var date = new DateTime(2026, 1, 1).AddDays(day);
                    Assert.GreaterOrEqual(SnowCover.Ground(date, lat, h, coast) + 1e-5f, WinterRoads.SnowCover(date, lat, h, coast), $"{date:d} {lat}");
                    Assert.GreaterOrEqual(SnowCover.Leafless(date, lat, h, coast) + 1e-5f, SnowCover.Ground(date, lat, h, coast), $"{date:d} {lat}");
                }
        }

        [Test]
        public void TheCoastIsPatchyWhenTheInlandIsWhite()
        {
            float bergen = SnowCover.Ground(D(2026, 1, 15), Ber, 20f, true);
            Assert.That(bergen, Is.InRange(0.2f, 0.8f));
            Assert.AreEqual(1f, SnowCover.Ground(D(2026, 1, 15), Ber, 20f, false), 1e-4f, "the same place inland");
        }

        [Test]
        public void BirchesLoseTheirLeavesBeforeTheSnowAndLeafOutAfterIt()
        {
            var oct = D(2026, 11, 5);
            Assert.Less(SnowCover.Ground(oct, Lil, 200f, false), 0.1f, "no snow in early November");
            Assert.Greater(SnowCover.Leafless(oct, Lil, 200f, false), 0.9f, "leaves already down");
            var may = D(2026, 5, 10);
            Assert.Less(SnowCover.Ground(may, Lil, 200f, false), 0.2f, "snow gone");
            Assert.Greater(SnowCover.Leafless(may, Lil, 200f, false), 0.5f, "birches not out yet");
            Assert.AreEqual(0f, SnowCover.Leafless(D(2026, 9, 1), Lil, 200f, false), 1e-4f, "green in September");
        }

        [Test]
        public void ShaderParamsGiveTheSameCoverAndLeaflessAtEveryHeight()
        {
            for (int day = 0; day < 365; day += 5)
                foreach (var (lat, coast) in new[] { (Lil, false), (Ber, true), (Sogn, false), (Tro, false) })
                {
                    var date = new DateTime(2026, 1, 1).AddDays(day);
                    float4 p = SnowCover.ShaderParams(date, lat, coast);
                    foreach (float h in new[] { -5f, 0f, 150f, 600f, 1200f, 1800f, 2400f })
                    {
                        Assert.AreEqual(SnowCover.Ground(date, lat, h, coast), SnowCover.CoverFromParams(p, h), 1e-4f, $"{date:d} {lat} {h}");
                        Assert.AreEqual(SnowCover.Leafless(date, lat, h, coast), SnowCover.LeaflessFromParams(p, h), 1e-4f, $"leafless {date:d} {lat} {h}");
                    }
                }
        }

        // 2026-12-12 (owner): lowland snow in southern Norway gone by early-mid May, later with height and latitude; mountains keep it.
        [Test]
        public void TheSouthernLowlandMeltsByEarlyMayAndTheHeightsLater()
        {
            Assert.AreEqual(0f, SnowCover.Ground(D(2027, 5, 5), Lil, 200f, false), 0.01f, "Lillehammer valley, 5 May");
            Assert.AreEqual(0f, SnowCover.Ground(D(2027, 4, 25), 59.91, 30f, false), 1e-3f, "Oslo, 25 April");
            Assert.That(SnowCover.Ground(D(2027, 4, 18), 61.012, 250f, false), Is.InRange(0.2f, 0.8f), "the level crossing, mid April: patchy thaw");
            Assert.That(SnowCover.Ground(D(2027, 4, 26), Lil, 450f, false), Is.InRange(0.2f, 0.8f), "Lillehammer's upper slopes, late April: patchy");
            // 26 Dec 2026: the melt came 7 days later every 100 m up, snow on Toten on 6 May and at Fokstumyra on 10 June.
            Assert.Less(SnowCover.Ground(D(2027, 5, 6), 60.647, 450f, false), 0.1f, "Toten, 450 m, 6 May: the ploughing goes on");
            Assert.That(SnowCover.Ground(D(2027, 5, 20), 62.12, 950f, false), Is.InRange(0.2f, 0.8f), "Fokstumyra, 20 May: patchy");
            Assert.Less(SnowCover.Ground(D(2027, 6, 10), 62.12, 950f, false), 0.01f, "Fokstumyra, 10 June: bare");
            Assert.Greater(SnowCover.Ground(D(2027, 5, 15), 61.9, 1000f, false), 0.8f, "Rondane, mid-May: white (all white from 0.8)");
            Assert.Greater(SnowCover.Ground(D(2027, 5, 5), Tro, 20f, false), 0.5f, "Tromsø still white in early May");
            Assert.AreEqual(1f, SnowCover.Ground(D(2027, 2, 10), 60.88, 125f, false), 1e-4f, "Mjøsa in February");
            Assert.AreEqual(1f, SnowCover.Ground(D(2027, 1, 15), 61.012, 250f, false), 1e-4f, "the level crossing in January");
        }

        [Test]
        public void TheMeltDoesNotMoveTheAutumnOrTheBirchesLeafOut()
        {
            // The first snow (autumn) is as before; leafless (leaf-out) in spring in the lowland is where it was.
            Assert.AreEqual(0.208f, SnowCover.Ground(D(2026, 11, 25), Lil, 200f, false), 2e-3f, "Lillehammer, 25 November: the first snow as before");
            float leaf = SnowCover.Leafless(D(2027, 5, 15), Lil, 200f, false);
            Assert.That(leaf, Is.InRange(0.2f, 0.8f), "birches leafing out in mid-May in Lillehammer");
        }

        [Test]
        public void FullWinterIsAnEvenCoverAndThePatchesFollowTheGround()
        {
            // Every point white from cover 0.8, whatever its noise and slope; at the edge's widest too (far away).
            for (float noise = 0f; noise <= 1f; noise += 0.05f)
                for (float fav = -0.5f; fav <= 0.5f; fav += 0.1f)
                {
                    float t = SnowCover.PatchThreshold(noise, fav);
                    Assert.AreEqual(1f, SnowCover.Patch(0.8f, t), 1e-4f, $"near {noise} {fav}");
                    Assert.AreEqual(1f, SnowCover.Patch(0.8f, SnowCover.PatchThreshold(0.5f, fav), 0.65f), 1e-4f, $"far {fav}");
                    Assert.AreEqual(0f, SnowCover.Patch(0f, t), 1e-6f, "summer: none");
                    Assert.AreEqual(0f, SnowCover.Patch(0f, t, 0.65f), 1e-6f, "summer far: none");
                }
            // In the thaw: a north face and a hollow keep more than a south face and an open ridge; more cover, more white.
            var flat = new float3(0, 1, 0);
            float north = SnowCover.PatchFavour(math.normalize(new float3(0, 1, 0.3f)), 0.9f), south = SnowCover.PatchFavour(math.normalize(new float3(0, 1, -0.3f)), 0.9f);
            float hollow = SnowCover.PatchFavour(flat, 0.65f), ridge = SnowCover.PatchFavour(flat, 1f);
            Assert.Greater(SnowCover.Patch(0.45f, SnowCover.PatchThreshold(0.5f, north)), SnowCover.Patch(0.45f, SnowCover.PatchThreshold(0.5f, south)) + 0.5f);
            Assert.Greater(SnowCover.Patch(0.3f, SnowCover.PatchThreshold(0.5f, hollow)), SnowCover.Patch(0.3f, SnowCover.PatchThreshold(0.5f, ridge)) + 0.5f);
            float prev = 0f;
            for (float c = 0f; c <= 1f; c += 0.05f)
            {
                float p = SnowCover.Patch(c, SnowCover.PatchThreshold(0.6f, 0f));
                Assert.GreaterOrEqual(p + 1e-6f, prev, $"monotone at {c}"); prev = p;
            }
            // Patchy, not on/off: at half cover about half of the noise range is white and the edge is soft (some partial points).
            int white = 0, part = 0;
            for (float noise = 0.1f; noise < 0.9f; noise += 0.01f)
            {
                float p = SnowCover.Patch(0.45f, SnowCover.PatchThreshold(noise, 0f));
                if (p > 0.99f) white++; else if (p > 0.01f) part++;
            }
            Assert.That(white, Is.InRange(20, 60)); Assert.Greater(part, 4);
        }

        [Test]
        public void UnsetParamsMeanNoSnowAndLeaves()
        {
            Assert.AreEqual(0f, SnowCover.CoverFromParams(float4.zero, 800f));
            Assert.AreEqual(0f, SnowCover.LeaflessFromParams(float4.zero, 800f));
        }
    }
}
