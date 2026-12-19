using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The picture behind the start screen while nothing is loaded (owner 2026-12-19: "Instead use a generated background image"): a
    /// fjord at dusk drawn in code, no data and no download. A sky from deep blue to a warm horizon with the low sun, four mountain
    /// ridges fading into the haze (snow on the far ones), a dark spruce shore, and the fjord mirroring it all with ripples. Drawn
    /// for the screen's own shape (heights scale with the picture's height, so a phone in portrait gets the same mountains, only
    /// fewer of them side by side) at most <see cref="MaxSide"/> pixels on the long side. Deterministic.
    /// </summary>
    public static class StartBackdrop
    {
        /// <summary>The long side of the picture at most (px); the UI stretches it to the screen.</summary>
        public const int MaxSide = 960;
        /// <summary>The fjord's surface, as a fraction of the height from the top.</summary>
        public const float Waterline = 0.64f;

        static readonly float3 SkyTop = new float3(0.07f, 0.11f, 0.24f), SkyMid = new float3(0.30f, 0.36f, 0.56f), Horizon = new float3(0.96f, 0.66f, 0.42f);
        static readonly float3 Sun = new float3(1f, 0.86f, 0.62f), Snow = new float3(0.93f, 0.90f, 0.95f);
        // Far to near: colour, ridge base (fraction of the height above the waterline), relief, feature size (in heights), seed.
        static readonly float3[] RidgeColour = { new float3(0.55f, 0.56f, 0.72f), new float3(0.36f, 0.40f, 0.56f), new float3(0.20f, 0.25f, 0.36f), new float3(0.06f, 0.10f, 0.10f) };
        static readonly float[] RidgeBase = { 0.12f, 0.08f, 0.04f, 0.01f }, RidgeRelief = { 0.30f, 0.24f, 0.16f, 0.06f }, RidgeScale = { 0.7f, 0.5f, 0.4f, 0.35f };
        /// <summary>How much the fjord's walls rise towards the picture's sides, per ridge (fraction of the height).</summary>
        static readonly float[] RidgeWall = { 0.02f, 0.06f, 0.20f, 0.20f };
        const float Snowline = 0.33f;
        const float SunX = 0.68f, SunY = 0.50f;

        /// <summary>A <paramref name="w"/> × <paramref name="h"/> texture of the picture (not readable, no mipmaps), for the start screen.</summary>
        public static Texture2D Texture(int w, int h)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = "StartBackdrop", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            t.SetPixels32(Pixels(w, h));
            t.Apply(false, true);
            return t;
        }

        /// <summary>The picture's pixels, bottom row first (Unity's texture order).</summary>
        public static Color32[] Pixels(int w, int h)
        {
            w = math.max(1, w); h = math.max(1, h);
            int n = RidgeColour.Length;
            // Each ridge's top per column, as a fraction of the height from the top (smaller = higher).
            var tops = new float[n * w];
            for (int r = 0; r < n; r++)
                for (int x = 0; x < w; x++)
                {
                    float u = (x - 0.5f * w) / h;   // in heights from the centre
                    float side = math.abs(2f * (x + 0.5f) / w - 1f);   // 0 mid-fjord, 1 at the picture's edges
                    float rise = RidgeBase[r] + RidgeRelief[r] * Ridged(u / RidgeScale[r], 17.3f * (r + 1)) + RidgeWall[r] * side * side * side * math.min(1f, 0.4f + 0.6f * w / h);
                    if (r == n - 1) rise += Trees(u, h);
                    tops[r * w + x] = Waterline - rise;
                }
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = (y + 0.5f) / h;   // from the top
                for (int x = 0; x < w; x++)
                {
                    float u = (x + 0.5f) / w;
                    float3 c;
                    if (v < Waterline) c = Land(x, v, u, w, h, tops);
                    else
                    {
                        // The fjord: the scene mirrored about the waterline, a little darker, broken by ripples that grow nearer.
                        float d = v - Waterline;
                        float ripple = 0.004f * (0.3f + 6f * d) * math.sin(d * h * 0.9f + 3f * Noise(u * w / 40f, 5f));
                        float mv = math.clamp(Waterline - d - ripple, 0f, Waterline - 1e-4f);
                        c = Land(x, mv, u, w, h, tops) * (0.72f - 0.35f * d) + new float3(0.01f, 0.03f, 0.05f);
                        float glint = math.exp(-math.pow((u - SunX) * w / h * 7f, 2f)) * math.saturate(math.sin(d * h * 1.7f + Noise(u * w / 9f, 9f) * 6f)) * 0.35f * (1f - 2f * d);
                        c += Sun * math.max(0f, glint);
                    }
                    // A soft vignette keeps the UI readable at the edges.
                    float2 q = new float2(u - 0.5f, v - 0.5f);
                    c *= 1f - 0.45f * math.saturate(math.dot(q, q) * 1.6f);
                    c = math.saturate(c);
                    px[(h - 1 - y) * w + x] = new Color32((byte)(c.x * 255f + 0.5f), (byte)(c.y * 255f + 0.5f), (byte)(c.z * 255f + 0.5f), 255);
                }
            }
            return px;
        }

        /// <summary>The colour above the water at height <paramref name="v"/> (fraction from the top) in column <paramref name="x"/>.</summary>
        static float3 Land(int x, float v, float u, int w, int h, float[] tops)
        {
            for (int r = RidgeColour.Length - 1; r >= 0; r--)   // nearest first: it hides the ones behind
            {
                float top = tops[r * w + x];
                if (v < top) continue;
                float haze = math.saturate((Waterline - v) / 0.35f) * (0.55f - 0.14f * r);   // higher up and further away: more haze
                float3 c = math.lerp(RidgeColour[r], Horizon * 0.8f + SkyMid * 0.2f, math.max(0f, haze));
                // The low sun (right of the middle) lights the faces turned to it: the slope of the ridge line, fading down the face.
                int k = math.max(2, w / 160);
                float slope = r == RidgeColour.Length - 1 ? 0f : (tops[r * w + math.min(w - 1, x + k)] - tops[r * w + math.max(0, x - k)]) * h / (2f * k);   // not the spruce tips
                float face = math.saturate(1f - (v - top) * h / (h * 0.12f));
                c *= 1f + 0.35f * math.clamp(slope * 1.5f, -1f, 1f) * face;
                // Snow on the high parts of the far ridges, with a ragged lower edge.
                if (r <= 1)
                {
                    float alt = Waterline - v;
                    float cover = math.saturate((alt - Snowline - 0.03f * (Noise(u * w / 7f, 3f + r) - 0.5f) - 0.02f * (1f - face)) * 60f);
                    c = math.lerp(c, math.lerp(Snow, Horizon, 0.3f) * (0.85f + 0.3f * math.clamp(slope * 1.5f, -1f, 1f)), cover * 0.9f);
                }
                return c;
            }
            return Sky(u, v, w, h);
        }

        static float3 Sky(float u, float v, int w, int h)
        {
            float t = math.saturate(v / Waterline);
            float3 c = t < 0.55f ? math.lerp(SkyTop, SkyMid, t / 0.55f) : math.lerp(SkyMid, Horizon, (t - 0.55f) / 0.45f);
            float dx = (u - SunX) * w / h, dy = v - SunY;
            float r2 = dx * dx + dy * dy;
            c += Sun * (0.55f * math.exp(-r2 * 30f) + 0.9f * math.exp(-r2 * 900f));
            return c;
        }

        /// <summary>Spruce tips along the near shore: narrow spikes of varying height (fraction of the height).</summary>
        static float Trees(float u, int h)
        {
            const float spacing = 0.011f;
            float k = math.floor(u / spacing), f = u / spacing - k;
            float tall = 0.012f + 0.03f * Hash(k * 1.7f + 3f) * math.saturate(Noise(u * 3f, 11f) * 1.6f - 0.2f);
            return tall * math.max(0f, 1f - math.abs(f - 0.5f) * 2.4f);
        }

        /// <summary>Sharp-crested peaks: 1 − |2n − 1| over three octaves, 0..1.</summary>
        static float Ridged(float x, float seed)
        {
            float sum = 0f, amp = 0.6f, freq = 1f, norm = 0f;
            for (int o = 0; o < 3; o++)
            {
                float n = 1f - math.abs(2f * Noise(x * freq, seed + o * 13f) - 1f);
                sum += amp * n * n; norm += amp;
                amp *= 0.45f; freq *= 2.3f;
            }
            return sum / norm;
        }

        /// <summary>Smooth 1-D value noise, 0..1.</summary>
        static float Noise(float x, float seed)
        {
            float i = math.floor(x), f = x - i;
            float s = f * f * (3f - 2f * f);
            return math.lerp(Hash(i + seed * 57.1f), Hash(i + 1f + seed * 57.1f), s);
        }

        static float Hash(float x) => math.frac(math.sin(x * 127.1f + 311.7f) * 43758.547f);
    }
}
