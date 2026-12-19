using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>The wing poses of a bird model: folded (on the ground, perched), up and down strokes, and spread for gliding.</summary>
    public enum BirdPose : byte { Folded, Up, Glide, Down }

    /// <summary>
    /// Original low-poly birds (tasks/plan_20261217_birds.md), built in code: a diamond body and head, a beak, a tail fan and two
    /// jointed wings, vertex colours after each species' plumage (hooded crow grey with black head, wings and tail; feral pigeon
    /// blue-grey with dark wing bars; house sparrow brown with a grey crown; great tit black head, yellow belly, olive back;
    /// herring gull white with grey back and black tips; golden eagle dark brown with a golden nape; white-tailed eagle brown,
    /// pale head, white tail, yellow bill). Real sizes (<see cref="BirdRules.Length"/>, <see cref="BirdRules.Span"/>). One mesh per
    /// species and <see cref="BirdPose"/>, drawn instanced by BirdLayer with Rally/Boats (lit vertex colour, cull off). Object space:
    /// x right, y up, z forward (the beak); the feet at y 0.
    /// </summary>
    public static class BirdMesh
    {
        struct Plumage { public Color Back, Belly, Head, Wing, Tip, Tail, Beak; }

        static Plumage Of(BirdSpecies s) => s switch
        {
            BirdSpecies.HoodedCrow => new Plumage { Back = C(0.52f, 0.52f, 0.53f), Belly = C(0.60f, 0.60f, 0.61f), Head = C(0.06f, 0.06f, 0.07f), Wing = C(0.07f, 0.07f, 0.08f), Tip = C(0.05f, 0.05f, 0.06f), Tail = C(0.06f, 0.06f, 0.07f), Beak = C(0.05f, 0.05f, 0.05f) },
            BirdSpecies.Pigeon => new Plumage { Back = C(0.47f, 0.50f, 0.56f), Belly = C(0.52f, 0.54f, 0.60f), Head = C(0.33f, 0.38f, 0.42f), Wing = C(0.60f, 0.62f, 0.67f), Tip = C(0.18f, 0.19f, 0.22f), Tail = C(0.40f, 0.42f, 0.48f), Beak = C(0.25f, 0.22f, 0.22f) },
            BirdSpecies.Sparrow => new Plumage { Back = C(0.48f, 0.33f, 0.19f), Belly = C(0.70f, 0.68f, 0.62f), Head = C(0.45f, 0.45f, 0.46f), Wing = C(0.42f, 0.28f, 0.15f), Tip = C(0.25f, 0.18f, 0.12f), Tail = C(0.30f, 0.22f, 0.15f), Beak = C(0.15f, 0.13f, 0.12f) },
            BirdSpecies.Tit => new Plumage { Back = C(0.42f, 0.48f, 0.24f), Belly = C(0.90f, 0.80f, 0.18f), Head = C(0.04f, 0.04f, 0.05f), Wing = C(0.36f, 0.42f, 0.50f), Tip = C(0.28f, 0.32f, 0.38f), Tail = C(0.30f, 0.34f, 0.40f), Beak = C(0.05f, 0.05f, 0.05f) },
            BirdSpecies.Gull => new Plumage { Back = C(0.68f, 0.71f, 0.74f), Belly = C(0.93f, 0.93f, 0.92f), Head = C(0.94f, 0.94f, 0.93f), Wing = C(0.70f, 0.73f, 0.76f), Tip = C(0.06f, 0.06f, 0.07f), Tail = C(0.93f, 0.93f, 0.92f), Beak = C(0.92f, 0.78f, 0.20f) },
            BirdSpecies.GoldenEagle => new Plumage { Back = C(0.28f, 0.19f, 0.11f), Belly = C(0.24f, 0.16f, 0.10f), Head = C(0.62f, 0.46f, 0.22f), Wing = C(0.25f, 0.17f, 0.10f), Tip = C(0.12f, 0.09f, 0.07f), Tail = C(0.22f, 0.16f, 0.11f), Beak = C(0.25f, 0.24f, 0.22f) },
            BirdSpecies.WhiteTailedEagle => new Plumage { Back = C(0.40f, 0.30f, 0.20f), Belly = C(0.34f, 0.25f, 0.17f), Head = C(0.76f, 0.71f, 0.60f), Wing = C(0.30f, 0.22f, 0.15f), Tip = C(0.14f, 0.11f, 0.09f), Tail = C(0.95f, 0.95f, 0.93f), Beak = C(0.92f, 0.80f, 0.25f) },
            BirdSpecies.Kestrel => new Plumage { Back = C(0.62f, 0.35f, 0.18f), Belly = C(0.85f, 0.72f, 0.50f), Head = C(0.50f, 0.50f, 0.53f), Wing = C(0.60f, 0.34f, 0.18f), Tip = C(0.15f, 0.12f, 0.10f), Tail = C(0.52f, 0.53f, 0.56f), Beak = C(0.30f, 0.30f, 0.32f) },
            BirdSpecies.Chaffinch => new Plumage { Back = C(0.45f, 0.33f, 0.25f), Belly = C(0.80f, 0.52f, 0.42f), Head = C(0.42f, 0.48f, 0.60f), Wing = C(0.18f, 0.18f, 0.20f), Tip = C(0.85f, 0.85f, 0.80f), Tail = C(0.20f, 0.20f, 0.22f), Beak = C(0.55f, 0.55f, 0.58f) },
            BirdSpecies.Fieldfare => new Plumage { Back = C(0.47f, 0.33f, 0.25f), Belly = C(0.80f, 0.68f, 0.50f), Head = C(0.55f, 0.57f, 0.60f), Wing = C(0.38f, 0.28f, 0.20f), Tip = C(0.18f, 0.15f, 0.13f), Tail = C(0.10f, 0.10f, 0.10f), Beak = C(0.80f, 0.65f, 0.15f) },
            BirdSpecies.Wagtail => new Plumage { Back = C(0.55f, 0.57f, 0.60f), Belly = C(0.92f, 0.92f, 0.90f), Head = C(0.08f, 0.08f, 0.09f), Wing = C(0.25f, 0.26f, 0.28f), Tip = C(0.90f, 0.90f, 0.88f), Tail = C(0.08f, 0.08f, 0.09f), Beak = C(0.05f, 0.05f, 0.05f) },
            BirdSpecies.Swallow => new Plumage { Back = C(0.08f, 0.10f, 0.26f), Belly = C(0.90f, 0.85f, 0.75f), Head = C(0.55f, 0.15f, 0.10f), Wing = C(0.06f, 0.07f, 0.16f), Tip = C(0.05f, 0.06f, 0.12f), Tail = C(0.06f, 0.07f, 0.16f), Beak = C(0.05f, 0.05f, 0.05f) },
            BirdSpecies.Magpie => new Plumage { Back = C(0.05f, 0.05f, 0.06f), Belly = C(0.92f, 0.92f, 0.90f), Head = C(0.04f, 0.04f, 0.05f), Wing = C(0.08f, 0.10f, 0.20f), Tip = C(0.90f, 0.90f, 0.88f), Tail = C(0.06f, 0.13f, 0.11f), Beak = C(0.04f, 0.04f, 0.04f) },
            BirdSpecies.Mallard => new Plumage { Back = C(0.45f, 0.42f, 0.38f), Belly = C(0.70f, 0.70f, 0.68f), Head = C(0.06f, 0.30f, 0.15f), Wing = C(0.45f, 0.42f, 0.38f), Tip = C(0.15f, 0.20f, 0.50f), Tail = C(0.12f, 0.12f, 0.12f), Beak = C(0.85f, 0.75f, 0.20f) },
            _ => new Plumage { Back = C(0.92f, 0.92f, 0.90f), Belly = C(0.08f, 0.08f, 0.09f), Head = C(0.86f, 0.90f, 0.84f), Wing = C(0.90f, 0.90f, 0.88f), Tip = C(0.08f, 0.08f, 0.09f), Tail = C(0.08f, 0.08f, 0.09f), Beak = C(0.55f, 0.60f, 0.50f) },   // eider drake
        };

        static Color C(float r, float g, float b) => new Color(r, g, b);

        /// <summary>Shape per species: body radius and tail width (× length), wing chord at the shoulder and tip (× span), sweep of the tip (× length).</summary>
        static (float body, float tail, float chord, float tipChord, float sweep) Shape(BirdSpecies s) => s switch
        {
            BirdSpecies.Gull => (0.13f, 0.18f, 0.14f, 0.05f, 0.35f),
            BirdSpecies.Pigeon => (0.17f, 0.20f, 0.20f, 0.08f, 0.35f),
            BirdSpecies.GoldenEagle => (0.13f, 0.22f, 0.24f, 0.14f, 0.10f),
            BirdSpecies.WhiteTailedEagle => (0.13f, 0.20f, 0.26f, 0.15f, 0.08f),
            BirdSpecies.HoodedCrow => (0.14f, 0.20f, 0.22f, 0.11f, 0.15f),
            BirdSpecies.Magpie => (0.13f, 0.12f, 0.22f, 0.12f, 0.10f),
            BirdSpecies.Kestrel => (0.14f, 0.16f, 0.16f, 0.06f, 0.30f),
            BirdSpecies.Swallow => (0.13f, 0.18f, 0.15f, 0.04f, 0.45f),
            BirdSpecies.Mallard => (0.21f, 0.22f, 0.18f, 0.08f, 0.30f),
            BirdSpecies.Eider => (0.22f, 0.22f, 0.18f, 0.08f, 0.30f),
            _ => (0.19f, 0.22f, 0.26f, 0.12f, 0.20f),
        };

        /// <summary>Body half-length and the tail's root and tip along z (× length): long tails for the magpie, the wagtail, the swallow.</summary>
        static (float body, float tail0, float tail1) Profile(BirdSpecies s) => s switch
        {
            BirdSpecies.Magpie => (0.20f, -0.15f, -0.62f),
            BirdSpecies.Wagtail => (0.24f, -0.18f, -0.56f),
            BirdSpecies.Swallow => (0.22f, -0.15f, -0.60f),
            BirdSpecies.Mallard or BirdSpecies.Eider => (0.30f, -0.25f, -0.42f),
            _ => (0.32f, -0.25f, -0.52f),
        };

        /// <summary>Inner and outer wing angles (degrees, up positive) of a pose.</summary>
        static (float inner, float outer) Angles(BirdPose p, BirdSpecies s) => p switch
        {
            BirdPose.Up => (50f, 25f),
            BirdPose.Down => (-35f, -20f),
            _ => BirdRules.Eagle(s) ? (8f, 4f) : s == BirdSpecies.Gull ? (6f, -8f) : (4f, -2f),
        };

        sealed class B
        {
            public readonly List<Vector3> P = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> Col = new List<Color>();
            public readonly List<int> I = new List<int>();
            public void Tri(float3 a, float3 b, float3 c, Color col)
            {
                var n = math.normalizesafe(math.cross(b - a, c - a), new float3(0, 1, 0));
                int i = P.Count;
                P.Add(a); P.Add(b); P.Add(c);
                for (int k = 0; k < 3; k++) { N.Add(n); Col.Add(col); }
                I.Add(i); I.Add(i + 1); I.Add(i + 2);
            }
            public void Quad(float3 a, float3 b, float3 c, float3 d, Color col) { Tri(a, b, c, col); Tri(a, c, d, col); }
            /// <summary>A diamond (octahedron) at c with half sizes h: upper four faces one colour, lower four another.</summary>
            public void Diamond(float3 c, float3 h, Color up, Color down)
            {
                float3 f = c + new float3(0, 0, h.z), bk = c - new float3(0, 0, h.z), t = c + new float3(0, h.y, 0), bo = c - new float3(0, h.y, 0);
                float3 l = c - new float3(h.x, 0, 0), r = c + new float3(h.x, 0, 0);
                Tri(t, f, r, up); Tri(t, r, bk, up); Tri(t, bk, l, up); Tri(t, l, f, up);
                Tri(bo, r, f, down); Tri(bo, bk, r, down); Tri(bo, l, bk, down); Tri(bo, f, l, down);
            }
        }

        /// <summary>The model of a species in a pose.</summary>
        public static Mesh Build(BirdSpecies s, BirdPose pose)
        {
            var b = new B();
            var pl = Of(s);
            var (bodyK, tailK, chordK, tipK, sweepK) = Shape(s);
            float L = BirdRules.Length(s), span = BirdRules.Span(s);
            float r = L * bodyK, legs = L * 0.12f, y = r + legs;
            // body: the breast forward of the centre, the back toward the tail
            var (bodyZ, tail0, tail1) = Profile(s);
            b.Diamond(new float3(0, y, 0), new float3(r, r, L * bodyZ), pl.Back, pl.Belly);
            // head and beak (a duck's head stands up on its neck)
            bool duck = BirdRules.Duck(s);
            float rh = r * (duck ? 0.6f : 0.72f), hz = L * bodyZ + rh * 0.1f, hy = y + r * (duck ? 1.0f : 0.55f);
            b.Diamond(new float3(0, hy, hz), new float3(rh, rh, rh), pl.Head, pl.Head);
            float beak = L * (BirdRules.Eagle(s) ? 0.09f : s == BirdSpecies.Gull || duck ? 0.1f : 0.07f);
            float3 bt = new float3(0, hy - rh * 0.2f, hz + rh + beak), b0 = new float3(0, hy + rh * 0.25f, hz + rh * 0.8f), bl = new float3(-rh * 0.35f, hy - rh * 0.25f, hz + rh * 0.8f), br = new float3(rh * 0.35f, hy - rh * 0.25f, hz + rh * 0.8f);
            b.Tri(b0, bt, br, pl.Beak); b.Tri(b0, bl, bt, pl.Beak); b.Tri(bl, br, bt, pl.Beak);
            // tail fan
            float tw = L * tailK, tz0 = L * tail0, tz1 = L * tail1, ty = y + r * 0.1f;
            b.Quad(new float3(-r * 0.35f, ty, tz0), new float3(r * 0.35f, ty, tz0), new float3(tw * 0.5f, ty - (pose == BirdPose.Folded ? r * 0.3f : 0f), tz1), new float3(-tw * 0.5f, ty - (pose == BirdPose.Folded ? r * 0.3f : 0f), tz1), pl.Tail);
            // legs: two thin dark sticks so a bird on the ground stands on it
            if (pose == BirdPose.Folded)
            {
                var leg = new Color(0.2f, 0.17f, 0.15f);
                for (int sd = -1; sd <= 1; sd += 2)
                {
                    float lx = sd * r * 0.35f, w = math.max(0.004f, L * 0.02f);
                    b.Quad(new float3(lx - w, 0, 0), new float3(lx + w, 0, 0), new float3(lx + w, y - r * 0.6f, 0), new float3(lx - w, y - r * 0.6f, 0), leg);
                }
            }
            for (int sd = -1; sd <= 1; sd += 2)
            {
                if (pose == BirdPose.Folded)
                {
                    // the closed wing along the flank, from the shoulder to past the tail's base
                    float x = sd * r * 0.92f;
                    float3 s0 = new float3(x, y + r * 0.45f, L * 0.18f), s1 = new float3(x, y - r * 0.35f, L * 0.08f), t0 = new float3(sd * r * 0.5f, y + r * 0.1f, -L * 0.4f);
                    b.Tri(s0, s1, t0, pl.Wing);
                    b.Tri(s1, new float3(sd * r * 0.6f, y - r * 0.2f, -L * 0.25f), t0, pl.Tip);
                    continue;
                }
                var (ai, ao) = Angles(pose, s);
                float chord = span * chordK, tipChord = span * tipK, sweep = L * sweepK;
                float2 sh = new float2(sd * r * 0.6f, y + r * 0.35f);   // the shoulder (x, y)
                float inner = span * 0.22f, outer = span * 0.5f - r * 0.6f - inner;
                float ci = math.radians(ai), co = math.radians(ai + ao);
                float2 el = sh + new float2(sd * inner * math.cos(ci), inner * math.sin(ci));
                float2 tip = el + new float2(sd * outer * math.cos(co), outer * math.sin(co));
                float zf = L * 0.15f, zb = zf - chord;
                float3 sf = new float3(sh.x, sh.y, zf), sb = new float3(sh.x, sh.y, zb);
                float3 ef = new float3(el.x, el.y, zf - sweep * 0.3f), eb = new float3(el.x, el.y, zb + chord * 0.1f - sweep * 0.3f);
                float3 tf = new float3(tip.x, tip.y, zf - sweep), tb = new float3(tip.x, tip.y, zf - sweep - tipChord);
                b.Quad(sf, ef, eb, sb, pl.Wing);
                b.Quad(ef, tf, tb, eb, BirdRules.Eagle(s) ? pl.Wing : pl.Tip);
                if (BirdRules.Eagle(s))   // the "fingers": dark primaries at the tip
                    b.Tri(tf, tf + new float3(sd * span * 0.04f, 0, -tipChord * 0.4f), tb, pl.Tip);
            }
            var m = new Mesh { name = $"Bird {s} {pose}", indexFormat = IndexFormat.UInt16 };
            m.SetVertices(b.P); m.SetNormals(b.N); m.SetColors(b.Col); m.SetTriangles(b.I, 0);
            m.RecalculateBounds();
            m.UploadMeshData(true);   // no CPU copy kept (the layer never reads it back)
            return m;
        }
    }
}
