using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using Part = Rally.Actors.AnimalMesh.Part;
using Ring = Rally.Actors.AnimalMesh.Ring;

namespace Rally.Actors
{
    /// <summary>Build and clothes of one person, from his plan's Look: adults only, plain outdoor clothes without a mark, a reflective vest in the dark.</summary>
    public struct PersonLook
    {
        /// <summary>The tape goes on the jacket itself (a worker's), not on a yellow vest over it.</summary>
        public bool VestOwn;
        public bool Cyclist, Woman, Winter, Vest, Helmet, Hat, Backpack, LongHair;
        public float Height;      // m, 1.58..1.92
        public float Broad;       // 0.92..1.12 of the usual width
        public Color32 Jacket, Trousers, Shoes, Skin, Hair, Head, Bag, Bike;
        /// <summary>Which of the <see cref="Variants"/> clothes this is: the shared mesh's key.</summary>
        public int Key;
        public const int Variants = 12;

        static Color32 C(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0);
        static readonly int[] Jackets = { 0x2b3a55, 0x7d2a2a, 0x3d5240, 0x2a2c30, 0x6b6f74, 0xb0892f, 0x2f6a78, 0x54324e, 0x9a4a24, 0x3c6a3a, 0xa8aca6, 0x1f4f8a };
        static readonly int[] Legs = { 0x2a2d33, 0x3a4658, 0x57504a, 0x23262b, 0x4a4d3e, 0x6e675b };
        static readonly int[] Skins = { 0xe2b698, 0xd9a585, 0xecc6aa, 0xb07a55, 0x7c5238, 0xdcae90 };
        static readonly int[] Hairs = { 0x5b4028, 0x8c6a3f, 0x2c2018, 0xb59a62, 0x8b8b88, 0x6e3a20 };

        public static PersonLook Of(PersonKind kind, uint look, bool winter, bool dark)
        {
            int v = (int)(look % Variants);
            var r = new RallyRandom((ulong)v * 0x9E3779B97F4A7C15UL + 77 + (ulong)kind);
            r.NextU64();
            var l = new PersonLook { Cyclist = kind == PersonKind.Cyclist, Winter = winter, Woman = v % 2 == 1 };
            l.Height = (l.Woman ? 1.66f : 1.79f) + r.Range(-0.08f, 0.13f); l.Broad = r.Range(0.93f, 1.12f);
            l.Jacket = C(Jackets[(v * 5 + (int)kind * 3) % Jackets.Length]); l.Trousers = C(Legs[r.Range(0, Legs.Length)]); l.Shoes = C(v % 3 == 0 ? 0x6a5a48 : 0x25262a);
            l.Skin = C(Skins[(v + (int)kind) % Skins.Length]); l.Hair = C(Hairs[r.Range(0, Hairs.Length)]); if (l.Skin.r < 0xc0) l.Hair = C(0x241c18);
            l.LongHair = l.Woman && v % 4 != 3;
            l.Helmet = l.Cyclist && v % 6 != 5;                       // most of them
            l.Hat = !l.Helmet && (winter || v % 5 == 2);
            l.Head = C(Jackets[r.Range(0, Jackets.Length)]); if (l.Helmet && v % 3 == 0) l.Head = C(0xd8dad8);
            l.Backpack = v % 3 == 1; l.Bag = C(Legs[(v + 2) % Legs.Length]);
            l.Vest = dark || v % 3 == 2;                              // some by day too
            l.Bike = C(new[] { 0x23262a, 0x8c2420, 0x2c4a6e, 0x3f5a44, 0xb9bcbc, 0x5a3f2a }[v % 6]);
            l.Key = ((v * 2 + (int)kind) * 2 + (winter ? 1 : 0)) * 2 + (l.Vest ? 1 : 0);
            return l;
        }

        /// <summary>One of a roadworks crew: a hard hat, high-visibility jacket and trousers in orange or yellow, tape round both. No firm's name.</summary>
        public static PersonLook Worker(uint look, bool winter)
        {
            var l = Of(PersonKind.Walker, look, winter, true);
            int v = (int)(look % Variants);
            var hiVis = C(v % 3 == 0 ? 0xd2e02a : 0xf0601c);
            l.Jacket = hiVis; l.Trousers = v % 2 == 0 ? hiVis : C(0x23262b); l.Shoes = C(0x4a3826);
            l.Vest = true; l.VestOwn = true; l.Helmet = true; l.Hat = l.Backpack = false; l.Head = C(v % 4 == 1 ? 0xe8c21c : 0xe6e8e6);
            l.Key = 200 + v * 2 + (winter ? 1 : 0);
            return l;
        }

