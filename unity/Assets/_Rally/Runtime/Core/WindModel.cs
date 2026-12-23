using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>The WIND choice: AUTO (MET Norway's wind on a LIVE forecast, else <see cref="WindModel"/>), or a fixed wind.</summary>
    public enum WindMode : byte { Auto, Calm, Breeze, Strong }

    /// <summary>
    /// The WIND row under WEATHER (tasks/plan_20261223_wind_and_trout.md): localStorage <c>rally.wind</c>, share link
    /// <c>&amp;wind=calm|breeze|strong</c>, the room's sky. AUTO is the default and is never written into a link.
    /// </summary>
    public static class WindChoice
    {
        public static readonly string[] Names = { "AUTO", "CALM", "BREEZE", "STRONG" };
        public static string Name(WindMode m) => Names[(int)m];
        public static string ToQuery(WindMode m) => m.ToString().ToLowerInvariant();

        public static WindMode? Parse(string text)
        {
            switch (text?.Trim().ToLowerInvariant())
            {
                case "auto": return WindMode.Auto;
                case "calm": case "none": case "still": return WindMode.Calm;
                case "breeze": return WindMode.Breeze;
                case "strong": case "gale": return WindMode.Strong;
                default: return null;
            }
        }

        public static WindMode Next(WindMode m, int dir = 1) => (WindMode)((((int)m + dir) % 4 + 4) % 4);

        /// <summary>The mean wind (m/s) of a fixed choice: smoke rises straight up; a gentle to moderate breeze; a strong breeze.</summary>
        public static float Speed(WindMode m) => m == WindMode.Calm ? 0.2f : m == WindMode.Strong ? 12f : 5f;
    }

    /// <summary>Where the wind is asked for: the place, its height, how far over the tree line it lies and how oceanic it is (0..1 each).</summary>
    public struct WindPlace
    {
        public double Lat, Lon;
        public float Height, Fell, Coast;
    }

    /// <summary>
    /// A believable wind where no forecast gives one (a chosen sky, or a date outside the forecast): the large weather's wind, changing over
    /// a day or two, weak in the inland valleys (mean ~2 m/s), stronger on the coast (~6) and the bare fell (~7); on clear nights the valley
    /// air lies still; on clear summer days a thermal breeze blows in the valleys, by the lakes and from the sea from late morning to evening;
    /// more with rain and snowfall, hardly any in fog. Direction: mostly south-westerly, wandering. Every number is a smooth function of the
    /// scene's moment and the place, so two players of a room and a reload have the same wind. Pure (EditMode tests: WindModelTests).
    /// </summary>
    public static class WindModel
    {
        static readonly DateTime Epoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        /// <summary>Fog stands only in nearly still air.</summary>
        public const float FogMaxMs = 0.8f;

        static float Hash(long x, long y)
        {
            unchecked
            {
                ulong h = (ulong)x * 0x9E3779B97F4A7C15UL ^ ((ulong)y + 0x632BE59BD9B4E019UL) * 0xD1342543DE82EF95UL;
                h ^= h >> 32; h *= 0xD6E8FEB86659FD93UL; h ^= h >> 32;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Smooth 0..1 noise along <paramref name="t"/> with a value per whole step; <paramref name="k"/> picks the series.</summary>
        static float Noise(double t, long k)
        {
            double c = Math.Floor(t);
            float f = (float)(t - c); f = f * f * (3f - 2f * f);
            return math.lerp(Hash((long)c, k), Hash((long)c + 1, k), f);
        }

        /// <summary>The same over a map: bilinear between the series of four cells.</summary>
        static float Noise(double t, double x, double y, long k)
        {
            double cx = Math.Floor(x), cy = Math.Floor(y);
            float fx = math.smoothstep(0f, 1f, (float)(x - cx)), fy = math.smoothstep(0f, 1f, (float)(y - cy));
            long S(int i, int j) => k + 1000L * (((long)cx + i) * 4099L + (long)cy + j);
            return math.lerp(math.lerp(Noise(t, S(0, 0)), Noise(t, S(1, 0)), fx), math.lerp(Noise(t, S(0, 1)), Noise(t, S(1, 1)), fx), fy);
        }

        static float2 Dir(float fromDeg) { float a = math.radians(fromDeg); return new float2(math.sin(a), math.cos(a)); }

        /// <summary>The mean wind (m/s at 10 m) and the direction it blows from (degrees) at a moment, under the sky of <paramref name="w"/>.</summary>
        public static void Mean(in WeatherState w, in WindPlace p, DateTime utc, out float ms, out float fromDeg)
        {
            double hours = (utc - Epoch).TotalHours;
            double lat = p.Lat / 1.5, lon = p.Lon / 3.0;   // weather systems: ~170 km cells
            float coast = math.saturate(p.Coast), fell = math.saturate(p.Fell), open = math.max(coast, fell);
            float sun = (float)SunPosition.At(p.Lat, p.Lon, utc).Apparent;
            float clear = 1f - math.saturate(w.Low + 0.5f * w.Mid);
            float hour = (float)((utc.TimeOfDay.TotalHours + p.Lon / 15.0 + 24.0) % 24.0);   // solar time

            // The large weather: calm highs and windy lows over a day or two, squared so quiet days are common.
            float s = Noise(hours / 30.0, lat, lon, 11);
            float syn = 0.6f + 6.5f * s * s;
            float winter = 0.5f + 0.5f * math.cos(2f * math.PI * (utc.DayOfYear - 20) / 365.25f);
            syn *= 0.85f + 0.3f * winter;
            syn += 1.6f * s * math.saturate(w.Low);
            syn *= math.lerp(0.75f, 1.7f, open);
            if (w.PrecipMmH > 0.05f) syn += (1.2f + 0.5f * math.min(w.PrecipMmH, 4f)) * math.lerp(0.8f, 1.2f, open);   // a front passes
            // A clear night (or a low winter sun) cools the ground: the air in valleys and over inland lakes comes to rest.
            float night = 1f - math.smoothstep(-2f, 14f, sun);
            float still = night * clear * (1f - 0.75f * coast) * (1f - 0.8f * fell);
            syn *= 1f - 0.85f * still;
            syn *= 0.7f + 0.6f * Noise(hours / 2.5, lat * 6, lon * 6, 23);   // the hours differ a little

            // The day's own breeze: up the valleys, along the lakes and in from the sea on clear days, strongest about 15 solar time.
            float day = math.smoothstep(9.5f, 14f, hour) * (1f - math.smoothstep(16.5f, 21f, hour)) * math.smoothstep(12f, 40f, sun);
            float thermal = 3.6f * day * clear * (1f - 0.5f * fell);

            float from = 225f + 200f * (Noise(hours / 20.0, lat, lon, 37) - 0.5f) + 50f * (Noise(hours / 5.0, lat * 4, lon * 4, 41) - 0.5f);
            float valley = 360f * Noise(0.5, p.Lat / 0.25, p.Lon / 0.5, 53);   // the valley's own axis: the land's, not the day's
            var v = syn * Dir(from) + thermal * Dir(valley);
            ms = math.length(v);
            fromDeg = ms > 1e-3f ? math.fmod(math.degrees(math.atan2(v.x, v.y)) + 360f, 360f) : 225f;
            ms = math.min(ms, 16f);
            if (w.Fog > 0f) ms = math.lerp(ms, FogMaxMs * math.saturate(ms / 4f), math.saturate(w.Fog * 1.5f));
        }

        /// <summary>
        /// Gusts and lulls over minutes: a factor (0.4–1.6, mean ~1) on the mean wind, the same for everyone at that moment. The gusts that
        /// roll over the land in seconds are the gust field's (World/WindField).
        /// </summary>
        public static float Lull(DateTime utc)
        {
            double s = (utc - Epoch).TotalSeconds;
            return 0.4f + 0.75f * Noise(s / 140.0, 61) + 0.45f * Noise(s / 37.0, 67);
        }

        /// <summary>The scene's wind into its weather: a fixed choice always, the model where no forecast gave a wind (AUTO on a LIVE forecast: MET's stays).</summary>
        public static void Apply(ref WeatherState w, WindMode mode, in WindPlace p, DateTime utc)
        {
            if (mode == WindMode.Auto && w.Source == WeatherSource.Forecast && !float.IsNaN(w.WindMs)) return;
            float metFrom = w.Source == WeatherSource.Forecast ? w.WindFromDeg : float.NaN;
            Mean(w, p, utc, out w.WindMs, out w.WindFromDeg);
            if (mode == WindMode.Auto) return;
            w.WindMs = WindChoice.Speed(mode);
            if (!float.IsNaN(metFrom)) w.WindFromDeg = metFrom;
        }

        /// <summary>The Beaufort name of a wind, for the debug window.</summary>
        public static string Beaufort(float ms) => ms < 0.3f ? "calm" : ms < 1.6f ? "light air" : ms < 3.4f ? "light breeze" : ms < 5.5f ? "gentle breeze"
            : ms < 8f ? "moderate breeze" : ms < 10.8f ? "fresh breeze" : ms < 13.9f ? "strong breeze" : ms < 17.2f ? "near gale" : "gale";
    }
}
