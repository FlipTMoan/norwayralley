using System;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// The look rules tuned against photos of real places (tasks/report_20261214_scenic_compare.md, items 1, 3 and 4): the day
    /// adaptation of the exposure under cloud and in twilight (Core/SceneLook), the night's chance of ground fog, its caps and reach
    /// (Core/GroundFog), and the weather's share of the style's low height fog (Core/AirLook.HeightFogThin).
    /// </summary>
    public class LookCalibrationTests
    {
        static SceneState Look(double el, WeatherMode w) => SceneLook.Evaluate(new Sun(el, el, 180, 0), Moon.None, DayPalette.Default, WeatherChoice.Preset(w));

        // ---- item 1: exposure ----

        [Test]
        public void AClearDayIsNotAdapted()
        {
            foreach (double el in new[] { 15.0, 30.0, 45.0, 55.0 })
            {
                var s = Look(el, WeatherMode.Clear);
                Assert.AreEqual(0f, s.PostExposure, 0.1f, $"clear sun {el}°: at most a tenth of a stop");
            }
        }

        [Test]
        public void AnOvercastDayIsLiftedAsAnEyeWouldAdapt()
        {
            var clear = Look(40, WeatherMode.Clear); var over = Look(40, WeatherMode.Overcast); var partly = Look(40, WeatherMode.Partly);
            Assert.Greater(over.PostExposure, clear.PostExposure + 1.3f, "overcast noon: more than a stop and a third up");
            Assert.LessOrEqual(over.PostExposure, SceneLook.MaxDayAdapt + 1e-4f);
            Assert.Less(partly.PostExposure, 0.5f, "a partly cloudy day: hardly");
            Assert.Less(over.ExposureEv, clear.ExposureEv, "the exposure value (headlights, lamps, windows) still says it is duller");
        }

        /// <summary>2026-12-26 (tasks/report_20261226_natural_colours.md): the land is lifted by day as a camera exposes it, the sky mostly held; nothing at night.</summary>
        [Test]
        public void TheLandIsLiftedByDayAndTheSkyHeld()
        {
            foreach (var w in new[] { WeatherMode.Clear, WeatherMode.Overcast })
            {
                var noon = Look(40, w); var night = Look(-12, w);
                Assert.AreEqual(SceneLook.DayLift, noon.DayLift, 1e-5f);
                Assert.That(noon.SkyHold, Is.InRange(0.5f * noon.DayLift, noon.DayLift), "the sky is not blown out");
                Assert.AreEqual(0f, night.DayLift, 1e-6f); Assert.AreEqual(0f, night.SkyHold, 1e-6f);
            }
        }

        [Test]
        public void ThePlantsLightScalesWithTheDevice()
        {
            bool off = NatureLook.Off, phone = NatureLook.Phone;
            try
            {
                NatureLook.Off = NatureLook.Phone = false;
                Assert.AreEqual(0, NatureLook.Less(0), "a PC, all on");
                Assert.AreEqual(1, NatureLook.Less((int)QualityFeature.SnowDetail + 1), "QUALITY's snow-detail step");
                NatureLook.Phone = true; Assert.AreEqual(1, NatureLook.Less(0), "phones");
                NatureLook.Off = true; Assert.AreEqual(2, NatureLook.Less(0), "&naturelook=0");
            }
            finally { NatureLook.Off = off; NatureLook.Phone = phone; }
        }

        [Test]
        public void TheNightKeepsItsOwnRule()
        {
            foreach (var w in new[] { WeatherMode.Clear, WeatherMode.Overcast })
            foreach (double el in new[] { -60.0, -30.0, -18.0, -12.0, -9.5 })
            {
                var s = Look(el, w);
                Assert.AreEqual(0f, s.DayAdapt, 1e-5f, $"{w} {el}°");
                Assert.AreEqual(s.NightExposure, s.PostExposure, 1e-5f);
                Assert.AreEqual(0.5f * s.NightExposure, s.SkyDim, 1e-5f, "the night sky dims as before");
                Assert.AreEqual(Mathf.Clamp((13f - s.ExposureEv) * 0.2f, 0f, SceneLook.MaxPostExposure), s.PostExposure, 1e-5f, "the rule before 2026-12-14");
            }
        }

        [Test]
        public void TwilightIsLiftedButNeverOverTheNightCap()
        {
            var dusk = Look(-3, WeatherMode.Clear);
            Assert.Greater(dusk.PostExposure, dusk.NightExposure + 0.3f, "civil twilight: a camera sees it brighter than the night rule");
            for (double el = -60; el <= 70; el += 0.25)
            foreach (var w in new[] { WeatherMode.Clear, WeatherMode.Partly, WeatherMode.Overcast, WeatherMode.Fog })
            {
                var s = Look(el, w);
                Assert.LessOrEqual(s.PostExposure, SceneLook.MaxPostExposure + 1e-4f);
                Assert.GreaterOrEqual(s.PostExposure, 0f);
                Assert.IsFalse(float.IsNaN(s.PostExposure) || float.IsNaN(s.SkyDim));
                var next = Look(el + 0.25, w);
                Assert.Less(Mathf.Abs(next.PostExposure - s.PostExposure), 0.2f, $"{w}: no jump at {el}°");
            }
        }

        [Test]
        public void TheDayAdaptationFollowsTheKeyLight()
        {
            Assert.AreEqual(0f, SceneLook.DayAdaptation(SceneLook.ClearNoonKey, 40f), 1e-5f);
            Assert.AreEqual(0f, SceneLook.DayAdaptation(SceneLook.ClearNoonKey * 2f, 40f), 1e-5f, "brighter than a clear noon: never down");
            float half = SceneLook.DayAdaptation(SceneLook.ClearNoonKey * 0.5f, 40f);
            Assert.AreEqual(SceneLook.AdaptShare * (1f - SceneLook.AdaptDeadband), half, 1e-4f, "one stop darker");
            Assert.AreEqual(SceneLook.MaxDayAdapt, SceneLook.DayAdaptation(1e-3f, 40f), 1e-5f, "clamped");
            Assert.AreEqual(0f, SceneLook.DayAdaptation(1e-3f, -12f), 1e-5f, "not at night");
            Assert.AreEqual(SceneLook.MaxDayAdapt, SceneLook.DayAdaptation(0f, 10f), 1e-5f, "no light: no NaN");
        }

        // ---- item 4: ground fog ----

        static WeatherState CalmClear(float humidity = float.NaN)
        {
            var w = WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen, 1f);
            w.Humidity = humidity;
            return w;
        }

        [Test]
        public void FogFormsOnSomeNightsNotEveryCalmClearOne()
        {
            int formed = 0, n = 0;
            for (var d = new DateTime(2024, 1, 1, 4, 0, 0, DateTimeKind.Utc); d.Year < 2028; d = d.AddDays(1), n++)
                if (GroundFog.Formed(d, 60.37, 6.68, float.NaN) > 0f) formed++;
            float share = formed / (float)n;
            Assert.AreEqual(GroundFog.Chance(float.NaN), share, 0.05f, $"{formed} of {n} mornings");
            Assert.Less(GroundFog.Chance(0.8f), GroundFog.Chance(0.97f), "more often in near-saturated air");
            Assert.Less(GroundFog.Chance(0.97f), 0.7f);
        }

        [Test]
        public void TheNightsDrawIsSeededAndSharedByEveningAndMorning()
        {
            var evening = new DateTime(2025, 9, 20, 19, 30, 0, DateTimeKind.Utc);   // solar ~20:00 at 7.5° E
            var morning = new DateTime(2025, 9, 21, 5, 0, 0, DateTimeKind.Utc);
            Assert.AreEqual(GroundFog.Formed(evening, 61.1, 7.5, 0.9f), GroundFog.Formed(morning, 61.1, 7.5, 0.9f));
            Assert.AreEqual(GroundFog.Formed(morning, 61.1, 7.5, 0.9f), GroundFog.Formed(morning, 61.1, 7.5, 0.9f), "deterministic");
            int differ = 0;
            for (int i = 0; i < 60; i++)
            {
                var t = morning.AddDays(i);
                if ((GroundFog.Formed(t, 61.1, 7.5, 0.9f) > 0f) != (GroundFog.Formed(t, 63.4, 10.4, 0.9f) > 0f)) differ++;
            }
            Assert.Greater(differ, 5, "another region has its own nights");
            foreach (float f in new[] { GroundFog.Formed(morning, 61.1, 7.5, 0.9f), GroundFog.Formed(morning.AddDays(3), 61.1, 7.5, 0.9f) })
                Assert.IsTrue(f == 0f || (f >= 0.5f && f <= 1f), f.ToString());
        }

        [Test]
        public void ACalmClearSpringMorningAtTenHasNoFogOverTheFjord()
        {
            // Sørfjorden 2025-05-04 10:41 (the photo's moment): the sun 36° up.
            var utc = new DateTime(2025, 5, 4, 8, 41, 0, DateTimeKind.Utc);
            var g = GroundFog.Amount(CalmClear(), 36f, utc, 60.37, 6.68);
            Assert.AreEqual(0f, g.Land, 1e-4f);
            Assert.Less(g.Water, 0.02f);
            Assert.AreEqual(1500f, g.ReachM, 1f, "by day only near the camera: the far shore stays clear");
            Assert.AreEqual(0.45f, g.MaxAlpha, 1e-4f);
        }

        [Test]
        public void AFoggyNightStillGivesGroundFogCapped()
        {
            // Find a night the draw says fog, then a calm humid September dawn there.
            var t = new DateTime(2025, 9, 1, 5, 0, 0, DateTimeKind.Utc);
            while (GroundFog.Formed(t, 61.1, 10.5, 0.97f) == 0f) t = t.AddDays(1);
            var w = CalmClear(0.97f); w.Source = WeatherSource.Forecast;
            var g = GroundFog.Amount(w, 1f, t, 61.1, 10.5);
            Assert.Greater(g.Land, 0.3f, "the owner's ground fog over bogs and valley floors still comes");
            Assert.LessOrEqual(g.Land, GroundFog.MaxAmount); Assert.LessOrEqual(g.Water, GroundFog.MaxAmount);
            Assert.Greater(g.ReachM, 3900f, "dawn: far reach");
            Assert.AreEqual(0.7f, g.MaxAlpha, 1e-4f);
            // and a clear night at the same place has none, unless MET forecasts fog
            var c = t.AddDays(1);
            while (GroundFog.Formed(c, 61.1, 10.5, 0.97f) > 0f) c = c.AddDays(1);
            Assert.AreEqual(0f, GroundFog.Amount(w, 1f, c, 61.1, 10.5).Land, 1e-5f);
            var met = w; met.Fog = 0.8f;
            Assert.Greater(GroundFog.Amount(met, 1f, c, 61.1, 10.5).Land, 0.6f, "MET's fog forecast always counts");
        }

        [Test]
        public void ForcedFogIsNotCapped()
        {
            var f = GroundFog.Force(1f);
            Assert.AreEqual(1f, f.Land); Assert.AreEqual(1f, f.Formed);
            Assert.Greater(f.ReachM, 4000f);
        }

        // ---- item 4: the style's height fog by weather ----

        [Test]
        public void TheLowHazeIsThinInClearDryAirAndFullInFog()
        {
            Assert.GreaterOrEqual(AirLook.HeightFogThin(WeatherChoice.Preset(WeatherMode.Clear)), 0.75f, "a clear day: a light haze only");
            Assert.AreEqual(0f, AirLook.HeightFogThin(WeatherChoice.Preset(WeatherMode.Fog)), 1e-5f);
            var humid = CalmClear(0.97f);
            Assert.AreEqual(0f, AirLook.HeightFogThin(humid), 1e-5f, "near-saturated air: all of it");
            var dry = CalmClear(0.45f);
            Assert.AreEqual(1f - AirLook.MinHeightFog, AirLook.HeightFogThin(dry), 1e-5f, "dry air keeps a trace");
            Assert.Less(AirLook.HeightFogThin(WeatherChoice.Preset(WeatherMode.Overcast)), AirLook.HeightFogThin(WeatherChoice.Preset(WeatherMode.Clear)));
            Assert.LessOrEqual(AirLook.HeightFogThin(dry, 0.8f), 0.2f + 1e-5f, "ground fog lying: the haze with it");
            var rain = CalmClear(0.7f); rain.PrecipMmH = 1f;
            Assert.LessOrEqual(AirLook.HeightFogThin(rain), 0.4f + 1e-5f);
        }

        [Test]
        public void SlopeMistNeedsCloudOrRainNotAClearSky()
        {
            var clear = CalmClear(0.95f);
            Assert.AreEqual(0f, AirLook.SlopeMist(clear, 50f).Amount, 1e-5f);
        }
    }
}
