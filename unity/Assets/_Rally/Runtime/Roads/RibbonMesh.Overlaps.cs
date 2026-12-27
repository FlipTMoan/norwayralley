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

        /// <summary>The 8 m squares where two runs' surfaces lie on each other (from the pairs AssignLayers found within a metre of height); null: none.</summary>
        static HashSet<long> OverlapCells(List<Strip> strips)
        {
            HashSet<long> cells = null;
            foreach (var st in strips)
            {
                if (st.Near == null) continue;
                float half = RoadConstants.FlatHalf(st.Line.Lanes.Half);
                foreach (var (seg, o, oseg) in st.Near)
                {
                    var b = strips[o]; double2 a0 = st.P[seg], a1 = st.P[seg + 1];
                    double reach = half + RoadConstants.FlatHalf(b.Line.Lanes.Half);
                    if (SegSegDist2(a0, a1, b.P[oseg], b.P[oseg + 1]) >= reach * reach) continue;
                    cells ??= new HashSet<long>(LongKeys.Comparer);
                    double2 lo = math.min(a0, a1) - half, hi = math.max(a0, a1) + half;
                    for (double x = lo.x; ; x = math.min(x + OverlapCell, hi.x))
                    {
                        for (double y = lo.y; ; y = math.min(y + OverlapCell, hi.y)) { cells.Add(OverlapKey(x, y)); if (y >= hi.y) break; }
                        if (x >= hi.x) break;
                    }
                }
            }
            return cells;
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
            for (int k = 1; k <= 3; k++)
            {
                if (k == 1 && ((gap & 1) != 0 || v[a + 1].UV3.y > 0 || v[b + 1].UV3.y > 0) || k == 3 && ((gap & 2) != 0 || v[a + 4].UV3.y > 0 || v[b + 4].UV3.y > 0)) continue;   // not drawn there
                int c = ovP.Count;
                foreach (int i in stackalloc int[] { a + k, a + k + 1, b + k, b + k + 1 }) { ovP.Add(At(i)); ovY.Add(v[i].Pos.y); }
                ovT.Add(c); ovT.Add(c + 1); ovT.Add(c + 2); ovT.Add(c + 1); ovT.Add(c + 3); ovT.Add(c + 2);
            }
        }

        static void OverlapsDone(bool paved)
        {
            if (ovT.Count > 0) LastJunctionSurfaces.Add(new JunctionPatch { At = ovP[0], Paved = paved, Road = true, TriP = ovP.ToArray(), TriY = ovY.ToArray(), Tri = ovT.ToArray() });
            ovP.Clear(); ovY.Clear(); ovT.Clear();
        }
    }
}
