using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The graphical TIME picker's pure logic (Core/TimePicker, plan_20261211_time_picker): seasons, composing the
    /// chosen moment, quick picks on a picked date, the sun's day for the 24-hour strip, the summary line.</summary>
    public class TimePickerTests
    {
        const double Lil = 61.12, LilLon = 10.47, Tro = 69.65, TroLon = 18.96;

        [Test]
        public void MonthsFallIntoTheNorwegianSeasons()
        {
            Season[] want = { Season.Winter, Season.Winter, Season.Spring, Season.Spring, Season.Spring, Season.Summer,
                              Season.Summer, Season.Summer, Season.Autumn, Season.Autumn, Season.Autumn, Season.Winter };
            for (int m = 1; m <= 12; m++) Assert.AreEqual(want[m - 1], TimePicker.SeasonOf(m), $"month {m}");
            // Every month in exactly one season's group, in calendar order through it (winter: DEC JAN FEB).
            var seen = new bool[13];
            foreach (Season s in Enum.GetValues(typeof(Season)))
                foreach (int m in TimePicker.MonthsOf(s)) { Assert.IsFalse(seen[m]); seen[m] = true; Assert.AreEqual(s, TimePicker.SeasonOf(m)); }
            CollectionAssert.AreEqual(new[] { 12, 1, 2 }, TimePicker.MonthsOf(Season.Winter));
            Assert.AreEqual("FEBRUARY", TimePicker.MonthName(2));
            Assert.AreEqual("SEP", TimePicker.MonthShort(9));
        }

        [Test]
        public void ComposeClampsTheDayAndGivesOsloTimeInTheLink()
        {
            Assert.AreEqual(new DateTime(2027, 2, 28, 12, 0, 0), TimePicker.Compose(2027, 2, 31, 12 * 60));
            Assert.AreEqual(new DateTime(2028, 2, 29, 23, 59, 0), TimePicker.Compose(2028, 2, 31, 5000));
            var winter = TimePicker.Choose(TimePicker.Compose(2027, 2, 15, 12 * 60));
            Assert.AreEqual("2027-02-15T12:00", winter.ToQuery());
            Assert.AreEqual(new DateTime(2027, 2, 15, 11, 0, 0), winter.ChosenUtc);   // CET
            var summer = TimePicker.Choose(TimePicker.Compose(2026, 7, 1, 12 * 60));
            Assert.AreEqual(new DateTime(2026, 7, 1, 10, 0, 0), summer.ChosenUtc);    // CEST
            Assert.AreEqual(summer.ChosenUtc, TimeChoice.FromQuery("?t=" + summer.ToQuery()).Value.ChosenUtc);   // the link round-trips
        }

        [Test]
        public void MonthsArePickedInTheSameSeasonAndStepAcrossTheYearsEnd()
        {
            var feb = new DateTime(2027, 2, 15, 12, 0, 0);
            Assert.AreEqual(new DateTime(2026, 12, 15, 12, 0, 0), TimePicker.NearestMonth(feb, 12));   // the same winter
            Assert.AreEqual(new DateTime(2027, 3, 15, 12, 0, 0), TimePicker.NearestMonth(feb, 3));
            Assert.AreEqual(new DateTime(2026, 1, 31, 8, 0, 0), TimePicker.NearestMonth(new DateTime(2026, 7, 31, 8, 0, 0), 1));   // a tie keeps the year
            Assert.AreEqual(new DateTime(2027, 1, 15, 12, 0, 0), TimePicker.StepMonth(new DateTime(2026, 12, 15, 12, 0, 0), 1));
            Assert.AreEqual(new DateTime(2026, 12, 15, 12, 0, 0), TimePicker.StepMonth(new DateTime(2027, 1, 15, 12, 0, 0), -1));
            Assert.AreEqual(new DateTime(2027, 2, 28, 12, 0, 0), TimePicker.StepMonth(new DateTime(2027, 1, 31, 12, 0, 0), 1));   // clamped
        }

        [Test]
        public void QuickPicksAreTodaysPresetsOrTheMomentOnThePickedDate()
        {
            var today = new DateTime(2026, 12, 11);
            Assert.AreEqual(TimeMode.Dusk, TimePicker.Quick(TimeMode.Dusk, today, today, Lil, LilLon).Mode);
            Assert.AreEqual(TimeMode.Now, TimePicker.Quick(TimeMode.Now, new DateTime(2027, 2, 15), today, Lil, LilLon).Mode);
            var dusk = TimePicker.Quick(TimeMode.Dusk, new DateTime(2027, 2, 15), today, Lil, LilLon);
            Assert.AreEqual(TimeMode.Chosen, dusk.Mode);
            Assert.AreEqual(SceneTime.Preset(TimeMode.Dusk, Lil, LilLon, new DateTime(2027, 2, 15)), dusk.ChosenUtc, "the preset's minute on that date");
            Assert.AreEqual(new DateTime(2027, 2, 15), OsloTime.ToLocal(dusk.ChosenUtc).Date);
            Assert.AreEqual(-3, SunPosition.At(Lil, LilLon, dusk.ChosenUtc).Apparent, 0.2);
        }

        [Test]
        public void LillehammerDecemberDayMatchesMetSunrise()
        {
            var d = TimePicker.Day(Lil, LilLon, new DateTime(2026, 12, 9));
            Assert.AreEqual(SunKind.RisesAndSets, d.Kind);
            Assert.AreEqual(9 * 60 + 18, d.SunriseMinute, 2);   // MET Norway sunrise API: 09:18
            Assert.AreEqual(15 * 60 + 3, d.SunsetMinute, 3);
            Assert.AreEqual(6.04, d.Highest, 0.15);
            Assert.AreEqual(1440 / d.StepMinutes + 1, d.Elevation.Length);
            Assert.Less(d.Elevation[0], -40f); Assert.Greater(d.Elevation[12 * 60 / d.StepMinutes], 5f);
            StringAssert.StartsWith("SUNRISE 09:1", TimePicker.SunCaption(d));
        }

        [Test]
        public void TromsoHasTheMidnightSunInJuneAndThePolarNightInDecember()
        {
            var june = TimePicker.Day(Tro, TroLon, new DateTime(2026, 6, 21));
            Assert.AreEqual(SunKind.MidnightSun, june.Kind);
            Assert.AreEqual(-1, june.SunriseMinute); Assert.AreEqual(-1, june.SunsetMinute);
            Assert.AreEqual(3.08, june.Lowest, 0.15);   // MET: 3.08° at 00:45
            StringAssert.StartsWith("MIDNIGHT SUN", TimePicker.SunCaption(june));
            var dec = TimePicker.Day(Tro, TroLon, new DateTime(2026, 12, 21));
            Assert.AreEqual(SunKind.PolarNight, dec.Kind);
            Assert.Less(dec.Highest, TimePicker.HorizonDeg);
            StringAssert.StartsWith("POLAR NIGHT", TimePicker.SunCaption(dec));
        }

        [Test]
        public void ALateJulySunsetInTromsoComesAfterMidnight()
        {
            var d = TimePicker.Day(Tro, TroLon, new DateTime(2026, 7, 26));   // the first night the sun sets after the midnight sun
            Assert.AreEqual(SunKind.RisesAndSets, d.Kind);
            Assert.Greater(d.SunsetMinute, 1440);
            Assert.Less(d.SunriseMinute, 3 * 60);
            StringAssert.Contains("AFTER MIDNIGHT", TimePicker.SunCaption(d));
            var lastUp = TimePicker.Day(Tro, TroLon, new DateTime(2026, 5, 18));   // rises after a short night, then up for weeks
            Assert.Greater(lastUp.SunriseMinute, 0);
            Assert.AreEqual(-1, lastUp.SunsetMinute);
        }

        [Test]
        public void SummaryNamesDateTimeSeasonSunAndSnow()
        {
            Assert.AreEqual("15 FEBRUARY 2027 · 12:00 · WINTER · SUN 14° · SNOW", TimePicker.Summary(new DateTime(2027, 2, 15, 12, 0, 0), 14.2, 0.9f));
            Assert.AreEqual("3 OCTOBER 2026 · 07:05 · AUTUMN · SUN -2° · PATCHY SNOW", TimePicker.Summary(new DateTime(2026, 10, 3, 7, 5, 0), -2.4, 0.3f));
            Assert.AreEqual("NO SNOW", TimePicker.GroundWord(0.05f));
            Assert.AreEqual("00:10", TimePicker.Clock(1450));
            Assert.AreEqual("01:15", TimePicker.Clock(75));
        }

        [Test]
        public void TheQuickTimeKeyStepsThroughThePresetsAndWraps()
        {
            Assert.AreEqual(TimeMode.Dawn, TimePicker.NextQuick(TimeMode.Now));
            Assert.AreEqual(TimeMode.Now, TimePicker.NextQuick(TimeMode.Night), "wraps forward");
            Assert.AreEqual(TimeMode.Night, TimePicker.NextQuick(TimeMode.Now, -1), "wraps back");
            Assert.AreEqual(TimeMode.Noon, TimePicker.NextQuick(TimeMode.Dusk, -1));
            Assert.AreEqual(TimeMode.Now, TimePicker.NextQuick(TimeMode.Chosen), "a chosen time: forward starts at NOW");
            Assert.AreEqual(TimeMode.Night, TimePicker.NextQuick(TimeMode.Midday, -1), "MIDDAY: back starts at NIGHT");
        }
    }
}
