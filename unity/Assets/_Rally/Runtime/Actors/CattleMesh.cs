using Unity.Mathematics;
using UnityEngine;
using static Rally.Actors.AnimalMesh;

namespace Rally.Actors
{
    /// <summary>What a cow or a horse looks like: the meshes are shared by all of one look.</summary>
    public enum LivestockLook : byte { RedCow, RedPiedCow, BlackPiedCow, BeefCow, Fjord, Dole, Bay, Chestnut }

    /// <summary>
    /// Cattle, built in code: ~1.35 m at the withers, the long level back, broad hips and a deep belly on short legs, the neck carried level, the broad wet
    /// muzzle, ears out to the sides, the tail with its tuft, an udder on the milking cows. Norwegian Red (red, plain or with white patches), black and white, and
    /// a pale brown beef breed without an udder to show. No horns: nearly all are polled or dehorned.
    /// </summary>
    public static class CattleMesh
    {
        static readonly Color32 Red = new Color32(108, 61, 43, 0), RedDark = new Color32(82, 45, 33, 0), Black = new Color32(34, 31, 30, 0), White = new Color32(226, 219, 206, 0),
            Beef = new Color32(150, 116, 86, 0), BeefPale = new Color32(182, 156, 126, 0), Pink = new Color32(214, 160, 142, 0), Dark = new Color32(30, 24, 22, 0), InEar = new Color32(178, 140, 122, 0);

