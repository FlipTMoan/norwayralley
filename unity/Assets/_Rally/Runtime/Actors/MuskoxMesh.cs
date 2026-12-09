using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The muskox (Ovibos moschatus) of Dovrefjell, built in code (~2k triangles): ~1.4 m at the shoulder (the hair hump to
    /// ~1.5 m), a hunched profile with the head carried low, the long dark-brown hair hanging as a skirt to ~0.3 m above
    /// the ground (a ragged hem), the light "saddle" on the back, short legs with pale lower legs showing under the skirt,
    /// the broad horns that sweep down along the cheeks and curve up and out to the tips, joined on bulls by a heavy boss
    /// across the forehead (cows: thinner horns, a small boss), a pale muzzle. Skinned to <see cref="AnimalRig.Muskox"/>.
    /// </summary>
    public static class MuskoxMesh
    {
        static readonly Color32 Coat = new Color32(38, 30, 25, 0), Skirt = new Color32(58, 46, 37, 0), Saddle = new Color32(176, 158, 128, 0);
        static readonly Color32 Pale = new Color32(146, 134, 112, 0), Hoof = new Color32(30, 26, 22, 0), Muzzle = new Color32(96, 86, 76, 0);
        static readonly Color32 HornBase = new Color32(112, 98, 80, 0), Horn = new Color32(206, 192, 166, 0), HornTip = new Color32(60, 52, 45, 0), Boss = new Color32(156, 140, 116, 0);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh Build(bool bull)
        {
            var rig = AnimalRig.Muskox;
            var b = new AnimalMesh { Shag = 1f };

            // Body and the hair skirt in one tube: boxy, deep, the underside hanging to ~0.3 m with a ragged hem.
            b.Loft(new[]
            {
                new Ring(P(0, 0.98f, -0.90f), 0.10f, 0.12f, 0.14f),
                new Ring(P(0, 0.96f, -0.84f), 0.30f, 0.32f, 0.52f, 0f, 0.8f),
                new Ring(P(0, 0.96f, -0.60f), 0.42f, 0.32f, 0.63f, 0f, 0.75f),
                new Ring(P(0, 0.98f, -0.20f), 0.45f, 0.40f, 0.66f, 0.02f, 0.7f),
                new Ring(P(0, 1.00f, 0.20f), 0.46f, 0.43f, 0.67f, 0.08f, 0.7f),
                new Ring(P(0, 0.98f, 0.50f), 0.42f, 0.43f, 0.63f, 0.08f, 0.75f),
                new Ring(P(0, 0.92f, 0.72f), 0.32f, 0.32f, 0.54f, 0.02f, 0.8f),
                new Ring(P(0, 0.88f, 0.84f), 0.14f, 0.16f, 0.2f),
            }, 16, 3, _ => One(0), BodyColour, true, true, Hem);

            // Neck, the hanging beard and the head carried low, muzzle ~0.5 m off the ground.
            b.Shag = 0.8f;
            b.Loft(new[]
            {
                new Ring(P(0, 0.98f, 0.60f), 0.30f, 0.32f, 0.44f, 0f, 0.8f),
                new Ring(P(0, 0.92f, 0.80f), 0.24f, 0.26f, 0.40f, 0f, 0.8f),
                new Ring(P(0, 0.86f, 0.92f), 0.18f, 0.18f, 0.28f),
                new Ring(P(0, 0.78f, 1.02f), 0.18f, 0.17f, 0.22f),
                new Ring(P(0, 0.67f, 1.12f), 0.16f, 0.14f, 0.17f),
                new Ring(P(0, 0.58f, 1.20f), 0.14f, 0.12f, 0.13f),
                new Ring(P(0, 0.53f, 1.25f), 0.1f, 0.09f, 0.09f),
            }, 14, 3, p => Two(0, 1, (p.z - 0.62f) / 0.2f), HeadColour, false, true, Hem);

            // Boss across the forehead and the horns: down along the cheeks, then up and out.
            b.Shag = 0f;
            float boss = bull ? 1f : 0.55f;
            b.Loft(new[] { new Ring(P(-0.17f * boss, 1.04f, 0.95f), 0.05f * boss, 0.03f * boss, 0.02f), new Ring(P(0, 1.06f + 0.02f * boss, 0.95f), 0.09f * boss, 0.05f * boss, 0.03f), new Ring(P(0.17f * boss, 1.04f, 0.95f), 0.05f * boss, 0.03f * boss, 0.02f) },
                8, 3, _ => One(1), (p, s) => Vary(Boss, p, 0.05f));
            float th = bull ? 1f : 0.6f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Loft(new[]
                {
                    new Ring(P(s * 0.12f, 1.05f, 0.95f), 0.075f * th, 0.06f * th, 0.06f * th),
                    new Ring(P(s * 0.22f, 1.00f, 0.96f), 0.07f * th, 0.055f * th, 0.055f * th),
                    new Ring(P(s * 0.28f, 0.88f, 0.98f), 0.06f * th, 0.05f * th, 0.05f * th),
                    new Ring(P(s * 0.29f, 0.74f, 1.02f), 0.05f * th, 0.042f * th, 0.042f * th),
                    new Ring(P(s * 0.34f, 0.70f, 1.10f), 0.04f * th, 0.035f * th, 0.035f * th),
                    new Ring(P(s * 0.41f, 0.76f, 1.13f), 0.03f * th, 0.027f * th, 0.027f * th),
                    new Ring(P(s * 0.45f, 0.85f, 1.11f), 0.012f, 0.012f, 0.012f),
                }, 8, 2, _ => One(1), HornColour, false, true);
            }

            // Short legs; only the pale lower legs show under the skirt.
            b.Shag = 0.15f;
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = new[]
                {
                    new Ring(P(x, hip.y + 0.15f, z), 0.12f, 0.14f, 0.14f), new Ring(P(x, 0.6f, z), 0.09f, 0.11f, 0.11f),
                    new Ring(P(x, 0.46f, z), 0.07f, 0.08f, 0.08f), new Ring(P(x, kh, z), 0.06f, 0.065f, 0.065f),
                    new Ring(P(x, kh - 0.08f, z), 0.045f, 0.05f, 0.05f), new Ring(P(x, 0.14f, z + 0.005f), 0.045f, 0.05f, 0.048f),
                    new Ring(P(x, 0.08f, z + 0.01f), 0.06f, 0.075f, 0.06f), new Ring(P(x, 0f, z + 0.015f), 0.07f, 0.09f, 0.065f),
                };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.05f ? Two(0, up, (hip.y + 0.12f - p.y) / 0.2f) : Two(up, lo, (kh + 0.05f - p.y) / 0.1f),
                    (p, s) => p.y < 0.095f ? Hoof : Vary(p.y > 0.4f ? Coat : Pale, p, 0.05f), false, true);
            }
            return b.Finish(bull ? "Muskox (bull)" : "Muskox (cow)", rig);
        }

        /// <summary>The ragged hem of the hair: the lowest vertices hang a little lower or higher, by position.</summary>
        static float3 Hem(float3 p, float s)
        {
            if (s > -0.6f) return p;
            float h = math.frac(math.sin(p.z * 91.7f + p.x * 47.3f) * 43758.5453f);
            return p + new float3(0f, -0.06f * h * (-s - 0.6f) / 0.4f, 0f);
        }

        static Color32 BodyColour(float3 p, float s)
        {
            var col = s < 0f ? Mix(Coat, Skirt, -s) : Coat;
            // The saddle: a light patch over the back between the shoulders and the hips.
            float edge = math.saturate((p.z + 0.45f) / 0.15f) * math.saturate((0.30f - p.z) / 0.15f);
            col = Mix(col, Saddle, math.saturate((s - 0.6f) / 0.3f) * edge);
            return Vary(col, p, 0.1f);
        }

        static Color32 HeadColour(float3 p, float s) => Vary(Mix(Coat, Muzzle, (p.z - 1.13f) / 0.1f), p, 0.08f);

        static Color32 HornColour(float3 p, float s)
        {
            float u = math.saturate((math.abs(p.x) - 0.12f) / 0.35f);
            var col = u < 0.15f ? Mix(HornBase, Horn, u / 0.15f) : u > 0.8f ? Mix(Horn, HornTip, (u - 0.8f) / 0.2f) : Horn;
            return Vary(col, p, 0.04f);
        }
    }
}
