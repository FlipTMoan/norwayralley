using System.Collections.Generic;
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
        static void ThinRun(VertexBuffer verts, int v0, ref int nv, IndexBuffer idx, List<int> rowsAt)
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
                    while (c + 1 < tN && tQuad[c + 1] == gap && tIn[c] == tOut[c] && c + 1 - i <= ThinReach && Straight(verts, a, i, c + 1)) c++;
                int b = Move(tIn[c]);
                rowsAt[c] = b;
                for (int k = 0; k < Rows - 1; k++)
                {
                    if ((gap & 1) != 0 && k <= 1 || (gap & 2) != 0 && k >= 3) continue;   // a side road's surface is there
                    idx.Quad((uint)(a + k), (uint)(b + k));
                }
                i = c;
            }
            nv = w; tN = 0;
        }

        /// <summary>Whether every row of the stations between <paramref name="i"/> (its rows at <paramref name="a"/>) and <paramref name="c"/> lies on the lines between the two.</summary>
        static bool Straight(VertexBuffer v, int a, int i, int c)
        {
            int b = tIn[c];
            // Along the run by the marking's own measure (UV.y, metres / 4), the same in every row.
            float v0 = v[a].UV.y, dv = v[b].UV.y - v0;
            if (dv < 1e-4f) return false;
            for (int k = 0; k < Rows - 1; k++)
                if (math.abs(v[a + k].Pos.y - v[a + k + 1].Pos.y - v[b + k].Pos.y + v[b + k + 1].Pos.y) > 4 * ThinTwist) return false;
            for (int m = i + 1; m < c; m++)
            {
                int at = tOut[m];
                float f = (v[at].UV.y - v0) / dv;
                for (int k = 0; k < Rows; k++)
                {
                    ref readonly var p = ref v[a + k]; ref readonly var q = ref v[b + k]; ref readonly var x = ref v[at + k];
                    if (math.any(math.abs(math.lerp(p.Pos, q.Pos, f) - x.Pos) > new float3(ThinTolerance, ThinHeight, ThinTolerance))
                        || math.any(math.abs(math.lerp(p.Normal, q.Normal, f) - x.Normal) > 0.02f)
                        || p.UV1.x != x.UV1.x || q.UV1.x != x.UV1.x || math.abs(math.lerp(p.UV1.y, q.UV1.y, f) - x.UV1.y) > 0.02f
                        || math.any(math.abs(math.lerp(p.UV2, q.UV2, f) - x.UV2) > 0.01f)
                        || p.UV3.x != x.UV3.x || q.UV3.x != x.UV3.x || math.abs(math.lerp(p.UV3.y, q.UV3.y, f) - x.UV3.y) > 0.02f) return false;
                }
            }
            return true;
        }
    }
}
