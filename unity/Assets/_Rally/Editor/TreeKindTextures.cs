using System;
using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

namespace Rally.Editor
{
    /// <summary>
    /// The leaves of the characteristic trees (Editor/TreeKindBuilder), one atlas of 1024², 2 × 4 cells of 512 × 256 in the order of <see cref="TreeBuilder.Forms"/>: silver
    /// birch (hanging twigs, small pointed leaves), aspen (round leaves), rowan (feathered leaves, berries), goat willow (oval, grey-green), grey alder (dense, dark,
    /// blunt), oak (lobed leaves in bunches), ash (long feathered leaves, open), maple (large leaves with five points). Laid out like every foliage card: the twig's base
    /// at the left edge, half way up, its tip to the right. The greens are those of trees in photos
    /// (tasks/report_20261226_natural_colours.md) and a third brighter, for a crown shades itself; so no gain is needed.
    /// </summary>
    public static class KindLeaves
    {
        public const int Size = 1024, CellW = 512, CellH = 256;

        /// <summary>A colour from its linear brightness and its red and blue as shares of the green.</summary>
        static Color G(float y, float red, float blue)
        {
            float g = y / (0.2126f * red + 0.7152f + 0.0722f * blue);
            return new Color(Mathf.Pow(g * red, 1 / 2.2f), Mathf.Pow(g, 1 / 2.2f), Mathf.Pow(g * blue, 1 / 2.2f), 1);
        }

        static float R(Random r, float a, float b) => a + (float)r.NextDouble() * (b - a);
        static Vector2 Rot(Vector2 v, float deg) { float a = deg * Mathf.Deg2Rad, c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c); }

        /// <summary>Draws one leaf at its stalk's foot, along a direction, with a colour and a height; false when it would leave the cell.</summary>
        delegate void LeafAt(Canvas c, Random r, Vector2 at, Vector2 dir, Color col, float h);

        struct Look
        {
            public float Dark, Light, Red, Blue;      // linear brightness of shaded and lit leaves, red and blue of the green
            public float Size, Dense, Puff, Spread;   // leaf length (px), leaves per puff area, puff radius, how wide the twigs fan out
            public int Stems, Depth;
            public Color Twig;
        }

        public static void Paint(Canvas c)
        {
            var brown = new Color(0.22f, 0.16f, 0.14f); var grey = new Color(0.33f, 0.31f, 0.26f);
            Hanging(c, 0, new Look { Dark = 0.069f, Light = 0.156f, Red = 0.80f, Blue = 0.28f, Size = 11f, Twig = brown });
            Cloud(c, 1, new Look { Dark = 0.075f, Light = 0.169f, Red = 0.75f, Blue = 0.30f, Size = 15f, Dense = 0.020f, Puff = 38f, Spread = 25f, Stems = 4, Depth = 2, Twig = grey },
                (cv, r, at, d, col, h) => cv.Leaf(at, d, 15f, 15.5f * R(r, 0.9f, 1.05f), col, h));
            Cloud(c, 2, new Look { Dark = 0.068f, Light = 0.142f, Red = 0.72f, Blue = 0.30f, Size = 46f, Dense = 0.0042f, Puff = 46f, Spread = 25f, Stems = 4, Depth = 1, Twig = brown },
                (cv, r, at, d, col, h) => Feather(cv, r, at, d, 46f, 7, 13.5f, 0.36f, col, h), berries: true);
            Cloud(c, 3, new Look { Dark = 0.075f, Light = 0.163f, Red = 0.82f, Blue = 0.36f, Size = 18f, Dense = 0.017f, Puff = 38f, Spread = 23f, Stems = 5, Depth = 2, Twig = grey },
                (cv, r, at, d, col, h) => cv.Leaf(at, d, 19f, 9.5f, r.NextDouble() < 0.2 ? Color.Lerp(col, new Color(0.62f, 0.66f, 0.56f), 0.5f) : col, h));   // some show their pale felt side
            Cloud(c, 4, new Look { Dark = 0.056f, Light = 0.119f, Red = 0.74f, Blue = 0.28f, Size = 17f, Dense = 0.021f, Puff = 42f, Spread = 26f, Stems = 4, Depth = 2, Twig = brown },
                (cv, r, at, d, col, h) => cv.Leaf(at, d, 18f, 14.5f, col, h));
            Cloud(c, 5, new Look { Dark = 0.074f, Light = 0.181f, Red = 0.74f, Blue = 0.27f, Size = 26f, Dense = 0.0125f, Puff = 44f, Spread = 27f, Stems = 4, Depth = 1, Twig = grey },
                (cv, r, at, d, col, h) => Lobed(cv, at, d, 27f, col, h));
            Cloud(c, 6, new Look { Dark = 0.074f, Light = 0.162f, Red = 0.74f, Blue = 0.28f, Size = 64f, Dense = 0.0022f, Puff = 50f, Spread = 26f, Stems = 4, Depth = 1, Twig = grey },
                (cv, r, at, d, col, h) => Feather(cv, r, at, d, 62f, 5, 23f, 0.34f, col, h));
            Cloud(c, 7, new Look { Dark = 0.077f, Light = 0.182f, Red = 0.78f, Blue = 0.24f, Size = 34f, Dense = 0.0098f, Puff = 46f, Spread = 26f, Stems = 4, Depth = 1, Twig = brown },
                (cv, r, at, d, col, h) => Palm(cv, r, at, d, 32f, col, h));
        }

