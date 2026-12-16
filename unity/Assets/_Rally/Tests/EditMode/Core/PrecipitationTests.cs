using System;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// Falling rain, sleet and snow (tasks/plan_20261215_precipitation.md): the forecast's symbol and temperature → the kind,
    /// mm/h → intensity, the fog it adds (none when dry: the clear look stays as calibrated), the RAIN / SNOW choices and
    /// <c>&amp;w=</c>, the debug <c>&amp;precip=</c>, and MET's symbol_code read from a real answer and kept in the cached form.
    /// </summary>
    public class PrecipitationTests
    {
        static WeatherState W(float mm, float t, PrecipKind phase = PrecipKind.None)
        {
            var w = WeatherState.Layers(1f, 0.5f, 0f, 0f, WeatherSource.Forecast);
            w.PrecipMmH = mm; w.TempC = t; w.Phase = phase;
            return w;
        }

        [TestCase("rain", PrecipKind.Rain)] [TestCase("lightrain", PrecipKind.Rain)] [TestCase("heavyrainshowers_day", PrecipKind.Rain)]
        [TestCase("rainandthunder", PrecipKind.Rain)] [TestCase("lightsleetshowers_night", PrecipKind.Sleet)] [TestCase("heavysleet", PrecipKind.Sleet)]
        [TestCase("lightsnow", PrecipKind.Snow)] [TestCase("snowshowersandthunder_polartwilight", PrecipKind.Snow)]
        [TestCase("cloudy", PrecipKind.None)] [TestCase("fog", PrecipKind.None)] [TestCase(null, PrecipKind.None)]
        public void TheSymbolNamesTheKind(string symbol, PrecipKind kind) => Assert.AreEqual(kind, Precipitation.KindOfSymbol(symbol));

        [Test]
        public void TheSymbolWinsElseTheTemperatureDecides()
        {
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(W(1f, 3f, PrecipKind.Snow)), "the symbol says snow at +3 °C: snow");
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(W(1f, -2f)));
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(W(1f, 0.5f)));
            Assert.AreEqual(PrecipKind.Sleet, Precipitation.Kind(W(1f, 1.2f)));
            Assert.AreEqual(PrecipKind.Rain, Precipitation.Kind(W(1f, 6f)));
            Assert.AreEqual(PrecipKind.Rain, Precipitation.Kind(W(1f, float.NaN)), "unknown temperature: rain");
            Assert.AreEqual(PrecipKind.None, Precipitation.Kind(W(0.02f, 6f, PrecipKind.Rain)), "a trace: nothing drawn");
            Assert.AreEqual(PrecipKind.None, Precipitation.Kind(W(0f, -5f)));
        }

        [Test]
        public void IntensityGrowsWithTheRateAndSnowCountsMorePerMillimetre()
        {
            float light = Precipitation.Intensity(PrecipKind.Rain, 0.3f), mid = Precipitation.Intensity(PrecipKind.Rain, 2f), heavy = Precipitation.Intensity(PrecipKind.Rain, 10f);
            Assert.That(light, Is.InRange(0.05f, 0.2f));
            Assert.Less(light, mid); Assert.Less(mid, heavy);
            Assert.AreEqual(1f, heavy, 1e-4);
            Assert.AreEqual(1f, Precipitation.Intensity(PrecipKind.Rain, 50f), 1e-4, "clamped");
            Assert.Greater(Precipitation.Intensity(PrecipKind.Snow, 1f), Precipitation.Intensity(PrecipKind.Rain, 1f));
            Assert.AreEqual(0f, Precipitation.Intensity(PrecipKind.None, 5f));
        }

        [Test]
        public void SnowFallsSlowlyRainFastAndBothDriftDownwind()
        {
            var rain = W(3f, 8f); rain.WindMs = 10f; rain.WindFromDeg = 270f;   // a westerly: drops blown east
            var l = Precipitation.Look(rain);
            Assert.That(l.FallMs, Is.InRange(6f, 9f));
            Assert.Greater(l.Drift.x, 7f); Assert.AreEqual(0f, l.Drift.y, 1e-3);
            var snow = Precipitation.Look(W(1f, -4f));
            Assert.Less(snow.FallMs, 2f);
            Assert.AreEqual(PrecipKind.None, Precipitation.Look(W(0f, 8f)).Kind);
        }

        [Test]
        public void DryWeatherAddsNoFogAndHeavySnowAddsTheMost()
        {
            Assert.AreEqual(0f, Precipitation.FogThickening(WeatherChoice.Preset(WeatherMode.Clear)));
            Assert.AreEqual(0f, Precipitation.FogThickening(WeatherChoice.Preset(WeatherMode.Overcast)));
            float rain = Precipitation.FogThickening(W(10f, 8f)), snow = Precipitation.FogThickening(W(3f, -4f));
            Assert.Greater(rain, 0.5f); Assert.Greater(snow, rain * 2f);
        }

        [Test]
        public void TheRainAndSnowChoicesFallUnderAClosedDeck()
        {
            var r = WeatherChoice.Preset(WeatherMode.Rain);
            Assert.AreEqual(PrecipKind.Rain, Precipitation.Kind(r));
            Assert.Greater(r.Cloud, 0.95f);
            var s = WeatherChoice.Preset(WeatherMode.Snow);
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(s));
            Assert.LessOrEqual(s.TempC, 0f, "the road's fresh-snow rule reads the temperature");
            Assert.AreEqual(WeatherMode.Rain, WeatherChoice.Pick("?a=61.1,10.4&w=rain", "clear"));
            Assert.AreEqual(WeatherMode.Snow, WeatherChoice.Parse("snowy"));
            Assert.AreEqual("?w=snow", WeatherChoice.Apply(null, WeatherMode.Snow));
            Assert.AreEqual("RAIN", WeatherChoice.Name(WeatherMode.Rain));
            Assert.AreEqual(r.PrecipMmH, WeatherChoice.Resolve(WeatherMode.Rain, null, DateTime.UtcNow, 61).PrecipMmH, "a chosen sky wins over LIVE's forecast");
        }

        [Test]
        public void TheDebugLinkForcesAKindAndRate()
        {
            Assert.AreEqual((PrecipKind.Sleet, 1f), Precipitation.FromQuery("?a=61.1,10.4&precip=sleet"));
            Assert.AreEqual((PrecipKind.Rain, 8f), Precipitation.FromQuery("?precip=rain,8"));
            Assert.AreEqual((PrecipKind.Snow, 0.3f), Precipitation.FromQuery("precip=snow%2C0.3"));
            Assert.IsNull(Precipitation.FromQuery("?precip=hail"));
            Assert.IsNull(Precipitation.FromQuery("?w=rain"));
            var f = Precipitation.Force(WeatherChoice.Preset(WeatherMode.Clear), PrecipKind.Snow, 2f);
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(f));
            Assert.Greater(f.Low, 0.9f, "falling snow comes from a closed deck");
            var warm = W(0f, 12f);
            Assert.AreEqual(1f, Precipitation.Force(warm, PrecipKind.Sleet, 1f).TempC, "a temperature that contradicts the kind is set to fit it");
            Assert.AreEqual(12f, Precipitation.Force(warm, PrecipKind.Rain, 1f).TempC, "one that fits is kept");
        }

        [Test]
        public void MetSymbolsAreReadFromARealAnswerAndKeptInTheCache()
        {
            string text = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Weather/met_complete_lillehammer_20261208.json"));
            var f = MetForecast.Parse(text);
            var at5 = f.At(new DateTime(2026, 12, 9, 5, 0, 0, DateTimeKind.Utc)).Value;   // lightsnow, 0.2 mm/h, -1.8 °C
            Assert.AreEqual(PrecipKind.Snow, at5.Phase);
            Assert.AreEqual(PrecipKind.Snow, Precipitation.Kind(at5));
            Assert.AreEqual(PrecipKind.None, f.Steps[0].Weather.Phase, "cloudy");
            var g = MetForecast.Parse(MetForecast.ToJson(f));
            for (int i = 0; i < f.Steps.Count; i++) Assert.AreEqual(f.Steps[i].Weather.Phase, g.Steps[i].Weather.Phase, $"step {i}");
            var rain = MetForecast.Parse("{\"properties\":{\"timeseries\":[{\"time\":\"2026-12-09T00:00:00Z\",\"data\":{\"instant\":{\"details\":{\"cloud_area_fraction\":100,\"air_temperature\":-1}},\"next_6_hours\":{\"summary\":{\"symbol_code\":\"heavyrain\"},\"details\":{\"precipitation_amount\":12}}}}]}}");
            Assert.AreEqual(PrecipKind.Rain, Precipitation.Kind(rain.Steps[0].Weather), "the 6-hour symbol when there is no hourly one; the symbol beats -1 °C");
            Assert.AreEqual(2f, rain.Steps[0].Weather.PrecipMmH, 1e-4);
        }
    }
}
