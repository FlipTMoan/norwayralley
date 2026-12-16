using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>Where the weather of the scene comes from: the MET Norway forecast, the season's climate, or the player's choice.</summary>
    public enum WeatherSource : byte { Climate, Forecast, Chosen }

    /// <summary>
    /// The weather at one moment (plan_20261209_seasons_daylight_weather §4.4): cloud cover in total and by layer, fog,
    /// precipitation, temperature and wind. Fractions are 0..1 (MET gives per cent). Precipitation is drawn as falling rain, sleet
    /// or snow (Core/Precipitation, Presentation/PrecipitationView); the temperature is NaN where unknown (climate, presets).
    /// </summary>
    public struct WeatherState
    {
        public float Cloud, Low, Mid, High, Fog;
        /// <summary>Precipitation in mm per hour (MET next_1_hours, or next_6_hours / 6); drawn by Presentation/PrecipitationView.</summary>
        public float PrecipMmH;
        /// <summary>What the forecast's symbol says falls (MET symbol_code: rain, sleet, snow); None: the temperature decides (<see cref="Precipitation.Kind"/>).</summary>
        public PrecipKind Phase;
        public float TempC;
        /// <summary>Relative humidity 0..1 at 2 m (MET relative_humidity); NaN where unknown (climate, presets). Read by Core/GroundFog.</summary>
        public float Humidity;
        public float WindMs, WindFromDeg;
        public WeatherSource Source;

        /// <summary>Total cover in eighths of the sky (oktas), as weather reports give it.</summary>
        public int Oktas => Mathf.Clamp(Mathf.RoundToInt(Cloud * 8f), 0, 8);

        /// <summary>A sky from its layers; the total is the random overlap of the three.</summary>
        public static WeatherState Layers(float low, float mid, float high, float fog, WeatherSource source, float windMs = 3f, float windFrom = 240f)
            => new WeatherState
            {
                Low = low, Mid = mid, High = high, Fog = fog, Cloud = 1f - (1f - low) * (1f - mid) * (1f - high),
                TempC = float.NaN, Humidity = float.NaN, WindMs = windMs, WindFromDeg = windFrom, Source = source,
            };

        public static WeatherState Lerp(in WeatherState a, in WeatherState b, float t)
        {
            t = Mathf.Clamp01(t);
            return new WeatherState
            {
                Cloud = Mathf.Lerp(a.Cloud, b.Cloud, t), Low = Mathf.Lerp(a.Low, b.Low, t), Mid = Mathf.Lerp(a.Mid, b.Mid, t),
                High = Mathf.Lerp(a.High, b.High, t), Fog = Mathf.Lerp(a.Fog, b.Fog, t), PrecipMmH = Mathf.Lerp(a.PrecipMmH, b.PrecipMmH, t),
                TempC = float.IsNaN(a.TempC) ? b.TempC : float.IsNaN(b.TempC) ? a.TempC : Mathf.Lerp(a.TempC, b.TempC, t),
                Humidity = float.IsNaN(a.Humidity) ? b.Humidity : float.IsNaN(b.Humidity) ? a.Humidity : Mathf.Lerp(a.Humidity, b.Humidity, t),
                WindMs = Mathf.Lerp(a.WindMs, b.WindMs, t), WindFromDeg = Mathf.Repeat(Mathf.LerpAngle(a.WindFromDeg, b.WindFromDeg, t), 360f),
                Source = t < 0.5f ? a.Source : b.Source, Phase = t < 0.5f ? a.Phase : b.Phase,
            };
        }
    }

    /// <summary>One step of a forecast: the weather at a UTC moment.</summary>
    public readonly struct ForecastStep
    {
        public readonly DateTime Utc;
        public readonly WeatherState Weather;
        public ForecastStep(DateTime utc, WeatherState weather) { Utc = utc; Weather = weather; }
    }

    /// <summary>
    /// A point forecast (MET Norway Locationforecast: hourly for ~2.5 days, then 6-hourly to ~10 days), steps in time order.
    /// <see cref="At"/> interpolates linearly between the two steps around a moment; outside the forecast it gives null.
    /// </summary>
    public sealed class Forecast
    {
        /// <summary>A moment this much before the first step still takes the first step (the first step is the current hour).</summary>
        public static readonly TimeSpan Lead = TimeSpan.FromHours(1);

        public readonly List<ForecastStep> Steps = new List<ForecastStep>();
        public DateTime First => Steps.Count > 0 ? Steps[0].Utc : DateTime.MaxValue;
        public DateTime Last => Steps.Count > 0 ? Steps[Steps.Count - 1].Utc : DateTime.MinValue;

        public bool Covers(DateTime utc) => Steps.Count > 0 && utc >= First - Lead && utc <= Last;

        public WeatherState? At(DateTime utc)
        {
            if (!Covers(utc)) return null;
            if (utc <= First) return Steps[0].Weather;
            for (int i = 1; i < Steps.Count; i++)
            {
                if (utc > Steps[i].Utc) continue;
                var a = Steps[i - 1]; var b = Steps[i];
                double span = (b.Utc - a.Utc).TotalSeconds;
                float t = span > 0 ? (float)((utc - a.Utc).TotalSeconds / span) : 1f;
                return WeatherState.Lerp(a.Weather, b.Weather, t);
            }
            return Steps[Steps.Count - 1].Weather;
        }
    }

    /// <summary>The WEATHER setting: the live forecast, or a fixed sky the player picks.</summary>
    public enum WeatherMode : byte { Live, Clear, Few, Partly, Overcast, Fog, Rain, Snow }

    /// <summary>Where the live forecast stands (for the settings row and the log).</summary>
    public enum ForecastStatus : byte { None, Loading, Ready, Failed }

    /// <summary>
    /// The WEATHER choice (SETTINGS → TIME &amp; WEATHER, share link <c>&amp;w=</c>, localStorage <c>rally.weather</c>) and the weather
    /// it means (plan D2): the player's choice always wins; LIVE takes the MET forecast when the scene's time is inside it, else
    /// the season's climate (a typical dry sky for the date). Pure, so the precedence is tested.
    /// </summary>
    public static class WeatherChoice
    {
        /// <summary>The live forecast is asked for when the scene's time lies from this long ago …</summary>
        public static readonly TimeSpan PastWindow = TimeSpan.FromHours(2);
        /// <summary>… to this far ahead (Locationforecast reaches ~10 days).</summary>
        public static readonly TimeSpan AheadWindow = TimeSpan.FromDays(10);

        public static string Name(WeatherMode m) => m switch
        {
            WeatherMode.Clear => "CLEAR",
            WeatherMode.Few => "FEW CLOUDS",
            WeatherMode.Partly => "PARTLY CLOUDY",
            WeatherMode.Overcast => "OVERCAST",
            WeatherMode.Fog => "FOG",
            WeatherMode.Rain => "RAIN",
            WeatherMode.Snow => "SNOW",
            _ => "LIVE",
        };

        /// <summary>The share-link / stored value: live, clear, few, partly, overcast, fog, rain, snow.</summary>
        public static string ToQuery(WeatherMode m) => m.ToString().ToLowerInvariant();

        /// <summary>A link or stored value (also "partlycloudy", "partly-cloudy", "cloudy", "sun", "fair"), or null.</summary>
        public static WeatherMode? Parse(string text)
        {
            switch (text?.Trim().ToLowerInvariant().Replace("-", "").Replace("_", "").Replace(" ", ""))
            {
                case "live": case "forecast": case "real": return WeatherMode.Live;
                case "clear": case "clearsky": case "sun": case "sunny": return WeatherMode.Clear;
                case "few": case "fewclouds": case "fair": return WeatherMode.Few;
                case "partly": case "partlycloudy": return WeatherMode.Partly;
                case "overcast": case "cloudy": return WeatherMode.Overcast;
                case "fog": case "foggy": return WeatherMode.Fog;
                case "rain": case "rainy": return WeatherMode.Rain;
                case "snow": case "snowy": case "snowfall": return WeatherMode.Snow;
                default: return null;
            }
        }

        /// <summary>The share-link <c>w</c> parameter of a query string, or null.</summary>
        public static WeatherMode? FromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.StartsWith("w=", StringComparison.Ordinal)) return Parse(Uri.UnescapeDataString(part.Substring(2)));
            return null;
        }

        /// <summary>The query with its <c>w</c> parameter set (removed for LIVE, the default).</summary>
        public static string Apply(string query, WeatherMode m)
        {
            query ??= "";
            var parts = new List<string>();
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.Length > 0 && !part.StartsWith("w=", StringComparison.Ordinal)) parts.Add(part);
            if (m != WeatherMode.Live) parts.Add("w=" + ToQuery(m));
            return parts.Count == 0 ? "" : "?" + string.Join("&", parts);
        }

        /// <summary>A link's choice wins over the saved one; neither: LIVE.</summary>
        public static WeatherMode Pick(string query, string saved) => FromQuery(query) ?? Parse(saved) ?? WeatherMode.Live;

        /// <summary>The next value on the WEATHER button (dir ±1): LIVE → CLEAR → FEW CLOUDS → PARTLY CLOUDY → OVERCAST → FOG → RAIN → SNOW → LIVE.</summary>
        public static WeatherMode Next(WeatherMode m, int dir = 1)
        {
            int n = (int)WeatherMode.Snow + 1;
            return (WeatherMode)((((int)m + dir) % n + n) % n);
        }

        /// <summary>Whether the live forecast is worth asking for: LIVE and the scene's time within the forecast's reach of now.</summary>
        public static bool WantsForecast(WeatherMode m, DateTime sceneUtc, DateTime nowUtc)
            => m == WeatherMode.Live && sceneUtc >= nowUtc - PastWindow && sceneUtc <= nowUtc + AheadWindow;

        /// <summary>The fixed sky of a choice (LIVE gives the clear sky; use <see cref="Resolve"/>).</summary>
        public static WeatherState Preset(WeatherMode m) => m switch
        {
            WeatherMode.Few => WeatherState.Layers(0.15f, 0f, 0.10f, 0f, WeatherSource.Chosen),
            WeatherMode.Partly => WeatherState.Layers(0.30f, 0.10f, 0.25f, 0f, WeatherSource.Chosen),
            WeatherMode.Overcast => WeatherState.Layers(0.97f, 0.70f, 0.30f, 0f, WeatherSource.Chosen, 4f),
            WeatherMode.Fog => WeatherState.Layers(1f, 0.30f, 0f, 1f, WeatherSource.Chosen, 1f),
            // Moderate rain (2.5 mm/h) and moderate snow (1.2 mm/h water, ~1.5 cm/h) under a closed deck, a breeze from the south-west.
            WeatherMode.Rain => Precipitation.Force(WeatherState.Layers(0.97f, 0.70f, 0.30f, 0f, WeatherSource.Chosen, 5f), PrecipKind.Rain, 2.5f),
            WeatherMode.Snow => Precipitation.Force(WeatherState.Layers(0.97f, 0.70f, 0.30f, 0f, WeatherSource.Chosen, 3f), PrecipKind.Snow, 1.2f),
            _ => WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen, 2f),
        };

        /// <summary>
        /// The weather of the scene: a chosen sky always wins; LIVE takes the forecast at the scene's time when it covers it,
        /// otherwise the season's climate at the place (plan D2).
        /// </summary>
        public static WeatherState Resolve(WeatherMode m, Forecast forecast, DateTime utc, double lat)
        {
            if (m != WeatherMode.Live) return Preset(m);
            var f = forecast?.At(utc);
            if (f != null) return f.Value;
            return SeasonClimate.At(utc, lat);
        }

        /// <summary>The settings row: "LIVE · 7/8 CLOUD, -2 °C", "LIVE · SEASON CLIMATE (no forecast for this date)", "OVERCAST".</summary>
        public static string Summary(WeatherMode m, ForecastStatus status, in WeatherState w)
        {
            if (m != WeatherMode.Live) return Name(m);
            if (w.Source == WeatherSource.Forecast)
            {
                var s = string.Format(CultureInfo.InvariantCulture, "LIVE · {0}/8 CLOUD", w.Oktas);
                if (!float.IsNaN(w.TempC)) s += string.Format(CultureInfo.InvariantCulture, ", {0:0} °C", w.TempC);
                if (w.Fog >= 0.25f) s += ", FOG";
                var k = Precipitation.Kind(w);
                if (k != PrecipKind.None) s += string.Format(CultureInfo.InvariantCulture, ", {0} {1:0.0} MM/H", k.ToString().ToUpperInvariant(), w.PrecipMmH);
                return s;
            }
            return status switch
            {
                ForecastStatus.Loading => "LIVE · FORECAST LOADING (season climate meanwhile)",
                ForecastStatus.Failed => "LIVE · NO FORECAST (offline?) · SEASON CLIMATE",
                _ => "LIVE · SEASON CLIMATE (no forecast for this time)",
            };
        }
    }

    /// <summary>
    /// A typical dry sky for the date (the LIVE weather outside the forecast, plan D2): fair-weather cumulus and some cirrus in
    /// summer, a greyer lower deck in winter, a little more cloud in the north; no fog, no rain, temperature unknown. Pure and
    /// deterministic (the same date gives the same sky), a "typical day" rather than the climatological mean, which in Norway is
    /// 6/8 cloud most of the year.
    /// </summary>
    public static class SeasonClimate
    {
        public static WeatherState At(DateTime utc, double lat)
        {
            // 1 in late January, 0 in late July.
            float winter = 0.5f + 0.5f * Mathf.Cos(2f * Mathf.PI * (utc.DayOfYear - 20) / 365.25f);
            float north = Mathf.Clamp01(((float)lat - 60f) / 10f);
            float low = Mathf.Lerp(0.25f, 0.45f, winter) + 0.08f * north;
            float mid = Mathf.Lerp(0.08f, 0.25f, winter);
            float high = Mathf.Lerp(0.20f, 0.15f, winter);
            return WeatherState.Layers(low, mid, high, 0f, WeatherSource.Climate, 3f, 225f);
        }
    }
}
