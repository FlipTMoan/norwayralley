using System;
using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Weather and clouds (plan_20261209_seasons_daylight_weather phase 2, owner's defaults D2): the WEATHER choice and its
    /// precedence (the player's choice wins; LIVE = the forecast inside its window, else the season's climate), the forecast's
    /// interpolation, the climate fallback, and the clouds and light from the cover.
    /// </summary>
    public class WeatherTests
    {
        static readonly DateTime T0 = new DateTime(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

        static Forecast TwoSteps(float cloudA, float cloudB, float windA = 350, float windB = 10)
        {
            var f = new Forecast();
            f.Steps.Add(new ForecastStep(T0, new WeatherState { Cloud = cloudA, Low = cloudA, TempC = -2, WindMs = 2, WindFromDeg = windA, Source = WeatherSource.Forecast }));
            f.Steps.Add(new ForecastStep(T0.AddHours(1), new WeatherState { Cloud = cloudB, Low = cloudB, TempC = 0, WindMs = 4, WindFromDeg = windB, Fog = 0.5f, Source = WeatherSource.Forecast }));
            return f;
        }

        // ---- choice, link and saved value ----

        [Test]
        public void ALinksChoiceWinsOverTheSavedOneAndNeitherMeansLive()
        {
            Assert.AreEqual(WeatherMode.Fog, WeatherChoice.Pick("?a=61.1,10.4&w=fog", "overcast"));
            Assert.AreEqual(WeatherMode.Live, WeatherChoice.Pick("?a=61.1,10.4&w=live", "overcast"), "w=live in a link overrides a saved sky");
            Assert.AreEqual(WeatherMode.Overcast, WeatherChoice.Pick("?a=61.1,10.4&t=dusk", "overcast"));
            Assert.AreEqual(WeatherMode.Overcast, WeatherChoice.Pick("?w=nonsense", "overcast"), "a value the game does not know falls back to the saved one");
            Assert.AreEqual(WeatherMode.Live, WeatherChoice.Pick("", null));
            Assert.AreEqual(WeatherMode.Live, WeatherChoice.Pick(null, "garbage"));
        }

        [Test]
        public void TheLinkValueRoundTripsAndLiveAddsNothing()
        {
            foreach (WeatherMode m in Enum.GetValues(typeof(WeatherMode)))
            {
                string q = WeatherChoice.Apply("?a=61.1,10.4&w=clear&t=dusk", m);
                Assert.AreEqual(m, WeatherChoice.FromQuery(q) ?? WeatherMode.Live, q);
                StringAssert.Contains("a=61.1,10.4", q);
                StringAssert.Contains("t=dusk", q);
                Assert.AreEqual(m, WeatherChoice.Parse(WeatherChoice.ToQuery(m)));
            }
            Assert.AreEqual("?a=1", WeatherChoice.Apply("?a=1&w=fog", WeatherMode.Live));
            Assert.AreEqual("?w=overcast", WeatherChoice.Apply(null, WeatherMode.Overcast));
            Assert.AreEqual(WeatherMode.Partly, WeatherChoice.Parse("Partly-Cloudy"));
            Assert.AreEqual(WeatherMode.Overcast, WeatherChoice.Parse(" cloudy "));
        }

        [Test]
        public void TheButtonCyclesThroughAllEightBothWays()
        {
            var m = WeatherMode.Live;
            string seen = "";
            for (int i = 0; i < 8; i++) { seen += WeatherChoice.Name(m) + "|"; m = WeatherChoice.Next(m); }
            Assert.AreEqual("LIVE|CLEAR|FEW CLOUDS|PARTLY CLOUDY|OVERCAST|FOG|RAIN|SNOW|", seen);
            Assert.AreEqual(WeatherMode.Live, m);
            Assert.AreEqual(WeatherMode.Snow, WeatherChoice.Next(WeatherMode.Live, -1));
        }

        // ---- precedence: chosen > forecast (inside its window) > season climate ----

        [Test]
        public void TheChosenSkyAlwaysWinsOverTheForecast()
        {
            var f = TwoSteps(1f, 1f);
            var w = WeatherChoice.Resolve(WeatherMode.Clear, f, T0.AddMinutes(30), 61);
            Assert.AreEqual(WeatherSource.Chosen, w.Source);
            Assert.AreEqual(0f, w.Cloud, 1e-6);
            Assert.AreEqual(1f, WeatherChoice.Resolve(WeatherMode.Fog, null, T0, 61).Fog, 1e-6);
        }

        [Test]
        public void LiveTakesTheForecastInsideItsWindowAndTheClimateOutside()
        {
            var f = TwoSteps(0.2f, 1f);
            var inside = WeatherChoice.Resolve(WeatherMode.Live, f, T0.AddMinutes(30), 61);
            Assert.AreEqual(WeatherSource.Forecast, inside.Source);
            Assert.AreEqual(0.6f, inside.Cloud, 1e-4);
            Assert.AreEqual(WeatherSource.Forecast, WeatherChoice.Resolve(WeatherMode.Live, f, T0.AddMinutes(-30), 61).Source, "the hour before the first step takes it");
            Assert.AreEqual(WeatherSource.Climate, WeatherChoice.Resolve(WeatherMode.Live, f, T0.AddHours(2), 61).Source);
            Assert.AreEqual(WeatherSource.Climate, WeatherChoice.Resolve(WeatherMode.Live, f, T0.AddDays(-30), 61).Source);
            Assert.AreEqual(WeatherSource.Climate, WeatherChoice.Resolve(WeatherMode.Live, null, T0, 61).Source, "no forecast (offline)");
        }

        [Test]
        public void TheForecastIsAskedForOnlyWhenLiveAndTheTimeIsWithinReach()
        {
            Assert.IsTrue(WeatherChoice.WantsForecast(WeatherMode.Live, T0, T0));
            Assert.IsTrue(WeatherChoice.WantsForecast(WeatherMode.Live, T0.AddDays(9), T0));
            Assert.IsFalse(WeatherChoice.WantsForecast(WeatherMode.Live, T0.AddDays(11), T0));
            Assert.IsFalse(WeatherChoice.WantsForecast(WeatherMode.Live, T0.AddHours(-3), T0));
            Assert.IsFalse(WeatherChoice.WantsForecast(WeatherMode.Overcast, T0, T0));
        }

        [Test]
        public void TheForecastInterpolatesBetweenStepsAndTurnsTheWindTheShortWay()
        {
            var f = TwoSteps(0.2f, 1f);
            var w = f.At(T0.AddMinutes(15)).Value;
            Assert.AreEqual(0.4f, w.Cloud, 1e-4);
            Assert.AreEqual(-1.5f, w.TempC, 1e-4);
            Assert.AreEqual(0.125f, w.Fog, 1e-4);
            Assert.AreEqual(2.5f, w.WindMs, 1e-4);
            var mid = f.At(T0.AddMinutes(30)).Value;
            Assert.AreEqual(0f, Mathf.DeltaAngle(0f, mid.WindFromDeg), 1e-3, "350° → 10° passes north, not south");
            Assert.IsNull(f.At(T0.AddHours(1).AddMinutes(1)));
            Assert.AreEqual(1f, f.At(T0.AddHours(1)).Value.Cloud, 1e-6);
        }

        [Test]
        public void TheSeasonClimateIsADryDeterministicSkyGreyerInWinter()
        {
            var jan = SeasonClimate.At(new DateTime(2026, 1, 20), 61);
            var jul = SeasonClimate.At(new DateTime(2026, 7, 20), 61);
            Assert.Greater(jan.Cloud, jul.Cloud + 0.1f);
            Assert.Greater(SeasonClimate.At(new DateTime(2026, 1, 20), 69.6).Cloud, jan.Cloud, "the north is cloudier");
            foreach (var w in new[] { jan, jul })
            {
                Assert.AreEqual(WeatherSource.Climate, w.Source);
                Assert.AreEqual(0f, w.Fog); Assert.AreEqual(0f, w.PrecipMmH);
                Assert.IsTrue(float.IsNaN(w.TempC));
                Assert.That(w.Cloud, Is.InRange(0.3f, 0.8f));
            }
            Assert.AreEqual(jan.Cloud, SeasonClimate.At(new DateTime(2026, 1, 20, 18, 0, 0), 61).Cloud, 1e-6, "same day, same sky");
        }

        [Test]
        public void TheSummaryShowsTheLiveForecastInOktasAndDegrees()
        {
            var w = new WeatherState { Cloud = 0.875f, TempC = -2.2f, Source = WeatherSource.Forecast };
            Assert.AreEqual("LIVE · 7/8 CLOUD, -2 °C", WeatherChoice.Summary(WeatherMode.Live, ForecastStatus.Ready, w));
            Assert.AreEqual("OVERCAST", WeatherChoice.Summary(WeatherMode.Overcast, ForecastStatus.Ready, w));
            var c = SeasonClimate.At(T0, 61);
            StringAssert.StartsWith("LIVE · FORECAST LOADING", WeatherChoice.Summary(WeatherMode.Live, ForecastStatus.Loading, c));
            StringAssert.Contains("SEASON CLIMATE", WeatherChoice.Summary(WeatherMode.Live, ForecastStatus.Failed, c));
        }

        // ---- clouds and light from the cover ----

        [Test]
        public void AClearSkyHasNoCloudAndLeavesTheSunAlone()
        {
            var c = CloudLook.From(WeatherChoice.Preset(WeatherMode.Clear));
            Assert.AreEqual(0f, c.Deck, 1e-6); Assert.AreEqual(0f, c.Cirrus, 1e-6); Assert.AreEqual(0f, c.Overcast, 1e-6);
            Assert.AreEqual(1f, c.Direct, 1e-6); Assert.AreEqual(1f, c.Shadow, 1e-6); Assert.AreEqual(0f, c.ExposureShift, 1e-6);
        }

        [Test]
        public void OvercastIsAFlatGreySheetWithAWeakSunAndSoftShadows()
        {
            var c = CloudLook.From(WeatherChoice.Preset(WeatherMode.Overcast));
            Assert.Greater(c.Overcast, 0.95f);
            Assert.Greater(c.Stratus, 0.95f, "a closed low deck is stratus, not heaps");
            Assert.Less(c.Direct, 0.15f);
            Assert.AreEqual(0.15f, c.Shadow, 0.05f);
            Assert.Less(c.ExposureShift, -1.2f);
        }

        [Test]
        public void MoreCoverMeansDenserGreyerCloudAndLessSun()
        {
            float lastDirect = 2f, lastGrey = -1f, lastDeck = -1f;
            foreach (var m in new[] { WeatherMode.Clear, WeatherMode.Few, WeatherMode.Partly, WeatherMode.Overcast })
            {
                var c = CloudLook.From(WeatherChoice.Preset(m));
                Assert.Less(c.Direct, lastDirect, m.ToString());
                Assert.Greater(c.Grey, lastGrey, m.ToString());
                Assert.Greater(c.Deck, lastDeck, m.ToString());
                lastDirect = c.Direct; lastGrey = c.Grey; lastDeck = c.Deck;
            }
            Assert.Less(CloudLook.From(WeatherChoice.Preset(WeatherMode.Few)).Stratus, 0.05f, "few clouds are cumulus heaps");
        }

        [Test]
        public void HighCloudAloneIsCirrusAndAVeilNotOvercast()
        {
            var c = CloudLook.From(WeatherState.Layers(0f, 0f, 1f, 0f, WeatherSource.Forecast));
            Assert.AreEqual(1f, c.Cirrus, 1e-6); Assert.AreEqual(1f, c.Veil, 1e-6);
            Assert.AreEqual(0f, c.Overcast, 1e-6);
            Assert.Greater(c.Direct, 0.6f, "thin high cloud lets most of the sun through");
        }

        static SceneState Look(double el, WeatherMode m) => SceneLook.Evaluate(new Sun(el, el, 180, 0), DayPalette.Default, WeatherChoice.Preset(m));

        [Test]
        public void TheLookDimsTheSunGreysTheLightAndThickensTheFog()
        {
            var clear = Look(30, WeatherMode.Clear); var over = Look(30, WeatherMode.Overcast); var fog = Look(30, WeatherMode.Fog);
            Assert.Less(over.SunIntensity, 0.2f * clear.SunIntensity);
            Assert.Less(over.ShadowStrength, 0.25f);
            Assert.Less(Sat(over.AmbientSky), Sat(clear.AmbientSky) * 0.5f, "overcast ambient is grey, not sky blue");
            Assert.Less(over.ExposureEv, clear.ExposureEv);
            Assert.AreEqual(1f, clear.FogDensityScale, 1e-6);
            Assert.That(fog.FogDensityScale, Is.InRange(2.5f, 4f), "fog thickens the fog modestly (the tile horizon shrinks with it)");
            var plain = SceneLook.Evaluate(new Sun(30, 30, 180, 0), DayPalette.Default);
            Assert.AreEqual(clear.SunIntensity, plain.SunIntensity, 1e-5, "the old clear-sky call is the clear preset");
        }

        [Test]
        public void OvercastDuskTurnsTheBeamsOnEarlier()
        {
            Assert.IsFalse(Look(3, WeatherMode.Clear).HeadlightBeams);
            Assert.IsTrue(Look(3, WeatherMode.Overcast).HeadlightBeams);
        }

        [Test]
        public void EveryLookIsFiniteFromNightToNoonInEveryWeather()
        {
            foreach (WeatherMode m in Enum.GetValues(typeof(WeatherMode)))
                for (double el = -40; el <= 60; el += 2.5)
                {
                    var s = Look(el, m);
                    foreach (float v in new[] { s.SunIntensity, s.ShadowStrength, s.AmbientSky.r, s.AmbientSky.b, s.FogColor.g, s.SkyLight.r, s.PostExposure, s.SkyDim, s.FogDensityScale,
                                                s.Clouds.Deck, s.Clouds.Cirrus, s.Clouds.Overcast, s.Clouds.Stratus, s.Clouds.Grey, s.Clouds.Veil })
                        Assert.IsFalse(float.IsNaN(v) || float.IsInfinity(v), $"{m} at {el}°");
                    Assert.GreaterOrEqual(s.FogColor.b, 0f);
                    if (el < -12) { Assert.AreEqual(0f, s.SunIntensity, 1e-6); Assert.IsTrue(s.HeadlightBeams, $"{m} at {el}°"); }
                }
        }

        static float Sat(Color c) => c.maxColorComponent - Mathf.Min(c.r, Mathf.Min(c.g, c.b));
    }
}
