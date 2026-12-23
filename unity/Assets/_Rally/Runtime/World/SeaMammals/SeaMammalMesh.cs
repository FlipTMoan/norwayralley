using System;
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// The sea mammals built in code for Rally/Boats (vertex colour, flat or smooth normals, both sides drawn): 1 m long along +z (scaled to the
    /// animal), y up, the middle at the origin. A body turned round its long axis, 200–400 triangles near and about 80 far; the flukes on their stock;
    /// seals with the head up and lying; the blow and the splash as flecks. Colours as seen (sRGB), turned linear for the shader.
    /// </summary>
    public static class SeaMammalMesh
    {
        static Color Lin(float r, float g, float b) => new Color(math.pow(r / 255f, 2.2f), math.pow(g / 255f, 2.2f), math.pow(b / 255f, 2.2f));
        static readonly Color Black = Lin(26, 28, 32), Ink = Lin(38, 41, 47), Slate = Lin(62, 68, 76), Grey = Lin(98, 104, 110), Pale = Lin(150, 154, 156), White = Lin(232, 234, 232), Brown = Lin(82, 76, 70), Foam = Lin(236, 242, 245), Mist = Lin(222, 230, 236);

        sealed class B
        {
            readonly List<Vector3> pos = new List<Vector3>(), nor = new List<Vector3>();
            readonly List<Color> col = new List<Color>();
            readonly List<int> idx = new List<int>();

            /// <summary>A body through stations (z, half height, half width, the axis' height), coloured by (z, up −1..1).</summary>
            public void Body(float4[] st, int around, Func<float, float, Color> colour, Func<float3, float3> bend = null)
            {
                int first = pos.Count, n = st.Length;
                float3 P(int i, int k) { float a = 2f * math.PI * k / around; var p = new float3(math.sin(a) * st[i].z, st[i].w + math.cos(a) * st[i].y, st[i].x); return bend != null ? bend(p) : p; }
                for (int i = 0; i < n; i++)
                    for (int k = 0; k < around; k++)
                    {
                        float a = 2f * math.PI * k / around;
                        int i0 = math.max(0, i - 1), i1 = math.min(n - 1, i + 1);
                        var along = P(i1, k) - P(i0, k); var across = P(i, (k + 1) % around) - P(i, (k + around - 1) % around);
                        var m = math.cross(along, across);
                        var c = 0.5f * (P(i, 0) + P(i, around / 2));
                        if (math.dot(m, P(i, k) - c) < 0f) m = -m;
                        pos.Add(P(i, k)); nor.Add(math.normalizesafe(m, new float3(0, math.cos(a), 0))); col.Add(colour(st[i].x, math.cos(a)));
                    }
                for (int i = 0; i + 1 < n; i++)
                    for (int k = 0; k < around; k++)
                    {
                        int a = first + i * around + k, b = first + i * around + (k + 1) % around, c = a + around, d = b + around;
                        idx.Add(a); idx.Add(b); idx.Add(c); idx.Add(b); idx.Add(d); idx.Add(c);
                    }
            }

            public void Tri(float3 a, float3 b, float3 c, Color k, float3 up = default)
            {
                var m = math.cross(b - a, c - a);
                if (math.lengthsq(up) > 0f && math.dot(m, up) < 0f) { (b, c) = (c, b); m = -m; }
                foreach (var p in new[] { a, b, c }) { idx.Add(pos.Count); pos.Add(p); nor.Add(math.normalizesafe(m, new float3(0, 1, 0))); col.Add(k); }
            }
            public void Quad(float3 a, float3 b, float3 c, float3 d, Color k, float3 up = default) { Tri(a, b, c, k, up); Tri(a, c, d, k, up); }

            /// <summary>A back fin: base from z0 (front) to z1, its tip at (zt, height over the base), hooked by <paramref name="hook"/>.</summary>
            public void Fin(float z0, float z1, float y, float zt, float height, float hook, Color k)
            {
                float3 a = new float3(0, y - 0.02f, z0), b = new float3(0, y - 0.02f, z1), t = new float3(0, y + height, zt), m = new float3(0, y + height * 0.55f, math.lerp(z0, zt, 0.62f)), r = new float3(0, y + height * 0.45f, math.lerp(z1, zt, 0.45f) + hook);
                Quad(a, m, r, b, k, new float3(1, 0, 0)); Tri(m, t, r, k, new float3(1, 0, 0));
            }

            /// <summary>
            /// A fleck of mist or spray: a small closed solid with every normal up. Its far sides are never seen, so the shader never turns a normal round:
            /// loose triangles were black from the shaded side (web pictures 2026-12-23).
            /// </summary>
            public void Fleck(float3 c, float size, float3 u, Color k)
            {
                float3 w = math.normalize(math.cross(u, math.abs(u.y) < 0.9f ? new float3(0, 1, 0) : new float3(1, 0, 0))), v = math.cross(u, w);
                var p = new float3[4]; p[0] = c + u * size;
                for (int i = 0; i < 3; i++) { math.sincos(2.0944f * i, out float s, out float t); p[i + 1] = c - u * size / 3f + (w * t + v * s) * (0.94f * size); }
                for (int f = 0; f < 4; f++)
                {
                    float3 a = p[(f + 1) % 4], b = p[(f + 2) % 4], d = p[(f + 3) % 4];
                    if (math.dot(math.cross(b - a, d - a), a - c) < 0f) (b, d) = (d, b);   // the front looks outwards
                    foreach (var q in new[] { a, b, d }) { idx.Add(pos.Count); pos.Add(q); nor.Add(Vector3.up); col.Add(k); }
                }
            }

            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt16 };
                mesh.SetVertices(pos); mesh.SetNormals(nor); mesh.SetColors(col); mesh.SetTriangles(idx, 0);
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // From the nose to the tail's root: z, half height, half width, the axis' height.
        static readonly float4[] Dolphin = { F(.5f, .012f, .010f, -.02f), F(.455f, .035f, .032f, -.015f), F(.40f, .062f, .056f, -.005f), F(.30f, .088f, .078f, 0), F(.17f, .104f, .090f, 0), F(.02f, .108f, .090f, 0), F(-.12f, .092f, .072f, .002f), F(-.25f, .066f, .046f, .008f), F(-.36f, .040f, .023f, .014f), F(-.44f, .022f, .012f, .016f) };
        static readonly float4[] Orca = { F(.5f, .020f, .020f, -.01f), F(.47f, .050f, .046f, -.008f), F(.41f, .082f, .076f, 0), F(.30f, .108f, .102f, 0), F(.15f, .122f, .116f, 0), F(0, .120f, .112f, 0), F(-.14f, .098f, .084f, .004f), F(-.27f, .066f, .050f, .010f), F(-.38f, .038f, .024f, .015f), F(-.45f, .022f, .013f, .016f) };
        static readonly float4[] Pilot = { F(.5f, .050f, .040f, .012f), F(.485f, .074f, .062f, .008f), F(.44f, .094f, .082f, .002f), F(.32f, .104f, .094f, 0), F(.16f, .108f, .096f, 0), F(0, .100f, .086f, 0), F(-.14f, .080f, .062f, .006f), F(-.28f, .052f, .036f, .012f), F(-.39f, .030f, .018f, .016f), F(-.45f, .020f, .012f, .016f) };
        static readonly float4[] Rorqual = { F(.5f, .010f, .014f, -.012f), F(.44f, .032f, .040f, -.010f), F(.34f, .056f, .062f, -.006f), F(.20f, .076f, .078f, -.004f), F(.05f, .082f, .080f, 0), F(-.10f, .074f, .066f, .002f), F(-.24f, .054f, .044f, .008f), F(-.36f, .032f, .022f, .013f), F(-.45f, .016f, .011f, .014f) };
        static readonly float4[] Humpback = { F(.5f, .014f, .020f, -.014f), F(.44f, .046f, .052f, -.012f), F(.34f, .084f, .088f, -.008f), F(.20f, .112f, .110f, -.004f), F(.05f, .118f, .108f, 0), F(-.10f, .098f, .084f, .004f), F(-.24f, .066f, .052f, .010f), F(-.36f, .038f, .026f, .015f), F(-.45f, .020f, .014f, .016f) };
        static readonly float4[] Sperm = { F(.5f, .070f, .050f, .012f), F(.485f, .088f, .064f, .010f), F(.36f, .104f, .084f, .004f), F(.20f, .108f, .096f, 0), F(.04f, .104f, .094f, 0), F(-.12f, .086f, .074f, .004f), F(-.26f, .058f, .046f, .012f), F(-.38f, .034f, .023f, .016f), F(-.45f, .020f, .013f, .016f) };
        static readonly float4[] SealSt = { F(.5f, .018f, .020f, -.012f), F(.47f, .042f, .042f, -.004f), F(.42f, .062f, .060f, .002f), F(.35f, .062f, .062f, 0), F(.28f, .072f, .078f, -.006f), F(.12f, .120f, .130f, 0), F(-.06f, .126f, .134f, 0), F(-.24f, .090f, .094f, -.012f), F(-.38f, .044f, .046f, -.030f), F(-.46f, .018f, .030f, -.036f) };
        static float4 F(float z, float h, float w, float y) => new float4(z, h, w, y);

        static float4[] Stations(SeaMammal k) => k switch
        {
            SeaMammal.KillerWhale => Orca, SeaMammal.PilotWhale => Pilot, SeaMammal.Humpback => Humpback, SeaMammal.SpermWhale => Sperm,
            SeaMammal.Minke or SeaMammal.FinWhale => Rorqual, _ => Dolphin,
        };

        /// <summary>Every other station, the ends kept: the far mesh.</summary>
        static float4[] Coarse(float4[] s) { var l = new List<float4>(); for (int i = 0; i < s.Length; i++) if (i % 2 == 0 || i == s.Length - 1) l.Add(s[i]); return l.ToArray(); }

        static Color Skin(SeaMammal k, float z, float up) => k switch
        {
            SeaMammal.KillerWhale => up < -0.75f || (up < -0.3f && z < 0.0f && z > -0.27f) || (up < -0.45f && z > 0.34f) ? White : up > 0.75f && z < -0.05f && z > -0.2f ? Grey : Black,
            SeaMammal.Humpback => up < -0.7f ? Pale : Ink,
            SeaMammal.Minke => up < -0.35f ? White : up < 0.1f ? Slate : Ink,
            SeaMammal.SpermWhale => up < -0.7f ? Grey : Brown,
            SeaMammal.FinWhale => up < -0.35f ? White : up < 0.2f ? Grey : Slate,
            SeaMammal.PilotWhale => up < -0.8f ? Slate : Black,
            SeaMammal.Porpoise => up < -0.4f ? White : up < 0.25f ? Grey : Ink,
            _ => up < -0.5f ? White : up > 0.7f && z < -0.1f ? Pale : up < 0.45f && up > -0.2f && z < 0.25f ? Pale : Ink,   // the dolphin's white band and pale saddle
        };

        /// <summary>The whole animal of a whale species; <paramref name="bull"/>: the killer whale's tall fin. <paramref name="far"/>: about 80 triangles.</summary>
        public static Mesh Body(SeaMammal k, bool bull, bool far)
        {
            var b = new B();
            var st = Stations(k);
            b.Body(far ? Coarse(st) : st, far ? 6 : 12, (z, up) => Skin(k, z, up));
            float3 up3 = new float3(0, 1, 0);
            void Flippers(float z, float y, float x, float span, float back, float chord, Color c)
            {
                foreach (float s in new[] { 1f, -1f })
                    b.Quad(new float3(s * x, y, z), new float3(s * (x + span), y - span * 0.35f, z - back), new float3(s * (x + span * 0.93f), y - span * 0.35f, z - back - chord * 0.6f), new float3(s * x, y, z - chord), c, up3);
            }
            void Flukes(float half, Color c)
            {
                foreach (float s in new[] { 1f, -1f })
                { b.Tri(new float3(0, .016f, -.42f), new float3(s * half, .016f, -.5f), new float3(0, .016f, -.485f), c, up3); }
            }
            switch (k)
            {
                case SeaMammal.KillerWhale:
                    b.Fin(.075f, -.055f, .118f, bull ? -.045f : -.075f, bull ? .235f : .125f, bull ? 0f : .02f, Black);
                    Flippers(.27f, -.05f, .085f, .15f, .06f, .10f, Black); Flukes(.15f, Black);
                    if (!far) foreach (float s in new[] { 1f, -1f })   // the white patch behind the eye
                            b.Quad(new float3(s * .083f, .042f, .405f), new float3(s * .096f, .058f, .37f), new float3(s * .106f, .048f, .325f), new float3(s * .098f, .024f, .355f), White, new float3(s, 0, 0));
                    break;
                case SeaMammal.Humpback:
                    b.Fin(-.09f, -.20f, .100f, -.17f, .035f, .005f, Ink);
                    Flippers(.26f, -.05f, .085f, .27f, .12f, .085f, Pale); Flukes(.17f, Ink);
                    break;
                case SeaMammal.Minke:
                    b.Fin(-.09f, -.19f, .072f, -.185f, .052f, .02f, Ink); Flippers(.24f, -.03f, .062f, .10f, .06f, .05f, White); Flukes(.13f, Ink);
                    break;
                case SeaMammal.FinWhale:
                    b.Fin(-.17f, -.25f, .062f, -.255f, .032f, .018f, Slate); Flippers(.25f, -.03f, .062f, .08f, .06f, .035f, Slate); Flukes(.12f, Slate);
                    break;
                case SeaMammal.SpermWhale:
                    b.Fin(-.06f, -.20f, .088f, -.14f, .026f, 0f, Brown); Flippers(.22f, -.05f, .078f, .07f, .05f, .07f, Brown); Flukes(.15f, Brown);
                    break;
                case SeaMammal.PilotWhale:
                    b.Fin(.16f, .00f, .100f, .005f, .075f, .025f, Black); Flippers(.28f, -.05f, .08f, .15f, .13f, .06f, Black); Flukes(.12f, Black);
                    break;
                case SeaMammal.Porpoise:
                    b.Fin(.04f, -.09f, .104f, -.055f, .075f, .005f, Ink); Flippers(.24f, -.05f, .068f, .09f, .06f, .06f, Ink); Flukes(.12f, Ink);
                    break;
                default:
                    b.Fin(.04f, -.07f, .104f, -.09f, .115f, .03f, Ink); Flippers(.26f, -.05f, .07f, .12f, .09f, .06f, Ink); Flukes(.12f, Ink);
                    break;
            }
            return b.Finish(k + (bull ? "Bull" : "") + (far ? "Far" : ""));
        }

        /// <summary>Raised flukes on their stock, 1 m the whale's length: the notch at the origin's top, the stock down along −y, seen from behind the whale (+z).</summary>
        public static Mesh Fluke(SeaMammal k)
        {
            var b = new B();
            var c = k == SeaMammal.SpermWhale ? Brown : Ink;
            var st = new[] { F(0f, .012f, .012f, 0), F(-.06f, .020f, .014f, 0), F(-.14f, .034f, .024f, 0), F(-.26f, .056f, .044f, 0) };
            b.Body(st, 8, (z, up) => c, p => new float3(p.x, p.z, p.y));   // the axis stood on end
            float half = k == SeaMammal.SpermWhale ? .135f : .165f;
            foreach (float s in new[] { 1f, -1f })
            {
                float3 root = new float3(0, -.035f, .004f), lead = new float3(s * half * .55f, .028f, .006f), tip = new float3(s * half, .036f, -.004f), trail = new float3(s * half * .5f, .052f, 0f), notch = new float3(0, .022f, 0f);
                if (k == SeaMammal.SpermWhale) { tip.y = .02f; trail.y = .036f; }
                b.Quad(root, lead, trail, notch, c, new float3(0, 0, 1)); b.Tri(lead, tip, trail, c, new float3(0, 0, 1));
                if (k == SeaMammal.Humpback)   // the white under the flukes, on the side away from the swimmer's back
                    b.Quad(new float3(s * .02f, .002f, -.006f), new float3(s * half * .55f, .030f, -.004f), new float3(s * half * .8f, .037f, -.007f), new float3(s * half * .4f, .044f, -.005f), White, new float3(0, 0, -1));
            }
            return b.Finish(k + "Fluke");
        }

        /// <summary>A seal; <paramref name="lying"/>: on its belly with the head and tail lifted, the lowest point at y = 0.</summary>
        public static Mesh Seal(SeaMammal k, bool lying, bool headUp)
        {
            var b = new B();
            bool grey = k == SeaMammal.GreySeal;
            Color back = grey ? Slate : Lin(112, 106, 96), belly = grey ? Pale : Lin(172, 164, 150), spot = grey ? Black : Lin(66, 60, 54);
            float3 Bend(float3 p)
            {
                float f = math.max(0f, p.z - 0.12f), r = math.max(0f, -0.2f - p.z);
                p.y += (headUp ? 1.05f : 0.35f) * f * f * 1.6f + 0.9f * r * r;
                p.y = math.max(p.y + 0.115f, 0f);
                return p;
            }
            b.Body(SealSt, 10, (z, up) => up < -0.3f ? belly : math.frac(z * 7.3f + up * 2.7f) < 0.25f ? spot : back, lying ? Bend : (Func<float3, float3>)null);
            foreach (float s in new[] { 1f, -1f })
            {
                float y = lying ? 0.05f : -0.05f;
                b.Quad(new float3(s * .10f, y, .20f), new float3(s * .20f, y - .04f, .13f), new float3(s * .19f, y - .04f, .08f), new float3(s * .11f, y, .12f), spot, new float3(0, 1, 0));
                float3 tail = new float3(0, -.036f, -.45f); if (lying) tail = Bend(tail);
                b.Tri(tail, tail + new float3(s * .07f, .01f, -.07f), tail + new float3(s * .01f, 0, -.09f), spot, new float3(0, 1, 0));
                float3 eye = new float3(s * .046f, .030f, .455f), e1 = eye + new float3(s * .004f, .012f, -.008f), e2 = eye + new float3(s * .006f, -.006f, -.018f);
                if (lying) { eye = Bend(eye); e1 = Bend(e1); e2 = Bend(e2); }
                b.Tri(eye, e1, e2, Black, new float3(s, 0, 0));
            }
            return b.Finish(k + (lying ? headUp ? "Up" : "Lying" : "Head"));
        }

        static float R(int i, float k) => math.frac(math.sin(i * 12.9898f + k * 78.233f) * 43758.547f);

        /// <summary>The blow: flecks of mist in a column 1 m high that widens upwards, its foot at the origin.</summary>
        public static Mesh Blow()
        {
            var b = new B();
            for (int i = 0; i < 90; i++)
            {
                float y = math.sqrt(R(i, 1)), a = 6.283f * R(i, 2), r = (0.03f + 0.17f * y) * math.sqrt(R(i, 3)), s = 0.018f + 0.026f * R(i, 4);
                var c = new float3(r * math.cos(a), y, r * math.sin(a));
                b.Fleck(c, s, math.normalize(new float3(R(i, 5) - .5f, R(i, 6) - .5f, R(i, 7) - .5f)), Mist);
            }
            return b.Finish("SeaBlow");
        }

        /// <summary>White water: flat flecks in a ring 1 m in radius just over the surface, a few thrown up to 1 m.</summary>
        public static Mesh Splash()
        {
            var b = new B();
            for (int i = 0; i < 60; i++)
            {
                float a = 6.283f * R(i, 2), r = 0.45f + 0.55f * math.sqrt(R(i, 3)), s = 0.05f + 0.07f * R(i, 4);
                bool up = i % 3 == 0;
                var c = new float3(r * math.cos(a) * (up ? .75f : 1f), up ? 0.15f + 0.85f * R(i, 1) * R(i, 1) : 0.03f, r * math.sin(a) * (up ? .75f : 1f));
                if (up) { b.Fleck(c, s * .6f, math.normalize(new float3(R(i, 5) - .5f, R(i, 6) - .5f, R(i, 7) - .5f)), Foam); continue; }
                float t = 6.283f * R(i, 8);
                float3 u = new float3(math.cos(t), 0, math.sin(t)), w = new float3(-u.z, 0, u.x);
                b.Tri(c + u * s * 1.6f, c - u * s + w * s, c - u * s - w * s, Foam, new float3(0, 1, 0));
            }
            return b.Finish("SeaSplash");
        }

        public static int Triangles(Mesh m) => (int)m.GetIndexCount(0) / 3;
    }
}
