using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The winter road state from date and place (plan_20261209_seasons_daylight_weather §3.1), tyre links and the stud season.</summary>
    public class WinterRoadsTests
    {
        static DateTime D(int y, int m, int d) => new DateTime(y, m, d);

        // (lat, height m, coastal): Lillehammer (OC), Oslo (OC), Bergen (O2: coastal), Tromsø (O1), Finse (1 220 m), Kristiansand (O1).
        const double Lil = 61.115, Osl = 59.91, Ber = 60.39, Tro = 69.65, Fin = 60.60, Krs = 58.15;

        [Test]
        public void MidJanuaryInlandIsPackedSnow()
        {
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2026, 1, 15), Lil, 200f, false));
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2027, 1, 15), Osl, 20f, false));
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2027, 3, 1), Tro, 20f, false));
        }

        [Test]
        public void SummerAndEarlyAutumnRoadsAreBareEverywhereEvenHigh()
        {
            foreach (var date in new[] { D(2026, 6, 20), D(2026, 7, 15), D(2026, 8, 15), D(2026, 9, 15) })
            {
                Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(date, Lil, 200f, false), $"Lillehammer {date:d}");
                Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(date, Tro, 20f, false), $"Tromsø {date:d}");
                Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(date, Fin, 1220f, false), $"Finse {date:d}");
            }
        }

        [Test]
        public void TheOceanicCoastIsIcyOrBareNotPackedSnow()
        {
            Assert.AreEqual(WinterRoad.Ice, WinterRoads.At(D(2027, 2, 15), Ber, 20f, true));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2026, 12, 9), Ber, 20f, true));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2027, 4, 15), Ber, 20f, true));
        }

        [Test]
        public void TheNorthAndTheMountainsWinterLongerThanTheSouthCoast()
        {
            // 9 December: snow in Tromsø and on Finse, the south coast still bare (the early winter is kept short, NVE 2026).
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2026, 12, 9), Tro, 20f, false));
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2026, 12, 9), Fin, 1220f, false));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2026, 12, 9), Krs, 20f, false));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2026, 12, 9), Osl, 20f, false));
            // 1 May: Tromsø still white, Lillehammer's valley road bare (2026-12-12: the southern melt moved earlier), Oslo bare.
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2027, 5, 1), Tro, 20f, false));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2027, 5, 1), Lil, 200f, false));
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2027, 5, 1), Osl, 20f, false));
            // Higher is whiter: the same day and latitude, valley vs mountain.
            Assert.Greater(WinterRoads.SnowCover(D(2026, 11, 20), Lil, 1000f, false), WinterRoads.SnowCover(D(2026, 11, 20), Lil, 200f, false));
        }

        [Test]
        public void TheSeasonEdgesAreIcy()
        {
            // Lillehammer: ice as the winter comes in (early December) and as it goes (before mid-April; was 1 May before 2026-12-12).
            Assert.AreEqual(WinterRoad.Ice, WinterRoads.At(D(2026, 12, 9), Lil, 200f, false));
            Assert.AreEqual(WinterRoad.Ice, WinterRoads.At(D(2027, 4, 12), Lil, 200f, false));
            Assert.AreEqual(-68, WinterRoads.DaysFromCentre(D(2026, 12, 9)));
            Assert.AreEqual(-31, WinterRoads.DaysFromCentre(D(2027, 1, 15)));
            Assert.AreEqual(0, WinterRoads.DaysFromCentre(D(2027, 2, 15)));
        }

        [Test]
        public void TyresLinkRoundTripsAndSummerIsTheDefault()
        {
            Assert.AreEqual(Tyres.Studded, WinterRoads.FromQuery("?drive=61.1,10.4&tyres=studded"));
            Assert.AreEqual(Tyres.Winter, WinterRoads.FromQuery("?tyres=winter&t=2026-01-15T12:00"));
            Assert.AreEqual(Tyres.Studded, WinterRoads.ParseTyres("Piggdekk"));
            Assert.IsNull(WinterRoads.FromQuery("?drive=61.1,10.4"));
            Assert.IsNull(WinterRoads.FromQuery("?tyres=chains"));
            Assert.AreEqual("?drive=1,2&tyres=studded", WinterRoads.ApplyTyres("?drive=1,2&tyres=winter", Tyres.Studded));
            Assert.AreEqual("?drive=1,2", WinterRoads.ApplyTyres("?drive=1,2&tyres=winter", Tyres.Summer));
            Assert.AreEqual("?drive=1,2&t=noon", WinterRoads.ApplyTyres("?drive=1,2&tyres=studded&t=noon", Tyres.Summer));
        }

        [Test]
        public void StudSeasonFollowsTheNorwegianRules()
        {
            Assert.AreEqual(D(2027, 3, 28), WinterRoads.Easter(2027));
            Assert.AreEqual(D(2026, 4, 5), WinterRoads.Easter(2026));
            // South: 1 Nov - the first Sunday after Easter Monday (2027: Easter 28 Mar, Monday 29 Mar, Sunday 4 Apr).
            Assert.IsFalse(WinterRoads.StudSeason(D(2026, 10, 31), Lil));
            Assert.IsTrue(WinterRoads.StudSeason(D(2026, 11, 1), Lil));
            Assert.IsTrue(WinterRoads.StudSeason(D(2027, 4, 4), Lil));
            Assert.IsFalse(WinterRoads.StudSeason(D(2027, 4, 5), Lil));
            // Nordland, Troms and Finnmark: 16 Oct - 30 Apr.
            Assert.IsTrue(WinterRoads.StudSeason(D(2026, 10, 16), Tro));
            Assert.IsFalse(WinterRoads.StudSeason(D(2026, 10, 15), Tro));
            Assert.IsTrue(WinterRoads.StudSeason(D(2027, 4, 30), Tro));
            Assert.IsFalse(WinterRoads.StudSeason(D(2027, 5, 1), Tro));
            // Only a note, and only for studs.
            Assert.AreEqual("", WinterRoads.StudNote(Tyres.Studded, D(2027, 1, 15), Lil));
            Assert.AreEqual("", WinterRoads.StudNote(Tyres.Winter, D(2027, 7, 1), Lil));
            StringAssert.Contains("OUT OF SEASON", WinterRoads.StudNote(Tyres.Studded, D(2027, 7, 1), Lil));
        }
    }
}
