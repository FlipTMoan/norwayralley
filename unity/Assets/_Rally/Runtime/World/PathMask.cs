using System.Collections.Generic;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// Where a coarse tile's drawn footpaths, cycle paths, railway beds and bridge decks lie, a bit per 2 m cell: no tree grows there (26 Dec 2026). The carve mask keeps the trees off
    /// the roads, but its 8 m cells miss a strip 2 to 3 m wide, and a cycle path in a wood looked like a road with trees in the middle of it. Read by ScatterJob and Scatter.compute (OnPath).
    /// </summary>
    public static class PathMask
    {
        /// <summary>A path's centre line, tile-local metres, and its width.</summary>
        public struct Line { public List<float2> Points; public float Width; }

        public const float Cell = 2f;
        public const int N = 1024, Words = N * N / 32;   // a coarse tile's 2048 m
        /// <summary>Clear ground (m) beside the path: a trunk and the cell's own size.</summary>
        public const float Beside = 1.5f;

        /// <summary>Clear ground (m) beside a bridge deck: a crown's half width, for a tree under a low bridge has its crown at the car's height.</summary>
        public const float BesideDeck = 4f;

        /// <summary>
        /// The bridge decks among a tile's carve segments as lines to keep clear. A road on the ground clears 12 m to each side on the carve mask; a deck claims its own width only, and the mask's 8 m
        /// cells missed a narrow one: a tree stood in the middle of a 4.5 m wide bridge (owner 26 Dec 2026, 59.91375, 11.13015).
        /// </summary>
        /// <param name="from">Only decks whose middle lies between these northings (tile-local m): a tile taken in strips names each once.</param>
        public static void AddDecks(List<CarveSegment> segments, List<Line> into, float from = float.NegativeInfinity, float to = float.PositiveInfinity)
        {
            foreach (var s in segments)
                if ((s.Flags & CarveSegment.DeckOnly) != 0 && (s.A.y + s.B.y) * 0.5f >= from && (s.A.y + s.B.y) * 0.5f < to) into.Add(new Line { Points = new List<float2> { s.A, s.B }, Width = 2f * (s.HalfWidth + BesideDeck + 0.71f * Cell - Beside) });   // half a cell's diagonal: a tree anywhere in a cell counts by the cell's centre
        }

        /// <summary>The cleared strip (m) under a power line: a transmission line's towers and a local line's poles. The forest map's 16 m cells have the wide ones here and there, the narrow ones never.</summary>
        public const float ClearingTower = 28f, ClearingPole = 9f;

        /// <summary>A tile's mapped power lines as strips without trees (cables lie in the ground).</summary>
        public static void AddPowerLines(List<Geo.PowerLine> power, Utm33 origin, List<Line> into)
        {
            foreach (var p in power)
            {
                bool tower = SceneryRules.IsTransmission(p.Kind);
                if (!tower && p.Kind != "minor_line" || p.Points.Count < 2) continue;
                var l = new Line { Points = new List<float2>(p.Points.Count), Width = tower ? ClearingTower : ClearingPole };
                foreach (var q in p.Points) l.Points.Add((float2)q.Minus(origin));
                into.Add(l);
            }
        }

        public static void Fill(NativeArray<uint> bits, List<Line> lines)
        {
            for (int k = 0; k < Words; k++) bits[k] = 0u;
            foreach (var l in lines)
            {
                float r = l.Width * 0.5f + Beside;
                for (int i = 0; i + 1 < l.Points.Count; i++)
                {
                    float2 a = l.Points[i], b = l.Points[i + 1], ab = b - a;
                    float len2 = math.max(1e-6f, math.lengthsq(ab));
                    int2 lo = math.max((int2)math.floor((math.min(a, b) - r) / Cell), 0), hi = math.min((int2)math.floor((math.max(a, b) + r) / Cell), N - 1);
                    for (int y = lo.y; y <= hi.y; y++)
                        for (int x = lo.x; x <= hi.x; x++)
                        {
                            var p = (new float2(x, y) + 0.5f) * Cell;
                            if (math.distancesq(p, a + ab * math.saturate(math.dot(p - a, ab) / len2)) > r * r) continue;
                            int k = y * N + x;
                            bits[k >> 5] |= 1u << (k & 31);
                        }
                }
            }
        }

        public static bool At(NativeArray<uint> bits, float2 local)
        {
            int x = (int)math.floor(local.x / Cell), y = (int)math.floor(local.y / Cell);
            if (x < 0 || y < 0 || x >= N || y >= N) return false;
            int k = y * N + x;
            return (bits[k >> 5] >> (k & 31) & 1u) != 0u;
        }
    }
}
