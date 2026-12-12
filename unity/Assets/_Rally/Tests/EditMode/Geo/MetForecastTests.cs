using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// MET Norway Locationforecast 2.0 <c>complete</c> (a real answer for Lillehammer 61.12, 10.47, fetched 2026-12-08 23:47 UTC,
    /// Fixtures/Weather): parsing, interpolation at the scene's time, the request (2-decimal coordinates, nothing else) and one
    /// request per start area and hour through the GeoCache.
    /// </summary>
    public class MetForecastTests : NoSyncContext
    {
        static string FixtureText => File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Weather/met_complete_lillehammer_20261208.json"));
        static DateTime Utc(int d, int h, int m = 0) => new DateTime(2026, 12, d, h, m, 0, DateTimeKind.Utc);

        [Test]
        public void TheFixtureParsesIntoEveryStepWithLayersFogAndPrecipitation()
        {
            var f = MetForecast.Parse(FixtureText);
            Assert.AreEqual(86, f.Steps.Count);
            Assert.AreEqual(Utc(8, 23), f.First);
            Assert.AreEqual(Utc(18, 18), f.Last);
            Assert.AreEqual(DateTimeKind.Utc, f.First.Kind);
            var w = f.Steps[0].Weather;
            Assert.AreEqual(WeatherSource.Forecast, w.Source);
            Assert.AreEqual(1f, w.Cloud, 1e-4); Assert.AreEqual(0f, w.Low, 1e-4); Assert.AreEqual(0.357f, w.Mid, 1e-4); Assert.AreEqual(1f, w.High, 1e-4);
            Assert.AreEqual(0f, w.Fog, 1e-4); Assert.AreEqual(-5.3f, w.TempC, 1e-4);
            Assert.AreEqual(1.9f, w.WindMs, 1e-4); Assert.AreEqual(68f, w.WindFromDeg, 1e-4);
            var snow = f.At(Utc(9, 5)).Value;   // light snow 03-08 UTC, fog in the morning
            Assert.AreEqual(0.2f, snow.PrecipMmH, 1e-4);
            Assert.AreEqual(0.009f, snow.Fog, 1e-4);
            for (int i = 1; i < f.Steps.Count; i++) Assert.Greater(f.Steps[i].Utc, f.Steps[i - 1].Utc);
        }

        [Test]
        public void RelativeHumidityIsReadAndKeptInTheCachedForm()
        {
            var f = MetForecast.Parse(FixtureText);
            Assert.AreEqual(0.769f, f.Steps[0].Weather.Humidity, 1e-4, "relative_humidity 76.9 % (for the ground fog)");
            var g = MetForecast.Parse(MetForecast.ToJson(f));
            Assert.AreEqual(0.769f, g.Steps[0].Weather.Humidity, 1e-3);
            Assert.IsTrue(float.IsNaN(MetForecast.Parse("{\"properties\":{\"timeseries\":[{\"time\":\"2026-12-09T00:00:00Z\",\"data\":{\"instant\":{\"details\":{\"cloud_area_fraction\":50}}}}]}}").Steps[0].Weather.Humidity), "missing: unknown");
            Assert.IsTrue(float.IsNaN(WeatherChoice.Preset(WeatherMode.Clear).Humidity), "presets: unknown");
        }

        [Test]
        public void SixHourlyStepsWithoutFogOrHourlyPrecipitationStillParse()
        {
            var f = MetForecast.Parse(FixtureText);
            var last = f.Steps[f.Steps.Count - 1].Weather;
            Assert.AreEqual(0f, last.Fog, "no fog_area_fraction in the 6-hourly steps: 0");
            Assert.AreEqual(1f, last.Low, 1e-4); Assert.AreEqual(0.754f, last.Mid, 1e-4); Assert.AreEqual(0.645f, last.High, 1e-4);
            Assert.That(last.PrecipMmH, Is.GreaterThanOrEqualTo(0f));
        }

        [Test]
        public void TheSceneTimeIsInterpolatedBetweenForecastSteps()
        {
            var f = MetForecast.Parse(FixtureText);
            var w = f.At(Utc(9, 9, 30)).Value;   // 09: cloud 100, mid 80.7 · 10: cloud 96.7, mid 10.7
            Assert.AreEqual(0.9835f, w.Cloud, 1e-4);
            Assert.AreEqual(0.457f, w.Mid, 1e-3);
            Assert.AreEqual(-1.75f, w.TempC, 1e-3);
            Assert.AreEqual(WeatherSource.Forecast, WeatherChoice.Resolve(WeatherMode.Live, f, Utc(12, 3), 61.12).Source, "6-hourly part");
            Assert.AreEqual(WeatherSource.Climate, WeatherChoice.Resolve(WeatherMode.Live, f, Utc(19, 12), 61.12).Source, "after the last step");
        }

        [Test]
        public void TheRequestIsAPlainUrlWithTwoDecimalCoordinates()
        {
            string url = MetForecast.Url(61.123456, 10.4749);
            Assert.AreEqual("https://api.met.no/weatherapi/locationforecast/2.0/complete?lat=61.12&lon=10.47", url);
            Assert.AreEqual(MetForecast.Url(61.1249, 10.4651), url, "starts within about a kilometre share one answer");
            foreach (Match m in Regex.Matches(MetForecast.Url(69.649999, 18.955), @"=(-?\d+)\.(\d+)")) Assert.LessOrEqual(m.Groups[2].Value.Length, 4, "MET: at most 4 decimals");
            Assert.AreEqual(url + "#2026-12-09T14", MetForecast.Key(url, Utc(9, 14, 59)));
        }

        [Test]
        public void TheCompactCachedFormReadsBackTheSame()
        {
            var f = MetForecast.Parse(FixtureText);
            string json = MetForecast.ToJson(f);
            Assert.Less(json.Length, FixtureText.Length / 3, "well under a third of the answer");
            var g = MetForecast.Parse(json);
            Assert.AreEqual(f.Steps.Count, g.Steps.Count);
            for (int i = 0; i < f.Steps.Count; i++)
            {
                Assert.AreEqual(f.Steps[i].Utc, g.Steps[i].Utc);
                var a = f.Steps[i].Weather; var b = g.Steps[i].Weather;
                Assert.AreEqual(a.Cloud, b.Cloud, 0.001f); Assert.AreEqual(a.Low, b.Low, 0.001f); Assert.AreEqual(a.Mid, b.Mid, 0.001f);
                Assert.AreEqual(a.High, b.High, 0.001f); Assert.AreEqual(a.Fog, b.Fog, 0.001f); Assert.AreEqual(a.TempC, b.TempC, 0.06f);
                Assert.AreEqual(a.PrecipMmH, b.PrecipMmH, 0.001f); Assert.AreEqual(a.WindFromDeg, b.WindFromDeg, 0.06f);
            }
        }

        [Test]
        public void OneRequestPerStartAreaAndHourAndNoneWhileTheServiceIsDown()
        {
            int calls = 0; string asked = null;
            var cache = new GeoCache(new MemoryBackend());
            var met = new MetForecast(cache, (url, ct) => { calls++; asked = url; return Task.FromResult(FixtureText); });
            var a = met.Load(61.1201, 10.4702, CancellationToken.None).GetAwaiter().GetResult();
            var b = met.Load(61.1199, 10.4698, CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(1, calls, "the second start in the same area and hour is a cache hit");
            Assert.AreEqual(86, a.Steps.Count); Assert.AreEqual(86, b.Steps.Count);
            Assert.AreEqual(MetForecast.Url(61.12, 10.47), asked);

            int failing = 0;
            var down = new MetForecast(new GeoCache(new MemoryBackend()), (url, ct) => { failing++; return Task.FromException<string>(new HttpException("HTTP 429", 429)); });
            Assert.IsNull(down.Load(61.12, 10.47, CancellationToken.None).GetAwaiter().GetResult(), "no forecast: the caller uses the season's climate");
            Assert.IsNull(down.Load(61.12, 10.47, CancellationToken.None).GetAwaiter().GetResult());
            Assert.AreEqual(1, failing, "the breaker holds MET off for a minute after a failure (429 = back off)");
        }
    }
}
