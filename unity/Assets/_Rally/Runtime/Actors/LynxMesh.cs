using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The Eurasian lynx (Lynx lynx, gaupe), built in code: ~0.6 m at the shoulder, 18–25 kg, a short body on long legs, the hind legs longer so the rump stands
    /// high, big round paws, a round short-faced head with a cheek ruff, upright ears with black tufts, a bobbed tail with a black tip. Yellow-brown with dark
    /// spots in summer; a dense grey coat with faint spots in winter; cream belly, throat and chin.
    /// </summary>
    public static class LynxMesh
    {
        static readonly Color32 Summer = new Color32(172, 130, 86, 20), Winter = new Color32(158, 142, 120, 70), Cream = new Color32(228, 219, 200, 0), Black = new Color32(26, 22, 20, 0), Nose = new Color32(150, 100, 88, 0), InEar = new Color32(206, 194, 174, 0);

        public static AnimalMesh Make(bool winter, int lod, out Painter paint)
        {
            var rig = AnimalRig.Lynx;
            var b = new AnimalMesh(lod, 1.6f);
            float f = winter ? 1.12f : 1f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.54f, -0.355f, 0.03f, 0.03f, 0.035f), new Ring(0, 0.54f, -0.325f, 0.07f, 0.07f, 0.085f), new Ring(0, 0.53f, -0.23f, 0.09f * f, 0.095f, 0.115f), new Ring(0, 0.51f, -0.09f, 0.085f * f, 0.09f, 0.11f * f), new Ring(0, 0.495f, 0.05f, 0.092f * f, 0.088f, 0.13f * f),
                new Ring(0, 0.495f, 0.17f, 0.092f * f, 0.10f, 0.14f * f), new Ring(0, 0.505f, 0.255f, 0.078f * f, 0.095f, 0.125f * f), new Ring(0, 0.52f, 0.315f, 0.05f, 0.065f, 0.08f), new Ring(0, 0.525f, 0.34f, 0.018f, 0.022f, 0.025f),
            }, 16, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.52f, 0.17f, 0.065f * f, 0.07f, 0.10f), new Ring(0, 0.57f, 0.30f, 0.070f * f, 0.072f, 0.09f * f), new Ring(0, 0.605f, 0.36f, 0.073f, 0.066f, 0.08f), new Ring(0, 0.627f, 0.41f, 0.080f, 0.066f, 0.078f), new Ring(0, 0.627f, 0.455f, 0.074f, 0.058f, 0.070f),
                new Ring(0, 0.615f, 0.488f, 0.057f, 0.044f, 0.055f), new Ring(0, 0.602f, 0.513f, 0.041f, 0.031f, 0.041f), new Ring(0, 0.596f, 0.533f, 0.033f, 0.025f, 0.033f), new Ring(0, 0.595f, 0.546f, 0.016f, 0.015f, 0.018f),
            }, 14, 3, p => p.z < 0.38f ? Two(0, 1, (p.z - 0.22f) / 0.1f) : Two(1, AnimalRig.Head, (p.z - 0.36f) / 0.05f), 0.10f, capStart: false);
            // The ruff: a lock of long hair hanging from each cheek.
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Loft(Part.Tail, new[] { new Ring(s * 0.052f, 0.645f, 0.405f, 0.024f, 0.03f, 0.03f), new Ring(s * 0.060f, 0.60f, 0.41f, 0.024f, 0.034f, 0.036f), new Ring(s * 0.057f, 0.568f, 0.41f, 0.017f, 0.026f, 0.03f), new Ring(s * 0.05f, 0.54f, 0.40f, 0.005f, 0.008f, 0.012f) }, 7, 1, _ => One(AnimalRig.Head), leg: 9, capStart: false);
            }
            b.Loft(Part.Tail, new[] { new Ring(0, 0.575f, -0.33f, 0.026f, 0.026f, 0.026f), new Ring(0, 0.555f, -0.37f, 0.027f * f, 0.027f * f, 0.027f * f), new Ring(0, 0.52f, -0.40f, 0.027f * f, 0.027f * f, 0.027f * f), new Ring(0, 0.485f, -0.415f, 0.021f, 0.021f, 0.021f), new Ring(0, 0.468f, -0.418f, 0.006f, 0.006f, 0.006f) }, 8, 2, _ => One(0), 0.025f);
            b.Bulge(new float3(0.075f, 0.52f, 0.21f), new float3(0.05f, 0.09f, 0.06f), 0.012f);
            b.Bulge(new float3(0.08f, 0.54f, -0.25f), new float3(0.06f, 0.09f, 0.08f), 0.015f);
            b.Bulge(new float3(0.02f, 0.594f, 0.535f), new float3(0.016f, 0.015f, 0.014f), 0.006f);              // the whisker pads
            b.Bulge(new float3(0f, 0.588f, 0.546f), new float3(0.004f, 0.012f, 0.01f), -0.004f);
            b.Eye(AnimalRig.Head, new float3(0.034f, 0.640f, 0.498f), 0.0098f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.045f, 0.672f, 0.42f), new float3(s * 0.066f, 0.752f, 0.405f), new float3(s * 0.35f, 0f, 0.93f), 0.06f, 0.25f, 0.2f);
                b.Tine(10 + e, 0.004f, 0.0012f, new float3(s * 0.0645f, 0.742f, 0.405f), new float3(s * 0.069f, 0.768f, 0.402f), new float3(s * 0.071f, 0.792f, 0.396f));   // the tuft
            }
            AnimalLooks.Paws(b, rig, new AnimalLooks.Limb { Cannon = winter ? 0.023f : 0.0205f, ForeW = 0.046f, ForeD = 0.07f, ForeUp = 0.1f, HindW = 0.055f, HindD = 0.095f, HindUp = 0.06f, Join = 0.05f }, 0.05f, 0.042f, 0.052f);
            var coat = winter ? Winter : Summer;
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                float shag = winter ? 0.7f : 0.4f, spots = winter ? 0.3f : 0.7f;
                switch (at.Part)
                {
                    case Part.Horn: return new Coat { C = Black };
                    case Part.EarInside: return new Coat { C = Vary(InEar, p, 0.05f), Shag = 0.4f };
                    case Part.Ear: return new Coat { C = Vary(Mix(Mix(coat, Cream, 0.3f), Black, Step(0.55f, 0.95f, at.U) + 0.5f * Step(0.2f, 0f, at.U)), p, 0.05f), Shag = 0.2f };
                    case Part.Tail when at.Leg == 9: return new Coat { C = Vary(Mix(Mix(coat, Cream, 0.35f + 0.4f * at.U), Black, 0.45f * Step(0.3f, 0.45f, at.U) * Step(0.62f, 0.45f, at.U)), p, 0.05f), Shag = 0.9f };
                    case Part.Tail: return new Coat { C = Vary(Mix(coat, Black, Step(0.515f, 0.495f, p.y)), p, 0.05f), Shag = 0.6f };
                }
                var col = Mix(coat, Shade(coat, 0.8f), Step(0.4f, 0.95f, at.N.y));
                float under = Step(-0.25f, -0.75f, at.N.y);
                col = Mix(col, Cream, under); spots *= 1f - under;
                if (at.Part == Part.Leg)
                {
                    float inner = Step(0.1f, 0.9f, -math.sign(p.x) * at.N.x);
                    col = Mix(col, Cream, inner * 0.7f + Step(0.1f, 0.02f, p.y) * 0.35f); spots *= (1f - inner) * Step(0.06f, 0.14f, p.y); shag *= 0.6f;
                }
                if (at.Part == Part.Head)
                {
                    float face = Step(0.40f, 0.46f, p.z);
                    spots *= 0.5f * (1f - face); shag *= 1f - 0.6f * face;
                    col = Mix(col, Cream, face * (Step(0.615f, 0.595f, p.y) * 0.95f + Near(side, new float3(0.036f, 0.656f, 0.49f), 0.018f) * 0.7f + Near(side, new float3(0.036f, 0.623f, 0.503f), 0.014f) * 0.6f));
                    col = Mix(col, Black, Near(side, new float3(0.034f, 0.640f, 0.498f), 0.0165f) * 0.85f + 0.55f * Near(side, new float3(0.055f, 0.622f, 0.47f), 0.016f));   // eye rims, the cheek stripe
                    col = Mix(col, Nose, Step(0.534f, 0.542f, p.z) * Step(0.596f, 0.602f, p.y) * Step(0.017f, 0.010f, side.x));
                    col = Mix(col, Black, 0.6f * Step(0.0035f, 0.001f, math.abs(p.y - (0.584f - math.abs(p.x) * 0.15f))) * Step(0.515f, 0.53f, p.z));
                }
                return new Coat { C = Vary(col, p, 0.04f), Shag = shag, Fx = spots };
            };
            return b;
        }
    }
}
