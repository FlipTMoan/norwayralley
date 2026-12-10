using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The birch's leaf season by date and place (tasks/trees_verge_realism_20261210.md, phase 1): the autumn colour turn and the
    /// spring leaf-out as days of the year, earlier to the north in autumn and later in spring (3 and 3.5 days per degree of
    /// latitude from 58° N), 4 days later in spring and earlier in autumn per 100 m of height, a week later in autumn and five days
    /// earlier in spring on the oceanic coast. From that: the yellow of autumn (ramping over 30 days around the turn, mid-October on
    /// the south coast, late September at Lillehammer, mid-September at Tromsø), the leaves falling 20 days after the turn, and the
    /// fresh light green of spring for 25 days after leaf-out (mid-May in the south-east, late May at Lillehammer, mid-June in
    /// Troms). Deciduous trees (Rally/Tree, since 2026-12-10 phase 2): this model alone drops the leaves in autumn and brings
    /// them out in spring; snow cover (<see cref="SnowCover.Ground"/>) keeps them bare whenever it lies. <see cref="SnowCover.Leafless"/>
    /// (the snow window widened by 40 / 15 days) is left to the verge plants' dormancy and the terrain's straw grass; on the
    /// trees it had them bare in September and into June on higher inland ground. Linear in height for one
    /// date, so the GPU gets it as one float4 (<see cref="ShaderParams"/>, global <c>_LeafSeason</c>, World/Shaders/LeafSeason.hlsl).
    /// </summary>
    public static class LeafSeason
    {
        public const float AutumnDay0 = 288f, LeafOutDay0 = 125f;          // day of the year at 58° N, sea level, inland
        public const float AutumnPerDegree = -3f, LeafOutPerDegree = 3.5f;  // days per degree north
        public const float DaysPer100M = 4f, CoastAutumn = 7f, CoastLeafOut = -5f;
        public const float Ramp = 30f, FallAfterDays = 20f, FreshDays = 25f;
        /// <summary>From this day of the year the parameters describe autumn, before it spring.</summary>
        public const int AutumnFromDay = 200;

        /// <summary>Day of the year of the autumn colour turn (its mid-point) at a place.</summary>
        public static float AutumnDay(double lat, float height, bool coastal)
            => AutumnDay0 + AutumnPerDegree * (float)(lat - 58.0) - DaysPer100M * math.max(height, 0f) / 100f + (coastal ? CoastAutumn : 0f);

        /// <summary>Day of the year of leaf-out (its mid-point) at a place.</summary>
        public static float LeafOutDay(double lat, float height, bool coastal)
            => LeafOutDay0 + LeafOutPerDegree * (float)(lat - 58.0) + DaysPer100M * math.max(height, 0f) / 100f + (coastal ? CoastLeafOut : 0f);

        /// <summary>
        /// The shaders' parameters: s(h) = x + y·max(h, 0) = days from the season's event / <see cref="Ramp"/> (autumn: since the
        /// turn; spring: until leaf-out), z = 1 in autumn, w = 1 (set).
        /// </summary>
        public static float4 ShaderParams(DateTime date, double lat, bool coastal)
        {
            int day = date.DayOfYear;
            float k = DaysPer100M / 100f / Ramp;
            return day >= AutumnFromDay
                ? new float4((day - AutumnDay(lat, 0f, coastal)) / Ramp, k, 1f, 1f)
                : new float4((LeafOutDay(lat, 0f, coastal) - day) / Ramp, k, 0f, 1f);
        }

        static float Smooth01(float t) { t = math.saturate(t); return t * t * (3f - 2f * t); }
        static float S(float4 p, float h) => p.x + p.y * math.max(h, 0f);

        /// <summary>Autumn yellow (z = 1) or spring's fresh green (z = 0), 0..1 (C# twin of RallyLeafColour).</summary>
        public static float ColourFromParams(float4 p, float h, float shift = 0f) => p.w * Smooth01(S(p, h) + shift + 0.5f + (1f - p.z) * (FreshDays / Ramp));

        /// <summary>How bare: the leaves fallen in autumn or not out yet in spring, 0..1 (C# twin of RallyLeafBare).</summary>
        public static float BareFromParams(float4 p, float h, float shift = 0f) => p.w * Smooth01(S(p, h) + shift + 0.5f - p.z * (FallAfterDays / Ramp));

        /// <summary>How yellow the birches are at a date and place, 0..1 (0 outside autumn).</summary>
        public static float Autumn(DateTime date, double lat, float height, bool coastal)
        {
            var p = ShaderParams(date, lat, coastal);
            return p.z > 0.5f ? ColourFromParams(p, height) : 0f;
        }

        /// <summary>How fresh (light spring green) the leaves are, 0..1 (0 outside spring).</summary>
        public static float Fresh(DateTime date, double lat, float height, bool coastal)
        {
            var p = ShaderParams(date, lat, coastal);
            return p.z < 0.5f ? ColourFromParams(p, height) : 0f;
        }

        /// <summary>How bare the birches are by this model alone, 0..1.</summary>
        public static float Bare(DateTime date, double lat, float height, bool coastal) => BareFromParams(ShaderParams(date, lat, coastal), height);
    }
}