        public static AnimalMesh Make(LivestockLook look, int lod, out Painter paint)
        {
            var rig = AnimalRig.Cow;
            bool beef = look == LivestockLook.BeefCow;
            var b = new AnimalMesh(lod, 0.9f);
            float w = beef ? 1.1f : 1f, belly = beef ? 0.94f : 1f;
            b.Loft(Part.Body, new[]
            {
                new Ring(0, 1.13f, -0.99f, 0.06f, 0.07f, 0.10f), new Ring(0, 1.11f, -0.94f, 0.17f * w, 0.20f, 0.28f), new Ring(0, 1.07f, -0.76f, 0.26f * w, 0.265f, 0.35f, 0.82f),
                new Ring(0, 1.04f, -0.50f, 0.275f * w, 0.295f, 0.38f * belly, 0.8f), new Ring(0, 1.02f, -0.15f, 0.335f * w, 0.30f, 0.47f * belly, 0.86f), new Ring(0, 1.02f, 0.18f, 0.32f * w, 0.305f, 0.45f * belly, 0.88f),
                new Ring(0, 1.04f, 0.46f, 0.255f * w, 0.30f, 0.38f), new Ring(0, 1.05f, 0.66f, 0.20f * w, 0.26f, 0.31f), new Ring(0, 1.06f, 0.80f, 0.11f, 0.15f, 0.18f), new Ring(0, 1.06f, 0.86f, 0.04f, 0.05f, 0.06f),
            }, 18, 3, _ => One(0));
            b.Loft(Part.Head, new[]
            {
                new Ring(0, 1.05f, 0.44f, 0.15f * w, 0.23f, 0.28f), new Ring(0, 1.12f, 0.70f, 0.12f * w, 0.18f, 0.24f), new Ring(0, 1.21f, 0.88f, 0.10f * w, 0.135f, 0.18f), new Ring(0, 1.265f, 0.99f, 0.122f, 0.115f, 0.18f),
                new Ring(0, 1.215f, 1.10f, 0.125f, 0.11f, 0.17f, 0.85f), new Ring(0, 1.115f, 1.21f, 0.10f, 0.10f, 0.135f, 0.85f), new Ring(0, 1.02f, 1.31f, 0.09f, 0.095f, 0.105f, 0.85f), new Ring(0, 0.955f, 1.385f, 0.095f, 0.088f, 0.085f, 0.8f), new Ring(0, 0.92f, 1.425f, 0.07f, 0.06f, 0.06f, 0.8f),
            }, 14, 3, p => p.z < 0.86f ? Two(0, 1, (p.z - 0.44f) / 0.3f) : Two(1, AnimalRig.Head, (p.z - 0.87f) / 0.12f), 0.2f, capStart: false);
            // The tail hangs from the high root to the hocks and ends in a tuft.
            b.Loft(Part.Tail, new[] { new Ring(0, 1.30f, -0.93f, 0.035f, 0.03f, 0.03f), new Ring(0, 1.22f, -1.03f, 0.026f, 0.024f, 0.024f), new Ring(0, 0.90f, -1.06f, 0.018f, 0.018f, 0.018f), new Ring(0, 0.70f, -1.055f, 0.022f, 0.022f, 0.022f), new Ring(0, 0.56f, -1.05f, 0.036f, 0.032f, 0.032f), new Ring(0, 0.44f, -1.05f, 0.012f, 0.012f, 0.012f) },
                6, 2, _ => One(0), capStart: false);
            if (!beef)
                b.Loft(Part.Tail, new[] { new Ring(0, 0.78f, -0.50f, 0.15f, 0.20f, 0.16f), new Ring(0, 0.64f, -0.52f, 0.155f, 0.19f, 0.16f), new Ring(0, 0.55f, -0.53f, 0.12f, 0.14f, 0.12f), new Ring(0, 0.52f, -0.53f, 0.05f, 0.06f, 0.05f) }, 10, 2, _ => One(0), capStart: false, leg: 9);
            b.Bulge(new float3(0.22f, 1.24f, -0.52f), new float3(0.1f, 0.09f, 0.1f), 0.03f);       // the hook bones
            b.Bulge(new float3(0.24f, 1.02f, -0.66f), new float3(0.16f, 0.22f, 0.18f), beef ? 0.05f : 0.02f);
            b.Bulge(new float3(0.23f, 1.12f, 0.40f), new float3(0.14f, 0.24f, 0.14f), beef ? 0.035f : 0.02f);
            b.Bulge(new float3(0.27f, 1.18f, -0.36f), new float3(0.14f, 0.12f, 0.1f), -0.03f);     // the hollow before the hip
            b.Bulge(new float3(0f, 0.68f, 0.72f), new float3(0.08f, 0.14f, 0.18f), 0.03f);         // the brisket
            b.Bulge(new float3(0.09f, 1.14f, 1.07f), new float3(0.05f, 0.08f, 0.08f), 0.014f);     // the jaw
            b.Bulge(new float3(0.055f, 0.99f, 1.425f), new float3(0.024f, 0.024f, 0.024f), -0.014f);
            b.Eye(AnimalRig.Head, new float3(0.118f, 1.245f, 1.10f), 0.02f);
            for (int e = 0; e < 2; e++)
            {
                float s = e == 0 ? -1f : 1f;
                b.Ear(10 + e, new float3(s * 0.105f, 1.32f, 0.99f), new float3(s * 0.32f, 1.30f, 0.93f), new float3(s * 0.25f, -0.25f, 0.9f), 0.125f, 0.5f, 0.6f);
            }
            AnimalLooks.Hooves(b, rig, new AnimalLooks.Limb { Cannon = 0.034f, ForeW = 0.10f, ForeD = 0.15f, ForeUp = 0.22f, HindW = 0.12f, HindD = 0.20f, HindUp = 0.18f, Join = 0.13f }, 1.15f);
            var coat = look == LivestockLook.BlackPiedCow ? Black : beef ? Beef : Red;
            float pied = look == LivestockLook.BlackPiedCow ? 0.40f : look == LivestockLook.RedPiedCow ? 0.42f : 0f;
            paint = (in Spot at) =>
            {
                if (AnimalLooks.Common(at, out var c)) return c;
                float3 p = at.P, side = new float3(math.abs(p.x), p.y, p.z);
                if (at.Part == Part.EarInside) return new Coat { C = Vary(InEar, p, 0.08f), Shag = 0.3f };
                if (at.Leg == 9 && at.Part == Part.Tail) return new Coat { C = Vary(Pink, p, 0.04f), Shag = 0.02f };
                var col = coat;
                if (beef) col = Mix(col, BeefPale, Step(0.95f, 0.6f, p.y) * 0.8f + (at.Part == Part.Head ? Step(1.2f, 1.36f, p.z) : 0f));
                else col = Mix(col, look == LivestockLook.BlackPiedCow ? Dark : RedDark, Step(0.2f, 0.9f, at.N.y) * 0.4f + (at.Part == Part.Leg ? 0.3f : 0f));
                if (pied > 0f)
                {
                    float patch = Patch(p * 2.1f + (look == LivestockLook.RedPiedCow ? 7.3f : 1.7f));
                    if (at.Part == Part.Body || at.Part == Part.Head && p.z < 0.9f) col = Mix(col, White, Step(pied + 0.03f, pied - 0.03f, patch));
                    if (at.Part == Part.Leg) col = Mix(col, White, Step(0.62f, 0.52f, p.y));
                    if (at.Part == Part.Tail) col = Mix(col, White, Step(0.75f, 0.6f, p.y));
                    if (at.Part == Part.Head) col = Mix(col, White, Step(0.045f, 0.03f, math.abs(p.x)) * Step(0.98f, 1.05f, p.z) * Step(-0.2f, 0.3f, at.N.y + at.N.z * 0.5f));   // the blaze
                }
                else if (!beef)
                {
                    if (at.Part == Part.Body) col = Mix(col, White, Step(-0.75f, -0.95f, at.N.y) * 0.75f);
                    if (at.Part == Part.Leg) col = Mix(col, White, Step(0.24f, 0.17f, p.y) * (at.Leg % 2 == 0 ? 0.9f : 0.2f));
                }
                if (at.Part == Part.Head)
                {
                    col = Mix(col, look == LivestockLook.BlackPiedCow ? Dark : Pink, Step(1.36f, 1.41f, p.z) * 0.85f);
                    col = Mix(col, Dark, Near(side, new float3(0.055f, 0.99f, 1.425f), 0.032f) + Near(side, new float3(0.122f, 1.245f, 1.10f), 0.035f) * 0.5f);
                }
                return new Coat { C = Vary(col, p, 0.045f), Shag = 0.16f };
            };
            return b;
        }

        /// <summary>Smooth noise 0..1 over a place on the hide: the white patches.</summary>
        static float Patch(float3 p)
        {
            var f = math.floor(p); var t = p - f; t = t * t * (3f - 2f * t);
            float H(float x, float y, float z) => math.frac(math.sin(math.dot(f + new float3(x, y, z), new float3(12.9898f, 78.233f, 37.719f))) * 43758.5453f);
            float a = math.lerp(math.lerp(H(0, 0, 0), H(1, 0, 0), t.x), math.lerp(H(0, 1, 0), H(1, 1, 0), t.x), t.y), b = math.lerp(math.lerp(H(0, 0, 1), H(1, 0, 1), t.x), math.lerp(H(0, 1, 1), H(1, 1, 1), t.x), t.y);
            return math.lerp(a, b, t.z);
        }
    }
}