        /// <summary>One of the bun sellers at Espa (GameController.Espa): a yellow shirt and a red cap. No firm's name.</summary>
        public static PersonLook Seller(uint look, bool winter)
        {
            var l = Of(PersonKind.Walker, look, winter, false);
            int v = (int)(look % Variants);
            l.Jacket = C(0xfdb813); l.Trousers = C(0x23262b); l.Head = C(0xc8202a);
            l.Vest = l.Backpack = false; l.Hat = true;
            l.Key = 230 + v * 2 + (winter ? 1 : 0);
            return l;
        }
    }

    /// <summary>
    /// The people by the road, built in code like the animals (<see cref="AnimalMesh"/>'s smooth tubes) and their plain bicycle. Rest pose: standing
    /// <see cref="Tall"/> m, feet at y = 0, facing +z, arms down; ten bones. The bicycle has four: frame, front wheel, rear wheel, cranks. Vertex colour
    /// alpha: 0 cloth, 128 reflective tape, 255 a lamp (Resources/People/People.shader). Two levels of detail.
    /// </summary>
    public static class PersonMesh
    {
        public const float Tall = 1.76f;
        public const int Bones = 10;
        /// <summary>0 body, 1 head, 2-3 upper arms (left, right), 4-5 forearms, 6-7 thighs, 8-9 shins: where each turns.</summary>
        public static readonly float3[] Pivots =
        {
            new float3(0f, 0.93f, 0f), new float3(0f, 1.50f, 0f), new float3(-0.172f, 1.41f, 0f), new float3(0.172f, 1.41f, 0f), new float3(-0.198f, 1.13f, 0f), new float3(0.198f, 1.13f, 0f),
            new float3(-0.09f, 0.90f, 0f), new float3(0.09f, 0.90f, 0f), new float3(-0.095f, 0.49f, 0f), new float3(0.095f, 0.49f, 0f),
        };
        public static readonly int[] Parents = { -1, 0, 0, 0, 2, 3, 0, 0, 6, 7 };
        public const float UpperArm = 0.281f, Forearm = 0.29f, Thigh = 0.41f, Shin = 0.49f;

        // The bicycle: wheels, cranks, saddle and grips (m).
        public const float WheelR = 0.34f, CrankR = 0.17f;
        public static readonly float3 Rear = new float3(0f, WheelR, -0.47f), Front = new float3(0f, WheelR, 0.58f), Crank = new float3(0f, 0.29f, -0.02f), Seat = new float3(0f, 0.93f, -0.24f), Grip = new float3(0.24f, 1.02f, 0.38f);
        public static readonly float3[] BikePivots = { float3.zero, Front, Rear, Crank };

        const byte Tape = 128, Lamp = 255;
        static Color32 A(Color32 c, byte a) { c.a = a; return c; }

