using NUnit.Framework;
using Rally.Core;
using UnityEngine;

namespace Rally.Tests.Core
{
    /// <summary>
    /// The air (tasks/plan_20261212_sky.md): haze from the humidity, cloud shadows only under broken cloud in daylight, slope mist
    /// only in near-saturated, calm, cloudy air at the cloud base, the grade warm at a low sun and flat under cloud, the cloud
    /// noise evenly spread and seamless, and the far terrain's clear-air fog handed to the aerial perspective.
    /// </summary>
    public class AirLookTests
    {
        static WeatherState Sky(float low, float humidity, float wind = 2f, float temp = 12f, float fog = 0f)
        {
            var w = WeatherState.Layers(low, 0f, 0f, fog, WeatherSource.Forecast, wind);
            w.Humidity = humidity; w.TempC = temp;
            return w;
        }

        [Test]
        public void HumidAirIsHazierThanDryAirAndUnknownIsTheReference()
        {
            Assert.AreEqual(1f, AirLook.Haze(WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen)), 1e-5f, "presets: the reference atmosphere");
            float dry = AirLook.Haze(Sky(0f, 0.4f)), humid = AirLook.Haze(Sky(0f, 0.95f));
            Assert.Less(dry, 0.9f);
            Assert.Greater(humid, 2f);
            Assert.LessOrEqual(AirLook.Haze(Sky(1f, 1f)), 3f, "clamped");
        }

