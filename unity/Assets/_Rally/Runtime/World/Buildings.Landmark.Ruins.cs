using System;
using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>Ruins and small modern buildings of the landmark records (tasks/plan_20261231_ruins_and_toilets.md): free-standing broken walls with their doorways, bent concrete plates, paved
    /// terraces, levelled ground, and ramparts without measured heights.</summary>
    public static partial class Buildings
    {
        /// <summary>The largest cell the near ground is drawn in (Clipmap: 7 rings from 2 m).</summary>
        public const float FootReachM = 64f;
        const float FootMaxM = 20f;

        static void AddPads(BuildingSet set, LandmarkSpec spec, float2 anchor, Func<float2, float> ground)
        {
            foreach (var p in spec.Pads)
                set.Pads.Add(new CarveSegment { A = anchor + p.A, B = anchor + p.B, Ha = float.IsNaN(p.Ha) ? ground(anchor) : p.Ha, Hb = float.IsNaN(p.Hb) ? ground(anchor) : p.Hb, HalfWidth = p.Half, Shoulder = p.Shoulder });
        }

        /// <summary>
        /// A rampart whose heights nobody measured for us (<see cref="LandmarkWall.Hold"/>): at each of its points the foot is the ground 2 m outside and the crown is level with the ground 6 m inside,
        /// at least Hold m over the foot. The outside is on the line's right (OSM's rule for city walls).
        /// </summary>
        public static LandmarkWall[] HoldsGround(LandmarkWall[] walls, double2 anchor, Func<Rally.Core.Utm33, float> ground)
        {
            float G(float2 q) => ground(new Rally.Core.Utm33(anchor.x + q.x, anchor.y + q.y));
            var r = (LandmarkWall[])walls.Clone();
            for (int k = 0; k < r.Length; k++)
            {
                if (r[k].Hold <= 0) continue;
                var line = r[k].Line; int n = line.Length; var foot = new float[n]; var crown = new float[n]; bool closed = math.distance(line[0], line[n - 1]) < 0.1f;
                for (int i = 0; i < n; i++)
                {
                    float2 a = i > 0 ? math.normalizesafe(line[i] - line[i - 1]) : closed ? math.normalizesafe(line[0] - line[n - 2]) : 0, b = i < n - 1 ? math.normalizesafe(line[i + 1] - line[i]) : closed ? math.normalizesafe(line[1] - line[0]) : 0;
                    var d = math.normalizesafe(a + b, math.any(b != 0) ? b : a); var right = new float2(d.y, -d.x);
                    foot[i] = G(line[i] + right * 2f); crown[i] = math.max(G(line[i] - right * 6f) + 0.8f, foot[i] + r[k].Hold);
                }
                r[k].Foot = foot; r[k].Crown = crown;
            }
            return r;
        }

        /// <summary>A ruined wall as a box to its greatest height, for the collider: its doorways are for people.</summary>
        static LandmarkPart RuinBox(LandmarkRuin r)
        {
            var d = math.normalizesafe(r.B - r.A); var inn = new float2(-d.y, d.x) * r.Thick; float h = 0; for (int i = 1; i < r.Top.Length; i += 2) h = math.max(h, r.Top[i]);
            return new LandmarkPart { Ring = new[] { r.A, r.B, r.B + inn, r.A + inn }, MinH = -2, H = h, Solid = true };
        }

        sealed partial class LmCtx
        {
            float lowest = float.NaN;

            /// <summary>How far down a wall goes at a point (above the sea); <paramref name="less"/>: how far under the ground there when the record is not <see cref="LandmarkSpec.Deep"/>.</summary>
            float Foot(float2 q, float less)
            {
                float own = Gl(q); if (!s.Deep) return own - less;
                if (float.IsNaN(lowest))
                {
                    float2 lo = 0, hi = 0; void Take(float2 p) { lo = math.min(lo, p); hi = math.max(hi, p); }
                    foreach (var p in s.Parts) foreach (var c in p.Ring) Take(c);
                    foreach (var r in s.Ruins) { Take(r.A); Take(r.B); }
                    foreach (var w in s.Walls) foreach (var c in w.Line) Take(c);
                    foreach (var b in s.Bodies) foreach (var c in b.P) Take(c.xz);
                    foreach (var v in s.Paving) { foreach (var c in v.Left) Take(c); foreach (var c in v.Right) Take(c); }
                    lo -= FootReachM; hi += FootReachM; lowest = float.MaxValue; const float Step = 16;
                    for (float y = lo.y; y < hi.y + Step; y += Step) for (float x = lo.x; x < hi.x + Step; x += Step) lowest = math.min(lowest, Gl(new float2(x, y)));
                }
                return math.max(math.min(own, lowest) - 2f, own - FootMaxM);
            }

            const uint CutStone = 0xa8a194;

            /// <summary>The next faces' material: rubble, or flat cut stone.</summary>
            void Stones(float len, bool cut)
            {
                B.P1 = new float4(WallCode(cut ? (byte)0 : MasonryUse), Mortar, cut ? 50 : 0, 0); B.P2 = new half4((half)(cut ? 3f : s.Stone), (half)0f, (half)len, (half)(-1f));
            }

            /// <summary>A free-standing broken wall, in columns between the steps of its crown and the edges of its openings.</summary>
            void Ruin(LandmarkRuin r)
            {
                float len = math.distance(r.A, r.B); var d = (r.B - r.A) / len; var n2 = new float2(d.y, -d.x); var n = new float3(n2.x, 0, n2.y); float ga = s.Asl ? 0 : s.OneBase ? BaseG() : Gl(r.A), gb = s.Asl ? 0 : s.OneBase ? ga : Gl(r.B), g = (ga + gb) / 2; float Rise(float x) => math.lerp(ga, gb, x / len) - g;   // the ground along the wall
                float foot = math.min(Foot(r.A, 4), Foot(r.B, 4)), u0 = math.frac(math.abs(r.A.x * 0.37f + r.A.y * 0.73f)) * 16f;
                var gaps = lod < 2 && r.Gaps != null ? r.Gaps : Array.Empty<float>(); int Arch = lod == 0 ? 4 : 2;
                var cuts = new List<float> { 0, len }; int tops = r.Top.Length / 2; float End(int i) => i + 1 < tops ? r.Top[2 * i + 2] : len; float Falls(int i) => math.lerp(r.Top[2 * i], End(i), 0.6f);   // a step of the crown is level for 0.6 of its length, then breaks off to the next
                for (int i = 0; i + 1 < tops; i++) { cuts.Add(Falls(i)); cuts.Add(End(i)); }
                for (int i = 0; i < gaps.Length; i += 4) for (int k = 0; k <= Arch; k++) cuts.Add(gaps[i] + gaps[i + 1] * k / Arch);
                cuts.Sort();
                float Crown(float x) { int k = 0; for (int i = 0; i < tops; i++) if (r.Top[2 * i] <= x) k = i; float h = r.Top[2 * k + 1]; return g + Rise(x) + (k + 1 < tops && x > Falls(k) ? math.lerp(h, r.Top[2 * k + 3], (x - Falls(k)) / (End(k) - Falls(k))) : h); }
                // Cut stones round an opening, on both faces, 2 cm proud of the rubble.
                void Surround(float from, float w, float low, float spring)
                {
                    const float Wide = 0.24f; float rad = w / 2; Stones(w, true);
                    for (int side = 0; side < 2; side++)
                    {
                        var o = side == 0 ? n2 * 0.02f : -n2 * (r.Thick + 0.02f); var no = side == 0 ? n : -n; float3 At(float x, float y) => P(r.A + d * x + o, y);
                        void Piece(float2 a, float2 b, float2 c, float2 e) => Quad(At(a.x, a.y), At(b.x, b.y), At(c.x, c.y), At(e.x, e.y), a - new float2(0, g - 20), b - new float2(0, g - 20), c - new float2(0, g - 20), e - new float2(0, g - 20), no, CutStone);
                        Piece(new float2(from - Wide, low), new float2(from, low), new float2(from, spring), new float2(from - Wide, spring)); Piece(new float2(from + w, low), new float2(from + w + Wide, low), new float2(from + w + Wide, spring), new float2(from + w, spring));
                        for (int k = 0; k < 2 * Arch; k++)
                        {
                            float q0 = math.PI * k / (2 * Arch), q1 = math.PI * (k + 1) / (2 * Arch); float2 c = new float2(from + rad, spring), u0 = new float2(math.cos(q0), math.sin(q0)), u1 = new float2(math.cos(q1), math.sin(q1));
                            Piece(c + u0 * rad, c + u0 * (rad + Wide), c + u1 * (rad + Wide), c + u1 * rad);
                        }
                    }
                }
                void Side(float x0, float x1, float b0, float b1, float t0, float t1)
                {
                    Stones(len, r.Ashlar);
                    for (int side = 0; side < 2; side++)
                    {
                        var o = side == 0 ? 0 : -n2 * r.Thick; float2 a0 = r.A + d * x0 + o, a1 = r.A + d * x1 + o;
                        Quad(P(a0, b0), P(a1, b1), P(a1, t1), P(a0, t0), new float2(u0 + x0, b0 - g), new float2(u0 + x1, b1 - g), new float2(u0 + x1, t1 - g), new float2(u0 + x0, t0 - g), side == 0 ? n : -n, r.Ashlar ? CutStone : RoughStone);
                    }
                }
                void Across(float x, float b, float t, float dir, bool cut)   // a face through the wall at x, seen from the side dir points to
                {
                    if (t < b + 0.05f) return;
                    Stones(r.Thick, cut); var a0 = r.A + d * x; var a1 = a0 - n2 * r.Thick;
                    Quad(P(a0, b), P(a1, b), P(a1, t), P(a0, t), new float2(0, b - g), new float2(r.Thick, b - g), new float2(r.Thick, t - g), new float2(0, t - g), new float3(d.x, 0, d.y) * dir, cut ? CutStone : RoughStone);
                }
                void Over(float x0, float x1, float y0, float y1, float up, bool cut)
                {
                    Stones(x1 - x0, cut); float2 a0 = r.A + d * x0, a1 = r.A + d * x1, o = -n2 * r.Thick;
                    Quad(P(a0, y0), P(a1, y1), P(a1 + o, y1), P(a0 + o, y0), new float2(x0, 0), new float2(x1, 0), new float2(x1, r.Thick), new float2(x0, r.Thick), new float3(0, up, 0), cut ? CutStone : RoughStone);
                }
                Across(0, foot, Crown(0), -1, r.Ashlar); Across(len, foot, Crown(len), 1, r.Ashlar);
                for (int c = 0; c + 1 < cuts.Count; c++)
                {
                    float x0 = cuts[c], x1 = cuts[c + 1]; if (x1 - x0 < 0.01f) continue;
                    float mid = (x0 + x1) / 2, t0 = Crown(x0), t1 = Crown(x1); int gap = -1; for (int i = 0; i < gaps.Length; i += 4) if (mid > gaps[i] && mid < gaps[i] + gaps[i + 1]) gap = i;
                    Over(x0, x1, t0, t1, 1, r.Ashlar);
                    if (gap < 0) { Side(x0, x1, foot, foot, t0, t1); continue; }
                    float from = gaps[gap], w = gaps[gap + 1], sill = g + Rise(from + w / 2) + gaps[gap + 2], rad = w / 2, spring = sill + gaps[gap + 3] - rad;
                    float A(float x) => math.min(spring + math.sqrt(math.max(0, rad * rad - (x - from - rad) * (x - from - rad))), Crown(x));
                    if (gaps[gap + 2] > 0.05f) { Side(x0, x1, foot, foot, sill, sill); Over(x0, x1, sill, sill, 1, true); }
                    Side(x0, x1, A(x0), A(x1), t0, t1); Over(x0, x1, A(x0), A(x1), -1, true);
                    if (x0 < from + 0.01f) Across(from, gaps[gap + 2] > 0.05f ? sill : foot, spring, 1, true);
                    if (x1 > from + w - 0.01f) Across(from + w, gaps[gap + 2] > 0.05f ? sill : foot, spring, -1, true);
                    if (!r.Ashlar && x0 < from + 0.01f) Surround(from, w, gaps[gap + 2] > 0.05f ? sill : foot, spring);
                }
            }

            /// <summary>Twice as many points: a round curve through the section's (Catmull-Rom).</summary>
            static float[] Smooth(float[] q)
            {
                int n = q.Length / 2; var r = new float[4 * n - 2]; float2 At(int i) { i = math.clamp(i, 0, n - 1); return new float2(q[2 * i], q[2 * i + 1]); }
                for (int i = 0; i < n; i++)
                {
                    r[4 * i] = q[2 * i]; r[4 * i + 1] = q[2 * i + 1]; if (i == n - 1) break;
                    var m = (9 * (At(i) + At(i + 1)) - At(i - 1) - At(i + 2)) / 16; r[4 * i + 2] = m.x; r[4 * i + 3] = m.y;
                }
                return r;
            }

            /// <summary>A gateway: a frame that stands out from the wall, its arch dark.</summary>
            void Gate(LandmarkGate w)
            {
                var o = math.normalizesafe(w.Dir); var d = new float2(-o.y, o.x); var n = new float3(o.x, 0, o.y); float y = math.min(Gl(w.At), Gl(w.At + o)) - 0.3f, h = w.Width / 2, W = h + 0.5f, top = y + w.Height + 0.8f, foot = math.min(y - 1, Foot(w.At, 1));   // d: left to right seen from outside
                float2 a = w.At + o * 0.5f - d * W, b = w.At + o * 0.5f + d * W, back = -o * 1.6f; const uint Cut = 0xa39c8d;
                B.P1 = new float4(WallCode(MasonryUse), Mortar, 0, 0); B.P2 = new half4((half)0.6f, (half)0f, (half)(2 * W), (half)(-1f));
                Quad(P(a, foot), P(b, foot), P(b, top), P(a, top), new float2(0, -1), new float2(2 * W, -1), new float2(2 * W, top - y), new float2(0, top - y), n, Cut);
                Quad(P(b, foot), P(b + back, foot), P(b + back, top), P(b, top), new float2(0, -1), new float2(1.6f, -1), new float2(1.6f, top - y), new float2(0, top - y), new float3(d.x, 0, d.y), Cut);
                Quad(P(a, foot), P(a + back, foot), P(a + back, top), P(a, top), new float2(0, -1), new float2(1.6f, -1), new float2(1.6f, top - y), new float2(0, top - y), new float3(-d.x, 0, -d.y), Cut);
                Quad(P(a, top), P(b, top), P(b + back, top), P(a + back, top), new float2(0, 0), new float2(2 * W, 0), new float2(2 * W, 1.6f), new float2(0, 1.6f), new float3(0, 1, 0), Cut);
                B.P1 = new float4(WallCode(0), trim, 50, 0); B.P2 = new half4((half)3f, (half)0f, (half)4f, (half)(-1f)); face.Clear(); fuv.Clear();
                void Add(float x, float up) { face.Add(P(w.At + o * 0.54f + d * x, y + up)); fuv.Add(new float2(x + 20, up + 20)); }
                Add(-h, 0); Add(h, 0); for (int k = 0; k <= 6; k++) Add(h * math.cos(math.PI * k / 6), w.Height - h + h * math.sin(math.PI * k / 6));
                Face(face, fuv, n, 0x1c1a18);
            }

            void Frosted() { B.P1 = new float4(WallCode(MasonryUse), trim, 0, 0); B.P2 = new half4((half)(-1f), (half)0f, (half)1f, (half)0f); }   // House.shader: size below 0

            /// <summary>A bent plate of concrete with a frosted glass room under it.</summary>
            void Sweep(LandmarkSweep w)
            {
                if (lod == 0) w.Section = Smooth(w.Section);
                float down = Foot(w.At, 1.2f) - (s.Asl ? 0 : BaseG());
                {
                    var q = new float[w.Section.Length + 4]; Array.Copy(w.Section, 0, q, 2, w.Section.Length); int e = q.Length;   // both ends straight down
                    q[0] = q[2]; q[1] = math.min(q[3], down); q[e - 2] = q[e - 4]; q[e - 1] = math.min(q[e - 3], down); w.Section = q;
                }
                float az = math.radians(w.Az); var d = new float2(math.sin(az), math.cos(az)); var side = new float2(d.y, -d.x); float g = s.Asl ? 0 : BaseG(); int n = w.Section.Length / 2, step = lod == 2 ? 2 : 1;
                float2 S(int i) => new float2(w.Section[2 * i], w.Section[2 * i + 1]);
                float2 In(int i)   // the inner side of the plate: to the right of the section's direction
                {
                    var t = math.normalizesafe(S(math.min(i + 1, n - 1)) - S(math.max(i - 1, 0))); return S(i) + new float2(t.y, -t.x) * w.Thick;
                }
                float3 At(float2 q, float across) => P(w.At + d * q.x + side * across, g + q.y);
                float h = w.Width / 2; uint edge = w.Under != 0 ? w.Under : w.Rgb;
                B.P1 = new float4(WallCode(0), trim, 50, 0); B.P2 = new half4((half)3f, (half)0f, (half)w.Width, (half)(-1f));
                for (int i = 0; i + 1 < n; i += step)
                {
                    int j = math.min(i + step, n - 1); float2 a = S(i), b = S(j), ia = In(i), ib = In(j), t = math.normalizesafe(b - a); var up = new float3(d.x * -t.y, t.x, d.y * -t.y); float l = math.distance(a, b), u = i * 0.7f + 1;
                    Quad(At(a, -h), At(b, -h), At(b, h), At(a, h), new float2(0, u), new float2(l, u), new float2(l, u + w.Width), new float2(0, u + w.Width), up, w.Rgb);
                    Quad(At(ia, -h), At(ib, -h), At(ib, h), At(ia, h), new float2(0, u), new float2(l, u), new float2(l, u + w.Width), new float2(0, u + w.Width), -up, edge);
                    foreach (int k in new[] { -1, 1 }) Quad(At(a, k * h), At(b, k * h), At(ib, k * h), At(ia, k * h), new float2(0, u), new float2(l, u), new float2(l, u + w.Thick), new float2(0, u + w.Thick), new float3(side.x, 0, side.y) * k, edge);
                }
                if (lod == 0 && w.Joints != 0)
                    for (int i = 3; i + 3 < n; i += 2)
                    {
                        float2 t = math.normalizesafe(S(i + 1) - S(i - 1)), o = new float2(-t.y, t.x) * 0.015f, a = S(i) + o - t * 0.025f, b = S(i) + o + t * 0.025f;
                        Quad(At(a, -h), At(b, -h), At(b, h), At(a, h), new float2(0, 1), new float2(0.05f, 1), new float2(0.05f, 1 + w.Width), new float2(0, 1 + w.Width), new float3(d.x * -t.y, t.x, d.y * -t.y), w.Joints);
                    }
                if (w.Glass.y <= w.Glass.x) return;
                float Under(float x) { float y = 0; for (int i = 0; i + 1 < n; i++) { float2 a = In(i), b = In(i + 1); if (a.x < b.x && x >= a.x && x <= b.x) y = math.max(y, math.lerp(a.y, b.y, (x - a.x) / (b.x - a.x))); } return y; }
                const int Bays = 4; float gh = h - w.Glass.z;
                for (int k = 0; k < Bays; k++)
                {
                    float x0 = math.lerp(w.Glass.x, w.Glass.y, k / (float)Bays), x1 = math.lerp(w.Glass.x, w.Glass.y, (k + 1) / (float)Bays), y0 = Under(x0), y1 = Under(x1);
                    foreach (int e in new[] { -1, 1 })
                    {
                        var no = new float3(side.x, 0, side.y) * e; Frosted();
                        Quad(At(new float2(x0, down), e * gh), At(new float2(x1, down), e * gh), At(new float2(x1, y1), e * gh), At(new float2(x0, y0), e * gh), new float2(0, 1), new float2(1, 1), new float2(1, 1 + y1), new float2(0, 1 + y0), no, w.GlassRgb);
                        if (lod == 0) { B.P1 = new float4(WallCode(0), trim, 50, 0); B.P2 = new half4((half)3f, (half)0f, (half)1f, (half)(-1f)); }
                        if (lod == 0) foreach (float x in new[] { x0, x1 - 0.07f }) Quad(At(new float2(x, 0), e * (gh + 0.05f)), At(new float2(x + 0.07f, 0), e * (gh + 0.05f)), At(new float2(x + 0.07f, math.min(Under(x), Under(x + 0.07f))), e * (gh + 0.05f)), At(new float2(x, math.min(Under(x), Under(x + 0.07f))), e * (gh + 0.05f)), new float2(0, 1), new float2(0.07f, 1), new float2(0.07f, 3), new float2(0, 3), no, w.FrameRgb);
                    }
                }
                Frosted();
                foreach (float x in new[] { w.Glass.x, w.Glass.y })
                    Quad(At(new float2(x, down), -gh), At(new float2(x, down), gh), At(new float2(x, Under(x)), gh), At(new float2(x, Under(x)), -gh), new float2(0, 1), new float2(2 * gh, 1), new float2(2 * gh, 4), new float2(0, 4), new float3(d.x, 0, d.y) * (x == w.Glass.x ? -1 : 1), w.GlassRgb);
            }

            /// <summary>A body of flat faces.</summary>
            void Body(LandmarkBody b)
            {
                B.P1 = new float4(WallCode(0), trim, 50, 0); B.P2 = new half4((half)3f, (half)0f, (half)4f, (half)(-1f)); float g = s.Asl ? 0 : BaseG(); float3 c = 0; foreach (var p in b.P) c += p / b.P.Length;
                // A corner in the ground under another one goes straight down; a leaning wall's stays where it is.
                float3 At(int i) { var p = b.P[i]; if (s.Deep && !b.Thin && p.y < 0) foreach (var o in b.P) if (o.y > p.y && math.distance(o.xz, p.xz) < 0.05f) { p.y = math.min(p.y, Foot(p.xz, 1.2f) - g); break; } return p; }
                for (int k = 0; k < b.F.Length; k++)
                {
                    var f = b.F[k]; float3 a = At(f[0]), n = math.normalizesafe(math.cross(At(f[1]) - a, At(f[2]) - a)); if (math.dot(n, a - c) < 0) n = -n;
                    var u = math.abs(n.y) > 0.9f ? new float3(1, 0, 0) : math.normalize(new float3(-n.z, 0, n.x)); var v = math.cross(n, u);
                    for (int side = 0; side < (b.Thin ? 2 : 1); side++)
                    {
                        face.Clear(); fuv.Clear();
                        foreach (int i in f) { var p = At(i); face.Add(P(p.xz, g + p.y)); fuv.Add(new float2(math.dot(p - a, u) + 20, math.dot(p - a, v) + 20)); }
                        Face(face, fuv, side == 0 ? n : -n, b.Rgb[k]);
                    }
                }
            }

            /// <summary>A paved strip, 0.1 m over its levelled ground, with an edge all round.</summary>
            void Paved(LandmarkPaving v)
            {
                B.P1 = new float4(WallCode(0), trim, 50, 0); B.P2 = new half4((half)3f, (half)0f, (half)4f, (half)(-1f)); int n = v.Left.Length;
                for (int i = 0; i + 1 < n; i++)
                {
                    float2 a = v.Left[i], b = v.Left[i + 1], c = v.Right[i + 1], e = v.Right[i]; float y0 = v.Y[i] + 0.1f, y1 = v.Y[i + 1] + 0.1f;
                    Quad(P(a, y0), P(b, y1), P(c, y1), P(e, y0), a + 200, b + 200, c + 200, e + 200, new float3(0, 1, 0), v.Rgb);
                    void Edge(float2 p, float2 q, float yp, float yq, float2 inside) { var t = math.normalizesafe(q - p); var o = new float3(t.y, 0, -t.x); if (math.dot(o.xz, p - inside) < 0) o = -o; float l = math.distance(p, q); Quad(P(p, math.min(yp - 0.8f, Foot(p, 0.8f))), P(q, math.min(yq - 0.8f, Foot(q, 0.8f))), P(q, yq), P(p, yp), new float2(0, 1), new float2(l, 1), new float2(l, 1.8f), new float2(0, 1.8f), o, v.Rgb); }
                    Edge(a, b, y0, y1, e); Edge(e, c, y0, y1, a); if (i == 0) Edge(a, e, y0, y0, b); if (i == n - 2) Edge(b, c, y1, y1, a);
                }
            }
        }
    }
}
