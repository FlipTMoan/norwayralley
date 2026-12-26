using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// A horse, built in code: ~1.5 m at the withers, a round barrel, the strong arched neck with its mane, the long straight face, slim legs, the long tail.
    /// Four looks: the fjord horse (fjordhest: pale dun, the upright mane black in its middle, a dark stripe down the back), the Dole (dølahest: dark brown, thick mane,
    /// hair round the hooves), a bay with black legs, a chestnut. The winter coat is longer.
    /// </summary>
    public static class HorseMesh
    {
        static readonly Color32 Dun = new Color32(196, 166, 118, 0), DunPale = new Color32(222, 204, 168, 0), DunMane = new Color32(228, 216, 188, 0), Dole = new Color32(62, 42, 30, 0), Bay = new Color32(116, 66, 38, 0),
            Chestnut = new Color32(146, 80, 42, 0), ChestnutMane = new Color32(164, 104, 62, 0), Black = new Color32(28, 24, 22, 0), White = new Color32(226, 220, 210, 0), InEar = new Color32(150, 126, 106, 0);

        public static AnimalMesh Make(LivestockLook look, bool winter, int lod, out Painter paint)
        {
            var rig = AnimalRig.Horse;
            bool heavy = look == LivestockLook.Fjord || look == LivestockLook.Dole;
            float w = heavy ? 1.1f : 1f;
            var b = new AnimalMesh(lod, 0.9f);
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 1.22f, -0.92f, 0.05f, 0.06f, 0.09f), new Ring(0, 1.20f, -0.86f, 0.16f * w, 0.17f, 0.24f), new Ring(0, 1.18f, -0.66f, 0.25f * w, 0.285f, 0.32f), new Ring(0, 1.15f, -0.34f, 0.255f * w, 0.30f, 0.30f),
                new Ring(0, 1.13f, 0.02f, 0.27f * w, 0.305f, 0.35f), new Ring(0, 1.13f, 0.30f, 0.25f * w, 0.355f, 0.35f), new Ring(0, 1.14f, 0.50f, 0.21f * w, 0.35f, 0.33f), new Ring(0, 1.16f, 0.66f, 0.15f * w, 0.25f, 0.24f), new Ring(0, 1.17f, 0.75f, 0.05f, 0.07f, 0.08f),
            }, 18, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 1.20f, 0.40f, 0.13f * w, 0.27f, 0.28f), new Ring(0, 1.36f, 0.62f, 0.10f * w, 0.19f, 0.235f), new Ring(0, 1.52f, 0.78f, 0.082f * w, 0.14f, 0.18f), new Ring(0, 1.66f, 0.92f, 0.078f, 0.10f, 0.15f),
                new Ring(0, 1.675f, 1.03f, 0.088f, 0.082f, 0.165f), new Ring(0, 1.59f, 1.15f, 0.074f, 0.072f, 0.125f), new Ring(0, 1.475f, 1.28f, 0.06f, 0.065f, 0.092f), new Ring(0, 1.385f, 1.38f, 0.063f, 0.066f, 0.08f, 0.85f), new Ring(0, 1.34f, 1.43f, 0.05f, 0.045f, 0.055f, 0.85f),
            }, 14, 3, p => p.y < 1.56f && p.z < 0.9f ? Two(0, 1, (p.z - 0.38f) / 0.28f) : Two(1, AnimalRig.Head, (p.z - 0.86f) / 0.12f), 0.2f, capStart: false);
            // The mane along the crest: upright and short on the fjord horse, hanging over on the others.
            float up = look == LivestockLook.Fjord ? 0.115f : 0.07f, thick = heavy ? 0.034f : 0.026f;
            b.Loft(Part.Tail, new[]
            {
                new Ring(0, 1.46f, 0.36f, 0.012f, 0.03f, 0.05f), new Ring(0, 1.555f, 0.55f, thick, up, 0.08f), new Ring(0, 1.665f, 0.70f, thick, up, 0.09f), new Ring(0, 1.765f, 0.86f, thick, up * 0.9f, 0.08f), new Ring(0, 1.785f, 0.97f, thick, 0.04f, 0.06f), new Ring(0, 1.70f, 1.07f, 0.02f, 0.02f, 0.05f),
            }, 8, 2, p => p.z < 0.86f ? Two(0, 1, (p.z - 0.36f) / 0.28f) : Two(1, AnimalRig.Head, (p.z - 0.86f) / 0.1f), leg: 8);
            b.Loft(Part.Tail, new[] { new Ring(0, 1.40f, -0.86f, 0.04f, 0.04f, 0.04f), new Ring(0, 1.33f, -0.96f, 0.05f, 0.045f, 0.045f), new Ring(0, 1.05f, -1.01f, 0.065f * w, 0.05f, 0.06f), new Ring(0, 0.75f, -1.00f, 0.06f * w, 0.045f, 0.055f), new Ring(0, 0.46f, -0.99f, 0.015f, 0.012f, 0.012f) },
                8, 2, _ => One(0), capStart: false, leg: 9);
            b.Bulge(new float3(0.21f, 1.16f, 0.42f), new float3(0.13f, 0.26f, 0.14f), 0.025f);
            b.Bulge(new float3(0.21f, 1.20f, -0.62f), new float3(0.14f, 0.2f, 0.18f), heavy ? 0.045f : 0.03f);
            b.Bulge(new float3(0.22f, 1.10f, -0.34f), new float3(0.13f, 0.13f, 0.1f), -0.018f);
            b.Bulge(new float3(0.07f, 1.57f, 1.04f), new float3(0.04f, 0.07f, 0.07f), 0.016f);     // the round jaw
            b.Bulge(new float3(0.04f, 1.41f, 1.405f), new float3(0.02f, 0.022f, 0.02f), -0.01f);
            b.Eye(AnimalRig.Head, new float3(0.079f, 1.655f, 1.10f), 0.017f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.05f, 1.76f, 0.97f), new float3(s * 0.075f, 1.92f, 0.985f), new float3(s * 0.4f, 0f, 0.9f), 0.07f, 0.4f, 0.1f);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = heavy ? 0.036f : 0.03f, ForeW = 0.09f, ForeD = 0.14f, ForeUp = 0.24f, HindW = 0.115f, HindD = 0.20f, HindUp = 0.18f, Join = 0.13f }, 1.25f, 1.1f);
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(InEar, p, 0.08f), Shag = 0.3f };
                float shag = winter ? 0.45f : heavy ? 0.2f : 0.1f;
                bool fjord = look == LivestockLook.Fjord;
                var coat = fjord ? Dun : look == LivestockLook.Dole ? Dole : look == LivestockLook.Bay ? Bay : Chestnut;
                if (at.Part == Part.Tail)
                {
                    var hair = fjord ? DunMane : look == LivestockLook.Chestnut ? ChestnutMane : Black;
                    if (fjord) hair = Mix(hair, Black, at.Leg == 8 ? Step(0.012f, 0.004f, math.abs(p.x)) : Step(0.03f, 0.01f, math.abs(p.x)) * 0.8f);
                    return new Coat { C = Vary(hair, p, 0.1f), Shag = 0.9f };
                }
                var col = Mix(coat, Shade(coat, 0.78f), Step(0.3f, 0.95f, at.N.y) * 0.5f);
                if (fjord)
                {
                    col = Mix(col, DunPale, Step(-0.4f, -0.9f, at.N.y));
                    if (at.Part == Part.Body) col = Mix(col, Black, Step(0.045f, 0.02f, math.abs(p.x)) * Step(0.6f, 0.9f, at.N.y) * 0.8f);
                }
                if (at.Part == Part.Leg) col = Mix(col, fjord ? Shade(Dun, 0.55f) : look == LivestockLook.Chestnut ? Shade(Chestnut, 0.85f) : Black, Step(0.62f, 0.42f, p.y) * 0.85f);
                if (at.Part == Part.Leg && look == LivestockLook.Dole) shag = math.max(shag, Step(0.3f, 0.14f, p.y));
                if (at.Part == Part.Leg && look == LivestockLook.Chestnut && at.Leg >= 2) col = Mix(col, White, Step(0.3f, 0.24f, p.y));
                if (at.Part == Part.Head)
                {
                    if (look == LivestockLook.Chestnut || look == LivestockLook.Bay) col = Mix(col, White, Step(0.028f, 0.014f, math.abs(p.x)) * Step(1.06f, 1.1f, p.z) * Step(1.42f, 1.36f, p.z) * Step(0f, 0.4f, at.N.y + at.N.z * 0.5f));
                    col = Mix(col, fjord ? DunPale : Black, Step(1.32f, 1.41f, p.z) * 0.6f);
                    col = Mix(col, Black, Near(side, new float3(0.042f, 1.41f, 1.41f), 0.026f) + Near(side, new float3(0.085f, 1.655f, 1.10f), 0.03f) * 0.5f);
                }
                return new Coat { C = Vary(col, p, 0.045f), Shag = shag };
            };
            return b;
        }
    }
}
