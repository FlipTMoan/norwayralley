using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The brown bear (Ursus arctos, brunbjørn), built in code (~2k triangles): ~1 m at the shoulder with the muscle hump over
    /// the shoulders above the rump, a heavy rounded body (150–250 kg), a thick short neck, the big broad head with a dished
    /// face, a lighter snout and a black nose, small round ears, thick legs on broad plantigrade paws, a stub tail. Dark brown
    /// with paler, grizzled tips over the back and shoulders and darker legs. Skinned to <see cref="AnimalRig.Bear"/>; the
    /// "bull" mesh is the bigger male (the view scales cows smaller).
    /// </summary>
    public static class BearMesh
    {
        static readonly Color32 Coat = new Color32(58, 38, 24, 0), Tips = new Color32(104, 74, 46, 0), Belly = new Color32(46, 31, 21, 0);
        static readonly Color32 Legs = new Color32(36, 25, 18, 0), Snout = new Color32(118, 92, 66, 0), Nose = new Color32(20, 16, 14, 0), Ear = new Color32(48, 33, 22, 0);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh Build(bool male)
        {
            var rig = AnimalRig.Bear;
            var b = new AnimalMesh { Shag = 0.7f };

            // Body: the shoulder hump to ~1.06 m, a round rump ~0.96 m, the belly ~0.37 m.
            b.Loft(new[]
            {
                new Ring(P(0, 0.70f, -0.86f), 0.06f, 0.06f, 0.06f),
                new Ring(P(0, 0.70f, -0.81f), 0.18f, 0.17f, 0.18f),
                new Ring(P(0, 0.70f, -0.70f), 0.28f, 0.23f, 0.27f),
                new Ring(P(0, 0.70f, -0.50f), 0.34f, 0.26f, 0.31f),
                new Ring(P(0, 0.70f, -0.15f), 0.36f, 0.27f, 0.33f),
                new Ring(P(0, 0.70f, 0.20f), 0.36f, 0.27f, 0.32f, 0.04f),
                new Ring(P(0, 0.70f, 0.40f), 0.33f, 0.26f, 0.30f, 0.10f),
                new Ring(P(0, 0.72f, 0.58f), 0.26f, 0.22f, 0.26f, 0.04f),
                new Ring(P(0, 0.73f, 0.70f), 0.13f, 0.12f, 0.13f),
            }, 16, 3, _ => One(0), BodyColour);

            // Neck and head: the head carried below the hump, a broad round skull, a clear stop, a short snout to the nose at ~0.62 m.
            b.Shag = 0.5f;
            b.Loft(new[]
            {
                new Ring(P(0, 0.76f, 0.50f), 0.22f, 0.22f, 0.25f),
                new Ring(P(0, 0.73f, 0.70f), 0.19f, 0.18f, 0.20f),
                new Ring(P(0, 0.71f, 0.82f), 0.17f, 0.17f, 0.16f),
                new Ring(P(0, 0.69f, 0.92f), 0.13f, 0.13f, 0.13f),
                new Ring(P(0, 0.65f, 0.98f), 0.085f, 0.07f, 0.08f),
                new Ring(P(0, 0.63f, 1.05f), 0.07f, 0.06f, 0.065f),
                new Ring(P(0, 0.62f, 1.09f), 0.05f, 0.045f, 0.045f),
                new Ring(P(0, 0.615f, 1.11f), 0.03f, 0.025f, 0.025f),
            }, 14, 3, p => Two(0, 1, (p.z - 0.55f) / 0.15f), HeadColour, false, true);

            // Small round ears on top of the head.
            b.Shag = 0.3f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), Ear, P(s * 0.08f, 0.85f, 0.80f), P(s * 0.08f, 0.93f, 0.805f), P(s * 0.11f, 0.97f, 0.80f), P(s * 0.15f, 0.96f, 0.795f), P(s * 0.17f, 0.91f, 0.79f), P(s * 0.15f, 0.85f, 0.79f));
            }
            b.Flat(One(0), Coat, P(-0.04f, 0.78f, -0.78f), P(0.04f, 0.78f, -0.78f), P(0, 0.70f, -0.84f));   // stub tail

            // Thick legs; the paws reach forward (plantigrade: the whole sole on the ground).
            b.Shag = 0.6f;
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                bool hind = leg >= 2;
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = new[]
                {
                    new Ring(P(x, hip.y + 0.16f, z), 0.15f, 0.15f, 0.16f), new Ring(P(x, 0.48f, z), 0.12f, 0.12f, 0.13f),
                    new Ring(P(x, kh + 0.02f, z), 0.095f, 0.095f, 0.1f), new Ring(P(x, kh - 0.1f, z), 0.085f, 0.085f, 0.09f),
                    new Ring(P(x, 0.08f, z + 0.01f), 0.085f, 0.09f, 0.085f), new Ring(P(x, 0.035f, z + 0.03f), 0.09f, hind ? 0.15f : 0.13f, 0.07f),
                    new Ring(P(x, 0f, z + 0.04f), 0.085f, hind ? 0.16f : 0.14f, 0.06f),
                };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.05f ? Two(0, up, (hip.y + 0.12f - p.y) / 0.2f) : Two(up, lo, (kh + 0.05f - p.y) / 0.1f),
                    (p, sa) => Vary(p.y > 0.5f ? Mix(Legs, Coat, (p.y - 0.5f) / 0.15f) : Legs, p, 0.06f), false, true);
            }
            return b.Finish(male ? "Bear (male)" : "Bear (female)", rig);
        }

        static Color32 BodyColour(float3 p, float s)
        {
            var col = s < 0f ? Mix(Coat, Belly, -s) : Coat;
            // Grizzled, paler tips over the hump and the back.
            col = Mix(col, Tips, math.saturate((s - 0.4f) / 0.5f) * (0.5f + 0.5f * math.saturate((p.z + 0.2f) / 0.6f)));
            return Vary(col, p, 0.12f);
        }

        static Color32 HeadColour(float3 p, float s)
        {
            var col = Mix(Coat, Snout, (p.z - 0.93f) / 0.06f);
            if (p.z > 1.09f) col = Nose;
            return Vary(col, p, 0.08f);
        }
    }
}
