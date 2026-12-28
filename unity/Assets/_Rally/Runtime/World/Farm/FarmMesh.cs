using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>The parts the farm machines are drawn of: each one mesh, placed by matrices (FarmLayer.Machines.cs).</summary>
    public enum FarmPart : byte { TractorRed, TractorBlue, TractorGreen, Wheel, Plough, Harrow, Mower, Baler, Combine, Reel, Trailer, Bale, StrawBale, Lamps, CombineLamps, TailLamps }

    /// <summary>
    /// The farm machines, built in code: original shapes of no maker, no names, no marks (tasks/plan_20261225_farm_life.md). Flat-shaded and coloured by vertex for
    /// Rally/Boats, seen from 30 to 150 m. Metres, +z forward, y up from the ground. A tractor's origin is under its rear axle, a combine's under its front axle: the points
    /// they turn about. Tools hang behind the tractor in its own space. The wheel is 1 m in radius and 1 m wide, axis x: scaled where it is used.
    /// </summary>
    public static class FarmMesh
    {
        /// <summary>The wheels: place (x, axle z), radius, width.</summary>
        public static readonly float4[] TractorWheels = { new float4(-0.92f, 0f, 0.88f, 0.54f), new float4(0.92f, 0f, 0.88f, 0.54f), new float4(-0.86f, 2.62f, 0.64f, 0.42f), new float4(0.86f, 2.62f, 0.64f, 0.42f) };
        public static readonly float4[] CombineWheels = { new float4(-1.38f, 0f, 0.92f, 0.72f), new float4(1.38f, 0f, 0.92f, 0.72f), new float4(-1.2f, -3.5f, 0.56f, 0.4f), new float4(1.2f, -3.5f, 0.56f, 0.4f) };
        public static readonly float4[] TrailerWheels = { new float4(-0.95f, -5.6f, 0.52f, 0.4f), new float4(0.95f, -5.6f, 0.52f, 0.4f), new float4(-0.95f, -6.8f, 0.52f, 0.4f), new float4(0.95f, -6.8f, 0.52f, 0.4f) };
        public static readonly float4[] BalerWheels = { new float4(-1.15f, -4.2f, 0.48f, 0.38f), new float4(1.15f, -4.2f, 0.48f, 0.38f) };
        /// <summary>The height the reversible plough rolls over about, and its place behind the axle.</summary>
        public static readonly float3 PloughAxis = new float3(0f, 0.98f, -1.5f);
        /// <summary>The reel's axle on the combine.</summary>
        public static readonly float3 ReelAxis = new float3(0f, 1.0f, 2.75f);

        /// <summary>A colour as seen on the screen: the shader takes vertex colours as linear light.</summary>
        static Color S(float r, float g, float b, float a = 1f) => new Color(Mathf.Pow(r, 2.2f), Mathf.Pow(g, 2.2f), Mathf.Pow(b, 2.2f), a);
        static readonly Color Dark = S(0.16f, 0.16f, 0.17f), Rubber = S(0.13f, 0.13f, 0.13f), Rubber2 = S(0.2f, 0.19f, 0.18f), Rim = S(0.72f, 0.7f, 0.62f), Glass = S(0.36f, 0.45f, 0.5f), Steel = S(0.6f, 0.62f, 0.64f), Shine = S(0.8f, 0.82f, 0.84f),
            White = S(0.92f, 0.92f, 0.9f), Lamp = S(0.95f, 0.95f, 0.85f), Straw = S(0.8f, 0.68f, 0.36f), Orange = S(0.95f, 0.5f, 0.1f), Net = S(0.93f, 0.94f, 0.93f), Grain = S(0.86f, 0.7f, 0.36f);

        /// <summary>The arrays of a part (also the offline review).</summary>
        public sealed class Arrays
        {
            public readonly List<Vector3> P = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector4> U = new List<Vector4>();   // the lamps' corners (Rally/VesselGlow)
            public readonly List<int> I = new List<int>();

            public void Tri(float3 a, float3 b, float3 c, Color col)
            {
                var n = math.normalizesafe(math.cross(b - a, c - a), new float3(0, 1, 0)); int i = P.Count;
                P.Add(a); P.Add(b); P.Add(c);
                for (int k = 0; k < 3; k++) { N.Add(n); C.Add(col); I.Add(i + k); }
            }
            /// <summary>A quad turned to face away from <paramref name="inside"/>.</summary>
            public void Face(float3 a, float3 b, float3 c, float3 d, float3 inside, Color col)
            {
                if (math.dot(math.cross(b - a, c - a), (a + b + c + d) * 0.25f - inside) < 0f) (b, d) = (d, b);
                Tri(a, b, c, col); Tri(a, c, d, col);
            }
            /// <summary>A body between two rectangles: at z0 (half width, low and high y) and at z1.</summary>
            public void Hull(float x, float z0, float w0, float lo0, float hi0, float z1, float w1, float lo1, float hi1, Color side, Color top)
            {
                float3 V(float sx, bool hi, bool far) => new float3(x + sx * (far ? w1 : w0), far ? (hi ? hi1 : lo1) : (hi ? hi0 : lo0), far ? z1 : z0);
                var mid = new float3(x, (lo0 + hi0 + lo1 + hi1) * 0.25f, (z0 + z1) * 0.5f);
                Face(V(-1, true, false), V(1, true, false), V(1, true, true), V(-1, true, true), mid, top);
                Face(V(-1, false, false), V(1, false, false), V(1, false, true), V(-1, false, true), mid, side);
                Face(V(-1, false, false), V(-1, true, false), V(-1, true, true), V(-1, false, true), mid, side);
                Face(V(1, false, false), V(1, true, false), V(1, true, true), V(1, false, true), mid, side);
                Face(V(-1, false, false), V(1, false, false), V(1, true, false), V(-1, true, false), mid, side);
                Face(V(-1, false, true), V(1, false, true), V(1, true, true), V(-1, true, true), mid, side);
            }
            public void Box(float3 lo, float3 hi, Color col) => Hull((lo.x + hi.x) * 0.5f, lo.z, (hi.x - lo.x) * 0.5f, lo.y, hi.y, hi.z, (hi.x - lo.x) * 0.5f, lo.y, hi.y, col, col);
            public void Beam(float3 p, float3 q, float r, Color col)
            {
                float3 d = math.normalizesafe(q - p), u = math.abs(d.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0);
                float3 s = math.normalizesafe(math.cross(d, u)) * r, t = math.normalizesafe(math.cross(d, s)) * r, mid = (p + q) * 0.5f;
                for (int k = 0; k < 4; k++) { float3 a = k == 0 ? s + t : k == 1 ? s - t : k == 2 ? -s - t : -s + t, b = k == 0 ? s - t : k == 1 ? -s - t : k == 2 ? -s + t : s + t; Face(p + a, q + a, q + b, p + b, mid, col); }
            }
            /// <summary>A drum about the x axis.</summary>
            public void Drum(float3 c, float r, float half, int sides, Color rim, Color face, float inner = 0f)
            {
                for (int k = 0; k < sides; k++)
                {
                    float a = 2f * math.PI * k / sides, b = 2f * math.PI * (k + 1) / sides;
                    float3 pa = new float3(0, math.sin(a), math.cos(a)), pb = new float3(0, math.sin(b), math.cos(b)), h = new float3(half, 0, 0);
                    Face(c + pa * r - h, c + pb * r - h, c + pb * r + h, c + pa * r + h, c, rim);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        if (inner > 0f) Face(c + pa * r + h * s, c + pb * r + h * s, c + pb * inner + h * (s * 0.8f), c + pa * inner + h * (s * 0.8f), c, rim);
                        float q = inner > 0f ? inner : r; var hub = c + h * (s * (inner > 0f ? 0.55f : 1f));
                        var e = c + h * (s * (inner > 0f ? 0.8f : 1f));
                        if (s > 0) Tri(hub, e + pa * q, e + pb * q, face); else Tri(hub, e + pb * q, e + pa * q, face);
                    }
                }
            }
        }

        public static Arrays Build(FarmPart part)
        {
            var b = new Arrays();
            switch (part)
            {
                case FarmPart.TractorRed: Tractor(b, S(0.72f, 0.13f, 0.1f), S(0.86f, 0.86f, 0.84f)); break;
                case FarmPart.TractorBlue: Tractor(b, S(0.16f, 0.3f, 0.55f), S(0.88f, 0.88f, 0.86f)); break;
                case FarmPart.TractorGreen: Tractor(b, S(0.2f, 0.4f, 0.2f), S(0.22f, 0.24f, 0.22f)); break;
                case FarmPart.Wheel: Wheel(b); break;
                case FarmPart.Plough: Plough(b, S(0.72f, 0.16f, 0.1f)); break;
                case FarmPart.Harrow: Harrow(b, S(0.75f, 0.35f, 0.1f)); break;
                case FarmPart.Mower: Mower(b, S(0.75f, 0.2f, 0.12f)); break;
                case FarmPart.Baler: Baler(b, S(0.2f, 0.42f, 0.24f)); break;
                case FarmPart.Combine: Combine(b, S(0.78f, 0.62f, 0.14f), S(0.88f, 0.87f, 0.82f)); break;
                case FarmPart.Reel: Reel(b); break;
                case FarmPart.Trailer: Trailer(b, S(0.24f, 0.42f, 0.3f)); break;
                case FarmPart.Bale: Bale(b, Net, S(0.86f, 0.88f, 0.87f)); break;
                case FarmPart.StrawBale: Bale(b, S(0.78f, 0.66f, 0.38f), S(0.7f, 0.57f, 0.3f)); break;
                case FarmPart.Lamps: LampAt(b, new float3(-0.3f, 1.35f, 3.2f)); LampAt(b, new float3(0.3f, 1.35f, 3.2f)); LampAt(b, new float3(-0.6f, 2.8f, 1.0f)); LampAt(b, new float3(0.6f, 2.8f, 1.0f)); break;
                // Behind: a work light on the tool, two red ones; the machine's back at z 0.
                case FarmPart.TailLamps: LampAt(b, new float3(0f, 2.75f, 0f)); LampAt(b, new float3(-0.92f, 1.6f, 0f), new Color(0.7f, 0.05f, 0.03f, 0f)); LampAt(b, new float3(0.92f, 1.6f, 0f), new Color(0.7f, 0.05f, 0.03f, 0f)); break;
                case FarmPart.CombineLamps: for (int k = -1; k <= 1; k++) LampAt(b, new float3(k * 0.62f, 3.62f, 1.4f)); LampAt(b, new float3(-1.2f, 2.0f, 1.0f)); LampAt(b, new float3(1.2f, 2.0f, 1.0f)); break;
            }
            return b;
        }

        public static Mesh Make(FarmPart part)
        {
            var b = Build(part);
            var m = new Mesh { name = "Farm " + part, indexFormat = b.P.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            m.SetVertices(b.P); m.SetColors(b.C);
            if (b.U.Count > 0) m.SetUVs(0, b.U); else m.SetNormals(b.N);
            m.SetTriangles(b.I, 0); m.RecalculateBounds(); m.UploadMeshData(true);
            return m;
        }

        static void LampAt(Arrays b, float3 at) => LampAt(b, at, new Color(0.8f, 0.72f, 0.55f, 0f));
        static void LampAt(Arrays b, float3 at, Color light)
        {
            int i = b.P.Count;
            for (int k = 0; k < 4; k++) { b.P.Add(at); b.N.Add(new Vector3(0, 0, 1)); b.C.Add(light); b.U.Add(new Vector4(1f, 0f, k == 0 || k == 3 ? -1f : 1f, k < 2 ? -1f : 1f)); }
            b.I.Add(i); b.I.Add(i + 1); b.I.Add(i + 2); b.I.Add(i); b.I.Add(i + 2); b.I.Add(i + 3);
        }

        /// <summary>Glass between corner posts, a dark floor line under it.</summary>
        static void Cab(Arrays b, float z0, float z1, float w0, float w1, float lo, float hi, Color roof, Color post)
        {
            float lean = 0.12f;
            b.Hull(0, z0 + 0.04f, w0 - 0.05f, lo, hi, z1 - 0.04f, w1 - 0.05f, lo, hi, Glass, Glass);
            for (int s = -1; s <= 1; s += 2)
            {
                b.Beam(new float3(s * w0, lo, z0), new float3(s * (w0 - 0.03f), hi, z0 + lean * 0.3f), 0.05f, post);
                b.Beam(new float3(s * w1, lo, z1), new float3(s * (w1 - 0.03f), hi, z1 - lean), 0.05f, post);
                b.Beam(new float3(s * (w0 + w1) * 0.5f, lo, (z0 + z1) * 0.45f), new float3(s * (w0 + w1) * 0.5f, hi, (z0 + z1) * 0.45f), 0.035f, post);
            }
            b.Hull(0, z0 - 0.12f, w0 + 0.06f, hi, hi + 0.16f, z1 + 0.18f, w1 + 0.06f, hi, hi + 0.12f, roof, roof);
        }

        static void Tractor(Arrays b, Color body, Color roof)
        {
            // the backbone, axles, tank and steps
            b.Box(new float3(-0.26f, 0.55f, -0.5f), new float3(0.26f, 1.0f, 3.0f), Dark);
            b.Box(new float3(-0.8f, 0.72f, -0.16f), new float3(0.8f, 1.02f, 0.16f), Dark);
            b.Box(new float3(-0.75f, 0.52f, 2.52f), new float3(0.75f, 0.72f, 2.72f), Dark);
            b.Hull(-0.62f, 0.95f, 0.17f, 0.5f, 1.05f, 1.75f, 0.15f, 0.55f, 1.0f, Dark, Dark); b.Hull(0.62f, 0.95f, 0.17f, 0.5f, 1.05f, 1.75f, 0.15f, 0.55f, 1.0f, Dark, Dark);
            // the bonnet, sloping to a dark grille with its lamps
            b.Hull(0, 0.9f, 0.42f, 0.98f, 1.82f, 2.7f, 0.37f, 0.98f, 1.66f, body, body);
            b.Hull(0, 2.7f, 0.37f, 0.94f, 1.66f, 3.12f, 0.3f, 0.98f, 1.5f, body, body);
            b.Hull(0, 3.1f, 0.25f, 1.0f, 1.42f, 3.16f, 0.24f, 1.02f, 1.4f, Dark, Dark);
            b.Box(new float3(-0.27f, 1.28f, 3.14f), new float3(-0.1f, 1.4f, 3.19f), Lamp); b.Box(new float3(0.1f, 1.28f, 3.14f), new float3(0.27f, 1.4f, 3.19f), Lamp);
            for (int s = -1; s <= 1; s += 2) b.Hull(s * 0.4f, 1.3f, 0.015f, 1.2f, 1.6f, 2.5f, 0.015f, 1.15f, 1.5f, Dark, Dark);   // side grilles
            b.Beam(new float3(0.5f, 1.3f, 1.05f), new float3(0.5f, 2.7f, 0.98f), 0.05f, Steel);   // the exhaust beside the cab's post
            b.Box(new float3(-0.38f, 0.6f, 3.1f), new float3(0.38f, 0.98f, 3.45f), Dark);         // front weights
            // the cab, and wings over the rear wheels
            b.Box(new float3(-0.62f, 1.0f, -0.62f), new float3(0.62f, 1.38f, 0.92f), Dark);
            Cab(b, -0.66f, 0.95f, 0.72f, 0.62f, 1.36f, 2.68f, roof, Dark);
            for (int s = -1; s <= 1; s += 2)
            {
                float2 last = default;
                for (int k = 0; k <= 5; k++)
                {
                    float a = math.radians(12f + 32f * k); var q = new float2(math.cos(a), math.sin(a)) * 0.98f + new float2(0f, 0.88f);
                    if (k > 0) b.Hull(s * 0.92f, last.x, 0.29f, last.y - 0.02f, last.y + 0.03f, q.x, 0.29f, q.y - 0.02f, q.y + 0.03f, body, body);
                    last = q;
                }
                float2 f0 = default;
                for (int k = 0; k <= 3; k++)
                {
                    float a = math.radians(45f + 38f * k); var q = new float2(math.cos(a) * 0.72f + 2.62f, math.sin(a) * 0.72f + 0.64f);
                    if (k > 0) b.Hull(s * 0.86f, f0.x, 0.2f, f0.y - 0.015f, f0.y + 0.015f, q.x, 0.2f, q.y - 0.015f, q.y + 0.015f, Dark, Dark);
                    f0 = q;
                }
                b.Box(new float3(s * 0.92f - 0.1f, 1.55f, -0.95f), new float3(s * 0.92f + 0.1f, 1.68f, -0.9f), S(0.8f, 0.1f, 0.08f));   // tail lamps
                b.Beam(new float3(s * 0.7f, 2.2f, 0.9f), new float3(s * 1.12f, 2.25f, 1.0f), 0.02f, Dark); b.Box(new float3(s * 1.12f - 0.09f, 2.0f, 0.98f), new float3(s * 1.12f + 0.09f, 2.35f, 1.03f), Dark);   // mirrors
            }
            b.Box(new float3(-0.3f, 2.84f, 0.2f), new float3(-0.16f, 3.0f, 0.34f), Orange);       // the beacon
            // the three-point linkage
            for (int s = -1; s <= 1; s += 2) b.Beam(new float3(s * 0.34f, 0.6f, -0.3f), new float3(s * 0.42f, 0.62f, -1.4f), 0.045f, Dark);
            b.Beam(new float3(0f, 1.05f, -0.45f), new float3(0f, 1.15f, -1.4f), 0.04f, Dark);
        }

        static void Wheel(Arrays b)
        {
            b.Drum(0f, 0.93f, 0.46f, 14, Rubber, Rim, 0.56f);
            for (int k = 0; k < 14; k++)   // the lugs: bars across the tread
            {
                float a = 2f * math.PI * k / 14f; float3 p = new float3(0, math.sin(a), math.cos(a)), t = new float3(0, math.cos(a), -math.sin(a)) * 0.055f;
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 o = p * 1.0f, i = p * 0.92f, x0 = new float3(s * 0.03f, 0, 0), x1 = new float3(s * 0.5f, 0, 0), sk = t * 2.2f * 1f;
                    b.Face(o + x0 - t + sk, o + x1 - t - sk, o + x1 + t - sk, o + x0 + t + sk, 0f, Rubber2);
                    b.Face(o + x0 - t + sk, o + x1 - t - sk, i + x1 - t - sk, i + x0 - t + sk, o + (x0 + x1) * 0.5f, Rubber2); b.Face(o + x0 + t + sk, o + x1 + t - sk, i + x1 + t - sk, i + x0 + t + sk, o + (x0 + x1) * 0.5f, Rubber2);
                }
            }
        }

        /// <summary>The reversible plough about its roll axis (<see cref="PloughAxis"/>): five bodies below turn the soil to the right, five above wait for the way back.</summary>
        static void Plough(Arrays b, Color paint)
        {
            b.Box(new float3(-0.4f, -0.3f, -0.25f), new float3(0.4f, 0.35f, 0f), paint);
            b.Drum(new float3(0, 0, -0.4f), 0.2f, 0.16f, 8, Dark, Dark);
            float3 a = new float3(0.75f, 0f, -0.55f), e = new float3(-0.95f, 0f, -4.1f);
            b.Beam(a, e, 0.085f, paint); b.Beam(new float3(0, 0, -0.3f), a, 0.08f, paint); b.Beam(new float3(0, 0.12f, -0.3f), math.lerp(a, e, 0.45f) + new float3(0, 0.05f, 0), 0.05f, paint);
            for (int k = 0; k < 5; k++)
            {
                var r = math.lerp(a, e, (k + 0.5f) / 5f);
                for (int s = -1; s <= 1; s += 2)
                {
                    float3 Y(float x, float y, float z) => r + new float3(x, s * y, z);
                    b.Beam(r, Y(0.1f, 0.78f, -0.1f), 0.045f, paint);
                    // the mouldboard: a twisted plate from the share's point up and out over the furrow
                    float3 p0 = Y(-0.08f, 1.02f, 0.35f), p1 = Y(0.3f, 1.0f, -0.12f), p2 = Y(0.06f, 0.62f, 0.02f), p3 = Y(0.42f, 0.66f, -0.45f), p4 = Y(0.62f, 0.9f, -0.62f);
                    var inside = Y(0.8f, 0.8f, 0.4f); b.Face(p0, p1, p3, p2, inside, k % 2 == 0 ? Shine : Steel); b.Face(p1, p4, p3, p3, inside, Shine);
                }
            }
            b.Drum(new float3(-1.35f, -0.62f, -3.7f), 0.32f, 0.1f, 10, Rubber, Steel); b.Beam(new float3(-0.8f, 0f, -3.7f), new float3(-1.3f, -0.6f, -3.7f), 0.045f, paint);
        }

        static void Harrow(Arrays b, Color paint)
        {
            b.Beam(new float3(-0.42f, 0.62f, -1.4f), new float3(-0.42f, 1.15f, -1.6f), 0.05f, paint); b.Beam(new float3(0.42f, 0.62f, -1.4f), new float3(0.42f, 1.15f, -1.6f), 0.05f, paint);
            for (int s = -1; s <= 1; s++) b.Beam(new float3(s * 1.2f, 0.62f, -1.55f), new float3(s * 1.2f, 0.62f, -4.1f), 0.05f, paint);
            for (int row = 0; row < 5; row++)
            {
                float z = -1.7f - row * 0.52f;
                b.Beam(new float3(-2.05f, 0.6f, z), new float3(2.05f, 0.6f, z), 0.045f, paint);
                for (int k = 0; k < 9; k++) { float x = -1.95f + k * 0.48f + (row % 2) * 0.16f; b.Beam(new float3(x, 0.6f, z), new float3(x, 0.3f, z - 0.2f), 0.018f, Dark); b.Beam(new float3(x, 0.3f, z - 0.2f), new float3(x, -0.05f, z + 0.02f), 0.018f, Steel); }
            }
            b.Box(new float3(-2.05f, 0.05f, -1.62f), new float3(2.05f, 0.32f, -1.55f), Dark);   // the levelling board
            for (int k = 0; k < 8; k++) { float a = k * math.PI / 4f; b.Beam(new float3(-2.0f, 0.24f + 0.22f * math.sin(a), -4.45f + 0.22f * math.cos(a)), new float3(2.0f, 0.24f + 0.22f * math.sin(a), -4.45f + 0.22f * math.cos(a)), 0.02f, Steel); }   // the cage roller
            b.Beam(new float3(-2.05f, 0.62f, -4.0f), new float3(-2.05f, 0.24f, -4.45f), 0.03f, paint); b.Beam(new float3(2.05f, 0.62f, -4.0f), new float3(2.05f, 0.24f, -4.45f), 0.03f, paint);
        }

        static void Mower(Arrays b, Color paint)
        {
            b.Hull(0, -1.75f, 1.42f, 0.5f, 0.78f, -2.9f, 1.42f, 0.42f, 0.7f, paint, paint);
            b.Hull(0, -1.7f, 1.45f, 0.12f, 0.5f, -1.75f, 1.45f, 0.5f, 0.52f, Dark, Dark); b.Hull(0, -2.9f, 1.45f, 0.42f, 0.45f, -2.98f, 1.45f, 0.12f, 0.45f, Dark, Dark);
            for (int s = -1; s <= 1; s += 2) b.Hull(s * 1.44f, -1.75f, 0.02f, 0.12f, 0.6f, -2.95f, 0.02f, 0.12f, 0.55f, Dark, Dark);
            b.Beam(new float3(0, 1.1f, -1.4f), new float3(0, 0.76f, -2.2f), 0.07f, paint); b.Box(new float3(-0.25f, 0.76f, -2.4f), new float3(0.25f, 1.0f, -2.0f), Dark);
        }

        /// <summary>A round baler with a wrapping table: the drum in its side plates, a white bale on the table.</summary>
        static void Baler(Arrays b, Color paint)
        {
            b.Beam(new float3(0, 0.62f, -1.0f), new float3(0, 0.75f, -2.9f), 0.09f, Dark);
            b.Drum(new float3(0, 1.28f, -3.7f), 0.98f, 0.72f, 14, paint, paint);
            for (int s = -1; s <= 1; s += 2) { b.Hull(s * 0.86f, -2.75f, 0.12f, 0.6f, 1.75f, -4.6f, 0.12f, 0.6f, 1.95f, paint, paint); b.Hull(s * 0.99f, -3.1f, 0.012f, 0.9f, 1.3f, -4.2f, 0.012f, 0.9f, 1.3f, White, White); }
            b.Drum(new float3(0, 0.38f, -2.7f), 0.24f, 0.95f, 8, Orange, Dark);       // the pick-up
            b.Box(new float3(-0.75f, 0.45f, -6.3f), new float3(0.75f, 0.6f, -4.6f), Dark);
            b.Drum(new float3(0, 1.22f, -5.6f), 0.6f, 0.6f, 14, Net, Net);
            b.Beam(new float3(0.95f, 0.6f, -5.3f), new float3(0.95f, 2.1f, -5.3f), 0.05f, paint); b.Beam(new float3(0.95f, 2.1f, -5.3f), new float3(0f, 2.15f, -5.6f), 0.05f, paint); b.Beam(new float3(-0.75f, 1.0f, -5.5f), new float3(-0.75f, 1.5f, -5.5f), 0.1f, White);
        }

        static void Combine(Arrays b, Color body, Color light)
        {
            // the threshing body, higher at the tank, falling away to the straw hood
            b.Hull(0, 0.35f, 1.42f, 1.0f, 2.95f, -2.2f, 1.42f, 1.0f, 3.0f, body, Dark);
            b.Hull(0, -2.2f, 1.42f, 1.0f, 2.75f, -4.2f, 1.3f, 1.25f, 2.45f, body, body);
            b.Hull(0, -4.2f, 1.2f, 1.1f, 2.4f, -5.0f, 1.05f, 0.95f, 1.75f, light, light);
            b.Hull(0, 0.1f, 1.3f, 2.95f, 3.45f, -2.0f, 1.3f, 2.95f, 3.45f, body, Grain);                              // the tank, full
            for (int s = -1; s <= 1; s += 2) { b.Hull(s * 1.43f, -0.2f, 0.015f, 1.5f, 2.2f, -3.9f, 0.015f, 1.5f, 2.1f, light, light); b.Hull(s * 1.44f, -2.4f, 0.015f, 1.15f, 1.45f, -3.9f, 0.015f, 1.2f, 1.45f, Dark, Dark); }
            b.Beam(new float3(-1.5f, 3.05f, -0.1f), new float3(-1.45f, 2.95f, -4.9f), 0.15f, body);                    // the unloading pipe, folded back
            b.Box(new float3(0.4f, 3.0f, -3.4f), new float3(1.1f, 3.25f, -2.5f), Dark); b.Beam(new float3(1.0f, 3.0f, -2.4f), new float3(1.0f, 3.6f, -2.45f), 0.06f, Steel);
            // the cab in front of the tank
            b.Box(new float3(-0.9f, 1.55f, 0.3f), new float3(0.9f, 1.95f, 1.5f), Dark);
            Cab(b, 0.32f, 1.5f, 0.9f, 0.86f, 1.95f, 3.42f, light, Dark);
            b.Beam(new float3(-1.15f, 0.7f, 0.95f), new float3(-1.0f, 1.9f, 0.6f), 0.05f, Dark); b.Beam(new float3(-1.45f, 0.7f, 0.95f), new float3(-1.3f, 1.9f, 0.6f), 0.05f, Dark);   // the ladder
            // the elevator down to the header, and the header's trough with its dividers
            b.Hull(0, 0.7f, 0.62f, 0.9f, 1.55f, 2.0f, 0.62f, 0.25f, 0.85f, Dark, Dark);
            b.Hull(0, 1.95f, 1.85f, 0.2f, 1.0f, 2.1f, 1.85f, 0.15f, 1.0f, body, body); b.Hull(0, 2.1f, 1.85f, 0.12f, 0.3f, 2.95f, 1.85f, 0.08f, 0.16f, Steel, Steel);
            for (int s = -1; s <= 1; s += 2) { b.Hull(s * 1.87f, 1.95f, 0.04f, 0.12f, 1.0f, 3.1f, 0.03f, 0.08f, 0.55f, body, body); b.Hull(s * 1.87f, 3.1f, 0.03f, 0.08f, 0.5f, 3.75f, 0.01f, 0.08f, 0.14f, light, light); b.Beam(new float3(s * 1.78f, 0.95f, 2.0f), new float3(s * 1.78f, 1.0f, 2.8f), 0.05f, Dark); }
            b.Drum(new float3(0, 0.45f, 2.45f), 0.2f, 1.8f, 8, Steel, Steel);                                            // the auger
            b.Box(new float3(-0.9f, 0.8f, -0.12f), new float3(0.9f, 1.05f, 0.12f), Dark); b.Box(new float3(-1.0f, 0.5f, -3.6f), new float3(1.0f, 0.68f, -3.4f), Dark);
            b.Box(new float3(-0.8f, 3.6f, 0.5f), new float3(-0.66f, 3.76f, 0.64f), Orange);
        }

        /// <summary>The reel about its own axle: six bats with tines.</summary>
        static void Reel(Arrays b)
        {
            b.Beam(new float3(-1.75f, 0, 0), new float3(1.75f, 0, 0), 0.05f, Dark);
            for (int k = 0; k < 6; k++)
            {
                float a = k * math.PI / 3f; var p = new float3(0, math.sin(a), math.cos(a)) * 0.55f;
                b.Beam(p + new float3(-1.72f, 0, 0), p + new float3(1.72f, 0, 0), 0.03f, S(0.75f, 0.2f, 0.12f));
                for (int s = -1; s <= 1; s++) b.Beam(new float3(s * 1.7f, 0, 0), p + new float3(s * 1.7f, 0, 0), 0.02f, Dark);
                for (int t = 0; t < 10; t++) b.Beam(p + new float3(-1.62f + t * 0.36f, 0, 0), p * 1.28f + new float3(-1.62f + t * 0.36f, 0, 0), 0.01f, Steel);
            }
        }

        static void Trailer(Arrays b, Color paint)
        {
            b.Beam(new float3(0, 0.6f, -1.0f), new float3(0, 0.95f, -3.0f), 0.08f, Dark);
            b.Box(new float3(-0.5f, 0.85f, -7.9f), new float3(0.5f, 1.05f, -2.9f), Dark); b.Box(new float3(-0.8f, 0.45f, -5.68f), new float3(0.8f, 0.6f, -5.5f), Dark); b.Box(new float3(-0.8f, 0.45f, -6.88f), new float3(0.8f, 0.6f, -6.7f), Dark);
            b.Hull(0, -2.9f, 1.18f, 1.05f, 2.45f, -7.95f, 1.18f, 1.05f, 2.45f, paint, Grain);
            for (int k = 0; k <= 5; k++) for (int s = -1; s <= 1; s += 2) b.Box(new float3(s * 1.2f - 0.04f, 1.05f, -2.95f - k), new float3(s * 1.2f + 0.04f, 2.5f, -2.87f - k), S(0.18f, 0.32f, 0.22f));
            for (int s = -1; s <= 1; s += 2) b.Box(new float3(s * 1.19f - 0.03f, 2.42f, -7.95f), new float3(s * 1.19f + 0.03f, 2.52f, -2.9f), S(0.18f, 0.32f, 0.22f));
            // the heap of grain over the edge
            b.Hull(0, -3.0f, 1.1f, 2.4f, 2.5f, -5.4f, 0.5f, 2.4f, 2.9f, Grain, Grain); b.Hull(0, -5.4f, 0.5f, 2.4f, 2.9f, -7.85f, 1.1f, 2.4f, 2.5f, Grain, Grain);
        }

        static void Bale(Arrays b, Color round, Color end)
        {
            // Lying on its round side: silage in white film, straw bare.
            b.Drum(new float3(0, 0.6f, 0), 0.62f, 0.6f, 14, round, end);
        }
    }
}
