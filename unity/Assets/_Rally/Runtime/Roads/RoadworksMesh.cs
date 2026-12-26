using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Roads
{
    /// <summary>
    /// The shapes of a roadworks site for the vertex-coloured Rally/Tunnel shader (alpha 1 = a lit lamp) and, for boards and cones, the sign
    /// atlas' shader: all built from boxes, tubes and strips, no makers' names. Positions are metres from the site's middle (x east, z north,
    /// y the world's height).
    /// </summary>
    public static class RoadworksMesh
    {
        public static readonly Color Black = C(0.05f, 0.05f, 0.055f), Rubber = C(0.09f, 0.09f, 0.09f), Steel = C(0.45f, 0.46f, 0.47f), Dark = C(0.16f, 0.17f, 0.18f), Glass = C(0.1f, 0.14f, 0.17f),
            Machine = C(0.93f, 0.62f, 0.07f), Asphalt = C(0.085f, 0.085f, 0.09f), Gravel = C(0.45f, 0.41f, 0.36f), GravelDark = C(0.35f, 0.31f, 0.27f), Line = C(0.9f, 0.9f, 0.88f),
            Tyre = C(0.07f, 0.07f, 0.07f), Amber = new Color(1f, 0.55f, 0.05f, 1f);
        /// <summary>The lorry's cab: one of these by the site's seed.</summary>
        static readonly Color[] Cabs = { C(0.86f, 0.87f, 0.86f), C(0.92f, 0.45f, 0.08f), C(0.13f, 0.28f, 0.5f), C(0.6f, 0.1f, 0.1f) };
        static Color C(float r, float g, float b) => new Color(r, g, b, 0f);

        /// <summary>A place to build at: origin, right, up, forward.</summary>
        public struct Frame
        {
            public float3 O, R, U, F;
            public float3 P(float x, float y, float z) => O + R * x + U * y + F * z;
            public Frame At(float x, float y, float z) { var f = this; f.O = P(x, y, z); return f; }
            /// <summary>Leaned over the right axis: the forward axis goes up by <paramref name="a"/> rad.</summary>
            public Frame Pitch(float a) { var f = this; f.F = F * math.cos(a) + U * math.sin(a); f.U = U * math.cos(a) - F * math.sin(a); return f; }
            public Frame Yaw(float a) { var f = this; f.F = F * math.cos(a) + R * math.sin(a); f.R = R * math.cos(a) - F * math.sin(a); return f; }
            public static readonly Frame Local = new Frame { R = new float3(1, 0, 0), U = new float3(0, 1, 0), F = new float3(0, 0, 1) };
        }

        public sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            public void Quad(float3 a, float3 b, float3 c, float3 d, float3 n, Color col, float4 uv = default)
            {
                int k = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                for (int i = 0; i < 4; i++) { N.Add(n); C.Add(col); }
                UV.Add(new Vector2(uv.x, uv.y)); UV.Add(new Vector2(uv.z, uv.y)); UV.Add(new Vector2(uv.z, uv.w)); UV.Add(new Vector2(uv.x, uv.w));
                if (math.dot(math.cross(b - a, c - a), n) >= 0) { T.Add(k); T.Add(k + 1); T.Add(k + 2); T.Add(k); T.Add(k + 2); T.Add(k + 3); }
                else { T.Add(k); T.Add(k + 2); T.Add(k + 1); T.Add(k); T.Add(k + 3); T.Add(k + 2); }
            }

            /// <summary>A box of w × h × l (right, up, forward) with its middle at the frame's origin; <paramref name="taper"/> narrows the top.</summary>
            public void Box(Frame f, float w, float h, float l, Color col, float taper = 1f)
            {
                float x = w / 2, y = h / 2, z = l / 2;
                float3 V8(int i) { float t = (i & 2) != 0 ? taper : 1f; return f.P((i & 1) != 0 ? x * t : -x * t, (i & 2) != 0 ? y : -y, (i & 4) != 0 ? z * t : -z * t); }
                Quad(V8(0), V8(1), V8(3), V8(2), -f.F, col); Quad(V8(4), V8(5), V8(7), V8(6), f.F, col);
                Quad(V8(0), V8(4), V8(6), V8(2), -f.R, col); Quad(V8(1), V8(5), V8(7), V8(3), f.R, col);
                Quad(V8(2), V8(3), V8(7), V8(6), f.U, col); Quad(V8(0), V8(1), V8(5), V8(4), -f.U, col);
            }

            /// <summary>A round bar from a to b with both ends closed.</summary>
            public void Tube(float3 a, float3 b, float r, int sides, Color col, float r1 = -1f)
            {
                if (r1 < 0) r1 = r;
                var axis = math.normalizesafe(b - a, new float3(0, 1, 0));
                var u = math.normalizesafe(math.cross(axis, math.abs(axis.y) > 0.9f ? new float3(1, 0, 0) : new float3(0, 1, 0)));
                var v = math.cross(axis, u);
                float3 D(int i) { float t = i * 2 * math.PI / sides; return u * math.cos(t) + v * math.sin(t); }
                for (int i = 0; i < sides; i++)
                {
                    float3 d0 = D(i), d1 = D(i + 1);
                    Quad(a + d0 * r, a + d1 * r, b + d1 * r1, b + d0 * r1, math.normalize(d0 + d1), col);
                    if (r > 0.02f) Quad(a, a + d0 * r, a + d1 * r, a, -axis, col);
                    if (r1 > 0.02f) Quad(b, b + d0 * r1, b + d1 * r1, b, axis, col);
                }
            }

            public void Wheel(Frame f, float x, float z, float r, float width) { Tube(f.P(x - width / 2, r, z), f.P(x + width / 2, r, z), r, 12, Tyre); Tube(f.P(x - width / 2 - 0.01f, r, z), f.P(x + width / 2 + 0.01f, r, z), r * 0.5f, 8, Steel); }

            /// <param name="keep">its corners are written again later: it keeps its copy in the heap</param>
            public Mesh ToMesh(string name, bool keep = false, bool uv = false)
            {
                var m = new Mesh { name = name, indexFormat = V.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C);
                if (uv) m.SetUVs(0, UV);
                m.SetTriangles(T, 0, false);
                m.RecalculateBounds();
                if (!keep && !Application.isEditor) m.UploadMeshData(true);
                return m;
            }
        }

        /// <summary>The frame of a place on the site: forward along the axis (or back, <paramref name="way"/> −1), up straight up, on the ground.</summary>
        public static Frame Place(RoadworksSite s, float at, float lat, Func<double2, float, float> ground, int way = 1)
        {
            var p = s.At(at, lat); var t = s.Tangent(at) * way;
            var f = new float3((float)t.x, 0, (float)t.y);
            return new Frame { O = new float3((float)(p.x - s.Mid.x), ground(p, s.RoadY(at)), (float)(p.y - s.Mid.y)), F = f, U = new float3(0, 1, 0), R = new float3(f.z, 0, -f.x) };
        }

        /// <summary>Everything that never moves, in one mesh: the dug-up strip, stop lines, lorry, roller, heap, trailers, legs, the excavator's tracks.</summary>
        /// <param name="snow">height (m) of the snowbank past the shoulder: the lights' stands are set on it</param>
        public static void Static(Builder b, RoadworksSite s, Func<double2, float, float> ground, float snow = 0f)
        {
            Patch(b, s, ground);
            StopLine(b, s, ground, 1); StopLine(b, s, ground, -1);
            foreach (var x in s.Solids())
            {
                var f = Place(s, x.S, x.Lat, ground, x.Kind == WorksSolid.LightB || x.Kind == WorksSolid.BarrierOut ? -1 : 1);
                float w = x.HalfWidth * 2;
                switch (x.Kind)
                {
                    case WorksSolid.Truck: Truck(b, f, w, Cabs[(int)(s.Seed % (ulong)Cabs.Length)]); break;
                    case WorksSolid.Roller: Roller(b, f, w); break;
                    case WorksSolid.Heap: Heap(b, f, w, s.Seed); break;
                    case WorksSolid.Excavator: Tracks(b, f, w); break;
                    case WorksSolid.Panel: PanelFrame(b, f, w); break;
                    case WorksSolid.BarrierIn: case WorksSolid.BarrierOut: Legs(b, f, w); break;
                    default: LightStand(b, f.At(0, snow, 0)); break;
                }
            }
        }

        /// <summary>The dug-up strip in the closed lane, lying on the road: a cut edge of fresh black asphalt round the gravel. Not a hole.</summary>
        static void Patch(Builder b, RoadworksSite s, Func<double2, float, float> ground)
        {
            const float lift = 0.03f, edge = 0.22f, step = 2f;
            int n = math.max(2, (int)math.round((s.PatchTo - s.PatchFrom) / step));
            float3 At(float x, float lat, float up) { var p = s.At(x, lat); return new float3((float)(p.x - s.Mid.x), ground(p, s.RoadY(x)) + up, (float)(p.y - s.Mid.y)); }
            var row = new float[] { s.PatchIn, s.PatchIn + edge, s.PatchOut - edge, s.PatchOut };
            for (int i = 0; i < n; i++)
            {
                float x0 = math.lerp(s.PatchFrom, s.PatchTo, (float)i / n), x1 = math.lerp(s.PatchFrom, s.PatchTo, (float)(i + 1) / n);
                bool end = i == 0 || i == n - 1;
                void Strip(float a, float c, Color col, float up) => b.Quad(At(x0, a, up), At(x0, c, up), At(x1, c, up), At(x1, a, up), new float3(0, 1, 0), col);
                Strip(row[0], row[1], Asphalt, lift); Strip(row[2], row[3], Asphalt, lift);
                Strip(row[1], row[2], end ? Asphalt : GravelDark, lift);
            }
        }

        /// <summary>The white stop line across the lane that waits (N302: 0.5 m wide).</summary>
        static void StopLine(Builder b, RoadworksSite s, Func<double2, float, float> ground, int way)
        {
            float at = way > 0 ? s.LineA : s.LineB, from = 0.2f, to = s.Half - RoadConstants.EdgeInset(s.Half);
            float3 At(float x, float lat) { var p = s.At(x, lat); return new float3((float)(p.x - s.Mid.x), ground(p, s.RoadY(x)) + 0.03f, (float)(p.y - s.Mid.y)); }
            const int n = 3;
            for (int i = 0; i < n; i++)
            {
                float a = way * math.lerp(from, to, (float)i / n), c = way * math.lerp(from, to, (float)(i + 1) / n);
                b.Quad(At(at - 0.25f, a), At(at - 0.25f, c), At(at + 0.25f, c), At(at + 0.25f, a), new float3(0, 1, 0), Line);
            }
        }

        /// <summary>A tipper lorry, 8 m, its cab towards the traffic of the closed lane's far end.</summary>
        static void Truck(Builder b, Frame f, float w, Color cab)
        {
            b.Box(f.At(0, 0.85f, -0.1f), w * 0.4f, 0.3f, 7.4f, Dark);
            foreach (float z in new[] { 2.55f, -1.5f, -2.85f }) foreach (float x in new[] { -1f, 1f }) b.Wheel(f, x * (w / 2 - 0.16f), z, 0.5f, 0.3f);
            var c = f.At(0, 0, 2.95f);
            b.Box(c.At(0, 1.2f, 0), w, 0.9f, 1.9f, cab);
            b.Box(c.At(0, 2.2f, -0.12f), w * 0.98f, 1.15f, 1.6f, cab, 0.92f);
            b.Box(c.At(0, 2.22f, 0.66f), w * 0.86f, 0.75f, 0.1f, Glass, 0.95f);
            foreach (float x in new[] { -1f, 1f }) { b.Box(c.At(x * (w * 0.475f), 2.2f, 0.12f), 0.08f, 0.62f, 0.8f, Glass); b.Box(c.At(x * (w / 2 + 0.06f), 2.1f, 0.85f), 0.1f, 0.4f, 0.18f, Black); b.Box(c.At(x * (w * 0.36f), 1.0f, 0.96f), 0.3f, 0.18f, 0.04f, Line); }
            b.Box(c.At(0, 0.62f, 0.93f), w * 0.98f, 0.3f, 0.16f, Dark);
            var t = f.At(0, 1.75f, -1.35f);
            b.Box(t.At(0, -0.5f, 0), w * 0.9f, 0.12f, 5f, Steel);
            foreach (float x in new[] { -1f, 1f }) { b.Box(t.At(x * (w / 2 - 0.05f), 0, 0), 0.08f, 1.05f, 5f, Machine); for (int k = 0; k < 5; k++) b.Box(t.At(x * (w / 2 - 0.01f), 0, -2.2f + k * 1.1f), 0.06f, 1f, 0.1f, Dark); }
            foreach (float z in new[] { -2.46f, 2.46f }) b.Box(t.At(0, 0, z), w - 0.12f, 1.05f, 0.08f, Machine);
            b.Box(t.At(0, 0.28f, 0), w - 0.2f, 0.2f, 4.7f, Gravel, 0.8f);
        }

        /// <summary>A tandem roller, 2.6 m.</summary>
        static void Roller(Builder b, Frame f, float w)
        {
            foreach (float z in new[] { -0.9f, 0.9f }) b.Tube(f.P(-w / 2, 0.4f, z), f.P(w / 2, 0.4f, z), 0.4f, 14, Steel);
            foreach (float x in new[] { -1f, 1f }) b.Box(f.At(x * (w / 2 - 0.02f), 0.6f, 0), 0.05f, 0.18f, 1.9f, Machine);
            b.Box(f.At(0, 0.95f, 0.75f), w * 0.85f, 0.5f, 0.95f, Machine, 0.9f); b.Box(f.At(0, 0.82f, -0.55f), w * 0.8f, 0.3f, 1f, Machine);
            b.Box(f.At(0, 1.1f, -0.55f), 0.5f, 0.12f, 0.5f, Black); b.Box(f.At(0, 1.35f, -0.8f), 0.5f, 0.45f, 0.08f, Black);
            foreach (float x in new[] { -1f, 1f }) b.Tube(f.P(x * w * 0.38f, 0.9f, -0.9f), f.P(x * w * 0.38f, 2.3f, -0.9f), 0.03f, 6, Dark);
            b.Tube(f.P(-w * 0.38f, 2.3f, -0.9f), f.P(w * 0.38f, 2.3f, -0.9f), 0.03f, 6, Dark);
        }

        /// <summary>A gravel heap: rings of a flat cone, uneven by the seed.</summary>
        static void Heap(Builder b, Frame f, float w, ulong seed)
        {
            const int n = 12;
            var r = new Rally.Core.RallyRandom(seed);
            var rough = new float[n]; for (int i = 0; i < n; i++) rough[i] = r.Range(0.85f, 1.1f);
            var rings = new[] { (1f, -0.05f), (0.72f, 0.5f), (0.38f, 0.95f), (0.1f, 1.15f) };
            float3 P(int ring, int i) { float a = i * 2 * math.PI / n, k = rings[ring].Item1 * rough[(i + ring * 5) % n]; return f.P(math.sin(a) * w * 0.5f * k, rings[ring].Item2, math.cos(a) * 1.9f * k); }
            for (int ring = 0; ring + 1 < rings.Length; ring++)
                for (int i = 0; i < n; i++)
                {
                    float3 p0 = P(ring, i), p1 = P(ring, (i + 1) % n), q1 = P(ring + 1, (i + 1) % n), q0 = P(ring + 1, i);
                    var nn = math.normalizesafe(math.cross(p1 - p0, q0 - p0), f.U); if (nn.y < 0) nn = -nn;
                    b.Quad(p0, p1, q1, q0, nn, ring == 0 ? GravelDark : Gravel);
                    if (ring + 2 == rings.Length) b.Quad(q0, q1, f.P(0, 1.2f, 0), q0, f.U, Gravel);
                }
        }

        /// <summary>The excavator's undercarriage: two crawler tracks and the slewing ring.</summary>
        static void Tracks(Builder b, Frame f, float w)
        {
            foreach (float x in new[] { -1f, 1f })
            {
                float cx = x * (w / 2 - 0.2f);
                b.Box(f.At(cx, 0.36f, 0), 0.4f, 0.66f, 2.4f, Rubber);
                foreach (float z in new[] { -1.2f, 1.2f }) b.Tube(f.P(cx - 0.2f, 0.36f, z), f.P(cx + 0.2f, 0.36f, z), 0.33f, 10, Rubber);
                b.Box(f.At(cx + x * 0.21f, 0.36f, 0), 0.02f, 0.3f, 2.1f, Dark);
            }
            b.Box(f.At(0, 0.55f, 0), w - 0.7f, 0.25f, 1.3f, Dark);
            b.Tube(f.P(0, 0.6f, 0), f.P(0, 0.85f, 0), 0.5f, 12, Dark);
        }

        /// <summary>The excavator's house (turns over the ring at its origin), and the arm in two parts hinged at their origins, bucket on the second.</summary>
        public static Mesh House(float w)
        {
            var b = new Builder(); var f = Frame.Local; w = math.min(w, 1.9f);
            b.Box(f.At(0, 0.12f, -0.15f), w, 0.2f, 2.3f, Dark);
            b.Box(f.At(w * 0.12f, 0.62f, -0.85f), w * 0.76f, 0.85f, 0.95f, Machine, 0.95f); b.Box(f.At(0, 0.45f, -1.2f), w * 0.98f, 0.55f, 0.35f, Dark);
            b.Box(f.At(w * 0.27f, 0.45f, 0.2f), w * 0.4f, 0.5f, 1.1f, Machine);
            var c = f.At(-w * 0.24f, 0, 0.28f);
            b.Box(c.At(0, 0.5f, 0), w * 0.46f, 0.6f, 1.25f, Machine);
            b.Box(c.At(0, 1.2f, 0), w * 0.45f, 0.8f, 1.2f, Glass, 0.94f);
            foreach (float x in new[] { -1f, 1f }) foreach (float z in new[] { -1f, 1f }) b.Tube(c.P(x * w * 0.215f, 0.8f, z * 0.58f), c.P(x * w * 0.205f, 1.62f, z * 0.55f), 0.035f, 5, Machine);
            b.Box(c.At(0, 1.64f, 0), w * 0.46f, 0.08f, 1.22f, Machine);
            return b.ToMesh("Excavator house");
        }

        public const float BoomLength = 2.6f, StickLength = 1.6f;

        public static Mesh Boom()
        {
            var b = new Builder(); var f = Frame.Local;
            b.Box(f.At(0, 0.1f, BoomLength * 0.25f).Pitch(0.25f), 0.24f, 0.32f, BoomLength * 0.56f, Machine); b.Box(f.At(0, 0.12f, BoomLength * 0.74f).Pitch(-0.22f), 0.22f, 0.28f, BoomLength * 0.56f, Machine);
            b.Tube(f.P(0, -0.12f, 0.35f), f.P(0, 0.05f, BoomLength * 0.55f), 0.06f, 6, Steel);
            return b.ToMesh("Excavator boom");
        }

        /// <summary>Stick and bucket: hangs down its local −y.</summary>
        public static Mesh Stick()
        {
            var b = new Builder(); var f = Frame.Local;
            b.Box(f.At(0, -StickLength * 0.45f, 0), 0.18f, StickLength * 1.1f, 0.24f, Machine);
            b.Tube(f.P(0, 0.1f, 0.16f), f.P(0, -StickLength * 0.6f, 0.18f), 0.045f, 6, Steel);
            var k = f.At(0, -StickLength - 0.25f, -0.18f);
            b.Box(k.At(0, 0.05f, 0.22f), 0.7f, 0.5f, 0.06f, Dark); b.Box(k.At(0, -0.22f, 0), 0.7f, 0.06f, 0.5f, Dark);
            foreach (float x in new[] { -1f, 1f }) b.Box(k.At(x * 0.34f, 0.02f, 0), 0.03f, 0.5f, 0.5f, Dark);
            for (int i = -2; i <= 2; i++) b.Box(k.At(i * 0.15f, -0.22f, -0.3f), 0.05f, 0.05f, 0.14f, Steel);
            return b.ToMesh("Excavator stick");
        }

        /// <summary>A round-point shovel 1.22 m long along +z from its grip.</summary>
        public static Mesh Shovel()
        {
            var b = new Builder(); var f = Frame.Local; var wood = C(0.55f, 0.4f, 0.24f);
            b.Tube(f.P(-0.06f, 0, 0), f.P(0.06f, 0, 0), 0.016f, 5, wood); b.Tube(f.P(0, 0, 0), f.P(0, 0, 0.95f), 0.016f, 5, wood);
            b.Box(f.At(0, 0, 1.08f), 0.2f, 0.015f, 0.28f, Steel);
            return b.ToMesh("Shovel");
        }

        /// <summary>The warning trailer's frame; its two barrier boards are faces of the sign atlas (<see cref="PanelBoards"/>).</summary>
        static void PanelFrame(Builder b, Frame f, float w)
        {
            b.Box(f.At(0, 0.55f, 0.35f), w * 0.7f, 0.12f, 2f, Steel); b.Box(f.At(0, 0.55f, 1.65f), 0.1f, 0.1f, 0.8f, Steel);
            foreach (float x in new[] { -1f, 1f }) { b.Wheel(f, x * (w * 0.35f + 0.12f), 0.4f, 0.32f, 0.18f); b.Box(f.At(x * w * 0.42f, 1.55f, -0.6f), 0.07f, 2.3f, 0.07f, Steel); b.Tube(f.P(x * w * 0.42f, 2.6f, -0.6f), f.P(x * w * 0.3f, 0.6f, 0.9f), 0.03f, 5, Steel); b.Tube(f.P(x * w * 0.4f, 2.82f, -0.72f), f.P(x * w * 0.4f, 2.82f, -0.58f), 0.12f, 12, Dark); }
            b.Box(f.At(0, 1.75f, -0.6f), w * 0.9f, 1.05f, 0.04f, C(0.6f, 0.61f, 0.6f));
            b.Box(f.At(0, 2.72f, -0.6f), w * 0.98f, 0.06f, 0.08f, Steel);
        }
        /// <summary>Heights of the panel's two boards (their middles) over its ground, and how far behind the frame's origin they face the traffic.</summary>
        public static readonly float[] PanelBoards = { 2.45f, 0.95f };
        public const float PanelFace = -0.64f;

        static void Legs(Builder b, Frame f, float w)
        {
            int n = math.max(2, (int)math.ceil(w / 1.6f) + 1);
            for (int i = 0; i < n; i++)
            {
                float x = math.lerp(-w / 2 + 0.2f, w / 2 - 0.2f, (float)i / (n - 1));
                b.Box(f.At(x, 0.55f, 0), 0.06f, 1.1f, 0.06f, Steel); b.Box(f.At(x, 0.05f, 0), 0.24f, 0.1f, 0.75f, Rubber);
            }
        }
        /// <summary>Middles of a barrier's two boards over the ground.</summary>
        public static readonly float[] BarrierBoards = { 0.95f, 0.45f };

        /// <summary>The stand of a temporary light round its pole (World/Signals draws pole, head and lamps): a weighted box with the battery, two wheels.</summary>
        static void LightStand(Builder b, Frame f)
        {
            b.Box(f.At(0, 0.12f, 0), 0.8f, 0.12f, 1f, Dark);
            b.Box(f.At(0, 0.43f, 0.22f), 0.5f, 0.5f, 0.42f, Machine);
            b.Box(f.At(0, 0.7f, 0.22f), 0.54f, 0.05f, 0.46f, Dark);
            foreach (float x in new[] { -1f, 1f }) b.Wheel(f, x * 0.42f, 0.35f, 0.17f, 0.08f);
            foreach (float x in new[] { -1f, 1f }) b.Tube(f.P(x * 0.3f, 0.15f, -0.4f), f.P(0, 1.2f, 0), 0.02f, 5, Steel);
        }

        // ---- boards and cones (sign atlas material; vertex alpha 1 = the face from the atlas) ----

        /// <summary>A part (mm: x, y, w, h) of the works sheet (SignCatalog.WorksSheet) as uv: left, bottom, right, top.</summary>
        static float4 Uv(SignAtlas.Face f, float4 mm)
        {
            var a = f.UvOrigin; var d = f.UvPerMm;
            return new float4(a.x + mm.x * d.x, a.y + (mm.y + mm.w) * d.y, a.x + (mm.x + mm.z) * d.x, a.y + mm.y * d.y);
        }

        /// <summary>A plate w × h with its middle at the frame's origin, read from −F (<paramref name="front"/>) and from +F (<paramref name="back"/>).</summary>
        static void Plate(Builder b, Frame f, float w, float h, float4 front, float4 back)
        {
            const float d = 0.015f;
            b.Quad(f.P(-w / 2, -h / 2, -d), f.P(w / 2, -h / 2, -d), f.P(w / 2, h / 2, -d), f.P(-w / 2, h / 2, -d), -f.F, Color.white, front);
            b.Quad(f.P(w / 2, -h / 2, d), f.P(-w / 2, -h / 2, d), f.P(-w / 2, h / 2, d), f.P(w / 2, h / 2, d), f.F, Color.white, back);
            var rim = C(0.5f, 0.5f, 0.5f);
            b.Quad(f.P(-w / 2, -h / 2, -d), f.P(-w / 2, h / 2, -d), f.P(-w / 2, h / 2, d), f.P(-w / 2, -h / 2, d), -f.R, rim);
            b.Quad(f.P(w / 2, -h / 2, -d), f.P(w / 2, h / 2, -d), f.P(w / 2, h / 2, d), f.P(w / 2, -h / 2, d), f.R, rim);
            b.Quad(f.P(-w / 2, h / 2, -d), f.P(w / 2, h / 2, -d), f.P(w / 2, h / 2, d), f.P(-w / 2, h / 2, d), f.U, rim);
        }

        /// <summary>A temporary 930 barrier board <paramref name="w"/> m long: an odd number of fields of about half a metre, red at both ends.</summary>
        public static void BarrierBoard(Builder b, Frame f, float w, SignAtlas.Face sheet)
        {
            int n = math.max(3, (int)math.round(w / 0.5f) | 1);
            for (int i = 0; i < n; i++)
            {
                var uv = Uv(sheet, (i & 1) == 0 ? SignCatalog.SheetRed : SignCatalog.SheetYellow);
                Plate(b, f.At(-w / 2 + (i + 0.5f) * w / n, 0, 0), w / n, 0.25f, uv, uv);
            }
        }

        /// <summary>A 906 board on its rubber foot; forward is the site's axis: read along it one passes on the left, against it on the right.</summary>
        public static void Board(Builder b, Frame f, SignAtlas.Face sheet)
        {
            b.Box(f.At(0, 0.06f, 0), 0.34f, 0.12f, 0.7f, Rubber, 0.85f);
            Plate(b, f.At(0, 0.68f, 0), 0.25f, 1f, Uv(sheet, SignCatalog.SheetLeft), Uv(sheet, SignCatalog.SheetRight));
        }

        /// <summary>A 75 cm cone (940) on its square foot.</summary>
        public static void Cone(Builder b, Frame f, SignAtlas.Face sheet, int sides)
        {
            b.Box(f.At(0, 0.02f, 0), 0.38f, 0.04f, 0.38f, C(0.75f, 0.2f, 0.08f));
            var uv = Uv(sheet, SignCatalog.SheetCone);
            for (int i = 0; i < sides; i++)
            {
                float a = i * 2 * math.PI / sides, c = (i + 1) * 2 * math.PI / sides;
                float3 D(float t) => f.R * math.cos(t) + f.F * math.sin(t);
                float3 lo = f.P(0, 0.03f, 0), hi = f.P(0, 0.75f, 0);
                b.Quad(lo + D(a) * 0.14f, lo + D(c) * 0.14f, hi + D(c) * 0.03f, hi + D(a) * 0.03f, math.normalize(D(a) + D(c) + f.U * 0.3f), Color.white, uv);
            }
        }
    }
}
