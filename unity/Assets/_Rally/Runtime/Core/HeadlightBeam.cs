using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// The headlight beams, every number in one place (owner 2026-12-10: "the headlights must light up the road a couple of
    /// hundred meters"). <c>CarEffects</c> makes the two spot lights from the beam settings; the world's
    /// own shaders (road, terrain, verges, signs, houses, trees, animals, tunnels: AdditionalLights.hlsl) shape every spot light
    /// with <see cref="Lit"/>, published to them as <see cref="ShaderParams"/>.
    /// Why not plain 1/d²: on the road the lamp sits ~0.7 m up, so the light comes in at a grazing angle (cos ≈ 0.7/d) and with
    /// 1/d² it falls as 1/d³, nothing at 100 m. A real headlight puts most of its light just under the horizon to make up for
    /// that; here the falloff is flatter (half brightness at <see cref="ReachFraction"/> of the range), the grazing term is
    /// softened (<see cref="Wrap"/>), the light ends smoothly at the range, and nothing is brighter than at the car (no blow-out
    /// in the first metres). Light above the beam axis fades (<see cref="CutSoftDeg"/>): the dipped beam, aimed lower, stops at
    /// about the horizon. Car paint (URP Lit) keeps Unity's 1/d²; both agree at <see cref="RefDistance"/>.
    /// </summary>
    public static class HeadlightBeam
    {
        public readonly struct Setting
        {
            /// <summary>Spot intensity, range (m: the light ends here), outer and inner cone (degrees), aim down and out (degrees).</summary>
            public readonly float Intensity, Range, SpotAngle, InnerAngle, Pitch, Toe;
            public Setting(float intensity, float range, float spot, float inner, float pitch, float toe)
            { Intensity = intensity; Range = range; SpotAngle = spot; InnerAngle = inner; Pitch = pitch; Toe = toe; }
        }

        /// <summary>Dipped beam (nærlys): wide, aimed 2.1° down, the road visible to about 100 m. A little longer since 2026-12-27 (185, 130 m, 2.5°), when it became the light one meets others with: the road beside a meeting car at 50 m must be seen.</summary>
        public static readonly Setting Dipped = new Setting(205f, 150f, 80f, 30f, 2.1f, 4f);
        /// <summary>High beam (fjernlys/langlys): narrower, aimed almost level, the road visible to about 200 m and fading out by 300 m.</summary>
        public static readonly Setting High = new Setting(230f, 300f, 62f, 22f, 0.6f, 2f);

        /// <summary>Half brightness at this fraction of the range (dipped 50 m, high 100 m).</summary>
        public const float ReachFraction = 1f / 3f;
        /// <summary>The light fades out from this fraction of the range to the range.</summary>
        public const float FadeFrom = 0.7f;
        /// <summary>Softened grazing: a surface the light skims gets about Wrap/(1+Wrap) of a face-on one (physically ~0).</summary>
        public const float Wrap = 0.35f;
        /// <summary>At this distance (m) a face-on surface gets what Unity's 1/d² gives car paint; nearer it is no brighter.</summary>
        public const float RefDistance = 20f;
        /// <summary>Light above the beam axis halves this many degrees above it.</summary>
        public const float CutSoftDeg = 3f;

        /// <summary>_RallyHeadlight: x 1/ReachFraction², y FadeFrom, z Wrap, w 1/RefDistance².</summary>
        public static Vector4 ShaderParams => new Vector4(1f / (ReachFraction * ReachFraction), FadeFrom, Wrap, 1f / (RefDistance * RefDistance));
        /// <summary>_RallyHeadlightCut: 1/softness² of the cut above the axis (radians).</summary>
        public static float CutParam { get { float s = CutSoftDeg * Mathf.Deg2Rad; return 1f / (s * s); } }

        static readonly int ParamsId = Shader.PropertyToID("_RallyHeadlight"), CutId = Shader.PropertyToID("_RallyHeadlightCut");

        /// <summary>Hands the shaping to the shaders (cheap; CarEffects calls it when a car starts).</summary>
        public static void Publish()
        {
            Shader.SetGlobalVector(ParamsId, ShaderParams);
            Shader.SetGlobalFloat(CutId, CutParam);
        }

        /// <summary>
        /// What a surface at <paramref name="point"/> with <paramref name="normal"/> receives from one lamp, per unit of the light's
        /// colour × intensity: the C# twin of the spot path in AdditionalLights.hlsl (keep them the same).
        /// </summary>
        public static float Lit(Vector3 lamp, Vector3 forward, in Setting beam, Vector3 point, Vector3 normal)
        {
            Vector3 v = lamp - point;
            float d = v.magnitude;
            if (d < 1e-4f) return 0f;
            Vector3 l = v / d;
            float u = d / beam.Range;
            float reach = 1f / (1f + u * u / (ReachFraction * ReachFraction));
            float fade = 1f - SmoothStep(FadeFrom, 1f, u);
            float above = Mathf.Max(0f, -l.y - forward.y);                      // radians (small) above the beam axis
            float cut = 1f / (1f + above * above * CutParam);
            float lambert = Mathf.Clamp01((Vector3.Dot(normal, l) + Wrap) / (1f + Wrap));
            return reach * fade * Cone(forward, l, beam) * cut * lambert / (RefDistance * RefDistance);
        }

        /// <summary>URP's spot falloff (AngleAttenuation), from the cone angles.</summary>
        public static float Cone(Vector3 forward, Vector3 toLight, in Setting beam)
        {
            float cosOuter = Mathf.Cos(beam.SpotAngle * 0.5f * Mathf.Deg2Rad), cosInner = Mathf.Cos(beam.InnerAngle * 0.5f * Mathf.Deg2Rad);
            float a = Mathf.Clamp01((Vector3.Dot(-forward, toLight) - cosOuter) / Mathf.Max(0.001f, cosInner - cosOuter));
            return a * a;
        }

        /// <summary>The lamp's forward for a beam on a level car facing +z (side -1 left, +1 right).</summary>
        public static Vector3 Forward(in Setting beam, int side) => Quaternion.Euler(beam.Pitch, side * beam.Toe, 0f) * Vector3.forward;

        static float SmoothStep(float a, float b, float x) { float t = Mathf.Clamp01((x - a) / (b - a)); return t * t * (3f - 2f * t); }
    }
}
