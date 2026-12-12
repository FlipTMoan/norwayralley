using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The height above which the mountains are white, by date and latitude (tasks/plan_20261211_snow_line_glaciers.md). The
    /// owner: Norway's summer snow line is about 2000 m, so Rondane (2178 m) is bare in July. <see cref="Summer"/>: 2200 m up to
    /// 62 °N (above Rondane's tops; Jotunheimen's 2300–2469 m summits keep their snow), 130 m lower per degree north (Troms
    /// ~1250 m, Finnmark ~1100 m), never under 1000 m. Through the year (southern Norway; the heights scale with the summer
    /// line): 600 m in winter, the melt 900 m in mid-May, 1600 m by 20 June and the summer line from 10 July; new snow comes
    /// down to 1500 m by 20 September, 900 m by mid-October and 600 m by mid-November. The north melts 1.5 days per degree later
    /// and whitens as much earlier. Smooth between the points (smoothstep), continuous over the year. Glaciers are white
    /// whatever the line (OSM natural=glacier, World/LandcoverSplat). Under the line the season's snow (<see cref="SnowCover"/>)
    /// still covers the ground in winter; the line only adds snow on the heights. Shader global <c>_SnowLineM</c>
    /// (World/Shaders/SnowSeason.hlsl, set by GameController.Snow).
    /// </summary>
    public static class SnowLine
    {
        public const float SouthSummer = 2200f, PerDegree = 130f, Lowest = 1000f, DaysPerDegree = 1.5f;

        // (days from 15 February, height at a 2200 m summer line): spring after the centre, autumn before it (days as positive).
        static readonly float2[] Spring = { new float2(59, 600), new float2(89, 900), new float2(125, 1600), new float2(145, SouthSummer) };
        static readonly float2[] Autumn = { new float2(92, 600), new float2(123, 900), new float2(148, 1500), new float2(170, SouthSummer) };

        /// <summary>The highest the snow line gets (midsummer) at a latitude, metres: the permanent snow above it is baked.</summary>
        public static float Summer(double lat) => math.clamp(SouthSummer - PerDegree * (float)(lat - 62.0), Lowest, SouthSummer);

        /// <summary>The snow line at a Norwegian calendar day and latitude, metres above sea level.</summary>
        public static float Height(DateTime date, double lat)
        {
            int d = WinterRoads.DaysFromCentre(date);
            float u = math.abs(d) - DaysPerDegree * (float)(lat - 61.0);   // the day it is in the south's year
            var keys = d >= 0 ? Spring : Autumn;
            float h = keys[0].y;
            if (u >= keys[keys.Length - 1].x) h = SouthSummer;
            else
                for (int k = 1; k < keys.Length; k++)
                    if (u < keys[k].x)
                    {
                        if (u > keys[k - 1].x) h = math.lerp(keys[k - 1].y, keys[k].y, math.smoothstep(keys[k - 1].x, keys[k].x, u));
                        else h = keys[k - 1].y;
                        break;
                    }
            return h * Summer(lat) / SouthSummer;
        }
    }
}
