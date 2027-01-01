using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The room over a tile's roads that has to stay free for the cars: each road's band with its shoulders, from its surface to <see cref="High"/> m over it. What a bridge
    /// stands on or is fenced with asks here first (owner: no structure ever on a road or its shoulder). A deck's end wall is as wide as the deck and stands where the way
    /// ends, also when a slip road or the lower of two decks passes there: at Kværner (59.90345, 10.78325) two of them closed the E6 (2026-12-28).
    /// </summary>
    public sealed class RoadRoom
    {
        /// <summary>The room's height over the road (m), and how far over the surface it begins: what ends lower is the road's own bed.</summary>
        public const float High = 4.5f, Low = 0.2f;
        /// <summary>A deck's railing over another road's lane stands clear of its cars from this height on (m). The E18 at Drammen (59.62215, 10.19512): a slip road's deck 1.4 to 2 m over the right lane had one (2026-12-31).</summary>
        public const float OverLane = 2f;
        const float Cell = 20f, Step = 0.25f;

        // The pieces by cell, as (run, piece) numbers in a store outside the managed heap; where they lie is read from the runs. A copy of every piece in one list, and a list for every cell, were 11.7 MB
        // in one frame of .ov.bridges for an Oslo tile (2026-12-31).
        readonly List<RoadPolyline> lines; readonly double2 origin; readonly RibbonMesh.SegCells cells = new RibbonMesh.SegCells();

        public RoadRoom(List<RoadPolyline> lines, double2 origin)
        {
            this.lines = lines; this.origin = origin;
            for (int round = 0; round < 2; round++)
            {
                for (int li = 0; li < lines.Count; li++)
                {
                    var s = lines[li].Samples; if (s == null) continue; float edge = Edge(lines[li].Lanes.Half);
                    for (int i = 0; i + 1 < s.Count; i++)
                    {
                        if (s[i].Tunnel || s[i + 1].Tunnel) continue;
                        float2 a = (float2)(s[i].P - origin), b = (float2)(s[i + 1].P - origin), lo = math.min(a, b) - edge - 1, hi = math.max(a, b) + edge + 1;
                        for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                            for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++)
                                if (round == 0) cells.Count(RibbonMesh.GridKey(x, y)); else cells.Put(RibbonMesh.GridKey(x, y), li, i);
                    }
                }
                if (round == 0) cells.Ready();
            }
        }

        static float Edge(float lane) => lane + RoadConstants.ShoulderOf(lane);

        /// <summary>Asked no more: its store is given back.</summary>
        public void Free() => cells.Clear();

        /// <summary>Something that reaches from height <paramref name="y0"/> to <paramref name="y1"/> at p stands in a road's room: within <paramref name="grow"/> m of the road's edge.</summary>
        bool Taken(float2 p, float y0, float y1, float grow)
        {
            if (!cells.TryGetValue(RibbonMesh.GridKey((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) return false;
            foreach (var (li, i) in l)
            {
                var q = lines[li].Samples; float2 a = (float2)(q[i].P - origin), b = (float2)(q[i + 1].P - origin), ab = b - a; float t = math.saturate(math.dot(p - a, ab) / math.max(1e-6f, math.lengthsq(ab))), y = math.lerp(q[i].RoadY, q[i + 1].RoadY, t);
                if (y1 > y + Low && y0 < y + High && math.distance(p, a + ab * t) < Edge(lines[li].Lanes.Half) + grow) return true;
            }
            return false;
        }

        /// <summary>How far (m) the nearest in height of the roads whose lanes or shoulder a point lies on is above or below <paramref name="y"/>; infinity: on none. Not before or behind a road's end: there its next
        /// stretch goes on, perhaps wider. A lane up to <paramref name="clear"/> m under it counts as at its height (0): what stands there is in the cars' way. <paramref name="not"/>, <paramref name="nor"/>: runs not asked.</summary>
        public float Apart(float2 p, float y, int not, int nor, float clear = OverLane)
        {
            float best = float.PositiveInfinity; if (!cells.TryGetValue(RibbonMesh.GridKey((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) return best;
            // Past the end of one piece of road and before the start of the next: the outer wedge where the two meet at an angle, on the road all the same (a railing stood 0.9 m inside the ring's lane in one,
            // Nylandsveien 59.91240, 10.75766). As wide there as the narrower of the two: where a wider road begins it does not reach back.
            System.Span<(float2 at, float half, float y)> ends = stackalloc (float2, float, float)[16]; int n = 0;
            foreach (var (li, i) in l)
            {
                if (li == not || li == nor) continue;
                var q = lines[li].Samples; float2 a = (float2)(q[i].P - origin), b = (float2)(q[i + 1].P - origin), ab = b - a; float t = math.dot(p - a, ab) / math.max(1e-6f, math.lengthsq(ab)), half = lines[li].Lanes.Half, ry;
                if (t < -0.02f || t > 1.02f)
                {
                    float2 end = t < 0 ? a : b; if (math.distance(p, end) >= Edge(half)) continue;
                    ry = t < 0 ? q[i].RoadY : q[i + 1].RoadY;
                    for (int k = 0; k < n; k++) if (math.distance(ends[k].at, end) < 0.5f) Near(math.distance(p, end), math.min(half, ends[k].half), ry);
                    if (n < ends.Length) ends[n++] = (end, half, ry);
                }
                else Near(math.distance(p, a + ab * t), half, math.lerp(q[i].RoadY, q[i + 1].RoadY, t));
            }
            return best;

            void Near(float d, float half, float roadY)
            {
                if (d >= Edge(half)) return;
                float over = y - roadY; best = math.min(best, over > 0 && over < clear && d < half + 0.1f ? 0 : math.abs(over));
            }
        }

        /// <summary>The parts of a wall that stand clear of every road: from −<paramref name="half"/> to +<paramref name="half"/> m along <paramref name="along"/> from its middle, <paramref name="thick"/> m to each side.
        /// Pieces under half a metre are left out.</summary>
        public void Clear(float2 mid, float2 along, float half, float thick, float y0, float y1, List<float2> into)
        {
            into.Clear(); float from = float.NaN; int n = math.max(1, (int)math.ceil(2 * half / Step));
            for (int i = 0; i <= n + 1; i++)
            {
                float u = math.min(-half + i * 2 * half / n, half);
                bool free = i <= n && !Taken(mid + along * u, y0, y1, thick);
                if (free) { if (float.IsNaN(from)) from = u; continue; }
                if (float.IsNaN(from)) continue;
                float to = i > n ? half : -half + (i - 1) * 2 * half / n; if (to - from >= 0.5f) into.Add(new float2(from, to)); from = float.NaN;
            }
        }
    }
}
