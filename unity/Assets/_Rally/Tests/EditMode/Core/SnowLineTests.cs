using System;
using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The seasonal snow line (tasks/plan_20261211_snow_line_glaciers.md).</summary>
    public class SnowLineTests
    {
        static DateTime D(int m, int d) => new DateTime(2026, m, d);
        const double Rondane = 61.9, Venabu = 61.637, Troms = 69.5, Finnmark = 70.5;

        [Test]
        public void RondaneIsBareInJulyAndAugust()
        {
            // Rondeslottet 2178 m: above it the edge noise (±80 m in the shaders) leaves at most a patch.
            foreach (var date in new[] { D(7, 15), D(8, 1), D(8, 20) })
                Assert.GreaterOrEqual(SnowLine.Height(date, Rondane), 2190f, $"{date:d}");
        }

        [Test]
        public void SummerLineFallsNorthward()
        {
            Assert.AreEqual(2200f, SnowLine.Summer(59.0), 1e-3f);
            Assert.AreEqual(2200f, SnowLine.Summer(62.0), 1e-3f);
            Assert.That(SnowLine.Summer(Troms), Is.InRange(1150f, 1400f), "Troms");
            Assert.That(SnowLine.Summer(Finnmark), Is.InRange(1000f, 1150f), "Finnmark");
            Assert.AreEqual(1000f, SnowLine.Summer(75.0), 1e-3f, "never under 1000 m");
        }

        [Test]
        public void SpringMeltAndAutumnSnowInTheSouth()
        {
            Assert.AreEqual(600f, SnowLine.Height(D(1, 15), Venabu), 1f, "winter");
            Assert.That(SnowLine.Height(D(5, 15), Venabu), Is.InRange(850f, 1000f), "mid-May");
            Assert.That(SnowLine.Height(D(6, 25), Venabu), Is.InRange(1550f, 1900f), "late June");
            Assert.That(SnowLine.Height(D(9, 20), Venabu), Is.InRange(1400f, 1700f), "September");
            Assert.That(SnowLine.Height(D(10, 15), Venabu), Is.InRange(850f, 1050f), "mid-October");
            Assert.AreEqual(600f, SnowLine.Height(D(12, 15), Venabu), 1f, "December");
        }

        [Test]
        public void TheNorthMeltsLaterAndWhitensEarlier()
        {
            float South(DateTime d) => SnowLine.Height(d, 61.0) / SnowLine.Summer(61.0);
            float North(DateTime d) => SnowLine.Height(d, Troms) / SnowLine.Summer(Troms);
            Assert.Less(North(D(6, 10)), South(D(6, 10)) - 0.05f, "June: still lower in Troms");
            Assert.Less(North(D(9, 15)), South(D(9, 15)) - 0.02f, "September: already lower in Troms");
            Assert.AreEqual(1f, North(D(8, 5)), 0.01f, "but Troms reaches its summer line in August");
        }

        [Test]
        public void ChangesSmoothlyThroughTheYear()
        {
            foreach (double lat in new[] { 58.0, 61.0, 65.0, Troms, 71.0 })
            {
                float prev = SnowLine.Height(new DateTime(2026, 12, 31), lat);
                for (var d = new DateTime(2026, 1, 1); d.Year == 2026; d = d.AddDays(1))
                {
                    float h = SnowLine.Height(d, lat);
                    Assert.Less(math.abs(h - prev), 60f, $"{lat} {d:d}");
                    Assert.That(h, Is.InRange(250f, SnowLine.Summer(lat) + 1e-3f));
                    prev = h;
                }
            }
        }
    }
}