        public static Mesh Build(in PersonLook look, int lod)
        {
            var l = look;
            var m = new AnimalMesh(lod == 0 ? 0 : 2, 1f);
            float b = l.Broad, puff = l.Winter ? 0.03f : 0.008f;
            BoneWeight Body(float3 p) => AnimalMesh.One(0);
            // Trunk: hips to neck (up runs backwards here: Top is his back).
            m.Loft(Part.Body, new[]
            {
                new Ring(0f, 0.84f, 0f, 0.13f * b, 0.09f, 0.085f), new Ring(0f, 0.93f, 0f, 0.165f * b, 0.115f, 0.10f), new Ring(0f, 1.05f, 0f, (l.Woman ? 0.142f : 0.155f) * b + puff, 0.10f + puff, 0.105f + puff),
                new Ring(0f, 1.20f, 0f, 0.165f * b + puff, 0.11f + puff, (l.Woman ? 0.13f : 0.118f) + puff), new Ring(0f, 1.34f, 0f, 0.172f * b + puff, 0.11f + puff, 0.115f + puff), new Ring(0f, 1.43f, 0f, 0.142f * b + puff, 0.088f, 0.085f),
                new Ring(0f, 1.485f, 0.004f, 0.068f, 0.06f, 0.056f), new Ring(0f, 1.55f, 0.01f, 0.052f, 0.052f, 0.05f),
            }, 12, 3, Body, capStart: true, capEnd: false);
            for (int side = 0; side < 2; side++)
            {
                float x = side == 0 ? -1f : 1f;
                int ua = 2 + side, fa = 4 + side, th = 6 + side, sh = 8 + side;
                BoneWeight Arm(float3 p) => p.y > 1.36f ? AnimalMesh.Two(ua, 0, (p.y - 1.36f) / 0.12f) : AnimalMesh.Two(ua, fa, (1.17f - p.y) / 0.08f);
                float w = l.Winter ? 0.014f : 0f;
                m.Loft(Part.Leg, new[]
                {
                    new Ring(x * 0.15f * b, 1.42f, 0f, 0.05f + w, 0.055f + w, 0.055f + w), new Ring(x * 0.178f * b, 1.36f, 0f, 0.05f + w, 0.058f + w, 0.056f + w), new Ring(x * 0.19f * b, 1.25f, 0f, 0.045f + w, 0.052f + w, 0.05f + w),
                    new Ring(x * 0.198f * b, 1.13f, 0f, 0.04f + w, 0.043f + w, 0.045f + w), new Ring(x * 0.203f * b, 1.02f, 0.01f, 0.036f + w, 0.042f + w, 0.04f + w), new Ring(x * 0.205f * b, 0.91f, 0.015f, 0.032f + w, 0.034f + w, 0.034f + w),
                }, 8, 2, Arm, 0.05f, side);
                m.Loft(Part.Ear, new[] { new Ring(x * 0.205f * b, 0.92f, 0.015f, 0.024f, 0.036f, 0.03f), new Ring(x * 0.205f * b, 0.86f, 0.022f, 0.022f, 0.043f, 0.036f), new Ring(x * 0.203f * b, 0.80f, 0.03f, 0.016f, 0.03f, 0.03f) }, 6, 2, _ => AnimalMesh.One(fa));   // a hand
                BoneWeight Leg(float3 p) => p.y > 0.80f ? AnimalMesh.Two(th, 0, (p.y - 0.80f) / 0.16f) : AnimalMesh.Two(th, sh, (0.54f - p.y) / 0.1f);
                m.Loft(Part.Leg, new[]
                {
                    new Ring(x * 0.085f * b, 0.90f, -0.005f, 0.085f * b, 0.092f, 0.10f), new Ring(x * 0.092f * b, 0.76f, 0f, 0.078f * b, 0.085f, 0.085f), new Ring(x * 0.095f, 0.62f, 0f, 0.066f, 0.073f, 0.07f), new Ring(x * 0.095f, 0.49f, 0f, 0.056f, 0.062f, 0.058f),
                    new Ring(x * 0.095f, 0.36f, -0.008f, 0.054f, 0.053f, 0.062f), new Ring(x * 0.095f, 0.20f, -0.005f, 0.048f, 0.047f, 0.05f), new Ring(x * 0.095f, 0.085f, 0f, 0.05f, 0.05f, 0.05f),
                }, 9, 2, Leg, 0.04f, 2 + side);
                m.Loft(Part.Hoof, new[] { new Ring(x * 0.095f, 0.05f, -0.075f, 0.03f, 0.03f, 0.05f, 0.7f), new Ring(x * 0.095f, 0.055f, 0f, 0.043f, 0.05f, 0.055f, 0.7f), new Ring(x * 0.098f, 0.04f, 0.10f, 0.047f, 0.035f, 0.04f, 0.7f), new Ring(x * 0.098f, 0.03f, 0.17f, 0.034f, 0.02f, 0.03f, 0.7f) }, 8, 2, _ => AnimalMesh.One(sh));
            }
            // Head, hair, what is on it.
            BoneWeight Head(float3 p) => AnimalMesh.One(1);
            m.Loft(Part.Head, new[]
            {
                new Ring(0f, 1.52f, 0.012f, 0.042f, 0.045f, 0.05f), new Ring(0f, 1.555f, 0.018f, 0.055f, 0.06f, 0.072f), new Ring(0f, 1.60f, 0.012f, 0.068f, 0.08f, 0.085f), new Ring(0f, 1.655f, 0.006f, 0.074f, 0.092f, 0.088f),
                new Ring(0f, 1.71f, 0f, 0.068f, 0.088f, 0.08f), new Ring(0f, 1.748f, -0.004f, 0.045f, 0.058f, 0.052f),
            }, 12, 3, Head);
            m.Tine(1, 0.013f, 0.011f, new float3(0f, 1.655f, 0.09f), new float3(0f, 1.62f, 0.108f));
            m.Eye(1, new float3(0.029f, 1.66f, 0.086f), 0.0085f);
            if (l.LongHair) m.Loft(Part.Tail, new[] { new Ring(0f, 1.70f, -0.075f, 0.05f, 0.03f, 0.03f), new Ring(0f, 1.58f, -0.10f, 0.055f, 0.03f, 0.03f), new Ring(0f, 1.44f, -0.11f, 0.035f, 0.022f, 0.022f) }, 7, 2, Head);
            if (!l.Hat && !l.Helmet) m.Loft(Part.Tail, new[] { new Ring(0f, 1.60f, -0.045f, 0.055f, 0.042f, 0.02f), new Ring(0f, 1.68f, -0.02f, 0.08f, 0.085f, 0.06f), new Ring(0f, 1.735f, 0f, 0.07f, 0.075f, 0.083f), new Ring(0f, 1.766f, 0f, 0.04f, 0.045f, 0.045f) }, 9, 2, Head);
            if (l.Helmet) m.Loft(Part.Horn, new[] { new Ring(0f, 1.695f, -0.004f, 0.088f, 0.112f, 0.115f), new Ring(0f, 1.74f, -0.006f, 0.085f, 0.112f, 0.105f), new Ring(0f, 1.785f, -0.01f, 0.062f, 0.085f, 0.072f), new Ring(0f, 1.80f, -0.012f, 0.03f, 0.045f, 0.035f) }, 10, 2, Head);
            if (l.Hat) m.Loft(Part.Horn, new[] { new Ring(0f, 1.675f, -0.004f, 0.083f, 0.10f, 0.094f), new Ring(0f, 1.73f, -0.006f, 0.08f, 0.097f, 0.088f), new Ring(0f, 1.785f, -0.008f, 0.052f, 0.06f, 0.055f) }, 10, 2, Head);
            if (l.Winter) m.Loft(Part.Mane, new[] { new Ring(0f, 1.465f, 0.004f, 0.085f, 0.075f, 0.075f), new Ring(0f, 1.525f, 0.006f, 0.08f, 0.072f, 0.078f) }, 9, 1, Body);   // a scarf
            if (l.Backpack) m.Loft(Part.Pack, new[] { new Ring(0f, 1.03f, -0.17f - puff, 0.12f, 0.06f, 0.06f, 0.5f), new Ring(0f, 1.18f, -0.19f - puff, 0.14f, 0.085f, 0.08f, 0.5f), new Ring(0f, 1.38f, -0.16f - puff, 0.11f, 0.055f, 0.05f, 0.5f) }, 8, 1, Body);
            // Reflective tape: round the vest, round the shins of those without one.
            if (l.Vest)
                foreach (float y in new[] { 1.06f, 1.21f })
                {
                    float w = (y < 1.1f ? (l.Woman ? 0.142f : 0.155f) : 0.165f) * b + puff + 0.009f, d = (y < 1.1f ? 0.10f : 0.112f) + puff + 0.009f, f = (y < 1.1f ? 0.106f : l.Woman ? 0.13f : 0.118f) + puff + 0.009f;
                    m.Loft(Part.Tape, new[] { new Ring(0f, y, 0f, w, d, f), new Ring(0f, y + 0.05f, 0f, w + 0.002f, d + 0.001f, f) }, 12, 1, Body, capStart: false, capEnd: false);
                }
            var vest = l.VestOwn ? l.Jacket : new Color32(0xd6, 0xe8, 0x2a, 0);
            var s = m.Build((in AnimalMesh.Spot at) =>
            {
                var c = at.Part switch
                {
                    Part.Body => at.P.y > 1.49f ? l.Skin : at.P.y < 0.90f ? l.Trousers : l.Vest && at.P.y > 0.95f ? vest : l.Jacket,
                    Part.Leg => at.Leg >= 2 ? at.P.y > 0.88f ? l.Jacket : l.Trousers : l.Jacket,
                    Part.Ear => l.Winter ? l.Shoes : l.Skin, Part.Hoof => l.Shoes, Part.Eye => new Color32(0x20, 0x1c, 0x1a, 0),
                    Part.Horn => at.U > 0f && at.P.y < 1.67f ? l.Skin : l.Head, Part.Tail => l.Hair, Part.Mane => l.Head, Part.Pack => l.Bag, Part.Tape => new Color32(0xc8, 0xcc, 0xcc, Tape),
                    _ => l.Skin,
                };
                return new AnimalMesh.Coat { C = c };
            });
            return Finish("Person", s.P, s.N, Array.ConvertAll(s.Coat, c => c.C), s.W, s.T, Pivots);
        }

