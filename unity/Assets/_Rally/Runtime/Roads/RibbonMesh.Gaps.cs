using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    public static partial class RibbonMesh
    {
        /// <summary>
        /// Two runs side by side whose carriageways are less than this apart (two halves of a street, service ways along each other, a slip
        /// road beside its road) get the strip between them paved (<see cref="GapPaving"/>): a sliver of gravel shoulder and verge a metre or
        /// two wide between two asphalt surfaces is no real road's layout (2026-11-25: with the roads at their real width such gaps opened
        /// where the 10.5 m ribbons used to overlap). Wider gaps stay ground: a median or island.
        /// </summary>
        public const float GapPave = 3f;
        /// <summary>Side by side: within about 30° of each other.</summary>
        const double GapCos = 0.85;
        /// <summary>At most this height step across a paved gap (else one road is on an embankment beside the other).</summary>
        const float GapStep = 0.3f;

        struct GapQuad { public double2 A0, A1, B0, B1; public float YA0, YA1, YB0, YB1, V0, V1, Half, Layer; public bool Paved; public double2 At; }

        static readonly HashSet<long> scratchBeside = new HashSet<long>(LongKeys.Comparer);

        /// <summary>
        /// For every pair of runs found side by side (<see cref="AssignLayers"/>: <see cref="GapPave"/>), per sample of the lower-index run and
        /// per side: the nearest segment of the other run beside it, the gap between the two carriageway edges; consecutive samples with a gap
        /// of 5 cm to <see cref="GapPave"/> where both are drawn give a quad from one edge to the other (a flat paved strip, one layer over both).
        /// </summary>
        static List<GapQuad> GapPaving(List<Strip> strips)
        {
            var quads = new List<GapQuad>();
            foreach (var key in scratchBeside)
            {
                int ai = (int)(key >> 32), bi = (int)(key & 0xffffffff);
                var A = strips[ai]; var B = strips[bi];
                float hA = A.Line.Lanes.Half, hB = B.Line.Lanes.Half;
                int n = A.Smp.Count, m = B.Smp.Count;
                if (n < 2 || m < 2) continue;
                var g = new float[n]; var yB = new float[n]; var side = new int[n];
                int hint = -1;
                for (int i = 0; i < n; i++)
                {
                    g[i] = float.NaN;
                    double2 p = A.P[i];
                    // The segment of B nearest the sample (a window around the last one: the runs are side by side).
                    int lo = hint < 0 ? 0 : math.max(0, hint - 3), hi = hint < 0 ? m - 2 : math.min(m - 2, hint + 3);
                    double best = double.MaxValue; int bj = -1; double bt = 0;
                    for (int j = lo; j <= hi; j++)
                    {
                        double2 b0 = B.P[j], ab = B.P[j + 1] - b0; double l2 = math.lengthsq(ab);
                        if (l2 < 1e-9) continue;
                        double t = math.saturate(math.dot(p - b0, ab) / l2);
                        double d = math.distancesq(p, b0 + ab * t);
                        if (d < best) { best = d; bj = j; bt = t; }
                    }
                    if (bj < 0) continue;
                    hint = bj;
                    double2 q0 = B.P[bj], q1 = B.P[bj + 1], foot = math.lerp(q0, q1, bt);
                    if ((bt <= 0 && bj == 0) || (bt >= 1 && bj == m - 2)) continue;   // past B's end
                    if (math.abs(math.dot(math.normalizesafe(q1 - q0), math.normalizesafe(A.Smp[math.min(i + 1, n - 1)].P - A.Smp[math.max(i - 1, 0)].P))) < GapCos) continue;
                    double2 nA = A.N[i];
                    double lat = math.dot(foot - p, nA);
                    double gap = math.abs(lat) - hA - hB;
                    if (gap < 0.05 || gap > GapPave) continue;
                    float y = math.lerp(B.Y[bj], B.Y[bj + 1], (float)bt);
                    if (math.abs(y - A.Y[i]) > GapStep) continue;
                    float sB = math.lerp(B.Smp[bj].S, B.Smp[bj + 1].S, (float)bt);
                    if (!IsDrawn(A.Drawn, A.Smp[i].S) || !IsDrawn(B.Drawn, sB)) continue;
                    g[i] = (float)gap; yB[i] = y; side[i] = lat > 0 ? 1 : -1;
                }
                float lift = RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, 1);
                float along = AlongScale(A.Line.WayLength);
                float layer = math.max(A.Layer, B.Layer) + 2;
                for (int i = 0; i + 1 < n; i++)
                {
                    if (float.IsNaN(g[i]) || float.IsNaN(g[i + 1]) || side[i] != side[i + 1]) continue;
                    if (!IsDrawn(A.Drawn, (A.Smp[i].S + A.Smp[i + 1].S) * 0.5f)) continue;
                    double2 n0 = A.N[i] * side[i], n1 = A.N[i + 1] * side[i];
                    var qd = new GapQuad
                    {
                        A0 = A.P[i] + n0 * hA, A1 = A.P[i + 1] + n1 * hA,
                        B0 = A.P[i] + n0 * (hA + g[i]), B1 = A.P[i + 1] + n1 * (hA + g[i + 1]),
                        YA0 = A.Y[i] + lift, YA1 = A.Y[i + 1] + lift, YB0 = yB[i] + lift, YB1 = yB[i + 1] + lift,
                        V0 = A.Smp[i].S * along / 4f, V1 = A.Smp[i + 1].S * along / 4f, Half = hA, Layer = layer,
                        Paved = A.Line.Paved && B.Line.Paved,
                    };
                    qd.At = (qd.A0 + qd.B1) * 0.5;
                    quads.Add(qd);
                }
            }
            return quads;
        }

        /// <summary>The paved gaps (<see cref="GapPaving"/>) as junction polygons with no line (code 0, 1 m inside the kerb everywhere: no edge
        /// line, no shoulder) one layer over both runs; each is also the car's ground.</summary>
        static void EmitGaps(List<GapQuad> gaps, List<UCluster> unions, Bounds25833? own, Utm33 origin, ref Vertex[] verts, ref int nv, IndexBuffer tarmac, IndexBuffer gravel)
        {
            if (gaps == null) return;
            HashSet<int> merged = null;
            if (unions != null) foreach (var u in unions) if (u.Gaps != null) { merged ??= new HashSet<int>(); merged.UnionWith(u.Gaps); }
            for (int gi = 0; gi < gaps.Count; gi++)
            {
                var q = gaps[gi];
                if (!Owns(own, q.At) || merged != null && merged.Contains(gi)) continue;   // a merged cluster's outline paves it
                if (nv + 4 > verts.Length) { System.Array.Resize(ref verts, More(verts.Length, nv + 4)); scratchVerts = verts; }
                int b = nv;
                var vs = verts; int k = nv;
                void V(double2 p, float y, float v)
                {
                    ref var vx = ref vs[k++];
                    vx.Pos = new float3((float)(p.x - origin.E), y, (float)(p.y - origin.N));
                    vx.Normal = new float3(0, 1, 0); vx.UV = new float2(1, v); vx.UV1 = new float2(q.Half, -1); vx.UV2 = new float2(-99, 0); vx.UV3 = new float2(q.Layer, 0);
                }
                V(q.A0, q.YA0, q.V0); V(q.A1, q.YA1, q.V1); V(q.B1, q.YB1, q.V1); V(q.B0, q.YB0, q.V0);
                nv = k;
                var idx = q.Paved ? tarmac : gravel;
                // Counter-clockwise in (E, N) is written clockwise (Unity's front face seen from above).
                double cr = (q.A1.x - q.A0.x) * (q.B1.y - q.A0.y) - (q.A1.y - q.A0.y) * (q.B1.x - q.A0.x);
                uint u = (uint)b;
                if (cr > 0) { idx.Add(u); idx.Add(u + 2); idx.Add(u + 1); idx.Add(u); idx.Add(u + 3); idx.Add(u + 2); }
                else { idx.Add(u); idx.Add(u + 1); idx.Add(u + 2); idx.Add(u); idx.Add(u + 2); idx.Add(u + 3); }
                LastJunctionSurfaces.Add(new JunctionPatch
                {
                    At = q.At, Paved = q.Paved,
                    TriP = new[] { q.A0, q.A1, q.B1, q.B0 }, TriY = new[] { q.YA0, q.YA1, q.YB1, q.YB0 }, Tri = new[] { 0, 1, 2, 0, 2, 3 },
                });
            }
        }
    }
}
