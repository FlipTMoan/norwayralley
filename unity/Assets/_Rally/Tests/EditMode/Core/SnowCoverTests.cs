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

        [Test]
        public void UnsetParamsMeanNoSnowAndLeaves()
        {
            Assert.AreEqual(0f, SnowCover.CoverFromParams(float4.zero, 800f));
            Assert.AreEqual(0f, SnowCover.LeaflessFromParams(float4.zero, 800f));
        }
    }
}
