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
        const float ThroughOff = 0.025f; const double ThroughEdge = 0.8, ThroughThin = 0.25; const int ThroughMost = 160;

        /// <summary>
        /// The shape of a junction's surface: on the road that goes on that road's own height, at a side road's cut the side road's, between them an even turn from the one's slope into the other's. The polygons had only rim points, each
        /// with one of the two heights, and long thin triangles across: where the main road climbs 9 % past a side road (Maridalsveien, 59.95194, 10.76084) the rim fell 0.4 m in the last metre before the corner, and that became a wall
        /// of 0.2 m in the middle of the lane; at 59.95231, 10.76096 a slip road's corner pulled the main road 0.28 m down.
        /// </summary>
        sealed class JunctionShape
        {
            /// <summary>One road of the junction, by pieces: the heights at its left and right edge at both ends. Where it is cut off (its own surface goes on there): the cut's ends.</summary>
            public sealed class Arm
            {
                public bool Main, HasCut; public double2 CutA, CutB; public readonly List<(double2 a, double2 b, float la, float ra, float lb, float rb, float half)> Parts = new List<(double2, double2, float, float, float, float, float)>();

                /// <summary>Its height beside p (at its edge where p lies outside), how far outside its carriageway p is, and how far from its centre line.</summary>
                public float On(double2 p, out double beyond, out double from)
                {
                    double best = double.MaxValue, at = 0; int which = -1;
                    for (int i = 0; i < Parts.Count; i++) { var q = Parts[i]; double2 ab = q.b - q.a, w = p - q.a; double t = math.saturate((w.x * ab.x + w.y * ab.y) / math.max(1e-9, ab.x * ab.x + ab.y * ab.y)), x = w.x - ab.x * t, z = w.y - ab.y * t, d = x * x + z * z; if (d < best) { best = d; at = t; which = i; } }
                    beyond = from = 0; if (which < 0) return 0; var s = Parts[which]; double2 along = s.b - s.a, o = p - (s.a + along * at); from = math.sqrt(best); beyond = math.max(0, from - s.half);
                    float side = (float)math.saturate((o.x * along.y - o.y * along.x) / math.max(1e-6, math.length(along)) / (2 * s.half) + 0.5); return math.lerp(math.lerp(s.la, s.lb, (float)at), math.lerp(s.ra, s.rb, (float)at), side);
                }

                public double Cut(double2 p) { double2 ab = CutB - CutA, w = p - CutA; return math.length(w - ab * math.saturate(math.dot(w, ab) / math.max(1e-9, math.lengthsq(ab)))); }
            }
            public readonly List<Arm> Arms = new List<Arm>();
            /// <summary>Two main roads share the surface as long as the one is less than this much (m) farther than the other: taking the nearer one's height alone made an edge between them. This near its cut (m) one has its own height.</summary>
            const double Shared = 1.5, Fade = 2;

            public float Height(double2 p, float own)
            {
                float y = own; double beyond = double.MaxValue, nearest = double.MaxValue, sum = 0, all = 0; int n = Arms.Count; if (seen.Length < n) seen = new (float y, double beyond, double score)[n + 4];
                for (int i = 0; i < n; i++) if (Arms[i].Main) { float h = Arms[i].On(p, out double d, out double off); seen[i] = (h, d, d + 0.3 * off); beyond = math.min(beyond, d); nearest = math.min(nearest, d + 0.3 * off); }
                for (int i = 0; i < n; i++)
                {
                    var s = Arms[i]; if (!s.Main) continue; double k = 1 - (seen[i].score - nearest) / Shared; if (k <= 0) continue;
                    if (s.HasCut) { double c = s.Cut(p) / Fade; if (c < 1) k *= 1 + 100 * (1 - c) * (1 - c) / (c + 0.01); }
                    sum += k * seen[i].y; all += k;
                }
                if (all > 0) y = (float)(sum / all);
                // The side roads: each has its own height at its cut, the main road's at the main road's edge, evenly between.
                if (beyond <= 0) return y; double cut = double.MaxValue; sum = all = 0;
                for (int i = 0; i < n; i++) { var s = Arms[i]; if (s.Main) continue; double c = s.Cut(p), k = 1 / ((c + 0.01) * (c + 0.01)); cut = math.min(cut, c); sum += k * s.On(p, out _, out _); all += k; }
                if (all <= 0) return y; if (beyond == double.MaxValue) return (float)(sum / all);
                double t = cut + beyond < 1e-6 ? 1 : cut / (cut + beyond); t = 0.5 * t + 0.5 * t * t * (3 - 2 * t); return (float)math.lerp(sum / all, y, t);
            }
            static (float y, double beyond, double score)[] seen = new (float, double, double)[8];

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
            poly.Shape = shape; ShapeJunction(poly, shape);
        }

        /// <summary>The shape of a side road's mouth: the main road runs past it, unbroken.</summary>
        static void ShapeMouth(JPoly poly, NodePlan node, SideArm arm, Walk side, Station cut, List<Strip> strips)
        {
            if (!KeepThrough || poly == null || poly.VN == 0) return;
            var shape = new JunctionShape(); shape.Add(side, false, cut); var main = new JunctionShape.Arm { Main = true };
            double far = math.max(math.distance(cut.RowP[1], node.J.P), math.distance(cut.RowP[4], node.J.P)) + 10; far *= far;   // (the mouth reaches no farther along the main road)
            float lift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, node.HalfM); var done = new HashSet<int>();
            foreach (var pc in arm.Pieces)
            {
                if (!done.Add(pc.Strip)) continue; var s = strips[pc.Strip].Smp; float half = strips[pc.Strip].Line.Lanes.Half;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (math.distancesq(s[i].P, node.J.P) > far && math.distancesq(s[i + 1].P, node.J.P) > far) continue;
                    float ya = s[i].RoadY + lift, yb = s[i + 1].RoadY + lift, ca = s[i].Bank * half, cb = s[i + 1].Bank * half; main.Parts.Add((s[i].P, s[i + 1].P, ya + ca, ya - ca, yb + cb, yb - cb, half));   // Bank: rise per metre to the left
                }
            }
            if (main.Parts.Count > 0) { shape.Arms.Add(main); ShapeJunction(poly, shape); }
        }

        /// <summary>A junction's ground lines go on this far past its cuts (m), and the roads' own begin there.</summary>
        public const double GroundPast = 1.25;
        /// <summary>
        /// The most the ground may reach under a junction's asphalt: at the kerbs what the surface has there or a metre and a half inside, along each road through it the lowest of its breadth there and of the next points'. The ground is
        /// drawn on a 1 m grid from the nearest of these lines, so each answers for what lies beside it.
        /// </summary>
        static void GroundUnder(JPoly poly, JunctionShape shape)
        {
            poly.LowY = new float[poly.KerbP.Length][]; int at = poly.V0;
            for (int c = 0; c < poly.KerbP.Length; c++)
            {
                poly.LowY[c] = new float[poly.KerbP[c].Length];
                for (int k = 0; k < poly.KerbP[c].Length; k++, at += 4) { var p = jv[at].P; if (k > 0 && p.Equals(jv[at - 4].P)) { poly.LowY[c][k] = poly.LowY[c][k - 1]; continue; } float y = jv[at].Y; var inward = math.normalizesafe(p - jv[at + 2].P); poly.LowY[c][k] = math.min(y, math.min(jv[at + 1].Y, shape.Height(p + inward * 1.5, y))); }
            }
            bool Inside(double2 p)
            {
                bool inside = false; double2 was = poly.KerbP[poly.KerbP.Length - 1][^1];
                foreach (var line in poly.KerbP) foreach (var q in line) { if (q.y > p.y != was.y > p.y && p.x < (was.x - q.x) * (p.y - q.y) / (was.y - q.y) + q.x) inside = !inside; was = q; }
                return inside;
            }
            var lines = new List<double2[]>(); var heights = new List<float[]>(); var ps = new List<double2>(); var ys = new List<float>();
            void Close()
            {
                if (ps.Count > 1) { var low = new float[ys.Count]; for (int i = 0; i < low.Length; i++) low[i] = math.min(ys[i], math.min(ys[math.max(0, i - 1)], ys[math.min(low.Length - 1, i + 1)])); lines.Add(ps.ToArray()); heights.Add(low); }
                ps.Clear(); ys.Clear();
            }
            foreach (var arm in shape.Arms)
            {
                foreach (var (a, b, _, _, _, _, half) in arm.Parts)
                {
                    double len = math.distance(a, b); int n = math.max(1, (int)math.ceil(len / 2)); var across = math.normalizesafe(new double2(b.y - a.y, a.x - b.x)) * half;
                    float Low(double2 p) { float y = math.min(shape.Height(p, 0), math.min(shape.Height(p + across * 0.6, 0), shape.Height(p - across * 0.6, 0))); return half < 3 ? y : math.min(y, math.min(shape.Height(p + across * 1.2, 0), shape.Height(p - across * 1.2, 0))); }
                    for (int i = ps.Count > 0 && math.distancesq(ps[ps.Count - 1], a) < 1e-4 ? 1 : 0; i <= n; i++)
                    {
                        var p = math.lerp(a, b, i / (double)n); if (Inside(p)) { ps.Add(p); ys.Add(Low(p)); continue; } if (ps.Count == 0) continue;
                        // Out over the cut and GroundPast on: the road may climb away from it, and the ground's grid reaches a metre back under the junction.
                        double2 io = ps[ps.Count - 1], ou = p; for (int z = 0; z < 6; z++) { var m = (io + ou) / 2; if (Inside(m)) io = m; else ou = m; }
                        float y = Low(io); ps.Add(io); ys.Add(y); ps.Add(io + (b - a) / math.max(1e-6, len) * GroundPast); ys.Add(y); Close();
                    }
                }
                Close();
            }
            if (lines.Count > 0) { poly.LineP = lines.ToArray(); poly.LineY = heights.ToArray(); }
        }

        static void ShapeJunction(JPoly poly, JunctionShape shape)
        {
            // Rim: kerb points (with their inner point) take the shape's height, their shoulder and skirt the kerb's change; seam points their own.
            int at = poly.V0;
            for (int c = 0; c < poly.KerbP.Length; c++)
                for (int k = 0; k < poly.KerbP[c].Length; k++, at += 4)
                {
                    if (k > 0 && jv[at].P.Equals(jv[at - 4].P) && jv[at + 1].P.Equals(jv[at - 3].P)) { float had = jv[at].Y, now = jv[at - 4].Y; poly.KerbY[c][k] = now; jv[at + 1].Y = jv[at - 3].Y; jv[at].Y = now; jv[at + 2].Y += now - had; jv[at + 3].Y += now - had; continue; }
                    float y = jv[at].Y, to = shape.Height(jv[at].P, y); poly.KerbY[c][k] = to; jv[at + 1].Y = jv[at + 1].P.Equals(jv[at].P) ? to : shape.Height(jv[at + 1].P, jv[at + 1].Y); jv[at].Y = to; jv[at + 2].Y += to - y; jv[at + 3].Y += to - y;
                }
            for (; at < poly.V0 + poly.VN; at++) jv[at].Y = shape.Height(jv[at].P, jv[at].Y);
            GroundUnder(poly, shape);

            int rim = 0; foreach (var c in poly.KerbP) rim += 4 * c.Length; Follow(poly, shape, rim, 0);
        }

        /// <summary>The markings over a shaped junction (PieceDecals) follow it: laid from three points across every 2.5 m they were cut through by its surface, whole lane lines in fragments (59.95218, 10.76111).</summary>
        static void DrapeDecal(JPoly decal, JPoly piece) { if (piece.Shape != null && decal.TN > 0) Follow(decal, piece.Shape, 0, DecalLift); }

        /// <summary>Splits a polygon's triangles until they follow the shape (<paramref name="lift"/> over it), the last polygon in the scratch. A decal (a lift) keeps its triangles' layout and may be split at its edges.</summary>
        static void Follow(JPoly poly, JunctionShape shape, int rim, float lift)
        {
            bool decal = lift > 0; float off = decal ? 0.01f : ThroughOff;
            // Inner edges whose middle lies beside the surface; the rim stays as it is (the roads' last rows meet it there). The polygon's triangles are long and thin: turned to well-shaped ones first and after
            // every new point, or the same thin triangle is split without end. Not in the strip along the kerbs, which carries the edge line.
            var edges = shapeEdges; var look = shapeLook; var turn = shapeTurn; edges.Clear(); look.Clear(); turn.Clear(); int added = 0, first = jvN;
            var strip = shapeStrip; strip.Clear(); bool Kerb(int v) => v - poly.V0 < rim && (v - poly.V0) % 4 == 0; bool Strip(int v) => v >= first ? strip[v - first] : v - poly.V0 < rim && (v - poly.V0) % 4 != 1;
            void Put(int t) { for (int e = 0; e < 3; e++) { long key = Key(jt[t + e], jt[t + (e + 1) % 3]); if (edges.TryGetValue(key, out var x)) edges[key] = (x.a, t); else { edges[key] = (t, -1); look.Enqueue(key); } } }
            void Drop(int t)
            {
                for (int e = 0; e < 3; e++) { long key = Key(jt[t + e], jt[t + (e + 1) % 3]); if (!edges.TryGetValue(key, out var x)) continue; int left = x.a == t ? x.b : x.a; if (left < 0) edges.Remove(key); else edges[key] = (left, -1); }
            }
            int Third(int t, int i, int j) { for (int e = 0; e < 3; e++) if (jt[t + e] != i && jt[t + e] != j) return jt[t + e]; return -1; }
            bool Skip(int i, int j) => jv[i].Uv.x < -1e-3f || jv[j].Uv.x < -1e-3f || math.distancesq(jv[i].P, jv[j].P) < ThroughEdge * ThroughEdge || Kerb(i) && Kerb(j);
            // The other diagonal, where that makes better triangles (Delaunay).
            void Turn()
            {
                for (int guard = 0; turn.Count > 0 && guard < 4000; guard++)
                {
                    long key = turn.Pop(); int i = (int)(key >> 32), j = (int)key; if (Strip(i) || Strip(j) || !edges.TryGetValue(key, out var x) || x.b < 0) continue; int r = Third(x.a, i, j), s = Third(x.b, i, j); if (r < 0 || s < 0 || r == s || Strip(r) || Strip(s)) continue;
                    int e = 0; while (jt[x.a + e] == r || jt[x.a + (e + 1) % 3] == r) e++; int p = jt[x.a + e], q = jt[x.a + (e + 1) % 3];
                    double2 P = jv[p].P, Q = jv[q].P, R = jv[r].P, S = jv[s].P; double way = math.sign(Cross2(Q - P, R - P)), n1 = way * Cross2(S - P, R - P), n2 = way * Cross2(Q - S, R - S); if (n1 < 1e-3 || n2 < 1e-3) continue;
                    double cr = Cross2(P - R, Q - R) * way, cs = Cross2(Q - S, P - S) * way; if (cr * math.dot(P - S, Q - S) + cs * math.dot(P - R, Q - R) >= -1e-6 || edges.ContainsKey(Key(r, s))) continue;
                    int a = x.a, b = x.b; Drop(a); Drop(b); jt[a] = p; jt[a + 1] = s; jt[a + 2] = r; jt[b] = s; jt[b + 1] = q; jt[b + 2] = r; Put(a); Put(b); turn.Push(Key(p, s)); turn.Push(Key(s, q)); turn.Push(Key(q, r)); turn.Push(Key(r, p));
                }
                turn.Clear();
            }
            if (!decal)
            {
                // Most junctions are even enough as they are: asked before the edges are put in the table.
                bool beside = false;
                for (int t = poly.T0; t < poly.T0 + poly.TN && !beside; t++)
                {
                    int i = jt[t], j = jt[(t - poly.T0) % 3 == 2 ? t - 2 : t + 1]; if (i > j || Skip(i, j)) continue;
                    float mid = (jv[i].Y + jv[j].Y) / 2; beside = math.abs(shape.Height((jv[i].P + jv[j].P) / 2, mid) - mid) > off;
                }
                if (!beside) return;
            }
            for (int t = poly.T0; t < poly.T0 + poly.TN; t += 3) Put(t);
            if (!decal)
            {
                foreach (long key in look) turn.Push(key); Turn();
            }
            while (added < ThroughMost && look.Count > 0)
            {
                long key = look.Dequeue(); if (!edges.TryGetValue(key, out var two) || two.b < 0 && !decal) continue; int i = (int)(key >> 32), j = (int)key; var A = jv[i]; var B = jv[j]; var at0 = (A.P + B.P) / 2;
                if (Skip(i, j)) continue;   // the shoulders keep theirs, and the kerb stays the line the carve and a car park take
                bool Thin(int t) { var C = jv[Third(t, i, j)].P; return math.abs(Cross2(B.P - A.P, C - A.P)) < ThroughThin * math.distance(A.P, B.P) || math.distance(at0, C) < ThroughEdge / 2; }   // beside the rim, which is not split: without end
                float mid = (A.Y + B.Y) / 2, want = shape.Height(at0, mid) + lift; if (math.abs(want - mid) <= off || Thin(two.a) || two.b >= 0 && Thin(two.b)) continue;
                jv.Room(jvN + 1); int v = jvN++; jv[v] = new JVert { P = at0, Y = want, Uv = (A.Uv + B.Uv) / 2, Uv1 = A.Uv1, Uv2 = (A.Uv2 + B.Uv2) / 2 }; added++; strip.Add(Strip(i) || Strip(j));
                for (int side = 0; side < 2; side++)
                {
                    // The triangle keeps the half at its first end, a new one takes the other; both turn as it did.
                    int t = side == 0 ? two.a : two.b, e = 0; if (t < 0) break; while (Key(jt[t + e], jt[t + (e + 1) % 3]) != key) e++;
                    int p = jt[t + e], q = jt[t + (e + 1) % 3], r = jt[t + (e + 2) % 3]; Drop(t);
                    jt.Room(jtN + 3); jt[t] = p; jt[t + 1] = v; jt[t + 2] = r; int u = jtN; jt[jtN++] = v; jt[jtN++] = q; jt[jtN++] = r; Put(t); Put(u); turn.Push(Key(q, r)); turn.Push(Key(r, p));
                }
                if (decal) turn.Clear(); else Turn();
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0; LastThroughVerts += added;
        }

        static double Cross2(double2 a, double2 b) => a.x * b.y - a.y * b.x;
        static long Key(int a, int b) => a < b ? (long)a << 32 | (uint)b : (long)b << 32 | (uint)a;
        static readonly Dictionary<long, (int a, int b)> shapeEdges = new Dictionary<long, (int a, int b)>(LongKeys.Comparer); static readonly Queue<long> shapeLook = new Queue<long>(); static readonly Stack<long> shapeTurn = new Stack<long>();
        static readonly List<bool> shapeStrip = new List<bool>();
        static double2 Out(Walk w) { int i = 1; while (i + 1 < w.N && math.distance(w.C[i], w.C[0]) < 8) i++; return math.normalizesafe(w.C[math.min(i, w.N - 1)] - w.C[0]); }
    }
}
