using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// One gust field for the trees, the verge plants, the flags and the water (tasks/trees_verge_realism_20261210.md phase 3,
    /// tasks/plan_20261223_wind_and_trout.md): the wind of the weather (MET Norway's on LIVE, Core/WindModel otherwise, or the WIND choice)
    /// with its lulls over minutes, and gusts as value noise fixed in UTM (64 m and 16 m cells, periodic like the verge noise) that drifts
    /// downwind, so a gust rolls across a lake, a verge and then into the trees behind it. Pure; the shaders' twin is Foliage.hlsl
    /// (globals <c>_RallyWind</c> = (direction x, z, speed m/s now, strength 0..1) and <c>_RallyWindDrift</c> = the field's drift in metres,
    /// added up frame by frame, set by GameController.Vegetation). Beaufort: under ~1 m/s nothing moves; leaves flutter from ~1, twigs and
    /// grass from 2–3, branches from 5–6, whole trees sway from about 10.
    /// </summary>
    public static class WindField
    {
        /// <summary>Strength 0..1 of a wind (boats, flags): 0 up to 1 m/s (calm), 1 at 12 m/s (a strong breeze).</summary>
        public static float Strength(float windMs) => float.IsNaN(windMs) ? 0.15f : math.saturate((windMs - 1f) / 11f);

        /// <summary>Unit vector (x east, z north) the wind blows toward, from the meteorological "from" direction in degrees.</summary>
        public static float2 Toward(float fromDeg)
        {
            float a = math.radians((float.IsNaN(fromDeg) ? 225f : fromDeg) + 180f);
            return new float2(math.sin(a), math.cos(a));
        }

        /// <summary>The gusts drift this share of the wind's speed (the wind at the ground lags the wind that carries them).</summary>
        public const float DriftShare = 0.8f;

        /// <summary>The drift one frame later, wrapped to the noise's period (added up, never speed × time: a lull would make the whole field jump).</summary>
        public static float2 Drift(float2 drift, float2 toward, float speed, float dt)
        {
            const float period = (float)VergeRules.NoisePeriod;
            drift += toward * (speed * DriftShare * dt);
            return drift - math.floor(drift / period) * period;
        }

        /// <summary>Gust 0..1 at a noise-domain point q (UTM metres wrapped, VergeRules.NoiseCoord) with the field drifted by <paramref name="drift"/>.</summary>
        public static float Gust(float2 q, float2 drift)
        {
            var p = q - drift;
            p -= math.floor(p / (float)VergeRules.NoisePeriod) * (float)VergeRules.NoisePeriod;
            return math.saturate(0.7f * VergeRules.VNoise(p, 64f) + 0.3f * VergeRules.VNoise(p, 16f));
        }

        /// <summary>The wind (m/s) under a gust 0..1: from under half in a lull to half as much again (RallyWindLocal).</summary>
        public static float Local(float windMs, float gust) => windMs * (0.45f + 1.1f * gust);

        /// <summary>Leaves and needles flutter (RallyWindLeaf): none under 0.8 m/s, all of it at 6.</summary>
        public static float Leaf(float local) => math.smoothstep(0.8f, 6f, local);

        /// <summary>Trunks and branches bend with the wind's pressure, its speed squared (RallyWindBend): 1.6 at 12 m/s, at most 2.6.</summary>
        public static float Bend(float local) => 1.6f * math.min(local * local / 144f, 1.6f) * math.smoothstep(0.8f, 2f, local);

        /// <summary>Grass, reeds and herbs give way sooner (RallyWindAmp): none under 0.8 m/s, 1.6 at 11.</summary>
        public static float Grass(float local) => 1.6f * math.min(math.max(local - 0.8f, 0f) / 10f, 1.4f);
    }
}
