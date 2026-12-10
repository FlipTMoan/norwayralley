using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// Snow on the ground and bare deciduous trees by date and place (tasks/winter_look_20261210.md): WinterRoads' climate
    /// window (centre 15 February, half-length +3.2 days/° latitude, +9 days/100 m, −35 days on the oceanic coast, 80 %
    /// share, ±15-day edge), so road and ground agree. The ground's cap is 145 days instead of the road's 115, so high
    /// ground stays white longer than its road and the ground cover is never below the road's. <see cref="Leafless"/>
    /// widens the window by 40 days in autumn (leaves fall before the snow) and 15 days in spring (birch leafs out after
    /// the melt). For one date, latitude and coast flag the window is linear in height, so the GPU gets it as one float4
    /// (<see cref="ShaderParams"/>, shader global <c>_SnowSeason</c>, World/Shaders/SnowSeason.hlsl); all zero means none.
    /// </summary>
    public static class SnowCover
    {
        public const float GroundMaxHalfDays = 145f, LeafFallDays = 40f, LeafOutDays = 15f;

        static float Base(double lat, bool coastal) => 70f + 3.2f * (float)(lat - 59.0) - (coastal ? 35f : 0f);

        /// <summary>Half-length of the ground's snow season in days (the 0.5-cover point from the centre).</summary>
        public static float HalfDays(double lat, float height, bool coastal)
            => math.min(Base(lat, coastal) + 0.09f * math.max(0f, height), GroundMaxHalfDays) * WinterRoads.RoadShare;

        static float Cover(int d, float half, float extra)
            => 1f - math.smoothstep(half + extra - WinterRoads.EdgeDays, half + extra + WinterRoads.EdgeDays, math.abs(d));

        /// <summary>Snow cover of the ground 0..1 (1 white, between 0 and 1 patchy) at a Norwegian calendar day and place.</summary>
        public static float Ground(DateTime date, double lat, float height, bool coastal)
            => Cover(WinterRoads.DaysFromCentre(date), HalfDays(lat, height, coastal), 0f);

        /// <summary>How bare the deciduous trees are and how dormant (brown, sparse) the verge plants, 0..1.</summary>
        public static float Leafless(DateTime date, double lat, float height, bool coastal)
        {
            int d = WinterRoads.DaysFromCentre(date);
            return Cover(d, HalfDays(lat, height, coastal), d < 0 ? LeafFallDays : LeafOutDays);
        }

        /// <summary>
        /// The window for the shaders: t(h) = min(x + y·max(h, 0), z), cover = smoothstep01(saturate(t)),
        /// leafless = smoothstep01(saturate(t + w)), h = world height (m above sea level).
        /// </summary>
        public static float4 ShaderParams(DateTime date, double lat, bool coastal)
        {
            int d = WinterRoads.DaysFromCentre(date);
            float e = WinterRoads.EdgeDays, k = 0.5f / e, share = WinterRoads.RoadShare, ad = math.abs(d);
            return new float4((share * Base(lat, coastal) - ad + e) * k, share * 0.09f * k,
                              (share * GroundMaxHalfDays - ad + e) * k, (d < 0 ? LeafFallDays : LeafOutDays) * k);
        }

        static float Smooth01(float t) { t = math.saturate(t); return t * t * (3f - 2f * t); }

        /// <summary>The shaders' cover from <see cref="ShaderParams"/> (C# twin of RallySnowCover).</summary>
        public static float CoverFromParams(float4 p, float height) => Smooth01(math.min(p.x + p.y * math.max(height, 0f), p.z));

        /// <summary>The shaders' leafless factor from <see cref="ShaderParams"/> (C# twin of RallyLeafless).</summary>
        public static float LeaflessFromParams(float4 p, float height) => Smooth01(math.min(p.x + p.y * math.max(height, 0f), p.z) + p.w);
    }
}
