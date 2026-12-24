using System;
using System.Globalization;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>What falls: nothing, rain, sleet (wet snow and rain together) or snow.</summary>
    public enum PrecipKind : byte { None, Rain, Sleet, Snow }

    /// <summary>The falling precipitation of a moment (<see cref="Precipitation.Look"/>), drawn by Presentation/PrecipitationView.</summary>
    public struct PrecipLook
    {
        public PrecipKind Kind;
        /// <summary>0 (none) … 1 (a downpour, ~10 mm/h of rain or ~3 mm/h of snow as water).</summary>
        public float Intensity;
        /// <summary>Fall speed (m/s, down).</summary>
        public float FallMs;
        /// <summary>Horizontal drift (m/s) towards UTM east (x) and north (y): the wind blows the drops downwind.</summary>
        public Vector2 Drift;
    }

    /// <summary>
    /// Rain, sleet and snow from the weather (tasks/plan_20261215_precipitation.md), pure and tested. The kind comes from the
    /// MET <c>symbol_code</c> when it names one (<see cref="KindOfSymbol"/>), otherwise from the temperature; the amount is
    /// the forecast's mm/h. Also the debug link <c>&amp;precip=rain|sleet|snow[,mm/h]</c> (<see cref="Force"/>).
    /// </summary>
    public static class Precipitation
    {
        /// <summary>Less than this (mm/h) falls as nothing visible.</summary>
        public const float MinMmH = 0.05f;

        /// <summary>The kind a MET symbol names (rain, lightrain, heavyrainshowers_day, sleet…, snow…, …andthunder); None when it names none.</summary>
        public static PrecipKind KindOfSymbol(string symbol)
        {
            if (string.IsNullOrEmpty(symbol)) return PrecipKind.None;
            symbol = symbol.ToLowerInvariant();
            if (symbol.Contains("sleet")) return PrecipKind.Sleet;
            if (symbol.Contains("snow")) return PrecipKind.Snow;
            if (symbol.Contains("rain")) return PrecipKind.Rain;
            return PrecipKind.None;
        }

        /// <summary>The symbol written back to the cached forecast (MET's own words).</summary>
        public static string Symbol(PrecipKind k) => k switch { PrecipKind.Rain => "rain", PrecipKind.Sleet => "sleet", PrecipKind.Snow => "snow", _ => null };

        /// <summary>
        /// What falls: nothing under <see cref="MinMmH"/>; the symbol's kind when it gave one; else by the air temperature (snow at
        /// ≤ 0.5 °C, sleet under 2 °C, rain above; unknown temperature: rain).
        /// </summary>
        public static PrecipKind Kind(in WeatherState w)
        {
            if (!(w.PrecipMmH >= MinMmH)) return PrecipKind.None;
            if (w.Phase != PrecipKind.None) return w.Phase;
            if (float.IsNaN(w.TempC)) return PrecipKind.Rain;
            return w.TempC <= 0.5f ? PrecipKind.Snow : w.TempC < 2f ? PrecipKind.Sleet : PrecipKind.Rain;
        }

        /// <summary>0..1 from mm/h, logarithmic (0.3 mm/h ≈ 0.11, 1 ≈ 0.29, 3 ≈ 0.58, 10 = 1); snow counts ~3.3× per mm of water.</summary>
        public static float Intensity(PrecipKind k, float mmH)
        {
            if (k == PrecipKind.None || !(mmH > 0f)) return 0f;
            float m = k == PrecipKind.Snow ? mmH * 3.3f : k == PrecipKind.Sleet ? mmH * 1.8f : mmH;
            return Mathf.Clamp01(Mathf.Log(1f + m) / Mathf.Log(11f));
        }

        public static PrecipLook Look(in WeatherState w)
        {
            var k = Kind(w);
            var l = new PrecipLook { Kind = k, Intensity = Intensity(k, w.PrecipMmH) };
            if (k == PrecipKind.None) return l;
            l.FallMs = k == PrecipKind.Rain ? Mathf.Lerp(6f, 9f, l.Intensity) : k == PrecipKind.Sleet ? 3.5f : 1.1f;
            float wind = float.IsNaN(w.WindMs) ? 0f : Mathf.Min(w.WindMs, 20f) * (k == PrecipKind.Rain ? 0.8f : 1f);
            float to = (w.WindFromDeg + 180f) * Mathf.Deg2Rad;
            l.Drift = new Vector2(Mathf.Sin(to), Mathf.Cos(to)) * wind;
            return l;
        }

        /// <summary>
        /// Extra fog density (added to the 1 of the clear air, SceneLook.FogDensityScale): up to +1.2 in a downpour, +2 in heavy
        /// sleet, +4 in heavy snow (visibility under a kilometre); 0 when nothing falls, so a dry look is unchanged.
        /// </summary>
        public static float FogThickening(in WeatherState w)
        {
            var k = Kind(w);
            float i = Intensity(k, w.PrecipMmH);
            return k switch { PrecipKind.Rain => 1.2f * i, PrecipKind.Sleet => 2f * i, PrecipKind.Snow => 4f * i, _ => 0f };
        }

        /// <summary>The debug link's <c>&amp;precip=rain|sleet|snow[,mm/h]</c> (default mm/h 2 for rain, 1 for sleet and snow), or null.</summary>
        public static (PrecipKind kind, float mmH)? FromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("precip=", StringComparison.Ordinal)) continue;
                var v = Uri.UnescapeDataString(part.Substring(7)).Split(',');
                var k = KindOfSymbol(v[0]);
                if (k == PrecipKind.None) return null;
                float mm = k == PrecipKind.Rain ? 2f : 1f;
                if (v.Length > 1 && float.TryParse(v[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && f > 0f && f <= 500f) mm = f;
                return (k, mm);
            }
            return null;
        }

        /// <summary>The weather at a waterfall's foot: <paramref name="spray"/> 0 … 1 adds up to 5 mm/h of drops to what falls (nothing in frost).</summary>
        public static WeatherState WithSpray(WeatherState w, float spray)
        {
            if (!(spray > 0.02f) || w.TempC < 0f) return w;
            if (Kind(w) == PrecipKind.None) { w.Phase = PrecipKind.Rain; w.PrecipMmH = 0f; if (!(w.TempC >= 2f)) w.TempC = 8f; }
            w.PrecipMmH += 5f * spray * spray;
            return w;
        }

        /// <summary>
        /// The weather with this precipitation falling: the kind and amount, a closed low deck, near-saturated air when the
        /// humidity is unknown, and a temperature that fits the kind when it is unknown or contradicts it.
        /// </summary>
        public static WeatherState Force(WeatherState w, PrecipKind kind, float mmH)
        {
            w.Phase = kind;
            w.PrecipMmH = mmH;
            w.Low = Mathf.Max(w.Low, 0.97f);
            w.Mid = Mathf.Max(w.Mid, 0.6f);
            w.Cloud = 1f - (1f - w.Low) * (1f - w.Mid) * (1f - w.High);
            if (float.IsNaN(w.Humidity)) w.Humidity = 0.95f;
            if (kind == PrecipKind.Snow && !(w.TempC <= 0.5f)) w.TempC = -3f;
            if (kind == PrecipKind.Sleet && !(w.TempC > 0.5f && w.TempC < 2f)) w.TempC = 1f;
            if (kind == PrecipKind.Rain && !(w.TempC >= 2f)) w.TempC = 8f;
            return w;
        }
    }
}
