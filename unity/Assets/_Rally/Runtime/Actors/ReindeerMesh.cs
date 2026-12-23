using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The reindeer (Rangifer tarandus, rein), built in code: ~1.1 m at the shoulder, a deep barrel on rather short legs, the neck carried
    /// low and forward with a hanging mane, a broad hairy muzzle, big spreading hooves. Dark grey-brown and short-haired in summer; in winter a long pale coat
    /// with a white neck and mane, a dark flank band and a white rump. Antlers on both sexes in their season (<see cref="AnimalLooks.AntlersOf"/>): the
    /// bull's long beams swept back and forward again with a brow shovel, the cow's small and thin.
    /// </summary>
    public static class ReindeerMesh
    {
        static readonly Color32 Back = new Color32(86, 70, 55, 0), Flank = new Color32(108, 91, 74, 0), Belly = new Color32(206, 197, 180, 0), WinterBack = new Color32(136, 122, 104, 0), WinterFlank = new Color32(164, 151, 131, 0),
            Mane = new Color32(222, 214, 198, 0), Face = new Color32(84, 68, 55, 0), Muzzle = new Color32(122, 106, 90, 0), Leg = new Color32(74, 59, 46, 0), Sock = new Color32(206, 197, 178, 0), Dark = new Color32(28, 22, 18, 0);

        /// <summary>The tip of the nose in model space (on the head bone): Rudolph's red nose sits here.</summary>
        public static readonly float3 Nose = new float3(0f, 0.945f, 1.11f);

        public static AnimalMesh Make(bool bull, bool winter, Antlers antlers, int lod, out Painter paint)
        {
            var rig = AnimalRig.Reindeer;
            var b = new AnimalMesh(lod, 1f);
            float coat = winter ? 1.05f : 0.97f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.94f, -0.70f, 0.05f, 0.05f, 0.06f), new Ring(0, 0.93f, -0.65f, 0.13f, 0.12f, 0.16f), new Ring(0, 0.92f, -0.50f, 0.19f * coat, 0.155f, 0.22f), new Ring(0, 0.90f, -0.25f, 0.215f * coat, 0.155f, 0.255f * coat),
                new Ring(0, 0.88f, 0.05f, 0.235f * coat, 0.165f, 0.285f * coat), new Ring(0, 0.89f, 0.28f, 0.215f * coat, 0.195f, 0.29f * coat), new Ring(0, 0.92f, 0.44f, 0.17f, 0.18f, 0.25f), new Ring(0, 0.95f, 0.55f, 0.10f, 0.12f, 0.16f), new Ring(0, 0.96f, 0.60f, 0.04f, 0.05f, 0.06f),
            }, 18, 3, _ => One(0));
            float mane = winter ? 1f : 0.55f;
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.92f, 0.33f, 0.11f, 0.13f, 0.20f), new Ring(0, 1.00f, 0.54f, 0.105f, 0.13f, 0.17f + 0.08f * mane), new Ring(0, 1.06f, 0.67f, 0.085f, 0.09f, 0.12f + 0.09f * mane), new Ring(0, 1.105f, 0.77f, 0.075f, 0.07f, 0.10f),
                new Ring(0, 1.085f, 0.85f, 0.068f, 0.062f, 0.09f), new Ring(0, 1.035f, 0.94f, 0.056f, 0.052f, 0.07f), new Ring(0, 0.985f, 1.02f, 0.054f, 0.05f, 0.06f), new Ring(0, 0.95f, 1.07f, 0.055f, 0.048f, 0.052f), new Ring(0, 0.93f, 1.10f, 0.035f, 0.03f, 0.03f),
            }, 14, 3, p => p.z < 0.68f ? Two(0, 1, (p.z - 0.42f) / 0.14f) : Two(1, AnimalRig.Head, (p.z - 0.69f) / 0.1f), 0.17f, capStart: false);
            b.Loft(Part.Tail, new[] { new Ring(0, 1.0f, -0.66f, 0.04f, 0.025f, 0.03f), new Ring(0, 0.94f, -0.715f, 0.035f, 0.02f, 0.025f), new Ring(0, 0.88f, -0.725f, 0.012f, 0.01f, 0.01f) }, 6, 1, _ => One(0), capStart: false);
            b.Bulge(new float3(0.17f, 0.93f, 0.32f), new float3(0.12f, 0.2f, 0.12f), 0.02f);
            b.Bulge(new float3(0.16f, 0.93f, -0.48f), new float3(0.12f, 0.16f, 0.14f), 0.022f);
            b.Bulge(new float3(0.18f, 0.80f, -0.26f), new float3(0.14f, 0.12f, 0.09f), -0.018f);
            b.Bulge(new float3(0.065f, 1.02f, 0.85f), new float3(0.04f, 0.05f, 0.06f), 0.010f);                  // the jaw
            b.Bulge(new float3(0.062f, 1.10f, 0.86f), new float3(0.03f, 0.03f, 0.05f), 0.007f);
            b.Bulge(new float3(0.04f, 0.955f, 1.10f), new float3(0.018f, 0.018f, 0.018f), -0.008f);
            b.Eye(AnimalRig.Head, new float3(0.0595f, 1.095f, 0.868f), 0.014f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.055f, 1.145f, 0.765f), new float3(s * 0.165f, 1.20f, 0.71f), new float3(s * 0.4f, -0.1f, 0.9f), 0.07f, 0.5f, 0.6f);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.021f, ForeW = 0.07f, ForeD = 0.11f, ForeUp = 0.18f, HindW = 0.08f, HindD = 0.14f, HindUp = 0.14f, Join = 0.09f }, 1.35f);
            if (antlers != Antlers.None)
            {
                float k = (bull ? 1f : 0.5f) * (antlers == Antlers.Velvet ? 0.75f : 1f), th = (bull ? 1f : 0.62f) * (antlers == Antlers.Velvet ? 1.35f : 1f);
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f, uneven = e == 0 ? 1f : 0.96f;
                    float3 root = new float3(s * 0.035f, 1.165f, 0.755f);
                    float3 A(float x, float y, float z) => root + new float3(s * x, y, z) * k * uneven;
                    b.Tine(AnimalRig.Head, 0.021f * th, 0.0095f * th, root, A(0.07f, 0.13f, -0.10f), A(0.17f, 0.32f, -0.24f), A(0.27f, 0.55f, -0.28f), A(0.31f, 0.78f, -0.18f), A(0.27f, 0.95f, -0.02f));
                    b.Tine(AnimalRig.Head, 0.014f * th, 0.007f * th, A(0.01f, 0.03f, -0.01f), A(e == 0 ? 0.03f : -0.01f, 0.07f, 0.12f), A(e == 0 ? 0.04f : -0.02f, 0.06f, 0.24f));
                    b.Tine(AnimalRig.Head, 0.013f * th, 0.006f * th, A(0.09f, 0.17f, -0.13f), A(0.15f, 0.27f, -0.02f), A(0.18f, 0.40f, 0.05f));
                    if (bull || lod == 0) b.Tine(AnimalRig.Head, 0.011f * th, 0.005f * th, A(0.26f, 0.52f, -0.28f), A(0.29f, 0.60f, -0.38f), A(0.30f, 0.68f, -0.43f));
                    b.Tine(AnimalRig.Head, 0.011f * th, 0.005f * th, A(0.31f, 0.75f, -0.20f), A(0.36f, 0.88f, -0.22f), A(0.37f, 1.0f, -0.20f));
                    b.Tine(AnimalRig.Head, 0.011f * th, 0.005f * th, A(0.29f, 0.87f, -0.10f), A(0.33f, 0.99f, -0.06f), A(0.33f, 1.09f, 0.0f));
                }
            }
            static float Neck(float3 p) => Step(0.26f, 0.56f, p.z + (p.y - 0.95f) * 0.25f);   // the pale neck reaches back onto the shoulder
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn) return AnimalLooks.Antler(at, antlers, 1.16f, bull ? 0.9f : 0.5f);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(Mane, p, 0.08f), Shag = 0.4f };
                var back = winter ? WinterBack : Back; var flank = winter ? WinterFlank : Flank;
                float shag = winter ? 0.75f : 0.3f, pale = winter ? 1f : 0.55f;
                var col = Mix(flank, back, Step(0.1f, 0.85f, at.N.y));
                col = Mix(col, Shade(back, 0.86f), Step(0.62f, 0.70f, p.y) * Step(0.84f, 0.74f, p.y) * Step(0.35f, 0.7f, math.abs(at.N.x)) * 0.55f);   // the dark band low on the flank
                col = Mix(col, Belly, Step(-0.3f, -0.75f, at.N.y));
                col = Mix(col, Mane, Step(-0.56f, -0.66f, p.z) * Step(1.07f, 1.0f, p.y) * 0.95f);              // the rump patch
                if (at.Part == Part.Body || at.Part == Part.Head) col = Mix(col, Mane, Neck(p) * pale * (0.55f + 0.45f * Step(0.7f, 0f, at.N.y)));
                if (at.Part == Part.Leg)
                {
                    col = Mix(col, Leg, Step(0.66f, 0.46f, p.y));
                    col = Mix(col, Sock, Step(0.15f, 0.11f, p.y) * 0.8f);
                    shag *= Step(0.3f, 0.75f, p.y);
                }
                if (at.Part == Part.Head)
                {
                    col = Mix(col, Face, Step(0.70f, 0.80f, p.z));
                    col = Mix(col, Mane, Step(0.98f, 1.06f, p.z) * 0.45f + Near(side, new float3(0.06f, 1.095f, 0.868f), 0.045f) * 0.4f);
                    col = Mix(col, Muzzle, Step(1.05f, 1.09f, p.z) * 0.8f);
                    col = Mix(col, Dark, Near(side, new float3(0.04f, 0.955f, 1.10f), 0.018f) + Near(side, new float3(0.063f, 1.095f, 0.868f), 0.024f) * 0.7f);
                    shag = p.z < 0.75f ? math.max(shag, 0.4f + 0.5f * mane * Step(0.2f, -0.5f, at.S)) : 0.2f;
                }
                if (at.Part == Part.Tail) { col = Mane; shag = 0.6f; }
                return new Coat { C = Vary(col, p, 0.05f), Shag = shag };
            };
            return b;
        }
    }
}