        static Vector2 Origin(int cell) => new Vector2((cell & 1) * CellW, (cell >> 1) * CellH + CellH / 2);

        /// <summary>A ragged cloud of foliage: twigs fan out from the base and fork, each end with its puff of leaves, shaded ones behind and lit ones in front.</summary>
        static void Cloud(Canvas c, int cell, Look k, LeafAt leaf, bool berries = false)
        {
            var r = new Random(700 + cell); var o = Origin(cell);
            var puffs = new List<(Vector2 at, float radius)>();
            void Fork(Vector2 a, float deg, float len, float w, int depth)
            {
                var b = a + Rot(Vector2.right, deg) * len;
                b.x = Mathf.Min(b.x, 452); b.y = Mathf.Clamp(b.y, -84, 84);
                c.Stroke(o + a, o + b, w, w * 0.6f, k.Twig, 0.5f);
                puffs.Add((depth == 0 ? b : Vector2.Lerp(a, b, R(r, 0.6f, 0.95f)), k.Puff * R(r, 0.75f, 1.2f) * (depth == 0 ? 1f : 0.85f)));
                if (depth == 0) return;
                int n = 2 + (r.NextDouble() < 0.6 ? 1 : 0);
                for (int q = 0; q < n; q++) Fork(Vector2.Lerp(a, b, 0.5f + 0.5f * q / (n - 1)), deg * 0.6f + (q - (n - 1) * 0.5f) * R(r, 38, 60) + R(r, -10, 10), len * R(r, 0.5f, 0.75f), w * 0.65f, depth - 1);
            }
            for (int s = 0; s < k.Stems; s++) Fork(new Vector2(3, 0), (s - (k.Stems - 1) * 0.5f) * k.Spread + R(r, -7, 7), R(r, 170, 250) * (s == 0 || s == k.Stems - 1 ? 0.75f : 1f), 3f, k.Depth);
            for (int layer = 0; layer < 2; layer++)
                foreach (var (at, radius) in puffs)
                {
                    int leaves = Mathf.Max(1, (int)(radius * radius * k.Dense * (layer == 0 ? 0.7f : 1f) + (float)r.NextDouble()));
                    for (int q = 0; q < leaves; q++)
                    {
                        float ang = R(r, 0, 360), d = radius * Mathf.Pow((float)r.NextDouble(), 0.6f) * (layer == 0 ? 0.85f : 1.1f);
                        var p = at + Rot(Vector2.right, ang) * d; var ld = Rot(Vector2.right, ang * 0.5f + R(r, -110, 110));
                        if (!Inside(p, 4) || !Inside(p + ld * k.Size, k.Size * 0.35f)) continue;
                        // An oval with a ragged edge: a cell filled to its corners is a plank on the far trees' large cards.
                        float along = p.x / 250f - 1f, across = p.y / 122f;
                        if (Mathf.Abs(along * along * along) + Mathf.Abs(across * across * across) > R(r, 0.45f, 0.95f)) continue;
                        float light = Mathf.Clamp01(0.4f + 0.45f * (p.y - at.y) / radius + R(r, -0.3f, 0.35f)) * (layer == 0 ? 0.35f : 1f);
                        leaf(c, r, o + p, ld, G(Mathf.Lerp(k.Dark, k.Light, light), k.Red + R(r, -0.05f, 0.08f), k.Blue), layer == 0 ? 0.6f : 1f);
                    }
                }
            if (berries) for (int q = 1; q < puffs.Count; q += 4) if (Inside(puffs[q].at, 34)) Berries(c, r, o + puffs[q].at + new Vector2(R(r, -10, 14), R(r, -14, 4)));
        }

