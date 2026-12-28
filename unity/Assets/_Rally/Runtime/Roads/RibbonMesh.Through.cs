using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Roads
{
    public static partial class RibbonMesh
    {
        /// <summary>False leaves a crossing's polygon stretched between its rim points. Off since 2026-12-28, until the junction surfaces' repair: it split some crossings into hundreds of thin triangles
        /// with the asphalt 11-20 cm over the car's ground in small spots (59.92675, 10.73761), and took 0.9-1.3 s more for a dense Oslo tile.</summary>
        public static bool KeepThrough = false;
        /// <summary>Vertices added to keep a through road's surface even (<see cref="LevelThrough"/>), since the last reset.</summary>
        public static int LastThroughVerts;
        /// <summary>A crossing's surface may differ this much (m) from the road's before its triangles are split; the shortest edge that is split; the most vertices one crossing gets.</summary>
        const float ThroughOff = 0.015f; const double ThroughEdge = 0.8, CutFade = 2; const int ThroughMost = 240;

        /// <summary>
        /// The road that goes on through a crossing keeps its height there; the side roads come to it outside its carriageway. The polygon has only rim points, each with its own arm's height, and its triangles run
        /// right across: on Ring 3 / Maridalsveien (59.95231, 10.76096; 2026-12-27) a corner of the slip road, 0.45 m lower than the main road beside it, pulled the main road 0.28 m down, an edge across both lanes.
        /// The rim points take the through road's height on it and a share of it out to the side roads' cuts; then the triangles are split where they still lie more than <see cref="ThroughOff"/> beside that surface.
        /// </summary>
        static void LevelThrough(JPoly poly, Walk[] walks, bool[] through, int top, Station[] cuts, List<Strip> strips)
        {
            if (!KeepThrough || poly == null || poly.VN == 0) return;
            int n = walks.Length; var main = new List<int>(3); for (int k = 0; k < n; k++) if (through[k]) main.Add(k);
            if (main.Count == 0)
            {
                main.Add(top); double2 o = Out(walks[top]);
                for (int k = 0; k < n; k++) if (k != top && math.dot(Out(walks[k]), o) < -0.82 && strips[walks[k].Strip].Line.Kind == strips[walks[top].Strip].Line.Kind) main.Add(k);   // the same road, 35° at most
            }
            // How far outside the through road the side roads' cuts lie: there the surface is wholly theirs.
            double reach = 6;
            for (int k = 0; k < n; k++)
                if (!main.Contains(k)) for (int r = 2; r <= 3; r++) { Main(cuts[k].RowP[r], out double beyond); reach = math.min(reach, beyond); }
            reach = math.max(0.5, reach);
            // All of it on the through road, none at its reach, and none at a side road's cut: there its own surface, or the next junction's, begins at the row's height.
            float Share(double2 p, double beyond)
            {
                double t = math.saturate(1 - beyond / reach), near = CutFade;
                for (int k = 0; k < n; k++)
                {
                    if (main.Contains(k)) continue; double2 a = cuts[k].RowP[1], ab = cuts[k].RowP[4] - a; near = math.min(near, math.distance(p, a + ab * math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)))));
                }
                double c = near / CutFade; return (float)(t * t * (3 - 2 * t) * (c * c * (3 - 2 * c)));
            }

            // Rim: kerb points (with their inner point, shoulder and skirt) by the kerb's own change, seam points by their own.
            int at = poly.V0;
            for (int c = 0; c < poly.KerbP.Length; c++)
                for (int k = 0; k < poly.KerbP[c].Length; k++, at += 4)
                {
                    float y = jv[at].Y, to = math.lerp(y, Main(jv[at].P, out double beyond), Share(jv[at].P, beyond)); poly.KerbY[c][k] = to;
                    float inner = Main(jv[at + 1].P, out double within);
                    jv[at + 1].Y = math.lerp(jv[at + 1].Y, inner, Share(jv[at + 1].P, within)); jv[at].Y = to; jv[at + 2].Y += to - y; jv[at + 3].Y += to - y;
                }
            for (; at < poly.V0 + poly.VN; at++) { float y = Main(jv[at].P, out double beyond); jv[at].Y = math.lerp(jv[at].Y, y, Share(jv[at].P, beyond)); }

            // Inner edges whose middle lies beside the surface, the longest first; the rim stays as it is (the roads' last rows meet it there).
            var edges = new Dictionary<(int, int), (int a, int b)>(); int added = 0;
            void Add(int t) { for (int e = 0; e < 3; e++) { var key = Key(jt[t + e], jt[t + (e + 1) % 3]); edges[key] = edges.TryGetValue(key, out var x) ? (x.a, t) : (t, -1); } }
            for (int t = poly.T0; t < poly.T0 + poly.TN; t += 3) Add(t);
            while (added < ThroughMost)
            {
                (int i, int j) worst = default; float most = ThroughOff, worstY = 0;
                foreach (var kv in edges)
                {
                    if (kv.Value.b < 0) continue; var (i, j) = kv.Key; var p = (jv[i].P + jv[j].P) / 2; if (jv[i].Uv.x < -1e-3f || jv[j].Uv.x < -1e-3f || math.distancesq(jv[i].P, jv[j].P) < ThroughEdge * ThroughEdge) continue;   // the shoulders keep theirs
                    float y = (jv[i].Y + jv[j].Y) / 2, m = Main(p, out double beyond), want = math.lerp(y, m, Share(p, beyond)); if (math.abs(want - y) > most) { most = math.abs(want - y); worst = (i, j); worstY = want; }
                }
                if (worst.i == worst.j) break;
                var two = edges[worst]; jv.Room(jvN + 1);
                var A = jv[worst.i]; var B = jv[worst.j]; int v = jvN++; jv[v] = new JVert { P = (A.P + B.P) / 2, Y = worstY, Uv = (A.Uv + B.Uv) / 2, Uv1 = A.Uv1, Uv2 = (A.Uv2 + B.Uv2) / 2 }; added++;
                foreach (int t in new[] { two.a, two.b })
                {
                    // The triangle keeps the half at its first end, a new one takes the other; both turn as it did.
                    int e = 0; while (Key(jt[t + e], jt[t + (e + 1) % 3]) != worst) e++;
                    int p = jt[t + e], q = jt[t + (e + 1) % 3], r = jt[t + (e + 2) % 3]; for (int x = 0; x < 3; x++) Drop(Key(jt[t + x], jt[t + (x + 1) % 3]), t);
                    jt.Room(jtN + 3);
                    jt[t] = p; jt[t + 1] = v; jt[t + 2] = r; int u = jtN; jt[jtN++] = v; jt[jtN++] = q; jt[jtN++] = r; Put(t); Put(u);
                }
            }
            poly.VN = jvN - poly.V0; poly.TN = jtN - poly.T0; LastThroughVerts += added;

            void Drop((int, int) key, int t) { var x = edges[key]; if (x.a == t) x = (x.b, -1); else x.b = -1; if (x.a < 0) edges.Remove(key); else edges[key] = x; }
            void Put(int t) { for (int e = 0; e < 3; e++) { var key = Key(jt[t + e], jt[t + (e + 1) % 3]); edges[key] = edges.TryGetValue(key, out var x) ? (x.a, t) : (t, -1); } }
            // The through road's surface beside p (at its edge where p lies outside), and how far outside its carriageway p is.
            float Main(double2 p, out double beyond)
            {
                double best = double.MaxValue; float y = 0; beyond = 0;
                foreach (int k in main)
                {
                    var w = walks[k];
                    for (int i = 0; i + 1 < w.N; i++)
                    {
                        double2 a = w.C[i], ab = w.C[i + 1] - a; double t = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                        double2 l = math.lerp(w.Row(i, 2), w.Row(i + 1, 2), t), r = math.lerp(w.Row(i, 3), w.Row(i + 1, 3), t), lr = r - l; double x = math.dot(p - l, lr) / math.max(1e-9, math.lengthsq(lr)), off = math.distance(p, a + ab * t), half = math.length(lr) / 2, d = math.max(0, off - half);
                        double score = d * 1000 + off; if (score >= best) continue;
                        best = score; beyond = d; y = math.lerp(math.lerp(w.RowY(i, 2), w.RowY(i + 1, 2), (float)t), math.lerp(w.RowY(i, 3), w.RowY(i + 1, 3), (float)t), (float)math.saturate(x));
                    }
                }
                return y;
            }
        }

        static (int, int) Key(int a, int b) => a < b ? (a, b) : (b, a);
        static double2 Out(Walk w) { int i = 1; while (i + 1 < w.N && math.distance(w.C[i], w.C[0]) < 8) i++; return math.normalizesafe(w.C[math.min(i, w.N - 1)] - w.C[0]); }
    }
}
