using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Core
{
    /// <summary>The scene's wind where no forecast gives one (tasks/plan_20261223_wind_and_trout.md, owner 2026-12-23).</summary>
    public class WindModelTests
    {
        static readonly WindPlace Valley = new WindPlace { Lat = 61.6, Lon = 9.7, Height = 300f };        // Gudbrandsdalen
        static readonly WindPlace Coast = new WindPlace { Lat = 62.0, Lon = 5.2, Height = 5f, Coast = 1f };   // Stad
        static readonly WindPlace Fell = new WindPlace { Lat = 61.5, Lon = 8.8, Height = 1400f, Fell = 1f };  // Valdresflye

        static float At(WeatherMode m, WindPlace p, DateTime utc, out float from)
        {
            var w = WeatherChoice.Preset(m);
            WindModel.Apply(ref w, WindMode.Auto, p, utc);
            from = w.WindFromDeg;
            return w.WindMs;
        }

        /// <summary>Mean and calm share (under 1 m/s) over the days of a month at some UTC hours.</summary>
        static (double mean, double calm, double max) Stats(WeatherMode m, WindPlace p, int month, params int[] hours)
        {
            double sum = 0, max = 0; int n = 0, calm = 0;
            for (int y = 2025; y < 2029; y++)
                for (int d = 1; d <= 28; d++)
                    foreach (int h in hours)
                    {
                        float ms = At(m, p, new DateTime(y, month, d, h, 20, 0, DateTimeKind.Utc), out float from);
                        Assert.That(from, Is.InRange(0f, 360f)); Assert.GreaterOrEqual(ms, 0f);
                        sum += ms; n++; if (ms < 1f) calm++; max = Math.Max(max, ms);
                    }
            return (sum / n, calm / (double)n, max);
        }

        [Test]
        public void CalmNightsAndMorningsAThermalAfternoon()
        {
            var night = Stats(WeatherMode.Clear, Valley, 7, 0, 1, 2, 3, 4);
            var noon = Stats(WeatherMode.Clear, Valley, 7, 12, 13, 14, 15);
            TestContext.WriteLine($"valley, clear July: night {night.mean:0.0} m/s, calm {night.calm:P0}; afternoon {noon.mean:0.0}, calm {noon.calm:P0}, max {noon.max:0.0}");
            Assert.Greater(night.calm, 0.5, "most clear summer nights are calm in a valley");
            Assert.Greater(noon.mean, 2.5); Assert.Less(noon.mean, 6.5);
            Assert.Less(noon.calm, 0.1);
        }

        [Test]
        public void MoreOnTheCoastAndTheFellMoreInRainHardlyAnyInFog()
        {
            var valley = Stats(WeatherMode.Overcast, Valley, 10, 0, 6, 12, 18);
            var coast = Stats(WeatherMode.Overcast, Coast, 10, 0, 6, 12, 18);
            var fell = Stats(WeatherMode.Overcast, Fell, 10, 0, 6, 12, 18);
            var rain = Stats(WeatherMode.Rain, Valley, 10, 0, 6, 12, 18);
            var fog = Stats(WeatherMode.Fog, Coast, 10, 0, 6, 12, 18);
            var clearCoast = Stats(WeatherMode.Clear, Coast, 7, 0, 6, 12, 18);
            TestContext.WriteLine($"overcast October: valley {valley.mean:0.0} (max {valley.max:0.0}), coast {coast.mean:0.0} (max {coast.max:0.0}), fell {fell.mean:0.0} (max {fell.max:0.0}); rain in the valley {rain.mean:0.0}; fog on the coast {fog.mean:0.0}; clear July coast {clearCoast.mean:0.0}, calm {clearCoast.calm:P0}");
            Assert.Greater(coast.mean, valley.mean * 1.5); Assert.Greater(fell.mean, valley.mean * 1.5);
            Assert.Greater(rain.mean, valley.mean + 1);
            Assert.LessOrEqual(fog.max, WindModel.FogMaxMs + 1e-3);
            Assert.Greater(coast.max, 9, "it blows on the coast at times"); Assert.LessOrEqual(coast.max, 16.01);
        }

        [Test]
        public void ItChangesSmoothlyAndIsTheSameForEveryone()
        {
            var t = new DateTime(2026, 7, 15, 0, 0, 0, DateTimeKind.Utc);
            float last = At(WeatherMode.Partly, Coast, t, out float lastFrom);
            for (int i = 1; i < 24 * 60; i++)
            {
                float ms = At(WeatherMode.Partly, Coast, t.AddMinutes(i), out float from);
                Assert.Less(Math.Abs(ms - last), 0.15f, "no jump within a minute, at " + i);
                if (ms > 1f && last > 1f) Assert.Less(Math.Abs(UnityEngine.Mathf.DeltaAngle(from, lastFrom)), 4f);
                last = ms; lastFrom = from;
            }
            var near = Valley; near.Lat += 0.005; near.Lon += 0.01;   // friends ~700 m apart
            Assert.AreEqual(At(WeatherMode.Clear, Valley, t.AddHours(13), out _), At(WeatherMode.Clear, near, t.AddHours(13), out _), 0.4f);
        }

        [Test]
        public void LullsAndGustsOverMinutes()
        {
            var t = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);
            float lo = 9, hi = 0, last = WindModel.Lull(t); double sum = 0;
            for (int s = 0; s < 3600; s++)
            {
                float f = WindModel.Lull(t.AddSeconds(s));
                lo = Math.Min(lo, f); hi = Math.Max(hi, f); sum += f;
                Assert.Less(Math.Abs(f - last), 0.04f); last = f;
            }
            Assert.Less(lo, 0.65f); Assert.Greater(hi, 1.35f); Assert.AreEqual(1.0, sum / 3600, 0.15);
        }

        [Test]
        public void TheForecastsWindStaysAndAChoiceWins()
        {
            var t = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);
            var met = new WeatherState { WindMs = 7.3f, WindFromDeg = 310f, Source = WeatherSource.Forecast };
            var w = met; WindModel.Apply(ref w, WindMode.Auto, Valley, t);
            Assert.AreEqual(7.3f, w.WindMs); Assert.AreEqual(310f, w.WindFromDeg);
            w = met; WindModel.Apply(ref w, WindMode.Calm, Valley, t);
            Assert.Less(w.WindMs * 1.6f, 0.5f, "calm in every gust"); Assert.AreEqual(310f, w.WindFromDeg);
            w = WeatherChoice.Preset(WeatherMode.Clear); WindModel.Apply(ref w, WindMode.Strong, Valley, t);
            Assert.AreEqual(12f, w.WindMs);
            var seen = new HashSet<WindMode>(); var m = WindMode.Auto;
            for (int i = 0; i < 4; i++) { Assert.AreEqual(m, WindChoice.Parse(WindChoice.ToQuery(m))); seen.Add(m); m = WindChoice.Next(m); }
            Assert.AreEqual(4, seen.Count); Assert.AreEqual(WindMode.Auto, m); Assert.AreEqual(WindMode.Strong, WindChoice.Next(WindMode.Auto, -1));
            Assert.IsNull(WindChoice.Parse("windy"));
        }
    }
}