        // ---- the bicycle ----

        sealed class Tubes
        {
            public readonly List<float3> P = new List<float3>(), N = new List<float3>(); public readonly List<Color32> C = new List<Color32>(); public readonly List<BoneWeight> W = new List<BoneWeight>(); public readonly List<int> T = new List<int>();

            /// <summary>A tube through points (closed: a ring, a wheel).</summary>
            public void Add(int bone, Color32 col, float r, int sides, bool closed, params float3[] pts)
            {
                int n = pts.Length, first = P.Count, rows = closed ? n + 1 : n;
                for (int i = 0; i < rows; i++)
                {
                    float3 a = pts[closed ? (i + n - 1) % n : math.max(i - 1, 0)], b = pts[closed ? (i + 1) % n : math.min(i + 1, n - 1)], dir = math.normalizesafe(b - a, new float3(0, 0, 1));
                    float3 ex = math.normalizesafe(math.cross(dir, math.abs(dir.x) > 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0))), ey = math.cross(dir, ex);
                    for (int k = 0; k < sides; k++)
                    {
                        float ang = 2f * math.PI * k / sides; float3 nn = ex * math.cos(ang) + ey * math.sin(ang);
                        P.Add(pts[i % n] + nn * r); N.Add(nn); C.Add(col); W.Add(AnimalMesh.One(bone));
                    }
                }
                for (int i = 0; i + 1 < rows; i++)
                    for (int k = 0; k < sides; k++)
                    {
                        int a = first + i * sides + k, b = first + i * sides + (k + 1) % sides, c = a + sides, d = b + sides;
                        Tri(a, b, d); Tri(a, d, c);
                    }
            }

