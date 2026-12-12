using System;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// Trees in winter (2026-12-11, owner: "when proper winter let deciduous trees be totally without leaves … let there be heavy
    /// snow on the trees"). <see cref="LeafOff"/>: a deciduous tree or bush is bare when the leaf calendar says so
    /// (<see cref="LeafSeason.Bare"/>: leaf fall in autumn, not out yet in spring) or when snow lies on the ground there
    /// (<see cref="SnowCover.Ground"/>; a third of full cover is enough), whichever comes first; shader twin RallyLeafOff
    /// (World/Shaders/LeafSeason.hlsl). <see cref="SnowLoad"/>: how much snow the crowns carry where the ground is white, 0..1,
    /// from the date (a full load through midwinter, the spring sun clears the crowns from early March while the ground stays
    /// white) and the weather (snowing now = a fresh, full load; a thaw drops it); the GPU multiplies it by the ground cover at
    /// each tree's height (global <c>_TreeSnow</c>.x, World/Shaders/SnowSeason.hlsl RallyTreeSnow).
    /// </summary>
    public static class TreeWinter
    {
        /// <summary>The ground cover from which the deciduous trees are fully bare.</summary>
        public const float BareAtCover = 1f / 3f;
        /// <summary>The load on an ordinary dry winter day (no forecast, or not snowing and not thawing).</summary>
        public const float DryLoad = 0.85f;   // (2026-12-12: 0.7 → 0.85, owner: heavier snow on spruce and pine in proper winter)

        /// <summary>How bare the deciduous trees and bushes are, 0..1 (1 = no leaf left).</summary>
        public static float LeafOff(DateTime date, double lat, float height, bool coastal)
            => math.max(LeafSeason.Bare(date, lat, height, coastal), math.saturate(SnowCover.Ground(date, lat, height, coastal) / BareAtCover));

        /// <summary>The same from the shader parameters (C# twin of RallyLeafOff; shift moves one tree a few days).</summary>
        public static float LeafOffFromParams(float4 snow, float4 leaf, float height, float shift = 0f)
            => math.max(LeafSeason.BareFromParams(leaf, height, shift), math.saturate(SnowCover.CoverFromParams(snow, height) / BareAtCover));

        /// <summary>
        /// The crowns' snow load factor 0..1 for a date and the weather at the scene (temperature NaN = unknown: the dry
        /// load). Multiplied by the ground's snow cover at the tree, so it is nothing where no snow lies.
        /// </summary>
        public static float SnowLoad(DateTime date, float precipMmH, float tempC)
        {
            int d = WinterRoads.DaysFromCentre(date);                       // 0 = mid-February
            float season = math.lerp(1f, 0.3f, math.saturate((d - 15f) / 45f));   // from March the sun clears the crowns
            bool known = !float.IsNaN(tempC);
            bool falling = precipMmH >= 0.1f && (!known || tempC <= 1f);   // snowing: fresh snow sticks, whatever the month
            if (falling) return 1f;
            float load = DryLoad * season;
            if (known) load *= 1f - 0.75f * math.saturate((tempC - 0.5f) / 3.5f);   // thaw: +0.5 °C … +4 °C drops most of it
            if (known && precipMmH >= 0.1f) load *= 0.5f;                   // rain on the snow
            return load;
        }
    }
}
