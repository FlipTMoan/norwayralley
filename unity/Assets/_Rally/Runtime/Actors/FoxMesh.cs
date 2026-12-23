using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The red fox (Vulpes vulpes, rødrev), built in code: ~0.4 m at the shoulder, 6–8 kg, slim and long-bodied on thin legs, a narrow pointed muzzle, big
    /// pointed ears with black backs, the long bushy brush with its white tip carried low behind. Rusty red with a white chin, cheeks, throat and chest, a pale
    /// belly and black stockings; in winter the coat and the brush are half as thick again.
    /// </summary>
    public static class FoxMesh
    {
        static readonly Color32 Red = new Color32(178, 92, 46, 0), Back = new Color32(146, 72, 36, 50), White = new Color32(236, 230, 218, 0), Belly = new Color32(188, 172, 152, 0), Black = new Color32(28, 22, 20, 0);

        public static AnimalMesh Make(bool winter, int lod, out Painter paint)
        {
            var rig = AnimalRig.Fox;
            var b = new AnimalMesh(lod, 2.1f);
            float f = winter ? 1.2f : 1f, brush = winter ? 1.18f : 0.88f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.345f, -0.25f, 0.018f, 0.018f, 0.02f), new Ring(0, 0.342f, -0.228f, 0.04f, 0.04f, 0.052f), new Ring(0, 0.338f, -0.16f, 0.052f * f, 0.052f, 0.068f * f), new Ring(0, 0.335f, -0.05f, 0.049f * f, 0.05f, 0.064f * f), new Ring(0, 0.332f, 0.06f, 0.054f * f, 0.055f, 0.083f * f),
                new Ring(0, 0.335f, 0.13f, 0.054f * f, 0.058f, 0.09f * f), new Ring(0, 0.345f, 0.185f, 0.046f * f, 0.052f, 0.078f * f), new Ring(0, 0.355f, 0.225f, 0.028f, 0.034f, 0.045f), new Ring(0, 0.36f, 0.24f, 0.01f, 0.012f, 0.014f),
            }, 14, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.35f, 0.12f, 0.038f * f, 0.04f, 0.065f * f), new Ring(0, 0.385f, 0.205f, 0.041f * f, 0.042f, 0.056f * f), new Ring(0, 0.415f, 0.26f, 0.041f, 0.036f, 0.045f), new Ring(0, 0.43f, 0.30f, 0.042f, 0.031f, 0.037f), new Ring(0, 0.426f, 0.33f, 0.034f, 0.026f, 0.031f),
                new Ring(0, 0.415f, 0.36f, 0.021f, 0.018f, 0.023f), new Ring(0, 0.407f, 0.395f, 0.0135f, 0.0125f, 0.0165f), new Ring(0, 0.402f, 0.43f, 0.0105f, 0.010f, 0.0125f), new Ring(0, 0.401f, 0.447f, 0.006f, 0.006f, 0.007f),
            }, 12, 3, p => p.z < 0.27f ? Two(0, 1, (p.z - 0.15f) / 0.07f) : Two(1, AnimalRig.Head, (p.z - 0.26f) / 0.035f), 0.06f, capStart: false);
            b.Loft(Part.Tail, new[]
            {
                new Ring(0, 0.355f, -0.225f, 0.02f, 0.02f, 0.02f), new Ring(0, 0.33f, -0.29f, 0.027f * brush, 0.027f * brush, 0.027f * brush), new Ring(0, 0.275f, -0.37f, 0.046f * brush, 0.044f * brush, 0.046f * brush), new Ring(0, 0.215f, -0.46f, 0.055f * brush, 0.052f * brush, 0.055f * brush),
                new Ring(0, 0.17f, -0.545f, 0.048f * brush, 0.046f * brush, 0.048f * brush), new Ring(0, 0.145f, -0.61f, 0.03f * brush, 0.03f * brush, 0.03f * brush), new Ring(0, 0.135f, -0.645f, 0.007f, 0.007f, 0.007f),
            }, 10, 2, _ => One(0), 0.02f);
            b.Bulge(new float3(0.045f, 0.345f, 0.15f), new float3(0.03f, 0.05f, 0.035f), 0.006f);
            b.Bulge(new float3(0.048f, 0.33f, -0.17f), new float3(0.035f, 0.045f, 0.045f), 0.007f);
            b.Bulge(new float3(0.036f, 0.41f, 0.305f), new float3(0.016f, 0.02f, 0.02f), 0.008f);                  // the cheeks
            b.Eye(AnimalRig.Head, new float3(0.0225f, 0.434f, 0.347f), 0.0058f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.027f, 0.452f, 0.298f), new float3(s * 0.045f, 0.528f, 0.288f), new float3(s * 0.4f, 0f, 0.9f), 0.05f, 0.25f, 0.15f);
            }
            AnimalLooks.Paws(b, rig, new AnimalLooks.Limb { Cannon = 0.0098f, ForeW = 0.026f, ForeD = 0.043f, ForeUp = 0.06f, HindW = 0.031f, HindD = 0.052f, HindUp = 0.035f, Join = 0.03f }, 0.027f, 0.0175f, 0.025f);
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                float shag = winter ? 0.8f : 0.5f;
                var col = Mix(Red, Back, Step(0.35f, 0.95f, at.N.y) * 0.8f);
                switch (at.Part)
                {
                    case Part.EarInside: return new Coat { C = Vary(Mix(White, Red, 0.2f), p, 0.05f), Shag = 0.4f };
                    case Part.Ear: return new Coat { C = Vary(Mix(Red, Black, Step(0.2f, 0.45f, at.U)), p, 0.05f), Shag = 0.2f };
                    case Part.Tail:
                        col = Mix(col, Mix(Red, Black, 0.35f), Step(-0.38f, -0.5f, p.z) * 0.35f);
                        return new Coat { C = Vary(Mix(col, White, Step(-0.565f, -0.585f, p.z)), p, 0.06f), Shag = 1f };
                    case Part.Leg:
                        col = Mix(col, Black, Step(0.225f, 0.165f, p.y + (at.Leg < 2 ? 0f : 0.03f)));
                        return new Coat { C = Vary(col, p, 0.05f), Shag = shag * (0.2f + 0.8f * Step(0.16f, 0.28f, p.y)) };
                    case Part.Head:
                        col = Mix(col, White, Step(0.1f, -0.45f, at.N.y) * Step(0.17f, 0.23f, p.z));
                        col = Mix(col, White, Near(side, new float3(0.036f, 0.402f, 0.325f), 0.024f) * 0.95f + Step(0.350f, 0.375f, p.z) * Step(0.408f, 0.400f, p.y));       // cheeks, lips, chin
                        col = Mix(col, Black, Near(side, new float3(0.017f, 0.412f, 0.375f), 0.012f) * 0.45f + Near(side, new float3(0.0225f, 0.434f, 0.347f), 0.0105f) * 0.85f + Step(0.435f, 0.440f, p.z));
                        return new Coat { C = Vary(col, p, 0.04f), Shag = shag * (1f - 0.75f * Step(0.31f, 0.37f, p.z)), Fx = p.z > 0.439f ? -1f : 0f };
                }
                col = Mix(col, Mix(Belly, White, Step(0.08f, 0.18f, p.z)), Step(-0.25f, -0.75f, at.N.y) + Step(0.2f, 0.7f, at.N.z) * Step(0.15f, 0.2f, p.z) * Step(0.36f, 0.33f, p.y));
                return new Coat { C = Vary(col, p, 0.04f), Shag = shag };
            };
            return b;
        }
    }
}
