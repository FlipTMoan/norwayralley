using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The one small texture of wind on water (Water.shader <c>_WaterRipples</c>, tasks/plan_20261223_wind_and_trout.md): 128 × 128
    /// RGBA with mips (87 KB), made once in code. A tile that repeats without a seam: a sum of <see cref="Waves"/> sine waves with whole
    /// numbers of periods across it, the shorter the lower, spread ± 60° about +x = downwind. R, G = the slopes along and across the wind,
    /// B = the height, each as value = 0.5 + x / 6 with x of unit variance; the shader scales the slopes to the wind and stretches the tile
    /// to centimetre ripples, small waves and larger ones.
    /// </summary>
    public static class WaterRipples
    {
        public const int Size = 128;
        const int Waves = 40;
        static Texture2D texture;

        public static void Bind()
        {
            if (texture == null)
            {
                texture = new Texture2D(Size, Size, TextureFormat.RGBA32, true, true) { name = "WaterRipples", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4, hideFlags = HideFlags.HideAndDontSave };
                texture.SetPixels32(Build(Size));
                texture.Apply(true, true);
            }
            Shader.SetGlobalTexture("_WaterRipples", texture);
        }

        /// <summary>The tile's texels, row by row (x = downwind).</summary>
        public static Color32[] Build(int n)
        {
            var sx = new float[n * n]; var sy = new float[n * n]; var h = new float[n * n];
            var rng = new Unity.Mathematics.Random(20261223);
            for (int w = 0; w < Waves; w++)
            {
                // Wave numbers from 2 to ~20 periods a tile, evenly in their logarithm, so every octave has the same slope.
                float k = 2f * math.pow(10f, (w + rng.NextFloat()) / Waves);
                float a = math.radians(60f) * (rng.NextFloat() + rng.NextFloat() - 1f) * 1.4f;
                int kx = (int)math.round(k * math.cos(a)), ky = (int)math.round(k * math.sin(a));
                if (kx < 1) kx = 1;
                float len = math.sqrt(kx * kx + ky * ky), phase = rng.NextFloat() * 2f * math.PI;
                math.sincos(2f * math.PI * kx / n, out float ds, out float dc);
                for (int y = 0; y < n; y++)
                {
                    math.sincos(phase + 2f * math.PI * ky * y / n, out float s, out float c);
                    for (int x = 0; x < n; x++)
                    {
                        int i = y * n + x;
                        h[i] += s / len; sx[i] += c * kx / len; sy[i] += c * ky / len;
                        float t = s * dc + c * ds; c = c * dc - s * ds; s = t;   // the next texel without a sine
                    }
                }
            }
            var px = new Color32[n * n];
            Unit(sx); Unit(sy, 0.6f); Unit(h);
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(Pack(sx[i]), Pack(sy[i]), Pack(h[i]), 255);
            return px;
        }

        static byte Pack(float v) => (byte)math.round(math.saturate(0.5f + v / 6f) * 255f);

        static void Unit(float[] v, float rms = 1f)
        {
            double m = 0, q = 0;
            foreach (float x in v) m += x;
            m /= v.Length;
            foreach (float x in v) q += (x - m) * (x - m);
            float k = rms / (float)System.Math.Sqrt(q / v.Length);
            for (int i = 0; i < v.Length; i++) v[i] = (v[i] - (float)m) * k;
        }
    }
}
