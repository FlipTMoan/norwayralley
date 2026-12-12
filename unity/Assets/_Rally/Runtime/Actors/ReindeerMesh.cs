using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The reindeer (Rangifer tarandus) of Finnmark, the reindeer herding areas and the wild herds of the southern fjell, built
    /// in code (~2k triangles): ~1.1 m at the shoulder, ~100 kg; a compact body on medium legs, the neck carried forward with
    /// its pale shaggy mane hanging underneath, the head a little low; grey-brown back and flanks, a pale neck and belly, the
    /// white rump patch and short white tail, dark legs with a pale band above the big spreading hooves, a dark muzzle.
    /// Antlers on both sexes (the only deer where the cows carry them too): long curved beams sweeping back and up, a brow tine
    /// forward over the face and tines at the top; cows' are thinner and about 60 % the size. Skinned to
    /// <see cref="AnimalRig.Reindeer"/>. <see cref="Nose"/> is where Rudolph's red nose goes (AnimalView).
    /// </summary>
    public static class ReindeerMesh
    {
        static readonly Color32 Back = new Color32(88, 76, 62, 0), Flank = new Color32(112, 98, 80, 0), Belly = new Color32(206, 198, 182, 0);
        static readonly Color32 Neck = new Color32(214, 206, 190, 0), Rump = new Color32(232, 228, 218, 0), Head = new Color32(92, 80, 66, 0);
        static readonly Color32 Muzzle = new Color32(58, 50, 44, 0), Leg = new Color32(70, 58, 46, 0), Band = new Color32(196, 188, 170, 0), Hoof = new Color32(34, 30, 26, 0);
        static readonly Color32 AntlerBase = new Color32(96, 80, 62, 0), Antler = new Color32(160, 140, 110, 0), AntlerTip = new Color32(204, 192, 168, 0), Ear = new Color32(96, 84, 70, 0);

        /// <summary>The tip of the nose in model space (on the neck bone): Rudolph's red nose sits here.</summary>
        public static readonly float3 Nose = new float3(0f, 0.935f, 1.09f);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh Build(bool bull)
        {
            var rig = AnimalRig.Reindeer;
            var b = new AnimalMesh { Shag = 0.35f };

            // Body, rump to brisket: withers ~1.13 m, a deep barrel, the belly ~0.58 m.
            b.Loft(new[]
            {
                new Ring(P(0, 0.93f, -0.72f), 0.05f, 0.05f, 0.05f),
                new Ring(P(0, 0.92f, -0.66f), 0.17f, 0.13f, 0.19f),
                new Ring(P(0, 0.90f, -0.50f), 0.23f, 0.15f, 0.26f),
                new Ring(P(0, 0.88f, -0.20f), 0.26f, 0.17f, 0.29f),
                new Ring(P(0, 0.88f, 0.10f), 0.27f, 0.19f, 0.30f),
                new Ring(P(0, 0.90f, 0.32f), 0.26f, 0.21f, 0.31f, 0.02f),
                new Ring(P(0, 0.93f, 0.48f), 0.21f, 0.18f, 0.28f),
                new Ring(P(0, 0.97f, 0.58f), 0.13f, 0.12f, 0.17f),
            }, 16, 3, _ => One(0), BodyColour);

            // Neck (the pale mane hanging under it) and a short head angled down to the broad hairy muzzle at ~0.94 m.
            b.Shag = 0.6f;
            b.Loft(new[]
            {
                new Ring(P(0, 0.95f, 0.40f), 0.17f, 0.19f, 0.28f),
                new Ring(P(0, 1.00f, 0.58f), 0.13f, 0.14f, 0.22f),
                new Ring(P(0, 1.06f, 0.70f), 0.10f, 0.10f, 0.12f),
                new Ring(P(0, 1.10f, 0.79f), 0.09f, 0.09f, 0.10f),
                new Ring(P(0, 1.07f, 0.88f), 0.08f, 0.075f, 0.09f),
                new Ring(P(0, 1.01f, 0.97f), 0.07f, 0.06f, 0.075f),
                new Ring(P(0, 0.96f, 1.04f), 0.062f, 0.05f, 0.06f),
                new Ring(P(0, 0.935f, 1.08f), 0.045f, 0.035f, 0.04f),
            }, 14, 3, p => Two(0, 1, (p.z - 0.46f) / 0.16f), HeadColour, false, true);

            b.Shag = 0.1f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), Ear, P(s * 0.055f, 1.13f, 0.80f), P(s * 0.065f, 1.16f, 0.82f), P(s * 0.15f, 1.18f, 0.79f), P(s * 0.07f, 1.12f, 0.77f));
            }
            b.Flat(One(0), Rump, P(-0.04f, 0.97f, -0.69f), P(0.04f, 0.97f, -0.69f), P(0, 0.86f, -0.73f));   // short white tail

            // Antlers on both sexes: the beam from the crown back, up and forward at the top; a brow tine over the face, a bez
            // tine forward from low on the beam, two tines at the top. Cows: 60 % the size, thinner.
            b.Shag = 0f;
            float k = bull ? 1f : 0.6f, th = bull ? 1f : 0.7f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                var root = P(s * 0.05f, 1.16f, 0.78f);   // on the crown, behind the eyes
                float3 A(float x, float y, float z) => root + (P(s * x, y, z) - P(s * 0.05f, 1.15f, 0.82f)) * k;
                Tine(b, th, A(0.05f, 1.15f, 0.82f), A(0.12f, 1.30f, 0.75f), A(0.20f, 1.50f, 0.63f), A(0.26f, 1.70f, 0.60f), A(0.27f, 1.85f, 0.68f), A(0.24f, 1.96f, 0.80f));
                Tine(b, th * 0.8f, A(0.07f, 1.20f, 0.80f), A(0.07f, 1.28f, 0.90f), A(0.05f, 1.33f, 1.00f));
                Tine(b, th * 0.7f, A(0.16f, 1.40f, 0.69f), A(0.19f, 1.46f, 0.79f), A(0.21f, 1.50f, 0.88f));
                Tine(b, th * 0.6f, A(0.26f, 1.80f, 0.63f), A(0.31f, 1.90f, 0.57f), A(0.34f, 1.98f, 0.55f));
                Tine(b, th * 0.6f, A(0.26f, 1.90f, 0.74f), A(0.29f, 1.98f, 0.76f), A(0.31f, 2.05f, 0.80f));
            }

            // Legs: dark, a pale band above the big spreading hooves.
            b.Shag = 0.15f;
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = new[]
                {
                    new Ring(P(x, hip.y + 0.13f, z), 0.10f, 0.11f, 0.12f), new Ring(P(x, 0.60f, z), 0.072f, 0.078f, 0.088f),
                    new Ring(P(x, 0.48f, z), 0.045f, 0.05f, 0.05f), new Ring(P(x, kh, z), 0.036f, 0.04f, 0.04f),
                    new Ring(P(x, kh - 0.06f, z), 0.028f, 0.03f, 0.03f), new Ring(P(x, 0.12f, z + 0.005f), 0.027f, 0.03f, 0.03f),
                    new Ring(P(x, 0.06f, z + 0.012f), 0.04f, 0.05f, 0.035f), new Ring(P(x, 0f, z + 0.02f), 0.05f, 0.065f, 0.04f),
                };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.05f ? Two(0, up, (hip.y + 0.1f - p.y) / 0.18f) : Two(up, lo, (kh + 0.05f - p.y) / 0.1f),
                    (p, sa) => p.y < 0.055f ? Hoof : p.y < 0.13f ? Vary(Band, p, 0.05f) : Vary(p.y > 0.55f ? Mix(Leg, Flank, (p.y - 0.55f) / 0.15f) : Leg, p, 0.06f), false, true);
            }
            return b.Finish(bull ? "Reindeer (bull)" : "Reindeer (cow)", rig);
        }

        static void Tine(AnimalMesh b, float th, params float3[] pts)
        {
            var keys = new Ring[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                float r = math.lerp(0.022f, 0.008f, (float)i / (pts.Length - 1)) * th;
                keys[i] = new Ring(pts[i], r, r, r);
            }
            b.Loft(keys, 6, 2, _ => One(1), (p, s) =>
            {
                float u = math.saturate((p.y - 1.15f) / 0.8f);
                return Vary(u < 0.2f ? Mix(AntlerBase, Antler, u / 0.2f) : Mix(Antler, AntlerTip, (u - 0.6f) / 0.4f), p, 0.05f);
            }, false, true);
        }

        static Color32 BodyColour(float3 p, float s)
        {
            var col = s < 0f ? Mix(Flank, Belly, -s * 1.6f - 0.3f) : Mix(Flank, Back, s * 1.3f);
            // The white rump patch round the tail; the pale neck colour reaches back over the shoulders' front.
            col = Mix(col, Rump, math.saturate((-0.5f - p.z) / 0.1f) * math.saturate(1.2f - s));
            col = Mix(col, Neck, math.saturate((p.z - 0.45f) / 0.12f) * math.saturate(0.6f - s));
            return Vary(col, p, 0.07f);
        }

        static Color32 HeadColour(float3 p, float s)
        {
            Color32 col;
            if (p.z < 0.78f) col = s < 0.4f ? Neck : Mix(Neck, Back, (s - 0.4f) / 0.5f * math.saturate((p.z - 0.5f) / 0.2f));   // the pale neck and mane
            else col = Mix(Mix(Neck, Head, (p.z - 0.74f) / 0.08f), Muzzle, (p.z - 0.96f) / 0.1f);
            return Vary(col, p, 0.06f);
        }
    }
}
