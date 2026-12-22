using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Traffic
{
    /// <summary>
    /// The skin of a traffic body: one small texture per type, painted in code when the type is first drawn (nothing in the build). It carries
    /// what would cost triangles: window outlines with pillars, shut lines, handles, grille, lamps and plate. Being a mip-mapped picture it
    /// fades out with distance instead of flickering, and every level of <see cref="VehicleMesh"/> shares it, so a change of level does not show.
    /// Channels: colour = paint × r + g (both already weighted, so no edge brightens where the picture is filtered), b gloss (0 matt; in a lamp:
    /// 1 the lamp, 0 its indicator), a lamp lens.
    /// </summary>
    public static class VehicleSkin
    {
        /// <summary>The layout's size; a skin of another size is the same picture at another scale.</summary>
        public const int Layout = 512;

        /// <summary>A part of the picture: pixels (x, y, w, h) showing the metres (a0..a1, b0..b1).</summary>
        public struct Area
        {
            public int X, Y, W, H; public float A0, A1, B0, B1;
            public float2 Px(float a, float b) => new float2(X + (a - A0) / (A1 - A0) * W, Y + (b - B0) / (B1 - B0) * H);
            public Vector4 Uv(float a, float b, float lamp)
            {
                var p = Px(a, b);
                p = math.clamp(p, new float2(X + 0.5f, Y + 0.5f), new float2(X + W - 0.5f, Y + H - 0.5f));
                return new Vector4(lamp, 1, p.x / Layout, p.y / Layout);
            }
        }

        /// <summary>Where a body's points lie in its skin: the side (z, y), nose and tail (metres round from the centre line, y), and from above (z, x).</summary>
        public sealed class Map
        {
            public readonly Area SideA, FrontA, RearA, TopA, PlateA;
            public Map(VehicleShape s)
            {
                float half = s.T.Length * 0.5f + 0.02f, h = s.T.Height + 0.03f;
                SideA = new Area { X = 0, Y = 0, W = 512, H = 200, A0 = -half, A1 = half, B0 = 0.1f, B1 = h };
                FrontA = new Area { X = 0, Y = 200, W = 256, H = 208, A0 = -0.04f, A1 = 1.42f, B0 = 0.1f, B1 = s.T.BonnetHeight + 0.12f };
                RearA = new Area { X = 256, Y = 200, W = 256, H = 208, A0 = -0.04f, A1 = 1.42f, B0 = 0.1f, B1 = h };
                TopA = new Area { X = 0, Y = 408, W = 512, H = 84, A0 = -half, A1 = half, B0 = -0.04f, B1 = s.W + 0.02f };
                PlateA = new Area { X = 4, Y = 495, W = 104, H = 16, A0 = 0, A1 = 1, B0 = 0, B1 = 1 };
            }
            public Vector4 Side(float z, float y) => SideA.Uv(z, y, 0);
            public Vector4 Front(float s, float y, float lamp) => FrontA.Uv(s, y, lamp);
            public Vector4 Rear(float s, float y, float lamp) => RearA.Uv(s, y, lamp);
            public Vector4 Top(float z, float x) => TopA.Uv(z, x, 0);
            /// <summary>A plate's corner: <paramref name="side"/> −1 its left end as read, 1 its right.</summary>
            public Vector4 Plate(float side, float up) => PlateA.Uv(side * 0.5f + 0.5f, up, 0);
        }

        /// <summary>What a stroke leaves: the share where the instance's paint shows, the shade (of the paint, or the part's own grey), gloss, lens (0..1).</summary>
        struct Ink
        {
            public float R, G, B, A;
            public Ink(float r, float g, float b, float a = 0) { R = r * g; G = (1 - r) * g; B = r > 0.5f ? g : b; A = a; }
        }
        static readonly Ink Pane = new Ink(0, 0.035f, 1), Frame = new Ink(0, 0.03f, 0.35f), Plastic = new Ink(0, 0.055f, 0), Hole = new Ink(0, 0.012f, 0), Gap = new Ink(1, 0.16f, 0),
            Housing = new Ink(0, 0.05f, 1), Lens = new Ink(0, 0.85f, 1, 1), Turn = new Ink(0, 0.55f, 0, 1), RedGlass = new Ink(0, 0.35f, 1, 0.42f), RedLens = new Ink(0, 0.6f, 1, 1), Chrome = new Ink(0, 0.55f, 0.6f);

        sealed class Canvas
        {
            public readonly int N; readonly Color32[] px; readonly float k; Area r;
            readonly List<float2> q = new List<float2>(), q2 = new List<float2>(); readonly List<int> row = new List<int>();
            public Canvas(Color32[] px, int n) { this.px = px; N = n; k = n / (float)Layout; }
            public Canvas In(Area a) { r = a; return this; }

            void Blend(int i, in Ink c, float a)
            {
                var o = px[i];
                px[i] = new Color32((byte)(o.r + (c.R * 255f - o.r) * a + 0.5f), (byte)(o.g + (c.G * 255f - o.g) * a + 0.5f), (byte)(o.b + (c.B * 255f - o.b) * a + 0.5f), (byte)(o.a + (c.A * 255f - o.a) * a + 0.5f));
            }

            /// <summary>A filled polygon (metres), its corners cut round <paramref name="round"/> times.</summary>
            public void Poly(in Ink c, int round, params Vector2[] p)
            {
                Path(p, round, true);
                Paint(c, 0f, true);
            }

            /// <summary>A line <paramref name="width"/> metres wide; under one pixel it is drawn fainter instead.</summary>
            public void Line(in Ink c, float width, int round, bool closed, params Vector2[] p)
            {
                Path(p, round, closed);
                Paint(c, width * 0.5f * (r.W * k) / (r.A1 - r.A0), closed);
            }

            void Path(Vector2[] p, int round, bool closed)
            {
                q.Clear();
                foreach (var v in p) q.Add(r.Px(v.x, v.y) * k);
                for (int it = 0; it < math.min(round * 2, 3); it++)
                {
                    q2.Clear();
                    int n = q.Count; float cut = round > 1 ? 0.27f : it == 0 ? 0.13f : 0.25f;
                    for (int i = 0; i < n; i++)
                    {
                        if (!closed && (i == 0 || i == n - 1)) { q2.Add(q[i]); continue; }
                        q2.Add(math.lerp(q[i], q[(i + n - 1) % n], cut)); q2.Add(math.lerp(q[i], q[(i + 1) % n], cut));
                    }
                    q.Clear(); q.AddRange(q2);
                }
            }

            void Paint(in Ink c, float halfPx, bool closed)
            {
                bool line = halfPx > 0; float faint = 1f;
                if (line && halfPx < 0.5f) { faint = halfPx * 2f; halfPx = 0.5f; }
                float2 lo = 1e9f, hi = -1e9f;
                foreach (var v in q) { lo = math.min(lo, v); hi = math.max(hi, v); }
                int x0 = math.max((int)(lo.x - halfPx - 1), (int)(r.X * k)), x1 = math.min((int)(hi.x + halfPx + 2), (int)((r.X + r.W) * k));
                int y0 = math.max((int)(lo.y - halfPx - 1), (int)(r.Y * k)), y1 = math.min((int)(hi.y + halfPx + 2), (int)((r.Y + r.H) * k));
                int n = q.Count;
                for (int y = y0; y < y1; y++)
                {
                    // Only the edges that pass this row: the others are too far away to matter and never cross it.
                    row.Clear();
                    for (int i = closed ? 0 : 1; i < n; i++)
                    {
                        float a = q[i > 0 ? i - 1 : n - 1].y, b = q[i].y;
                        if (math.min(a, b) - halfPx - 1f <= y + 0.5f && math.max(a, b) + halfPx + 1f >= y + 0.5f) row.Add(i);
                    }
                    if (row.Count == 0) continue;
                    for (int x = x0; x < x1; x++)
                    {
                        float px_ = x + 0.5f, py = y + 0.5f, d2 = 1e18f; bool inside = false;
                        for (int e = 0; e < row.Count; e++)
                        {
                            int i = row[e], j = i > 0 ? i - 1 : n - 1;
                            float ax = q[j].x, ay = q[j].y, ex = q[i].x - ax, ey = q[i].y - ay, wx = px_ - ax, wy = py - ay;
                            float t = math.saturate((wx * ex + wy * ey) / math.max(ex * ex + ey * ey, 1e-9f));
                            float dx = wx - ex * t, dy = wy - ey * t; d2 = math.min(d2, dx * dx + dy * dy);
                            if (ay > py != q[i].y > py && px_ < ex * (py - ay) / ey + ax) inside = !inside;
                        }
                        float d = math.sqrt(d2);
                        float cover = line ? halfPx + 0.5f - d : inside ? 0.5f + d : 0.5f - d;
                        if (cover > 0) Blend(y * N + x, c, math.min(cover, 1f) * faint);
                    }
                }
            }

            /// <summary>Darkens the paint over a height range (dirt-free shade where little sky reaches).</summary>
            public void Shade(float b0, float g0, float b1, float g1)
            {
                int y0 = (int)(r.Y * k), y1 = (int)((r.Y + r.H) * k);
                for (int y = y0; y < y1; y++)
                {
                    float b = r.B0 + (y + 0.5f - y0) / (y1 - y0) * (r.B1 - r.B0), g = math.lerp(g0, g1, math.saturate((b - b0) / (b1 - b0)));
                    for (int x = (int)(r.X * k); x < (int)((r.X + r.W) * k); x++) { var c = px[y * N + x]; c.r = (byte)(c.r * g); px[y * N + x] = c; }
                }
            }
        }

        static Vector2 V(float a, float b) => new Vector2(a, b);
        static Vector2[] Rect(float a0, float b0, float a1, float b1) => new[] { V(a0, b0), V(a1, b0), V(a1, b1), V(a0, b1) };

        /// <summary>Paints the skin into <paramref name="px"/>, <paramref name="n"/> × <paramref name="n"/> (512, or 256 on a phone), bottom row
        /// first, one part per step: no step is long enough to be felt.</summary>
        public static IEnumerable<bool> Steps(VehicleType t, Color32[] px, int n)
        {
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 0, 255, 0);
            var c = new Canvas(px, n); var s = new VehicleShape(t); var m = new Map(s);
            Side(c.In(m.SideA), s); yield return true;
            Front(c.In(m.FrontA), s); yield return true;
            Rear(c.In(m.RearA), s); yield return true;
            Top(c.In(m.TopA), s); Plate(c.In(m.PlateA), t);
        }

        /// <summary>The whole skin at once (pictures, tests).</summary>
        public static Color32[] Pixels(VehicleType t, int n)
        {
            var px = new Color32[n * n];
            foreach (var _ in Steps(t, px, n)) { }
            return px;
        }

        static bool Clad(VehicleType t) => t.Tail == TailKind.Box || t.Clearance >= 0.18f;

        static void Side(Canvas c, VehicleShape s)
        {
            var t = s.T; float fa = t.FrontAxleZ, ra = t.RearAxleZ, zf = t.Length * 0.5f, sill = s.Sill, belt = t.BonnetHeight, R = s.ArchR;
            c.Shade(sill, 0.72f, sill + 0.16f, 1f);
            // Under the tail and nose bumpers the dark trim of the ends runs on.
            if (Clad(t))
            {
                c.Poly(Plastic, 0, Rect(-zf, sill - 0.1f, zf, sill + (s.Box ? 0.10f : 0.12f)));
                foreach (float z in new[] { fa, ra })
                {
                    var a = new Vector2[12];
                    for (int i = 0; i < 12; i++) { float w = math.PI * i / 11f; a[i] = V(z + (R + 0.06f) * math.cos(w), s.WheelY + (R + 0.055f) * math.sin(w)); }
                    c.Poly(Plastic, 0, a);
                    c.Poly(Plastic, 0, Rect(z - R - 0.06f, sill - 0.1f, z + R + 0.06f, s.WheelY + 0.01f));
                }
            }
            else c.Poly(Plastic, 0, Rect(ra + R, sill - 0.1f, fa - R, sill + 0.045f));

            // The windows: from the windscreen pillar to the rear one, between the belt line and the roof rail.
            float gt = s.HighRoof ? 0.56f : s.Box ? 0.80f : 0.86f, gb = 0.075f;
            float A(float g) => s.SideFrontZ(g) - 0.055f;                                         // behind the windscreen pillar
            float seat = s.Box ? fa - 1.00f : fa - 0.475f * t.Wheelbase - 0.10f;                    // the pillar behind the front seats
            float D(float g) => s.SideBackZ(g) + (t.Tail == TailKind.Hatch ? 0.20f : t.Tail == TailKind.Fastback ? 0.16f : 0.13f);
            float Y(float z, float g) => s.SideY(z, g);
            float rearDoor = ra + 0.24f;
            Vector2 P(float z, float g) => V(z, Y(z, g));
            float zb0 = s.Box ? seat + 0.02f : D(gb), zb1 = s.Box ? seat + 0.02f : math.min(D(gt), seat - 0.4f);
            float mid = (A(gt) + zb1) * 0.5f;
            float corner = t.Tail == TailKind.Fastback ? 0.28f : gb + 0.03f;
            var dlo = s.Box
                ? new[] { P(A(gb), gb), P(A(gt), gt), P(mid, gt), P(zb1, gt), P(zb0, gb) }
                : new[] { P(A(gb), gb), P(A((gb + gt) * 0.5f), (gb + gt) * 0.5f), P(A(gt), gt), P(mid, gt + 0.015f), P(zb1, gt - 0.02f), P(D(corner), corner), P(D(gb) + 0.05f, gb) };
            c.Line(Frame, 0.055f, 1, true, dlo);
            c.Poly(Pane, 1, dlo);
            // Seats and head rests behind the glass, a shade lighter; then the pillars between the panes.
            void SeatAt(float z) { if (Y(z, gb) > 0) c.Poly(new Ink(0, 0.055f, 1), 2, V(z - 0.10f, Y(z, 0.05f)), V(z + 0.10f, Y(z, 0.05f)), V(z + 0.04f, Y(z, 0.34f)), V(z + 0.02f, Y(z, 0.58f)), V(z - 0.10f, Y(z, 0.58f)), V(z - 0.13f, Y(z, 0.34f))); }
            SeatAt(seat + 0.16f);
            if (!s.Box) SeatAt(math.max(ra + 0.42f, seat - 0.86f));
            void Pillar(float z, float w, float lean) => c.Poly(Frame, 0, P(z + w, gb - 0.02f), P(z + w * 0.9f + lean, gt + 0.03f), P(z - w * 0.9f + lean, gt + 0.03f), P(z - w, gb - 0.02f));
            if (!s.Box)
            {
                Pillar(seat, 0.055f, -0.03f);
                if (rearDoor - 0.12f > D(gb) + 0.12f) Pillar(rearDoor - 0.05f, 0.028f, -0.07f);
            }
            // Shut lines and handles.
            const float W = 0.013f;
            float low = sill + (Clad(t) ? 0.13f : 0.06f), front = math.min(fa - R - 0.10f, s.SideFrontZ(0f) + 0.10f);
            float lineTop = Y(front, 0.0f);
            void Handle(float z, float y)
            {
                c.Poly(new Ink(1, 0.45f, 0), 2, Rect(z - 0.10f, y - 0.030f, z + 0.10f, y + 0.012f));
                c.Poly(new Ink(1, 1f, 0), 2, Rect(z - 0.095f, y - 0.008f, z + 0.095f, y + 0.016f));
            }
            float hy = belt - 0.13f;
            c.Line(Gap, W, 1, false, V(front + 0.03f, lineTop), V(front, belt - 0.25f), V(front - 0.02f, low + 0.1f), V(front - 0.05f, low), V(seat - 0.02f, low), V(seat - 0.02f, Y(seat, gb)));
            Handle(seat + 0.15f, hy);
            if (!s.Box)
            {
                float archTop = s.WheelY + R + 0.03f;
                c.Line(Gap, W, 1, false, V(seat - 0.02f, low), V(ra + R + 0.16f, low), V(ra + R + 0.08f, s.WheelY + 0.12f), V(ra + R * 0.72f, archTop - 0.10f), V(rearDoor + 0.02f, archTop + 0.04f), V(rearDoor - 0.06f, belt - 0.05f), V(rearDoor - 0.07f, Y(rearDoor, gb)));
                Handle(rearDoor + 0.19f, hy + 0.01f);
                // The filler flap (or charge port) on the rear wing.
                float zf2 = ra - R * 0.35f;
                if (t.Tail != TailKind.Bed) c.Line(new Ink(1, 0.35f, 0), 0.008f, 1, true, Rect(zf2 - 0.08f, belt - 0.20f, zf2 + 0.08f, belt - 0.05f));
                if (t.Tail == TailKind.Bed) c.Line(Gap, 0.02f, 0, false, V(s.TailRoofZ - 0.03f, low), V(s.TailRoofZ - 0.03f, belt + 0.03f));
            }
            else
            {
                // The cab door's rear edge runs on up; a sliding door behind it with its rail; panel seams.
                float roof = t.Height - 0.16f;
                c.Line(Gap, W, 0, false, V(seat - 0.02f, low), V(seat - 0.02f, roof));
                float slide = seat - 0.05f - (s.HighRoof ? 1.25f : 0.80f);
                c.Line(Gap, W, 0, false, V(slide, low), V(slide, roof));
                c.Line(new Ink(1, 0.25f, 0), 0.03f, 0, false, V(slide, belt + 0.02f), V(math.max(-zf + 0.15f, slide - 1.3f), belt + 0.02f));
                Handle(seat - 0.22f, hy);
                c.Line(new Ink(1, 0.75f, 0), 0.02f, 0, false, V(slide - 0.1f, belt + 0.18f), V(-zf + 0.12f, belt + 0.18f));
                c.Line(new Ink(1, 0.80f, 0), 0.02f, 0, false, V(slide - 0.1f, roof - 0.10f), V(-zf + 0.12f, roof - 0.10f));
                if (s.HighRoof) for (int i = 1; i <= 2; i++) { float z = math.lerp(slide, -zf + 0.1f, i / 3f); c.Line(new Ink(1, 0.80f, 0), 0.02f, 0, false, V(z, belt + 0.18f), V(z, roof - 0.10f)); }
                c.Poly(Plastic, 0, Rect(-zf + 0.1f, sill + 0.24f, fa - R - 0.12f, sill + 0.31f));
            }
            // A crease above the sill, and the roof ditch.
            if (!Clad(t)) c.Line(new Ink(1, 0.80f, 0), 0.02f, 1, false, V(ra + R + 0.10f, sill + 0.16f), V(fa - R - 0.10f, sill + 0.13f));
        }

        static void Front(Canvas c, VehicleShape s)
        {
            var t = s.T; float sill = s.Sill, top = s.EdgeY(0), w = s.Arc(1f, true);
            bool old = t.Tail == TailKind.Notch, ev = t.ClosedFront;
            c.Shade(sill, 0.6f, sill + 0.14f, 1f);
            c.Poly(Plastic, 0, Rect(-0.1f, 0, 1.5f, sill + (Clad(t) ? 0.13f : 0.05f)));
            float lamp = ev ? 0.085f : old ? 0.15f : s.Box ? 0.20f : 0.13f, y1 = top - (ev ? 0.10f : 0.055f), y0 = y1 - lamp;
            float in0 = s.Arc(ev ? 0.50f : 0.56f, true), out0 = s.Arc(1f, true) - (old ? 0.13f : 0.02f);
            // The lower opening, with the plate's bar left in it.
            float o1 = s.PlateFrontY - 0.075f, o0 = sill + 0.035f;
            c.Poly(Hole, 1, V(-0.3f, o0), V(s.Arc(0.62f, true), o0), V(s.Arc(0.70f, true), o0 + 0.05f), V(s.Arc(0.60f, true), o1), V(-0.3f, o1));
            for (int i = 0; i < 2; i++) c.Line(new Ink(0, 0.05f, 0), 0.012f, 0, false, V(0, math.lerp(o0, o1, (i + 1) / 3f)), V(s.Arc(0.6f, true), math.lerp(o0, o1, (i + 1) / 3f)));
            if (!ev)
            {
                // The grille between the lamps: a wide opening with bars and a thin bright frame; no maker's shape.
                float g0 = s.PlateFrontY + 0.085f, g1 = y1 - 0.015f, gw = old ? in0 - 0.05f : s.Arc(0.50f, true), gl = gw * (old ? 1f : 0.80f);
                var g = new[] { V(-0.3f, g0), V(gl, g0), V(gw, (g0 + g1) * 0.5f + 0.02f), V(gw, g1), V(-0.3f, g1) };
                c.Line(Chrome, 0.026f, old ? 0 : 1, true, g);
                c.Poly(Hole, old ? 0 : 1, g);
                int bars = math.max(2, (int)((g1 - g0) / 0.05f));
                for (int i = 1; i < bars; i++) { float y = math.lerp(g0, g1, i / (float)bars); c.Line(new Ink(0, 0.09f, 0.2f), 0.014f, 0, false, V(0, y), V(gl, y)); }
            }
            else c.Line(new Ink(1, 0.55f, 0), 0.012f, 1, false, V(0, y0 - 0.05f), V(in0, y0 - 0.05f), V(in0 + 0.14f, y0 - 0.12f), V(in0 + 0.20f, sill + 0.15f));
            // The lamp: a dark housing, two projectors, a light line; the indicator at its outer end.
            float rise = old || s.Box ? 0f : 0.035f, ix = old ? out0 - 0.02f : out0 - 0.15f;
            Vector2[] L(float a0, float a1, float b0, float b1) => new[] { V(a0, b0), V(a1, b0 + rise * 1.4f), V(a1, b1 + rise), V(a0, b1) };
            c.Poly(new Ink(1, 0.3f, 0), old ? 0 : 1, L(in0 - 0.012f, out0 + 0.012f, y0 - 0.012f, y1 + 0.012f));
            c.Poly(Housing, old ? 0 : 1, L(in0, out0, y0, y1));
            if (old)
            {
                c.Poly(new Ink(0, 0.62f, 1, 0.55f), 0, Rect(in0 + 0.015f, y0 + 0.015f, ix, y1 - 0.015f));
                c.Poly(Lens, 2, Rect(in0 + 0.05f, y0 + 0.03f, ix - 0.05f, y1 - 0.03f));
                c.Poly(Turn, 0, Rect(ix + 0.015f, y0 + 0.01f, out0 + 0.07f, y1 - 0.01f));
            }
            else
            {
                float cy = (y0 + y1) * 0.5f + rise * 0.35f, r = lamp * (ev ? 0.30f : 0.27f);
                foreach (float u in new[] { 0.28f, 0.58f })
                {
                    float x = math.lerp(in0, ix, u) + 0.02f, yy = cy + rise * (u - 0.3f) - (ev ? 0.008f : 0.012f);
                    c.Poly(new Ink(0, 0.32f, 1, 0.12f), 2, Rect(x - r * 1.5f, yy - r * 1.35f, x + r * 1.5f, yy + r * 1.35f));
                    c.Poly(Lens, 2, Rect(x - r * 1.05f, yy - r, x + r * 1.05f, yy + r));
                }
                c.Line(new Ink(0, 0.95f, 1, 0.8f), 0.016f, 0, false, V(in0 + 0.02f, y1 - 0.016f), V(ix, y1 - 0.014f + rise * 0.8f));
                c.Poly(Turn, 1, V(ix + 0.012f, y0 + 0.02f + rise), V(out0 - 0.03f, y0 + 0.03f + rise * 1.4f), V(out0 - 0.03f, y1 - 0.02f + rise * 0.9f), V(ix + 0.012f, y1 - 0.02f + rise * 0.7f));
                if (t.LightBar) c.Line(new Ink(0, 0.8f, 1, 0.55f), 0.018f, 0, false, V(-0.05f, y1 - 0.02f), V(in0, y1 - 0.018f));
                // The air curtain slot (a fog lamp's place) low at the corner.
                float fx = s.Arc(0.80f, true);
                if (!s.Box) c.Poly(Hole, 1, V(fx, sill + 0.14f), V(fx + 0.12f, sill + 0.15f), V(fx + 0.10f, sill + 0.30f), V(fx + 0.03f, sill + 0.28f));
            }
            // The bonnet's shut line and the bumper's.
            c.Line(Gap, 0.013f, 0, false, V(-0.05f, top - 0.022f), V(in0, top - 0.022f), V(w - 0.1f, top + 0.01f));
            if (old) c.Poly(Plastic, 0, Rect(-0.1f, s.PlateFrontY - 0.06f, 1.5f, s.PlateFrontY + 0.055f));
        }

        static void Rear(Canvas c, VehicleShape s)
        {
            var t = s.T; float sill = s.Sill, top = s.EdgeY(2), w = s.Arc(1f, false);
            bool old = t.Tail == TailKind.Notch, bed = t.Tail == TailKind.Bed, ev = t.LightBar;
            c.Shade(sill, 0.6f, sill + 0.14f, 1f);
            c.Poly(Plastic, 0, Rect(-0.1f, 0, 1.5f, sill + (s.Box || bed ? 0.20f : 0.12f)));
            float gate = s.Arc(0.80f, false);
            if (s.Box || bed)
            {
                // Tall lamps at the corners.
                float a0 = s.Arc(0.88f, false), a1 = a0 + 0.13f, b0 = s.Box ? sill + 0.48f : top - 0.42f, b1 = b0 + (s.Box ? 0.50f : 0.34f), m1 = math.lerp(b0, b1, 0.38f);
                c.Poly(Housing, 0, Rect(a0 - 0.012f, b0 - 0.012f, a1 + 0.012f, b1 + 0.012f));
                c.Poly(RedLens, 0, Rect(a0, m1 + 0.01f, a1, b1));
                c.Poly(Turn, 0, Rect(a0, b0 + 0.07f, a1, m1 - 0.01f));
                c.Poly(new Ink(0, 0.7f, 0.9f), 0, Rect(a0, b0, a1, b0 + 0.055f));
            }
            if (s.Box)
            {
                // Two doors with windows, hinges and a handle.
                float d1 = t.Height - 0.13f, d0 = sill + 0.22f, dw = s.Arc(0.86f, false);
                c.Line(Gap, 0.018f, 0, false, V(0, d0), V(0, d1));
                c.Line(Gap, 0.014f, 0, false, V(-0.05f, d0), V(dw, d0), V(dw, d1), V(-0.05f, d1));
                float w0 = s.HighRoof ? 1.45f : belt() + 0.12f, w1 = s.HighRoof ? 2.05f : t.Height - 0.28f;
                c.Line(Frame, 0.05f, 1, true, Rect(0.09f, w0, dw - 0.09f, w1)); c.Poly(Pane, 1, Rect(0.09f, w0, dw - 0.09f, w1));
                foreach (float y in new[] { d0 + 0.18f, d1 - 0.25f }) c.Poly(Plastic, 0, Rect(dw - 0.02f, y, dw + 0.05f, y + 0.09f));
                c.Poly(Plastic, 1, Rect(0.05f, s.PlateRearY + 0.24f, 0.09f, s.PlateRearY + 0.42f));
            }
            else if (bed)
            {
                c.Line(Gap, 0.018f, 0, false, V(-0.05f, sill + 0.24f), V(s.Arc(0.85f, false), sill + 0.24f), V(s.Arc(0.85f, false), top));
                c.Poly(Plastic, 1, Rect(-0.12f, top - 0.16f, 0.12f, top - 0.10f));
                RearGlass(0.16f, 0.80f);
            }
            else
            {
                float h = ev ? 0.10f : 0.15f, b1 = top - (old ? 0.09f : 0.075f), b0 = b1 - h, a0 = s.Arc(old ? 0.52f : ev ? 0.52f : 0.60f, false), a1 = w - 0.01f, rise = old ? 0 : 0.03f, m = math.lerp(a0, a1, 0.36f);
                // Shut line of the boot lid or tailgate; the plate's recess.
                float py = s.PlateRearY, low = t.Tail == TailKind.Notch ? py + 0.075f : py - 0.11f;
                c.Line(Gap, 0.014f, 1, false, V(-0.05f, low), V(gate - 0.10f, low), V(gate, low + 0.06f), V(gate, b0), V(gate, top + 0.02f));
                c.Poly(new Ink(1, 0.55f, 0), 1, Rect(-0.31f, py - 0.08f, 0.31f, py + 0.075f));
                c.Line(new Ink(1, 0.35f, 0), 0.02f, 0, false, V(-0.05f, py + 0.08f), V(0.31f, py + 0.08f));
                if (ev) c.Poly(Housing, 0, Rect(-0.1f, b0 + 0.01f, a0 + 0.05f, b1 - 0.01f));
                if (ev) c.Line(RedLens, 0.022f, 0, false, V(-0.05f, (b0 + b1) * 0.5f), V(a0 + 0.03f, (b0 + b1) * 0.5f));
                Vector2[] L(float x0, float x1, float y0, float y1) => new[] { V(x0, y0), V(x1, y0 + rise), V(x1, y1 + rise), V(x0, y1) };
                c.Poly(new Ink(1, 0.3f, 0), old ? 0 : 1, L(a0 - 0.012f, a1, b0 - 0.012f, b1 + 0.012f));
                c.Poly(RedGlass, old ? 0 : 1, L(a0, a1, b0, b1));
                // The bright line round the lamp, and the indicator inside it.
                c.Line(RedLens, ev ? 0.022f : 0.028f, old ? 0 : 1, true, L(a0 + 0.022f, a1 - 0.03f, b0 + 0.022f, b1 - 0.022f));
                if (ev) c.Poly(Turn, 0, L(m, m + 0.16f, b0 + 0.033f, b1 - 0.033f)); else c.Poly(Turn, 0, L(m, m + 0.14f, b0 + 0.045f, b1 - 0.045f));
                // The bumper's edge and its reflectors.
                c.Line(new Ink(1, 0.45f, 0), 0.014f, 0, false, V(gate, math.lerp(sill, top, 0.60f)), V(w, math.lerp(sill, top, 0.60f)));
                float rx = s.Arc(0.62f, false);
                c.Poly(new Ink(0, 0.35f, 1, 0.05f), 0, Rect(rx, sill + 0.17f, rx + 0.20f, sill + 0.20f));
                if (old) c.Poly(Plastic, 0, Rect(-0.1f, sill + 0.16f, 1.5f, sill + 0.27f));
                else if (!s.GlassOnTop) RearGlass(t.Tail == TailKind.Estate ? 0.10f : 0.16f, 0.84f);
            }
            float belt() => t.BonnetHeight;
            void RearGlass(float g0, float g1)
            {
                Vector3 e = s.Cabin(false, 0.84f, g0, 0), f = s.Cabin(false, 0.86f, g1, 0), m0 = s.Cabin(false, 0, g0, 0), m1 = s.Cabin(false, 0, g1, 0);
                var g = new[] { V(-0.3f, m0.y), V(e.x, e.y), V(f.x, f.y), V(-0.3f, m1.y) };
                c.Line(Frame, 0.05f, 1, true, g); c.Poly(Pane, 1, g);
                c.Poly(new Ink(0, 0.055f, 1), 2, Rect(0.24f, m0.y + 0.02f, 0.50f, m0.y + 0.15f));   // a head rest
                if (!bed) c.Line(new Ink(0, 0.015f, 0), 0.02f, 0, false, V(0, m0.y + 0.03f), V(0.34f, m0.y + 0.05f));   // the wiper
            }
        }

        static void Top(Canvas c, VehicleShape s)
        {
            var t = s.T; float zf = t.Length * 0.5f;
            float g1 = s.ScreenTop;
            Vector2 F(float xf, float g) { var p = s.Cabin(true, xf, g, 0); return V(p.z, p.x); }
            Vector2 B(float xf, float g) { var p = s.Cabin(false, xf, g, 0); return V(p.z, p.x); }
            // Bonnet shut lines, then the dark scuttle under the windscreen with its wiper, and the glass.
            float edge = s.W - 0.13f;
            c.Line(Gap, 0.016f, 0, false, V(zf - 0.24f, edge - 0.10f), V(s.CowlZ - 0.05f, edge));
            c.Line(new Ink(1, 0.86f, 0), 0.03f, 0, false, V(zf - 0.35f, 0.38f), V(s.CowlZ, 0.52f));
            c.Poly(Plastic, 0, V(s.CowlZ + 0.07f, -0.3f), V(s.CowlZ + 0.05f, 0.4f), V(s.CowlZ - 0.10f, s.W - 0.16f), F(0.94f, 0.0f), F(0.5f, 0.05f), V(s.CowlZ - 0.02f, -0.3f));
            var glass = s.HighRoof ? new[] { V(F(0, 0.02f).x, -0.3f), F(0, 0.02f), F(0.88f, 0.03f), F(0.88f, g1), F(0, g1), V(F(0, g1).x, -0.3f) } : new[] { V(F(0, 0.02f).x, -0.3f), F(0.5f, 0.02f), F(0.90f, 0.03f), F(0.90f, g1 * 0.5f), F(0.89f, g1), F(0.5f, g1), V(F(0, g1).x, -0.3f) };
            c.Line(Frame, 0.03f, 0, true, glass); c.Poly(Pane, 0, glass);
            c.Line(new Ink(0, 0.01f, 0), 0.022f, 0, false, F(0.05f, 0.03f), F(0.62f, 0.09f));
            // Seats seen through the screen.
            if (!s.Box) { const float x = 0.36f; c.Poly(new Ink(0, 0.047f, 1), 1, V(F(0.4f, 0.10f).x, x - 0.24f), V(F(0.4f, 0.10f).x, x + 0.24f), V(F(0.4f, 0.46f).x, x + 0.20f), V(F(0.4f, 0.50f).x, x + 0.11f), V(F(0.4f, 0.72f).x, x + 0.10f), V(F(0.4f, 0.72f).x, x - 0.10f), V(F(0.4f, 0.50f).x, x - 0.11f), V(F(0.4f, 0.46f).x, x - 0.20f)); }
            if (s.GlassOnTop)
            {
                float g0 = 0.10f;
                var back = new[] { V(B(0, g0).x, -0.3f), B(0.5f, g0), B(0.86f, g0 + 0.04f), B(0.87f, 0.5f), B(0.86f, 0.93f), V(B(0, 0.93f).x, -0.3f) };
                c.Line(Frame, 0.04f, 0, true, back); c.Poly(Pane, 0, back);
            }
            if (t.Tail == TailKind.Bed)   // the load cover
                c.Poly(new Ink(0, 0.045f, 0), 0, V(-zf + 0.12f, -0.3f), V(-zf + 0.12f, s.W - 0.13f), V(s.TailBaseZ - 0.02f, s.W - 0.13f), V(s.TailBaseZ - 0.02f, -0.3f));
            if (t.ClosedFront)   // a glass roof
                c.Poly(new Ink(0, 0.03f, 0.9f), 1, V(s.RoofFrontZ - 0.18f, -0.4f), V(s.RoofFrontZ - 0.22f, 0.50f), V(s.TailRoofZ + 0.25f, 0.48f), V(s.TailRoofZ + 0.20f, -0.4f));
            else if (t.Tail == TailKind.Estate || t.Height > 1.6f && !s.Box && t.Tail == TailKind.Hatch)   // roof rails
                c.Line(new Ink(0, 0.10f, 0.3f), 0.035f, 0, false, V(s.RoofFrontZ - 0.15f, s.CabinHalf(1f) - 0.075f), V(s.TailRoofZ + 0.15f, s.CabinHalf(1f) - 0.075f));
            else if (s.Box) for (float z = s.RoofFrontZ - 0.6f; z > s.TailRoofZ + 0.3f; z -= 0.5f) c.Line(new Ink(1, 0.88f, 0), 0.03f, 0, false, V(z, -0.1f), V(z, 0.55f));
        }

        // ---- The plate ----
        // 4 × 7 letter bitmaps, one row per hex digit from the top.
        const string Letters = "0123456789ABCDEFHJKLNPRSTUVZ";
        static readonly string[] Glyphs = { "6999996", "2622227", "691248F", "E11611E", "99F1111", "F8E111E", "688E996", "F122444", "6996996", "699711E", "699F999", "E99E99E", "7888887", "E99999E", "F88E88F", "F88E888", "999F999",
            "1111196", "9ACCA99", "888888F", "9DDBB99", "E99E888", "E99EA99", "788611E", "F444444", "9999996", "9999966", "F12448F" };

        /// <summary>A white plate with the blue field on the left and one generic number of the type (never a real registration: <see cref="VehicleSheet.Plate"/>).</summary>
        static void Plate(Canvas c, VehicleType t)
        {
            c.Poly(new Ink(0, 0.80f, 0), 0, Rect(-0.1f, -0.2f, 1.1f, 1.2f));
            c.Poly(new Ink(0, 0.10f, 0), 0, Rect(0, 0, 0.075f, 1));
            uint seed = 7; foreach (char x in t.Id) seed = seed * 131 + x;
            string text = VehicleSheet.Plate(t.ClosedFront, seed);
            const float cw = 0.1f, dot = 0.0215f;
            for (int i = 0; i < text.Length; i++)
            {
                int g = Letters.IndexOf(text[i]);
                if (g < 0) continue;
                float x0 = 0.125f + i * cw + (i < 2 ? 0f : 0.0f);
                for (int row = 0; row < 7; row++)
                {
                    int bits = System.Convert.ToInt32(Glyphs[g].Substring(row, 1), 16);
                    for (int k = 0; k < 4; k++)
                        if ((bits & (8 >> k)) != 0) c.Poly(new Ink(0, 0.03f, 0), 0, Rect(x0 + k * dot, 0.86f - (row + 1) * 0.104f, x0 + (k + 1) * dot, 0.86f - row * 0.104f));
                }
            }
        }

        // ---- The wheel ----

        /// <summary>The wheel's face, <paramref name="n"/> × <paramref name="n"/>: tyre wall, a light-alloy rim with five double spokes, the dark gaps
        /// between them with the brake disc behind.</summary>
        public static Color32[] Wheel(int n)
        {
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float g = 0, b = 0; const int A = 3;
                    for (int s = 0; s < A * A; s++)
                    {
                        float2 p = (new float2(x + (s % A + 0.5f) / A, y + (s / A + 0.5f) / A) / n - 0.5f) / 0.49f;
                        float r = math.length(p), a = math.atan2(p.x, p.y) / (2 * math.PI) * 5f, u = math.abs(a - math.round(a)) / 5f * 2 * math.PI * r;   // metres-like off the spoke's middle
                        float grey, gloss = 0;
                        if (r > 0.71f) grey = math.abs(r - 0.86f) < 0.008f ? 0.075f : 0.042f;                      // the tyre
                        else if (r > 0.645f) { grey = 0.62f; gloss = 0.35f; }                                     // the rim's lip
                        else if (r < 0.10f) grey = 0.30f;                                                        // the cap
                        else if (r < 0.19f) { grey = 0.50f; gloss = 0.3f; }
                        else if (u < 0.125f && u > 0.022f * (r > 0.28f ? 1 : 0)) { grey = 0.58f - 0.10f * (u / 0.125f); gloss = 0.35f; }   // a double spoke
                        else grey = r < 0.50f ? 0.11f : 0.02f;                                                   // the disc, then the dark
                        g += grey; b += gloss;
                    }
                    px[y * n + x] = new Color32(0, (byte)(g / (A * A) * 255f), (byte)(b / (A * A) * 255f), 0);
                }
            return px;
        }

        /// <summary>The texture of these pixels: linear data, mip-mapped down to where its parts would run into each other.</summary>
        public static Texture2D Texture(Color32[] px, int n, int mips)
        {
            var t = new Texture2D(n, n, TextureFormat.RGBA32, mips, true) { name = "traffic_skin", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            t.SetPixels32(px); t.Apply(true, true);
            return t;
        }
    }
}
