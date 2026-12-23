using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The wolf (Canis lupus, ulv), built in code: ~0.8 m at the shoulder, a narrow deep chest and a tucked waist on long legs with big paws, a broad
    /// head on a ruffed neck, a long muzzle, upright ears, a straight bushy tail hanging to the hocks. A Scandinavian grey wolf (since 2026-12-12, the owner found the first
    /// coat too pale): a grizzled grey-brown back (vertex alpha: Rally/Fur's banded guard hairs) under a dark saddle, tawny flanks, legs and backs of the ears,
    /// a cream belly, throat, cheeks and muzzle sides, a black nose and tail tip. Winter: longer hair, a fuller ruff and a greyer coat.
    /// </summary>
    public static class WolfMesh
    {
        // sRGB; alpha = grizzle (0..255).
        public static readonly Color32 Back = new Color32(102, 96, 86, 230), Saddle = new Color32(54, 49, 43, 200), Tawny = new Color32(140, 117, 90, 80),
            Cream = new Color32(206, 194, 168, 0), Nose = new Color32(20, 18, 16, 0), Ear = new Color32(124, 104, 82, 60), TailTip = new Color32(32, 28, 24, 80), Leg = new Color32(142, 126, 106, 30);

        public static AnimalMesh Make(bool winter, int lod, out Painter paint)
        {
            var rig = AnimalRig.Wolf;
            var b = new AnimalMesh(lod, 1.3f);
            float f = winter ? 1.12f : 0.98f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.66f, -0.47f, 0.035f, 0.035f, 0.04f), new Ring(0, 0.655f, -0.43f, 0.075f, 0.08f, 0.10f), new Ring(0, 0.65f, -0.32f, 0.10f, 0.105f, 0.13f), new Ring(0, 0.645f, -0.14f, 0.095f * f, 0.11f, 0.13f), new Ring(0, 0.64f, 0.03f, 0.105f * f, 0.12f, 0.17f * f),
                new Ring(0, 0.64f, 0.18f, 0.115f * f, 0.135f, 0.205f * f), new Ring(0, 0.655f, 0.30f, 0.11f * f, 0.14f, 0.205f * f), new Ring(0, 0.67f, 0.39f, 0.085f, 0.115f, 0.155f), new Ring(0, 0.68f, 0.45f, 0.035f, 0.05f, 0.06f),
            }, 16, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.665f, 0.24f, 0.085f * f, 0.10f, 0.15f * f), new Ring(0, 0.73f, 0.39f, 0.088f * f, 0.09f * f, 0.135f * f), new Ring(0, 0.785f, 0.50f, 0.085f * f, 0.08f, 0.105f * f), new Ring(0, 0.805f, 0.575f, 0.078f, 0.062f, 0.08f),
                new Ring(0, 0.795f, 0.63f, 0.066f, 0.052f, 0.064f), new Ring(0, 0.77f, 0.685f, 0.042f, 0.036f, 0.048f), new Ring(0, 0.752f, 0.74f, 0.032f, 0.027f, 0.038f), new Ring(0, 0.74f, 0.79f, 0.027f, 0.025f, 0.031f), new Ring(0, 0.735f, 0.82f, 0.017f, 0.017f, 0.02f),
            }, 14, 3, p => p.z < 0.52f ? Two(0, 1, (p.z - 0.30f) / 0.12f) : Two(1, AnimalRig.Head, (p.z - 0.51f) / 0.06f), 0.12f, capStart: false);
            b.Loft(Part.Tail, new[]
            {
                new Ring(0, 0.695f, -0.42f, 0.03f, 0.03f, 0.03f), new Ring(0, 0.64f, -0.51f, 0.036f * f, 0.036f * f, 0.036f * f), new Ring(0, 0.53f, -0.575f, 0.05f * f, 0.05f * f, 0.05f * f), new Ring(0, 0.41f, -0.595f, 0.052f * f, 0.055f * f, 0.05f * f),
                new Ring(0, 0.31f, -0.60f, 0.036f * f, 0.036f * f, 0.036f * f), new Ring(0, 0.25f, -0.60f, 0.01f, 0.01f, 0.01f),
            }, 9, 2, _ => One(0), 0.03f);
            b.Bulge(new float3(0.09f, 0.66f, 0.28f), new float3(0.07f, 0.12f, 0.08f), 0.012f);
            b.Bulge(new float3(0.09f, 0.62f, -0.34f), new float3(0.07f, 0.1f, 0.1f), 0.012f);
            b.Bulge(new float3(0.09f, 0.55f, -0.16f), new float3(0.08f, 0.08f, 0.08f), -0.012f);
            b.Bulge(new float3(0.075f, 0.765f, 0.59f), new float3(0.03f, 0.05f, 0.04f), 0.012f);                  // the cheek ruff
            b.Bulge(new float3(0f, 0.83f, 0.665f), new float3(0.03f, 0.02f, 0.025f), -0.006f);                    // the stop
            b.Eye(AnimalRig.Head, new float3(0.044f, 0.812f, 0.665f), 0.0095f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.046f, 0.852f, 0.575f), new float3(s * 0.072f, 0.965f, 0.565f), new float3(s * 0.3f, 0f, 0.95f), 0.072f, 0.3f, 0.35f);
            }
            AnimalLooks.Paws(b, rig, new AnimalLooks.Limb { Cannon = 0.0185f, ForeW = 0.05f, ForeD = 0.085f, ForeUp = 0.13f, HindW = 0.058f, HindD = 0.10f, HindUp = 0.08f, Join = 0.08f, Plain = 0.25f }, 0.055f, 0.031f, 0.05f);
            var tawny = winter ? Mix(Tawny, new Color32(138, 131, 121, 110), 0.6f) : Tawny;
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                float shag = winter ? 0.8f : 0.45f;
                Color32 col;
                switch (at.Part)
                {
                    case Part.EarInside: return new Coat { C = Vary(Cream, p, 0.06f), Shag = 0.4f };
                    case Part.Ear: return new Coat { C = Vary(Ear, p, 0.05f), Shag = 0.2f };
                    case Part.Tail:
                        col = Mix(Mix(Back, Saddle, Step(0.6f, 0.68f, p.y) * 0.7f + Step(-0.2f, -0.8f, at.N.z) * 0.35f), tawny, Step(0f, 0.8f, at.N.z) * 0.8f);
                        return new Coat { C = Vary(Mix(col, TailTip, Step(0.35f, 0.29f, p.y)), p, 0.06f), Shag = 0.9f };
                    case Part.Leg:
                        col = Mix(Mix(tawny, Leg, Step(0.48f, 0.3f, p.y)), Shade(Leg, 0.8f), Step(0.12f, 0.04f, p.y));
                        col = Mix(col, Cream, Step(0.0f, 0.9f, -math.sign(p.x) * at.N.x) * 0.5f);
                        col = Mix(col, BodyColour(p, at.N.y, tawny), Step(0.46f, 0.56f, p.y));
                        return new Coat { C = Vary(col, p, 0.04f), Shag = shag * (0.25f + 0.75f * Step(0.3f, 0.55f, p.y)) };
                    case Part.Head:
                        col = HeadColour(side, at.N.y, tawny);
                        return new Coat { C = Vary(col, p, 0.03f), Shag = shag * (1f - 0.75f * Step(0.55f, 0.7f, p.z)), Fx = p.z > 0.812f && p.y > 0.733f ? -1f : 0f };
                    default: return new Coat { C = Vary(Mix(BodyColour(p, at.N.y, tawny), Cream, Step(0.35f, 0.8f, at.N.z) * Step(0.7f, 0.6f, p.y) * 0.9f), p, 0.04f), Shag = shag };
                }
            };
            return b;
        }

        /// <summary>The body by how it faces (<paramref name="up"/> −1 the belly .. 1 the spine): cream belly, tawny flanks, the grizzled grey-brown back, the dark saddle from the shoulders to the rump, all in soft gradients.</summary>
        public static Color32 BodyColour(float3 p, float up) => BodyColour(p, up, Tawny);
        static Color32 BodyColour(float3 p, float up, Color32 tawny)
        {
            var col = Mix(Cream, tawny, Step(-0.95f, -0.3f, up));
            col = Mix(col, Back, Step(-0.25f, 0.4f, up));
            return Mix(col, Saddle, Step(0.2f, 0.95f, up) * Step(-0.5f, -0.2f, p.z) * Step(0.55f, 0.3f, p.z) * 0.85f);
        }

        /// <summary>The head: grizzled neck and crown, tawny forehead and bridge, cream cheeks, throat and muzzle sides, dark eye rims, lip line and nose.</summary>
        static Color32 HeadColour(float3 p, float up, Color32 tawny)
        {
            var col = Mix(tawny, Back, Step(0f, 0.5f, up) * Step(0.7f, 0.6f, p.z) + Step(0.6f, 0.48f, p.z) * Step(-0.5f, 0.1f, up));
            col = Mix(col, Cream, Step(0.05f, -0.5f, up) * 0.95f);
            col = Mix(col, Mix(Cream, tawny, Step(0.3f, 0.75f, up)), Step(0.66f, 0.72f, p.z));
            col = Mix(col, Cream, Near(p, new float3(0.045f, 0.835f, 0.65f), 0.018f) * 0.6f);                     // the pale spot over the eye
            col = Mix(col, Nose, 0.7f * Step(0.007f, 0.002f, math.abs(p.y - (0.728f + (0.82f - p.z) * 0.14f))) * Step(0.69f, 0.73f, p.z));
            col = Mix(col, Nose, Near(p, new float3(0.044f, 0.812f, 0.665f), 0.017f) * 0.85f);
            return Mix(col, Nose, Step(0.805f, 0.815f, p.z) * Step(0.725f, 0.735f, p.y));
        }
    }
}
