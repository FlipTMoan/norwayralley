using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>What a triangle's TEXCOORD0.x says (Rally/Train): paint, a window with the light on inside at night, dark glass, the white or red lamps of a front.</summary>
    public static class TrainChannel { public const float Paint = 0, Window = 1, Glass = 2, Head = 3, Tail = 4, Sign = 5; }

    /// <summary>
    /// The cars of <see cref="TrainSets"/> built in code (owner 2026-12-26, tasks/plan_20261226_trains.md): a body of lengthwise rows with its paint in the vertices, the type's
    /// front lofted from a few stations, black window bands, doors, bogies, gangways, pantograph and roof gear. Metres, the car's middle at z = 0, its front at +z, y 0 the top
    /// of the rails. Two levels: near, and far (the body, its band and front). No logo, no lettering. Vertex colours are sRGB (the shader takes them to linear).
    /// </summary>
    public static class TrainMesh
    {
        public const int Near = 0, Far = 1;
        const float W = 1.46f, H = 4.2f;

        // ---- paint --------------------------------------------------------------------------------------------------------------------

        static Color32 C(int r, int g, int b) => new Color32((byte)r, (byte)g, (byte)b, 40);
        static readonly Color32 Band = new Color32(16, 18, 20, 220), Glass = new Color32(26, 31, 36, 255), Under = new Color32(38, 38, 38, 0), Wheel = new Color32(58, 52, 47, 0), Gang = new Color32(28, 28, 30, 0),
            Gear = new Color32(74, 77, 80, 0), White = C(228, 230, 230), HeadLens = new Color32(235, 235, 225, 200), TailLens = new Color32(130, 8, 8, 200);

        /// <summary>One livery: the body by rows (skirt, below the windows, the window band, above it), the roof, the front, the doors.</summary>
        struct Look { public Color32 Skirt, Lower, Band, Upper, Roof, Nose, Door, Plough; public bool OwnWindows; }

        static Look LookOf(TrainPaint p)
        {
            Look All(Color32 c, Color32 roof) => new Look { Skirt = c, Lower = c, Band = Band, Upper = c, Roof = roof, Nose = c, Door = c, Plough = Under };
            Color32 grey = new Color32(92, 95, 98, 10), dark = new Color32(52, 55, 58, 10);
            Look l;
            switch (p)
            {
                case TrainPaint.VyGreen: l = All(C(49, 108, 113), dark); l.Door = C(40, 92, 97); return l;
                case TrainPaint.NsbRed: l = All(C(196, 199, 202), grey); l.Nose = C(196, 30, 42); l.Door = C(196, 30, 42); l.Skirt = C(110, 113, 117); return l;
                case TrainPaint.Red69: l = All(C(178, 28, 36), grey); l.Upper = C(188, 189, 187); l.Nose = C(186, 187, 185); l.Door = C(232, 150, 30); return l;
                case TrainPaint.Red70: l = All(C(168, 172, 176), grey); l.Skirt = l.Lower = C(214, 48, 50); l.Nose = C(66, 68, 72); l.Door = C(196, 40, 44); l.Plough = C(232, 190, 40); return l;
                case TrainPaint.Silver72: l = All(C(160, 172, 185), grey); l.Door = C(214, 72, 40); return l;
                case TrainPaint.VyCoach: l = All(C(172, 30, 40), grey); l.Band = l.Lower; l.OwnWindows = true; return l;
                case TrainPaint.VyLoco: l = All(C(172, 30, 40), grey); l.Band = l.Lower; l.Skirt = C(88, 90, 94); return l;
                case TrainPaint.FlamCoach: l = All(C(20, 42, 36), new Color32(168, 172, 170, 10)); l.Band = l.Lower; l.OwnWindows = true; return l;
                case TrainPaint.FlamLoco: case TrainPaint.SjLoco: l = All(C(152, 157, 162), grey); l.Band = l.Lower; l.Skirt = C(96, 99, 103); return l;
                case TrainPaint.Airport71: l = All(C(172, 176, 180), grey); return l;
                case TrainPaint.Airport78: l = All(C(66, 69, 80), dark); return l;
                case TrainPaint.SjFlirt: l = All(C(37, 99, 172), dark); return l;
                case TrainPaint.SjBlue73: l = All(C(27, 50, 98), dark); l.Door = C(38, 72, 132); return l;
                case TrainPaint.SjWhite73: l = All(C(212, 216, 220), grey); l.Door = C(168, 174, 180); return l;
                case TrainPaint.SjDiesel: l = All(C(206, 209, 212), grey); l.Upper = Band; l.Nose = C(37, 99, 172); l.Door = C(37, 99, 172); return l;
                case TrainPaint.SjCoach: l = All(C(27, 46, 88), dark); l.Band = l.Lower; l.OwnWindows = true; return l;
                case TrainPaint.SjDi4: l = All(C(126, 60, 53), grey); l.Band = l.Lower; l.Skirt = C(84, 44, 40); l.Plough = C(226, 184, 44); return l;
                case TrainPaint.SjDi4Coach: l = All(C(196, 199, 202), grey); l.Door = C(150, 154, 158); return l;
                case TrainPaint.GoSignatur: l = All(C(30, 47, 84), dark); l.Nose = C(58, 79, 113); l.Door = C(58, 79, 113); return l;
                case TrainPaint.Go69: l = All(C(24, 35, 64), dark); l.Door = C(58, 79, 113); return l;
                case TrainPaint.Go72: l = All(C(30, 47, 84), dark); l.Door = C(90, 135, 191); return l;
                default: l = All(C(30, 47, 84), dark); l.Upper = White; l.Band = l.Lower; l.OwnWindows = p == TrainPaint.GoCoach; return l;   // GoCoach, GoLoco: a white roof edge
            }
        }

        /// <summary>The paint of this set changes along it (its cars are not alike).</summary>
        static bool Along(TrainPaint p) => p == TrainPaint.VyGreen || p == TrainPaint.SjFlirt;

        /// <summary>A row's colour <paramref name="end"/> m from the nearer end of the set.</summary>
        static Color32 Row(TrainPaint p, in Look l, int row, float end)
        {
            var c = row == 0 ? l.Skirt : row == 1 ? l.Lower : row == 2 ? l.Band : l.Upper;
            if (row == 2 && l.Band.Equals(Band)) return c;
            if (p == TrainPaint.VyGreen) return Color32.Lerp(c, C(46, 51, 55), math.smoothstep(12f, 40f, end));   // teal at the ends, charcoal in the middle
            if (p == TrainPaint.SjFlirt) return end < 17.5f - row * 0.9f ? c : C(48, 51, 58);
            return c;
        }

        // ---- geometry -----------------------------------------------------------------------------------------------------------------

        sealed class Buf
        {
            public readonly List<Vector3> P = new List<Vector3>(4000), N = new List<Vector3>(4000); public readonly List<Color32> C = new List<Color32>(4000); public readonly List<Vector2> U = new List<Vector2>(4000); public readonly List<int> I = new List<int>(8000);
            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 outward, Color32 ca, Color32 cb, Color32 cc, Color32 cd, float channel = 0)
            {
                float3 n = math.normalizesafe(math.cross(b - a, c - a)); if (math.lengthsq(n) < 0.5f) n = math.normalizesafe(math.cross(c - a, d - a), math.normalizesafe(outward, new float3(0, 1, 0)));
                if (math.dot(n, outward) < 0) { (b, d) = (d, b); (cb, cd) = (cd, cb); n = -n; }
                int k = P.Count; V(a, n, ca, channel); V(b, n, cb, channel); V(c, n, cc, channel); V(d, n, cd, channel);
                I.Add(k); I.Add(k + 1); I.Add(k + 2); I.Add(k); I.Add(k + 2); I.Add(k + 3);
            }
            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 outward, Color32 col, float channel = 0) => Quad(a, b, c, d, outward, col, col, col, col, channel);
            /// <summary>Rounds the body: corners at one place whose faces turn less than ~40 degrees share a normal.</summary>
            public void Smooth()
            {
                var at = new Dictionary<int3, List<int>>(); var n = new Vector3[N.Count];
                for (int i = 0; i < P.Count; i++) { var k = (int3)math.round((float3)P[i] * 200f); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<int>(6); l.Add(i); }
                foreach (var l in at.Values) foreach (int i in l) { var s = Vector3.zero; foreach (int j in l) if (Vector3.Dot(N[i], N[j]) > 0.76f) s += N[j]; n[i] = s.normalized; }
                N.Clear(); N.AddRange(n);
            }
            void V(float3 p, float3 n, Color32 c, float channel) { P.Add(p); N.Add(n); C.Add(c); U.Add(new Vector2(channel, 0)); }
            public void Box(float3 lo, float3 hi, Color32 c, bool bottom = false)
            {
                float3 P3(int x, int y, int z) => new float3(x > 0 ? hi.x : lo.x, y > 0 ? hi.y : lo.y, z > 0 ? hi.z : lo.z);
                Quad(P3(0, 0, 1), P3(1, 0, 1), P3(1, 1, 1), P3(0, 1, 1), new float3(0, 0, 1), c); Quad(P3(0, 0, 0), P3(1, 0, 0), P3(1, 1, 0), P3(0, 1, 0), new float3(0, 0, -1), c);
                Quad(P3(1, 0, 0), P3(1, 0, 1), P3(1, 1, 1), P3(1, 1, 0), new float3(1, 0, 0), c); Quad(P3(0, 0, 0), P3(0, 0, 1), P3(0, 1, 1), P3(0, 1, 0), new float3(-1, 0, 0), c);
                Quad(P3(0, 1, 0), P3(1, 1, 0), P3(1, 1, 1), P3(0, 1, 1), new float3(0, 1, 0), c);
                if (bottom) Quad(P3(0, 0, 0), P3(1, 0, 0), P3(1, 0, 1), P3(0, 0, 1), new float3(0, -1, 0), c);
            }
        }

        /// <summary>The cross section, sill to roof middle (x, y): rows 0 skirt, 1 lower, 2 window band, 3 above it, 4 and 5 roof.</summary>
        static readonly float2[] Section = { new float2(1.36f, 0.42f), new float2(W, 1.02f), new float2(W, 2.0f), new float2(1.45f, 3.0f), new float2(1.38f, 3.5f), new float2(1.02f, 3.98f), new float2(0f, H) };

        /// <summary>A front's stations from its base: share of its length, share of the width, height of the roof line, height of the sill.</summary>
        struct Front { public float Length; public float4[] At; public float GlassFrom, GlassTo; public bool Upright; }

        static Front FrontOf(TrainNose n)
        {
            float4 S(float t, float w, float top, float sill) => new float4(t, w, top, sill);
            switch (n)
            {
                case TrainNose.Flirt: return new Front { Length = 2.7f, GlassFrom = 0.16f, GlassTo = 0.7f, At = new[] { S(0, 1, H, 0.42f), S(0.18f, 0.99f, 4.05f, 0.42f), S(0.45f, 0.95f, 3.45f, 0.42f), S(0.7f, 0.88f, 2.55f, 0.42f), S(0.88f, 0.78f, 1.85f, 0.42f), S(1, 0.64f, 1.35f, 0.5f) } };
                case TrainNose.Signatur: return new Front { Length = 4.4f, GlassFrom = 0.2f, GlassTo = 0.58f, At = new[] { S(0, 1, H, 0.42f), S(0.2f, 0.98f, 3.95f, 0.42f), S(0.4f, 0.93f, 3.35f, 0.42f), S(0.58f, 0.86f, 2.6f, 0.42f), S(0.8f, 0.72f, 1.95f, 0.42f), S(0.94f, 0.55f, 1.5f, 0.45f), S(1, 0.4f, 1.2f, 0.55f) } };
                case TrainNose.Oaris: return new Front { Length = 4.8f, GlassFrom = 0.24f, GlassTo = 0.6f, At = new[] { S(0, 1, H, 0.42f), S(0.22f, 0.97f, 3.9f, 0.42f), S(0.42f, 0.91f, 3.2f, 0.42f), S(0.62f, 0.81f, 2.4f, 0.42f), S(0.82f, 0.65f, 1.75f, 0.42f), S(0.95f, 0.45f, 1.3f, 0.48f), S(1, 0.3f, 1.05f, 0.58f) } };
                case TrainNose.Talent: return new Front { Length = 2.5f, GlassFrom = 0.14f, GlassTo = 0.72f, At = new[] { S(0, 1, 4.05f, 0.42f), S(0.2f, 0.98f, 3.85f, 0.42f), S(0.5f, 0.91f, 3.1f, 0.42f), S(0.74f, 0.82f, 2.25f, 0.42f), S(0.9f, 0.72f, 1.75f, 0.45f), S(1, 0.6f, 1.35f, 0.5f) } };
                case TrainNose.Round: return new Front { Length = 1.9f, GlassFrom = 0.18f, GlassTo = 0.8f, At = new[] { S(0, 1, 4.1f, 0.42f), S(0.25f, 0.98f, 3.95f, 0.42f), S(0.55f, 0.92f, 3.4f, 0.42f), S(0.8f, 0.84f, 2.35f, 0.42f), S(1, 0.7f, 1.6f, 0.5f) } };
                case TrainNose.Slant: return new Front { Length = 1.6f, GlassFrom = 0.1f, GlassTo = 0.85f, At = new[] { S(0, 1, 4.05f, 0.42f), S(0.12f, 0.99f, 3.95f, 0.42f), S(0.5f, 0.97f, 3.0f, 0.42f), S(0.85f, 0.94f, 2.1f, 0.42f), S(1, 0.9f, 1.75f, 0.5f) } };
                case TrainNose.El18: return new Front { Length = 2.1f, GlassFrom = 0.16f, GlassTo = 0.74f, At = new[] { S(0, 1, 4.0f, 0.42f), S(0.18f, 0.98f, 3.8f, 0.42f), S(0.48f, 0.93f, 3.1f, 0.42f), S(0.74f, 0.89f, 2.3f, 0.42f), S(1, 0.84f, 1.95f, 0.5f) } };
                case TrainNose.Di4: return new Front { Length = 0.9f, Upright = true, At = new[] { S(0, 1, H, 0.42f), S(0.45f, 0.99f, 4.0f, 0.42f), S(1, 0.93f, 3.75f, 0.5f) } };
                default: return new Front { Length = 0.45f, Upright = true, At = new[] { S(0, 1, 4.05f, 0.42f), S(1, 0.96f, 3.9f, 0.5f) } };   // Flat
            }
        }

        static float3 At(float4 station, int point, float z) { var s = Section[point]; float f = (s.y - Section[0].y) / (H - Section[0].y); return new float3(s.x * station.y, math.lerp(station.w, station.z, f), z); }
        static float3 Mirror(float3 p) => new float3(-p.x, p.y, p.z);

        /// <summary>One car of a set at a level.</summary>
        public static Mesh Build(in TrainCar car, int level)
        {
            var b = Make(car, level);
            var m = new Mesh { name = "Train " + car.Paint };
            m.SetVertices(b.P); m.SetNormals(b.N); m.SetColors(b.C); m.SetUVs(0, b.U); m.SetTriangles(b.I, 0);
            return m;
        }

        /// <summary>The car's triangles without a Mesh (tests, the review sheet made outside Unity).</summary>
        public static (List<Vector3> p, List<Vector3> n, List<Color32> c, List<Vector2> u, List<int> i) Raw(in TrainCar car, int level) { var b = Make(car, level); return (b.P, b.N, b.C, b.U, b.I); }

        static Buf Make(in TrainCar car, int level)
        {
            var b = new Buf(); bool near = level == Near; var look = LookOf(car.Paint); float half = car.Length * 0.5f;
            float a = half - (car.NoseA != TrainNose.None ? FrontOf(car.NoseA).Length : 0.28f), z = -half + (car.NoseB != TrainNose.None ? FrontOf(car.NoseB).Length : 0.28f);
            Body(b, car, look, z, a, near);
            if (car.NoseA != TrainNose.None) Nose(b, car, look, FrontOf(car.NoseA), a, 1, near); else End(b, look, a, 1, near);
            if (car.NoseB != TrainNose.None) Nose(b, car, look, FrontOf(car.NoseB), z, -1, near); else End(b, look, z, -1, near);
            Windows(b, car, look, z, a, near);
            if (near) { Doors(b, car, look, z, a); Stripes(b, car, z, a); }
            b.Smooth();
            Below(b, car, z, a, near); if (near) Above(b, car, z, a);
            return b;
        }

        /// <summary>A key that is the same for cars that look the same.</summary>
        public static string Key(in TrainCar c, int level) => c.Paint + "|" + c.Length + "|" + c.NoseA + c.NoseB + c.BogieA + c.BogieB + c.Pantograph + c.Powerpack + c.Loco + c.Doors + c.Restaurant + "|" + c.Front + "|" + c.Rear + "|" + level + (Along(c.Paint) ? "|" + c.From : "");

        static float EndOf(in TrainCar car, float z) { float s = car.From + car.Length * 0.5f - z; return math.min(s, car.Of - s); }

        static void Body(Buf b, in TrainCar car, in Look look, float z0, float z1, bool near)
        {
            int n = Along(car.Paint) ? math.max(2, (int)math.ceil((z1 - z0) / (near ? 1.5f : 4f))) : 1; var flat = new float4(0, 1, H, Section[0].y);
            for (int k = 0; k < n; k++)
            {
                float a = math.lerp(z0, z1, (float)k / n), c = math.lerp(z0, z1, (k + 1f) / n);
                for (int r = 0; r < 6; r++)
                {
                    Color32 ca = r < 4 ? Row(car.Paint, look, r, EndOf(car, a)) : look.Roof, cc = r < 4 ? Row(car.Paint, look, r, EndOf(car, c)) : look.Roof;
                    if (car.Paint == TrainPaint.SjFlirt && r < 4) ca = cc = Row(car.Paint, look, r, EndOf(car, (a + c) * 0.5f));
                    float3 p = At(flat, r, a), q = At(flat, r, c), s = At(flat, r + 1, c), t = At(flat, r + 1, a), o = new float3(1, r * 0.4f - 0.2f, 0);
                    b.Quad(p, q, s, t, o, ca, cc, cc, ca); b.Quad(Mirror(p), Mirror(q), Mirror(s), Mirror(t), Mirror(o), ca, cc, cc, ca);
                }
            }
            b.Quad(At(flat, 0, z0), At(flat, 0, z1), Mirror(At(flat, 0, z1)), Mirror(At(flat, 0, z0)), new float3(0, -1, 0), Under);
        }

        static void Nose(Buf b, in TrainCar car, in Look look, in Front f, float z, int dir, bool near)
        {
            int m = f.At.Length;
            for (int k = 0; k + 1 < m; k++)
            {
                float za = z + dir * f.At[k].x * f.Length, zc = z + dir * f.At[k + 1].x * f.Length, mid = (f.At[k].x + f.At[k + 1].x) * 0.5f;
                for (int r = 0; r < 6; r++)
                {
                    float3 p = At(f.At[k], r, za), q = At(f.At[k + 1], r, zc), s = At(f.At[k + 1], r + 1, zc), t = At(f.At[k], r + 1, za), o = new float3(1, r * 0.5f - 0.2f, dir * 0.6f);
                    bool glass = !f.Upright && mid > f.GlassFrom && mid < f.GlassTo && r >= 3, side = !f.Upright && r == 2 && mid < f.GlassTo;
                    var col = glass ? Glass : side ? Band : r == 0 ? (look.Plough.Equals(Under) ? look.Nose : look.Plough) : r >= 4 && mid < f.GlassFrom ? look.Roof : look.Nose;
                    if (car.Paint == TrainPaint.SjFlirt || car.Paint == TrainPaint.VyGreen) { if (!glass && !side && col.Equals(look.Roof)) col = look.Nose; }
                    b.Quad(p, q, s, t, o, col, glass ? TrainChannel.Glass : 0); b.Quad(Mirror(p), Mirror(q), Mirror(s), Mirror(t), Mirror(o), col, glass ? TrainChannel.Glass : 0);
                }
            }
            // the tip
            var tip = f.At[m - 1]; float zt = z + dir * f.Length; var fw = new float3(0, 0, dir);
            for (int r = 0; r < 6; r++) { float3 p = At(tip, r, zt), s = At(tip, r + 1, zt); b.Quad(p, Mirror(p), Mirror(s), s, fw, r == 0 && !look.Plough.Equals(Under) ? look.Plough : look.Nose); }
            void Face(float x0, float x1, float y0, float y1, float at, Color32 c, float ch) => b.Quad(new float3(x0, y0, at), new float3(x1, y0, at), new float3(x1, y1, at), new float3(x0, y1, at), fw, c, ch);
            float w = W * tip.y, zf = zt + dir * 0.02f;
            if (f.Upright)
            {
                Face(-w * 0.86f, -w * 0.32f, 2.25f, 3.25f, zf, Glass, TrainChannel.Glass); Face(w * 0.32f, w * 0.86f, 2.25f, 3.25f, zf, Glass, TrainChannel.Glass); Face(-w * 0.26f, w * 0.26f, 2.25f, 3.25f, zf, Glass, TrainChannel.Glass);
                if (car.Paint == TrainPaint.Red69 || car.Paint == TrainPaint.SjDi4) Face(-w * 0.96f, w * 0.96f, 1.5f, 1.72f, zf, car.Paint == TrainPaint.SjDi4 ? C(222, 206, 172) : C(178, 28, 36), 0);
            }
            // lamps: three white in a triangle in front, two red behind; the high one over the windscreen
            float ly = f.Upright ? 1.2f : math.lerp(tip.w, tip.z, 0.55f), lx = w * 0.72f, ls = near ? 0.13f : 0.17f, back = 0f;
            if (tip.y < 0.6f)
            {   // a pointed front: the lamps stand out beside the tip
                var at = f.At[m - 2]; back = (1f - at.x) * f.Length - 0.16f; lx = W * at.y * 0.8f; ly = math.lerp(at.w, at.z, 0.42f); float z2 = zt - dir * back;
                for (int s = -1; s <= 1; s += 2) b.Box(new float3(s * lx - 0.2f, ly - 0.15f, dir > 0 ? z2 - 0.5f : z2), new float3(s * lx + 0.2f, ly + 0.15f, dir > 0 ? z2 : z2 + 0.5f), look.Nose);
                lx += 0.06f; ls *= 0.8f; zf = z2 + dir * 0.01f;
            }
            for (int s = -1; s <= 1; s += 2)
            {
                Face(s * lx - ls, s * lx + ls, ly - ls * 0.8f, ly + ls * 0.8f, zf + dir * 0.01f, HeadLens, TrainChannel.Head);
                float tx = s * (lx - ls * (back > 0f ? 1.9f : 2.6f)); Face(tx - ls * 0.8f, tx + ls * 0.8f, ly - ls * 0.7f, ly + ls * 0.7f, zf + dir * 0.01f, TailLens, TrainChannel.Tail);
            }
            float ty = f.Upright ? tip.z - 0.22f : f.At[0].z - 0.05f, tz = f.Upright ? zt + dir * 0.02f : z + dir * (f.At[1].x * f.Length * 0.5f + 0.25f);
            Face(-0.14f, 0.14f, ty - 0.1f, ty + 0.1f, tz + dir * 0.02f, HeadLens, TrainChannel.Head);
            if (!near) return;
            if (!f.Upright) b.Box(new float3(-0.2f, ty - 0.2f, math.min(tz, tz - dir * 0.5f)), new float3(0.2f, ty + 0.13f, math.max(tz, tz - dir * 0.5f)), look.Nose.Equals(look.Roof) ? look.Roof : look.Nose);
            if (car.Loco || f.Upright) for (int s = -1; s <= 1; s += 2) b.Box(new float3(s * 0.88f - 0.2f, 0.85f, dir > 0 ? zt : zt - 0.45f), new float3(s * 0.88f + 0.2f, 1.15f, dir > 0 ? zt + 0.45f : zt), Under);   // buffers
            else if (tip.y >= 0.6f) b.Box(new float3(-0.28f, 0.62f, dir > 0 ? zt - 0.1f : zt - 0.3f), new float3(0.28f, 1.0f, dir > 0 ? zt + 0.3f : zt + 0.1f), Under);   // the coupler (behind a hatch in a pointed front)
            // cab side windows
            float cz = z + dir * f.Length * 0.02f;
            if (f.Upright || car.Loco) SideQuads(b, cz - dir * 1.35f, cz - dir * 0.45f, 2.15f, 2.95f, 0.012f, Glass, TrainChannel.Glass);
            if (car.Paint == TrainPaint.Airport78) SideQuads(b, cz - dir * 0.16f, cz, 0.6f, 3.45f, 0.014f, C(236, 120, 30), 0);
        }

        static void End(Buf b, in Look look, float z, int dir, bool near)
        {
            var flat = new float4(0, 1, H, Section[0].y); var fw = new float3(0, 0, dir);
            for (int r = 0; r < 6; r++) { float3 p = At(flat, r, z), s = At(flat, r + 1, z); b.Quad(p, Mirror(p), Mirror(s), s, fw, new Color32(44, 45, 47, 0)); }
            b.Box(new float3(-1.12f, 0.75f, dir > 0 ? z : z - 0.29f), new float3(1.12f, 3.55f, dir > 0 ? z + 0.29f : z), Gang);   // the gangway, half of it on each car
        }

        /// <summary>A rectangle on both sides of the body, <paramref name="off"/> m outside it.</summary>
        static void SideQuads(Buf b, float z0, float z1, float y0, float y1, float off, Color32 c, float channel)
        {
            float X(float y) { int k = 0; while (k + 2 < Section.Length && Section[k + 1].y < y) k++; float f = math.saturate((y - Section[k].y) / (Section[k + 1].y - Section[k].y)); return math.lerp(Section[k].x, Section[k + 1].x, f) + off; }
            // over a bend in the side: two pieces
            float mid = y0 < 1.0f && y1 > 1.1f ? 1.02f : float.NaN;
            if (!float.IsNaN(mid)) { SideQuads(b, z0, z1, y0, mid, off, c, channel); y0 = mid; }
            float3 p = new float3(X(y0), y0, z0), q = new float3(X(y0), y0, z1), s = new float3(X(y1), y1, z1), t = new float3(X(y1), y1, z0);
            b.Quad(p, q, s, t, new float3(1, 0, 0), c, channel); b.Quad(Mirror(p), Mirror(q), Mirror(s), Mirror(t), new float3(-1, 0, 0), c, channel);
        }

        /// <summary>A slanted band on both sides: <paramref name="lean"/> m forward from its foot to its top.</summary>
        static void Slant(Buf b, float z, float width, float y0, float y1, float lean, Color32 c, float z0, float z1)
        {
            float a = math.clamp(z, z0, z1), d = math.clamp(z + width, z0, z1), e = math.clamp(z + lean, z0, z1), g = math.clamp(z + width + lean, z0, z1);
            if (d - a < 0.02f && g - e < 0.02f) return;
            float x = W + 0.008f;
            float3 p = new float3(x, y0, a), q = new float3(x, y0, d), s = new float3(x - (y1 > 3f ? 0.05f : 0f), y1, g), t = new float3(s.x, y1, e);
            b.Quad(p, q, s, t, new float3(1, 0, 0), c); b.Quad(Mirror(p), Mirror(q), Mirror(s), Mirror(t), new float3(-1, 0, 0), c);
        }

        static List<float> DoorsAt(in TrainCar car, float z0, float z1)
        {
            var l = new List<float>(); if (car.Doors == 0 || car.Powerpack || car.Loco) return l;
            float len = z1 - z0, mid = (z0 + z1) * 0.5f;
            if (Coach(car)) { l.Add(z0 + 0.85f); l.Add(z1 - 0.85f); }
            else if (car.Doors == 2) { l.Add(mid - len * 0.27f); l.Add(mid + len * 0.27f); }
            else l.Add(car.NoseA != TrainNose.None ? z1 - 3.2f : car.NoseB != TrainNose.None ? z0 + 3.2f : mid + len * 0.36f);
            return l;
        }
        static bool Coach(in TrainCar c) => c.Paint == TrainPaint.VyCoach || c.Paint == TrainPaint.FlamCoach || c.Paint == TrainPaint.SjCoach || c.Paint == TrainPaint.GoCoach || c.Paint == TrainPaint.SjDi4Coach;

        static void Windows(Buf b, in TrainCar car, in Look look, float z0, float z1, bool near)
        {
            const float y0 = 2.08f, y1 = 2.92f;
            if (car.Loco) { if (near) for (int k = 0; k < 4; k++) SideQuads(b, math.lerp(z0, z1, 0.2f + k * 0.16f), math.lerp(z0, z1, 0.2f + k * 0.16f) + 1.1f, 2.5f, 3.15f, 0.01f, new Color32(60, 62, 65, 0), 0); return; }   // louvres
            if (car.Powerpack) { if (near) for (int k = 0; k < 3; k++) SideQuads(b, math.lerp(z0, z1, 0.12f + k * 0.27f), math.lerp(z0, z1, 0.12f + k * 0.27f) + 1.3f, 1.3f, 3.0f, 0.01f, new Color32(40, 42, 45, 0), 0); return; }
            if (!near) { SideQuads(b, z0 + 0.6f, z1 - 0.6f, y0, y1, 0.01f, Glass, TrainChannel.Window); return; }
            var doors = DoorsAt(car, z0, z1); float w = look.OwnWindows ? 1.25f : 1.55f, gap = look.OwnWindows ? 0.62f : 0.16f; int n = (int)((z1 - z0 - 1.6f) / (w + gap)); float at = (z0 + z1 - n * (w + gap) + gap) * 0.5f;
            for (int k = 0; k < n; k++, at += w + gap)
            {
                bool door = false; foreach (float d in doors) door |= at < d + DoorHalf(car) + 0.1f && at + w > d - DoorHalf(car) - 0.1f;
                if (!door) SideQuads(b, at, at + w, y0, y1, 0.01f, Glass, TrainChannel.Window);
            }
        }
        static float DoorHalf(in TrainCar c) => Coach(c) ? 0.42f : 0.68f;

        static void Doors(Buf b, in TrainCar car, in Look look, float z0, float z1)
        {
            float h = DoorHalf(car);
            foreach (float d in DoorsAt(car, z0, z1))
            {
                var c = Row(car.Paint, look, 1, EndOf(car, d)); if (!look.Door.Equals(look.Lower)) c = car.Paint == TrainPaint.VyGreen ? Color32.Lerp(c, look.Door, 0.5f) : look.Door;
                if (car.Paint == TrainPaint.Airport78) SideQuads(b, d - h - 0.07f, d + h + 0.07f, 0.7f, 3.17f, 0.01f, C(236, 120, 30), 0); else SideQuads(b, d - h - 0.03f, d + h + 0.03f, 0.72f, 3.13f, 0.01f, new Color32(24, 25, 27, 0), 0);
                SideQuads(b, d - h, d + h, 0.75f, 3.1f, 0.016f, c, 0); SideQuads(b, d - 0.012f, d + 0.012f, 0.75f, 3.1f, 0.02f, new Color32(24, 25, 27, 0), 0);
                if (h < 0.5f) SideQuads(b, d - 0.24f, d + 0.24f, 2.05f, 2.85f, 0.022f, Glass, TrainChannel.Window);
                else { SideQuads(b, d - h + 0.12f, d - 0.1f, 1.55f, 2.85f, 0.022f, Glass, TrainChannel.Window); SideQuads(b, d + 0.1f, d + h - 0.12f, 1.55f, 2.85f, 0.022f, Glass, TrainChannel.Window); }
            }
        }

        static void Stripes(Buf b, in TrainCar car, float z0, float z1)
        {
            switch (car.Paint)
            {
                case TrainPaint.Red69: SideQuads(b, z0, z1, 1.86f, 1.93f, 0.006f, White, 0); SideQuads(b, z0, z1, 1.2f, 1.26f, 0.006f, White, 0); SideQuads(b, z0, z1, 3.0f, 3.06f, 0.006f, White, 0); break;
                case TrainPaint.Airport71: SideQuads(b, z0, z1, 1.72f, 1.9f, 0.006f, C(226, 84, 36), 0); break;
                case TrainPaint.FlamCoach: SideQuads(b, z0, z1, 3.12f, 3.17f, 0.006f, C(214, 214, 200), 0); SideQuads(b, z0, z1, 1.05f, 1.1f, 0.006f, C(214, 214, 200), 0); break;
                case TrainPaint.SjDi4: SideQuads(b, z0, z1, 1.5f, 1.72f, 0.006f, C(222, 206, 172), 0); SideQuads(b, z0, z1, 1.2f, 1.28f, 0.006f, C(222, 206, 172), 0); break;
                case TrainPaint.SjFlirt:   // a pink-red line where the blue ends
                    float s0 = 17.1f, front = car.From + car.Length * 0.5f;
                    if (front - s0 > z0 && front - s0 < z1) Slant(b, front - s0, 0.32f, 1.02f, 1.98f, 0.95f, C(228, 62, 98), z0, z1);
                    float back = front - (car.Of - s0); if (back > z0 && back < z1) Slant(b, back, 0.32f, 1.02f, 1.98f, -0.95f, C(228, 62, 98), z0, z1);
                    break;
                case TrainPaint.SjWhite73: SideQuads(b, z0, z1, 1.1f, 1.16f, 0.006f, C(228, 62, 98), 0); break;
                case TrainPaint.GoSignatur: case TrainPaint.Go72: case TrainPaint.GoCoach: case TrainPaint.GoLoco:   // broad slanted stripes
                    for (int k = 0; k < 3; k++) Slant(b, (z0 + z1) * 0.5f - 4.6f + k * 3.1f, k == 1 ? 1.9f : 1.1f, 1.02f, 1.98f, 1.1f, C(90, 135, 191), z0, z1);
                    break;
                case TrainPaint.Go69: for (int k = 0; k < 4; k++) Slant(b, (z0 + z1) * 0.5f - 4f + k * 2.2f, 0.35f, 1.02f, 1.98f, 1.1f, C(120, 158, 205), z0, z1); break;
            }
        }

        static void Below(Buf b, TrainCar car, float z0, float z1, bool near)
        {
            void Bogie(float z)
            {
                if (!near) { b.Box(new float3(-1.15f, 0.1f, z - 1.7f), new float3(1.15f, 0.75f, z + 1.7f), Under); return; }
                float axle = car.Loco ? 1.45f : 1.25f; int axles = car.Paint == TrainPaint.SjDi4 ? 3 : 2; float r = car.Loco ? 0.55f : 0.44f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = s * 1.05f; b.Box(new float3(x - 0.09f, 0.42f, z - axle - 0.55f), new float3(x + 0.09f, 0.72f, z + axle + 0.55f), Under, true);
                    for (int k = 0; k < axles; k++)
                    {
                        float zc = z + math.lerp(-axle, axle, k / (axles - 1f)); const int n = 12; float xo = s * 0.86f, xi = s * 0.72f;
                        for (int j = 0; j < n; j++)
                        {
                            float t0 = 2 * math.PI * j / n, t1 = 2 * math.PI * (j + 1) / n; float3 p = new float3(xo, r + math.sin(t0) * r, zc + math.cos(t0) * r), q = new float3(xo, r + math.sin(t1) * r, zc + math.cos(t1) * r), c = new float3(xo, r, zc);
                            b.Quad(c, p, q, q, new float3(s, 0, 0), Wheel); var pi = new float3(xi, p.y, p.z); var qi = new float3(xi, q.y, q.z); b.Quad(p, q, qi, pi, (p + q) * 0.5f - c, Wheel);
                        }
                    }
                }
                b.Box(new float3(-1.0f, 0.45f, z - 0.35f), new float3(1.0f, 0.8f, z + 0.35f), Under, true);
            }
            if (car.BogieA) Bogie(car.Front); if (car.BogieB) Bogie(-car.Rear);
            if (!near) return;
            // boxes under the floor between the bogies
            float a = (car.BogieB || car.Rear < car.Length * 0.49f ? -car.Rear : z0) + 2.3f, c1 = (car.BogieA ? car.Front : z1) - 2.3f;
            if (c1 - a > 3f) { b.Box(new float3(-1.25f, 0.3f, a), new float3(1.25f, 0.5f, math.lerp(a, c1, 0.42f)), Under, true); b.Box(new float3(-1.25f, 0.3f, math.lerp(a, c1, 0.55f)), new float3(1.25f, 0.5f, c1), Under, true); }
        }

        static void Above(Buf b, in TrainCar car, float z0, float z1)
        {
            float mid = (z0 + z1) * 0.5f, len = z1 - z0;
            if (Coach(car)) { for (int k = 0; k < 5; k++) b.Box(new float3(-0.22f, 4.1f, math.lerp(z0, z1, 0.14f + k * 0.18f)), new float3(0.22f, 4.32f, math.lerp(z0, z1, 0.14f + k * 0.18f) + 0.5f), Gear); return; }
            b.Box(new float3(-0.95f, 3.95f, mid - len * 0.34f), new float3(0.95f, 4.36f, mid - len * 0.12f), Gear);
            if (car.Powerpack) return;
            if (!car.Pantograph) { b.Box(new float3(-0.95f, 3.95f, mid + len * 0.1f), new float3(0.95f, 4.36f, mid + len * 0.32f), Gear); return; }
            // the pantograph, up at the wire
            float z = mid + len * 0.22f; void Bar(float3 p, float3 q, float r) { var d = math.normalize(q - p); var u = math.normalizesafe(math.cross(d, new float3(0, 0, 1)), new float3(1, 0, 0)) * r; var v = math.cross(d, u); b.Quad(p - u, q - u, q + u, p + u, v, Gang); b.Quad(p - u, q - u, q + u, p + u, -v, Gang); b.Quad(p - v, q - v, q + v, p + v, u, Gang); b.Quad(p - v, q - v, q + v, p + v, -u, Gang); }
            b.Box(new float3(-0.6f, 4.15f, z - 0.8f), new float3(0.6f, 4.35f, z + 0.8f), Gang);
            for (int s = -1; s <= 1; s += 2) { Bar(new float3(s * 0.45f, 4.35f, z - 0.7f), new float3(s * 0.3f, 4.85f, z + 0.75f), 0.03f); Bar(new float3(s * 0.3f, 4.85f, z + 0.75f), new float3(s * 0.2f, 5.42f, z - 0.35f), 0.025f); }
            b.Box(new float3(-0.9f, 5.42f, z - 0.45f), new float3(0.9f, 5.47f, z - 0.25f), Gang, true);
        }
    }
}
