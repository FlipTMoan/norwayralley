using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// Everything the light of a moment decides, worked out once (<see cref="SceneLook.Evaluate"/>) and written to the
    /// scene by one owner (Rally.Presentation.SkyAndTime): the sun light, the trilight ambient, fog, the sky shader's
    /// globals, the post exposure and whether the headlight beams show. <see cref="Current"/> is the last state applied.
    /// </summary>
    public struct SceneState
    {
        public Sun Sun;
        public DayPhase Phase;
        /// <summary>Unit vector towards the sun (Unity world: +z north, +x east, +y up), from the apparent elevation.</summary>
        public Vector3 ToSun;
        public Color SunColor;
        public float SunIntensity, ShadowStrength;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        public Color FogColor;
        /// <summary>Rally/Sky: the light the atmosphere scatters (rgb × intensity) and 0 (night, stars) … 1 (day).</summary>
        public Color SkyLight;
        public float SkyDay;
        /// <summary>Stops the sky is taken down to make up for half the post exposure: the night sky stays dark while the ground is lifted.</summary>
        public float SkyDim;
        /// <summary>Scene brightness as a camera exposure value (noon ~14, civil dusk ~5, night −1) and the post exposure (stops) that keeps night readable.</summary>
        public float ExposureEv, PostExposure;
        /// <summary>Dipped headlights are always on (Norwegian law); their beams only show when it is dark enough.</summary>
        public bool HeadlightBeams;
        /// <summary>Scale of the sky's reflections (water, car paint): they must not shine with a noon sky at night.</summary>
        public float Reflection;

        /// <summary>The state applied to the scene last (default: zeros, no beams).</summary>
        public static SceneState Current;
    }

    /// <summary>The day colours the look scales: the realistic preset's ambient and fog.</summary>
    public struct DayPalette
    {
        public Color AmbientSky, AmbientEquator, AmbientGround, Fog;
        public static DayPalette Default => new DayPalette
        {
            AmbientSky = new Color(0.50f, 0.60f, 0.78f),
            AmbientEquator = new Color(0.42f, 0.45f, 0.44f),
            AmbientGround = new Color(0.24f, 0.22f, 0.17f),
            Fog = new Color(0.72f, 0.78f, 0.85f),
        };
    }

    /// <summary>
    /// The clear-sky look of a sun position (the prototype's clear_light(), tasks/proto/scene_state.py): pure, no Unity objects
    /// touched, so it is table-tested. Weather (phase 2) and seasons (phase 3) come in as further inputs later.
    /// </summary>
    public static class SceneLook
    {
        public const float NoonIntensity = 2.2f;
        /// <summary>Night ambient never falls under this share of the day's, so a dark forest is never pure black.</summary>
        public const float AmbientFloor = 0.08f;
        /// <summary>Beams show below this exposure value (the sun about 2° up on a clear day).</summary>
        public const float BeamsBelowEv = 9f;
        /// <summary>Post exposure at most this many stops up at night: dark but readable.</summary>
        public const float MaxPostExposure = 2.8f;

        static readonly Color NightFog = new Color(0.030f, 0.038f, 0.062f);
        static readonly Color TwilightWarm = new Color(0.95f, 0.58f, 0.36f);
        static readonly Color NightTint = new Color(0.45f, 0.58f, 1.0f);

        public static SceneState Evaluate(in Sun sun, in DayPalette day)
        {
            float el = (float)sun.Apparent;
            var s = new SceneState { Sun = sun, Phase = SunPosition.PhaseOf(sun.Apparent) };
            float er = el * Mathf.Deg2Rad, ar = (float)sun.Azimuth * Mathf.Deg2Rad;
            s.ToSun = new Vector3(Mathf.Cos(er) * Mathf.Sin(ar), Mathf.Sin(er), Mathf.Cos(er) * Mathf.Cos(ar));

            // Sun colour: the blue and green are thinned along the air mass (Kasten-Young) relative to the zenith: white
            // at noon, gold at 5°, orange-red on the horizon. Intensity fades to 0 as the disc sets (−0.833°).
            float am = AirMass(Mathf.Max(el, 0f));
            float k = am - 1f;
            s.SunColor = new Color(1f, 0.985f * Mathf.Exp(-0.035f * k), 0.95f * Mathf.Exp(-0.07f * k));
            s.SunIntensity = NoonIntensity * Smooth(-0.833f, 10f, el) * Mathf.Exp(-0.03f * k);
            s.ShadowStrength = Smooth(0f, 2f, el);   // long shadows under 2° alias with 4 cascades: fade them out

            // Ambient: the day's trilight scaled from the night floor to 1, bluer as the sun goes down.
            float amb = Mathf.Lerp(AmbientFloor, 1f, Smooth(-12f, 12f, el));
            var tint = Color.Lerp(NightTint, Color.white, Smooth(-8f, 5f, el));
            s.AmbientSky = day.AmbientSky * tint * amb;
            s.AmbientEquator = day.AmbientEquator * tint * amb;
            s.AmbientGround = day.AmbientGround * tint * amb;

            // Fog = the horizon: the day colour, a warm band around sunrise and sunset, deep blue at night (no feedback
            // on its own previous value, so it always comes back to the day colour).
            float d = Smooth(-12f, 8f, el);
            float band = Smooth(-8f, 0f, el) * (1f - Smooth(2f, 15f, el));
            var fog = Color.Lerp(NightFog, day.Fog, d);
            s.FogColor = Color.Lerp(fog, TwilightWarm * Mathf.Max(fog.maxColorComponent, 0.05f), 0.45f * band);

            // Sky: the atmosphere keeps scattering light through civil twilight (the shader thins it itself), stars fade in.
            // Its colour stops reddening at 6° (the shader's Rayleigh term reddens the sky by the sun itself; a red source
            // would leave no blue for the twilight zenith).
            float ks = AirMass(Mathf.Max(el, 6f)) - 1f;
            s.SkyLight = new Color(1f, 0.985f * Mathf.Exp(-0.035f * ks), 0.95f * Mathf.Exp(-0.07f * ks)) * (NoonIntensity * Smooth(-12f, 4f, el));
            s.SkyDay = Smooth(-14f, 2f, el);

            s.ExposureEv = Mathf.Lerp(-1f, 14f, Smooth(-14f, 12f, el));
            s.PostExposure = Mathf.Clamp((13f - s.ExposureEv) * 0.2f, 0f, MaxPostExposure);
            s.SkyDim = 0.5f * s.PostExposure;
            s.HeadlightBeams = s.ExposureEv < BeamsBelowEv;
            s.Reflection = amb;
            return s;
        }

        /// <summary>Relative air mass at an elevation (Kasten and Young 1989): 1 overhead, about 38 on the horizon.</summary>
        public static float AirMass(float elevationDeg)
        {
            float z = 90f - elevationDeg;
            return 1f / (Mathf.Cos(z * Mathf.Deg2Rad) + 0.50572f * Mathf.Pow(96.07995f - z, -1.6364f));
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
