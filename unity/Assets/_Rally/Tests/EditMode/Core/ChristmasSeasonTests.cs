using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The Christmas season's date edges (Core/ChristmasSeason, plan_20261211_christmas_lights).</summary>
    public class ChristmasSeasonTests
    {
        [Test]
        public void AdventSundayIsTheFourthSundayBeforeChristmas()
        {
            // Den norske kirke's calendar: 1. søndag i advent.
            Assert.AreEqual(new DateTime(2024, 12, 1), ChristmasSeason.AdventSunday(2024));
            Assert.AreEqual(new DateTime(2025, 11, 30), ChristmasSeason.AdventSunday(2025));
            Assert.AreEqual(new DateTime(2026, 11, 29), ChristmasSeason.AdventSunday(2026));
            Assert.AreEqual(new DateTime(2022, 11, 27), ChristmasSeason.AdventSunday(2022));   // Christmas Day on a Sunday
            Assert.AreEqual(new DateTime(2023, 12, 3), ChristmasSeason.AdventSunday(2023));    // Christmas Day on a Monday
            for (int y = 2000; y < 2100; y++)
            {
                var a = ChristmasSeason.AdventSunday(y);
                Assert.AreEqual(DayOfWeek.Sunday, a.DayOfWeek);
                Assert.That(a, Is.InRange(new DateTime(y, 11, 27), new DateTime(y, 12, 3)), $"{y}");
            }
        }

        [Test]
        public void NothingBeforeAdventOrAfterTjugendedagen()
        {
            Assert.AreEqual(0f, ChristmasSeason.AmountOn(new DateTime(2026, 10, 15, 18, 0, 0)));
            Assert.AreEqual(0f, ChristmasSeason.AmountOn(new DateTime(2026, 11, 28, 23, 59, 0)), "the Saturday before Advent");
            Assert.AreEqual(0f, ChristmasSeason.AmountOn(new DateTime(2027, 1, 14, 0, 0, 0)), "the day after tjugendedagen");
            Assert.AreEqual(0f, ChristmasSeason.AmountOn(new DateTime(2026, 7, 1, 22, 0, 0)));
        }

        [Test]
        public void HalfOnAdventSundayAllOfDecemberFromLucia()
        {
            Assert.AreEqual(ChristmasSeason.AdventShare, ChristmasSeason.AmountOn(new DateTime(2026, 11, 29, 0, 0, 0)), 1e-5f);
            float early = ChristmasSeason.AmountOn(new DateTime(2026, 12, 3, 18, 0, 0)), later = ChristmasSeason.AmountOn(new DateTime(2026, 12, 9, 18, 0, 0));
            Assert.That(early, Is.GreaterThan(ChristmasSeason.AdventShare).And.LessThan(later));
            Assert.Less(later, 1f);
            Assert.AreEqual(1f, ChristmasSeason.AmountOn(new DateTime(2026, 12, 13, 0, 0, 0)));
            Assert.AreEqual(1f, ChristmasSeason.AmountOn(new DateTime(2026, 12, 15, 18, 0, 0)));
            Assert.AreEqual(1f, ChristmasSeason.AmountOn(new DateTime(2026, 12, 31, 23, 0, 0)));
        }

        [Test]
        public void FullToEpiphanyThenDownToTjugendedagen()
        {
            Assert.AreEqual(1f, ChristmasSeason.AmountOn(new DateTime(2027, 1, 1, 12, 0, 0)));
            Assert.AreEqual(1f, ChristmasSeason.AmountOn(new DateTime(2027, 1, 6, 23, 0, 0)), "helligtrekongersdag");
            float a = ChristmasSeason.AmountOn(new DateTime(2027, 1, 8, 18, 0, 0)), b = ChristmasSeason.AmountOn(new DateTime(2027, 1, 12, 18, 0, 0));
            Assert.That(a, Is.LessThan(1f).And.GreaterThan(b));
            Assert.Greater(b, 0f);
            Assert.AreEqual(0f, ChristmasSeason.AmountOn(new DateTime(2027, 1, 13, 23, 59, 59)), 1e-3f);
        }

        [Test]
        public void TheLinkSwitchWinsOverTheDate()
        {
            Assert.AreEqual(1f, ChristmasSeason.FromQuery("drive=61.1,10.4&xmas=1"));
            Assert.AreEqual(0f, ChristmasSeason.FromQuery("drive=61.1,10.4&xmas=0&t=2026-12-15T18:00"));
            Assert.IsNull(ChristmasSeason.FromQuery("drive=61.1,10.4"));
            try
            {
                ChristmasSeason.Override = 1f;
                Assert.AreEqual(1f, ChristmasSeason.Amount(new DateTime(2026, 7, 1, 22, 0, 0)));
                ChristmasSeason.Override = 0f;
                Assert.AreEqual(0f, ChristmasSeason.Amount(new DateTime(2026, 12, 15, 18, 0, 0)));
            }
            finally { ChristmasSeason.Override = null; }
            Assert.AreEqual(0f, ChristmasSeason.Amount(new DateTime(2026, 7, 1, 22, 0, 0)));
            Assert.AreEqual(1f, ChristmasSeason.Amount(new DateTime(2026, 12, 15, 18, 0, 0)));
        }

        [Test]
        public void TheLightsOnlyBurnAfterDark()
        {
            Assert.AreEqual(0f, WindowLights.Darkness(13f), "noon");
            Assert.AreEqual(1f, WindowLights.Darkness(5f), "night");
            Assert.AreEqual(0f, WindowLights.Darkness(float.NaN));
            // The window share is still the darkness times the hour's share (behaviour outside the season unchanged).
            var t = new DateTime(2026, 1, 15, 17, 0, 0);
            Assert.AreEqual(WindowLights.Darkness(9f) * WindowLights.ByHour(17f), WindowLights.Share(t, 9f), 1e-6f);
        }
    }
}
