using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The drawn road surfaces that lie on another road's (owner 2026-12-26: a car sunk in Henrik Ibsens gate). The car's ground knows only the nearest road's height; where a
    /// second one is drawn a little higher over it the wheels stood inside the asphalt. Which stretches are drawn only the mesh knows (a run is left out in a junction, taken by a merged
    /// surface, or another tile's), so it hands over its own quads there, as a <see cref="JunctionPatch.Road"/> patch a run: World.IRoadOverlaps, TileWorld.HeightAt.
    /// </summary>
    public static partial class RibbonMesh
    {
        const double OverlapCell = 8;
        static long OverlapKey(double x, double y) => ((long)(int)math.floor(x / OverlapCell) << 32) | (uint)(int)math.floor(y / OverlapCell);

        /// <summary>A road lying less than this over the other is left to the nearest road's height (m).</summary>
        const float OverlapLeast = 0.03f;

        /// <summary>Per run the 8 m squares where it lies more than <see cref="OverlapLeast"/> over another run it overlaps (from the pairs AssignLayers found within a metre of
        /// height); null: none. A run left out in a junction stands for the polygon that took its place.</summary>
        static Dictionary<int, HashSet<long>> OverlapCells(List<Strip> strips)
        {
            Dictionary<int, HashSet<long>> all = null;
            for (int si = 0; si < strips.Count; si++)
            {
                var st = strips[si];
                if (st.Near == null) continue;
                float half = RoadConstants.FlatHalf(st.Line.Lanes.Half); HashSet<long> cells = null;
                foreach (var (seg, o, oseg) in st.Near)
                {
                    var b = strips[o]; double2 a0 = st.P[seg], a1 = st.P[seg + 1], b0 = b.P[oseg], b1 = b.P[oseg + 1];
                    double reach = half + RoadConstants.FlatHalf(b.Line.Lanes.Half);
                    if (SegSegDist2(a0, a1, b0, b1) >= reach * reach) continue;
                    // The two heights abreast of the other's middle, and of its ends (a side road climbs away from its main road).
                    double2 ab = a1 - a0; double l2 = math.max(math.lengthsq(ab), 1e-9); bool over = false;
                    for (int k = 0; k <= 2 && !over; k++)
                        over = math.lerp(st.Y[seg], st.Y[seg + 1], (float)math.saturate(math.dot(math.lerp(b0, b1, k * 0.5) - a0, ab) / l2)) - math.lerp(b.Y[oseg], b.Y[oseg + 1], k * 0.5f) > OverlapLeast;
                    if (!over) continue;
                    cells ??= new HashSet<long>(LongKeys.Comparer);
                    double2 lo = math.min(a0, a1) - half, hi = math.max(a0, a1) + half;
                    for (double x = lo.x; ; x = math.min(x + OverlapCell, hi.x))
                    {
                        for (double y = lo.y; ; y = math.min(y + OverlapCell, hi.y)) { cells.Add(OverlapKey(x, y)); if (y >= hi.y) break; }
                        if (x >= hi.x) break;
                    }
                }
                if (cells != null) (all ??= new Dictionary<int, HashSet<long>>())[si] = cells;
            }
            return all;
        }

        static readonly List<double2> ovP = new List<double2>(); static readonly List<float> ovY = new List<float>(); static readonly List<int> ovT = new List<int>();

        /// <summary>The drawn quad between two stations' rows, if it reaches into such a square: carriageway, and each shoulder that is drawn there.</summary>
        static void OverlapQuad(VertexBuffer v, int a, int b, int gap, HashSet<long> over, Utm33 origin)
        {
            var o = new double2(origin.E, origin.N);
            double2 At(int i) => o + new double2(v[i].Pos.x, v[i].Pos.z);
            double2 a0 = At(a + 1), a1 = At(a + 4), b0 = At(b + 1), b1 = At(b + 4);
            int n = (int)math.ceil(math.distance((a0 + a1) * 0.5, (b0 + b1) * 0.5) / 4) + 1; bool hit = false;
            for (int i = 0; i <= n && !hit; i++)
            {
                double2 l = math.lerp(a0, b0, (double)i / n), r = math.lerp(a1, b1, (double)i / n);
                for (int k = 0; k <= 2 && !hit; k++) { var p = math.lerp(l, r, k * 0.5); hit = over.Contains(OverlapKey(p.x, p.y)); }
            }
            if (!hit) return;
            int c = ovP.Count; int4 rows = new int4(1, 2, 3, 4);
            for (int k = 0; k < 4; k++) { ovP.Add(At(a + rows[k])); ovY.Add(v[a + rows[k]].Pos.y); ovP.Add(At(b + rows[k])); ovY.Add(v[b + rows[k]].Pos.y); }
            for (int k = 1; k <= 3; k++)
            {
                if (k == 1 && ((gap & 1) != 0 || v[a + 1].UV3.y > 0 || v[b + 1].UV3.y > 0) || k == 3 && ((gap & 2) != 0 || v[a + 4].UV3.y > 0 || v[b + 4].UV3.y > 0)) continue;   // not drawn there
                int q = c + 2 * (k - 1);   // a's row, b's row, a's next, b's next: split as IndexBuffer.Quad does
                ovT.Add(q); ovT.Add(q + 2); ovT.Add(q + 1); ovT.Add(q + 2); ovT.Add(q + 3); ovT.Add(q + 1);
            }
        }

        static void OverlapsDone(bool paved)
        {
            if (ovT.Count > 0) LastJunctionSurfaces.Add(new JunctionPatch { At = ovP[0], Paved = paved, Road = true, TriP = ovP.ToArray(), TriY = ovY.ToArray(), Tri = ovT.ToArray() });
            ovP.Clear(); ovY.Clear(); ovT.Clear();
        }
    }
}
