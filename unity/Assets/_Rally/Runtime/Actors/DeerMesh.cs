using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>
    /// The two deer of the Norwegian lowlands and fjords, built in code.
    /// <list type="bullet">
    /// <item>Roe deer (Capreolus capreolus, rådyr): ~0.7 m at the shoulder, the rump a little higher, slim on long thin legs, the neck and short head carried
    /// high, big ears, a black nose over a white chin. Foxy red in summer; grey-brown in winter with the big white rump patch and pale throat patches. Bucks
    /// carry short upright antlers with three tines (velvet in winter, clean April–October).</item>
    /// <item>Red deer (Cervus elaphus, hjort): ~1.2 m at the shoulder, a level back, a long neck and face, a buff rump patch round the short tail. Red-brown in summer, grey-brown in
    /// winter; the stag's neck is maned from the rut on, his antlers have brow, bez and trez tines and a crown (cast in April).</item>
    /// </list>
    /// </summary>
    public static class DeerMesh
    {
        static readonly Color32 RoeSummer = new Color32(156, 98, 60, 0), RoeWinter = new Color32(122, 104, 86, 50), RoeBelly = new Color32(206, 184, 154, 0), White = new Color32(236, 231, 220, 0), RoeFace = new Color32(124, 104, 86, 0);
        static readonly Color32 RedSummer = new Color32(132, 84, 55, 0), RedWinter = new Color32(116, 95, 76, 40), RedNeck = new Color32(80, 60, 45, 0), RedBelly = new Color32(156, 132, 106, 0), Buff = new Color32(214, 184, 138, 0), RedFace = new Color32(122, 96, 74, 0);
        static readonly Color32 Dark = new Color32(26, 21, 18, 0), InEar = new Color32(214, 200, 180, 0);

        public static AnimalMesh MakeRoe(bool buck, bool winter, Antlers antlers, int lod, out Painter paint)
        {
            var rig = AnimalRig.RoeDeer;
            var b = new AnimalMesh(lod, 1.4f);
            float f = winter ? 1.1f : 1f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 0.63f, -0.355f, 0.03f, 0.035f, 0.04f), new Ring(0, 0.625f, -0.325f, 0.07f, 0.075f, 0.09f), new Ring(0, 0.61f, -0.23f, 0.092f * f, 0.105f, 0.115f), new Ring(0, 0.595f, -0.08f, 0.092f * f, 0.105f, 0.115f * f),
                new Ring(0, 0.585f, 0.07f, 0.10f * f, 0.095f, 0.14f * f), new Ring(0, 0.585f, 0.18f, 0.094f * f, 0.095f, 0.145f * f), new Ring(0, 0.605f, 0.25f, 0.072f, 0.075f, 0.12f), new Ring(0, 0.62f, 0.29f, 0.05f, 0.05f, 0.08f),
            }, 16, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 0.62f, 0.19f, 0.055f, 0.06f, 0.095f), new Ring(0, 0.72f, 0.30f, 0.05f * f, 0.055f, 0.07f), new Ring(0, 0.81f, 0.355f, 0.041f * f, 0.044f, 0.052f), new Ring(0, 0.89f, 0.40f, 0.037f, 0.04f, 0.047f),
                new Ring(0, 0.935f, 0.435f, 0.040f, 0.038f, 0.05f), new Ring(0, 0.93f, 0.48f, 0.039f, 0.031f, 0.044f), new Ring(0, 0.905f, 0.53f, 0.029f, 0.024f, 0.033f), new Ring(0, 0.878f, 0.58f, 0.022f, 0.02f, 0.025f), new Ring(0, 0.862f, 0.612f, 0.0195f, 0.018f, 0.021f), new Ring(0, 0.853f, 0.63f, 0.011f, 0.011f, 0.011f),
            }, 12, 3, p => p.y < 0.86f && p.z < 0.42f ? Two(0, 1, (p.y - 0.64f) / 0.09f) : Two(1, AnimalRig.Head, (p.y + p.z * 0.6f - 1.115f) / 0.05f), 0.115f, capStart: false);
            b.Bulge(new float3(0.075f, 0.60f, 0.22f), new float3(0.06f, 0.1f, 0.06f), 0.010f);
            b.Bulge(new float3(0.08f, 0.62f, -0.25f), new float3(0.06f, 0.09f, 0.08f), 0.012f);
            b.Bulge(new float3(0.085f, 0.54f, -0.12f), new float3(0.06f, 0.05f, 0.05f), -0.010f);
            b.Bulge(new float3(0.032f, 0.90f, 0.465f), new float3(0.02f, 0.025f, 0.03f), 0.006f);
            b.Bulge(new float3(0.012f, 0.872f, 0.626f), new float3(0.007f, 0.007f, 0.007f), -0.004f);
            b.Eye(AnimalRig.Head, new float3(0.0325f, 0.943f, 0.482f), 0.0105f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.028f, 0.963f, 0.425f), new float3(s * 0.085f, 1.085f, 0.375f), new float3(s * 0.55f, 0f, 0.85f), 0.06f, 0.5f, 0.35f);
            }
            if (antlers != Antlers.None)
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f, th = antlers == Antlers.Velvet ? 1.4f : 1f, k = antlers == Antlers.Velvet ? 0.8f : 1f;
                    float3 root = new float3(s * 0.02f, 0.968f, 0.44f);
                    float3 A(float x, float y, float z) => root + new float3(s * x, y, z) * k;
                    b.Tine(AnimalRig.Head, 0.0125f * th, 0.0045f * th, root, A(0.010f, 0.07f, -0.012f), A(0.022f, 0.14f, -0.015f), A(0.024f, 0.21f, 0.005f));
                    b.Tine(AnimalRig.Head, 0.0085f * th, 0.0035f * th, A(0.014f, 0.095f, -0.012f), A(0.019f, 0.125f, 0.025f), A(0.02f, 0.16f, 0.042f));
                    b.Tine(AnimalRig.Head, 0.0075f * th, 0.0035f * th, A(0.022f, 0.145f, -0.014f), A(0.03f, 0.17f, -0.04f), A(0.031f, 0.195f, -0.052f));
                }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.0105f, ForeW = 0.038f, ForeD = 0.06f, ForeUp = 0.11f, HindW = 0.046f, HindD = 0.082f, HindUp = 0.07f, Join = 0.05f });
            var coat = winter ? RoeWinter : RoeSummer;
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn) return AnimalLooks.Antler(at, antlers, 0.96f, 0.22f);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(InEar, p, 0.06f), Shag = 0.4f };
                float shag = winter ? 0.5f : 0.15f;
                var col = Mix(coat, Shade(coat, 0.84f), Step(0.4f, 0.95f, at.N.y));
                col = Mix(col, RoeBelly, Step(-0.35f, -0.85f, at.N.y) * 0.9f);
                // The rump patch: white and wide in winter (flared), smaller and creamier in summer.
                col = Mix(col, winter ? White : Mix(White, coat, 0.35f), Step(winter ? -0.80f : -0.88f, winter ? -0.93f : -0.97f, at.N.z) * Step(-0.27f, -0.31f, p.z) * Step(0.50f, 0.54f, p.y));
                if (winter) col = Mix(col, White, Step(-0.1f, 0.6f, at.N.z) * (Near(p, new float3(0f, 0.67f, 0.33f), 0.085f) + Near(p, new float3(0f, 0.84f, 0.41f), 0.055f)) * 0.7f);   // the throat patches
                if (at.Part == Part.Leg) { col = Mix(col, Shade(coat, 0.92f), Step(0.4f, 0.3f, p.y)); shag *= Step(0.25f, 0.5f, p.y); }
                if (at.Part == Part.Ear) col = Mix(Shade(coat, 0.85f), Dark, Step(0.75f, 1f, at.U) * 0.6f);
                if (at.Part == Part.Head)
                {
                    col = Mix(col, RoeFace, Step(0.46f, 0.55f, p.z) * 0.8f);
                    col = Mix(col, White, Step(0.59f, 0.61f, p.z) * Step(0.862f, 0.852f, p.y) + Step(0.56f, 0.6f, p.z) * Step(-0.2f, -0.8f, at.N.y));   // chin and lip
                    col = Mix(col, Dark, Step(0.603f, 0.617f, p.z) * Step(0.856f, 0.865f, p.y) + Near(side, new float3(0.0355f, 0.943f, 0.482f), 0.019f) * 0.75f);
                }
                return new Coat { C = Vary(col, p, 0.04f), Shag = shag, Fx = at.Part == Part.Head && p.z > 0.617f && p.y > 0.858f ? -1f : 0f };
            };
            return b;
        }

        public static AnimalMesh MakeRed(bool stag, bool winter, Antlers antlers, int lod, out Painter paint)
        {
            var rig = AnimalRig.RedDeer;
            var b = new AnimalMesh(lod, 1f);
            // The stag's mane: from the rut through the winter; a stag in summer has a stronger neck than a hind and no mane.
            float mane = stag ? (winter || antlers == Antlers.Hard ? 1f : 0.45f) : winter ? 0.2f : 0f, f = winter ? 1.05f : 1f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 1.05f, -0.665f, 0.05f, 0.05f, 0.06f), new Ring(0, 1.045f, -0.62f, 0.115f, 0.115f, 0.15f), new Ring(0, 1.03f, -0.46f, 0.165f * f, 0.165f, 0.205f), new Ring(0, 1.01f, -0.20f, 0.172f * f, 0.165f, 0.215f * f), new Ring(0, 0.995f, 0.05f, 0.19f * f, 0.175f, 0.25f * f),
                new Ring(0, 1.0f, 0.26f, 0.18f * f, 0.20f, 0.265f * f), new Ring(0, 1.02f, 0.42f, 0.15f, 0.185f, 0.24f), new Ring(0, 1.055f, 0.53f, 0.095f, 0.13f, 0.16f), new Ring(0, 1.07f, 0.58f, 0.035f, 0.045f, 0.05f),
            }, 18, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 1.04f, 0.33f, 0.10f, 0.13f, 0.20f + 0.04f * mane), new Ring(0, 1.18f, 0.52f, 0.092f + 0.02f * mane, 0.115f, 0.135f + 0.07f * mane), new Ring(0, 1.32f, 0.63f, 0.074f + 0.022f * mane, 0.088f, 0.10f + 0.08f * mane), new Ring(0, 1.45f, 0.71f, 0.066f + 0.01f * mane, 0.072f, 0.082f + 0.045f * mane),
                new Ring(0, 1.53f, 0.77f, 0.066f, 0.062f, 0.082f), new Ring(0, 1.535f, 0.84f, 0.064f, 0.052f, 0.08f), new Ring(0, 1.495f, 0.93f, 0.05f, 0.042f, 0.062f), new Ring(0, 1.445f, 1.02f, 0.038f, 0.036f, 0.046f), new Ring(0, 1.41f, 1.085f, 0.037f, 0.034f, 0.038f), new Ring(0, 1.39f, 1.115f, 0.02f, 0.02f, 0.02f),
            }, 14, 3, p => p.y < 1.42f && p.z < 0.74f ? Two(0, 1, (p.y - 1.08f) / 0.14f) : Two(1, AnimalRig.Head, (p.y + p.z * 0.6f - 1.86f) / 0.09f), 0.19f, capStart: false);
            b.Loft(Part.Tail, new[] { new Ring(0, 1.12f, -0.63f, 0.035f, 0.025f, 0.025f), new Ring(0, 1.03f, -0.695f, 0.03f, 0.018f, 0.02f), new Ring(0, 0.94f, -0.70f, 0.01f, 0.008f, 0.008f) }, 6, 1, _ => One(0), capStart: false);
            b.Bulge(new float3(0.14f, 1.03f, 0.36f), new float3(0.1f, 0.18f, 0.1f), 0.018f);
            b.Bulge(new float3(0.145f, 1.03f, -0.48f), new float3(0.1f, 0.16f, 0.13f), 0.02f);
            b.Bulge(new float3(0.15f, 0.89f, -0.24f), new float3(0.11f, 0.1f, 0.09f), -0.018f);
            b.Bulge(new float3(0.055f, 1.48f, 0.82f), new float3(0.035f, 0.045f, 0.05f), 0.010f);
            b.Bulge(new float3(0.022f, 1.425f, 1.108f), new float3(0.012f, 0.012f, 0.012f), -0.006f);
            b.Eye(AnimalRig.Head, new float3(0.0535f, 1.55f, 0.85f), 0.015f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.052f, 1.58f, 0.755f), new float3(s * 0.185f, 1.70f, 0.68f), new float3(s * 0.45f, -0.1f, 0.88f), 0.09f, 0.45f, 0.25f);
            }
            if (antlers != Antlers.None)
                for (int e = 0; e < 2; e++)
                {
                    float s = e == 0 ? -1f : 1f, th = antlers == Antlers.Velvet ? 1.35f : 1f, k = antlers == Antlers.Velvet ? 0.72f : 1f;
                    float3 root = new float3(s * 0.035f, 1.59f, 0.78f);
                    float3 A(float x, float y, float z) => root + new float3(s * x, y, z) * k;
                    b.Tine(AnimalRig.Head, 0.024f * th, 0.013f * th, root, A(0.07f, 0.10f, -0.07f), A(0.18f, 0.27f, -0.17f), A(0.27f, 0.47f, -0.17f), A(0.30f, 0.65f, -0.08f));
                    void T(float r, float3 p0, float3 p1, float3 p2) => b.Tine(AnimalRig.Head, r * th, r * 0.35f * th, p0, p1, p2);
                    T(0.015f, A(0.02f, 0.03f, -0.02f), A(0.06f, 0.05f, 0.11f), A(0.07f, 0.13f, 0.21f));               // brow
                    T(0.013f, A(0.05f, 0.075f, -0.05f), A(0.11f, 0.11f, 0.05f), A(0.13f, 0.19f, 0.12f));             // bez
                    T(0.013f, A(0.20f, 0.31f, -0.18f), A(0.27f, 0.36f, -0.08f), A(0.30f, 0.45f, -0.02f));           // trez
                    T(0.012f, A(0.295f, 0.62f, -0.10f), A(0.35f, 0.73f, -0.13f), A(0.37f, 0.84f, -0.14f));          // the crown
                    T(0.012f, A(0.30f, 0.64f, -0.085f), A(0.31f, 0.77f, -0.02f), A(0.29f, 0.88f, 0.02f));
                    T(0.011f, A(0.30f, 0.64f, -0.085f), A(0.36f, 0.72f, -0.01f), A(0.40f, 0.81f, 0.04f));
                }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.0195f, ForeW = 0.066f, ForeD = 0.115f, ForeUp = 0.2f, HindW = 0.08f, HindD = 0.15f, HindUp = 0.14f, Join = 0.09f });
            var coat = winter ? RedWinter : RedSummer;
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.Horn) return AnimalLooks.Antler(at, antlers, 1.6f, 0.85f);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(InEar, p, 0.06f), Shag = 0.4f };
                float shag = winter ? 0.45f : 0.18f;
                var col = Mix(coat, Shade(coat, 0.8f), Step(0.45f, 0.98f, at.N.y));
                col = Mix(col, RedBelly, Step(-0.35f, -0.85f, at.N.y) * 0.8f);
                if (at.Part == Part.Body || at.Part == Part.Leg)
                {
                    float patch = Step(-0.52f, -0.60f, p.z) * Step(0.90f, 0.98f, p.y);
                    col = Mix(col, Shade(coat, 0.55f), Step(-0.47f, -0.52f, p.z) * Step(-0.60f, -0.55f, p.z) * Step(0.92f, 0.98f, p.y) * 0.5f);   // its dark edge
                    col = Mix(col, Buff, patch);
                    col = Mix(col, RedNeck, mane * Step(0.34f, 0.52f, p.z) * 0.8f * Step(0.85f, 0.95f, p.y));
                }
                if (at.Part == Part.Leg) { col = Mix(col, Shade(coat, 0.78f), Step(0.72f, 0.5f, p.y)); shag *= Step(0.45f, 0.85f, p.y); }
                if (at.Part == Part.Tail) { col = Buff; shag = 0.4f; }
                if (at.Part == Part.Ear) col = Shade(coat, 0.86f);
                if (at.Part == Part.Head)
                {
                    float neck = Step(0.84f, 0.74f, p.z);
                    col = Mix(col, RedNeck, mane * neck * (0.6f + 0.4f * Step(0.4f, -0.4f, at.S)));
                    shag = math.max(shag, mane * neck * (0.5f + 0.5f * Step(0.5f, -0.3f, at.S)));
                    col = Mix(col, RedFace, Step(0.84f, 0.96f, p.z) * 0.85f);
                    col = Mix(col, Buff, Near(side, new float3(0.058f, 1.55f, 0.85f), 0.045f) * 0.5f + Step(1.04f, 1.08f, p.z) * Step(0f, -0.6f, at.N.y) * 0.8f);
                    col = Mix(col, Dark, Step(1.085f, 1.105f, p.z) * Step(1.395f, 1.408f, p.y) + Near(side, new float3(0.058f, 1.55f, 0.85f), 0.026f) * 0.75f);
                }
                return new Coat { C = Vary(col, p, 0.04f), Shag = shag, Fx = at.Part == Part.Head && p.z > 1.10f && p.y > 1.4f ? -1f : 0f };
            };
            return b;
        }
    }
}
