using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The pure rules of the near scenery (tasks/plan_20261212_shores.md): how wet and stony the ground is at a shore, where
    /// boulders lie and how big they are, where reeds grow, which field borders carry a fence, and where power poles stand and
    /// how far their wires sag. No Unity objects: <see cref="SceneryBuilder"/> applies them, EditMode tests pin them.
    /// </summary>
    public static class SceneryRules
    {
        // ---- shores ---------------------------------------------------------------------------------------------------

        /// <summary>A lake shore's wet band reaches this high over the lake's level (m): wave run-up and the soaked strip.</summary>
        public const float WetTop = 0.6f;
        /// <summary>The gravel / stone rim of a lake reaches this far inland from the mapped outline (m) and this high over the level.</summary>
        public const float RimReach = 6f, RimTop = 2.2f;
        /// <summary>The sea's tidal band (seaweed, wet rock) up to this height over the sea plane (m; Norway's tides are 0.3–3 m), its bare rock rim to <see cref="SeaRimTop"/>.</summary>
        public const float TideTop = 1.3f, SeaRimTop = 3.2f;
        /// <summary>Lake shore vertices are weighed this far from the outline (m); further out the patch has nothing.</summary>
        public const float ShoreSearch = 9f;

        /// <summary>
        /// Wet and rim weights (0..1) at a lake shore point <paramref name="d"/> m from the mapped outline whose ground lies
        /// <paramref name="hRel"/> m over the lake's level (negative: under the water, where the band runs on half a metre so
        /// the drawn waterline is covered). The wet band follows the height (the water's real edge on the drawn ground); the
        /// rim follows the distance and stops where the bank rises.
        /// </summary>
        public static float2 LakeShore(float d, float hRel)
        {
            if (d > ShoreSearch || hRel < -0.8f) return 0;
            float wet = (1 - Smooth(WetTop * 0.4f, WetTop, hRel)) * Smooth(-0.8f, -0.3f, hRel) * (1 - Smooth(ShoreSearch - 3, ShoreSearch, d));
            if (hRel < 0) wet *= 1 - Smooth(0.5f, 2f, d);   // under the water only along the edge (the lake bed further in stays as the water shows it)
            float rim = (1 - Smooth(RimReach * 0.6f, RimReach, d)) * (1 - Smooth(RimTop * 0.5f, RimTop, hRel)) * Smooth(-0.6f, -0.1f, hRel);
            return new float2(wet, rim);
        }

        /// <summary>
        /// Wet (tidal) and rim weights at a sea shore point <paramref name="hRel"/> m over the sea plane on ground rising
        /// <paramref name="slope"/> m a metre. There is no coastline in the data, so the distance from the water is taken as
        /// height over slope: on a flat delta the bands stop ~12 m in instead of covering every field under 3 m (Geiranger, 2026-12-12).
        /// </summary>
        public static float2 SeaShore(float hRel, float slope = 0.2f)
        {
            if (hRel < -0.8f || hRel > SeaRimTop) return 0;
            float inland = math.max(hRel, 0) / math.max(slope, 0.02f);
            float wet = (1 - Smooth(TideTop * 0.6f, TideTop, hRel)) * Smooth(-0.8f, -0.3f, hRel) * (1 - Smooth(5f, 10f, inland));
            float rim = (1 - Smooth(SeaRimTop * 0.5f, SeaRimTop, hRel)) * Smooth(-0.3f, 0.2f, hRel) * (1 - Smooth(8f, 14f, inland));
            return new float2(wet, rim);
        }

        // ---- boulders -------------------------------------------------------------------------------------------------

        /// <summary>Boulder lattice step (m): one candidate per this square, kept with <see cref="BoulderChance"/>.</summary>
        public const float BoulderStep = 4f;
        /// <summary>Most boulders in one cell (a scree slope would otherwise fill the vertex budget).</summary>
        public const int MaxBouldersPerCell = 160;
        /// <summary>The highest <see cref="BoulderChance"/> (a scree slope): the builder skips lattice points whose first random number is over it before any lookup.</summary>
        public const float MaxBoulderChance = 0.2f;

        /// <summary>
        /// Chance (0..1) that a <see cref="BoulderStep"/> lattice point carries a boulder: by land cover (LandcoverSplat class:
        /// bare rock and scree most, heath and open fjell, forest floor with glacial erratics, few on cleared fields and in
        /// towns, none on water or glaciers), more on slopes up to ~45° and fewer on cliffs, and a band of shore stones.
        /// <paramref name="shore"/>: 0..1 how much the point is in a shore's rim (<see cref="LakeShore"/> / <see cref="SeaShore"/> rim).
        /// </summary>
        public static float BoulderChance(int cls, float slope, float height, float treeLine, float shore)
        {
            if (cls == LandcoverSplat.Water) return 0.05f * shore;   // stones in the shallows
            if (cls == LandcoverSplat.Glacier) return 0f;
            float p;
            switch (cls)
            {
                case LandcoverSplat.Rock: p = 0.09f; break;
                case LandcoverSplat.Scrub: p = 0.03f; break;
                case LandcoverSplat.Open: p = height > treeLine ? 0.045f : 0.012f; break;
                case LandcoverSplat.Forest: p = height > treeLine ? 0.03f : 0.016f; break;
                case LandcoverSplat.Pasture: p = 0.005f; break;
                case LandcoverSplat.Wetland: p = 0.004f; break;
                case LandcoverSplat.Field: p = 0.0012f; break;
                case LandcoverSplat.Residential: case LandcoverSplat.Built: p = 0.0015f; break;
                default: p = 0.01f; break;
            }
            p *= 1 + 2.5f * math.saturate((slope - 0.25f) / 0.5f);
            p *= 1 - 0.8f * math.saturate((slope - 1.1f) / 0.6f);
            return math.min(MaxBoulderChance, p + 0.07f * shore);
        }

        /// <summary>A boulder's radius (m) from two uniform numbers: mostly 0.25–0.8 m, a few to ~1.4 m; 1 % glacial erratics of 1.6–2.6 m away from fields and towns.</summary>
        public static float BoulderRadius(float u, float v, int cls, float shore)
        {
            if (v < 0.01f && (cls == LandcoverSplat.Forest || cls == LandcoverSplat.Open || cls == LandcoverSplat.Scrub || cls == LandcoverSplat.Rock))
                return 1.6f + u;
            float r = 0.25f + 1.15f * math.pow(u, 2.4f);
            if (cls == LandcoverSplat.Rock) r *= 1.25f;
            return r * (1 - 0.35f * shore);   // shore stones are smaller, rounded by the water
        }

        // ---- reeds ----------------------------------------------------------------------------------------------------

        /// <summary>
        /// Reeds and sedge at a lake point: calm water (no flowing water, not the sea), shallow and gently sloping (ground within
        /// −0.5 … +0.2 m of the level, slope under ~8°), below the tree line, clear of roads; in clumps (<paramref name="clump"/>,
        /// low-frequency noise 0..1) with gaps, so a shore is reedy in places and open in others.
        /// </summary>
        public static bool Reed(float hRel, float slope, float height, float treeLine, float roadEdge, float clump, float rand)
        {
            if (hRel < -0.5f || hRel > 0.2f || slope > 0.14f || height > treeLine - 50f || roadEdge < 3f) return false;
            float dens = math.saturate((clump - 0.45f) * 3f) * (1 - math.saturate((slope - 0.08f) / 0.06f));
            return rand < dens * 0.8f;
        }

        // ---- fences ---------------------------------------------------------------------------------------------------

        /// <summary>Post spacing (m) of a farm fence (wooden posts, wire), its height, and how near a road a field border is fenced.</summary>
        public const float FenceStep = 3.2f, FencePostHeight = 1.25f, FenceRoadReach = 45f;
        /// <summary>The wire strands' heights over the ground (m).</summary>
        public static readonly float[] FenceWires = { 0.55f, 1.05f };

        /// <summary>Share of the fields of a kind whose borders near roads are fenced: pastures and meadows mostly (livestock), arable land less often.</summary>
        public static float FenceShare(string kind) => kind == "meadow" ? 0.75f : kind == "farmland" ? 0.4f : 0f;

        /// <summary>Whether the field with this OSM id is fenced (a stable hash: the same in every tile and every run).</summary>
        public static bool Fenced(long id, string kind)
            => ScatterJob.Hash3(new uint3((uint)id, (uint)(id >> 32), 0x5eedu)) * (1f / 4294967296f) < FenceShare(kind);

        /// <summary>The fractions 0..1 along an edge of <paramref name="len"/> m where posts stand: both ends and evenly between, at most <see cref="FenceStep"/> apart.</summary>
        public static int FencePosts(float len) => math.max(1, (int)math.ceil(len / FenceStep));

        // ---- power lines ----------------------------------------------------------------------------------------------

        /// <summary>Wooden H-poles of a distribution line (power=minor_line, 11–22 kV): height, leg spacing, conductor offsets and longest span.</summary>
        public const float MinorHeight = 9f, MinorLegs = 2.2f, MinorWireDrop = 0.25f, MinorSpan = 70f;
        /// <summary>Steel portal towers of a transmission line (power=line, 66–420 kV): beam height, leg spread at the beam, conductor drop under it, longest span.</summary>
        public const float LineHeight = 24f, LineBeam = 16f, LineWireDrop = 3f, LineSpan = 380f;
        public static readonly float[] MinorConductors = { -1.1f, 0f, 1.1f };
        public static readonly float[] LineConductors = { -6.5f, 0f, 6.5f };

        public static bool IsTransmission(string kind) => kind == "line";

        /// <summary>Mid-span sag (m) of a conductor over a span of <paramref name="span"/> m: ~2.5 % of a distribution span, ~3 % of a transmission span.</summary>
        public static float Sag(float span, bool transmission) => transmission ? math.min(12f, span * 0.03f) : math.min(3f, span * 0.025f);

        /// <summary>How many spans a straight piece of <paramref name="len"/> m between two mapped poles gets (extra poles where the mapping skipped them).</summary>
        public static int Spans(float len, bool transmission) => math.max(1, (int)math.ceil(len / (transmission ? LineSpan : MinorSpan)));

        static float Smooth(float a, float b, float x) { float t = math.saturate((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    }
}
