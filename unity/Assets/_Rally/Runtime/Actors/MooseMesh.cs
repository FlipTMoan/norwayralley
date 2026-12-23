using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The moose (Alces alces, elg), built in code. Proportions from the species' measurements: ~2.0 m at the withers, the shoulder hump
    /// clearly above the rump, a short deep body on long legs (belly ~1.1 m up), a short thick neck carried level, the long heavy
    /// head ending in the broad nose that hangs over the chin, the bell under the throat, long ears, a stub tail; bulls with broad palmate antlers
    /// (~1.5 m) from May to December. Blackish-brown back and mane, browner flanks, the long legs pale grey from above the knees down; greyer in winter.
    /// </summary>
    public static class MooseMesh
    {
        static readonly Color32 Back = new Color32(56, 43, 33, 0), Flank = new Color32(82, 63, 47, 0), Belly = new Color32(92, 77, 62, 0), WinterFlank = new Color32(98, 84, 69, 0);
        static readonly Color32 Shank = new Color32(156, 144, 124, 0), Face = new Color32(80, 62, 47, 0), Nose = new Color32(108, 92, 76, 0), Nostril = new Color32(24, 19, 16, 0), InEar = new Color32(142, 126, 106, 0);

        public static AnimalMesh Make(bool bull, bool winter, Antlers antlers, int lod, out Painter paint)
        {
            var rig = AnimalRig.Moose;
            var b = new AnimalMesh(lod, 0.85f);
            // Trunk, rump to brisket: withers ~2.0 m over the shoulders, the back sloping to the hips, the chest deep, the flank tucked up.
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 1.55f, -1.00f, 0.06f, 0.07f, 0.09f), new Ring(0, 1.54f, -0.95f, 0.15f, 0.17f, 0.22f), new Ring(0, 1.52f, -0.80f, 0.22f, 0.25f, 0.30f),
                new Ring(0, 1.51f, -0.52f, 0.25f, 0.29f, 0.29f), new Ring(0, 1.50f, -0.18f, 0.29f, 0.31f, 0.35f), new Ring(0, 1.51f, 0.15f, 0.31f, 0.36f, 0.42f),
                new Ring(0, 1.53f, 0.42f, 0.29f, 0.45f, 0.44f), new Ring(0, 1.56f, 0.62f, 0.26f, 0.44f, 0.43f), new Ring(0, 1.60f, 0.80f, 0.20f, 0.33f, 0.36f),
                new Ring(0, 1.62f, 0.93f, 0.11f, 0.18f, 0.20f), new Ring(0, 1.62f, 0.99f, 0.04f, 0.06f, 0.07f),
            }, 16, 3, _ => One(0));
            // Neck and head: level out of the hump, then the long face down to the bulb of the nose.
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 1.62f, 0.60f, 0.15f, 0.28f, 0.30f), new Ring(0, 1.69f, 0.90f, 0.155f, 0.25f, 0.27f), new Ring(0, 1.73f, 1.12f, 0.135f, 0.19f, 0.22f),
                new Ring(0, 1.755f, 1.28f, 0.12f, 0.145f, 0.19f), new Ring(0, 1.72f, 1.42f, 0.11f, 0.12f, 0.165f), new Ring(0, 1.63f, 1.56f, 0.092f, 0.10f, 0.135f),
                new Ring(0, 1.53f, 1.70f, 0.08f, 0.095f, 0.11f), new Ring(0, 1.43f, 1.83f, 0.082f, 0.115f, 0.10f), new Ring(0, 1.345f, 1.935f, 0.092f, 0.125f, 0.095f),
                new Ring(0, 1.27f, 2.005f, 0.088f, 0.095f, 0.075f), new Ring(0, 1.225f, 2.035f, 0.05f, 0.05f, 0.045f),
            }, 13, 3, p => p.z < 1.12f ? Two(0, 1, (p.z - 0.72f) / 0.24f) : Two(1, AnimalRig.Head, (p.z - 1.16f) / 0.16f), 0.2f, capStart: false);
            b.Loft(Part.Head, new[] { new Ring(0, 1.44f, 1.66f, 0.055f, 0.04f, 0.05f), new Ring(0, 1.30f, 1.82f, 0.056f, 0.04f, 0.045f), new Ring(0, 1.205f, 1.92f, 0.05f, 0.035f, 0.035f), new Ring(0, 1.17f, 1.955f, 0.025f, 0.02f, 0.02f) },
                8, 2, _ => One(AnimalRig.Head), capStart: false);                                              // the chin, behind the hanging nose
            b.Loft(Part.Tail, new[] { new Ring(0, 1.56f, 1.17f, 0.03f, 0.07f, 0.07f), new Ring(0, 1.43f, 1.22f, 0.03f, 0.055f, 0.06f), new Ring(0, bull ? 1.24f : 1.33f, 1.24f, 0.024f, 0.035f, 0.035f), new Ring(0, bull ? 1.13f : 1.27f, 1.245f, 0.008f, 0.012f, 0.012f) },
                8, 2, _ => One(1), capStart: false, leg: 9);                                                     // the bell
            b.Loft(Part.Tail, new[] { new Ring(0, 1.62f, -0.96f, 0.045f, 0.03f, 0.03f), new Ring(0, 1.55f, -1.03f, 0.035f, 0.02f, 0.022f), new Ring(0, 1.49f, -1.045f, 0.012f, 0.01f, 0.01f) }, 6, 1, _ => One(0), capStart: false);
            b.Bulge(new float3(0.24f, 1.55f, 0.46f), new float3(0.16f, 0.30f, 0.16f), 0.03f);                    // the shoulder blade
            b.Bulge(new float3(0.22f, 1.56f, -0.72f), new float3(0.16f, 0.24f, 0.2f), 0.035f);                   // the haunch
            b.Bulge(new float3(0.24f, 1.36f, -0.36f), new float3(0.2f, 0.2f, 0.12f), -0.03f);                    // the hollow flank
            b.Bulge(new float3(0.1f, 1.72f, 1.42f), new float3(0.05f, 0.05f, 0.09f), 0.012f);                    // the brow over the eye
            b.Bulge(new float3(0.10f, 1.60f, 1.38f), new float3(0.06f, 0.09f, 0.09f), 0.018f);                   // the jaw
            b.Bulge(new float3(0.075f, 1.33f, 2.0f), new float3(0.03f, 0.03f, 0.03f), -0.014f);                  // the nostrils
            b.Eye(AnimalRig.Head, new float3(0.098f, 1.725f, 1.455f), 0.021f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.085f, 1.85f, 1.31f), new float3(s * 0.27f, 2.04f, 1.22f), new float3(s * 0.55f, -0.15f, 0.8f), 0.12f, 0.45f, 0.2f);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.034f, ForeW = 0.10f, ForeD = 0.17f, ForeUp = 0.28f, HindW = 0.115f, HindD = 0.21f, HindUp = 0.2f, Join = 0.14f });
            if (antlers != Antlers.None)
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f, k = antlers == Antlers.Velvet ? 0.8f : 1f, thick = antlers == Antlers.Velvet ? 1.35f : 1f;
                    float3 root = new float3(s * 0.075f, 1.85f, 1.37f);
                    float3 Q(float x, float y, float z) => root + new float3(s * (x - 0.075f), y - 1.85f, z - 1.37f) * k;
                    b.Tine(AnimalRig.Head, 0.04f * thick, 0.036f * thick, root, Q(0.19f, 1.90f, 1.36f), Q(0.31f, 1.95f, 1.34f));
                    b.Plate(AnimalRig.Head, 0.024f * thick, Q(0.55f, 2.035f, 1.22f), new[]
                    {
                        Q(0.23f, 1.905f, 1.39f), Q(0.24f, 1.92f, 1.32f), Q(0.38f, 2.01f, 1.12f), Q(0.52f, 2.12f, 0.99f), Q(0.64f, 2.17f, 1.02f),
                        Q(0.73f, 2.18f, 1.13f), Q(0.76f, 2.17f, 1.25f), Q(0.71f, 2.12f, 1.36f), Q(0.58f, 2.04f, 1.42f), Q(0.44f, 1.98f, 1.43f),
                    });
                    void Point(float x, float y, float z, float dx, float dy, float dz) => b.Tine(AnimalRig.Head, 0.017f * thick, 0.005f * thick, Q(x - dx * 0.12f, y - dy * 0.05f, z - dz * 0.12f), Q(x + dx * 0.55f, y + dy * 0.4f, z + dz * 0.55f), Q(x + dx, y + dy, z + dz));
                    Point(0.46f, 2.08f, 1.04f, 0.0f, 0.13f, -0.12f); Point(0.60f, 2.15f, 1.01f, 0.07f, 0.16f, -0.09f); Point(0.71f, 2.17f, 1.10f, 0.13f, 0.15f, -0.03f);
                    Point(0.75f, 2.16f, 1.24f, 0.14f, 0.14f, 0.05f); Point(0.70f, 2.10f, 1.36f, 0.12f, 0.13f, 0.12f); Point(0.55f, 2.03f, 1.42f, 0.06f, 0.12f, 0.17f); Point(0.40f, 1.97f, 1.42f, -0.01f, 0.09f, 0.19f);
                }
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P;
                if (at.Part == Part.Horn) return AnimalLooks.Antler(at, antlers, 1.86f, 0.3f);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(InEar, p, 0.08f), Shag = 0.3f };
                var flank = winter ? Mix(Flank, WinterFlank, 0.7f) : Flank;
                float shag = winter ? 0.6f : 0.35f;
                var col = Mix(flank, Back, Step(0.05f, 0.8f, at.N.y) * 0.9f + Step(1.55f, 1.95f, p.y) * 0.4f);
                if (at.Part == Part.Body) col = Mix(col, Belly, Step(-0.35f, -0.85f, at.N.y));
                if (at.Part == Part.Leg)
                {
                    col = Mix(col, Shank, Step(1.02f, 0.68f, p.y + (at.Leg < 2 ? 0f : -0.05f)));
                    col = Mix(col, Flank, Step(0.24f, 0.13f, p.y) * 0.55f);                                      // darker pasterns
                    shag *= Step(0.4f, 1f, p.y);
                }
                if (at.Part == Part.Head)
                {
                    col = Mix(col, Face, Step(1.3f, 1.45f, p.z) * 0.8f);
                    col = Mix(col, Nose, Step(1.72f, 1.95f, p.z) * 0.85f);
                    col = Mix(col, Nostril, Near(new float3(math.abs(p.x), p.y, p.z), new float3(0.075f, 1.33f, 2.005f), 0.035f));
                    col = Mix(col, Nostril, Near(new float3(math.abs(p.x), p.y, p.z), new float3(0.1f, 1.725f, 1.455f), 0.045f) * 0.6f);
                    shag *= Step(1.7f, 1.2f, p.z) * 0.8f + 0.2f;
                }
                if (at.Part == Part.Tail) shag = 0.8f;
                return new Coat { C = Vary(col, p, 0.05f), Shag = shag };
            };
            return b;
        }
    }
}
