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
        struct JunctionShape
        {
            public List<(double2 a, double2 b, float la, float ra, float lb, float rb, float half)> Main;   // the road that goes on, by pieces: the heights at its left and right edge at both ends
            public List<Walk> Sides; public List<(double2 a, double2 b)> Cuts;
            double reach, fade;

            /// <summary>How far outside the main road the side roads' cuts lie: from there on the surface is wholly theirs.</summary>
            public void Measure()
            {
                reach = 8; foreach (var (a, b) in Cuts) { OnMain(a, out double x); OnMain(b, out double y); reach = math.min(reach, math.min(x, y)); }
                reach = math.max(0.5, reach); fade = math.min(2, reach * 0.6);
            }

            public float Height(double2 p, float own)
            {
                float main = OnMain(p, out double beyond); double t = math.saturate(1 - beyond / reach), near = fade; if (t <= 0) return Side(p, own);
                foreach (var (a, b) in Cuts) { var ab = b - a; near = math.min(near, math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab))))); }
                double c = near / fade, share = t * t * (3 - 2 * t) * (c * c * (3 - 2 * c)); return share >= 1 ? main : math.lerp(Side(p, own), main, (float)share);
            }

            /// <summary>The main road's height beside p (at its edge where p lies outside), and how far outside its carriageway p is.</summary>
            float OnMain(double2 p, out double beyond)
            {
                double best = double.MaxValue; float y = 0; beyond = 0;
                foreach (var (a, b, la, ra, lb, rb, half) in Main)
                {
                    double2 ab = b - a; double l2 = math.max(1e-9, math.lengthsq(ab)), t = math.saturate(math.dot(p - a, ab) / l2), off = math.distance(p, a + ab * t), d = math.max(0, off - half), score = d * 1000 + off; if (score >= best) continue;
                    double2 r = new double2(ab.y, -ab.x) / math.sqrt(l2); float x = (float)math.saturate(math.dot(p - (a + ab * t), r) / (2 * half) + 0.5); best = score; beyond = d; y = math.lerp(math.lerp(la, lb, (float)t), math.lerp(ra, rb, (float)t), x);
                }
                return y;
            }

            /// <summary>The nearest side road's height at p; none: the point's own.</summary>
            float Side(double2 p, float own)
            {
                double best = double.MaxValue; float y = own;
                foreach (var w in Sides)
                    for (int i = 0; i + 1 < w.N; i++)
                    {
                        double2 a = w.C[i], ab = w.C[i + 1] - a; double t = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab))), d = math.distancesq(p, a + ab * t); if (d >= best) continue;
                        double2 l = math.lerp(w.Row(i, 2), w.Row(i + 1, 2), t), r = math.lerp(w.Row(i, 3), w.Row(i + 1, 3), t), lr = r - l; float x = (float)math.saturate(math.dot(p - l, lr) / math.max(1e-9, math.lengthsq(lr)));
                        best = d; y = math.lerp(math.lerp(w.RowY(i, 2), w.RowY(i + 1, 2), (float)t), math.lerp(w.RowY(i, 3), w.RowY(i + 1, 3), (float)t), x);
                    }
                return y;
            }

            public static void AddWalk(List<(double2, double2, float, float, float, float, float)> main, Walk w)
            {
                for (int i = 0; i + 1 < w.N; i++)
                {
                    // Row 2 lies left or right of the way out, by the way's own direction.
                    double2 ab = w.C[i + 1] - w.C[i], r = new double2(ab.y, -ab.x); int right = math.dot(w.Row(i, 3) - w.C[i], r) > 0 ? 3 : 2, left = 5 - right;
                    main.Add((w.C[i], w.C[i + 1], w.RowY(i, left), w.RowY(i, right), w.RowY(i + 1, left), w.RowY(i + 1, right), (float)(math.distance(w.Row(i, 2), w.Row(i, 3)) / 2)));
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
                main[top] = true; double2 o = Out(walks[top]);
                for (int k = 0; k < n; k++) if (k != top && math.dot(Out(walks[k]), o) < -0.82 && strips[walks[k].Strip].Line.Kind == strips[walks[top].Strip].Line.Kind) main[k] = true;   // the same road, 35° at most
            }
            var shape = new JunctionShape { Main = new List<(double2, double2, float, float, float, float, float)>(), Sides = new List<Walk>(), Cuts = new List<(double2, double2)>() };
            for (int k = 0; k < n; k++) if (main[k]) JunctionShape.AddWalk(shape.Main, walks[k]); else { shape.Sides.Add(walks[k]); shape.Cuts.Add((cuts[k].RowP[1], cuts[k].RowP[4])); }
            ShapeJunction(poly, shape);
        }

        /// <summary>The shape of a side road's mouth: the main road runs past it, unbroken.</summary>
        static void ShapeMouth(JPoly poly, NodePlan node, SideArm arm, Walk side, Station cut, List<Strip> strips)
        {
            if (!KeepThrough || poly == null || poly.VN == 0) return;
            var shape = new JunctionShape { Main = new List<(double2, double2, float, float, float, float, float)>(), Sides = new List<Walk> { side }, Cuts = new List<(double2, double2)> { (cut.RowP[1], cut.RowP[4]) } };
            float lift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, node.HalfM); var done = new HashSet<int>();
            foreach (var pc in arm.Pieces)
            {
                if (!done.Add(pc.Strip)) continue; var s = strips[pc.Strip].Smp; float half = strips[pc.Strip].Line.Lanes.Half;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (math.distancesq(s[i].P, node.J.P) > 900 && math.distancesq(s[i + 1].P, node.J.P) > 900) continue;
                    float ya = s[i].RoadY + lift, yb = s[i + 1].RoadY + lift, ca = s[i].Bank * half, cb = s[i + 1].Bank * half; shape.Main.Add((s[i].P, s[i + 1].P, ya + ca, ya - ca, yb + cb, yb - cb, half));   // Bank: rise per metre to the left
                }
            }
            if (shape.Main.Count > 0) ShapeJunction(poly, shape);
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

            // Inner edges whose middle lies beside the surface, the worst first; the rim stays as it is (the roads' last rows meet it there).
            var edges = new Dictionary<(int, int), (int a, int b, float off, float y)>(); int added = 0;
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
            void Drop((int, int) key, int t) { var x = edges[key]; if (x.a == t) x.a = x.b; x.b = -1; if (x.a < 0) edges.Remove(key); else edges[key] = x; }
            for (int t = poly.T0; t < poly.T0 + poly.TN; t += 3) Put(t);
            while (added < ThroughMost)
            {
                (int i, int j) worst = default; float most = ThroughOff; foreach (var kv in edges) if (kv.Value.b >= 0 && kv.Value.off > most) { most = kv.Value.off; worst = kv.Key; }
                if (worst.i == worst.j) break;
                var two = edges[worst]; if (jvN == jv.Length) System.Array.Resize(ref jv, jv.Length * 2);
                var A = jv[worst.i]; var B = jv[worst.j]; int v = jvN++; jv[v] = new JVert { P = (A.P + B.P) / 2, Y = two.y, Uv = (A.Uv + B.Uv) / 2, Uv1 = A.Uv1, Uv2 = (A.Uv2 + B.Uv2) / 2 }; added++;
                foreach (int t in new[] { two.a, two.b })
                {
                    // The triangle keeps the half at its first end, a new one takes the other; both turn as it did.
                    int e = 0; while (Key(jt[t + e], jt[t + (e + 1) % 3]) != worst) e++;
                    int p = jt[t + e], q = jt[t + (e + 1) % 3], r = jt[t + (e + 2) % 3]; for (int x = 0; x < 3; x++) Drop(Key(jt[t + x], jt[t + (x + 1) % 3]), t);
                    if (jtN + 3 > jt.Length) System.Array.Resize(ref jt, jt.Length * 2);
                    jt[t] = p; jt[t + 1] = v; jt[t + 2] = r; int u = jtN; jt[jtN++] = v; jt[jtN++] = q; jt[jtN++] = r; Put(t); Put(u);
                }
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0; LastThroughVerts += added;
        }

        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        static double2 Out(Walk w) { int i = 1; while (i + 1 < w.N && math.distance(w.C[i], w.C[0]) < 8) i++; return math.normalizesafe(w.C[math.min(i, w.N - 1)] - w.C[0]); }
    }
}
