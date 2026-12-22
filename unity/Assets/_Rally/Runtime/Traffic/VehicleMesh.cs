using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Traffic
{
    /// <summary>Lamp channels of a traffic body (TEXCOORD0.x; Rally/TrafficBody lights them from the per-instance <c>_Lamps</c>).</summary>
    public static class LampChannel
    {
        public const float None = 0, Head = 1, Tail = 2, Brake = 3, IndicatorLeft = 4, IndicatorRight = 5;
    }

    /// <summary>
    /// Procedural low-poly traffic bodies from <see cref="VehicleSheet"/> rows (plan_20261212_traffic §1.4): a side profile lofted through
    /// stations (nose, bonnet, windscreen base, roof, tail by <see cref="TailKind"/>) × an eight-point cross-section with a rounded sill and a
    /// tumblehome over the belt line; flat shaded (LOD1). LOD0 (<see cref="Near"/>) adds stations and section points, smooth shading, pillars,
    /// wheel wells and mirrors. Vertex colour: rgb the part colour, a = 1 where the per-instance paint multiplies it (the
    /// body), 0 for glass, trim, lamps and plates. TEXCOORD0.x is the <see cref="LampChannel"/>. Wheels are one shared mesh drawn per wheel.
    /// No badges, no copied grilles: the silhouette and the lamp signature carry the type.
    /// </summary>
    public static class VehicleMesh
    {
        static readonly Color Paint = new Color(1, 1, 1, 1), Glass = new Color(0.06f, 0.08f, 0.10f, 0), Trim = new Color(0.05f, 0.05f, 0.055f, 0),
            HeadLens = new Color(0.9f, 0.9f, 0.85f, 0), TailLens = new Color(0.45f, 0.02f, 0.02f, 0), Amber = new Color(0.8f, 0.45f, 0.05f, 0),
            PlateWhite = new Color(0.92f, 0.92f, 0.9f, 0), Tyre = new Color(0.04f, 0.04f, 0.045f, 0), Rim = new Color(0.55f, 0.56f, 0.58f, 0);

        sealed class Builder
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Vector3> N = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<Vector2> U = new List<Vector2>();
            public readonly List<int> T = new List<int>();

            /// <summary>A flat quad a-b-c-d; its front face (Unity: clockwise seen from the front) and normal along Cross(b − a, d − a).</summary>
            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col, float lamp = 0)
            {
                var n = Vector3.Cross(b - a, d - a);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - b, d - b);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                for (int k = 0; k < 4; k++) { N.Add(n); C.Add(col); U.Add(new Vector2(lamp, 0)); }
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }

            /// <summary>A quad a-b-c-d with its own vertex normals (smooth shading across a section), wound to face along <paramref name="outward"/>.</summary>
            public void Smooth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector3 outward, Color col)
            {
                var n = Vector3.Cross(b - a, d - a);
                if (n.sqrMagnitude < 1e-12f) n = Vector3.Cross(c - b, d - b);
                if (n.sqrMagnitude < 1e-12f) return;
                if (Vector3.Dot(n, outward) < 0) { (b, d) = (d, b); (nb, nd) = (nd, nb); }
                int i = V.Count;
                V.Add(a); V.Add(b); V.Add(c); V.Add(d);
                N.Add(na); N.Add(nb); N.Add(nc); N.Add(nd);
                for (int k = 0; k < 4; k++) { C.Add(col); U.Add(Vector2.zero); }
                T.Add(i); T.Add(i + 1); T.Add(i + 2); T.Add(i); T.Add(i + 2); T.Add(i + 3);
            }

            /// <summary>A convex polygon fan, its normal along <paramref name="normal"/>.</summary>
            public void Fan(Vector3[] p, Vector3 normal, Color col)
            {
                int i = V.Count;
                foreach (var q in p) { V.Add(q); N.Add(normal); C.Add(col); U.Add(Vector2.zero); }
                // Order the fan so its front face points along the normal (Unity: clockwise seen from the front).
                var c = Vector3.Cross(p[1] - p[0], p[2] - p[0]);
                bool flip = Vector3.Dot(c, normal) < 0;
                for (int k = 1; k + 1 < p.Length; k++)
                {
                    if (flip) { T.Add(i); T.Add(i + k + 1); T.Add(i + k); }
                    else { T.Add(i); T.Add(i + k); T.Add(i + k + 1); }
                }
            }

            /// <summary>A quad facing along <paramref name="normal"/> whatever the corner order.</summary>
            public void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color col, float lamp = 0)
            {
                var n = Vector3.Cross(b - a, d - a);
                if (Vector3.Dot(n, normal) < 0) Quad(a, d, c, b, col, lamp); else Quad(a, b, c, d, col, lamp);
            }

            public Mesh Mesh(string name)
            {
                var m = new Mesh { name = name };
                m.SetVertices(V); m.SetNormals(N); m.SetColors(C); m.SetUVs(0, U); m.SetTriangles(T, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        /// <summary>The side profile: (z, top height) from the nose to the tail, and the span index range of the glass (windscreen, rear window).</summary>
        public static List<float2> Profile(VehicleType t, out int screenSpan, out int roofFirst, out int roofLast, out int glassEnd)
        {
            float zf = t.Length * 0.5f, zr = -zf, belt = t.BonnetHeight, h = t.Height;
            var p = new List<float2>
            {
                new float2(zf, belt - 0.30f),
                new float2(zf - 0.10f, belt - 0.10f),
                new float2(zf - t.BonnetLength, belt),
            };
            screenSpan = p.Count - 1;
            float zR0 = zf - t.BonnetLength - t.ScreenRun, zR1 = zR0 - t.RoofLength;
            p.Add(new float2(zR0, h));
            roofFirst = p.Count - 1;
            p.Add(new float2(zR1, h - 0.03f));
            roofLast = p.Count - 1;
            switch (t.Tail)
            {
                case TailKind.Hatch:
                    p.Add(new float2(zr + 0.12f, belt + 0.18f)); glassEnd = p.Count - 1;
                    p.Add(new float2(zr, belt + 0.02f)); break;
                case TailKind.Fastback:
                    p.Add(new float2(zr + 0.30f, belt + 0.06f)); glassEnd = p.Count - 1;
                    p.Add(new float2(zr, belt)); break;
                case TailKind.Estate:
                    p.Add(new float2(zr + 0.06f, belt + 0.12f)); glassEnd = p.Count - 1;
                    p.Add(new float2(zr, belt - 0.02f)); break;
                case TailKind.Notch:
                    p.Add(new float2(zr + 0.95f, belt + 0.04f)); glassEnd = p.Count - 1;
                    p.Add(new float2(zr + 0.05f, belt + 0.02f));
                    p.Add(new float2(zr, belt - 0.08f)); break;
                case TailKind.Bed:
                    p.Add(new float2(zR1 - 0.04f, belt + 0.10f)); glassEnd = p.Count - 1;
                    p.Add(new float2(zr, belt + 0.10f)); break;
                default: // Box: a van's square back
                    p.Add(new float2(zr, h - 0.05f)); glassEnd = roofLast; break;
            }
            return p;
        }

        /// <summary>The body (LOD0 and LOD1: a few hundred triangles, under the LOD1 budget of 350 for a car).</summary>
        public static Mesh Body(VehicleType t)
        {
            var b = new Builder();
            var prof = Profile(t, out int screen, out int roofFirst, out int roofLast, out int glassEnd);
            float w = t.Width * 0.5f, sill = t.Clearance + 0.05f, belt = t.BonnetHeight;
            bool van = t.Tail == TailKind.Box;
            float tumble = van ? 0.06f : 0.16f;
            int n = prof.Count;
            var sec = new Vector3[n][];
            for (int i = 0; i < n; i++)
            {
                float z = prof[i].x, top = prof[i].y;
                bool cabin = top > belt + 0.08f;
                float yb = cabin ? belt : top - 0.08f, wt = cabin ? w - tumble : w - 0.07f;
                float taper = i == 0 ? 0.92f : 1f;   // the nose rounds in plan view
                sec[i] = new[]
                {
                    new Vector3(-(w - 0.05f) * taper, sill, z), new Vector3(-w * taper, sill + 0.2f, z), new Vector3(-w * taper, yb, z), new Vector3(-wt * taper, top, z),
                    new Vector3(wt * taper, top, z), new Vector3(w * taper, yb, z), new Vector3(w * taper, sill + 0.2f, z), new Vector3((w - 0.05f) * taper, sill, z),
                };
            }
            for (int i = 0; i + 1 < n; i++)
            {
                var a = sec[i]; var c = sec[i + 1];
                bool cabinSpan = i >= screen && i < glassEnd;
                bool topGlass = i == screen || (i >= roofLast && i < glassEnd);
                for (int e = 0; e < 7; e++)
                {
                    Color col = Paint;
                    if ((e == 2 || e == 4) && cabinSpan) col = Glass;          // side windows
                    if (e == 3 && topGlass) col = Glass;                       // windscreen, rear window
                    if (e == 0 || e == 6) col = van || t.Tail == TailKind.Bed ? Trim : Paint;
                    var mid = (a[e] + a[e + 1] + c[e] + c[e + 1]) * 0.25f;
                    var outward = new Vector3(mid.x, mid.y - (sill + belt) * 0.5f, 0);
                    if (e == 3) outward = Vector3.up;
                    b.Face(a[e], a[e + 1], c[e + 1], c[e], outward, col);
                }
                // Underside closed (dark), so shadows and low views see no hole.
                b.Face(a[7], a[0], c[0], c[7], Vector3.down, Trim);
            }
            b.Fan(sec[0], Vector3.forward, Paint);
            b.Fan(sec[n - 1], Vector3.back, Paint);
            FrontDetail(b, t, sec[0][5].x, sec[0][4].y, sec[0][0].y, prof[0].x);
            RearDetail(b, t, sec[n - 1][5].x, sec[n - 1][4].y, sec[n - 1][0].y, prof[n - 1].x);
            return b.Mesh(t.Id + "_body");
        }

        static void FrontDetail(Builder b, VehicleType t, float w, float top, float sill, float z)
        {
            float zf = z + 0.006f;
            float lampY = top - 0.12f;
            if (t.LightBar)
                b.Face(new Vector3(-w + 0.06f, lampY - 0.035f, zf), new Vector3(w - 0.06f, lampY - 0.035f, zf), new Vector3(w - 0.06f, lampY + 0.035f, zf), new Vector3(-w + 0.06f, lampY + 0.035f, zf), Vector3.forward, HeadLens, LampChannel.Head);
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s * (w - 0.08f), x1 = s * (w - 0.34f);
                b.Face(new Vector3(x0, lampY - 0.09f, zf), new Vector3(x1, lampY - 0.09f, zf), new Vector3(x1, lampY + 0.03f, zf), new Vector3(x0, lampY + 0.03f, zf), Vector3.forward, HeadLens, LampChannel.Head);
                float xi = s * (w - 0.03f);
                b.Face(new Vector3(xi, lampY - 0.09f, zf), new Vector3(x0, lampY - 0.09f, zf), new Vector3(x0, lampY + 0.03f, zf), new Vector3(xi, lampY + 0.03f, zf), Vector3.forward, Amber, s < 0 ? LampChannel.IndicatorLeft : LampChannel.IndicatorRight);
            }
            float gy0 = sill + 0.18f, gy1 = lampY - 0.12f;
            if (!t.ClosedFront && gy1 > gy0 + 0.05f)
                b.Face(new Vector3(-w * 0.55f, gy0, zf), new Vector3(w * 0.55f, gy0, zf), new Vector3(w * 0.55f, gy1, zf), new Vector3(-w * 0.55f, gy1, zf), Vector3.forward, Trim);
            else
                b.Face(new Vector3(-w * 0.45f, sill + 0.03f, zf), new Vector3(w * 0.45f, sill + 0.03f, zf), new Vector3(w * 0.45f, sill + 0.12f, zf), new Vector3(-w * 0.45f, sill + 0.12f, zf), Vector3.forward, Trim);
            Plate(b, (sill + 0.08f + gy0) * 0.5f + 0.02f, zf + 0.002f, 1f);
        }

        static void RearDetail(Builder b, VehicleType t, float w, float top, float sill, float z)
        {
            float zr = z - 0.006f;
            bool box = t.Tail == TailKind.Box;
            float lampY = box ? sill + 0.75f : top - 0.12f;
            if (t.LightBar)
                b.Face(new Vector3(-w + 0.06f, lampY - 0.03f, zr), new Vector3(w - 0.06f, lampY - 0.03f, zr), new Vector3(w - 0.06f, lampY + 0.03f, zr), new Vector3(-w + 0.06f, lampY + 0.03f, zr), Vector3.back, TailLens, LampChannel.Tail);
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s * (w - 0.04f), x1 = s * (w - (box ? 0.16f : 0.36f));
                float h = box ? 0.45f : 0.13f;
                b.Face(new Vector3(x0, lampY - h * 0.5f, zr), new Vector3(x1, lampY - h * 0.5f, zr), new Vector3(x1, lampY + h * 0.5f, zr), new Vector3(x0, lampY + h * 0.5f, zr), Vector3.back, TailLens, LampChannel.Brake);
                float yi = lampY - h * 0.5f - 0.06f;
                b.Face(new Vector3(x0, yi, zr), new Vector3(x1, yi, zr), new Vector3(x1, yi + 0.05f, zr), new Vector3(x0, yi + 0.05f, zr), Vector3.back, Amber, s < 0 ? LampChannel.IndicatorLeft : LampChannel.IndicatorRight);
            }
            if (box)   // the rear doors' split and windows
            {
                b.Face(new Vector3(-0.01f, sill + 0.1f, zr), new Vector3(0.01f, sill + 0.1f, zr), new Vector3(0.01f, top - 0.08f, zr), new Vector3(-0.01f, top - 0.08f, zr), Vector3.back, Trim);
                b.Face(new Vector3(-w + 0.12f, top - 0.55f, zr), new Vector3(w - 0.12f, top - 0.55f, zr), new Vector3(w - 0.12f, top - 0.12f, zr), new Vector3(-w + 0.12f, top - 0.12f, zr), Vector3.back, Glass);
            }
            b.Face(new Vector3(-w + 0.02f, sill, zr), new Vector3(w - 0.02f, sill, zr), new Vector3(w - 0.02f, sill + 0.1f, zr), new Vector3(-w + 0.02f, sill + 0.1f, zr), Vector3.back, Trim);
            Plate(b, sill + 0.28f, zr - 0.002f, -1f);
        }

        /// <summary>A Norwegian plate blank (520 × 110 mm, white with the blue EU band on the left as seen from outside).</summary>
        static void Plate(Builder b, float y, float z, float facing)
        {
            float hw = 0.26f, hh = 0.055f;
            var n = new Vector3(0, 0, facing);
            b.Face(new Vector3(-hw, y - hh, z), new Vector3(hw, y - hh, z), new Vector3(hw, y + hh, z), new Vector3(-hw, y + hh, z), n, PlateWhite);
            float xl = facing > 0 ? -hw : hw, xb = facing > 0 ? -hw + 0.045f : hw - 0.045f;
            b.Face(new Vector3(xl, y - hh, z + facing * 0.001f), new Vector3(xb, y - hh, z + facing * 0.001f), new Vector3(xb, y + hh, z + facing * 0.001f), new Vector3(xl, y + hh, z + facing * 0.001f), n, new Color(0.05f, 0.15f, 0.55f, 0));
        }

        /// <summary>
        /// The LOD0 profile (closer than <see cref="TrafficView.Lod0M"/>): the LOD1 stations plus a rounded nose (four stations), a bonnet crown
        /// and a B-pillar pair (<paramref name="pillar"/>: the span between them is painted, the front doors' glass ends there).
        /// </summary>
        public static List<float2> FineProfile(VehicleType t, out int screenSpan, out int roofLast, out int glassEnd, out int pillar)
        {
            float zf = t.Length * 0.5f, belt = t.BonnetHeight, h = t.Height, bl = t.BonnetLength;
            var p = new List<float2>
            {
                new float2(zf, belt - 0.26f),
                new float2(zf - 0.05f, belt - 0.14f),
                new float2(zf - 0.16f, belt - 0.06f),
                new float2(zf - bl * 0.55f, belt - 0.015f),
                new float2(zf - bl, belt),
            };
            screenSpan = p.Count - 1;
            float zR0 = zf - bl - t.ScreenRun, zR1 = zR0 - t.RoofLength;
            float zb = zR0 - (t.Tail == TailKind.Box ? 0.55f : math.min(t.RoofLength * 0.48f, 1.05f));
            p.Add(new float2(zR0, h - 0.01f));
            pillar = p.Count;
            p.Add(new float2(zb + 0.05f, h));
            p.Add(new float2(zb - 0.05f, h));
            p.Add(new float2(zR1, h - 0.03f));
            roofLast = p.Count - 1;
            // The tail as LOD1 (same stations from the roof's end back).
            var coarse = Profile(t, out _, out _, out int cRoofLast, out int cGlassEnd);
            glassEnd = roofLast + (cGlassEnd - cRoofLast);
            for (int i = cRoofLast + 1; i < coarse.Count; i++) p.Add(coarse[i]);
            return p;
        }

        /// <summary>
        /// LOD0 (≤ 1 200 triangles, plan §1.4): the body lofted through <see cref="FineProfile"/> × a twelve-point section (rounded sill, widest at
        /// the door, a crease at the belt line, rounded roof edges), shaded smooth round the section; glass with A-, B- and C-pillars in paint;
        /// dark wheel wells round the wheels, door mirrors, and the LOD1 lamps and plates.
        /// </summary>
        public static Mesh Near(VehicleType t)
        {
            var b = new Builder();
            var prof = FineProfile(t, out int screen, out int roofLast, out int glassEnd, out int pillar);
            float w = t.Width * 0.5f, sill = t.Clearance + 0.05f, belt = t.BonnetHeight;
            bool van = t.Tail == TailKind.Box, clad = van || t.Tail == TailKind.Bed || t.Clearance >= 0.17f;
            float tumble = van ? 0.06f : 0.16f;
            int n = prof.Count;
            const int P = 12;
            var sec = new Vector3[n][];
            var vn = new Vector3[n][];     // smooth section normals per point
            var en = new Vector3[n][];     // each edge's own section normal
            var crease = new bool[n];
            for (int i = 0; i < n; i++)
            {
                float z = prof[i].x, top = prof[i].y;
                bool cabin = top > belt + 0.08f;
                crease[i] = cabin;
                float yb = cabin ? belt : top - 0.08f;
                float taper = i == 0 ? 0.92f : i == 1 ? 0.97f : i == n - 1 ? 0.96f : 1f;
                var r = new Vector2[6];
                r[0] = new Vector2(w - 0.07f, sill);
                r[1] = new Vector2(w - 0.01f, sill + 0.10f);
                r[2] = new Vector2(w, math.lerp(sill + 0.10f, yb, 0.45f));
                r[3] = new Vector2(w - 0.02f, yb);
                if (cabin) { float wt = w - tumble; r[4] = new Vector2(wt, top - 0.07f); r[5] = new Vector2(wt - 0.13f, top); }
                else { r[4] = new Vector2(w - 0.12f, top - 0.02f); r[5] = new Vector2(w * 0.45f, top); }
                var s = sec[i] = new Vector3[P];
                for (int k = 0; k < 6; k++)
                {
                    s[k] = new Vector3(-r[k].x * taper, r[k].y, z);
                    s[P - 1 - k] = new Vector3(r[k].x * taper, r[k].y, z);
                }
                float cy = (sill + top) * 0.5f;
                var e = en[i] = new Vector3[P - 1];
                for (int k = 0; k + 1 < P; k++)
                {
                    var d = s[k + 1] - s[k];
                    var nn = new Vector3(d.y, -d.x, 0).normalized;
                    var mid = (s[k] + s[k + 1]) * 0.5f;
                    if (Vector3.Dot(nn, new Vector3(mid.x, mid.y - cy, 0)) < 0) nn = -nn;
                    e[k] = nn;
                }
                var v = vn[i] = new Vector3[P];
                v[0] = e[0]; v[P - 1] = e[P - 2];
                for (int k = 1; k + 1 < P; k++) v[k] = (e[k - 1] + e[k]).normalized;
            }
            for (int i = 0; i + 1 < n; i++)
            {
                var a = sec[i]; var c = sec[i + 1];
                bool cabinSpan = i >= screen && i < glassEnd && i != pillar && !(van && i > pillar);
                bool screenSpan = i == screen, rearSpan = i >= roofLast && i < glassEnd;
                if (Mathf.Abs(c[0].z - a[0].z) < 1e-5f) continue;
                for (int e = 0; e + 1 < P; e++)
                {
                    Color col = Paint;
                    if ((e == 3 || e == 7) && cabinSpan) col = Glass;                    // side windows
                    if (e == 5 && (screenSpan || rearSpan)) col = Glass;                 // windscreen, rear window (pillars either side in paint)
                    if ((e == 0 || e == 10) && clad) col = Trim;
                    // The face's slope along the body (its normal's z), with the section's smooth normal across.
                    var fn = Vector3.Cross(c[e] - a[e], a[e + 1] - a[e]);
                    var mid = (a[e] + a[e + 1] + c[e] + c[e + 1]) * 0.25f;
                    var outward = new Vector3(mid.x, mid.y - (sill + belt) * 0.5f, 0);
                    if (e == 5) outward = Vector3.up;
                    if (Vector3.Dot(fn, outward) < 0) fn = -fn;
                    fn.Normalize();
                    Vector3 N(int st, int k)
                    {
                        var sn = (crease[st] && (k == 3 || k == 8)) ? en[st][e] : vn[st][k];
                        float xy = Mathf.Sqrt(Mathf.Max(0f, 1f - fn.z * fn.z));
                        return (new Vector3(sn.x, sn.y, 0) * xy + new Vector3(0, 0, fn.z)).normalized;
                    }
                    b.Smooth(a[e], a[e + 1], c[e + 1], c[e], N(i, e), N(i, e + 1), N(i + 1, e + 1), N(i + 1, e), outward, col);
                }
                b.Face(a[P - 1], a[0], c[0], c[P - 1], Vector3.down, Trim);
            }
            b.Fan(sec[0], Vector3.forward, Paint);
            b.Fan(sec[n - 1], Vector3.back, Paint);
            FrontDetail(b, t, sec[0][P - 4].x, sec[0][P - 6].y, sec[0][0].y, prof[0].x);
            RearDetail(b, t, sec[n - 1][P - 4].x, sec[n - 1][P - 6].y, sec[n - 1][0].y, prof[n - 1].x);
            // Dark wheel wells round each wheel (the tyre stands 3 cm proud of them), so the wheels read as sitting in arches.
            var centres = new Vector3[4];
            Wheels(t, centres, out var ws);
            foreach (var wc in centres)
            {
                float side = Mathf.Sign(wc.x), rr = ws.y + 0.06f, x = side * (w + 0.006f);
                var well = new Vector3[10];
                well[0] = new Vector3(x, sill, wc.z + rr);
                for (int k = 0; k < 8; k++) { float ang = math.PI * k / 7f; well[k + 1] = new Vector3(x, wc.y + rr * math.sin(ang), wc.z + rr * math.cos(ang)); }
                well[9] = new Vector3(x, sill, wc.z - rr);
                b.Fan(well, new Vector3(side, 0, 0), Trim);
            }
            // Door mirrors at the windscreen's base.
            float zm = t.Length * 0.5f - t.BonnetLength - 0.15f, ym = belt + 0.06f;
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s * (w - 0.10f), x1 = s * (w + 0.11f), y0 = ym, y1 = ym + 0.11f, z0 = zm - 0.05f, z1 = zm + 0.03f;
                b.Face(new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.forward, Paint);
                b.Face(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), Vector3.back, Trim);
                b.Face(new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(s, 0, 0), Paint);
                b.Face(new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1), Vector3.up, Paint);
                b.Face(new Vector3(x0, y0, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1), Vector3.down, Trim);
            }
            return b.Mesh(t.Id + "_near");
        }

        /// <summary>LOD2 (300–1000 m): a box of the body's size with the lamp quads, ≤ 40 triangles.</summary>
        public static Mesh Far(VehicleType t)
        {
            var b = new Builder();
            float w = t.Width * 0.5f, y0 = t.Clearance, y1 = t.Tail == TailKind.Box ? t.Height : (t.Height + t.BonnetHeight) * 0.5f, z = t.Length * 0.5f;
            var c = new[] { new Vector3(-w, y0, -z), new Vector3(w, y0, -z), new Vector3(w, y1, -z), new Vector3(-w, y1, -z), new Vector3(-w, y0, z), new Vector3(w, y0, z), new Vector3(w, y1, z), new Vector3(-w, y1, z) };
            b.Face(c[4], c[5], c[6], c[7], Vector3.forward, Paint);
            b.Face(c[0], c[1], c[2], c[3], Vector3.back, Paint);
            b.Face(c[0], c[4], c[7], c[3], Vector3.left, Paint);
            b.Face(c[1], c[5], c[6], c[2], Vector3.right, Paint);
            b.Face(c[3], c[2], c[6], c[7], Vector3.up, Paint);
            float ly = t.BonnetHeight - 0.15f;
            foreach (float s in new[] { -1f, 1f })
            {
                float x0 = s * (w - 0.05f), x1 = s * (w - 0.35f);
                b.Face(new Vector3(x0, ly - 0.06f, z + 0.01f), new Vector3(x1, ly - 0.06f, z + 0.01f), new Vector3(x1, ly + 0.06f, z + 0.01f), new Vector3(x0, ly + 0.06f, z + 0.01f), Vector3.forward, HeadLens, LampChannel.Head);
                b.Face(new Vector3(x0, ly - 0.06f, -z - 0.01f), new Vector3(x1, ly - 0.06f, -z - 0.01f), new Vector3(x1, ly + 0.06f, -z - 0.01f), new Vector3(x0, ly + 0.06f, -z - 0.01f), Vector3.back, TailLens, LampChannel.Brake);
            }
            return b.Mesh(t.Id + "_far");
        }

        /// <summary>The shared wheel: a 12-sided tyre of radius 1 and width 1 round the X axis, with a rim disc on each side; scaled per vehicle.</summary>
        public static Mesh Wheel()
        {
            var b = new Builder();
            const int sides = 12;
            for (int i = 0; i < sides; i++)
            {
                float a0 = 2 * math.PI * i / sides, a1 = 2 * math.PI * (i + 1) / sides;
                var p0 = new Vector3(0, math.sin(a0), math.cos(a0)); var p1 = new Vector3(0, math.sin(a1), math.cos(a1));
                var mid = (p0 + p1) * 0.5f;
                b.Face(p0 + Vector3.left * 0.5f, p1 + Vector3.left * 0.5f, p1 + Vector3.right * 0.5f, p0 + Vector3.right * 0.5f, mid, Tyre);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                var tyre = new Vector3[sides]; var rim = new Vector3[sides];
                for (int i = 0; i < sides; i++) { float a = 2 * math.PI * i / sides; tyre[i] = new Vector3(s * 0.5f, math.sin(a), math.cos(a)); rim[i] = new Vector3(s * 0.51f, 0.62f * math.sin(a), 0.62f * math.cos(a)); }
                b.Fan(tyre, new Vector3(s, 0, 0), Tyre);
                b.Fan(rim, new Vector3(s, 0, 0), Rim);
            }
            return b.Mesh("traffic_wheel");
        }

        /// <summary>The four wheels' centres (front left, front right, rear left, rear right) and the wheel's scale (width, radius, radius).</summary>
        public static void Wheels(VehicleType t, Vector3[] centres, out Vector3 scale)
        {
            float tyreW = t.Tail == TailKind.Box ? 0.22f : 0.21f, x = t.Width * 0.5f - tyreW * 0.5f + 0.03f, r = t.WheelRadius;
            centres[0] = new Vector3(-x, r, t.FrontAxleZ); centres[1] = new Vector3(x, r, t.FrontAxleZ);
            centres[2] = new Vector3(-x, r, t.RearAxleZ); centres[3] = new Vector3(x, r, t.RearAxleZ);
            scale = new Vector3(tyreW, r, r);
        }

        public static int Triangles(Mesh m) => (int)m.GetIndexCount(0) / 3;
    }
}
