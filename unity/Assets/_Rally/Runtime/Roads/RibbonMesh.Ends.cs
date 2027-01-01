using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Road ends closed (owner 2026-12-26: "at en of road make sure we dont see underneath rendered planes"). A ribbon is a sheet some 10 cm over the ground with a skirt along its
    /// sides, and it stopped with an open edge. Now every end of a drawn stretch goes down into the ground:
    /// <list type="bullet">
    /// <item>a <b>blind end</b> (the way ends, no other run ends there, on the ground, not in a car park or square) is rounded: the ribbon's own cross section turned about the end
    /// point, carriageway, shoulder and skirt. That is the surface the car's ground (TileWorld.HeightAt: the distance to the end point) and the carve have had there all the time, so
    /// the wheels stand on what is drawn and nothing steps;</item>
    /// <item><b>any other end</b> (a cut on another road's edge, a change of material whose other run is not drawn, a tile's border, a deck, a car park) gets a face straight down,
    /// <see cref="EndDrop"/> deep: under the surface that goes on there it is never seen, and where none does nobody looks under the road.</item>
    /// </list>
    /// </summary>
    public static partial class RibbonMesh
    {
        /// <summary>The end's skirt goes down this far (m); deeper than the sides' (<see cref="SkirtDrop"/>): past a road's end the ground may fall away.</summary>
        public const float EndDrop = 3f;
        /// <summary>A rounded end reaches at most this far past the way's end before its shoulder begins (m); a narrow road's is a half circle.</summary>
        public const float EndReach = 2.5f;
        /// <summary>Past a rounded end the gravel slopes down this far out (m), 1:3 (owner's phone 2026-12-26: straight down it was a blunt wall half a metre high where the ground lies lower).</summary>
        public const float EndRamp = 3f;
        /// <summary>An end is not blind when another run ends this near (m).</summary>
        const double EndMeets = 1;
        /// <summary>Pieces of the half turn.</summary>
        public const int EndArc = 8;
        /// <summary>A/B (PreviewShots -previewEndsOpen): false leaves the ends open, as before 2026-12-26.</summary>
        public static bool CloseEnds = true;
        /// <summary>Ends closed by the last mesh and their vertices: rounded, straight down.</summary>
        public static int LastRoundEnds, LastFlatEnds, LastEndVerts;
        /// <summary>Surveys (-previewEnds): when set, every end met is kept here (way, end point, the way out, rounded or straight down).</summary>
        public static List<(long way, double2 at, double2 outward, float half, bool round)> EndsRecord;

        static readonly HashSet<long> tubeEnds = new HashSet<long>(LongKeys.Comparer);

        /// <summary>Which ends of the runs are blind: the way's own end on the ground where no other run ends (a run is cut in two at a change of material or width).</summary>
        static void MarkBlindEnds(List<Strip> strips)
        {
            var count = new Dictionary<long, int>(strips.Count * 2, LongKeys.Comparer);
            void Count(double2 p) { long k = EndKey(p); count[k] = count.TryGetValue(k, out var n) ? n + 1 : 1; }
            var cells = new Dictionary<long, List<double2>>(LongKeys.Comparer);
            void Cell(double2 p) { long k = GridKey((int)math.floor(p.x / 4), (int)math.floor(p.y / 4)); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<double2>(2); l.Add(p); }
            foreach (var st in strips) { Count(st.P[0]); Count(st.P[st.P.Length - 1]); Cell(st.P[0]); Cell(st.P[st.P.Length - 1]); }
            // Another end this near is the road going on: two ways that meet in the map ended 0.2 m apart, and a mound was built on the road there (Michael Krohns gate, Bergen, 60.38275, 5.31371).
            bool Beside(double2 p)
            {
                int x = (int)math.floor(p.x / 4), z = (int)math.floor(p.y / 4);
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) if (cells.TryGetValue(GridKey(x + i, z + j), out var l)) foreach (var q in l) { double d2 = math.distancesq(p, q); if (d2 > 1e-4 && d2 < EndMeets * EndMeets) return true; }
                return false;
            }
            tubeEnds.Clear();
            foreach (var st in strips) { var s = st.Smp; int z = s.Count - 1; if (s[0].Tunnel && s[1].Tunnel) tubeEnds.Add(EndKey(st.P[0])); if (s[z].Tunnel && s[z - 1].Tunnel) tubeEnds.Add(EndKey(st.P[z])); }
            foreach (var st in strips)
            {
                st.TubeStart = tubeEnds.Contains(EndKey(st.P[0])); st.TubeEnd = tubeEnds.Contains(EndKey(st.P[st.P.Length - 1]));
                bool Blind(int i) => st.Smp[i].WayEnd && !st.Cov[i] && !st.Smp[i].Bridge && !st.Smp[i].Tunnel && !st.Smp[i].Gallery && count[EndKey(st.P[i])] == 1 && !Beside(st.P[i]);
                st.BlindStart = Blind(0); st.BlindEnd = Blind(st.P.Length - 1);
            }
        }

        /// <summary>
        /// Closes the run being written wherever its quads begin or stop. <paramref name="quads"/>: per station whether the quad that ends there was drawn; <paramref name="at"/>: the first
        /// vertex of the station's row (the second copy where the marking code changes).
        /// </summary>
        static void WriteEnds(Strip st, List<Station> stations, List<bool> quads, List<int> at, List<RoadArea> areas, Utm33 origin, ref Blocks<Vertex> verts, ref int nv, IndexBuffer idx)
        {
            if (!CloseEnds && EndsRecord == null) return;
            int n = stations.Count;
            for (int i = 0; i < n; i++)
            {
                bool before = i > 0 && quads[i], after = i + 1 < n && quads[i + 1];
                if (before == after) continue;
                verts.Room(nv + 40);
                int v0 = nv;
                bool blind = (after ? i == 0 && st.BlindStart : i == n - 1 && st.BlindEnd) && !InArea(areas, stations[i].P);
                if (blind) { wSeg = after ? 0 : st.P.Length - 2; wNear = 0; }
                if (blind && st.Near != null)
                {
                    while (wNear < st.Near.Count && st.Near[wNear].seg < wSeg - 1) wNear++;
                    blind = CoverDepth(st, stations[i].P, stations[i].Y, true) <= 0f;   // it ends on another road's carriageway: nothing past it
                }
                if (EndsRecord != null && (blind || !JunctionEnd(st, stations[i].S)))
                    EndsRecord.Add((st.Line.Id, stations[i].P, new double2(stations[i].N.y, -stations[i].N.x) * (after ? -1 : 1), st.Line.Lanes.Half, blind));
                if (!CloseEnds) continue;
                if (blind) { RoundEnd(st, stations[i], after, at[i], origin, verts, ref nv, idx); LastRoundEnds++; }
                else if (!JunctionEnd(st, stations[i].S) && !InTubeAt(st, stations[i].S)) { FlatEnd(st, after, at[i], OnDeck(st, stations[i].S) ? SkirtDrop : EndDrop, verts, ref nv, idx); LastFlatEnds++; }
                LastEndVerts += nv - v0;
            }
        }

        /// <summary>In a tunnel the floor goes on from wall to wall: nothing to look under.</summary>
        static bool InTubeAt(Strip st, float s)
        {
            var smp = st.Smp; int k = 0;
            while (k + 2 < smp.Count && smp[k + 1].S < s) k++;
            return smp[k].Tunnel && smp[k + 1].Tunnel;
        }

        /// <summary>On a bridge the face stays inside the slab.</summary>
        static bool OnDeck(Strip st, float s)
        {
            var smp = st.Smp; int k = 0;
            while (k + 2 < smp.Count && smp[k + 1].S < s) k++;
            return smp[k].Bridge || smp[k + 1].Bridge;
        }

        /// <summary>The run is cut square at a junction polygon there, which goes on from the same row.</summary>
        static bool JunctionEnd(Strip st, float s)
        {
            if (st.Cuts != null) foreach (var c in st.Cuts) if (c.R <= 0f && math.abs(c.S - s) < 0.02f) return true;
            return false;
        }

        static bool InArea(List<RoadArea> areas, double2 p)
        {
            if (areas != null) foreach (var a in areas) if (a.Outer != null && a.Outer.Count >= 3 && Inside(a.Outer, p)) return true;
            return false;
        }

        static bool Inside(List<Utm33> ring, double2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                if (ring[i].N > p.y != ring[j].N > p.y && p.x < (ring[j].E - ring[i].E) * (p.y - ring[i].N) / (ring[j].N - ring[i].N) + ring[i].E) inside = !inside;
            return inside;
        }

        /// <summary>The style an end is drawn with: the run's surface, no lines; a polygon's UVs (UV0.x = metres inside the kerb).</summary>
        static float2 EndUv1(Strip st) => new float2(st.Line.Lanes.Half + 16 * (st.Line.Style | RoadMarkings.UnmarkedBit), -1);

        /// <summary>A face straight down from the row's shoulder edges and carriageway (rows 1 to 4; seen from above it is a line, so nothing lies double at a joint), and a triangle to the foot of either side's sloping skirt (rows 0 and 5).</summary>
        static void FlatEnd(Strip st, bool start, int row, float drop, Blocks<Vertex> verts, ref int nv, IndexBuffer idx)
        {
            var uv1 = EndUv1(st);
            float skirt = -RoadConstants.ShoulderOf(st.Line.Lanes.Half) - SkirtOut;
            float3 across = verts[row + 4].Pos - verts[row + 1].Pos;
            var side = math.normalizesafe(new float2(across.x, across.z));      // from the −N to the +N edge; N is left of the direction along the run
            var outward = new float3(side.y, 0, -side.x) * (start ? -1f : 1f);
            int b = nv;
            for (int k = 1; k <= 4; k++)
                for (int low = 0; low < 2; low++)
                {
                    ref var vx = ref verts[nv++];
                    vx = verts[row + k];
                    if (low == 1) vx.Pos.y -= drop;
                    vx.UV = new float2(skirt, vx.UV.y); vx.UV1 = uv1; vx.UV2 = float2.zero; vx.UV3 = new float2(vx.UV3.x, 0);
                }
            for (int k = 0; k < 3; k++) Face(verts, idx, b + 2 * k, b + 2 * k + 2, b + 2 * k + 3, b + 2 * k + 1, outward);
            for (int k = 0; k < 2; k++)
            {
                verts[nv] = verts[b + 6 * k]; verts[nv].Pos = verts[row + 5 * k].Pos;
                Tri(verts, idx, nv++, b + 6 * k, b + 6 * k + 1, outward);
            }
        }

        /// <summary>The cross section turned about the end point: a fan (the carriageway), the shoulder's ring and the skirt's.</summary>
        static void RoundEnd(Strip st, Station q, bool start, int row, Utm33 origin, Blocks<Vertex> verts, ref int nv, IndexBuffer idx)
        {
            float half = st.Line.Lanes.Half, shoulder = RoadConstants.ShoulderOf(half), reach = math.min(half, EndReach);
            var uv1 = EndUv1(st);
            float v = verts[row].UV.y, layer = verts[row].UV3.x;
            var centre = new float3((float)(q.P.x - origin.E), q.Y + RoadConstants.RoadLift + RoadConstants.SurfaceLift(0, half), (float)(q.P.y - origin.N));
            var n = (float2)q.N; var outward = new float2(n.y, -n.x) * (start ? -1f : 1f);
            // The row's own edges, wherever a taper or a fold has put them, so the end meets the ribbon exactly.
            float3 neg = verts[row + 2].Pos, pos = verts[row + 3].Pos, negSh = verts[row + 1].Pos, posSh = verts[row + 4].Pos;
            void V(ref Vertex vx, float3 p, float inside) { vx.Pos = p; vx.Normal = new float3(0, 1, 0); vx.UV = new float2(inside, v); vx.UV1 = uv1; vx.UV2 = float2.zero; vx.UV3 = new float2(layer, 0); }
            int c = nv;
            V(ref verts[nv++], centre, half);
            for (int k = 0; k <= EndArc; k++)
            {
                float a = math.PI * k / EndArc, cos = math.cos(a), sin = math.sin(a), w = math.abs(cos);
                float3 edge = cos >= 0 ? pos : neg, edgeSh = cos >= 0 ? posSh : negSh;
                float3 Ring(float3 at, float past) => new float3(centre.x + (at.x - centre.x) * w + outward.x * sin * past, math.lerp(centre.y, at.y, w), centre.z + (at.z - centre.z) * w + outward.y * sin * past);
                float3 kerb = Ring(edge, reach), sh = Ring(edgeSh, reach + shoulder);
                sh.y = kerb.y - (RoadConstants.SurfaceLift(0, half) - RoadConstants.RoadRibbonLift);
                if (k == 0) { kerb = pos; sh = posSh; } else if (k == EndArc) { kerb = neg; sh = negSh; }
                bool shut = false;
                if (st.Near != null && k > 0 && k < EndArc)
                {
                    // Another road's carriageway beside the end: the gravel stops at its edge.
                    float On(float t) { var p = math.lerp(centre, sh, t); return CoverDepth(st, new double2(origin.E + p.x, origin.N + p.z), q.Y, true); }
                    if (On(1f) > 0f)
                    {
                        shut = true; float free = 0f, on = 1f;
                        for (int j = 0; j < 8; j++) { float mid = (free + on) * 0.5f; if (On(mid) > 0f) on = mid; else free = mid; }
                        sh = math.lerp(centre, sh, free); kerb = math.lerp(centre, kerb, math.min(1f, free * (reach + shoulder) / reach));
                    }
                }
                // A lower road's lane beside the end: neither the turn nor the gravel's slope reaches over it (a pedestrian street ending 1.6 m above Allehelgens gate, Bergen, 60.39245, 5.32995, had its slope on the road).
                float ramp = math.lerp(SkirtOut, EndRamp, sin);
                if (st.Lower != null && k > 0 && k < EndArc)
                {
                    bool Low(float3 p) => InLowerLane(st, new double2(origin.E + p.x, origin.N + p.z), q.Y) > 0f;
                    float Free(float3 a, float3 b) { float free = 0f, on = 1f; for (int j = 0; j < 8; j++) { float mid = (free + on) * 0.5f; if (Low(math.lerp(a, b, mid))) on = mid; else free = mid; } return free; }
                    if (Low(sh)) { float free = Free(centre, sh); sh = math.lerp(centre, sh, free); kerb = math.lerp(centre, kerb, math.min(1f, free * (reach + shoulder) / reach)); ramp = 0f; }
                    else { var out2 = math.normalizesafe(new float2(sh.x - centre.x, sh.z - centre.z), outward); var foot = sh + new float3(out2.x, 0, out2.y) * ramp; if (Low(foot)) ramp *= Free(sh, foot); }
                }
                var dir = math.normalizesafe(new float2(sh.x - centre.x, sh.z - centre.z), outward);
                int ring = nv;
                V(ref verts[nv++], kerb, 0);
                V(ref verts[nv++], sh, -shoulder);
                // The turn's first and last foot are the side skirts' own, so nothing stands open between them.
                V(ref verts[nv++], k == 0 ? verts[row + 5].Pos : k == EndArc ? verts[row].Pos : sh + (shut ? new float3(0, -SkirtDrop, 0) : new float3(dir.x, 0, dir.y) * ramp - new float3(0, math.lerp(SkirtDrop, EndRamp / 3, sin), 0)), -shoulder - SkirtOut);
                if (wGround == null) continue;
                if (k > 0 && k < EndArc) FollowGround(sh, ref verts[ring + 2].Pos, origin);
                verts[ring + 2].Pos.y -= 0.5f * sin;   // the ground between two of the turn's feet
            }
            var up = new float3(0, 1, 0);
            Tri(verts, idx, c, c + 1, c + 1 + 3 * EndArc, up);   // between the row and the fan's middle: next to nothing, but no crack where a taper has moved the row
            for (int k = 0; k < EndArc; k++)
            {
                int a = c + 1 + 3 * k, b = a + 3;
                Tri(verts, idx, c, a, b, up);
                Face(verts, idx, a, b, b + 1, a + 1, up);
                Face(verts, idx, a + 1, b + 1, b + 2, a + 2, up);
            }
        }

        static void Face(Blocks<Vertex> verts, IndexBuffer idx, int a, int b, int c, int d, float3 seenFrom) { Tri(verts, idx, a, b, c, seenFrom); Tri(verts, idx, a, c, d, seenFrom); }

        /// <summary>A triangle wound to be seen from <paramref name="seenFrom"/> (Unity: clockwise).</summary>
        static void Tri(Blocks<Vertex> verts, IndexBuffer idx, int a, int b, int c, float3 seenFrom)
        {
            bool ok = math.dot(math.cross(verts[b].Pos - verts[a].Pos, verts[c].Pos - verts[a].Pos), seenFrom) >= 0;
            idx.Add((uint)a); idx.Add((uint)(ok ? b : c)); idx.Add((uint)(ok ? c : b));
        }
    }
}
