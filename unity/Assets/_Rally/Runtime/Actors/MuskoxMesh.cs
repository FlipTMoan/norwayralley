using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The muskox (Ovibos moschatus, moskus) of Dovrefjell, built in code: ~1.4 m at the shoulder hump, a long boxy body under a skirt of guard hair
    /// that hangs to the lower legs, a big head carried low, the horns from a boss across the forehead (broad on bulls) down the
    /// cheeks and up at the tips. Dark brown, a pale saddle, pale lower legs and muzzle.
    /// </summary>
    public static class MuskoxMesh
    {
        static readonly Color32 Hair = new Color32(74, 55, 41, 0), Skirt = new Color32(56, 42, 32, 0), Saddle = new Color32(142, 116, 84, 0), Mane = new Color32(88, 65, 48, 0), Pale = new Color32(168, 150, 124, 0),
            Muzzle = new Color32(132, 116, 98, 0), Boss = new Color32(138, 122, 98, 0), Horn = new Color32(186, 172, 144, 0), Tip = new Color32(36, 30, 25, 0), Dark = new Color32(20, 16, 13, 0);

        public static AnimalMesh Make(bool bull, int lod, out Painter paint)
        {
            var rig = AnimalRig.Muskox;
            var b = new AnimalMesh(lod, 0.8f);
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.92f, -0.92f, 0.08f, 0.10f, 0.14f), new Ring(0, 0.92f, -0.87f, 0.24f, 0.26f, 0.42f), new Ring(0, 0.93f, -0.68f, 0.35f, 0.33f, 0.58f, 0.85f), new Ring(0, 0.95f, -0.32f, 0.40f, 0.35f, 0.62f, 0.82f),
                new Ring(0, 0.97f, 0.05f, 0.42f, 0.38f, 0.65f, 0.82f), new Ring(0, 0.98f, 0.32f, 0.40f, 0.46f, 0.66f, 0.85f), new Ring(0, 0.97f, 0.54f, 0.35f, 0.45f, 0.62f, 0.9f), new Ring(0, 0.94f, 0.72f, 0.26f, 0.33f, 0.50f), new Ring(0, 0.92f, 0.82f, 0.10f, 0.14f, 0.20f),
            }, 18, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 1.00f, 0.52f, 0.27f, 0.34f, 0.48f), new Ring(0, 0.98f, 0.70f, 0.235f, 0.26f, 0.46f), new Ring(0, 0.95f, 0.84f, 0.185f, 0.18f, 0.36f), new Ring(0, 0.91f, 0.94f, 0.155f, 0.135f, 0.26f),
                new Ring(0, 0.83f, 1.02f, 0.13f, 0.11f, 0.19f), new Ring(0, 0.72f, 1.10f, 0.105f, 0.095f, 0.14f), new Ring(0, 0.62f, 1.18f, 0.098f, 0.09f, 0.11f), new Ring(0, 0.55f, 1.24f, 0.092f, 0.08f, 0.08f), new Ring(0, 0.515f, 1.275f, 0.05f, 0.045f, 0.045f),
            }, 14, 3, p => p.z < 0.84f ? Two(0, 1, (p.z - 0.58f) / 0.16f) : Two(1, AnimalRig.Head, (p.z - 0.85f) / 0.08f), 0.24f, capStart: false);
            b.Bulge(new float3(0f, 1.42f, 0.42f), new float3(0.2f, 0.12f, 0.22f), 0.035f);                       // the hump
            b.Bulge(new float3(0.3f, 1.1f, 0.42f), new float3(0.2f, 0.25f, 0.2f), 0.02f);
            b.Bulge(new float3(0.28f, 1.05f, -0.62f), new float3(0.2f, 0.25f, 0.2f), 0.02f);
            b.Bulge(new float3(0.05f, 0.60f, 1.255f), new float3(0.025f, 0.022f, 0.025f), -0.012f);
            b.Eye(AnimalRig.Head, new float3(0.115f, 0.86f, 1.045f), 0.018f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.16f, 0.95f, 0.90f), new float3(s * 0.26f, 0.93f, 0.82f), new float3(s * 0.4f, 0f, 0.9f), 0.07f, 0.5f, 0.7f);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.034f, ForeW = 0.10f, ForeD = 0.14f, ForeUp = 0.1f, HindW = 0.12f, HindD = 0.17f, HindUp = 0.1f, Join = 0f }, 1.15f, 0.8f);
            float th = bull ? 1f : 0.62f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                // The boss is the flattened root of each horn, meeting over the forehead; the horn hugs the cheek and hooks up.
                b.Loft(Part.Horn, new[]
                {
                    new Ring(new float3(s * (bull ? 0.012f : 0.06f), 1.045f, 0.955f), 0.075f * th) , new Ring(new float3(s * 0.09f, 1.06f, 0.96f), 0.082f * th), new Ring(new float3(s * 0.18f, 1.02f, 0.97f), 0.068f * th),
                    new Ring(new float3(s * 0.235f, 0.91f, 0.99f), 0.054f * th), new Ring(new float3(s * 0.25f, 0.79f, 1.02f), 0.044f * th), new Ring(new float3(s * 0.29f, 0.715f, 1.08f), 0.035f * th),
                    new Ring(new float3(s * 0.36f, 0.725f, 1.13f), 0.026f * th), new Ring(new float3(s * 0.41f, 0.80f, 1.14f), 0.016f * th), new Ring(new float3(s * 0.43f, 0.87f, 1.12f), 0.005f),
                }, 9, 2, _ => One(AnimalRig.Head), round: true);
            }
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn)
                {
                    var h = Mix(Boss, Horn, at.U / 0.35f); h = Mix(h, Tip, Step(0.72f, 0.92f, at.U));
                    return new Coat { C = Vary(h, p, 0.05f), Shag = 0.1f * (1f - at.U) };
                }
                if (at.Part == Part.EarInside) return new Coat { C = Vary(Mane, p, 0.08f), Shag = 0.6f };
                var col = Mix(Hair, Skirt, Step(0.85f, 0.45f, p.y));
                float shag = 1f;
                if (at.Part == Part.Body)
                {
                    col = Mix(col, Mane, Step(0.15f, 0.45f, p.z) * Step(0.0f, 0.6f, at.N.y) * 0.7f);
                    col = Mix(col, Saddle, Step(0.45f, 0.85f, at.N.y) * Step(-0.62f, -0.35f, p.z) * Step(0.24f, 0.02f, p.z));
                }
                if (at.Part == Part.Leg) { col = Mix(Skirt, Pale, Step(0.44f, 0.34f, p.y)); shag = 0.25f; }
                if (at.Part == Part.Head)
                {
                    col = Mix(Mane, Hair, Step(0.6f, 0.95f, p.z));
                    col = Mix(col, Muzzle, Step(1.16f, 1.25f, p.z) * 0.9f);
                    col = Mix(col, Dark, Near(side, new float3(0.05f, 0.60f, 1.255f), 0.028f) + Near(side, new float3(0.125f, 0.86f, 1.045f), 0.035f) * 0.6f);
                    shag = 0.9f - 0.65f * Step(1.0f, 1.15f, p.z);
                }
                return new Coat { C = Vary(col, p, 0.07f), Shag = shag };
            };
            return b;
        }
    }
}