        static bool Inside(Vector2 p, float pad) => p.x > 3 + pad && p.x < CellW - 4 - pad && p.y > -CellH / 2 + 3 + pad && p.y < CellH / 2 - 3 - pad;

        /// <summary>Silver birch: long thin twigs side by side from the bough outward, small pointed leaves on both sides (the card hangs, so they are its curtain).</summary>
        static void Hanging(Canvas c, int cell, Look k)
        {
            var r = new Random(700 + cell); var o = Origin(cell);
            for (int layer = 0; layer < 2; layer++)
                for (int s = 0; s < 13; s++)
                {
                    float y = Mathf.Lerp(-96, 96, (s + R(r, 0.2f, 0.8f)) / 13f), x0 = 6 + Mathf.Abs(y) * R(r, 0.1f, 0.7f), len = R(r, 270, 490) * (1 - 0.25f * Mathf.Abs(y) / 100f), wave = R(r, 3, 9), ph = R(r, 0, 6);
                    Vector2 P(float t) => new Vector2(Mathf.Min(x0 + t * len, 500), y * Mathf.Lerp(0.55f, 1f, t) + Mathf.Sin(t * 5 + ph) * wave);
                    for (int i = 0; i < 10; i++) c.Stroke(o + P(i / 10f), o + P((i + 1) / 10f), 1.7f - i * 0.08f, 1.6f - i * 0.08f, k.Twig, 0.4f);
                    for (float t = 0.05f; t < 1f; t += R(r, 0.012f, 0.026f))
                    {
                        var p = P(t) + new Vector2(0, R(r, -3, 3)); var d = Rot(Vector2.right, (r.NextDouble() < 0.5 ? -1 : 1) * R(r, 15, 80));
                        if (!Inside(p + d * k.Size, 3)) continue;
                        float light = Mathf.Clamp01(R(r, 0.1f, 1f)) * (layer == 0 ? 0.35f : 1f);
                        c.Leaf(o + p, d, k.Size * R(r, 0.85f, 1.25f), k.Size * 0.72f, G(Mathf.Lerp(k.Dark, k.Light, light), k.Red + R(r, -0.05f, 0.08f), k.Blue), layer == 0 ? 0.6f : 1f);
                    }
                }
        }

        /// <summary>A feathered leaf: a stalk with pairs of narrow leaflets and one at its end (rowan, ash).</summary>
        static void Feather(Canvas c, Random r, Vector2 at, Vector2 d, float length, int pairs, float leaflet, float narrow, Color col, float h)
        {
            var side = new Vector2(-d.y, d.x);
            c.Stroke(at, at + d * length, 1.3f, 0.9f, ProcTex.Mul(col, 0.9f), 0.5f);
            for (int q = 0; q < pairs; q++)
            {
                float t = Mathf.Lerp(0.25f, 0.93f, q / (float)(pairs - 1)), s = leaflet * (1f - 0.35f * Mathf.Abs(t - 0.6f));
                foreach (int sg in new[] { -1, 1 }) c.Leaf(at + d * length * t, side * sg + d * 0.45f, s, s * narrow, ProcTex.Mul(col, R(r, 0.92f, 1.06f)), h);
            }
            c.Leaf(at + d * length, d, leaflet, leaflet * narrow, col, h);
        }

