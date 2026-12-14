using System;
using System.Globalization;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// How much ground fog the weather allows now (tasks/ground_fog_20261211.md): <see cref="Land"/> for radiation fog over bogs,
    /// fields and valley floors (and lakes), <see cref="Water"/> for open water (the land's fog, or steam fog / frost smoke when
    /// the water is much warmer than the air). The factors are kept for the debug window.
    /// </summary>
    public struct GroundFogState
    {
        public float Land, Water;
        /// <summary>Wind (calm 1 … strong 0), rain (dry 1), humidity, clear sky, time of day (night → dawn 1, burnt off 0), season, steam over water.</summary>
        public float Calm, Dry, Humid, Clear, Time, Season, Steam;
        /// <summary>Did fog form this night (<see cref="GroundFog.Formed"/>, seeded by the date and the place: 0 most nights, 0.5..1 on a
        /// foggy one); 1 where not asked (the physics alone).</summary>
        public float Formed;
        /// <summary>How far from the camera the fog is drawn (m) and its opacity cap (<see cref="GroundFog.ReachM"/>, <see cref="GroundFog.MaxAlpha"/>).</summary>
        public float ReachM, MaxAlpha;
        /// <summary>A link's <c>&amp;fog=</c> set both amounts.</summary>
        public bool Forced;

        public float Max => Mathf.Max(Land, Water);
    }

    /// <summary>
    /// The ground-fog weather rule (pure, tested): thin radiation fog forms on calm, humid, clear nights, is thickest around
    /// sunrise and burns off as the sun climbs (sun over ~18°); it is commonest in late summer and autumn. Over open water,
    /// steam fog forms when the air is 6–14 °C colder than the water (autumn evenings and mornings, frost smoke in a cold
    /// winter). Rain, wind over ~4 m/s (steam: ~6 m/s) and overcast low cloud stop it. The air temperature and humidity come
    /// from the MET Norway forecast on LIVE; without them a climate guess for the date and hour is used.
    /// </summary>
    public static class GroundFog
    {
        /// <summary>Local mean solar time in hours 0..24 (12 = the sun in the south, ±15 min from the equation of time).</summary>
        public static float SolarHour(DateTime utc, double lonDeg)
        {
            double h = utc.TimeOfDay.TotalHours + lonDeg / 15.0;
            return (float)(h - Math.Floor(h / 24.0) * 24.0);
        }

        /// <summary>
        /// A climate guess of the air temperature (°C) for southern inland Norway (Lillehammer-like: about -8 °C in January and
        /// 15 °C in July as daily means), 0.5 °C colder per degree north, coldest around 03 and warmest around 15 solar time.
        /// </summary>
        public static float ClimateTempC(int dayOfYear, float solarHour, double latDeg)
        {
            float year = Mathf.Cos(2f * Mathf.PI * (dayOfYear - 20) / 365.25f);   // 1 in late January
            float mean = 3.5f - 11.5f * year - 0.5f * ((float)latDeg - 61f);
            float amp = 3.5f - 1.5f * year;                                        // 5 °C in summer, 2 °C in winter
            return mean + amp * Mathf.Cos(2f * Mathf.PI * (solarHour - 15f) / 24f);
        }

        /// <summary>The surface temperature of open water (°C): about 17 °C in mid-August, never under 4 °C (open water in winter).</summary>
        public static float WaterTempC(int dayOfYear) => 4f + 13f * Mathf.Max(0f, Mathf.Cos(2f * Mathf.PI * (dayOfYear - 222) / 365.25f));

        /// <summary>Night → dawn: 0 by day, rising from 16:30 to 21:00 solar time, 1 through the night until 10:00, gone by 13:00.</summary>
        public static float NightWeight(float solarHour)
        {
            if (solarHour >= 12f) return Smooth(16.5f, 21f, solarHour);
            return 1f - Smooth(10f, 13f, solarHour);
        }

        /// <summary>
        /// The amount at a moment and a place (what the game asks): the weather rule below, times whether fog formed this night at
        /// all (<see cref="Formed"/>: most calm clear mornings stay clear; MET's own fog forecast always counts), capped at
        /// <see cref="MaxAmount"/>, with the draw reach and the opacity cap for the sun's height.
        /// </summary>
        public static GroundFogState Amount(in WeatherState w, float sunAltDeg, DateTime utc, double latDeg, double lonDeg)
        {
            float solar = SolarHour(utc, lonDeg);
            var s = Amount(w, sunAltDeg, solar, OsloTime.ToLocal(utc).DayOfYear, latDeg);
            s.Formed = Formed(utc, latDeg, lonDeg, w.Humidity);
            float met = Mathf.Clamp01(w.Fog) * s.Calm * s.Dry;
            float land = Mathf.Max(s.Land * s.Formed, met);
            // Steam fog / frost smoke from a known forecast temperature is physics, not chance; from the climate guess it is one of the
            // night's chances like the land's fog.
            float steam = float.IsNaN(w.TempC) ? s.Steam * s.Formed : s.Steam;
            s.Land = Mathf.Min(land, MaxAmount);
            s.Water = Mathf.Min(Mathf.Max(land, steam), MaxAmount);
            s.ReachM = ReachM(sunAltDeg);
            s.MaxAlpha = MaxAlpha(sunAltDeg);
            return s;
        }

        /// <summary>The amount never goes over this (a thin layer the road and the far shore stay readable through).</summary>
        public const float MaxAmount = 0.85f;

        /// <summary>
        /// The chance that radiation fog forms on a given night when the weather allows it: about one night in three when the humidity is
        /// not known (the climate and the chosen skies), one in five in dry air up to two in three in near-saturated air (MET's
        /// relative humidity at dawn).
        /// </summary>
        public static float Chance(float humidity)
        {
            if (float.IsNaN(humidity) || humidity <= 0.01f) return 0.35f;
            return Mathf.Lerp(0.2f, 0.65f, Smooth(0.8f, 0.97f, humidity));
        }

        /// <summary>
        /// Whether fog formed this night, seeded (the same for everyone at a place and date, as a friends room sees it): 0 on a clear
        /// night, 0.5..1 (how thick) on a foggy one, with the odds of <see cref="Chance"/>. One draw per night (the evening and the
        /// following morning share it: the key is the solar date of the morning) and per ~55 km cell (0.5° of latitude, 1° of longitude).
        /// </summary>
        public static float Formed(DateTime utc, double latDeg, double lonDeg, float humidity)
        {
            float solar = SolarHour(utc, lonDeg);
            var day = utc.AddHours(solar - utc.TimeOfDay.TotalHours).Date;     // the solar date
            if (solar >= 12f) day = day.AddDays(1);                              // an evening belongs to the next morning
            ulong key = (ulong)(day.Year * 400 + day.DayOfYear);
            key = key * 1000003UL + (ulong)(long)Math.Floor(latDeg * 2.0 + 1000.0);
            key = key * 1000003UL + (ulong)(long)Math.Floor(lonDeg + 1000.0);
            var r = new RallyRandom(key * 0x9E3779B97F4A7C15UL + 0x5EEDF06UL);
            r.NextU64(); r.NextU64();
            float u = r.NextFloat(), thick = r.NextFloat();
            return u < Chance(humidity) ? Mathf.Lerp(0.5f, 1f, thick) : 0f;
        }

        /// <summary>How far from the camera the fog is drawn (m): 4 km at night and dawn, 1.5 km once the sun is up 12° (morning fog
        /// lingers in the hollows near the road, the far shore is clear).</summary>
        public static float ReachM(float sunAltDeg) => Mathf.Lerp(4000f, 1500f, Smooth(0f, 12f, sunAltDeg));

        /// <summary>The fog's opacity cap: 0.7 in the dark and at dawn, 0.45 in the sun (it is thinning then).</summary>
        public static float MaxAlpha(float sunAltDeg) => Mathf.Lerp(0.7f, 0.45f, Smooth(2f, 15f, sunAltDeg));

        /// <summary>The weather rule alone (the physics; <see cref="Formed"/> = 1, no caps): tests, and the amount before the night's chance.</summary>
        public static GroundFogState Amount(in WeatherState w, float sunAltDeg, float solarHour, int dayOfYear, double latDeg)
        {
            var s = new GroundFogState { Formed = 1f, ReachM = ReachM(sunAltDeg), MaxAlpha = MaxAlpha(sunAltDeg) };
            float wind = float.IsNaN(w.WindMs) ? 3f : w.WindMs;
            s.Calm = 1f - Smooth(1.5f, 4f, wind);
            s.Dry = 1f - Smooth(0.1f, 1f, w.PrecipMmH);
            bool knownRh = !float.IsNaN(w.Humidity) && w.Humidity > 0.01f;
            s.Humid = knownRh ? Smooth(0.7f, 0.95f, w.Humidity) : 0.8f;
            // Low cloud stops the ground cooling most, mid cloud less, cirrus hardly.
            float cover = 1f - (1f - w.Low) * (1f - 0.7f * w.Mid) * (1f - 0.2f * w.High);
            s.Clear = 1f - 0.85f * Smooth(0.35f, 0.95f, cover);
            s.Time = NightWeight(solarHour) * (1f - Smooth(5f, 18f, sunAltDeg));
            s.Season = 0.65f + 0.35f * Mathf.Cos(2f * Mathf.PI * (dayOfYear - 265) / 365.25f);   // late September 1, late March 0.3
            s.Land = s.Calm * s.Dry * s.Humid * s.Clear * s.Time * s.Season;
            s.Land = Mathf.Max(s.Land, w.Fog * s.Calm * s.Dry);   // MET's own fog forecast
            float air = float.IsNaN(w.TempC) ? ClimateTempC(dayOfYear, solarHour, latDeg) : w.TempC;
            float calmSteam = 1f - Smooth(2f, 6f, wind);
            // Steam fog thins as the sun climbs and is gone at midday (the far shore stays clear).
            s.Steam = Smooth(6f, 14f, WaterTempC(dayOfYear) - air) * calmSteam * s.Dry * (1f - Smooth(8f, 25f, sunAltDeg));
            s.Water = Mathf.Max(s.Land, s.Steam);
            return s;
        }

        /// <summary>A link's <c>&amp;fog=</c> (debug, screenshots): <c>fog=1</c>, <c>fog=0.4</c>, <c>fog=on</c> (1), <c>fog=off</c> (0); null when absent.</summary>
        public static float? ForcedByQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("fog=", StringComparison.Ordinal)) continue;
                string v = Uri.UnescapeDataString(part.Substring(4)).Trim().ToLowerInvariant();
                if (v == "on") return 1f;
                if (v == "off") return 0f;
                if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && !float.IsNaN(f)) return Mathf.Clamp01(f);
                return null;
            }
            return null;
        }

        /// <summary>The forced state: both amounts at <paramref name="amount"/>.</summary>
        public static GroundFogState Force(float amount) => new GroundFogState { Land = amount, Water = amount, Forced = true, Formed = 1f, ReachM = 6000f, MaxAlpha = 0.8f };

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