            public void Tri(int a, int b, int c)
            {
                if (math.dot(math.cross(P[b] - P[a], P[c] - P[a]), N[a] + N[b] + N[c]) < 0f) (b, c) = (c, b);
                T.Add(a); T.Add(b); T.Add(c);
            }

            /// <summary>An ellipsoid: a saddle, a lamp, a hub.</summary>
            public void Blob(int bone, Color32 col, float3 at, float3 r, int around)
            {
                int rows = math.max(3, around / 2), first = P.Count;
                for (int i = 0; i <= rows; i++)
                    for (int k = 0; k < around; k++)
                    {
                        float th = math.PI * i / rows, ph = 2f * math.PI * k / around; var n = new float3(math.sin(th) * math.cos(ph), math.cos(th), math.sin(th) * math.sin(ph));
                        P.Add(at + n * r); N.Add(math.normalize(n / r)); C.Add(col); W.Add(AnimalMesh.One(bone));
                    }
                for (int i = 0; i < rows; i++)
                    for (int k = 0; k < around; k++)
                    {
                        int a = first + i * around + k, b = first + i * around + (k + 1) % around;
                        if (i > 0) Tri(a, b, b + around); if (i < rows - 1) Tri(a, b + around, a + around);
                    }
            }
        }

        public static Mesh BuildBike(Color32 paint, int lod)
        {
            var t = new Tubes();
            bool near = lod == 0;
            Color32 black = new Color32(0x1c, 0x1d, 0x1f, 0), steel = new Color32(0x9a, 0x9d, 0xa0, 0);
            int sides = near ? 6 : 3;
            float3 head0 = new float3(0f, 0.86f, 0.36f), head1 = new float3(0f, 0.74f, 0.41f), seatTop = new float3(0f, 0.78f, -0.17f);
            t.Add(0, paint, 0.017f, sides, false, seatTop, head0); t.Add(0, paint, 0.02f, sides, false, Crank, head1); t.Add(0, paint, 0.016f, sides, false, Crank, seatTop); t.Add(0, paint, 0.018f, sides, false, head0, head1);
            t.Add(0, steel, 0.013f, sides, false, seatTop, Seat - new float3(0f, 0.03f, 0f)); t.Add(0, steel, 0.013f, sides, false, head0, new float3(0f, 1.0f, 0.34f));
            for (int s = -1; s <= 1; s += 2)
            {
                var x = new float3(0.055f * s, 0f, 0f);
                t.Add(0, paint, 0.010f, sides, false, seatTop, Rear + x); t.Add(0, paint, 0.010f, sides, false, Crank, Rear + x); t.Add(0, paint, 0.012f, sides, false, head1, Front + x);
                t.Add(0, black, 0.014f, sides, false, new float3(0f, 1.0f, 0.34f), new float3(0.15f * s, 1.03f, 0.36f), new float3(0.29f * s, Grip.y, 0.33f));
                t.Add(3, steel, 0.011f, sides, false, Crank + new float3(0.07f * s, 0f, 0f), Crank + new float3(0.08f * s, -s * CrankR, 0f));
                t.Blob(3, black, Crank + new float3(0.125f * s, -s * CrankR, 0f), new float3(0.045f, 0.012f, 0.045f), near ? 6 : 4);
            }
            t.Blob(0, black, Seat + new float3(0f, -0.01f, 0f), new float3(0.075f, 0.03f, 0.13f), near ? 10 : 5);
            for (int w = 1; w <= 2; w++)
            {
                var c = BikePivots[w]; int seg = near ? 24 : 12;
                var rim = new float3[seg]; var inner = new float3[seg];
                for (int i = 0; i < seg; i++) { float a = 2f * math.PI * i / seg; var d = new float3(0f, math.sin(a), math.cos(a)); rim[i] = c + d * (WheelR - 0.018f); inner[i] = c + d * (WheelR - 0.04f); }
                t.Add(w, black, 0.018f, near ? 6 : 3, true, rim);
                if (near) t.Add(w, steel, 0.008f, 4, true, inner);
                t.Add(w, steel, 0.018f, sides, false, c - new float3(0.04f, 0f, 0f), c + new float3(0.04f, 0f, 0f));
                if (near) for (int i = 0; i < 12; i++) t.Add(w, steel, 0.0022f, 3, false, c + new float3(i % 2 == 0 ? 0.02f : -0.02f, 0f, 0f), inner[i * 2]);
                // The reflector in the spokes.
                t.Blob(w, new Color32(0xe8, 0xa0, 0x30, Tape), c + new float3(0f, 0.2f, 0f), new float3(0.012f, 0.03f, 0.05f), 5);
                // Mudguard.
                var guard = new float3[near ? 7 : 4];
                for (int i = 0; i < guard.Length; i++) { float a = math.lerp(w == 1 ? 0.55f : 0.35f, w == 1 ? 2.3f : 2.9f, (float)i / (guard.Length - 1)); guard[i] = c + new float3(0f, math.sin(a), math.cos(a)) * (WheelR + 0.022f); }
                t.Add(0, black, 0.011f, sides, false, guard);
            }
            t.Blob(3, steel, Crank + new float3(0.045f, 0f, 0f), new float3(0.006f, 0.09f, 0.09f), near ? 12 : 6);
            t.Blob(0, new Color32(0xff, 0xf4, 0xdc, Lamp), new float3(0f, 0.90f, 0.395f), new float3(0.03f, 0.03f, 0.025f), 6);
            t.Blob(0, new Color32(0xff, 0x18, 0x10, Lamp), new float3(0f, 0.50f, -0.815f), new float3(0.028f, 0.028f, 0.02f), 6);   // on the rear mudguard
            return Finish("Bicycle", t.P.ToArray(), t.N.ToArray(), t.C.ToArray(), t.W.ToArray(), t.T.ToArray(), BikePivots);
        }

        static Mesh Finish(string name, float3[] p, float3[] n, Color32[] c, BoneWeight[] w, int[] t, float3[] pivots)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(Array.ConvertAll(p, x => (Vector3)x)); mesh.SetNormals(Array.ConvertAll(n, x => (Vector3)x)); mesh.SetColors(c);
            mesh.SetTriangles(t, 0);
            mesh.boneWeights = w;
            mesh.bindposes = Array.ConvertAll(pivots, x => Matrix4x4.Translate(-(Vector3)x));
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