        /// <summary>An oak leaf: a midrib with four pairs of round lobes, widest beyond the middle.</summary>
        static void Lobed(Canvas c, Vector2 at, Vector2 d, float length, Color col, float h)
        {
            var side = new Vector2(-d.y, d.x);
            c.Leaf(at, d, length, length * 0.36f, col, h);
            for (int q = 0; q < 4; q++)
            {
                float t = 0.2f + q * 0.19f, s = length * (0.2f + 0.16f * Mathf.Sin(Mathf.PI * Mathf.Min(1f, t + 0.1f)));
                foreach (int sg in new[] { -1, 1 }) c.Leaf(at + d * length * t, side * sg + d * 0.55f, s, s * 0.75f, col, h);
            }
        }

        /// <summary>A maple leaf: five points from the stalk's foot.</summary>
        static void Palm(Canvas c, Random r, Vector2 at, Vector2 d, float length, Color col, float h)
        {
            var foot = at + d * length * 0.15f;
            for (int q = -2; q <= 2; q++) c.Leaf(foot, Rot(d, q * 43f), length * (q == 0 ? 0.85f : Mathf.Abs(q) == 1 ? 0.72f : 0.45f), length * 0.42f, ProcTex.Mul(col, R(r, 0.95f, 1.04f)), h);
        }

        /// <summary>Rowan berries: flat red bunches some 12 cm wide at the twigs' ends (Rally/Tree shows them green until August, _Berries).</summary>
        static void Berries(Canvas c, Random r, Vector2 at)
        {
            for (int q = 0; q < 62; q++)
            {
                var p = at + Rot(Vector2.right, R(r, 0, 360)) * Mathf.Sqrt((float)r.NextDouble()) * new Vector2(29, 17);
                c.Leaf(p - new Vector2(3f, 0), Vector2.right, 6.5f, 7.5f, Color.Lerp(new Color(0.66f, 0.10f, 0.04f), new Color(0.88f, 0.24f, 0.07f), (float)r.NextDouble()), 1f);
            }
        }

        /// <summary>
        /// Bark of the old broadleaf trees, 512² like BarkTextures: left half oak (deep rough furrows, grey-brown), right half ash and maple (finer, paler, a net of
        /// shallow ridges).
        /// </summary>
        public static Color[] Bark(out float[] height)
        {
            const int W = 512, H = 512;
            var px = new Color[W * H]; height = new float[W * H];
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int half = x / 256; float u = (x % 256 + 0.5f) / 256f, v = (y + 0.5f) / H;
                    float warp = ProcTex.Fbm(u, v, 4, 6, 3, 161 + half) * (half == 0 ? 0.09f : 0.06f), grain = ProcTex.Fbm(u, v, 24, 48, 2, 163 + half) * 0.5f + 0.5f;
                    float ridge = Mathf.Abs(ProcTex.Perlin(u + warp, v, half == 0 ? 7 : 11, half == 0 ? 3 : 6, 165 + half));
                    float furrow = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.02f, half == 0 ? 0.34f : 0.26f, ridge));
                    var c = Color.Lerp(half == 0 ? new Color(0.12f, 0.10f, 0.08f) : new Color(0.24f, 0.22f, 0.19f), half == 0 ? new Color(0.42f, 0.37f, 0.31f) : new Color(0.50f, 0.48f, 0.42f), furrow * (0.75f + 0.25f * grain));
                    float moss = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.6f, 0.8f, ProcTex.Fbm(u, v, 4, 6, 3, 171 + half) * 0.5f + 0.5f));
                    c = Color.Lerp(c, new Color(0.36f, 0.41f, 0.25f), moss * 0.45f); c.a = 1;
                    px[y * W + x] = c; height[y * W + x] = furrow * 0.8f + grain * 0.2f;
                }
            return px;
        }
    }
}
