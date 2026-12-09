using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The moose (Alces alces), built in code (~2.5k triangles). Proportions from the species' measurements: ~2.0 m at the
    /// withers (bull), the shoulder hump clearly above the rump with the back sloping down to the hips, a short deep body on
    /// long legs (belly ~1.1 m up), a deep chest and narrow hips, a short thick neck carried level with the head below the
    /// withers, the long heavy head ending in the broad overhanging muzzle (the nose droops over the chin), the dewlap
    /// ("bell") under the throat, long ears, a stub tail; on bulls broad palmate antlers spreading sideways (~1.6 m).
    /// Coat: blackish-brown back and mane, browner flanks, greyer belly, the pale grey-brown "stockings" from the knees
    /// and hocks down, dark hooves, a lighter muzzle. Skinned to <see cref="AnimalRig.Moose"/>.
    /// </summary>
    public static class MooseMesh
    {
        static readonly Color32 Mane = new Color32(26, 19, 15, 0), Back = new Color32(34, 26, 20, 0), Flank = new Color32(50, 38, 29, 0);
        static readonly Color32 Belly = new Color32(84, 74, 62, 0), LegUp = new Color32(66, 54, 43, 0), Shank = new Color32(140, 126, 106, 0), Fetlock = new Color32(96, 84, 70, 0);
        static readonly Color32 Hoof = new Color32(30, 26, 22, 0), Head = new Color32(46, 35, 27, 0), Muzzle = new Color32(96, 82, 67, 0);
        static readonly Color32 AntlerBase = new Color32(88, 72, 54, 0), Antler = new Color32(128, 108, 82, 0), AntlerTip = new Color32(176, 160, 132, 0), Ear = new Color32(92, 76, 60, 0), Bell = new Color32(64, 50, 39, 0);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh Build(bool bull)
        {
            var rig = AnimalRig.Moose;
            var b = new AnimalMesh { Shag = 0.25f };

            // Body: rump to brisket. Withers ~2.03 m, rump ~1.8 m, belly ~1.09 m under the chest, tucked up to ~1.2 m at the flank.
            b.Loft(new[]
            {
                new Ring(P(0, 1.55f, -1.02f), 0.06f, 0.07f, 0.07f),
                new Ring(P(0, 1.54f, -0.95f), 0.18f, 0.22f, 0.24f),
                new Ring(P(0, 1.51f, -0.80f), 0.24f, 0.26f, 0.31f),
                new Ring(P(0, 1.50f, -0.50f), 0.27f, 0.30f, 0.32f),
                new Ring(P(0, 1.48f, -0.15f), 0.32f, 0.34f, 0.37f),
                new Ring(P(0, 1.50f, 0.20f), 0.35f, 0.40f, 0.42f, 0.04f),
                new Ring(P(0, 1.52f, 0.50f), 0.34f, 0.43f, 0.43f, 0.12f),
                new Ring(P(0, 1.56f, 0.74f), 0.29f, 0.39f, 0.34f, 0.10f),
                new Ring(P(0, 1.62f, 0.92f), 0.20f, 0.27f, 0.24f, 0.02f),
                new Ring(P(0, 1.64f, 1.00f), 0.10f, 0.14f, 0.12f),
            }, 16, 3, _ => One(0), BodyColour);

            // Neck and head in one tube: the neck leaves the chest under the hump, level; the head slopes down to the muzzle.
            b.Loft(new[]
            {
                new Ring(P(0, 1.64f, 0.72f), 0.24f, 0.30f, 0.30f),
                new Ring(P(0, 1.66f, 0.95f), 0.21f, 0.27f, 0.26f),
                new Ring(P(0, 1.66f, 1.18f), 0.17f, 0.21f, 0.22f),
                new Ring(P(0, 1.68f, 1.36f), 0.14f, 0.18f, 0.17f),
                new Ring(P(0, 1.60f, 1.52f), 0.12f, 0.15f, 0.15f),
                new Ring(P(0, 1.48f, 1.70f), 0.105f, 0.13f, 0.13f),
                new Ring(P(0, 1.37f, 1.86f), 0.11f, 0.14f, 0.14f),
                new Ring(P(0, 1.30f, 1.97f), 0.115f, 0.135f, 0.13f),
                new Ring(P(0, 1.24f, 2.03f), 0.08f, 0.09f, 0.09f),
            }, 14, 3, p => Two(0, 1, (p.z - 0.74f) / 0.22f), HeadColour, false, true);
            // The chin and lower lip, set back under the overhanging nose.
            b.Loft(new[] { new Ring(P(0, 1.40f, 1.70f), 0.07f, 0.05f, 0.06f), new Ring(P(0, 1.27f, 1.84f), 0.065f, 0.045f, 0.05f), new Ring(P(0, 1.19f, 1.93f), 0.05f, 0.035f, 0.035f) },
                10, 2, _ => One(1), (p, s) => Vary(Muzzle, p, 0.05f), false, true);

            b.Flat(One(1), Bell, P(0, 1.50f, 1.18f), P(0, 1.46f, 1.40f), P(0, 1.12f, 1.27f));                     // dewlap ("bell")
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), Ear, P(s * 0.09f, 1.80f, 1.44f), P(s * 0.08f, 1.81f, 1.49f), P(s * 0.2f, 1.93f, 1.48f),
                    P(s * 0.36f, 2.02f, 1.41f), P(s * 0.21f, 1.89f, 1.38f), P(s * 0.09f, 1.79f, 1.39f));          // long ears
            }
            b.Flat(One(0), Back, P(-0.05f, 1.62f, -1.0f), P(0.05f, 1.62f, -1.0f), P(0, 1.45f, -1.07f));            // tail

            // Legs: from inside the body to the hoof, one tube each, skinned body → upper leg → lower leg across the joints.
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                bool hind = leg >= 2;
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = hind
                    ? new[]
                    {
                        new Ring(P(x, hip.y + 0.2f, z + 0.03f), 0.13f, 0.12f, 0.2f), new Ring(P(x, 1.06f, z + 0.04f), 0.11f, 0.1f, 0.15f),
                        new Ring(P(x, 0.86f, z - 0.01f), 0.07f, 0.06f, 0.08f), new Ring(P(x, kh + 0.02f, z - 0.03f), 0.058f, 0.05f, 0.085f),
                        new Ring(P(x, kh - 0.1f, z - 0.01f), 0.045f, 0.045f, 0.05f), new Ring(P(x, 0.26f, z), 0.04f, 0.042f, 0.042f),
                        new Ring(P(x, 0.14f, z + 0.01f), 0.048f, 0.055f, 0.05f), new Ring(P(x, 0.08f, z + 0.015f), 0.055f, 0.07f, 0.055f),
                        new Ring(P(x, 0f, z + 0.02f), 0.065f, 0.085f, 0.06f),
                    }
                    : new[]
                    {
                        new Ring(P(x, hip.y + 0.22f, z), 0.12f, 0.14f, 0.14f), new Ring(P(x, 1.05f, z), 0.1f, 0.13f, 0.12f),
                        new Ring(P(x, 0.85f, z), 0.075f, 0.09f, 0.085f), new Ring(P(x, kh + 0.04f, z), 0.062f, 0.07f, 0.065f),
                        new Ring(P(x, kh - 0.07f, z), 0.045f, 0.05f, 0.048f), new Ring(P(x, 0.25f, z), 0.04f, 0.045f, 0.042f),
                        new Ring(P(x, 0.14f, z + 0.01f), 0.048f, 0.055f, 0.05f), new Ring(P(x, 0.08f, z + 0.015f), 0.055f, 0.07f, 0.055f),
                        new Ring(P(x, 0f, z + 0.02f), 0.065f, 0.085f, 0.06f),
                    };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.06f ? Two(0, up, (hip.y + 0.2f - p.y) / 0.25f) : Two(up, lo, (kh + 0.06f - p.y) / 0.12f),
                    (p, s) => LegColour(p, hip.y, kh), false, true);
            }

            if (bull)
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f;
                    b.Loft(new[] { new Ring(P(s * 0.08f, 1.77f, 1.43f), 0.045f, 0.045f, 0.045f), new Ring(P(s * 0.2f, 1.86f, 1.40f), 0.042f, 0.042f, 0.042f), new Ring(P(s * 0.31f, 1.92f, 1.38f), 0.04f, 0.04f, 0.04f) },
                        6, 2, _ => One(1), (p, sa) => Vary(AntlerBase, p, 0.05f), false, false);
                    float3 Q(float px, float py, float pz) => P(s * px, py, pz);
                    var basePt = Q(0.3f, 1.92f, 1.38f);
                    // A thick cupped palm (its middle sits below the rim), angled outward and back, with five blunt (flat-topped) points.
                    b.Plate(One(1), p =>
                    {
                        float k = math.distance(p, basePt);
                        var col = k < 0.3f ? Mix(AntlerBase, Antler, k / 0.3f) : Mix(Antler, AntlerTip, (k - 0.45f) / 0.25f);
                        return Vary(col, p, 0.05f);
                    }, 0.06f, Q(0.62f, 1.99f, 1.25f), new[]
                    {
                        Q(0.28f, 1.92f, 1.42f), Q(0.28f, 1.93f, 1.26f), Q(0.42f, 1.99f, 1.06f),
                        Q(0.54f, 2.17f, 0.95f), Q(0.58f, 2.18f, 0.93f), Q(0.65f, 2.07f, 1.02f),
                        Q(0.76f, 2.21f, 1.02f), Q(0.80f, 2.22f, 1.00f), Q(0.85f, 2.10f, 1.13f),
                        Q(0.95f, 2.23f, 1.21f), Q(0.99f, 2.24f, 1.19f), Q(0.94f, 2.11f, 1.32f),
                        Q(1.00f, 2.22f, 1.38f), Q(1.01f, 2.23f, 1.43f), Q(0.89f, 2.09f, 1.46f),
                        Q(0.84f, 2.20f, 1.54f), Q(0.81f, 2.20f, 1.58f), Q(0.67f, 2.04f, 1.54f), Q(0.48f, 1.97f, 1.50f),
                    });
                }
            return b.Finish(bull ? "Moose (bull)" : "Moose (cow)", rig);
        }

        static Color32 BodyColour(float3 p, float s)
        {
            var col = s < 0f ? Mix(Flank, Belly, -s * 1.3f - 0.2f) : Mix(Flank, Back, s * 1.4f);
            if (p.z > 0.2f && s > 0.5f) col = Mix(col, Mane, (s - 0.5f) / 0.4f);   // the dark mane over the hump
            return Vary(col, p, 0.07f);
        }

        static Color32 HeadColour(float3 p, float s)
        {
            var col = p.z < 1.38f ? (s > 0.45f ? Mix(Head, Mane, (s - 0.45f) / 0.4f) : Head) : Mix(Head, Muzzle, (p.z - 1.74f) / 0.2f);
            return Vary(col, p, 0.06f);
        }

        static Color32 LegColour(float3 p, float hipY, float kh)
        {
            if (p.y < 0.095f) return Hoof;
            var col = p.y > kh + 0.18f ? Mix(Flank, LegUp, (hipY - p.y) / 0.3f) : Mix(LegUp, Shank, (kh + 0.18f - p.y) / 0.16f);
            if (p.y < 0.3f) col = Mix(col, Fetlock, (0.3f - p.y) / 0.18f);   // buff stockings darkening to the hooves
            return Vary(col, p, 0.05f);
        }
    }
}