        [Test]
        public void CloudShadowsOnlyUnderBrokenCloudWithTheSunUp()
        {
            var broken = CloudLook.From(WeatherState.Layers(0.4f, 0f, 0f, 0f, WeatherSource.Chosen));
            var closed = CloudLook.From(WeatherState.Layers(1f, 0.8f, 0f, 0f, WeatherSource.Chosen));
            var none = CloudLook.From(WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen));
            Assert.That(AirLook.CloudShadow(broken, 40f), Is.InRange(0.3f, 0.5f));
            Assert.AreEqual(0f, AirLook.CloudShadow(closed, 40f), 1e-4f, "overcast: all in the shade already");
            Assert.AreEqual(0f, AirLook.CloudShadow(none, 40f), 1e-6f);
            Assert.AreEqual(0f, AirLook.CloudShadow(broken, -5f), 1e-6f, "night");
            Assert.Less(AirLook.CloudShadow(broken, 6f), AirLook.CloudShadow(broken, 40f), "a low sun: weaker");
        }

        [Test]
        public void SlopeMistNeedsWetCalmCloudyAirAndLiesAtTheCloudBase()
        {
            var vest = Sky(0.6f, 0.95f, 2f, 8f);
            var m = AirLook.SlopeMist(vest, 20f);
            Assert.Greater(m.Amount, 0.7f, "Vestland drizzle weather");
            Assert.That(m.BaseM - 20f, Is.InRange(150f, 400f), "a low base over the fjord");
            Assert.AreEqual(0f, AirLook.SlopeMist(Sky(0.6f, 0.6f), 20f).Amount, 1e-4f, "dry air");
            Assert.AreEqual(0f, AirLook.SlopeMist(Sky(0f, 0.95f), 20f).Amount, 1e-4f, "no low cloud, no rain");
            Assert.Less(AirLook.SlopeMist(Sky(0.6f, 0.95f, 12f), 20f).Amount, 0.05f, "a gale tears it away");
            Assert.Less(AirLook.SlopeMist(Sky(1f, 0.99f, 1f, 8f, 1f), 20f).Amount, 0.05f, "fog weather has its own");
            Assert.AreEqual(0f, AirLook.SlopeMist(WeatherState.Layers(0.9f, 0f, 0f, 0f, WeatherSource.Chosen), 20f).Amount, 1e-6f, "unknown humidity: none");
            Assert.AreEqual(0.6f, AirLook.SlopeMist(WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen), 300f, 0.6f).Amount, 1e-5f, "&mist= forces it");
            Assert.Greater(AirLook.SlopeMist(Sky(0.6f, 0.86f, 2f, 15f), 20f).BaseM, m.BaseM, "drier air: a higher base");
        }

        [Test]
        public void DewPointSpreadFollowsMagnus()
        {
            Assert.AreEqual(0f, AirLook.DewPointSpread(10f, 1f), 0.05f);
            Assert.That(AirLook.DewPointSpread(20f, 0.5f), Is.InRange(10f, 11.5f), "20 °C, 50 %: dew point ~9.3 °C");
            Assert.AreEqual(4f, AirLook.DewPointSpread(float.NaN, 0.8f), 1e-4f, "no temperature: 1 °C per 5 %");
        }

        [Test]
        public void GradeIsWarmAtALowSunFlatUnderCloudAndBloomFollowsTheStyle()
        {
            var golden = AirLook.Grade(4f, 0f, 0.35f);
            var noon = AirLook.Grade(45f, 0f, 0.35f);
            var grey = AirLook.Grade(4f, 1f, 0.35f);
            var night = AirLook.Grade(-20f, 0f, 0.35f);
            float Warm(GradeLook g) => g.Highlights.r - g.Highlights.b;
            Assert.Greater(Warm(golden), Warm(noon));
            Assert.Greater(Warm(noon), 0f);
            Assert.Less(Warm(grey), Warm(golden) * 0.5f);
            Assert.AreEqual(0f, Warm(night), 1e-4f, "night: no warm highlights");
            Assert.Greater(night.Shadows.b, night.Shadows.r, "cool shade at night too");
            Assert.That(golden.Highlights.r, Is.InRange(0.5f, 0.62f), "a small split, not a filter");
            Assert.AreEqual(0f, AirLook.Grade(45f, 0f, 0f).BloomIntensity, 1e-6f, "no bloom in the style: none");
            Assert.Greater(noon.BloomThreshold, night.BloomThreshold, "lamps glow at night");
            Assert.That(noon.BloomThreshold, Is.InRange(1f, 1.2f), "by day only snow, water glints and the sun");
        }

        [Test]
        public void CloudNoiseIsEvenlySpreadAndTilesWithoutASeam()
        {
            const int n = 64;
            var b = AirLook.CloudNoise(n, 7);
            Assert.AreEqual(n * n, b.Length);
            var hist = new int[4];
            foreach (var v in b) hist[v / 64]++;
            foreach (var h in hist) Assert.AreEqual(n * n / 4, h, n * n / 100, "rank-equalised: a threshold of 1 − c covers c");
            // Seam: the step across the wrap is like a step inside.
            double inner = 0, wrap = 0;
            for (int y = 0; y < n; y++)
            {
                inner += Mathf.Abs(b[y * n + n / 2] - b[y * n + n / 2 - 1]);
                wrap += Mathf.Abs(b[y * n] - b[y * n + n - 1]);
            }
            Assert.Less(wrap, inner * 2.5 + n * 4, "no seam where the texture repeats");
            CollectionAssert.AreEqual(b, AirLook.CloudNoise(n, 7), "deterministic");
        }

        [Test]
        public void LinkSwitches()
        {
            Assert.IsTrue(AirLook.OffByQuery("?drive=1,2&atmo=0"));
            Assert.IsFalse(AirLook.OffByQuery("?drive=1,2"));
            Assert.AreEqual(0.5f, AirLook.MistByQuery("?mist=0.5").Value, 1e-6f);
            Assert.AreEqual(1f, AirLook.MistByQuery("?w=clear&mist=on").Value, 1e-6f);
            Assert.IsNull(AirLook.MistByQuery("?w=clear"));
        }

        [Test]
        public void AerialPerspectiveTakesOverTheClearAirFog()
        {
            const float style = 0.00035f;
            Assert.AreEqual(0f, FarView.FogDensity(style, 1f, true, true), 1e-9f, "clear: the atmosphere's air, no URP fog");
            Assert.AreEqual(style * 3f, FarView.FogDensity(style, 3f, true, true), style * 0.01f, "full fog stays the weather's");
            Assert.AreEqual(style, FarView.FogDensity(style, 1f, false, true), 1e-9f, "no far terrain: the style fog hides the world's end");
        }
    }
}
