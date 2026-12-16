using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The boat models (BoatMesh): kind of hull and what is on it.</summary>
    public enum BoatKind : byte { Motorboat, Sailboat, Dinghy, Rowboat, Canoe, FishingBoat }

    /// <summary>How a boat is shown (the model variant).</summary>
    public enum BoatState : byte { Moored, Covered, OnLand, Sailing, Rowing }

    /// <summary>
    /// The boats' rules (tasks/plan_20261216_boats.md): sizes, the summer / winter season, the weather that sends sailboats and
    /// rowing boats out, and the seeds. Pure, so the tests and a friends room agree.
    /// </summary>
    public static class BoatRules
    {
        /// <summary>Length, beam (m) and the draft under the waterline (m) of each kind.</summary>
        public static float Length(BoatKind k) => k switch
        {
            BoatKind.Motorboat => 6.4f, BoatKind.Sailboat => 8.6f, BoatKind.Dinghy => 4.3f, BoatKind.Rowboat => 3.8f, BoatKind.Canoe => 4.8f, _ => 11f,
        };
        public static float Beam(BoatKind k) => k switch
        {
            BoatKind.Motorboat => 2.4f, BoatKind.Sailboat => 2.9f, BoatKind.Dinghy => 1.7f, BoatKind.Rowboat => 1.4f, BoatKind.Canoe => 0.85f, _ => 4f,
        };
        public static float Draft(BoatKind k) => k switch
        {
            BoatKind.Sailboat => 0.5f, BoatKind.FishingBoat => 0.8f, BoatKind.Motorboat => 0.4f, _ => 0.2f,
        };

        /// <summary>Owner 2026-12-16: summer May–September; a May or September still snowed in at sea level (the far north) is winter.</summary>
        public static bool Summer(DateTime localDate, double lat, bool coastal)
            => localDate.Month >= 5 && localDate.Month <= 9 && SnowCover.Ground(localDate, lat, 0f, coastal) < 0.3f;

        /// <summary>Sailboats out: summer, dry (&lt; 0.1 mm/h), a sailing wind (2–11 m/s), not foggy, daylight (local 9–21).</summary>
        public static bool SailingWeather(bool summer, in WeatherState w, int localHour)
            => summer && w.PrecipMmH < 0.1f && w.WindMs >= 2f && w.WindMs <= 11f && w.Fog < 0.5f && localHour >= 9 && localHour < 21;

        /// <summary>Rowing boats and canoes out: summer, dry, calm (&lt; 4.5 m/s), daylight (local 8–21).</summary>
        public static bool RowingWeather(bool summer, in WeatherState w, int localHour)
            => summer && w.PrecipMmH < 0.1f && w.WindMs < 4.5f && w.Fog < 0.5f && localHour >= 8 && localHour < 21;

        /// <summary>A lake large enough for rowing boats (m²; owner's example: &gt; 2 km²).</summary>
        public const float LargeLakeM2 = 2e6f;

        /// <summary>Share of berths taken in summer (per day) and of berths with a covered boat in the water in winter; share of the summer boats stored on land in winter.</summary>
        public const float SummerTaken = 0.8f, WinterAfloat = 0.15f, WinterOnLand = 0.6f;

        /// <summary>Sailing speed (m/s) for a wind: slow, 3–8 kn.</summary>
        public static float SailSpeed(float windMs) => math.clamp(1.2f + 0.3f * windMs, 1.5f, 4f);
        /// <summary>Heel (degrees) for a wind.</summary>
        public static float Heel(float windMs) => math.clamp(windMs * 1.8f, 4f, 20f);

        /// <summary>A day's number for the seeds (local date).</summary>
        public static ulong Day(DateTime localDate) => (ulong)(localDate.Year * 400 + localDate.DayOfYear);

        public static ulong Hash(ulong a, ulong b)
        {
            ulong h = a * 0x9E3779B97F4A7C15UL ^ (b + 0x632BE59BD9B4E019UL + (a << 6) + (a >> 2));
            h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 27; h *= 0x94D049BB133111EBUL; h ^= h >> 31;
            return h;
        }
        public static ulong Hash(ulong a, ulong b, ulong c) => Hash(Hash(a, b), c);
        public static float Unit(ulong h) => (h >> 40) * (1f / 16777216f);

        /// <summary>The kind of the boat that has a berth (stable over days: the same owner's boat), by the harbour's kind.</summary>
        public static BoatKind BerthKind(HarbourKind h, ulong seed)
        {
            float u = Unit(seed);
            return h switch
            {
                HarbourKind.Fishing => u < 0.45f ? BoatKind.FishingBoat : u < 0.75f ? BoatKind.Motorboat : BoatKind.Dinghy,
                HarbourKind.Slipway => u < 0.6f ? BoatKind.Dinghy : BoatKind.Rowboat,
                HarbourKind.Harbour => u < 0.45f ? BoatKind.Motorboat : u < 0.8f ? BoatKind.Dinghy : BoatKind.Sailboat,
                _ => u < 0.5f ? BoatKind.Motorboat : u < 0.75f ? BoatKind.Sailboat : BoatKind.Dinghy,
            };
        }

        /// <summary>Hull colour variant (0 white … 3) and tarp colour (0 blue, 1 white, 2 green; blue most common).</summary>
        public static byte HullColour(ulong seed) { float u = Unit(seed ^ 0x51); return (byte)(u < 0.62f ? 0 : u < 0.78f ? 1 : u < 0.9f ? 2 : 3); }
        public static byte TarpColour(ulong seed) { float u = Unit(seed ^ 0x7A); return (byte)(u < 0.55f ? 0 : u < 0.8f ? 1 : 2); }
    }
}
