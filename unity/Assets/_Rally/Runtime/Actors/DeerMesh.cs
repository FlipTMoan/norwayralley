using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The two deer of the Norwegian lowlands and fjords, built in code (~2k triangles each):
    /// <list type="bullet">
    /// <item>Roe deer (Capreolus capreolus, rådyr): ~0.7 m at the shoulder, 20–30 kg; a small slim body on long thin legs, the neck
    /// and head carried high, big ears, a black nose over a white chin, the white rump patch (no visible tail), a red-brown coat
    /// (between the foxy summer coat and the grey-brown winter one). Bucks carry short upright antlers with three tines.</item>
    /// <item>Red deer (Cervus elaphus, hjort): ~1.2 m at the shoulder, hinds ~80 kg, stags up to ~180 kg; a long body, a long neck
    /// (the stag's maned and darker), a long face, a buff rump patch round the short tail, a red-brown coat. Stags carry the big
    /// branched antlers: the brow tine, the trez tine and a crown at the top.</item>
    /// </list>
    /// Skinned to <see cref="AnimalRig.RoeDeer"/> / <see cref="AnimalRig.RedDeer"/>. Taken over on 2026-12-21 from the unlanded
    /// 2026-12-17 mammals clone (~/rally-bake/work/mammals, tasks/plan_20261217_more_mammals.md) for the red and roe deer of
    /// tasks/plan_20261221_reserve_wildlife.md.
    /// </summary>
    public static class DeerMesh
    {
        public static readonly Color32 RoeCoat = new Color32(150, 98, 60, 20), RoeBack = new Color32(128, 86, 56, 40), RoeBelly = new Color32(204, 186, 160, 0),
            RoeRump = new Color32(234, 228, 216, 0), RoeFace = new Color32(122, 94, 70, 0);
        public static readonly Color32 RedCoat = new Color32(126, 80, 50, 20), RedNeck = new Color32(88, 62, 44, 40), RedBelly = new Color32(108, 84, 62, 0),
            RedRump = new Color32(212, 186, 146, 0), RedFace = new Color32(112, 84, 60, 0);
        static readonly Color32 Muzzle = new Color32(30, 26, 22, 0), Chin = new Color32(226, 220, 208, 0), Hoof = new Color32(34, 30, 26, 0),
            AntlerBase = new Color32(92, 74, 56, 0), Antler = new Color32(150, 128, 98, 0), AntlerTip = new Color32(214, 204, 180, 0);

        static float3 P(float x, float y, float z) => new float3(x, y, z);

        public static Mesh BuildRoe(bool buck)
        {
            var rig = AnimalRig.RoeDeer;
            var b = new AnimalMesh { Shag = 0.2f };
            b.Loft(new[]
            {
                new Ring(P(0, 0.63f, -0.36f), 0.04f, 0.04f, 0.04f),
                new Ring(P(0, 0.63f, -0.33f), 0.09f, 0.07f, 0.09f),
                new Ring(P(0, 0.62f, -0.22f), 0.11f, 0.08f, 0.12f),
                new Ring(P(0, 0.60f, -0.02f), 0.115f, 0.08f, 0.14f),
                new Ring(P(0, 0.60f, 0.14f), 0.11f, 0.08f, 0.15f),
                new Ring(P(0, 0.61f, 0.24f), 0.10f, 0.085f, 0.14f),
                new Ring(P(0, 0.63f, 0.31f), 0.075f, 0.07f, 0.10f),
                new Ring(P(0, 0.65f, 0.34f), 0.04f, 0.04f, 0.04f),
            }, 14, 3, _ => One(0), (p, s) => Body(p, s, RoeCoat, RoeBack, RoeBelly, RoeRump, -0.27f, RoeBack, 0f));
            b.Loft(new[]
            {
                new Ring(P(0, 0.66f, 0.27f), 0.065f, 0.07f, 0.09f),
                new Ring(P(0, 0.74f, 0.35f), 0.05f, 0.05f, 0.06f),
                new Ring(P(0, 0.83f, 0.41f), 0.042f, 0.042f, 0.048f),
                new Ring(P(0, 0.91f, 0.47f), 0.046f, 0.045f, 0.045f),
                new Ring(P(0, 0.90f, 0.52f), 0.04f, 0.035f, 0.04f),
                new Ring(P(0, 0.87f, 0.58f), 0.03f, 0.026f, 0.03f),
                new Ring(P(0, 0.85f, 0.62f), 0.022f, 0.02f, 0.022f),
                new Ring(P(0, 0.845f, 0.64f), 0.01f, 0.01f, 0.01f),
            }, 12, 3, p => Two(0, 1, (p.z - 0.25f) / 0.07f), (p, s) => Head(p, s, RoeCoat, RoeFace, 0.57f, 0.615f));
            b.Shag = 0.1f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), RoeFace, P(s * 0.03f, 0.94f, 0.47f), P(s * 0.05f, 0.94f, 0.455f), P(s * 0.09f, 1.04f, 0.44f), P(s * 0.06f, 1.02f, 0.47f));
            }
            if (buck)
            {
                // Short upright antlers, three tines: the beam up from the crown, a tine forward, the top forking back.
                b.Shag = 0f;
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f;
                    Tine(b, 0.45f, 0.95f, 0.22f, P(s * 0.025f, 0.94f, 0.485f), P(s * 0.035f, 1.01f, 0.48f), P(s * 0.045f, 1.08f, 0.475f), P(s * 0.05f, 1.15f, 0.485f));
                    Tine(b, 0.35f, 0.95f, 0.22f, P(s * 0.038f, 1.04f, 0.48f), P(s * 0.04f, 1.07f, 0.51f), P(s * 0.04f, 1.09f, 0.53f));
                    Tine(b, 0.3f, 0.95f, 0.22f, P(s * 0.047f, 1.11f, 0.48f), P(s * 0.05f, 1.14f, 0.455f), P(s * 0.052f, 1.16f, 0.44f));
                }
            }
            Legs(b, rig, 0.07f, 0.04f, (p, sa) => Vary(p.y < 0.03f ? Hoof : Mix(Mix(RoeFace, RoeCoat, (p.y - 0.3f) / 0.15f), RoeBelly, math.saturate(-sa) * 0.3f), p, 0.05f));
            return b.Finish(buck ? "Roe deer (buck)" : "Roe deer (doe)", rig);
        }

        public static Mesh BuildRed(bool stag)
        {
            var rig = AnimalRig.RedDeer;
            var b = new AnimalMesh { Shag = 0.25f };
            b.Loft(new[]
            {
                new Ring(P(0, 1.04f, -0.66f), 0.06f, 0.06f, 0.06f),
                new Ring(P(0, 1.03f, -0.60f), 0.17f, 0.13f, 0.17f),
                new Ring(P(0, 1.01f, -0.42f), 0.22f, 0.15f, 0.24f),
                new Ring(P(0, 0.98f, -0.10f), 0.23f, 0.16f, 0.28f),
                new Ring(P(0, 0.99f, 0.20f), 0.23f, 0.17f, 0.29f),
                new Ring(P(0, 1.02f, 0.42f), 0.21f, 0.18f, 0.28f),
                new Ring(P(0, 1.06f, 0.55f), 0.16f, 0.14f, 0.20f),
                new Ring(P(0, 1.10f, 0.60f), 0.08f, 0.08f, 0.08f),
            }, 14, 3, _ => One(0), (p, s) => Body(p, s, RedCoat, RedCoat, RedBelly, RedRump, -0.56f, RedNeck, stag ? 0.8f : 0.4f));
            b.Shag = stag ? 0.6f : 0.3f;   // the stag's mane
            b.Loft(new[]
            {
                new Ring(P(0, 1.10f, 0.46f), 0.14f, 0.15f, 0.20f),
                new Ring(P(0, 1.22f, 0.58f), 0.11f, 0.11f, stag ? 0.17f : 0.13f),
                new Ring(P(0, 1.38f, 0.70f), 0.085f, 0.085f, stag ? 0.12f : 0.095f),
                new Ring(P(0, 1.52f, 0.78f), 0.08f, 0.08f, 0.08f),
                new Ring(P(0, 1.52f, 0.86f), 0.075f, 0.07f, 0.075f),
                new Ring(P(0, 1.47f, 0.96f), 0.06f, 0.05f, 0.06f),
                new Ring(P(0, 1.42f, 1.06f), 0.045f, 0.04f, 0.045f),
                new Ring(P(0, 1.40f, 1.11f), 0.025f, 0.025f, 0.025f),
            }, 12, 3, p => Two(0, 1, (p.z - 0.44f) / 0.1f), (p, s) =>
            {
                var col = p.z < 0.8f ? Mix(RedCoat, RedNeck, stag ? 0.9f : 0.4f) : Head(p, s, RedCoat, RedFace, 1.02f, 1.08f);
                return p.z < 0.8f ? Vary(col, p, 0.05f) : col;
            }, false, true);
            b.Shag = 0.1f;
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Flat(One(10 + e), RedFace, P(s * 0.05f, 1.56f, 0.8f), P(s * 0.07f, 1.56f, 0.78f), P(s * 0.17f, 1.62f, 0.75f), P(s * 0.09f, 1.60f, 0.81f));
            }
            b.Flat(One(0), RedRump, P(-0.035f, 1.08f, -0.64f), P(0.035f, 1.08f, -0.64f), P(0f, 0.96f, -0.68f));   // the short tail
            if (stag)
            {
                // The branched antlers: the beam back, up and out to a crown of tines; the brow and trez tines forward over the face.
                b.Shag = 0f;
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f;
                    Tine(b, 1f, 1.6f, 0.95f, P(s * 0.06f, 1.6f, 0.8f), P(s * 0.12f, 1.75f, 0.72f), P(s * 0.22f, 1.95f, 0.62f), P(s * 0.3f, 2.15f, 0.58f), P(s * 0.34f, 2.35f, 0.62f), P(s * 0.36f, 2.5f, 0.7f));
                    Tine(b, 0.8f, 1.6f, 0.95f, P(s * 0.1f, 1.68f, 0.76f), P(s * 0.12f, 1.72f, 0.92f), P(s * 0.13f, 1.74f, 1.0f));
                    Tine(b, 0.7f, 1.6f, 0.95f, P(s * 0.2f, 1.92f, 0.63f), P(s * 0.24f, 1.98f, 0.76f), P(s * 0.26f, 2.02f, 0.84f));
                    Tine(b, 0.6f, 1.6f, 0.95f, P(s * 0.34f, 2.35f, 0.62f), P(s * 0.42f, 2.48f, 0.58f), P(s * 0.45f, 2.56f, 0.56f));
                    Tine(b, 0.6f, 1.6f, 0.95f, P(s * 0.35f, 2.42f, 0.66f), P(s * 0.33f, 2.55f, 0.74f), P(s * 0.32f, 2.62f, 0.78f));
                }
            }
            Legs(b, rig, 0.12f, 0.07f, (p, sa) => Vary(p.y < 0.05f ? Hoof : Mix(Mix(RedNeck, RedCoat, (p.y - 0.5f) / 0.2f), RedBelly, math.saturate(-sa) * 0.3f), p, 0.05f));
            return b.Finish(stag ? "Red deer (stag)" : "Red deer (hind)", rig);
        }

        /// <summary>
        /// The body: pale belly, the coat on the flanks, a darker back, the pale rump patch behind <paramref name="rumpZ"/>; the neck
        /// colour reaches back over the shoulders by <paramref name="neckShare"/> (the red deer stag's dark neck and mane).
        /// </summary>
        static Color32 Body(float3 p, float s, Color32 coat, Color32 back, Color32 belly, Color32 rump, float rumpZ, Color32 neck, float neckShare)
        {
            var col = Mix(belly, coat, math.smoothstep(-0.85f, -0.35f, s));
            col = Mix(col, back, math.smoothstep(0.3f, 1f, s));
            col = Mix(col, rump, math.saturate((rumpZ - p.z) / 0.06f) * math.saturate(1.1f - s));
            col = Mix(col, neck, neckShare * math.saturate((p.z - 0.3f) / 0.15f));
            return Vary(col, p, 0.05f);
        }

        /// <summary>The head: coat on the neck and crown, the face colour, the black nose from <paramref name="nose"/> and a white chin.</summary>
        static Color32 Head(float3 p, float s, Color32 coat, Color32 face, float faceZ, float nose)
        {
            var col = Mix(coat, face, (p.z - faceZ + 0.1f) / 0.1f);
            col = Mix(col, Muzzle, math.saturate((p.z - nose) / 0.015f) * math.saturate(s + 0.6f));
            col = Mix(col, Chin, math.saturate((p.z - nose + 0.02f) / 0.02f) * math.saturate(-s - 0.4f));
            return Vary(col, p, 0.05f);
        }

        /// <summary>Thin deer legs to the hooves; <paramref name="top"/>: the thigh's reach above the hip, <paramref name="thick"/> its half width.</summary>
        static void Legs(AnimalMesh b, AnimalRig rig, float top, float thick, System.Func<float3, float, Color32> colour)
        {
            b.Shag = 0.1f;
            float k = thick / 0.07f;   // 1 for the red deer
            for (int leg = 0; leg < 4; leg++)
            {
                float3 hip = rig.HipPivot[leg];
                float x = hip.x, z = hip.z, kh = rig.KneeHeight;
                var keys = new[]
                {
                    new Ring(P(x, hip.y + top, z), thick * 1.4f, thick * 1.5f, thick * 1.6f), new Ring(P(x, math.lerp(kh, hip.y, 0.45f), z), thick, thick * 1.05f, thick * 1.15f),
                    new Ring(P(x, kh + 0.03f * k, z), 0.035f * k, 0.038f * k, 0.038f * k), new Ring(P(x, kh - 0.05f * k, z), 0.026f * k, 0.028f * k, 0.028f * k),
                    new Ring(P(x, 0.1f * k, z + 0.005f), 0.024f * k, 0.026f * k, 0.026f * k), new Ring(P(x, 0.04f * k, z + 0.012f * k), 0.03f * k, 0.035f * k, 0.028f * k),
                    new Ring(P(x, 0f, z + 0.02f * k), 0.032f * k, 0.04f * k, 0.028f * k),
                };
                int up = 2 + leg, lo = 6 + leg;
                b.Loft(keys, 8, 2, p => p.y > kh + 0.05f * k ? Two(0, up, (hip.y + top * 0.8f - p.y) / (top * 1.5f)) : Two(up, lo, (kh + 0.05f * k - p.y) / (0.1f * k)), colour, false, true);
            }
        }

        /// <summary>One antler beam or tine on the head bone, thinning to the tip; <paramref name="baseY"/>..+<paramref name="span"/> colours it dark to pale.</summary>
        static void Tine(AnimalMesh b, float th, float baseY, float span, params float3[] pts)
        {
            float r0 = span > 0.5f ? 0.03f : 0.012f;
            var keys = new Ring[pts.Length];
            for (int i = 0; i < pts.Length; i++)
            {
                float r = math.lerp(r0, r0 * 0.35f, (float)i / (pts.Length - 1)) * th;
                keys[i] = new Ring(pts[i], r, r, r);
            }
            b.Loft(keys, 6, 1, _ => One(1), (p, s) =>
            {
                float u = math.saturate((p.y - baseY) / span);
                return Vary(u < 0.2f ? Mix(AntlerBase, Antler, u / 0.2f) : Mix(Antler, AntlerTip, (u - 0.6f) / 0.4f), p, 0.05f);
            }, false, true);
        }
    }
}
