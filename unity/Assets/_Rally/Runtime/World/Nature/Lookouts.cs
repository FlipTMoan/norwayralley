using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>What a walk or platform is made of (colour, railing, deck).</summary>
    public enum WalkStyle : byte { Concrete, Timber, Corten, Steel }

    /// <summary>A walkway or platform of a lookout: a ribbon along <see cref="Line"/>, with railings, on posts where it stands over the ground.</summary>
    public sealed class WalkSpec
    {
        /// <summary>Latitude, longitude, metres over the ground there (NaN: a straight line between its neighbours' heights; <see cref="Level"/>: as high as the point before), one after the other.</summary>
        public double[] Line;
        public const double Level = double.PositiveInfinity;
        public float Width = 2f, EndWidth = float.NaN;
        public WalkStyle Style;
        /// <summary>Railings on the left and right of the line and across its end.</summary>
        public bool Left = true, Right = true, End = true;
        /// <summary>Steps instead of a ramp (Vøringsfossen's bridge).</summary>
        public bool Steps;
        public int Count => Line.Length / 3;
        public Utm33 At(int i) => Proj.ToUtm(new LatLon(Line[i * 3], Line[i * 3 + 1]));
        public float Over(int i) => (float)Line[i * 3 + 2];
    }

    /// <summary>A lookout beside a road (<see cref="NatureSites.Lookouts"/>): its walks and platforms, and what else it has.</summary>
    public sealed class LookoutSpec
    {
        public string Name;
        public double Lat, Lon;
        public WalkSpec[] Walks = Array.Empty<WalkSpec>();
        /// <summary>Boxes of a building drawn here and not by the houses: its footprint is the OSM building <see cref="HouseId"/>.</summary>
        public Action<LookoutBuild> Building;
        public long HouseId;
        public Utm33 At => Proj.ToUtm(new LatLon(Lat, Lon));
    }

    /// <summary>
    /// Builds a lookout into a <see cref="SightMesh"/> (Rally/Sights: plain colours, shadows) with a collision box for each piece a car can reach.
    /// Nothing stands on a road or its shoulder: a piece that would is left out.
    /// </summary>
    public sealed class LookoutBuild
    {
        public readonly SightMesh Mesh = new SightMesh();
        public readonly List<SightSolid> Solids = new List<SightSolid>();
        /// <summary>The middles of the pieces placed and their half widths (the survey: none on a road), and pieces left out because of a road.</summary>
        public readonly List<(Utm33 p, float half)> Placed = new List<(Utm33, float)>();
        public int LeftOut;
        public Utm33 Origin;
        public Func<Utm33, float> Ground;
        public IRoadQuery Roads;

        public static readonly Color ConcreteC = new Color(0.30f, 0.295f, 0.285f, 0), TimberC = new Color(0.23f, 0.18f, 0.13f, 0), CortenC = new Color(0.29f, 0.135f, 0.065f, 0),
            SteelC = new Color(0.17f, 0.18f, 0.19f, 0), GlassC = new Color(0.055f, 0.08f, 0.095f, 0), RailC = new Color(0.09f, 0.095f, 0.10f, 0);

        /// <summary>The steepest a walk falls or climbs (m per m).</summary>
        public const float MaxGrade = 0.12f;

        public void Clear() { Mesh.Clear(); Solids.Clear(); Placed.Clear(); LeftOut = 0; }

        public float3 Local(Utm33 p, float y) => new float3((float)(p.E - Origin.E), y, (float)(p.N - Origin.N));

        public void Add(LookoutSpec s)
        {
            foreach (var w in s.Walks) Walk(w);
            s.Building?.Invoke(this);
        }

        void Walk(WalkSpec w)
        {
            int n = w.Count;
            var p = new float3[n];
            for (int i = 0; i < n; i++) { var u = w.At(i); p[i] = Local(u, float.IsNaN(w.Over(i)) ? float.NaN : float.IsInfinity(w.Over(i)) ? p[i - 1].y : Ground(u) + w.Over(i)); }
            for (int i = 0; i < n; i++)   // heights left open: straight between the neighbours that have one
            {
                if (!float.IsNaN(p[i].y)) continue;
                int a = i - 1, b = i + 1;
                while (b < n - 1 && float.IsNaN(p[b].y)) b++;
                float la = 0, lb = 0;
                for (int k = a; k < b; k++) { float d = math.distance(p[k].xz, p[k + 1].xz); lb += d; if (k < i) la += d; }
                p[i].y = math.lerp(p[a].y, p[b].y, la / math.max(lb, 1e-3f));
            }
            if (!w.Steps)   // no steeper than a wheelchair ramp or so: where the edge falls away under a point the walk runs on level
                for (int pass = 0; pass < 2; pass++)
                    for (int k = 1; k < n; k++)
                    {
                        int i = pass == 0 ? k : n - 1 - k, j = pass == 0 ? i - 1 : i + 1;
                        p[i].y = math.max(p[i].y, p[j].y - MaxGrade * math.distance(p[i].xz, p[j].xz));
                    }
            // Short pieces, so a bend is round and a road leaves out no more than it must.
            var q = new List<float3>();
            for (int i = 0; i + 1 < n; i++)
            {
                int m = math.max(1, (int)math.ceil(math.distance(p[i], p[i + 1]) / 4f));
                for (int k = 0; k < m; k++) q.Add(math.lerp(p[i], p[i + 1], k / (float)m));
            }
            q.Add(p[n - 1]);
            Color deck = w.Style switch { WalkStyle.Timber => TimberC, WalkStyle.Corten => ConcreteC, WalkStyle.Steel => SteelC, _ => ConcreteC };
            Color rail = w.Style switch { WalkStyle.Timber => TimberC, WalkStyle.Corten => CortenC, WalkStyle.Steel => SteelC, _ => RailC };
            float thick = w.Style == WalkStyle.Concrete ? 0.35f : 0.22f, total = 0f, at = 0f, sincePost = 99f;
            for (int i = 0; i + 1 < q.Count; i++) total += math.distance(q[i].xz, q[i + 1].xz);
            float Half(float s) => (float.IsNaN(w.EndWidth) ? w.Width : math.lerp(w.Width, w.EndWidth, s / total)) / 2f;
            float3 Side(int i)
            {
                float3 a = q[math.max(i - 1, 0)], b = q[math.min(i + 1, q.Count - 1)], d = math.normalizesafe(new float3(b.x - a.x, 0, b.z - a.z), new float3(0, 0, 1));
                return new float3(d.z, 0, -d.x);   // to the right
            }
            for (int i = 0; i + 1 < q.Count; i++)
            {
                float3 a = q[i], b = q[i + 1], sa = Side(i), sb = Side(i + 1);
                float len = math.distance(a.xz, b.xz), ha = Half(at), hb = Half(at + len);
                at += len;
                var mid = (a + b) / 2;
                var u = new Utm33(Origin.E + mid.x, Origin.N + mid.z);
                if (Roads != null && !SightRules.ClearOfRoads(Roads, u, math.max(ha, hb) + 0.25f)) { LeftOut++; sincePost = 99f; continue; }
                Placed.Add((u, math.max(ha, hb)));
                float3 up = new float3(0, thick, 0);
                float3 al = a - sa * ha, ar = a + sa * ha, bl = b - sb * hb, br = b + sb * hb;
                if (w.Steps)
                {
                    int steps = math.max(1, (int)math.round(math.abs(b.y - a.y) / 0.17f));
                    for (int k = 0; k < steps; k++)
                    {
                        float t0 = k / (float)steps, t1 = (k + 1f) / steps, y = math.lerp(a.y, b.y, b.y > a.y ? t1 : t0);
                        Slab(math.lerp(al, bl, t0), math.lerp(bl, al, 1 - t1), math.lerp(br, ar, 1 - t1), math.lerp(ar, br, t0), y, 0.06f, deck);
                    }
                    Beam(al - up * 0.6f, bl - up * 0.6f, 0.12f, rail); Beam(ar - up * 0.6f, br - up * 0.6f, 0.12f, rail);
                }
                else
                {
                    Mesh.Quad(al, bl, br, ar, deck);
                    Mesh.Quad(al - up, ar - up, br - up, bl - up, deck);
                    Mesh.Quad(al - up, bl - up, bl, al, deck);
                    Mesh.Quad(br - up, ar - up, ar, br, deck);
                    if (i == 0) Mesh.Quad(ar - up, al - up, al, ar, deck);
                    if (i + 2 == q.Count) Mesh.Quad(bl - up, br - up, br, bl, deck);
                }
                if (w.Left) Rail(al, bl, sa, w.Style, rail);
                if (w.Right) Rail(ar, br, -sa, w.Style, rail);
                if (w.End && i + 2 == q.Count) Rail(bl, br, math.normalize(new float3(a.x - b.x, 0, a.z - b.z)), w.Style, rail);
                float over = mid.y - Ground(u);
                sincePost += len;
                if (over > 0.9f && sincePost > 5.5f && !w.Steps)
                {
                    sincePost = 0f;
                    foreach (float x in new[] { -0.7f, 0.7f })
                    {
                        var f = mid + Side(i) * (x * ha);
                        float g = Ground(new Utm33(Origin.E + f.x, Origin.N + f.z));
                        if (mid.y - g < 14f) Mesh.Prism(new float3(f.x, g - 0.6f, f.z), 0.13f, 0.13f, mid.y - g + 0.6f - thick, 6, w.Style == WalkStyle.Concrete ? ConcreteC : rail, 0, false);
                    }
                }
                if (over < 4f)
                {
                    // Solid as it is seen: the deck up to its top (a path flush with the ground is driven over), and each railing.
                    float yaw = math.atan2(b.x - a.x, b.z - a.z), wide = 2 * math.max(ha, hb);
                    if (over > 0.15f) Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = new float3(mid.x, mid.y - (over + 0.4f) / 2, mid.z), Size = new float3(wide, over + 0.4f, len), Yaw = yaw });
                    if (w.Left) RailBox((al + bl) / 2, len, yaw);
                    if (w.Right) RailBox((ar + br) / 2, len, yaw);
                    if (w.End && i + 2 == q.Count) RailBox((bl + br) / 2, wide, yaw + math.PI / 2);
                }
            }
        }

        void RailBox(float3 foot, float length, float yaw) => Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = foot + new float3(0, 0.55f, 0), Size = new float3(0.14f, 1.15f, length), Yaw = yaw });

        /// <summary>A level slab between four corners (in plan; clockwise seen from above).</summary>
        void Slab(float3 a, float3 b, float3 c, float3 d, float y, float thick, Color col)
        {
            a.y = b.y = c.y = d.y = y;
            var dn = new float3(0, thick, 0);
            Mesh.Quad(a, b, c, d, col); Mesh.Quad(a - dn, d - dn, c - dn, b - dn, col);
            Mesh.Quad(a - dn, a, d, d - dn, col); Mesh.Quad(c - dn, c, b, b - dn, col);
        }

        /// <summary>A square bar from <paramref name="a"/> to <paramref name="b"/>.</summary>
        public void Beam(float3 a, float3 b, float size, Color col)
        {
            var d = math.normalizesafe(b - a, new float3(0, 0, 1));
            var s = math.normalizesafe(math.cross(new float3(0, 1, 0), d), new float3(1, 0, 0)) * size / 2;
            var u = math.cross(d, math.normalize(s)) * size / 2;
            Mesh.Quad(a - s + u, b - s + u, b + s + u, a + s + u, col);
            Mesh.Quad(a + s - u, b + s - u, b - s - u, a - s - u, col);
            Mesh.Quad(a - s - u, b - s - u, b - s + u, a - s + u, col);
            Mesh.Quad(a + s + u, b + s + u, b + s - u, a + s - u, col);
        }

        /// <summary>A railing 1.1 m high from <paramref name="a"/> to <paramref name="b"/>: posts, a top bar, and bars or plates below it by the style.</summary>
        void Rail(float3 a, float3 b, float3 inward, WalkStyle style, Color col)
        {
            a += inward * 0.06f; b += inward * 0.06f;
            float3 up = new float3(0, 1.1f, 0);
            Beam(a + up, b + up, style == WalkStyle.Timber ? 0.12f : 0.06f, col);
            int n = math.max(1, (int)math.round(math.distance(a, b) / 1.6f));
            for (int i = 0; i <= n; i++) { var c = math.lerp(a, b, i / (float)n); Beam(c - up * 0.15f, c + up, 0.06f, col); }
            if (style == WalkStyle.Timber || style == WalkStyle.Steel) { for (int k = 1; k <= 3; k++) Beam(a + up * (k * 0.25f), b + up * (k * 0.25f), 0.035f, col); return; }
            // Plates (rusted steel at Trollstigen, glass on concrete elsewhere), seen from both sides.
            var c0 = style == WalkStyle.Corten ? col : GlassC;
            float3 lo = up * 0.10f, hi = up * 0.92f;
            Mesh.Quad(a + lo, a + hi, b + hi, b + lo, c0); Mesh.Quad(b + lo, b + hi, a + hi, a + lo, c0);
        }

        /// <summary>
        /// A wall-and-roof body on a footprint (latitude, longitude … clockwise seen from above): walls to the height each corner has over the ground at the
        /// first corner, <paramref name="glass"/>: which walls are a glass front (bit i: from corner i to the next). Solid.
        /// </summary>
        public void Body(double[] corners, float[] tops, uint glass, Color wall, Color roof, float mullion = 1.6f)
        {
            int n = corners.Length / 2;
            var p = new float3[n];
            float g = float.MaxValue, hi = float.MinValue; var c = float3.zero;
            for (int i = 0; i < n; i++) { var u = Proj.ToUtm(new LatLon(corners[i * 2], corners[i * 2 + 1])); float y = Ground(u); g = math.min(g, y); hi = math.max(hi, y); p[i] = Local(u, 0); c += p[i] / n; }
            // On a slope it stands on legs from its uphill floor.
            float foot = math.max(g - 0.8f, hi - 1.6f);
            var mid = new Utm33(Origin.E + c.x, Origin.N + c.z);
            if (Roads != null && !SightRules.ClearOfRoads(Roads, mid, 2f)) { LeftOut++; return; }
            Placed.Add((mid, 2f));
            for (int i = 0; i < n; i++)
            {
                float y = Ground(new Utm33(Origin.E + p[i].x, Origin.N + p[i].z));
                var leg = math.lerp(p[i], c, 0.12f);
                if (y < foot) Mesh.Prism(new float3(leg.x, y - 0.6f, leg.z), 0.22f, 0.22f, foot - y + 0.6f, 6, ConcreteC, 0, false);
                Mesh.Quad(new float3(c.x, foot, c.z), new float3(p[(i + 1) % n].x, foot, p[(i + 1) % n].z), new float3(p[i].x, foot, p[i].z), new float3(c.x, foot, c.z), wall);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float3 a = p[i], b = p[j]; a.y = b.y = foot;
                float3 A = p[i], B = p[j]; A.y = hi + tops[i]; B.y = hi + tops[j];
                bool front = (glass >> i & 1) != 0;
                Mesh.Quad(b, B, A, a, front ? GlassC : wall);
                var o = math.normalizesafe(math.cross(new float3(0, 1, 0), b - a)); o = math.dot(o, a - c) < 0 ? -o : o;
                if (front)
                {
                    int m = math.max(1, (int)math.round(math.distance(a, b) / mullion));
                    for (int k = 0; k <= m; k++) { float t = k / (float)m; Beam(math.lerp(a, b, t) + o * 0.04f + new float3(0, 0.8f, 0), math.lerp(A, B, t) + o * 0.04f, 0.09f, RailC); }
                }
                Beam(A + o * 0.1f, B + o * 0.1f, 0.3f, roof);
                Mesh.Quad(new float3(c.x, hi + Mean(tops), c.z), A, B, new float3(c.x, hi + Mean(tops), c.z), roof);
                Solids.Add(new SightSolid { Shape = PropShape.Box, Pos = (a + b) / 2 + new float3(0, 2.2f, 0) - o * 0.2f, Size = new float3(0.4f, 4f, math.distance(a, b)), Yaw = math.atan2(b.x - a.x, b.z - a.z) });
            }
            static float Mean(float[] v) { float s = 0; foreach (var x in v) s += x; return s / v.Length; }
        }
    }
}
