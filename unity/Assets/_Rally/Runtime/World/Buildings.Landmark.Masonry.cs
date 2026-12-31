using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    public static partial class Buildings
    {
        /// <summary>House.shader's facade use 4 as a landmark material (262144 × 16): old masonry. UV2.x is the stones' size (m), the trim colour the mortar; under 0.05 m worn
        /// plaster, the trim colour the brick that shows through.</summary>
        public const byte MasonryUse = 16;

        /// <summary>Old stone buildings with measured heights (Akershus, tasks/plan_20261227_akershus.md): walls of rough stone with worn plaster over it, crow-stepped gables, tower caps and
        /// spires, single windows, and ramparts that hold the ground behind them.</summary>
        sealed partial class LmCtx
        {
            const uint RoughStone = 0x91887a, Mortar = 0xb9b2a4, OldBrick = 0xa06e58, Coping = 0x8a8478;
            float stoneTo; bool arcade;
            /// <summary>For the collider: a rampart's back and crown too.</summary>
            public bool Solid;

            void Masonry(float2 a0, float2 a1, float b0, float b1, float t0, float t1, float3 n, float len, float stone, uint rgb, uint second, float lean = 0)
            {
                B.P1 = new float4(WallCode(MasonryUse), second, 0, 0);
                B.P2 = new half4((half)stone, (half)0f, (half)len, (half)(-1f));
                float u = math.frac(math.abs(a0.x * 0.37f + a0.y * 0.73f)) * 16f;   // another stretch of the pattern on each wall
                var o = n.xz * lean;
                Quad(P(a0 + o, b0), P(a1 + o, b1), P(a1, t1), P(a0, t0), new float2(u, b0), new float2(u + len, b1), new float2(u + len, t1), new float2(u, t0), n, rgb);
            }

            /// <summary>A wall of a part with <see cref="LandmarkPart.StoneTo"/>: stone below, plaster above.</summary>
            void OldWall(float2 a0, float2 a1, float y0, float t0, float t1, float3 n, float len, uint rgb)
            {
                float s0 = math.clamp(stoneTo, y0, t0), s1 = math.clamp(stoneTo, y0, t1);
                if (math.max(s0, s1) > y0 + 0.05f) Masonry(a0, a1, y0, y0, s0, s1, n, len, s.Stone, RoughStone, Mortar);
                if (t0 > s0 + 0.05f || t1 > s1 + 0.05f) Masonry(a0, a1, s0, s1, t0, t1, n, len, 0.01f, rgb, OldBrick);
            }

            /// <summary>A crow-stepped gable on the wall a0 → a1 from the eaves up: 0.4 m over the roof, 0.6 m thick.</summary>
            void SteppedGable(float2 a0, float2 a1, float yE, float yTop, uint rgb)
            {
                const int K = 6;   // steps on each side, the top one shared
                float len = math.distance(a0, a1), dx = len / (2 * K - 1), rise = (yTop - yE) / (K - 0.5f);
                var d = (a1 - a0) / len; var n = new float2(d.y, -d.x); var inn = -n * 0.6f;
                float Y(int i) => yE + rise * (math.min(i, 2 * K - 2 - i) + 0.75f) + 0.4f;
                B.P1 = new float4(WallCode(MasonryUse), OldBrick, 0, 0); B.P2 = new half4((half)0.01f, (half)0f, (half)len, (half)(-1f));
                for (int side = 0; side < (lod == 0 ? 2 : 1); side++)
                {
                    face.Clear(); fuv.Clear();
                    void Add(float x, float y) { face.Add(P(a0 + d * x + (side == 1 ? inn : 0), y)); fuv.Add(new float2(x, y)); }
                    Add(0, yE);
                    for (int i = 0; i < 2 * K - 1; i++) { Add(i * dx, Y(i)); Add((i + 1) * dx, Y(i)); }
                    Add(len, yE);
                    Face(face, fuv, new float3(n.x, 0, n.y) * (side == 0 ? 1 : -1), rgb);
                }
                if (lod > 0) return;
                for (int i = 0; i < 2 * K - 1; i++)
                {
                    float2 p0 = a0 + d * (i * dx), p1 = p0 + d * dx; float y = Y(i), l = i == 0 ? yE : Y(i - 1), h = i == 2 * K - 2 ? yE : Y(i + 1);
                    Quad(P(p0, y), P(p1, y), P(p1 + inn, y), P(p0 + inn, y), 0, new float2(dx, 0), new float2(dx, 0.6f), new float2(0, 0.6f), new float3(0, 1, 0), Coping);
                    if (l < y) Quad(P(p0, l), P(p0, y), P(p0 + inn, y), P(p0 + inn, l), 0, new float2(0, 1), new float2(0.6f, 1), new float2(0.6f, 0), new float3(-d.x, 0, -d.y), rgb);
                    if (h < y) Quad(P(p1, h), P(p1, y), P(p1 + inn, y), P(p1 + inn, h), 0, new float2(0, 1), new float2(0.6f, 1), new float2(0.6f, 0), new float3(d.x, 0, d.y), rgb);
                }
            }

            /// <summary>A tower's cap: the bands between its rings, metal standing seams, the lantern an arcade.</summary>
            void Turned(LandmarkTurn t)
            {
                int m = t.RY.Length / 2, step = lod == 2 && t.Sides > 4 ? 2 : 1, sides = t.Sides / step;
                for (int j = 0; j + 1 < m; j++)
                {
                    float r0 = t.RY[2 * j], y0 = t.RY[2 * j + 1], r1 = t.RY[2 * j + 2], y1 = t.RY[2 * j + 3]; bool arcade = j == t.Arcade;
                    for (int i = 0; i < sides; i++)
                    {
                        float2 Dir(int k) { float q = math.radians(t.Turn) + 2 * math.PI * k / sides; return new float2(math.sin(q), math.cos(q)); }
                        float2 d0 = Dir(i + 1), d1 = Dir(i), mid = math.normalize(d0 + d1);   // clockwise by compass: the outside on the right
                        var n = math.normalizesafe(new float3(mid.x * (y1 - y0), r0 - r1, mid.y * (y1 - y0)));
                        float w = math.distance(d0, d1), h = math.max(y1 - y0, 0.01f);
                        B.P1 = arcade ? new float4(WallCode(0) + 32 * 3, trim, h, 0) : new float4(RoofCode(0, false), trim, 0, 0);
                        B.P2 = new half4((half)(arcade ? 3f : 0f), (half)0f, (half)(w * r0), (half)(arcade ? -1f : 0f));
                        face.Clear(); fuv.Clear();
                        face.Add(P(t.C + d0 * r0, y0)); face.Add(P(t.C + d1 * r0, y0)); fuv.Add(0); fuv.Add(new float2(w * r0, 0));
                        face.Add(P(t.C + d1 * r1, y1)); fuv.Add(new float2(w * r1, h));
                        if (r1 > 0.02f) { face.Add(P(t.C + d0 * r1, y1)); fuv.Add(new float2(0, h)); }
                        Face(face, fuv, n, t.Rgb[j]);
                    }
                }
            }

            /// <summary>
            /// Windows. On an old wall each its own face of dark glass, 12 cm in front of it (depth precision across the harbour); with a <see cref="LandmarkOpenings.Frame"/> the whole row is one
            /// strip of the wall and the shader draws the windows, their surrounds and the lamps behind them.
            /// </summary>
            void Opening(LandmarkOpenings o)
            {
                float2 e = o.B - o.A; float len = math.length(e); var d = e / len; var n = new float2(d.y, -d.x); var n3 = new float3(n.x, 0, n.y);
                if (o.Frame != 0)
                {
                    const float M = 0.35f;
                    var a0 = o.A + n * 0.08f; var a1 = o.B + n * 0.08f; float y0 = o.Y - M, y1 = o.Y + o.H + M;
                    B.P1 = new float4(WallCode(MasonryUse), o.Frame, o.H, o.Shape == 1 ? -o.W : o.W); B.P2 = new half4((half)0.01f, (half)0f, (half)len, (half)(-len / o.N));
                    Quad(P(a0, y0), P(a1, y0), P(a1, y1), P(a0, y1), new float2(0, -M), new float2(len, -M), new float2(len, o.H + M), new float2(0, o.H + M), n3, o.Wall);
                    return;
                }
                if (lod > 0) return;
                B.P1 = new float4(WallCode(1), 0x6d675c, 0, 0); B.P2 = new half4((half)3f, (half)0f, (half)o.W, (half)(-1f));
                float ku = (o.W > 0.9f ? 2.5f : 1.25f) / o.W, kv = math.max(2.5f, math.round(o.H / 0.8f) * 2.5f) / o.H, r = o.W * 0.5f;   // House.shader's glass: a bar every 1.25 × 2.5 of UV
                for (int i = 0; i < o.N; i++)
                {
                    var c = math.lerp(o.A, o.B, (i + 0.5f) / o.N) + n * 0.12f;
                    face.Clear(); fuv.Clear();
                    void Add(float x, float y) { face.Add(P(c + d * x, o.Y + y)); fuv.Add(new float2(x * ku + 0.625f, y * kv + 1.25f)); }
                    if (o.Shape == 2) for (int k = 0; k < 12; k++) { float q = 2 * math.PI * k / 12; Add(r * math.cos(q), o.H * 0.5f + r * math.sin(q)); }
                    else
                    {
                        Add(-r, 0); Add(r, 0);
                        if (o.Shape == 0) { Add(r, o.H); Add(-r, o.H); }
                        else for (int k = 0; k <= 4; k++) { float q = math.PI * k / 4; Add(r * math.cos(q), o.H - r + r * math.sin(q)); }
                    }
                    Face(face, fuv, n3, 0x4a4f52);
                }
            }

            /// <summary>
            /// A rampart with measured heights (<see cref="LandmarkWall.Foot"/>, <see cref="LandmarkWall.Crown"/>): the stone face stands on the line and leans out 1:10 to its foot outside, the
            /// crown is turf running back into the ground it holds, the back closes it where that ground is drawn lower.
            /// </summary>
            void MeasuredWall(LandmarkWall w)
            {
                int n = w.Line.Length;
                float2 Right(int i)   // the outside at a corner: the mean of its two walls, long enough to keep both crowns' width
                {
                    float2 a = i > 0 ? math.normalizesafe(w.Line[i] - w.Line[i - 1]) : 0, b = i < n - 1 ? math.normalizesafe(w.Line[i + 1] - w.Line[i]) : 0;
                    var d = math.normalizesafe(a + b, b); var r = new float2(d.y, -d.x);
                    return i > 0 && i < n - 1 ? r / math.max(math.dot(r, new float2(b.y, -b.x)), 0.5f) : r;
                }
                for (int i = 0; i + 1 < n; i++)
                {
                    float2 a = w.Line[i], b = w.Line[i + 1], ra = Right(i), rb = Right(i + 1); float len = math.distance(a, b), ya = w.Crown[i], yb = w.Crown[i + 1];
                    if (len < 0.3f) continue;
                    float2 fa = a + ra * (ya - w.Foot[i]) * WallLean, fb = b + rb * (yb - w.Foot[i + 1]) * WallLean, ba = a - ra * w.Top, bb = b - rb * w.Top;
                    float ga = math.min(w.Foot[i] - 1f, Foot(fa, 1f)), gb = math.min(w.Foot[i + 1] - 1f, Foot(fb, 1f));
                    var d = (b - a) / len; var nn = math.normalize(new float3(d.y, WallLean, -d.x));
                    B.P1 = new float4(WallCode(MasonryUse), Mortar, 0, 0); B.P2 = new half4((half)(s.Stone < 0.42f ? s.Stone : 0.45f), (half)0f, (half)len, (half)(-1f));
                    float u = math.frac(math.abs(a.x * 0.37f + a.y * 0.73f)) * 16f;
                    Quad(P(fa, ga), P(fb, gb), P(b, yb), P(a, ya), new float2(u, ga), new float2(u + len, gb), new float2(u + len, yb), new float2(u, ya), nn, RoughStone);
                    if (lod > 0 && !Solid) continue;   // from afar only the face shows
                    Quad(P(bb, gb), P(ba, ga), P(ba, ya), P(bb, yb), new float2(u, gb), new float2(u + len, ga), new float2(u + len, ya), new float2(u, yb), -nn, RoughStone);
                    B.P1 = new float4(2 + 128 * HouseStyles.Turf + 16384, 0x5d7a3e, 0, 0); B.P2 = new half4((half)0f, (half)0f, (half)len, (half)0f);
                    Quad(P(a, ya), P(b, yb), P(bb, yb), P(ba, ya), 0, new float2(len, 0), new float2(len, w.Top), new float2(0, w.Top), new float3(0, 1, 0), 0x5d7a3e);
                    for (int e = 0; e < 2; e++)   // its ends, also at a gate
                    {
                        if (e == 0 ? i > 0 : i + 1 < n - 1) continue;
                        float2 q0 = e == 0 ? ba : fb, q1 = e == 0 ? fa : bb, q2 = e == 0 ? a : bb, q3 = e == 0 ? ba : b; float g = e == 0 ? ga : gb, y = e == 0 ? ya : yb, x = math.distance(q0, q1);
                        B.P1 = new float4(WallCode(MasonryUse), Mortar, 0, 0); B.P2 = new half4((half)(s.Stone < 0.42f ? s.Stone : 0.45f), (half)0f, (half)x, (half)(-1f));
                        Quad(P(q0, g), P(q1, g), P(q2, y), P(q3, y), new float2(0, g), new float2(x, g), new float2(x, y), new float2(0, y), new float3(d.x, 0, d.y) * (e == 0 ? -1 : 1), RoughStone);
                    }
                }
            }
        }
    }
}
