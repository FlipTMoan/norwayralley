using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>One rise: a trout breaks the surface at <see cref="At"/> (EPSG:25833), <see cref="T"/> seconds on the scene's clock; a leap clears the water.</summary>
    public struct TroutRise
    {
        public double T;
        public Utm33 At;
        /// <summary>Leaps only: the heading (rad from north) and which way it rolls.</summary>
        public float Heading, Roll;
        /// <summary>The fish (m): 0.22–0.45.</summary>
        public float Length;
        public bool Leap;
    }

    /// <summary>
    /// When and where trout rise (tasks/plan_20261223_wind_and_trout.md; owner 2026-12-23: "Mountain lakes should have the odd trout jumping
    /// now and then"): most at dusk and dawn on calm, mild evenings, few at midday (a little more under cloud), none in strong wind, heavy rain,
    /// snowfall or winter (ice is the layer's to check). Per 50 m cell of lake and 12 s of the scene's clock a seeded chance, so two players at
    /// one lake see the same fish. At the best of times 1 to 5 a minute in view from a car along a lake, drawn anew every minute (TroutLayer.PerMinute, owner 2026-12-23),
    /// on an ordinary afternoon a tenth to a fifth of that; one in six leaps. Pure (TroutTests).
    /// </summary>
    public static class TroutRules
    {
        public const float CellM = 50f, SlotS = 12f, LeapShare = 1f / 6f;
        /// <summary>The chance of a rise in a cell in a slot at full activity, for about one a minute in view (0.5 per hectare and minute).</summary>
        public const float PeakChance = 0.025f;
        /// <summary>A leap: up to 0.7 m over the water; the time from breaking the surface to falling back.</summary>
        public const float Gravity = 9.81f;

        /// <summary>0..1: how much the trout feed at the surface now. <paramref name="sun"/>: degrees over the horizon; <paramref name="wind"/>: m/s; <paramref name="solarMonth"/>: 1–12 with fraction.</summary>
        public static float Activity(in WeatherState w, float sun, float wind, DateTime local)
        {
            if (Precipitation.Kind(w) == PrecipKind.Snow) return 0f;
            float light = sun > 0f ? math.lerp(1f, 0.12f, math.smoothstep(6f, 32f, sun)) : math.lerp(1f, 0.15f, math.smoothstep(-5f, -11f, sun));
            light = math.min(1f, light * (1f + 0.6f * w.Cloud * math.smoothstep(10f, 30f, sun)));
            float still = 1f - math.smoothstep(2.5f, 8f, wind);
            float dry = 1f - math.smoothstep(1f, 3f, w.PrecipMmH);
            // Cold water in spring and late autumn: the insects are few. Nothing from November to March, frozen or not.
            float month = local.Month + (local.Day - 1) / 31f;
            float warm = math.smoothstep(4f, 6f, month) * (1f - math.smoothstep(9.5f, 11f, month));
            float mild = float.IsNaN(w.TempC) ? 1f : math.smoothstep(2f, 11f, w.TempC);
            return light * still * dry * warm * mild;
        }

        static ulong Mix(ulong h) { h ^= h >> 32; h *= 0xD6E8FEB86659FD93UL; h ^= h >> 32; h *= 0xD6E8FEB86659FD93UL; return h ^ (h >> 32); }
        static float Unit(ulong h, int k) => (Mix(h + (ulong)k * 0x9E3779B97F4A7C15UL) >> 40) / 16777216f;

        /// <summary>The rise of a cell in a slot of the scene's clock, or false. <paramref name="activity"/>: 0..1 × the minute's rate (1..5).</summary>
        public static bool Rise(long cx, long cy, long slot, float activity, out TroutRise r)
        {
            r = default;
            ulong h;
            unchecked { h = Mix((ulong)cx * 0x9E3779B97F4A7C15UL ^ Mix((ulong)cy * 0xC2B2AE3D27D4EB4FUL ^ Mix((ulong)slot + 77UL))); }
            if (Unit(h, 0) >= PeakChance * activity) return false;
            r.T = (slot + Unit(h, 1)) * SlotS;
            r.At = new Utm33((cx + Unit(h, 2)) * CellM, (cy + Unit(h, 3)) * CellM);
            r.Leap = Unit(h, 4) < LeapShare;
            r.Heading = Unit(h, 5) * 2f * math.PI;
            r.Roll = Unit(h, 6) < 0.5f ? -1f : 1f;
            float big = Unit(h, 7);
            r.Length = 0.22f + 0.23f * big * big;
            return true;
        }

        /// <summary>How high a leap goes (m over the water, the fish's middle) and how long it is in the air.</summary>
        public static float LeapHeight(in TroutRise r) => 0.35f + 0.8f * (r.Length - 0.22f) + 0.15f * math.abs(math.sin(r.Heading * 7f));
        public static float AirTime(in TroutRise r) => 2f * math.sqrt(2f * LeapHeight(r) / Gravity);

        /// <summary>
        /// The leaping fish <paramref name="t"/> seconds after it broke the surface (from −0.12, still under water): its middle relative to the
        /// spot (x east, y up, z north), its turn (it leaves steeply, bows over at the top and falls back on its side), and the bend of its body −1..1.
        /// </summary>
        public static bool Pose(in TroutRise r, float t, out float3 at, out quaternion rot, out float bend)
        {
            float air = AirTime(r), v = Gravity * air / 2f, along = 1.3f;
            at = 0; rot = quaternion.identity; bend = 0;
            if (!r.Leap || t < -0.12f || t > air + 0.12f) return false;
            math.sincos(r.Heading, out float s, out float c);
            var fwd = new float3(s, 0, c);
            at = fwd * (along * t) + new float3(0, v * t - 0.5f * Gravity * t * t, 0);
            float u = math.saturate(t / air);
            float pitch = math.lerp(math.radians(62f), math.radians(-52f), math.smoothstep(0f, 1f, u));   // nose up, then nose down
            float roll = r.Roll * math.radians(130f) * math.smoothstep(0.25f, 1f, u);
            rot = math.mul(quaternion.RotateY(r.Heading), math.mul(quaternion.RotateX(-pitch), quaternion.RotateZ(roll)));
            bend = math.sin(t * 19f) * (1f - 0.4f * u);
            return true;
        }

        /// <summary>A ring <paramref name="t"/> s after the surface broke: its radius (m) and strength 0..1; false once it is gone (~5 s).</summary>
        public static bool Ring(float t, float size, out float radius, out float strength)
        {
            radius = 0.12f + 0.52f * t;
            strength = size * math.exp(-t / 1.9f) * math.smoothstep(0f, 0.15f, t);
            return t >= 0f && t < 5.5f;
        }
    }
}
