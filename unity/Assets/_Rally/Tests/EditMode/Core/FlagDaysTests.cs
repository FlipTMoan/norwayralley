using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Norway's official flag days and flag hours (Core/FlagDays, plan_20261212_flagpoles; regjeringen.no "Norges flagg").</summary>
    public class FlagDaysTests
    {
        [TearDown] public void Clear() => FlagDays.Override = null;

        [Test]
        public void EasterSundayByTheGregorianComputus()
        {
            string[] known = { "2008-03-23", "2019-04-21", "2020-04-12", "2021-04-04", "2022-04-17", "2023-04-09", "2024-03-31", "2025-04-20",
                               "2026-04-05", "2027-03-28", "2028-04-16", "2029-04-01", "2030-04-21", "2038-04-25" };
            foreach (var s in known)
            {
                var d = DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
                Assert.AreEqual(d, FlagDays.EasterSunday(d.Year), s);
            }
            for (int y = 1900; y < 2200; y++)
            {
                var e = FlagDays.EasterSunday(y);
                Assert.AreEqual(DayOfWeek.Sunday, e.DayOfWeek, $"{y}");
                Assert.That(e, Is.InRange(new DateTime(y, 3, 22), new DateTime(y, 4, 25)), $"{y}");
            }
        }

        [Test]
        public void TheOfficialFlagDays()
        {
            // 13 fixed days + 1. påskedag + 1. pinsedag; 2025 also the Storting election (8 Sep).
            Assert.AreEqual(15, Count(2027));
            Assert.AreEqual(16, Count(2025));
            foreach (var d in new[] { "2027-01-01", "2027-01-21", "2027-02-06", "2027-02-21", "2027-05-01", "2027-05-08", "2027-05-17", "2027-06-07",
                                      "2027-07-04", "2027-07-20", "2027-07-29", "2027-08-19", "2027-12-25", "2027-03-28", "2027-05-16",
                                      "2026-04-05", "2026-05-24", "2025-09-08", "2021-09-13" })
                Assert.IsTrue(FlagDays.IsFlagDay(Parse(d)), d);
            // 21 Aug is not one (Crown Princess Mette-Marit's birthday is 19 Aug); neither are 2. påskedag, Christmas Eve, 26 Dec,
            // and a Monday in September of a year without a Storting election.
            foreach (var d in new[] { "2027-08-21", "2027-03-29", "2027-12-24", "2027-12-26", "2027-05-18", "2027-09-13", "2026-09-14" })
                Assert.IsFalse(FlagDays.IsFlagDay(Parse(d)), d);
            Assert.IsTrue(FlagDays.IsFlagDay(new DateTime(2027, 5, 17, 13, 45, 0)), "the time of day does not matter");
        }

        [Test]
        public void FlagHoursFromEightOrNineToSunsetAtTheLatestNine()
        {
            Hours(61.115, 10.466, "2027-05-17", "08:00", 21 * 60, 0);          // Lillehammer: the sun sets after 22, down at 21:00
            Hours(59.91, 10.75, "2026-12-25", "09:00", 15 * 60 + 14, 3);        // Oslo: down at sunset (15:14)
            Hours(59.91, 10.75, "2027-01-01", "09:00", 15 * 60 + 22, 3);
            Hours(60.39, 5.32, "2027-02-06", "09:00", 17 * 60 + 3, 4);          // Bergen, Samefolkets dag
            Hours(63.43, 10.39, "2026-12-25", "09:00", 14 * 60 + 34, 4);        // Trondheim: up before sunrise, as the rule says
            Hours(61.115, 10.466, "2027-03-01", "", 0, 0);                       // not a flag day
        }

        [Test]
        public void NordlandTromsAndFinnmarkFlyTenToThreeInTheDarkMonths()
        {
            Hours(69.65, 18.96, "2026-12-25", "10:00", 15 * 60, 0);             // Tromsø, polar night
            Hours(67.28, 14.40, "2027-01-21", "10:00", 15 * 60, 0);             // Bodø
            Hours(69.65, 18.96, "2027-05-17", "08:00", 21 * 60, 0);             // Tromsø in May: midnight sun soon, 21:00
            Hours(70.66, 23.68, "2027-07-29", "08:00", 21 * 60, 0);             // Hammerfest, midnight sun
        }

        [Test]
        public void FlagUpByTheClock()
        {
            double lat = 61.115, lon = 10.466;
            Assert.IsTrue(FlagDays.FlagUp(new DateTime(2027, 5, 17, 12, 0, 0), lat, lon));
            Assert.IsTrue(FlagDays.FlagUp(new DateTime(2027, 5, 17, 8, 0, 0), lat, lon));
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2027, 5, 17, 7, 59, 0), lat, lon));
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2027, 5, 17, 21, 0, 0), lat, lon));
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2027, 5, 17, 22, 45, 0), lat, lon), "after sunset");
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2027, 5, 18, 12, 0, 0), lat, lon), "an ordinary day");
            Assert.IsTrue(FlagDays.FlagUp(new DateTime(2026, 12, 25, 15, 0, 0), 59.91, 10.75));
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2026, 12, 25, 15, 30, 0), 59.91, 10.75), "Oslo after the 15:14 sunset");
            FlagDays.Override = FlagDays.FromQuery("?drive=61.1,10.4&flag=1");
            Assert.IsTrue(FlagDays.FlagUp(new DateTime(2027, 5, 18, 3, 0, 0), lat, lon));
            FlagDays.Override = FlagDays.FromQuery("&flag=0&t=2027-05-17T12:00");
            Assert.IsFalse(FlagDays.FlagUp(new DateTime(2027, 5, 17, 12, 0, 0), lat, lon));
            Assert.IsNull(FlagDays.FromQuery("?drive=61.1,10.4"));
        }

        static DateTime Parse(string s) => DateTime.Parse(s, System.Globalization.CultureInfo.InvariantCulture);

        static int Count(int year)
        {
            int n = 0;
            for (var d = new DateTime(year, 1, 1); d.Year == year; d = d.AddDays(1)) if (FlagDays.IsFlagDay(d)) n++;
            return n;
        }

        static void Hours(double lat, double lon, string date, string up, int downMinutes, int tolerance)
        {
            bool ok = FlagDays.FlagHours(Parse(date), lat, lon, out var u, out var d);
            if (up.Length == 0) { Assert.IsFalse(ok, date); return; }
            Assert.IsTrue(ok, date);
            Assert.AreEqual(up, u.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), $"{date} up");
            Assert.That(d.TimeOfDay.TotalMinutes, Is.InRange(downMinutes - tolerance - 1, downMinutes + tolerance + 1), $"{date} down {d:HH:mm}");
        }
    }
}
