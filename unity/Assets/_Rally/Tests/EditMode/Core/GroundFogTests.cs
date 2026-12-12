using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The ground-fog weather rule (Core/GroundFog, tasks/ground_fog_20261211.md).</summary>
    public class GroundFogTests
    {
        const int September = 260, July = 190, January = 20, October = 280;

        static WeatherState Calm(float humidity = 0.97f, float windMs = 1f, float low = 0f)
        {
            var w = WeatherState.Layers(low, 0f, 0f, 0f, WeatherSource.Forecast, windMs);
            w.Humidity = humidity;
            return w;
        }

        [Test]
        public void ACalmClearHumidSeptemberDawnGivesThickFog()
        {
            var g = GroundFog.Amount(Calm(), 1f, 6.5f, September, 61.1);
            Assert.Greater(g.Land, 0.7f);
            Assert.GreaterOrEqual(g.Water, g.Land);
        }

        [Test]
        public void MiddayInSummerSunGivesNone()
        {
            var g = GroundFog.Amount(Calm(), 50f, 12.5f, July, 61.1);
            Assert.AreEqual(0f, g.Land, 1e-4);
            Assert.Less(g.Water, 0.05f, "July water is not warmer than the noon air");
        }

        [Test]
        public void WindAndRainStopIt()
        {
            var windy = GroundFog.Amount(Calm(windMs: 8f), 1f, 6.5f, September, 61.1);
            Assert.AreEqual(0f, windy.Land, 1e-4); Assert.AreEqual(0f, windy.Water, 1e-4);
            var w = Calm(); w.PrecipMmH = 2f;
            var rain = GroundFog.Amount(w, 1f, 6.5f, September, 61.1);
            Assert.AreEqual(0f, rain.Land, 1e-4); Assert.AreEqual(0f, rain.Water, 1e-4);
            Assert.Greater(GroundFog.Amount(Calm(windMs: 2.5f), 1f, 6.5f, September, 61.1).Land, 0.2f, "a light breeze still allows some");
        }

        [Test]
        public void LowOvercastAndDryAirMostlyStopIt()
        {
            float clear = GroundFog.Amount(Calm(), 1f, 6.5f, September, 61.1).Land;
            Assert.Less(GroundFog.Amount(Calm(low: 1f), 1f, 6.5f, September, 61.1).Land, 0.2f * clear);
            Assert.AreEqual(0f, GroundFog.Amount(Calm(humidity: 0.6f), 1f, 6.5f, September, 61.1).Land, 1e-4);
            var unknown = Calm(); unknown.Humidity = float.NaN;
            Assert.AreEqual(0.8f * clear / GroundFog.Amount(Calm(), 1f, 6.5f, September, 61.1).Humid,
                GroundFog.Amount(unknown, 1f, 6.5f, September, 61.1).Land, 1e-4, "unknown humidity counts as 0.8");
        }

        [Test]
        public void ItBurnsOffAsTheMorningSunClimbs()
        {
            float a = GroundFog.Amount(Calm(), 2f, 7f, September, 61.1).Land;
            float b = GroundFog.Amount(Calm(), 10f, 8.5f, September, 61.1).Land;
            float c = GroundFog.Amount(Calm(), 20f, 10f, September, 61.1).Land;
            Assert.Greater(a, b); Assert.Greater(b, c);
            Assert.AreEqual(0f, c, 1e-4);
            Assert.AreEqual(0f, GroundFog.Amount(Calm(), 2f, 15f, September, 61.1).Land, 1e-4, "a low afternoon sun: not formed yet");
            Assert.Greater(GroundFog.Amount(Calm(), -10f, 22f, September, 61.1).Land, 0.5f, "it forms in the evening");
        }

        [Test]
        public void SteamFogOverWaterOnACalmAutumnEvening()
        {
            var w = Calm(humidity: 0.8f); w.TempC = 0f; w.Low = 0.9f;   // cold air, cloudy: no radiation fog on land
            var g = GroundFog.Amount(w, -15f, 20f, October, 61.1);
            Assert.Greater(g.Water, 0.5f);
            Assert.Greater(g.Water, 2f * g.Land);
        }

        [Test]
        public void AWindyOvercastDawnHasNoneOverLandOrWater()
        {
            var g = GroundFog.Amount(WeatherChoice.Preset(WeatherMode.Overcast), 4.7f, 7.3f, September, 61.77);   // 4 m/s, a low deck
            Assert.AreEqual(0f, g.Land, 1e-4);
            Assert.Less(g.Water, 0.05f, "a September dawn's water is not warm enough for steam fog in a breeze");
        }

        [Test]
        public void FrostSmokeOverOpenWaterInAColdWinter()
        {
            var w = Calm(humidity: 0.8f, windMs: 3f, low: 1f); w.TempC = -15f;
            var g = GroundFog.Amount(w, 5f, 12f, January, 61.1);
            Assert.Less(g.Land, 0.05f);
            Assert.Greater(g.Water, 0.8f);
            Assert.Greater(GroundFog.WaterTempC(January) - GroundFog.ClimateTempC(January, 6f, 61.1), 12f, "a January dawn: open water far warmer than the air");
        }

        [Test]
        public void SolarHourFollowsTheLongitude()
        {
            Assert.AreEqual(13f, GroundFog.SolarHour(new DateTime(2026, 9, 1, 12, 0, 0, DateTimeKind.Utc), 15.0), 1e-4);
            Assert.AreEqual(0.5f, GroundFog.SolarHour(new DateTime(2026, 9, 1, 23, 50, 0, DateTimeKind.Utc), 10.0), 1e-3);
        }

        [Test]
        public void TheLinkForcesTheAmount()
        {
            Assert.AreEqual(1f, GroundFog.ForcedByQuery("?drive=61.1153,10.4663&fog=1"));
            Assert.AreEqual(0.4f, GroundFog.ForcedByQuery("fog=0.4").Value, 1e-5);
            Assert.AreEqual(1f, GroundFog.ForcedByQuery("?fog=on"));
            Assert.AreEqual(0f, GroundFog.ForcedByQuery("?fog=off"));
            Assert.AreEqual(1f, GroundFog.ForcedByQuery("?fog=7"), "clamped");
            Assert.IsNull(GroundFog.ForcedByQuery("?w=fog"));
            Assert.IsNull(GroundFog.ForcedByQuery("?fog=abc"));
            Assert.IsNull(GroundFog.ForcedByQuery(null));
            var f = GroundFog.Force(0.6f);
            Assert.IsTrue(f.Forced); Assert.AreEqual(0.6f, f.Land); Assert.AreEqual(0.6f, f.Water);
        }
    }
}
