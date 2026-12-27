using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    public static partial class RibbonMesh
    {
        /// <summary>A/B switch: false leaves a junction's polygon stretched between its rim points.</summary>
        public static bool KeepThrough = true;
        /// <summary>Vertices added inside junction polygons (<see cref="ShapeJunction"/>), since the last reset.</summary>
        public static int LastThroughVerts;
        /// <summary>A junction's surface may differ this much (m) from its shape before its triangles are split; the shortest edge that is split; the most vertices one polygon gets.</summary>
        const float ThroughOff = 0.015f; const double ThroughEdge = 0.8; const int ThroughMost = 160;

        /// <summary>
        /// The shape of a junction's surface: on the road that goes on that road's own height, at a side road's cut the side road's, between them an even turn from the one's slope into the other's. The polygons had only rim points, each
        /// with one of the two heights, and long thin triangles across: where the main road climbs 9 % past a side road (Maridalsveien, 59.95194, 10.76084) the rim fell 0.4 m in the last metre before the corner, and that became a wall
        /// of 0.2 m in the middle of the lane; at 59.95231, 10.76096 a slip road's corner pulled the main road 0.28 m down.
        /// </summary>
        sealed class JunctionShape
        {
            /// <summary>One road of the junction, by pieces: the heights at its left and right edge at both ends. Where it is cut off (its own surface goes on there): the cut's ends.</summary>
            public sealed class Arm { public bool Main, HasCut; public double2 CutA, CutB; public readonly List<(double2 a, double2 b, float la, float ra, float lb, float rb, float half)> Parts = new List<(double2, double2, float, float, float, float, float)>(); }
            public readonly List<Arm> Arms = new List<Arm>(); double reach, fade;
            /// <summary>Two roads of the same standing share the surface as long as the one is less than this much (m) farther than the other: taking the nearer one's height alone made an edge between them.</summary>
            const double Shared = 1.5;

            /// <summary>How far outside the main road the side roads' cuts lie: from there on the surface is wholly theirs.</summary>
            public void Measure()
            {
                reach = 8; foreach (var s in Arms) if (!s.Main && s.HasCut) { Blend(s.CutA, true, 0, out double x); Blend(s.CutB, true, 0, out double y); reach = math.min(reach, math.min(x, y)); }
                reach = math.max(0.5, reach); fade = math.min(2, reach * 0.6);
            }

            public float Height(double2 p, float own)
            {
                float y = Blend(p, true, own, out double beyond); double t = math.saturate(1 - beyond / reach); t = t * t * (3 - 2 * t); if (t < 1) y = math.lerp(Blend(p, false, own, out _), y, (float)t);
                // At a cut the road that goes on there has its own height (two cuts that meet: both, by how near they are).
                double sum = 0, all = 0, most = 0;
                foreach (var s in Arms)
                {
                    if (!s.HasCut) continue; var ab = s.CutB - s.CutA; double c = math.distance(p, s.CutA + ab * math.saturate(math.dot(p - s.CutA, ab) / math.max(1e-9, math.lengthsq(ab)))) / fade; if (c >= 1) continue;
                    double pull = 1 - c * c * (3 - 2 * c), k = pull / ((c + 0.01) * (c + 0.01)); sum += k * On(s, p, out _, out _); all += k; most = math.max(most, pull);   // (on a cut its own road decides)
                }
                if (all > 0) y = math.lerp(y, (float)(sum / all), (float)most);
                return y;
            }

            /// <summary>The height of the main roads (or of the side roads) at p, at their edge where p lies outside, and how far outside the nearest p is; none: the point's own.</summary>
            float Blend(double2 p, bool main, float own, out double beyond)
            {
                double best = double.MaxValue, sum = 0, w = 0; beyond = 0;
                foreach (var s in Arms) if (s.Main == main) { On(s, p, out double d, out double off); double score = d + 0.3 * off; if (score < best) { best = score; beyond = d; } }
                foreach (var s in Arms) if (s.Main == main) { float y = On(s, p, out double d, out double off); double k = 1 - (d + 0.3 * off - best) / Shared; if (k > 0) { sum += k * y; w += k; } }
                return w > 0 ? (float)(sum / w) : own;
            }

            static float On(Arm s, double2 p, out double beyond, out double from)
            {
                double best = double.MaxValue; float y = 0; beyond = from = 0;
                foreach (var (a, b, la, ra, lb, rb, half) in s.Parts)
                {
                    double2 ab = b - a; double l2 = math.max(1e-9, math.lengthsq(ab)), t = math.saturate(math.dot(p - a, ab) / l2), off = math.distance(p, a + ab * t); if (off >= best) continue;
                    double2 r = new double2(ab.y, -ab.x) / math.sqrt(l2); float x = (float)math.saturate(math.dot(p - (a + ab * t), r) / (2 * half) + 0.5); best = off; from = off; beyond = math.max(0, off - half); y = math.lerp(math.lerp(la, lb, (float)t), math.lerp(ra, rb, (float)t), x);
                }
                return y;
            }

            public void Add(Walk w, bool main, Station cut)
            {
                var s = new Arm { Main = main, HasCut = true, CutA = cut.RowP[1], CutB = cut.RowP[4] }; Arms.Add(s);
                for (int i = 0; i + 1 < w.N; i++)
                {
                    // Row 2 lies left or right of the way out, by the way's own direction.
                    double2 ab = w.C[i + 1] - w.C[i], r = new double2(ab.y, -ab.x); int right = math.dot(w.Row(i, 3) - w.C[i], r) > 0 ? 3 : 2, left = 5 - right;
                    s.Parts.Add((w.C[i], w.C[i + 1], w.RowY(i, left), w.RowY(i, right), w.RowY(i + 1, left), w.RowY(i + 1, right), (float)(math.distance(w.Row(i, 2), w.Row(i, 3)) / 2)));
                }
            }
        }

        /// <summary>The shape of a crossing (no road above the others, or a priority junction drawn as one piece): the through arms, else the widest road and its continuation.</summary>
        static void ShapeCrossing(JPoly poly, Walk[] walks, bool[] through, int top, Station[] cuts, List<Strip> strips)
        {
            if (!KeepThrough || poly == null || poly.VN == 0) return;
            int n = walks.Length; var main = new bool[n]; bool any = false; for (int k = 0; k < n; k++) any |= main[k] = through[k];
            if (!any)
            {
                // The widest road that goes on (35° at most) before the widest: at 59.95231, 10.76096 a slip road ends at Maridalsveien, which goes on past it.
                bool On(int k, int l) => l != k && math.dot(Out(walks[l]), Out(walks[k])) < -0.82 && strips[walks[l].Strip].Line.Kind == strips[walks[k].Strip].Line.Kind;
                bool GoesOn(int k) { for (int l = 0; l < n; l++) if (On(k, l)) return true; return false; }
                float Rank(int k) => (GoesOn(k) ? 100 : 0) + (k == top ? 50 : 0) + strips[walks[k].Strip].Line.Lanes.Half;
                int lead = top; for (int k = 0; k < n; k++) if (Rank(k) > Rank(lead)) lead = k; for (int k = 0; k < n; k++) main[k] = k == lead || On(lead, k);
            }
            var shape = new JunctionShape(); for (int k = 0; k < n; k++) shape.Add(walks[k], main[k], cuts[k]);
            ShapeJunction(poly, shape);
        }

        /// <summary>The shape of a side road's mouth: the main road runs past it, unbroken.</summary>
        static void ShapeMouth(JPoly poly, NodePlan node, SideArm arm, Walk side, Station cut, List<Strip> strips)
        {
            if (!KeepThrough || poly == null || poly.VN == 0) return;
            var shape = new JunctionShape(); shape.Add(side, false, cut); var main = new JunctionShape.Arm { Main = true };
            float lift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, node.HalfM); var done = new HashSet<int>();
            foreach (var pc in arm.Pieces)
            {
                if (!done.Add(pc.Strip)) continue; var s = strips[pc.Strip].Smp; float half = strips[pc.Strip].Line.Lanes.Half;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (math.distancesq(s[i].P, node.J.P) > 900 && math.distancesq(s[i + 1].P, node.J.P) > 900) continue;
                    float ya = s[i].RoadY + lift, yb = s[i + 1].RoadY + lift, ca = s[i].Bank * half, cb = s[i + 1].Bank * half; main.Parts.Add((s[i].P, s[i + 1].P, ya + ca, ya - ca, yb + cb, yb - cb, half));   // Bank: rise per metre to the left
                }
            }
            if (main.Parts.Count > 0) { shape.Arms.Add(main); ShapeJunction(poly, shape); }
        }

        static void ShapeJunction(JPoly poly, JunctionShape shape)
        {
            shape.Measure();
            // Rim: kerb points (with their inner point) take the shape's height, their shoulder and skirt the kerb's change; seam points their own.
            int at = poly.V0;
            for (int c = 0; c < poly.KerbP.Length; c++)
                for (int k = 0; k < poly.KerbP[c].Length; k++, at += 4)
                {
                    float y = jv[at].Y, to = shape.Height(jv[at].P, y); poly.KerbY[c][k] = to; jv[at + 1].Y = shape.Height(jv[at + 1].P, jv[at + 1].Y); jv[at].Y = to; jv[at + 2].Y += to - y; jv[at + 3].Y += to - y;
                }
            for (; at < poly.V0 + poly.VN; at++) jv[at].Y = shape.Height(jv[at].P, jv[at].Y);

            // Inner edges whose middle lies beside the surface, the worst first; the rim stays as it is (the roads' last rows meet it there). The polygon's triangles are long and thin: turned to well-shaped ones first and after
            // every new point, or the same thin triangle is split without end. Not in the strip along the kerbs, which carries the edge line.
            var edges = new Dictionary<(int, int), (int a, int b, float off, float y)>(); int added = 0, rim = 0; foreach (var c in poly.KerbP) rim += 4 * c.Length;
            var strip = new HashSet<int>(); for (int v = 0; v < rim; v++) if (v % 4 != 1) strip.Add(poly.V0 + v);
            void Put(int t)
            {
                for (int e = 0; e < 3; e++)
                {
                    int i = jt[t + e], j = jt[t + (e + 1) % 3]; var key = Key(i, j); if (edges.TryGetValue(key, out var x)) { edges[key] = (x.a, t, x.off, x.y); continue; }
                    float off = 0, y = 0;
                    if (jv[i].Uv.x >= -1e-3f && jv[j].Uv.x >= -1e-3f && math.distancesq(jv[i].P, jv[j].P) >= ThroughEdge * ThroughEdge) { float mid = (jv[i].Y + jv[j].Y) / 2; y = shape.Height((jv[i].P + jv[j].P) / 2, mid); off = math.abs(y - mid); }   // the shoulders keep theirs
                    edges[key] = (t, -1, off, y);
                }
            }
            void Drop(int t)
            {
                for (int e = 0; e < 3; e++) { var key = Key(jt[t + e], jt[t + (e + 1) % 3]); var x = edges[key]; if (x.a == t) x.a = x.b; x.b = -1; if (x.a < 0) edges.Remove(key); else edges[key] = x; }
            }
            int Third(int t, (int, int) key) { for (int e = 0; e < 3; e++) if (jt[t + e] != key.Item1 && jt[t + e] != key.Item2) return jt[t + e]; return -1; }
            // The other diagonal, where that makes better triangles (Delaunay).
            var turn = new Stack<(int, int)>();
            void Turn()
            {
                for (int guard = 0; turn.Count > 0 && guard < 4000; guard++)
                {
                    var key = turn.Pop(); if (!edges.TryGetValue(key, out var x) || x.b < 0) continue; int r = Third(x.a, key), s = Third(x.b, key); if (r < 0 || s < 0 || r == s || strip.Contains(key.Item1) || strip.Contains(key.Item2) || strip.Contains(r) || strip.Contains(s)) continue;
                    int e = 0; while (jt[x.a + e] == r || jt[x.a + (e + 1) % 3] == r) e++; int p = jt[x.a + e], q = jt[x.a + (e + 1) % 3];
                    double2 P = jv[p].P, Q = jv[q].P, R = jv[r].P, S = jv[s].P; double way = math.sign(Cross2(Q - P, R - P)), n1 = way * Cross2(S - P, R - P), n2 = way * Cross2(Q - S, R - S); if (n1 < 1e-3 || n2 < 1e-3) continue;
                    double cr = Cross2(P - R, Q - R) * way, cs = Cross2(Q - S, P - S) * way; if (cr * math.dot(P - S, Q - S) + cs * math.dot(P - R, Q - R) >= -1e-6 || edges.ContainsKey(Key(r, s))) continue;
                    int a = x.a, b = x.b; Drop(a); Drop(b); jt[a] = p; jt[a + 1] = s; jt[a + 2] = r; jt[b] = s; jt[b + 1] = q; jt[b + 2] = r; Put(a); Put(b); turn.Push(Key(p, s)); turn.Push(Key(s, q)); turn.Push(Key(q, r)); turn.Push(Key(r, p));
                }
                turn.Clear();
            }
            for (int t = poly.T0; t < poly.T0 + poly.TN; t += 3) Put(t);
            foreach (var key in edges.Keys) turn.Push(key); Turn();
            while (added < ThroughMost)
            {
                (int i, int j) worst = default; float most = ThroughOff; foreach (var kv in edges) if (kv.Value.b >= 0 && kv.Value.off > most) { most = kv.Value.off; worst = kv.Key; }
                if (worst.i == worst.j) break;
                var two = edges[worst]; var A = jv[worst.i]; var B = jv[worst.j]; var at0 = (A.P + B.P) / 2;
                if (math.distance(at0, jv[Third(two.a, worst)].P) < ThroughEdge / 2 || math.distance(at0, jv[Third(two.b, worst)].P) < ThroughEdge / 2) { edges[worst] = (two.a, two.b, 0, two.y); continue; }
                if (jvN == jv.Length) System.Array.Resize(ref jv, jv.Length * 2);
                int v = jvN++; jv[v] = new JVert { P = at0, Y = two.y, Uv = (A.Uv + B.Uv) / 2, Uv1 = A.Uv1, Uv2 = (A.Uv2 + B.Uv2) / 2 }; added++; if (strip.Contains(worst.i) || strip.Contains(worst.j)) strip.Add(v);
                foreach (int t in new[] { two.a, two.b })
                {
                    // The triangle keeps the half at its first end, a new one takes the other; both turn as it did.
                    int e = 0; while (Key(jt[t + e], jt[t + (e + 1) % 3]) != worst) e++;
                    int p = jt[t + e], q = jt[t + (e + 1) % 3], r = jt[t + (e + 2) % 3]; Drop(t);
                    if (jtN + 3 > jt.Length) System.Array.Resize(ref jt, jt.Length * 2);
                    jt[t] = p; jt[t + 1] = v; jt[t + 2] = r; int u = jtN; jt[jtN++] = v; jt[jtN++] = q; jt[jtN++] = r; Put(t); Put(u); turn.Push(Key(q, r)); turn.Push(Key(r, p));
                }
                Turn();
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0; LastThroughVerts += added;
        }

        static double Cross2(double2 a, double2 b) => a.x * b.y - a.y * b.x;
        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        static double2 Out(Walk w) { int i = 1; while (i + 1 < w.N && math.distance(w.C[i], w.C[0]) < 8) i++; return math.normalizesafe(w.C[math.min(i, w.N - 1)] - w.C[0]); }
    }
}
