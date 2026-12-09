using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Gameplay
{
    /// <summary>
    /// The car in a road tunnel (owner 2026-12-09: "no sunlight inside them, only natural light"). The car's materials are URP Lit,
    /// which take the sky's ambient probe and the sky reflection wherever the car is, so deep in a tube the car stayed in daylight
    /// colours under the tunnel lamps. Per car renderer the ambient probe is the tunnel lamps' light mixed with the sky's by the
    /// daylight at the car (<see cref="RoadConstants.TunnelDaylight"/>: 1 at a portal and outside, 0 from 40 m in;
    /// LightProbeUsage.CustomProvided), and the sky reflection is scaled by it (MaterialPropertyBlock over the pipeline's
    /// globals). The sun itself is kept off the car by the tube's shadow (Rally/Tunnel casts one). Outside nothing changes:
    /// the probe given is the scene's own ambient probe.
    /// </summary>
    public sealed class TunnelShade
    {
        /// <summary>The ambient the tunnel lamps give the car deep inside (linear; Rally/Tunnel _TunnelLight × the walls' mean lamp factor).</summary>
        public static readonly Color LampAmbient = new Color(0.55f, 0.50f, 0.42f);

        static readonly int GlossyHdrId = Shader.PropertyToID("_GlossyEnvironmentCubeMap_HDR");
        readonly Renderer[] renderers;
        readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        readonly SphericalHarmonicsL2[] probe = new SphericalHarmonicsL2[1];
        bool applied;
        float lastDaylight;
        Vector4 lastGlossy;
        SphericalHarmonicsL2 lastSky;

        /// <summary>The daylight at the car last <see cref="Update"/> (1 outside every tube).</summary>
        public float Daylight { get; private set; } = 1f;

        public TunnelShade(GameObject car)
        {
            var all = car.GetComponentsInChildren<Renderer>(true);
            var list = new System.Collections.Generic.List<Renderer>(all.Length);
            foreach (var r in all)
                if (r is MeshRenderer || r is SkinnedMeshRenderer) { r.lightProbeUsage = LightProbeUsage.CustomProvided; list.Add(r); }
            renderers = list.ToArray();
        }

        /// <summary>
        /// The daylight at a point in a tube: <paramref name="inTube"/> and <paramref name="spot"/> from ILayeredGround.TunnelAt, the
        /// asker's height <paramref name="y"/> between the floor and a metre over the crown; 1 anywhere else, NaN-safe.
        /// </summary>
        public static float DaylightAt(bool inTube, in TunnelSpot spot, float y)
        {
            if (!inTube || float.IsNaN(y) || y < spot.Floor - 1f || y > spot.Crown + 1f) return 1f;
            float d = spot.Daylight;
            return float.IsNaN(d) ? 1f : math.saturate(d);
        }

        /// <summary>The car's ambient probe for <paramref name="daylight"/>: the sky's (<paramref name="sky"/>) at 1, the tunnel lamps' at 0.</summary>
        public static SphericalHarmonicsL2 Ambient(SphericalHarmonicsL2 sky, float daylight)
        {
            var lamp = new SphericalHarmonicsL2();
            lamp.AddAmbientLight(LampAmbient);
            return sky * daylight + lamp * (1f - daylight);
        }

        /// <summary>
        /// Every frame with the car's position (world) and the ground: the probe and the reflection of every car renderer, set
        /// again only when the daylight, the sky's ambient probe or the sky reflection changed (outside a tube that is a few times
        /// an hour: a property block on every car renderer every frame cost ~0.5 ms, 2026-12-09).
        /// </summary>
        public void Update(ILayeredGround ground, float3 car)
        {
            TunnelSpot spot = default;
            bool inTube = ground != null && ground.TunnelAt(car.xz, out spot);
            Daylight = DaylightAt(inTube, spot, car.y);
            var sky = RenderSettings.ambientProbe;
            Vector4 glossy = Shader.GetGlobalVector(GlossyHdrId);
            if (applied && Daylight == lastDaylight && glossy == lastGlossy && sky == lastSky) return;
            applied = true; lastDaylight = Daylight; lastGlossy = glossy; lastSky = sky;
            probe[0] = Ambient(sky, Daylight);
            foreach (var r in renderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);   // keeps what others set (CarEffects: the brake lights)
                block.CopySHCoefficientArraysFrom(probe);
                // The sky reflection (Forward+: the pipeline's fallback cube when no reflection probe covers the car); DecodeHDREnvironment's x is the multiplier.
                if (glossy.x > 0f) block.SetVector(GlossyHdrId, new Vector4(glossy.x * Daylight, glossy.y, glossy.z, glossy.w));
                r.SetPropertyBlock(block);
            }
        }
    }
}
