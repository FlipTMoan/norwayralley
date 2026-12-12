using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The wolf (Canis lupus, ulv) of the Norwegian–Swedish population, built in code (~2k triangles): ~0.8 m at the shoulder,
    /// 35–45 kg, slim with a deep narrow chest and a tucked waist on long legs, the ruff at the neck, the head carried level
    /// with a long muzzle and pointed upright ears, the bushy tail hanging low. Coloured as a Scandinavian grey wolf
    /// (2026-12-12, the owner found the first coat too pale): a grizzled grey-brown back (vertex alpha = Rally/Fur's grizzle,
    /// dark-tipped and pale-banded guard hairs) under a dark saddle, tawny flanks, legs and backs of the ears, a pale cream belly,
    /// throat, cheeks and muzzle sides, a black nose, lip line and tail tip. Skinned to <see cref="AnimalRig.Wolf"/>.
    /// </summary>
    public static class WolfMesh
    {
        // sRGB; alpha = grizzle (0..255).
        public static readonly Color32 Back = new Color32(102, 96, 86, 230), Saddle = new Color32(54, 49, 43, 200), Tawny = new Color32(134, 118, 98, 110),
            Cream = new Color32(206, 194, 168, 0), Muzzle = new Color32(196, 182, 152, 0), Nose = new Color32(20, 18, 16, 0),
            Ear = new Color32(124, 104, 82, 60), TailTip = new Color32(32, 28, 24, 80), Leg = new Color32(140, 128, 112, 40);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh Build(bool male)
        {
            var rig = AnimalRig.Wolf;
            var b = new AnimalMesh { Shag = 0.45f };

            // Body: withers ~0.81 m, the chest down to ~0.45 m, the waist tucked up.
            b.Loft(new[]
            {
                new Ring(P(0, 0.66f, -0.50f), 0.05f, 0.05f, 0.05f),
                new Ring(P(0, 0.66f, -0.46f), 0.11f, 0.10f, 0.12f),
                new Ring(P(0, 0.65f, -0.32f), 0.13f, 0.11f, 0.15f),
                new Ring(P(0, 0.65f, -0.10f), 0.125f, 0.11f, 0.15f),
                new Ring(P(0, 0.65f, 0.12f), 0.15f, 0.13f, 0.22f),
                new Ring(P(0, 0.67f, 0.30f), 0.155f, 0.13f, 0.25f, 0.01f),
                new Ring(P(0, 0.68f, 0.42f), 0.12f, 0.11f, 0.19f),
                new Ring(P(0, 0.69f, 0.48f), 0.06f, 0.06f, 0.08f),
            }, 14, 3, _ => One(0), BodyColour);

            // Neck with the ruff, the head level: a broad skull, the stop, the muzzle to the nose at ~0.73 m.
            b.Loft(new[]
            {
                new Ring(P(0, 0.70f, 0.36f), 0.11f, 0.12f, 0.16f),
                new Ring(P(0, 0.75f, 0.49f), 0.09f, 0.10f, 0.11f),
                new Ring(P(0, 0.79f, 0.58f), 0.085f, 0.085f, 0.085f),
                new Ring(P(0, 0.78f, 0.65f), 0.075f, 0.07f, 0.07f),
                new Ring(P(0, 0.755f, 0.71f), 0.05f, 0.045f, 0.05f),
                new Ring(P(0, 0.735f, 0.78f), 0.035f, 0.033f, 0.036f),
                new Ring(P(0, 0.725f, 0.82f), 0.02f, 0.02f, 0.022f),
            }, 12, 3, p => Two(0, 1, (p.z - 0.36f) / 0.12f), HeadColour, false, true);

            b.Shag = 0.2f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), Ear, P(s * 0.035f, 0.85f, 0.59f), P(s * 0.08f, 0.85f, 0.585f), P(s * 0.07f, 0.95f, 0.57f));   // pointed, upright
            }

            // The bushy tail, hanging low.
            b.Shag = 0.8f;
            b.Loft(new[]
            {
                new Ring(P(0, 0.66f, -0.47f), 0.03f, 0.03f, 0.03f),
                new Ring(P(0, 0.58f, -0.58f), 0.05f, 0.05f, 0.05f),
                new Ring(P(0, 0.44f, -0.65f), 0.06f, 0.06f, 0.06f),
                new Ring(P(0, 0.30f, -0.67f), 0.045f, 0.045f, 0.045f),
                new Ring(P(0, 0.24f, -0.67f), 0.015f, 0.015f, 0.015f),
            }, 8, 2, _ => One(0), (p, s) => Vary(p.y < 0.31f ? TailTip : Mix(Mix(Saddle, Back, (0.6f - p.y) / 0.15f), Tawny, math.saturate(-s - 0.3f)), p, 0.08f), false, true);

            // Long slim legs, tawny, paler toward the paws and on the inside, the upper leg the flank's colour.
            b.Shag = 0.15f;
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = new[]
                {
                    new Ring(P(x, hip.y + 0.1f, z), 0.06f, 0.07f, 0.08f), new Ring(P(x, 0.42f, z), 0.045f, 0.05f, 0.055f),
                    new Ring(P(x, kh + 0.02f, z), 0.03f, 0.03f, 0.032f), new Ring(P(x, kh - 0.06f, z), 0.024f, 0.025f, 0.025f),
                    new Ring(P(x, 0.05f, z + 0.01f), 0.025f, 0.027f, 0.025f), new Ring(P(x, 0.02f, z + 0.025f), 0.032f, 0.05f, 0.03f),
                    new Ring(P(x, 0f, z + 0.03f), 0.03f, 0.05f, 0.025f),
                };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.04f ? Two(0, up, (hip.y + 0.08f - p.y) / 0.15f) : Two(up, lo, (kh + 0.04f - p.y) / 0.08f),
                    (p, sa) => Vary(Mix(Mix(Leg, Cream, math.saturate((0.2f - p.y) / 0.2f) * 0.5f + math.saturate(-sa) * 0.3f), Tawny, (p.y - 0.36f) / 0.1f), p, 0.05f), false, true);
            }
            return b.Finish(male ? "Wolf (male)" : "Wolf (female)", rig);
        }

        /// <summary>The body: <paramref name="s"/> runs −1 (belly) … 1 (spine) round each ring. Cream belly, tawny flanks, the grizzled
        /// grey-brown back, the dark saddle from the shoulders to the rump.</summary>
        public static Color32 BodyColour(float3 p, float s)
        {
            // Soft gradients only (2026-12-12, second pass): cream → tawny over the lower flank, tawny → grey-brown up the side, and a
            // saddle that darkens gradually from mid-side to the spine over the back and shoulders, fading at the rump and the neck.
            var col = Mix(Cream, Tawny, math.smoothstep(-0.95f, -0.3f, s));
            col = Mix(col, Back, math.smoothstep(-0.3f, 0.35f, s));
            float saddle = math.smoothstep(0.2f, 0.95f, s) * math.smoothstep(-0.5f, -0.2f, p.z) * math.smoothstep(0.55f, 0.3f, p.z);
            col = Mix(col, Saddle, saddle * 0.85f);
            return Vary(col, p, 0.04f);
        }

        /// <summary>The head: grizzled crown and neck, tawny forehead and muzzle top, cream throat, cheeks and muzzle sides, a dark
        /// lip line and nose.</summary>
        public static Color32 HeadColour(float3 p, float s)
        {
            var col = Mix(Tawny, Back, math.smoothstep(0.0f, 0.5f, s) + math.smoothstep(0.62f, 0.5f, p.z));   // the neck and ruff like the back
            col = Mix(col, Cream, math.smoothstep(0.0f, -0.5f, s));                                          // the cream throat and cheeks
            var muzzle = Mix(Muzzle, Tawny, math.smoothstep(0.0f, 0.45f, s));                                // tawny bridge, cream sides
            col = Mix(col, muzzle, math.smoothstep(0.66f, 0.74f, p.z));
            col = Mix(col, Nose, 0.6f * math.smoothstep(0.69f, 0.73f, p.z) * math.smoothstep(0.12f, 0.03f, math.abs(s + 0.25f)));   // the lip line
            col = Mix(col, Nose, math.smoothstep(0.80f, 0.815f, p.z));
            return Vary(col, p, 0.03f);
        }
    }
}
