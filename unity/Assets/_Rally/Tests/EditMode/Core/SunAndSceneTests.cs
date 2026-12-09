using System;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Phase 1 of plan_20261209_seasons_daylight_weather: the real sun, Oslo time, the TIME choices and the look.</summary>
    public class SunAndSceneTests
    {
        const double Lil = 61.12, LilLon = 10.47, Tro = 69.65, TroLon = 18.96;

        static DateTime Oslo(int y, int mo, int d, int h, int mi) => OsloTime.ToUtc(new DateTime(y, mo, d, h, mi, 0));

        // ---- sun position against MET Norway's sunrise API 3.0 (geometric centre), fetched 2026-12-09 ----

        [Test]
        public void LillehammerDecemberNoonMatchesMet()
        {
            var s = SunPosition.At(Lil, LilLon, Oslo(2026, 12, 9, 12, 10));
            Assert.AreEqual(6.04, s.Elevation, 0.15);
            Assert.AreEqual(180, s.Azimuth, 1.0);
        }

        [Test]
        public void LillehammerSunriseAzimuthMatchesMet()
        {
            var s = SunPosition.At(Lil, LilLon, Oslo(2026, 12, 9, 9, 18));
            Assert.AreEqual(-0.833, s.Elevation, 0.15);   // MET's sunrise: the centre at −0.833° (refraction + half disc)
            Assert.AreEqual(140.99, s.Azimuth, 0.15);
        }

        [Test]
        public void TromsoMidnightSunMatchesMetAndNeverSets()
        {
            var s = SunPosition.At(Tro, TroLon, Oslo(2026, 6, 21, 0, 45));
            Assert.AreEqual(3.08, s.Elevation, 0.15);
            Assert.AreEqual(0, Math.Abs(s.Azimuth - 180) - 180, 1.0);   // due north
            var start = Oslo(2026, 6, 21, 0, 0);
            for (int m = 0; m < 1440; m += 5) Assert.Greater(SunPosition.At(Tro, TroLon, start.AddMinutes(m)).Elevation, 0, $"minute {m}");
        }

        [Test]
        public void TromsoPolarNightStaysUnderTheHorizon()
        {
            var noon = SunPosition.At(Tro, TroLon, Oslo(2026, 12, 9, 11, 36));
            Assert.AreEqual(-2.49, noon.Elevation, 0.15);
            var start = Oslo(2026, 12, 9, 0, 0);
            double max = -90;
            for (int m = 0; m < 1440; m += 2) max = Math.Max(max, SunPosition.At(Tro, TroLon, start.AddMinutes(m)).Elevation);
            Assert.Less(max, 0);
            Assert.AreEqual(DayPhase.Civil, SunPosition.PhaseOf(SunPosition.At(Tro, TroLon, Oslo(2026, 12, 9, 11, 36)).Apparent));
        }

        [Test]
        public void OsloSolsticeNoonHeights()
        {
            // 90° − latitude ± 23.44°: 53.5° in June, 6.6° in December (solar noon ~13:17 CEST / ~12:17 CET).
            Assert.AreEqual(53.53, Max(59.91, 10.75, new DateTime(2026, 6, 21)), 0.1);
            Assert.AreEqual(6.65, Max(59.91, 10.75, new DateTime(2026, 12, 21)), 0.1);
        }

        static double Max(double lat, double lon, DateTime date)
        {
            var start = OsloTime.ToUtc(date);
            double max = -90;
            for (int m = 0; m < 1440; m++) max = Math.Max(max, SunPosition.At(lat, lon, start.AddMinutes(m)).Elevation);
            return max;
        }

        [Test]
        public void RefractionLiftsTheHorizonSun()
        {
            Assert.AreEqual(0.48, SunPosition.Refraction(0), 0.03);
            Assert.AreEqual(0, SunPosition.Refraction(89), 1e-9);
        }

        // ---- phases ----

        [TestCase(30, DayPhase.Day)]
        [TestCase(6, DayPhase.Day)]
        [TestCase(5.99, DayPhase.Golden)]
        [TestCase(-0.833, DayPhase.Golden)]
        [TestCase(-0.84, DayPhase.Civil)]
        [TestCase(-6, DayPhase.Civil)]
        [TestCase(-6.01, DayPhase.Nautical)]
        [TestCase(-12.01, DayPhase.Astronomical)]
        [TestCase(-18.01, DayPhase.Night)]
        public void PhaseBoundaries(double el, DayPhase phase) => Assert.AreEqual(phase, SunPosition.PhaseOf(el));

        // ---- Oslo time (EU rule) ----

        [Test]
        public void SummerTimeSwitchDates()
        {
            // 2026: 29 March and 25 October; 2027: 28 March and 31 October; both at 01:00 UTC.
            Assert.IsFalse(OsloTime.IsSummer(new DateTime(2026, 3, 29, 0, 59, 0, DateTimeKind.Utc)));
            Assert.IsTrue(OsloTime.IsSummer(new DateTime(2026, 3, 29, 1, 0, 0, DateTimeKind.Utc)));
            Assert.IsTrue(OsloTime.IsSummer(new DateTime(2026, 10, 25, 0, 59, 0, DateTimeKind.Utc)));
            Assert.IsFalse(OsloTime.IsSummer(new DateTime(2026, 10, 25, 1, 0, 0, DateTimeKind.Utc)));
            Assert.IsFalse(OsloTime.IsSummer(new DateTime(2027, 3, 28, 0, 59, 0, DateTimeKind.Utc)));
            Assert.IsTrue(OsloTime.IsSummer(new DateTime(2027, 3, 28, 1, 0, 0, DateTimeKind.Utc)));
            Assert.IsTrue(OsloTime.IsSummer(new DateTime(2027, 10, 31, 0, 59, 0, DateTimeKind.Utc)));
            Assert.IsFalse(OsloTime.IsSummer(new DateTime(2027, 10, 31, 1, 0, 0, DateTimeKind.Utc)));
        }

        [Test]
        public void LocalAndUtcRoundTrip()
        {
            Assert.AreEqual(new DateTime(2026, 12, 9, 11, 0, 0), Oslo(2026, 12, 9, 12, 0));
            Assert.AreEqual(new DateTime(2026, 7, 1, 10, 0, 0), Oslo(2026, 7, 1, 12, 0));
            Assert.AreEqual(new DateTime(2026, 7, 1, 12, 0, 0), OsloTime.ToLocal(new DateTime(2026, 7, 1, 10, 0, 0, DateTimeKind.Utc)));
        }

        // ---- TIME choices ----

        [Test]
        public void ChoiceOverridesNow()
        {
            var now = new DateTime(2026, 12, 9, 13, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(now, TimeChoice.Now.Resolve(Lil, LilLon, now));
            var chosen = TimeChoice.Parse("2026-06-21 23:30").Value;
            Assert.AreEqual(TimeMode.Chosen, chosen.Mode);
            Assert.AreEqual(new DateTime(2026, 6, 21, 21, 30, 0), chosen.Resolve(Lil, LilLon, now));
            var night = new TimeChoice(TimeMode.Night).Resolve(Lil, LilLon, now);
            Assert.AreNotEqual(now, night);
            Assert.Less(SunPosition.At(Lil, LilLon, night).Elevation, -45);   // Lillehammer in December: deep night at solar midnight
        }

        [Test]
        public void PresetsFollowTheSun()
        {
            var now = new DateTime(2026, 12, 9, 13, 0, 0, DateTimeKind.Utc);
            DateTime At(TimeMode m) => new TimeChoice(m).Resolve(Lil, LilLon, now);
            var noon = At(TimeMode.Noon);
            Assert.AreEqual(0, (noon - new DateTime(2026, 12, 9, 11, 10, 0)).TotalMinutes, 2, "solar noon 12:10 Oslo time (MET)");
            var dawn = SunPosition.At(Lil, LilLon, At(TimeMode.Dawn));
            var dusk = SunPosition.At(Lil, LilLon, At(TimeMode.Dusk));
            Assert.AreEqual(SceneTime.TwilightDeg, dawn.Apparent, 0.1);
            Assert.AreEqual(SceneTime.TwilightDeg, dusk.Apparent, 0.1);
            Assert.Less(At(TimeMode.Dawn), noon);
            Assert.Greater(At(TimeMode.Dusk), noon);
            Assert.Less(dawn.Azimuth, 180); Assert.Greater(dusk.Azimuth, 180);
        }

        [Test]
        public void MiddayIsBrightSummerSunEvenInDecember()
        {
            var now = new DateTime(2026, 12, 9, 13, 0, 0, DateTimeKind.Utc);
            var midday = new TimeChoice(TimeMode.Midday).Resolve(Lil, LilLon, now);
            Assert.AreEqual(6, midday.Month); Assert.AreEqual(21, midday.Day); Assert.AreEqual(2026, midday.Year);
            Assert.Greater(SunPosition.At(Lil, LilLon, midday).Elevation, 50, "Lillehammer midsummer noon: about 52°");
            Assert.Greater(SunPosition.At(Tro, TroLon, new TimeChoice(TimeMode.Midday).Resolve(Tro, TroLon, now)).Elevation, 43, "Tromsø: 90 - 69.65 + 23.44 = 43.8°");
            Assert.AreEqual(TimeMode.Midday, new TimeChoice(TimeMode.Noon).Next().Mode);
            Assert.AreEqual(TimeMode.Dusk, new TimeChoice(TimeMode.Midday).Next().Mode);
            Assert.AreEqual("midday", new TimeChoice(TimeMode.Midday).ToQuery());
            Assert.AreEqual(TimeMode.Midday, TimeChoice.Parse("midday")?.Mode);
        }

        [Test]
        public void PresetsWorkInThePolarNightAndUnderTheMidnightSun()
        {
            var winter = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);
            var dawn = new TimeChoice(TimeMode.Dawn).Resolve(Tro, TroLon, winter);
            var dusk = new TimeChoice(TimeMode.Dusk).Resolve(Tro, TroLon, winter);
            Assert.Less(dawn, dusk);
            Assert.Less((dusk - dawn).TotalHours, 4);   // a short blue noon
            var summer = new DateTime(2026, 6, 21, 12, 0, 0, DateTimeKind.Utc);
            var night = new TimeChoice(TimeMode.Night).Resolve(Tro, TroLon, summer);
            Assert.Greater(SunPosition.At(Tro, TroLon, night).Elevation, 2.5);   // midnight sun: "night" is the sun low in the north
            Assert.Less(new TimeChoice(TimeMode.Dawn).Resolve(Tro, TroLon, summer), new TimeChoice(TimeMode.Noon).Resolve(Tro, TroLon, summer));
        }

        [Test]
        public void ChoicesCycleAndTravelInLinks()
        {
            var t = TimeChoice.Now;
            var seen = new System.Collections.Generic.List<TimeMode>();
            for (int i = 0; i < 7; i++) { seen.Add(t.Mode); t = t.Next(); }
            CollectionAssert.AreEqual(new[] { TimeMode.Now, TimeMode.Dawn, TimeMode.Noon, TimeMode.Midday, TimeMode.Dusk, TimeMode.Night, TimeMode.Now }, seen);
            Assert.AreEqual(TimeMode.Dusk, TimeChoice.FromQuery("?drive=61.1,10.4&t=dusk").Value.Mode);
            var chosen = TimeChoice.FromQuery("?drive=61.1,10.4&t=2026-12-24T15:00").Value;
            Assert.AreEqual(new DateTime(2026, 12, 24, 14, 0, 0), chosen.ChosenUtc);
            Assert.AreEqual("?drive=61.1,10.4&t=2026-12-24T15:00", chosen.Apply("?drive=61.1,10.4&t=noon"));
            Assert.AreEqual("?drive=61.1,10.4", TimeChoice.Now.Apply("?drive=61.1,10.4&t=noon"));
            Assert.IsNull(TimeChoice.Parse("tomorrow"));
            Assert.IsNull(TimeChoice.FromQuery("?drive=61.1,10.4"));
            Assert.IsNotNull(ShareLinksStillParse("?drive=61.1,10.4&t=dusk"));
        }

        static object ShareLinksStillParse(string q) => Rally.Gameplay.ShareLinks.Parse(q);

        // ---- the look ----

        static SceneState Look(double el) => SceneLook.Evaluate(new Sun(el, el, 180, 0), DayPalette.Default);

        [Test]
        public void NoonDuskAndNight()
        {
            var noon = Look(45); var golden = Look(3); var dusk = Look(-3); var night = Look(-40);
            Assert.Greater(noon.SunIntensity, 2f);
            Assert.Greater(noon.SunColor.b, 0.9f, "noon sun near white");
            Assert.Less(golden.SunColor.b, 0.75f, "golden hour sun warm");
            Assert.AreEqual(0f, dusk.SunIntensity);
            Assert.AreEqual(0f, night.SunIntensity);
            Assert.IsFalse(noon.HeadlightBeams); Assert.IsFalse(golden.HeadlightBeams);
            Assert.IsTrue(dusk.HeadlightBeams); Assert.IsTrue(night.HeadlightBeams);
            Assert.AreEqual(0f, noon.PostExposure, 1e-4f);
            Assert.Greater(night.PostExposure, dusk.PostExposure);
            Assert.LessOrEqual(night.PostExposure, SceneLook.MaxPostExposure);
            Assert.Greater(dusk.SkyLight.maxColorComponent, 0.3f, "the sky still glows in civil twilight");
            Assert.AreEqual(0f, night.SkyDay); Assert.AreEqual(1f, noon.SkyDay);
            Assert.AreEqual(DayPalette.Default.AmbientSky.b, noon.AmbientSky.b, 1e-4f);
        }

        [Test]
        public void NightIsNeverPureBlackAndFogComesBack()
        {
            var night = Look(-60);
            Assert.GreaterOrEqual(night.AmbientSky.maxColorComponent, SceneLook.AmbientFloor * 0.3f);
            Assert.Greater(night.FogColor.maxColorComponent, 0.02f);
            // A dusk → noon jump: the fog is the day colour again (no feedback on its own previous value).
            for (double el = 30; el > -30; el -= 1) Look(el);
            var again = Look(45);
            Assert.AreEqual(DayPalette.Default.Fog.r, again.FogColor.r, 1e-4f);
            Assert.AreEqual(DayPalette.Default.Fog.b, again.FogColor.b, 1e-4f);
            // Never darker than the night floor on the way down.
            for (double el = 60; el >= -60; el -= 0.5) Assert.GreaterOrEqual(Look(el).FogColor.maxColorComponent, night.FogColor.maxColorComponent - 1e-4f);
        }

        [Test]
        public void SunDirectionPointsAtTheSun()
        {
            var south = SceneLook.Evaluate(new Sun(30, 30, 180, 0), DayPalette.Default).ToSun;
            Assert.Less(south.z, -0.8f); Assert.AreEqual(0.5f, south.y, 1e-4f);
            var east = SceneLook.Evaluate(new Sun(0, 0, 90, 0), DayPalette.Default).ToSun;
            Assert.AreEqual(1f, east.x, 1e-4f);
        }
    }
}
