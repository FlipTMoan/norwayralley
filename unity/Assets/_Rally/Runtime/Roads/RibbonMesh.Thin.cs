using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The cross-sections a run's surface needs, no more (tasks/plan_20261227_phone_memory.md). A run has a station at every sample (5 m) and also
    /// where it is drawn by another tile or lies inside a junction; a straight, evenly graded stretch is the same surface with its ends alone.
    /// Worked out on the finished vertices, so whatever a station carries (marking, mouths, cover, taper, edge) is kept: one is left out only where
    /// every one of its rows lies on the straight line between those that stay.
    /// </summary>
    public static partial class RibbonMesh
    {
        /// <summary>False: every station (surveys, before / after).</summary>
        public static bool ThinStations = true;
        /// <summary>A row left out lies within this of what is drawn (m, across; in height <see cref="ThinHeight"/>: the drawn road and the car's ground
        /// stay within 6 mm, RoadBumpTests), and its other values within a like share of theirs.</summary>
        const float ThinTolerance = 0.01f, ThinHeight = 0.003f;
        /// <summary>A quad's two triangles meet along its diagonal: where its ends are banked differently its middle is off by a quarter of the difference (m).</summary>
        const float ThinTwist = 0.0015f;
        /// <summary>At most this many stations in one quad (60 m on 5 m samples), and as many looks per station.</summary>
        const int ThinReach = 12;
        /// <summary>Stations written and stations left of the last build (survey).</summary>
        public static int LastStations, LastStationsKept;

        /// <summary>Per station of the run being written: its rows for the quad before it and for the one after (they differ where the marking changes),
        /// and the quad before it: -1 not drawn, else <see cref="GapSides"/>.</summary>
        static int[] tIn = new int[256], tOut = new int[256], tQuad = new int[256];
        static int tN;

        static void ThinAdd(int inBase, int outBase, int quad)
        {
            if (tN == tIn.Length) { System.Array.Resize(ref tIn, tN * 2); System.Array.Resize(ref tOut, tN * 2); System.Array.Resize(ref tQuad, tN * 2); }
            tIn[tN] = inBase; tOut[tN] = outBase; tQuad[tN++] = quad;
        }

        /// <summary>The run's quads into <paramref name="idx"/>, its vertices from <paramref name="v0"/> on moved together over those no quad uses; <paramref name="rowsAt"/>
        /// gets where the rows of the stations that stay begin (every end of a drawn stretch stays: RibbonMesh.Ends closes it).</summary>
        static void ThinRun(Blocks<Vertex> verts, int v0, ref int nv, IndexBuffer idx, List<int> rowsAt, Strip st, List<Station> stations, byte[] over, Utm33 origin)
        {
            LastStations += tN;
            int w = v0, lastFrom = -1, lastAt = -1;
            // Rows only ever move down, in order, so what is still to be read is never written over.
            int Move(int from)
            {
                if (from == lastFrom) return lastAt;
                for (int k = 0; k < Rows; k++) verts[w + k] = verts[from + k];
                lastFrom = from; lastAt = w; w += Rows; LastStationsKept++;
                return lastAt;
            }
            for (int i = 0; i + 1 < tN; )
            {
                int gap = tQuad[i + 1];
                if (gap < 0) { i++; continue; }
                int a = Move(tOut[i]), c = i + 1;
                rowsAt[i] = a;
                if (ThinStations)
                {
                    FunnelOpen();
                    while (c + 1 < tN && tQuad[c + 1] == gap && tIn[c] == tOut[c] && c + 1 - i <= ThinReach && FunnelNarrow(verts, a, tOut[c]) && FunnelHolds(verts, a, tIn[c + 1])) c++;
                }
                int b = Move(tIn[c]);
                rowsAt[c] = b;
                for (int k = 0; k < Rows - 1; k++)
                {
                    if ((gap & 1) != 0 && k <= 1 || (gap & 2) != 0 && k >= 3) continue;   // a side road's surface is there
                    idx.Quad((uint)(a + k), (uint)(b + k));
                }
                if (over != null) OverlapQuad(verts, a, b, stations[i].S, stations[c].S, gap, st, over, origin);
                i = c;
            }
            nv = w; tN = 0;
            OverlapsDone(st.Line.Paved);
        }

        /// <summary>
        /// The slopes (change per step of UV.y, the marking's own measure along the run, the same in every row) a straight line from the station that stays may have so that every
        /// station passed so far lies on it: per row its place, normal, inside, mouths and cover. One pass: a station narrows them once, however far the line goes on.
        /// </summary>
        const int Channels = 10;
        static readonly float[] slopeLo = new float[Rows * Channels], slopeHi = new float[Rows * Channels];
        static readonly float[] slack = { ThinTolerance, ThinHeight, ThinTolerance, 0.02f, 0.02f, 0.02f, 0.02f, 0.01f, 0.01f, 0.02f };

        static void FunnelOpen() { for (int n = 0; n < slopeLo.Length; n++) { slopeLo[n] = float.NegativeInfinity; slopeHi[n] = float.PositiveInfinity; } }

        /// <summary>The station at row <paramref name="x"/> is to be left out: the line from <paramref name="a"/> must pass it. False: none can.</summary>
        static bool FunnelNarrow(Blocks<Vertex> v, int a, int x)
        {
            float dv = v[x].UV.y - v[a].UV.y;
            if (dv < 1e-4f) return false;
            float per = 1f / dv;
            for (int k = 0, n = 0; k < Rows; k++)
            {
                ref var p = ref v[a + k]; ref var q = ref v[x + k];
                if (p.UV1.x != q.UV1.x || p.UV3.x != q.UV3.x) return false;
                if (!Narrow(n++, q.Pos.x - p.Pos.x, per) | !Narrow(n++, q.Pos.y - p.Pos.y, per) | !Narrow(n++, q.Pos.z - p.Pos.z, per)
                    | !Narrow(n++, q.Normal.x - p.Normal.x, per) | !Narrow(n++, q.Normal.y - p.Normal.y, per) | !Narrow(n++, q.Normal.z - p.Normal.z, per)
                    | !Narrow(n++, q.UV1.y - p.UV1.y, per) | !Narrow(n++, q.UV2.x - p.UV2.x, per) | !Narrow(n++, q.UV2.y - p.UV2.y, per) | !Narrow(n++, q.UV3.y - p.UV3.y, per)) return false;
            }
            return true;
        }

        static bool Narrow(int n, float d, float per)
        {
            float t = slack[n % Channels], lo = (d - t) * per, hi = (d + t) * per;
            if (lo > slopeLo[n]) slopeLo[n] = lo;
            if (hi < slopeHi[n]) slopeHi[n] = hi;
            return slopeLo[n] <= slopeHi[n];
        }

        /// <summary>The line from <paramref name="a"/> to the station at row <paramref name="b"/> passes every station left out, and the quad between the two is no more twisted than <see cref="ThinTwist"/>.</summary>
        static bool FunnelHolds(Blocks<Vertex> v, int a, int b)
        {
            float dv = v[b].UV.y - v[a].UV.y;
            if (dv < 1e-4f) return false;
            float per = 1f / dv;
            bool In(int n, float d) { d *= per; return d >= slopeLo[n] && d <= slopeHi[n]; }
            float before = 0;
            for (int k = 0, n = 0; k < Rows; k++, n += Channels)
            {
                ref var p = ref v[a + k]; ref var q = ref v[b + k];
                float rise = q.Pos.y - p.Pos.y;
                if (k > 0 && math.abs(rise - before) > 4 * ThinTwist) return false;
                before = rise;
                if (p.UV1.x != q.UV1.x || p.UV3.x != q.UV3.x
                    || !In(n, q.Pos.x - p.Pos.x) || !In(n + 1, rise) || !In(n + 2, q.Pos.z - p.Pos.z)
                    || !In(n + 3, q.Normal.x - p.Normal.x) || !In(n + 4, q.Normal.y - p.Normal.y) || !In(n + 5, q.Normal.z - p.Normal.z)
                    || !In(n + 6, q.UV1.y - p.UV1.y) || !In(n + 7, q.UV2.x - p.UV2.x) || !In(n + 8, q.UV2.y - p.UV2.y) || !In(n + 9, q.UV3.y - p.UV3.y)) return false;
            }
            return true;
        }
    }
}
