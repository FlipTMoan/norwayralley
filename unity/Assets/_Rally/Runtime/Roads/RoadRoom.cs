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
        const float Cell = 20f, Step = 0.25f;

        readonly struct Seg { public readonly float2 A, B; public readonly float Ya, Yb, Edge; public readonly int Line; public Seg(float2 a, float2 b, float ya, float yb, float edge, int line) { A = a; B = b; Ya = ya; Yb = yb; Edge = edge; Line = line; } }
        readonly List<Seg> segs = new List<Seg>(); readonly Dictionary<(int, int), List<int>> cells = new Dictionary<(int, int), List<int>>();

        public RoadRoom(List<RoadPolyline> lines, double2 origin)
        {
            for (int li = 0; li < lines.Count; li++)
            {
                var s = lines[li].Samples; if (s == null) continue; float lane = lines[li].Lanes.Half, edge = lane + RoadConstants.ShoulderOf(lane);
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    if (s[i].Tunnel || s[i + 1].Tunnel) continue;
                    float2 a = (float2)(s[i].P - origin), b = (float2)(s[i + 1].P - origin), lo = math.min(a, b) - edge - 1, hi = math.max(a, b) + edge + 1;
                    for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                        for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++)
                        { if (!cells.TryGetValue((x, y), out var l)) cells[(x, y)] = l = new List<int>(); l.Add(segs.Count); }
                    segs.Add(new Seg(a, b, s[i].RoadY, s[i + 1].RoadY, edge, li));
                }
            }
        }

        /// <summary>Something that reaches from height <paramref name="y0"/> to <paramref name="y1"/> at p stands in a road's room: within <paramref name="grow"/> m of the road's edge.</summary>
        bool Taken(float2 p, float y0, float y1, float grow)
        {
            if (!cells.TryGetValue(((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) return false;
            foreach (int k in l)
            {
                var s = segs[k]; var ab = s.B - s.A; float t = math.saturate(math.dot(p - s.A, ab) / math.max(1e-6f, math.lengthsq(ab))), y = math.lerp(s.Ya, s.Yb, t);
                if (y1 > y + Low && y0 < y + High && math.distance(p, s.A + ab * t) < s.Edge + grow) return true;
            }
            return false;
        }

        /// <summary>How far (m) the nearest in height of the roads whose lanes or shoulder a point lies on is above or below <paramref name="y"/>; infinity: on none. Not before or behind a road's end: there its next
        /// stretch goes on, perhaps wider. <paramref name="not"/>, <paramref name="nor"/>: runs not asked.</summary>
        public float Apart(float2 p, float y, int not, int nor)
        {
            float best = float.PositiveInfinity; if (!cells.TryGetValue(((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l)) return best;
            foreach (int k in l)
            {
                var s = segs[k]; if (s.Line == not || s.Line == nor) continue;
                var ab = s.B - s.A; float t = math.dot(p - s.A, ab) / math.max(1e-6f, math.lengthsq(ab)); if (t < -0.02f || t > 1.02f) continue;
                if (math.distance(p, s.A + ab * t) < s.Edge) best = math.min(best, math.abs(math.lerp(s.Ya, s.Yb, t) - y));
            }
            return best;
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
