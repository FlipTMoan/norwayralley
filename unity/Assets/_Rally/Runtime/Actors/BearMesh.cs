using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The brown bear (Ursus arctos, bjørn), built in code: ~1 m at the shoulder hump, a heavy body higher at the shoulders than at the rump, a broad head
    /// with a dished face, small round ears set wide, thick legs on long flat feet with pale claws. Brown, grizzled over the hump, the legs darker. One coat: it sleeps the winter.
    /// </summary>
    public static class BearMesh
    {
        static readonly Color32 Fur = new Color32(108, 76, 49, 40), Tips = new Color32(148, 110, 72, 90), Under = new Color32(78, 55, 38, 0), Leg = new Color32(70, 49, 34, 0), Snout = new Color32(136, 106, 76, 0), Dark = new Color32(20, 15, 13, 0), Claw = new Color32(150, 134, 110, 0);

        public static AnimalMesh Make(int lod, out Painter paint)
        {
            var rig = AnimalRig.Bear;
            var b = new AnimalMesh(lod, 1f);
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.70f, -0.84f, 0.07f, 0.07f, 0.08f), new Ring(0, 0.70f, -0.79f, 0.17f, 0.16f, 0.19f), new Ring(0, 0.70f, -0.64f, 0.25f, 0.225f, 0.27f), new Ring(0, 0.695f, -0.40f, 0.285f, 0.235f, 0.30f), new Ring(0, 0.69f, -0.08f, 0.305f, 0.23f, 0.33f),
                new Ring(0, 0.70f, 0.20f, 0.295f, 0.27f, 0.325f), new Ring(0, 0.71f, 0.40f, 0.265f, 0.325f, 0.30f), new Ring(0, 0.72f, 0.56f, 0.21f, 0.27f, 0.25f), new Ring(0, 0.73f, 0.67f, 0.12f, 0.15f, 0.15f), new Ring(0, 0.73f, 0.72f, 0.04f, 0.05f, 0.05f),
            }, 18, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.76f, 0.42f, 0.20f, 0.23f, 0.24f), new Ring(0, 0.76f, 0.60f, 0.18f, 0.185f, 0.20f), new Ring(0, 0.765f, 0.74f, 0.165f, 0.145f, 0.175f), new Ring(0, 0.755f, 0.84f, 0.15f, 0.13f, 0.15f),
                new Ring(0, 0.725f, 0.92f, 0.115f, 0.105f, 0.115f), new Ring(0, 0.685f, 0.99f, 0.078f, 0.068f, 0.085f), new Ring(0, 0.655f, 1.06f, 0.064f, 0.055f, 0.068f), new Ring(0, 0.635f, 1.12f, 0.053f, 0.048f, 0.052f), new Ring(0, 0.625f, 1.155f, 0.03f, 0.03f, 0.03f),
            }, 14, 3, p => p.z < 0.72f ? Two(0, 1, (p.z - 0.46f) / 0.16f) : Two(1, AnimalRig.Head, (p.z - 0.73f) / 0.1f), 0.18f, capStart: false);
            b.Loft(Part.Tail, new[] { new Ring(0, 0.78f, -0.80f, 0.045f, 0.03f, 0.035f), new Ring(0, 0.70f, -0.87f, 0.03f, 0.02f, 0.025f), new Ring(0, 0.67f, -0.875f, 0.01f, 0.01f, 0.01f) }, 6, 1, _ => One(0), capStart: false);
            b.Bulge(new float3(0f, 1.03f, 0.40f), new float3(0.14f, 0.1f, 0.17f), 0.03f);                        // the hump
            b.Bulge(new float3(0.25f, 0.74f, 0.40f), new float3(0.14f, 0.2f, 0.15f), 0.03f);
            b.Bulge(new float3(0.24f, 0.72f, -0.52f), new float3(0.14f, 0.2f, 0.18f), 0.03f);
            b.Bulge(new float3(0.13f, 0.71f, 0.85f), new float3(0.05f, 0.07f, 0.07f), 0.016f);                   // the cheeks
            b.Bulge(new float3(0.03f, 0.655f, 1.155f), new float3(0.013f, 0.013f, 0.014f), -0.008f);
            b.Eye(AnimalRig.Head, new float3(0.078f, 0.782f, 0.95f), 0.0125f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.11f, 0.855f, 0.81f), new float3(s * 0.155f, 0.96f, 0.79f), new float3(s * 0.35f, 0f, 0.93f), 0.115f, 0.45f, 1f);
            }
            AnimalLooks.Paws(b, rig, new AnimalLooks.Limb { Cannon = 0.07f, ForeW = 0.135f, ForeD = 0.17f, ForeUp = 0.12f, HindW = 0.145f, HindD = 0.2f, HindUp = 0.08f, Join = 0.16f, Plain = 1f }, 0.125f, 0.088f, 0.16f);
            if (lod == 0)
                for (int leg = 0; leg < 4; leg++)
                    for (int t = 0; t < 5; t++)
                    {
                        float x = rig.HipPivot[leg].x + (t - 2) * 0.034f, z = rig.KneePivot(leg).z + (leg < 2 ? 0.18f : 0.23f) - math.abs(t - 2) * 0.01f, len = leg < 2 ? 0.055f : 0.03f; int lo = 6 + leg;
                        b.Loft(Part.Horn, new[] { new Ring(new float3(x, 0.045f, z - 0.01f), 0.010f), new Ring(new float3(x, 0.03f, z + len * 0.6f), 0.007f), new Ring(new float3(x, 0.006f, z + len), 0.003f) }, 4, 1, _ => One(lo), capStart: false, round: true);
                    }
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn) return new Coat { C = Claw };
                if (at.Part == Part.EarInside) return new Coat { C = Vary(Tips, p, 0.08f), Shag = 0.6f };
                var col = Mix(Fur, Under, Step(-0.1f, -0.8f, at.N.y));
                float shag = 0.75f;
                if (at.Part == Part.Body) col = Mix(col, Tips, Step(0.2f, 0.9f, at.N.y) * (0.35f + 0.45f * Step(-0.1f, 0.4f, p.z)));
                if (at.Part == Part.Leg) { col = Mix(col, Leg, Step(0.58f, 0.34f, p.y)); shag = 0.35f + 0.35f * Step(0.1f, 0.4f, p.y); }
                if (at.Part == Part.Ear) col = Shade(Fur, 0.8f);
                if (at.Part == Part.Head)
                {
                    col = Mix(col, Tips, Step(0.1f, 0.8f, at.N.y) * 0.35f + Step(0.7f, 0.9f, p.z) * 0.3f);
                    col = Mix(col, Snout, Step(0.95f, 1.03f, p.z) * 0.85f);
                    col = Mix(col, Dark, Step(1.13f, 1.145f, p.z) * Step(0.62f, 0.635f, p.y) + Near(side, new float3(0.078f, 0.782f, 0.95f), 0.026f) * 0.7f
                        + 0.6f * Step(0.012f, 0.004f, math.abs(p.y - (0.618f + (1.14f - p.z) * 0.12f))) * Step(1.0f, 1.03f, p.z));            // nose, eye rims, the mouth line
                    shag = 0.65f - 0.5f * Step(0.9f, 1.05f, p.z);
                }
                return new Coat { C = Vary(col, p, 0.07f), Shag = shag, Fx = Step(1.135f, 1.15f, p.z) * Step(0.625f, 0.64f, p.y) > 0.6f && at.Part == Part.Head ? -1f : 0f };
            };
            return b;
        }
    }
}
