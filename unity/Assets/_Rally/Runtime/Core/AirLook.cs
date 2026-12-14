using System;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>Slope mist (<see cref="AirLook.SlopeMist"/>): how much, the height of the band's middle (m above sea level) and its half thickness (m).</summary>
    public struct MistLook
    {
        public float Amount, BaseM, HalfThicknessM;
    }

    /// <summary>The colour grade of a moment (<see cref="AirLook.Grade"/>): URP split toning (gamma-space colours, 0.5 grey = none) and bloom.</summary>
    public struct GradeLook
    {
        public Color Shadows, Highlights;
        /// <summary>Split-toning balance, −100 (more shadows) … 100.</summary>
        public float Balance;
        public float BloomThreshold, BloomIntensity;
    }

    /// <summary>
    /// The air between the camera and the land (tasks/plan_20261212_sky.md), pure and tested: how hazy the clear air is
    /// (the aerosol / Mie scale of the Hillaire atmosphere, Presentation/AtmosphereLuts), how dark the cloud shadows sweeping
    /// the ground are, the mist bands on mountain slopes in humid weather (the same humidity and wind inputs as
    /// <see cref="GroundFog"/>), and the colour grade per time of day (warm highlights, cool shade, a little bloom on sunlit
    /// snow and water). Written to the scene by Presentation/SkyAndTime and Presentation/AtmospherePass.
    /// </summary>
    public static class AirLook
    {
        /// <summary>
        /// Aerosol (Mie) density relative to the reference atmosphere: about 0.8 in dry clear air (cold polar air, after a
        /// front), 1 when the humidity is unknown (climate, presets), up to ~2.4 in humid summer air near saturation; low cloud
        /// and rain add a little. Clamped to 0.5..3.
        /// </summary>
        public static float Haze(in WeatherState w)
        {
            float s = 1f;
            if (!float.IsNaN(w.Humidity)) s = Mathf.Lerp(0.8f, 2.4f, Smooth(0.45f, 0.97f, w.Humidity));
            s *= 1f + 0.35f * Mathf.Clamp01(w.Low);
            if (w.PrecipMmH > 0f) s *= 1f + 0.25f * Mathf.Clamp01(w.PrecipMmH / 2f);
            return Mathf.Clamp(s, 0.5f, 3f);
        }

        /// <summary>
        /// How much a cloud's shadow takes off the lit ground (0..~0.5): the direct sun's share of the light under broken cloud.
        /// None when the deck is closed (the whole scene is in the shade already, SceneLook dims the sun), with no deck, with the
        /// sun under ~2° (shadows too long to read) or at night.
        /// </summary>
        public static float CloudShadow(in CloudLook c, float sunElDeg)
        {
            if (!(c.Deck > 0f)) return 0f;
            return 0.5f * (1f - Mathf.Clamp01(c.Overcast)) * Smooth(2f, 15f, sunElDeg) * Smooth(0.02f, 0.15f, c.Deck);
        }

        /// <summary>
        /// Mist bands clinging to the mountain sides (the Vestland look): near-saturated air (humidity over ~85 %), low cloud or
        /// rain about, little wind; never in fog weather (the fog is there already). The band lies at the cloud base over the
        /// valley: about 125 m per °C of dew-point spread (the lifting condensation level), from the temperature and humidity
        /// when known, at least 150 m and at most 900 m over <paramref name="valleyM"/>. Unknown humidity (climate, presets):
        /// none. <paramref name="forced"/> (the link's <c>&amp;mist=</c>) sets the amount, with an 85 % air if none is known.
        /// </summary>
        public static MistLook SlopeMist(in WeatherState w, float valleyM, float? forced = null)
        {
            float rh = float.IsNaN(w.Humidity) ? (forced != null ? 0.85f : float.NaN) : Mathf.Clamp01(w.Humidity);
            if (float.IsNaN(rh)) return default;
            float wind = float.IsNaN(w.WindMs) ? 2f : w.WindMs;
            float wet = Mathf.Max(Smooth(0.1f, 0.5f, w.Low), w.PrecipMmH > 0.2f ? 0.7f : 0f);
            float amount = forced ?? Smooth(0.83f, 0.97f, rh) * (1f - Smooth(5f, 10f, wind)) * wet * (1f - Smooth(0.2f, 0.6f, w.Fog));
            float spread = DewPointSpread(w.TempC, rh);
            var m = new MistLook
            {
                Amount = Mathf.Clamp01(amount),
                BaseM = valleyM + Mathf.Clamp(125f * spread, 150f, 900f),
                HalfThicknessM = Mathf.Lerp(50f, 120f, Mathf.Clamp01(w.Low)),
            };
            return m;
        }

        /// <summary>
        /// How much of the style's height fog (the low haze over fjords and valley floors, WorldStyleSO.HeightFogDensity: TerrainClipmap,
        /// TerrainFar, trees and plants) the weather takes away, 0 (all of it shows) … 1 (none). The haze is water in the air: little in
        /// clear dry air (the aerial perspective draws the clear air's own haze), the full amount in near-saturated air, under a low
        /// deck, in rain, in fog weather and when ground fog lies (<paramref name="groundFog"/>, Core/GroundFog). Unknown humidity
        /// (the chosen skies, the climate): a light haze, a little more under a low deck.
        /// </summary>
        public static float HeightFogThin(in WeatherState w, float groundFog = 0f)
        {
            float humid = float.IsNaN(w.Humidity) ? 0.2f : Smooth(0.6f, 0.97f, w.Humidity);
            float haze = Mathf.Max(humid, 0.7f * Smooth(0.3f, 0.95f, w.Low));
            haze = Mathf.Max(haze, Mathf.Clamp01(w.Fog));
            if (w.PrecipMmH > 0.2f) haze = Mathf.Max(haze, 0.6f);
            haze = Mathf.Max(haze, Mathf.Clamp01(groundFog));
            return 1f - Mathf.Clamp(haze, MinHeightFog, 1f);
        }

        /// <summary>The least share of the style's height fog any weather keeps (the far valleys never quite lose their haze).</summary>
        public const float MinHeightFog = 0.15f;

        /// <summary>Temperature minus dew point (°C) by the Magnus formula; with no temperature, ~1 °C per 5 % of humidity under 100 %.</summary>
        public static float DewPointSpread(float tempC, float rh)
        {
            rh = Mathf.Clamp(rh, 0.01f, 1f);
            if (float.IsNaN(tempC)) return (1f - rh) * 20f;
            const float a = 17.62f, b = 243.12f;
            float g = Mathf.Log(rh) + a * tempC / (b + tempC);
            float dew = b * g / (a - g);
            return Mathf.Max(0f, tempC - dew);
        }

        /// <summary>
        /// The grade of a moment: highlights warm and shade cool by a little, most at a low sun (golden hour, 0–12°), less at
        /// noon and under cloud (flat light has no warm/cool split), cool and faint at night. Bloom: only what is brighter than
        /// sunlit snow's average (threshold ~1.1: glints on water, the sun, snow in full sun) at about <paramref name="bloom"/>,
        /// a little more at a low sun, at night a lower threshold so lamps and lit windows glow. <paramref name="bloom"/> is the
        /// style's intensity (WorldStyleSO.BloomIntensity).
        /// </summary>
        public static GradeLook Grade(float sunElDeg, float blocking, float bloom)
        {
            float day = Smooth(-6f, 4f, sunElDeg);
            float golden = Smooth(-2f, 3f, sunElDeg) * (1f - Smooth(8f, 20f, sunElDeg));
            float clear = 1f - 0.75f * Mathf.Clamp01(blocking);
            float warm = day * clear * Mathf.Lerp(0.35f, 1f, golden);
            float cool = Mathf.Lerp(0.35f, 1f, day) * Mathf.Lerp(1f, 0.5f, Mathf.Clamp01(blocking));
            var g = new GradeLook
            {
                Highlights = new Color(0.5f + 0.10f * warm, 0.5f + 0.03f * warm, 0.5f - 0.08f * warm),
                Shadows = new Color(0.5f - 0.05f * cool, 0.5f + 0.005f * cool, 0.5f + 0.07f * cool),
                Balance = Mathf.Lerp(-20f, 0f, day),
                BloomThreshold = Mathf.Lerp(0.8f, 1.1f, day),
                BloomIntensity = Mathf.Max(0f, bloom) * (1f + 0.3f * golden * clear),
            };
            return g;
        }

        /// <summary>
        /// The cloud base (m above sea level) over ground at <paramref name="groundM"/>: the lifting condensation level, about
        /// 125 m per °C of dew-point spread, kept to 500–2500 m over the ground; 1200 m when the humidity is unknown.
        /// </summary>
        public static float CloudBaseM(in WeatherState w, float groundM)
        {
            if (float.IsNaN(w.Humidity)) return groundM + 1200f;
            return groundM + Mathf.Clamp(125f * DewPointSpread(w.TempC, w.Humidity), 500f, 2500f);
        }

        /// <summary>
        /// The cloud-shadow and mist noise (Presentation/SkyAndTime makes a texture of it once): <paramref name="size"/>² texels
        /// of value-noise fBm, periodic over the texture (it tiles with no seam), five octaves from 4 to 64 cells, then
        /// rank-equalised so the values are evenly spread over 0..255: a threshold of 1 − c covers the share c of the ground,
        /// which ties the shadows' cover to the deck's (CloudLook.Deck). Deterministic for a seed.
        /// </summary>
        public static byte[] CloudNoise(int size, int seed)
        {
            int n = size * size;
            var v = new float[n];
            for (int o = 0; o < 5; o++)
            {
                int cells = 4 << o;
                float amp = Mathf.Pow(0.5f, o);
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float fx = (float)x * cells / size, fy = (float)y * cells / size;
                    int x0 = (int)fx, y0 = (int)fy;
                    float tx = fx - x0, ty = fy - y0;
                    tx = tx * tx * (3f - 2f * tx); ty = ty * ty * (3f - 2f * ty);
                    int x1 = (x0 + 1) % cells, y1 = (y0 + 1) % cells;
                    float a = Lattice(x0, y0, o, seed), b = Lattice(x1, y0, o, seed), c = Lattice(x0, y1, o, seed), d = Lattice(x1, y1, o, seed);
                    v[y * size + x] += amp * Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
                }
            }
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            System.Array.Sort(v.Clone() as float[], order);
            var bytes = new byte[n];
            for (int r = 0; r < n; r++) bytes[order[r]] = (byte)(r * 256L / n);
            return bytes;
        }

        static float Lattice(int x, int y, int octave, int seed)
        {
            uint h = (uint)(x * 374761393 + y * 668265263 + octave * 2147483647 + seed * 144665);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }

        /// <summary>Debug: <c>&amp;atmo=0</c> in the link draws the old sky and fog (no LUT sky, no aerial perspective, cloud shadows or mist): A/B in one build.</summary>
        public static bool OffByQuery(string query) => HasPart(query, "atmo=0") || HasPart(query, "atmo=off");

        /// <summary>The link's <c>&amp;mist=0..1</c> (screenshots, tests), null when absent.</summary>
        public static float? MistByQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("mist=", StringComparison.Ordinal)) continue;
                var v = part.Substring(5);
                if (v == "on") return 1f;
                if (v == "off") return 0f;
                if (float.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) && f >= 0f) return Mathf.Clamp01(f);
            }
            return null;
        }

        static bool HasPart(string query, string p)
        {
            if (string.IsNullOrEmpty(query)) return false;
            foreach (var part in query.TrimStart('?').Split('&')) if (part == p) return true;
            return false;
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }
    }
}
