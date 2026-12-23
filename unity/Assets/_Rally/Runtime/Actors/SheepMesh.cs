using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// A sheep of the Norwegian white breed (norsk kvit sau), built in code: ~0.7 m at the withers in summer wool, ~75 kg; a deep round barrel of wool on
    /// short thin legs, a clean white face with a slightly arched nose and a pinkish muzzle, the ears held out sideways, a short woolly tail. Grown
    /// sheep (<c>adult</c>) carry the bell on a strap that every flock on the fjell has (bjølle); lambs have none, a shorter face and longer legs, and are drawn at
    /// ~60 % size (AnimalView).
    /// </summary>
    public static class SheepMesh
    {
        static readonly Color32 Wool = new Color32(208, 198, 176, 0), Under = new Color32(156, 140, 114, 0), Face = new Color32(216, 206, 190, 0), Pink = new Color32(200, 158, 146, 0), Leg = new Color32(212, 200, 182, 0),
            Bell = new Color32(150, 118, 58, 0), Strap = new Color32(58, 40, 28, 0), Dark = new Color32(52, 42, 38, 0);

        public static AnimalMesh Make(bool adult, int lod, out Painter paint)
        {
            var rig = AnimalRig.Sheep;
            var b = new AnimalMesh(lod, 1.2f);
            float w = adult ? 1f : 0.82f, low = adult ? 1f : 0.8f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.56f, -0.45f, 0.06f, 0.06f, 0.08f), new Ring(0, 0.555f, -0.415f, 0.15f * w, 0.12f, 0.17f * low), new Ring(0, 0.55f, -0.29f, 0.205f * w, 0.155f, 0.235f * low), new Ring(0, 0.545f, -0.10f, 0.225f * w, 0.155f, 0.25f * low), new Ring(0, 0.545f, 0.08f, 0.22f * w, 0.155f, 0.25f * low),
                new Ring(0, 0.555f, 0.23f, 0.195f * w, 0.155f, 0.235f * low), new Ring(0, 0.575f, 0.33f, 0.14f * w, 0.135f, 0.18f * low), new Ring(0, 0.595f, 0.385f, 0.06f, 0.07f, 0.08f),
            }, 18, 3, _ => One(0));
            float fl = adult ? 0.76f : 0.62f;
            float Z(float z) => 0.47f + (z - 0.47f) * fl;
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.60f, 0.23f, 0.125f * w, 0.13f, 0.16f), new Ring(0, 0.67f, 0.34f, 0.098f * w, 0.10f, 0.125f), new Ring(0, 0.74f, 0.42f, 0.076f, 0.075f, 0.09f), new Ring(0, 0.775f, 0.475f, 0.063f, 0.058f, 0.075f),
                new Ring(0, 0.765f, Z(0.53f), 0.055f, 0.047f, 0.071f), new Ring(0, 0.735f, Z(0.59f), 0.044f, 0.043f, 0.058f), new Ring(0, 0.708f, Z(0.645f), 0.034f, 0.037f, 0.044f), new Ring(0, 0.684f, Z(0.685f), 0.029f, 0.029f, 0.031f), new Ring(0, 0.672f, Z(0.702f), 0.016f, 0.015f, 0.015f),
            }, 14, 3, p => p.z < 0.43f ? Two(0, 1, (p.z - 0.25f) / 0.1f) : Two(1, AnimalRig.Head, (p.z - 0.42f) / 0.06f), 0.11f, capStart: false);
            b.Loft(Part.Tail, new[] { new Ring(0, 0.62f, -0.42f, 0.045f, 0.035f, 0.035f), new Ring(0, 0.55f, -0.475f, 0.04f, 0.03f, 0.03f), new Ring(0, 0.45f, -0.485f, 0.033f, 0.026f, 0.026f), new Ring(0, 0.40f, -0.48f, 0.012f, 0.01f, 0.01f) }, 8, 1, _ => One(0), 0.03f);
            b.Bulge(new float3(0.05f, 0.735f, 0.50f), new float3(0.025f, 0.03f, 0.035f), 0.007f);
            b.Bulge(new float3(0.013f, 0.694f, Z(0.70f)), new float3(0.008f, 0.007f, 0.008f), -0.005f);
            b.Eye(AnimalRig.Head, new float3(0.049f, 0.782f, Z(0.535f)), 0.0105f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.045f, 0.80f, 0.475f), new float3(s * 0.155f, 0.785f, 0.455f), new float3(s * 0.15f, -0.25f, 0.95f), 0.05f, 0.5f, 0.4f);
            }
            if (adult)
            {
                // The strap round the neck behind the jaw and the bell under the throat.
                b.Loft(Part.Horn, new[] { new Ring(0, 0.65f, 0.425f, 0.007f, 0.012f, 0.012f), new Ring(0, 0.60f, 0.43f, 0.007f, 0.012f, 0.012f) }, 6, 1, _ => One(1), leg: 8, capStart: false);
                b.Loft(Part.Horn, new[] { new Ring(0, 0.605f, 0.43f, 0.022f, 0.018f, 0.018f), new Ring(0, 0.585f, 0.43f, 0.028f, 0.023f, 0.023f), new Ring(0, 0.545f, 0.43f, 0.036f, 0.029f, 0.029f), new Ring(0, 0.54f, 0.43f, 0.028f, 0.022f, 0.022f) }, 9, 1, _ => One(1), leg: 7);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = adult ? 0.0155f : 0.018f, ForeW = 0.055f, ForeD = 0.07f, ForeUp = 0.06f, HindW = 0.065f, HindD = 0.09f, HindUp = 0.06f, Join = 0.06f }, 1f, 0.7f);
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn) return new Coat { C = at.Leg == 8 ? Strap : Vary(Bell, p, 0.1f), Fx = at.Leg == 8 ? 0f : -1f };
                if (at.Part == Part.EarInside) return new Coat { C = Vary(Mix(Pink, Face, 0.35f), p, 0.05f), Shag = 0.1f };
                // Wool: cream, greyer and dirtier below; Rally/Fur draws its tight locks from the hair length.
                var col = Mix(Wool, Under, Step(-0.1f, -0.9f, at.N.y) * 0.8f + Step(0.45f, 0.32f, p.y) * 0.3f);
                float shag = 2f;
                if (at.Part == Part.Leg) { float skin = Step(0.36f, 0.30f, p.y); col = Mix(col, Leg, skin); col = Mix(col, Dark, Step(0.09f, 0.05f, p.y) * 0.3f); shag = 2f - 1.95f * skin; }
                if (at.Part == Part.Ear) { col = Face; shag = 0.1f; }
                if (at.Part == Part.Head)
                {
                    float bare = Step(0.47f, 0.51f, p.z + (p.y - 0.77f) * 0.25f);
                    col = Mix(col, Face, bare); shag = 2f - 1.93f * bare;
                    col = Mix(col, Pink, Step(Z(0.67f), Z(0.70f), p.z) * Step(0.026f, 0.012f, side.x) * 0.7f);
                    col = Mix(col, Dark, Near(side, new float3(0.013f, 0.694f, Z(0.70f)), 0.012f) * 0.9f + Near(side, new float3(0.0475f, 0.782f, Z(0.535f)), 0.019f) * 0.5f
                        + 0.8f * Step(0.005f, 0.0015f, math.abs(p.y - (0.667f + (Z(0.70f) - p.z) * 0.25f))) * Step(Z(0.64f), Z(0.66f), p.z));
                }
                return new Coat { C = Vary(col, p, 0.04f), Shag = shag, Fx = 0f };
            };
            return b;
        }
    }
}
