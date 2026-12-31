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
        /// <summary>A road lying less than this over the other is left to the nearest road's height (m).</summary>
        const float OverlapLeast = 0.03f;
        /// <summary>A junction polygon or merged surface reaches this far past its ways' flat bands (its fillets and paved gaps), and one up to this much lower still reaches under a street's edge (m).
        /// The square at Torget lay 1.2 m under Strandkaien's lane, and the car stood on it inside the street (Bergen, 60.39428, 5.32457).</summary>
        const float PolygonReach = 4f, PolygonDrop = 2f;

        /// <summary>
        /// Per segment of a run which strips of it (bits 1 left shoulder, 2 carriageway, 4 right shoulder) lie more than <see cref="OverlapLeast"/> over another run's surface where that
        /// other one answers for the car's ground: it is the nearer by RoadGraph.Nearest's measure (the distance past its flat band), or it is left out there for a junction polygon. Null: none.
        /// </summary>
        static byte[] OverlapMask(List<Strip> strips, Strip st)
        {
            if (st.Near == null && st.Lower == null) return null;
            byte[] mask = null; float half = st.Line.Lanes.Half, flat = RoadConstants.FlatHalf(half);
            for (int list = 0; list < 2; list++) foreach (var (seg, o, oseg) in (list == 0 ? st.Near : st.Lower) ?? NoPairs)
            {
                var b = strips[o]; if (list == 1 && (IsDrawn(b.Drawn, (b.Smp[oseg].S + b.Smp[oseg + 1].S) * 0.5f) || st.Y[seg] - b.Y[oseg] > PolygonDrop)) continue;   // a drawn lower road is not this one's height
                double2 a0 = st.P[seg], a1 = st.P[seg + 1], b0 = b.P[oseg], ab = b.P[oseg + 1] - b0; double l2 = math.max(math.lengthsq(ab), 1e-9);
                float halfB = b.Line.Lanes.Half, flatB = RoadConstants.FlatHalf(halfB);
                bool polygon = !IsDrawn(b.Drawn, (b.Smp[oseg].S + b.Smp[oseg + 1].S) * 0.5f);
                for (int k = 0; k < 5; k++)
                {
                    float off = k == 0 ? -(half + flat) * 0.5f : k == 4 ? (half + flat) * 0.5f : (k - 2) * 0.8f * half; byte bit = (byte)(k == 0 ? 1 : k == 4 ? 4 : 2);
                    if (mask != null && (mask[seg] & bit) != 0) continue;
                    for (int t = 0; t <= 2; t++)
                    {
                        var p = math.lerp(a0 + st.N[seg] * off, a1 + st.N[seg + 1] * off, t * 0.5);
                        double along = math.dot(p - b0, ab) / l2; if (along < -0.1 || along > 1.1) continue;
                        float d = (float)math.distance(p, b0 + ab * along);
                        if (d > (polygon ? flatB + PolygonReach : flatB) || !polygon && d - flatB > math.abs(off) - flat + 0.3f) continue;
                        if (math.lerp(st.Y[seg], st.Y[seg + 1], t * 0.5f) + RoadConstants.SurfaceLift(math.abs(off), half) - math.lerp(b.Y[oseg], b.Y[oseg + 1], (float)along) - RoadConstants.SurfaceLift(d, halfB) <= OverlapLeast) continue;
                        mask ??= new byte[st.P.Length]; mask[seg] |= bit; break;
                    }
                }
            }
            return mask;
        }

        static readonly List<(int seg, int strip, int oseg)> NoPairs = new List<(int, int, int)>();
        static readonly List<double2> ovP = new List<double2>(); static readonly List<float> ovY = new List<float>(); static readonly List<int> ovT = new List<int>();

        /// <summary>Of a drawn quad between the stations at <paramref name="sa"/> and <paramref name="sb"/> the parts <see cref="OverlapMask"/> names (a shoulder only where it is drawn).</summary>
        static void OverlapQuad(Blocks<Vertex> v, int a, int b, float sa, float sb, int gap, Strip st, byte[] mask, Utm33 origin)
        {
            if (sb - sa < 0.01f) return;
            var o = new double2(origin.E, origin.N); var smp = st.Smp;
            int drawn = ((gap & 1) != 0 || v[a + 1].UV3.y > 0 || v[b + 1].UV3.y > 0 ? 0 : 1) | 2 | ((gap & 2) != 0 || v[a + 4].UV3.y > 0 || v[b + 4].UV3.y > 0 ? 0 : 4);
            // The quads come in order along the run: on from where the last one began.
            if (ovAt + 1 >= smp.Count || smp[ovAt].S > sa) ovAt = 0;
            while (ovAt + 2 < smp.Count && smp[ovAt + 1].S <= sa + 0.01f) ovAt++;
            for (int i = ovAt; i + 1 < smp.Count && smp[i].S < sb - 0.01f; i++)
            {
                if (smp[i + 1].S <= sa + 0.01f || (mask[i] & drawn) == 0) continue;
                int bits = mask[i] & drawn, j = i;
                while (j + 2 < smp.Count && smp[j + 1].S < sb - 0.01f && (mask[j + 1] & drawn) == bits) j++;
                float f0 = math.saturate((smp[i].S - sa) / (sb - sa)), f1 = math.saturate((smp[j + 1].S - sa) / (sb - sa));
                for (int k = 1; k <= 3; k++)
                {
                    if ((bits & (1 << (k - 1))) == 0) continue;
                    int c = ovP.Count;
                    for (int e = 0; e < 4; e++)
                    {
                        var p = math.lerp(v[a + k + (e >> 1)].Pos, v[b + k + (e >> 1)].Pos, (e & 1) == 0 ? f0 : f1);
                        ovP.Add(o + new double2(p.x, p.z)); ovY.Add(p.y);
                    }
                    ovT.Add(c); ovT.Add(c + 2); ovT.Add(c + 1); ovT.Add(c + 2); ovT.Add(c + 3); ovT.Add(c + 1);
                }
                i = j;
            }
        }

        static int ovAt;

        static void OverlapsDone(bool paved)
        {
            ovAt = 0;
            if (ovT.Count > 0)
            {
                var patch = new JunctionPatch { At = ovP[0], Paved = paved, Road = true, TriP = new NearPoints(ovP[0], ovP.Count), TriY = ovY.ToArray(), Tri = new Corners(ovT.Count, ovP.Count) };
                for (int i = 0; i < ovP.Count; i++) patch.TriP[i] = ovP[i];
                for (int i = 0; i < ovT.Count; i++) patch.Tri[i] = ovT[i];
                LastJunctionSurfaces.Add(patch);
            }
            ovP.Clear(); ovY.Clear(); ovT.Clear();
        }
    }
}
