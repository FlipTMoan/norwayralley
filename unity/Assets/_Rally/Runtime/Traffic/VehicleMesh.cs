using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Traffic
{
    /// <summary>What a triangle's <c>TEXCOORD0.x</c> says about its lamps; Rally/TrafficBody lights them from the per-instance <c>_Lamps</c>. In
    /// a skinned face (<see cref="VehicleSkin"/>) the texture says where the lens is and which part of it is the indicator (left or right by the
    /// side of the car).</summary>
    public static class LampChannel
    {
        public const float None = 0, Head = 1, Tail = 2, Brake = 3, HighBrake = 4;
    }

    /// <summary>
    /// Procedural traffic bodies from <see cref="VehicleSheet"/> rows (plan_20261212_traffic §1.4; made new 2026-12-22, owner: "need to be
    /// improved, and look more realistic"). A body is two shells of rings: the lower body (sill to belt line, rounded in plan at nose and tail,
    /// a shoulder crease, open wheel arches) with bonnet and boot lid, and the cabin (raked, bowed screens, tumblehome, crowned roof). Every
    /// level takes fewer stations of the same surface, so the outline does not jump: <see cref="Near"/> (≤ 1 500 triangles, with wheel wells
    /// and mirrors), <see cref="Body"/> (≤ 350), <see cref="Mid"/> (≤ 150), <see cref="Far"/> (≤ 40, no skin). Windows, shut lines, handles,
    /// lamps, grille and plates come from the type's skin (<see cref="VehicleSkin"/>), not from triangles.
    /// Vertex colour: rgb the part colour, a = 1 where the per-instance paint multiplies it. TEXCOORD0 = (<see cref="LampChannel"/>, 1 where the
    /// skin applies, skin u, skin v). Wheels are one shared mesh drawn per wheel. No badges, no copied grilles.
    /// </summary>
    public static class VehicleMesh
    {
        static readonly Color32 Paint = new Color32(255, 255, 255, 255), Trim = new Color32(12, 12, 13, 0), Well = new Color32(5, 5, 5, 0),
            White = new Color32(255, 255, 255, 0), HeadLens = new Color32(230, 230, 217, 0), TailLens = new Color32(115, 5, 5, 0),
            GlassDark = new Color32(14, 17, 20, 0);

        /// <summary>Collects triangles; <see cref="Finish"/> gives each corner the average normal of its neighbours within the crease angle.</summary>
        public sealed class Builder
        {
            public readonly List<Vector3> P = new List<Vector3>();   // three per triangle
            public readonly List<Color32> C = new List<Color32>();
            public readonly List<Vector4> U = new List<Vector4>();
            readonly List<int> group = new List<int>();
            /// <summary>Faces of different groups keep a hard edge between them whatever the angle (the shoulder crease).</summary>
            public int Group;
            public Vector3[] V, N; public Color32[] Vc; public Vector4[] Vu; public int[] T;

            void Tri(Vector3 a, Vector3 b, Vector3 c, Vector4 ua, Vector4 ub, Vector4 uc, Vector3 outward, Color32 col)
            {
                var n = Vector3.Cross(b - a, c - a);
                if (n.magnitude < 2e-6f || (a.x == 0 && b.x == 0 && c.x == 0)) return;   // nothing, or a sliver in the mirror plane
                if (Vector3.Dot(n, outward) < 0) { (b, c) = (c, b); (ub, uc) = (uc, ub); }
                P.Add(a); P.Add(b); P.Add(c); U.Add(ua); U.Add(ub); U.Add(uc); C.Add(col); C.Add(col); C.Add(col); group.Add(Group);
            }

            /// <summary>A quad facing along <paramref name="outward"/> whatever the corner order; degenerate halves are left out.</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector4 ua, Vector4 ub, Vector4 uc, Vector4 ud, Vector3 outward, Color32 col)
            {
                // The shorter diagonal: less fold in a bent quad.
                if ((a - c).sqrMagnitude <= (b - d).sqrMagnitude) { Tri(a, b, c, ua, ub, uc, outward, col); Tri(a, c, d, ua, uc, ud, outward, col); }
                else { Tri(b, c, d, ub, uc, ud, outward, col); Tri(b, d, a, ub, ud, ua, outward, col); }
            }

            public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color32 col, float lamp = 0)
            {
                var u = new Vector4(lamp, 0, 0, 0);
                Quad(a, b, c, d, u, u, u, u, outward, col);
            }

            /// <summary>The quad and its mirror image across the centre line.</summary>
            public void Both(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector4 ua, Vector4 ub, Vector4 uc, Vector4 ud, Vector3 outward, Color32 col)
            {
                Quad(a, b, c, d, ua, ub, uc, ud, outward, col);
                Quad(M(a), M(b), M(c), M(d), ua, ub, uc, ud, M(outward), col);
            }

            public void Both(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color32 col, float lamp = 0)
            {
                Face(a, b, c, d, outward, col, lamp);
                Face(M(a), M(b), M(c), M(d), M(outward), col, lamp);
            }

            static Vector3 M(Vector3 p) => new Vector3(-p.x, p.y, p.z);
            static long Key(Vector3 p) => ((long)math.round(p.x * 2000f) + 40000L) << 40 | ((long)math.round(p.y * 2000f) + 40000L) << 20 | ((long)math.round(p.z * 2000f) + 40000L);

            public Builder Finish(float creaseDeg)
            {
                int n = P.Count;
                var face = new Vector3[n / 3];
                for (int i = 0; i < face.Length; i++) face[i] = Vector3.Cross(P[i * 3 + 1] - P[i * 3], P[i * 3 + 2] - P[i * 3]) * 1e4f;   // cm²: Vector3.normalized gives up on short vectors
                var head = new Dictionary<long, int>(n); var next = new int[n]; var keys = new long[n];
                for (int i = 0; i < n; i++) { keys[i] = Key(P[i]); next[i] = head.TryGetValue(keys[i], out int h) ? h : -1; head[keys[i]] = i; }
                float cos = math.cos(math.radians(creaseDeg));
                var v = new List<Vector3>(n / 2); var vn = new List<Vector3>(n / 2); var vc = new List<Color32>(n / 2); var vu = new List<Vector4>(n / 2);
                var made = new int[n]; T = new int[n];
                for (int i = 0; i < n; i++)
                {
                    var f = face[i / 3]; var fn = f.normalized;
                    var sum = Vector3.zero;
                    for (int k = head[keys[i]]; k >= 0; k = next[k]) { var g = face[k / 3]; if (group[k / 3] == group[i / 3] && Vector3.Dot(g, fn) >= cos * g.magnitude) sum += g; }
                    var nn = sum.normalized;
                    int at = -1;
                    for (int k = next[i]; k >= 0 && at < 0; k = next[k])   // an equal corner made before
                        if ((vn[made[k]] - nn).sqrMagnitude < 1e-4f && (Vector4)(vu[made[k]] - U[i]) == Vector4.zero && Same(vc[made[k]], C[i])) at = made[k];
                    if (at < 0) { at = v.Count; v.Add(P[i]); vn.Add(nn); vc.Add(C[i]); vu.Add(U[i]); }
                    made[i] = at; T[i] = at;
                }
                V = v.ToArray(); N = vn.ToArray(); Vc = vc.ToArray(); Vu = vu.ToArray();
                return this;
            }

            static bool Same(Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(Vc); m.SetUVs(0, Vu); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        // ---- The stations of each level ----

        /// <summary>Which stations of the surface a level takes.</summary>
        sealed class Detail
        {
            public float[] FrontX, Rows, CabinX, CabinRows, DeckX;
            public int ArchSegs; public bool Rim, Wells, Mirrors, MirrorsFull;
            public float Crease;
        }
        static readonly Detail L0 = new Detail { FrontX = new[] { 0f, 0.30f, 0.55f, 0.76f, 0.92f, 1f }, Rows = new[] { 0f, 0.10f, 0.35f, 0.62f, 0.90f, 1f }, CabinX = new[] { 0f, 0.5f, 0.88f }, CabinRows = new[] { 0f, 0.5f, 0.93f, 1f },
            DeckX = new[] { 1f, 0.72f, 0.38f, 0f }, ArchSegs = 8, Rim = true, Wells = true, Mirrors = true, MirrorsFull = true, Crease = 40f };
        static readonly Detail L1 = new Detail { FrontX = new[] { 0f, 0.55f, 0.88f, 1f }, Rows = new[] { 0f, 0.62f, 1f }, CabinX = new[] { 0f, 0.88f }, CabinRows = new[] { 0f, 1f },
            DeckX = new[] { 1f, 0f }, ArchSegs = 4, Mirrors = true, Crease = 50f };
        static readonly Detail L2 = new Detail { FrontX = new[] { 0f, 0.66f, 1f }, Rows = new[] { 0f, 1f }, CabinX = new[] { 0f, 0.88f }, CabinRows = new[] { 0f, 1f },
            DeckX = new[] { 1f, 0f }, ArchSegs = 3, Crease = 62f };

        struct Station { public Vector3[] P; public float S, Z; public int Part; public bool Open; }   // Part 0 front, 1 side, 2 rear

        /// <summary>The body within the near range of a desktop.</summary>
        public static Mesh Near(VehicleType t) => Build(t, 0).Mesh(t.Id + "_near");
        /// <summary>The body beyond it, and a phone's near body.</summary>
        public static Mesh Body(VehicleType t) => Build(t, 1).Mesh(t.Id + "_body");
        /// <summary>The body a phone draws beyond its near range.</summary>
        public static Mesh Mid(VehicleType t) => Build(t, 2).Mesh(t.Id + "_mid");

        public static Builder Build(VehicleType t, int level)
        {
            var d = level == 0 ? L0 : level == 1 ? L1 : L2;
            var b = new Builder(); var s = new VehicleShape(t); if (!d.Rim) s.Coarse(d.Rows); var k = new VehicleSkin.Map(s);
            Lower(b, s, k, d);
            Cabin(b, s, k, d);
            if (d.Mirrors) Mirrors(b, s, d.MirrorsFull);
            if (level < 2) Details(b, s, k, level == 0);
            return b.Finish(d.Crease);
        }

        static Vector3 Out(VehicleShape s, Vector3 p)
        {
            float half = s.T.Length * 0.5f - 0.75f;
            return new Vector3(p.x, 0, p.z - math.clamp(p.z, -half, half)).normalized;
        }

        static void Lower(Builder b, VehicleShape s, VehicleSkin.Map k, Detail d)
        {
            var st = new List<Station>();
            int rows = d.Rows.Length;
            void Add(int part, float xf, float z, float low)
            {
                var p = new Vector3[rows + (d.Rim ? 1 : 0)];
                for (int j = 0; j < rows; j++) p[j] = s.Body(part, xf, z, d.Rows[j], low);
                if (d.Rim) { var e = p[rows - 1]; p[rows] = e - Out(s, e) * s.Rim; p[rows].y = s.DeckAt(p[rows].x, p[rows].z); }
                st.Add(new Station { P = p, S = part == 0 ? s.Arc(xf, true) : part == 2 ? s.Arc(xf, false) : 0, Z = p[rows - 1].z, Part = part, Open = low > s.Sill });
            }
            foreach (float x in d.FrontX) Add(0, x, 0, s.Sill);
            Add(1, 0, s.T.FrontAxleZ + s.ArchR, s.Sill);
            Arch(s.T.FrontAxleZ);
            Add(1, 0, s.T.FrontAxleZ - s.ArchR, s.Sill);
            if (d.Rim) { Add(1, 0, math.lerp(s.T.FrontAxleZ, s.T.RearAxleZ, 0.5f), s.Sill); }
            Add(1, 0, s.T.RearAxleZ + s.ArchR, s.Sill);
            Arch(s.T.RearAxleZ);
            Add(1, 0, s.T.RearAxleZ - s.ArchR, s.Sill);
            for (int i = d.FrontX.Length - 1; i >= 0; i--) Add(2, d.FrontX[i], 0, s.Sill);
            void Arch(float zc) { for (int i = 0; i <= d.ArchSegs; i++) { float a = math.PI * i / d.ArchSegs; Add(1, 0, zc + s.ArchR * math.cos(a), s.WheelY + s.ArchR * math.sin(a)); } }

            float inner = s.W - 0.33f;
            for (int i = 0; i + 1 < st.Count; i++)
            {
                var a = st[i]; var c = st[i + 1];
                int part = a.Part == c.Part ? a.Part : 1;
                for (int j = 0; j + 1 < a.P.Length; j++)
                {
                    Vector3 p0 = a.P[j], p1 = a.P[j + 1], q0 = c.P[j], q1 = c.P[j + 1];
                    var mid = (p0 + p1 + q0 + q1) * 0.25f;
                    var o = Out(s, mid); o.y = j == rows - 1 ? 1f : 0.05f;
                    // The nose and tail lamps; a light bar across the middle of the tail does not brighten with the brakes.
                    float lamp = part == 0 ? LampChannel.Head : part == 2 ? (math.max(a.S, c.S) < s.Arc(0.6f, false) ? LampChannel.Tail : LampChannel.Brake) : 0;
                    Vector4 U(Station x, Vector3 p) => part == 0 ? k.Front(x.S, p.y, lamp) : part == 2 ? k.Rear(x.S, p.y, lamp) : k.Side(p.z, p.y);
                    b.Group = d.Rim && !s.Box && j >= rows - 2 ? 1 : 0;
                    b.Both(p0, p1, q1, q0, U(a, p0), U(a, p1), U(c, q1), U(c, q0), o, Paint);
                }
                b.Group = 0;
                // The underside, dark: across the car, between the wells at the arches.
                Vector3 e = a.P[0], f = c.P[0]; bool open = a.Open || c.Open;
                if (!open || d.ArchSegs > 3)
                {
                    float xe = open ? inner : e.x, xf = open ? inner : f.x;
                    b.Face(new Vector3(-xe, s.Sill, e.z), new Vector3(xe, s.Sill, e.z), new Vector3(xf, s.Sill, f.z), new Vector3(-xf, s.Sill, f.z), Vector3.down, Trim);
                }
                if (!open || a.Part != 1 || c.Part != 1) continue;
                float zc = math.abs(e.z - s.T.FrontAxleZ) < s.ArchR + 0.01f ? s.T.FrontAxleZ : s.T.RearAxleZ;
                var hub = new Vector3(e.x, s.WheelY, zc);
                if (d.Wells && a.Open && c.Open)
                {
                    // The arch's lip and the well behind it (roof and inner wall).
                    Vector3 In(Vector3 p, float x) => new Vector3(x, p.y, p.z);
                    b.Both(e, f, In(f, inner), In(e, inner), hub - (e + f) * 0.5f, Well);
                    b.Both(In(e, inner), In(f, inner), new Vector3(inner, s.Sill, f.z), new Vector3(inner, s.Sill, e.z), Vector3.right, Well);
                }
            }
            foreach (float zc in new[] { s.T.FrontAxleZ, s.T.RearAxleZ })
            {
                float R = s.ArchR, y0 = s.Sill, x = s.HalfWidthAt(0.3f);
                if (d.Wells)   // the well's front and back wall below the axle
                    foreach (float e in new[] { -1f, 1f })
                        b.Both(new Vector3(x, y0, zc + e * R), new Vector3(x, s.WheelY, zc + e * R), new Vector3(inner, s.WheelY, zc + e * R), new Vector3(inner, y0, zc + e * R), new Vector3(0, 0, -e), Well);
                else           // one dark wall behind the wheel
                    b.Both(new Vector3(inner, y0, zc + R), new Vector3(inner, s.WheelY + R, zc + R), new Vector3(inner, s.WheelY + R, zc - R), new Vector3(inner, y0, zc - R), Vector3.right, Well);
            }
            b.Group = 1; Deck(b, s, k, d, st, true); Deck(b, s, k, d, st, false); b.Group = 0;
        }

        /// <summary>The bonnet (front) or the boot lid / load cover (rear): from the body's upper edge to the centre line, a little under the cabin.</summary>
        static void Deck(Builder b, VehicleShape s, VehicleSkin.Map k, Detail d, List<Station> st, bool front)
        {
            float end = front ? s.CowlZ - 0.42f : s.TailBaseZ + 0.25f;
            int n = st.Count, last = -1;
            for (int i0 = 0; i0 < n; i0++)
            {
                int i = front ? i0 : n - 1 - i0;
                if (!d.Mirrors && st[i].Open) continue;   // the farthest skinned level: no need of the arches' stations
                if (last >= 0)
                {
                    var A = st[last].P[st[last].P.Length - 1]; var C = st[i].P[st[i].P.Length - 1];
                    bool stop = front ? C.z <= end : C.z >= end;
                    if (stop) { float u = (end - A.z) / (C.z - A.z); C = Vector3.Lerp(A, C, u); }
                    for (int j = 0; j + 1 < d.DeckX.Length; j++)
                    {
                        Vector3 At(Vector3 r, float xf) { if (xf >= 1f) return r; float x = r.x * xf; return new Vector3(x, s.DeckAt(x, r.z), r.z); }
                        Vector3 p0 = At(A, d.DeckX[j]), p1 = At(A, d.DeckX[j + 1]), q0 = At(C, d.DeckX[j]), q1 = At(C, d.DeckX[j + 1]);
                        b.Both(p0, p1, q1, q0, k.Top(p0.z, p0.x), k.Top(p1.z, p1.x), k.Top(q1.z, q1.x), k.Top(q0.z, q0.x), Vector3.up, Paint);
                    }
                    if (stop) return;
                }
                last = i;
            }
        }

        static void Cabin(Builder b, VehicleShape s, VehicleSkin.Map k, Detail d)
        {
            int nx = d.CabinX.Length, side = d.Rim ? 4 : 2;
            float[] cr = d.CabinRows.Length == 2 && d.Mirrors && s.HighRoof ? new[] { 0f, s.ScreenTop, 1f } : d.CabinRows;   // a high roof's screen ends half way up
            int n = nx * 2 + side, rows = cr.Length + (d.Rim ? 2 : 0);
            var p = new Vector3[n, rows];
            for (int j = 0; j < rows; j++)
            {
                float g = cr[math.min(j, cr.Length - 1)];
                float inset = j < cr.Length ? 0f : j == cr.Length ? 0.045f : 0.17f;   // the roof's rounded edge
                for (int i = 0; i < n; i++)
                    p[i, j] = i < nx ? s.Cabin(true, d.CabinX[i], g, inset) : i >= n - nx ? s.Cabin(false, d.CabinX[n - 1 - i], g, inset) : s.CabinSide((i - nx) / (float)(side - 1), g, inset);
            }
            for (int i = 0; i + 1 < n; i++)
            {
                bool screen = i + 1 < nx, back = i >= n - nx;
                for (int j = 0; j + 1 < rows; j++)
                {
                    Vector3 p0 = p[i, j], p1 = p[i, j + 1], q0 = p[i + 1, j], q1 = p[i + 1, j + 1];
                    bool roof = j + 1 >= cr.Length;
                    var mid = (p0 + p1 + q0 + q1) * 0.25f;
                    var o = new Vector3(mid.x, 0, mid.z - math.clamp(mid.z, s.TailRoofZ + 0.3f, s.RoofFrontZ - 0.3f)).normalized; o.y = roof ? 1.5f : 0.3f;
                    Vector4 U(Vector3 q) => roof || screen || (back && s.GlassOnTop) ? k.Top(q.z, q.x) : back ? k.Rear(q.x, q.y, 0) : k.Side(q.z, q.y);
                    b.Both(p0, p1, q1, q0, U(p0), U(p1), U(q1), U(q0), o, Paint);
                }
                // The roof, to the centre line.
                Vector3 e = p[i, rows - 1], f = p[i + 1, rows - 1];
                Vector3 ec = new Vector3(0, s.RoofAt(0, e.z), e.z), fc = new Vector3(0, s.RoofAt(0, f.z), f.z);
                b.Both(e, ec, fc, f, k.Top(e.z, e.x), k.Top(ec.z, 0), k.Top(fc.z, 0), k.Top(f.z, f.x), Vector3.up, Paint);
            }
        }

        static void Mirrors(Builder b, VehicleShape s, bool full)
        {
            float z = s.CowlZ - s.ScreenBow - 0.16f, y = s.DeckAt(s.W, z) + 0.10f, h = s.Box ? 0.13f : 0.075f;
            float x0 = s.W - 0.05f, x1 = s.W + 0.15f;
            // The housing: a rounded block tapering forward; the glass on its back.
            Vector3 A(float x, float yy, float zz) => new Vector3(x, y + yy, z + zz);
            var bk = new[] { A(x0, -h * 0.8f, -0.04f), A(x1 - 0.02f, -h * 0.7f, -0.05f), A(x1 - 0.01f, h * 0.6f, -0.05f), A(x0 + 0.02f, h, -0.04f) };
            var fr = new[] { A(x0 + 0.03f, -h * 0.5f, 0.07f), A(x1 - 0.07f, -h * 0.4f, 0.05f), A(x1 - 0.07f, h * 0.35f, 0.05f), A(x0 + 0.04f, h * 0.65f, 0.07f) };
            b.Both(bk[0], bk[1], bk[2], bk[3], Vector3.back, full ? GlassDark : Trim);
            b.Both(fr[0], fr[1], fr[2], fr[3], Vector3.forward, Paint);
            b.Both(bk[1], bk[2], fr[2], fr[1], Vector3.right, Paint);
            b.Both(bk[2], bk[3], fr[3], fr[2], Vector3.up, Paint);
            if (!full) return;
            b.Both(bk[0], bk[1], fr[1], fr[0], Vector3.down, Trim);
            b.Both(bk[3], bk[0], fr[0], fr[3], Vector3.left, Trim);
            b.Both(A(x0 - 0.10f, -h * 0.9f - 0.03f, 0.03f), A(x0 + 0.05f, -h * 0.55f, 0.03f), A(x0 + 0.05f, -h * 0.55f, -0.03f), A(x0 - 0.10f, -h * 0.9f - 0.03f, -0.03f), Vector3.up, Trim);   // its foot
        }

        /// <summary>The plates (front and rear, on their mounts) and the high brake lamp.</summary>
        static void Details(Builder b, VehicleShape s, VehicleSkin.Map k, bool highBrake)
        {
            foreach (float f in new[] { 1f, -1f })
            {
                float y = f > 0 ? s.PlateFrontY : s.PlateRearY, hw = 0.26f, hh = 0.055f, r = (y - s.Sill) / (s.EdgeY(f > 0 ? 0 : 2) - s.Sill);
                float z0 = s.Body(f > 0 ? 0 : 2, 0, 0, r - 0.05f, s.Sill).z + f * 0.012f, z1 = s.Body(f > 0 ? 0 : 2, 0, 0, r + 0.05f, s.Sill).z + f * 0.012f, end = s.T.Length * 0.5f + 0.006f;
                z0 = math.clamp(z0, -end, end); z1 = math.clamp(z1, -end, end);
                b.Quad(new Vector3(-hw, y - hh, z0), new Vector3(hw, y - hh, z0), new Vector3(hw, y + hh, z1), new Vector3(-hw, y + hh, z1),
                    k.Plate(f, 0), k.Plate(-f, 0), k.Plate(-f, 1), k.Plate(f, 1), new Vector3(0, 0, f), White);
            }
            if (!highBrake || s.T.Tail == TailKind.Notch) return;   // the old saloon has none
            var c = s.Cabin(false, 0, s.Box ? 0.97f : 0.9f, 0); var e = s.Cabin(false, 0, s.Box ? 0.985f : 0.95f, 0);
            float o = -0.012f, w = 0.14f;
            b.Face(new Vector3(-w, c.y, c.z + o), new Vector3(w, c.y, c.z + o), new Vector3(w, e.y, e.z + o), new Vector3(-w, e.y, e.z + o), Vector3.back, TailLens, LampChannel.HighBrake);
        }

        /// <summary>The body beyond 300 m (and beyond 120 m once QUALITY turns full traffic off): two blocks with lamps, ≤ 40 triangles, no skin.</summary>
        public static Mesh Far(VehicleType t) => BuildFar(t).Mesh(t.Id + "_far");

        public static Builder BuildFar(VehicleType t)
        {
            var b = new Builder(); var s = new VehicleShape(t);
            float w = s.W - 0.02f, y0 = s.Sill, y1 = t.BonnetHeight, zf = t.Length * 0.5f, x1 = s.CabinHalf(1f), lift = 0.012f;
            float yn = y1 - t.NoseDrop;
            // Lower body: nose, tail, sides, the sloping bonnet and the boot.
            b.Both(new Vector3(w, y0, -zf), new Vector3(w, y1, -zf), new Vector3(w, y1, s.CowlZ), new Vector3(w, y0, zf), Vector3.right, Paint);
            b.Both(new Vector3(w, y0, zf), new Vector3(w, y1, s.CowlZ), new Vector3(w, yn, zf), new Vector3(w, yn, zf), Vector3.right, Paint);
            b.Face(new Vector3(-w, y0, zf), new Vector3(w, y0, zf), new Vector3(w, yn, zf), new Vector3(-w, yn, zf), Vector3.forward, Paint);
            b.Face(new Vector3(-w, y0, -zf), new Vector3(w, y0, -zf), new Vector3(w, y1, -zf), new Vector3(-w, y1, -zf), Vector3.back, Paint);
            b.Face(new Vector3(-w, yn, zf), new Vector3(w, yn, zf), new Vector3(w, y1, s.CowlZ), new Vector3(-w, y1, s.CowlZ), Vector3.up, Paint);
            if (s.TailBaseZ > -zf + 0.2f) b.Face(new Vector3(-w, y1, s.TailBaseZ), new Vector3(w, y1, s.TailBaseZ), new Vector3(w, y1, -zf), new Vector3(-w, y1, -zf), Vector3.up, Paint);
            // Cabin: dark glass round (a van's sides in paint), the roof in paint.
            float zr = s.TailBaseZ, wb = s.Box ? w : w - 0.03f;
            Vector3 A = new Vector3(wb, y1, s.CowlZ), B = new Vector3(x1, t.Height, s.RoofFrontZ), C = new Vector3(x1, t.Height, s.TailRoofZ), D = new Vector3(wb, y1, zr);
            b.Both(A, B, C, D, Vector3.right, s.Box ? Paint : GlassDark);
            b.Face(A, B, new Vector3(-B.x, B.y, B.z), new Vector3(-A.x, A.y, A.z), Vector3.forward, GlassDark);
            b.Face(D, C, new Vector3(-C.x, C.y, C.z), new Vector3(-D.x, D.y, D.z), Vector3.back, s.Box ? Paint : GlassDark);
            b.Face(B, C, new Vector3(-C.x, C.y, C.z), new Vector3(-B.x, B.y, B.z), Vector3.up, Paint);
            float ly = yn - 0.11f, ry = s.PlateRearY + (s.Box ? 0.35f : 0.12f);
            b.Both(new Vector3(w - 0.05f, ly - 0.05f, zf + lift), new Vector3(w - 0.38f, ly - 0.05f, zf + lift), new Vector3(w - 0.38f, ly + 0.05f, zf + lift), new Vector3(w - 0.05f, ly + 0.05f, zf + lift), Vector3.forward, HeadLens, LampChannel.Head);
            b.Both(new Vector3(w - 0.03f, ry - 0.06f, -zf - lift), new Vector3(w - 0.33f, ry - 0.06f, -zf - lift), new Vector3(w - 0.33f, ry + 0.06f, -zf - lift), new Vector3(w - 0.03f, ry + 0.06f, -zf - lift), Vector3.back, TailLens, LampChannel.Brake);
            return b.Finish(1f);
        }

        /// <summary>The shared wheel: a tyre of radius 1 and width 1 round the X axis with a face each side, scaled per vehicle; rim, spokes and tyre
        /// wall come from <see cref="VehicleSkin.Wheel"/>. Detailed: rounded shoulders and a dished rim (≤ 300 triangles), else ≤ 64.</summary>
        public static Mesh Wheel(bool detailed) => BuildWheel(detailed).Mesh("traffic_wheel");

        public static Builder BuildWheel(bool detailed)
        {
            var b = new Builder();
            int n = detailed ? 20 : 12;
            // The half section from the tread to the hub: (half width, radius).
            var sec = detailed ? new[] { new float2(0.40f, 1f), new float2(0.5f, 0.92f), new float2(0.48f, 0.66f), new float2(0.34f, 0f) } : new[] { new float2(0.5f, 1f), new float2(0.44f, 0f) };
            Vector4 U(Vector3 p) => new Vector4(0, 1, 0.5f + p.z * 0.49f, 0.5f + p.y * 0.49f);
            for (int i = 0; i < n; i++)
            {
                float a0 = 2 * math.PI * i / n, a1 = 2 * math.PI * (i + 1) / n;
                Vector3 At(float2 q, float a) => new Vector3(q.x, q.y * math.sin(a), q.y * math.cos(a));
                Vector3 l0 = At(sec[0], a0), l1 = At(sec[0], a1), m = (l0 + l1) * 0.5f;
                b.Face(l0, l1, new Vector3(-l1.x, l1.y, l1.z), new Vector3(-l0.x, l0.y, l0.z), new Vector3(0, m.y, m.z), Trim);
                for (int j = 0; j + 1 < sec.Length; j++)
                {
                    Vector3 p0 = At(sec[j], a0), p1 = At(sec[j], a1), q0 = At(sec[j + 1], a0), q1 = At(sec[j + 1], a1);
                    if (j + 2 == sec.Length && !detailed) { q0 = q1 = new Vector3(sec[j + 1].x, 0, 0); }
                    b.Both(p0, p1, q1, q0, U(p0), U(p1), U(q1), U(q0), Vector3.right, White);
                }
            }
            return b.Finish(detailed ? 50f : 40f);
        }

        /// <summary>The four wheels' centres (front left, front right, rear left, rear right) and the wheel's scale (width, radius, radius).</summary>
        public static void Wheels(VehicleType t, Vector3[] centres, out Vector3 scale)
        {
            float tyreW = 0.22f, x = t.Width * 0.5f - tyreW * 0.5f - 0.03f, r = t.WheelRadius;
            centres[0] = new Vector3(-x, r, t.FrontAxleZ); centres[1] = new Vector3(x, r, t.FrontAxleZ);
            centres[2] = new Vector3(-x, r, t.RearAxleZ); centres[3] = new Vector3(x, r, t.RearAxleZ);
            scale = new Vector3(tyreW, r, r);
        }

        public static int Triangles(Mesh m) => (int)m.GetIndexCount(0) / 3;
    }
}
