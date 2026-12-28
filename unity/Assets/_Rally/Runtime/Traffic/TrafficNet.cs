using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>One lane of one directed road link: what a traffic vehicle drives along (plan_20261212_traffic §2.1).</summary>
    public sealed class LaneLink
    {
        public RoadLink Link;
        /// <summary>Lane number from the right edge (0 = the rightmost lane of this direction).</summary>
        public int Lane;
        /// <summary>Lateral offset of the lane centre along the left normal (−tz, tx): negative is right of the link's centre line.</summary>
        public float Offset;
        /// <summary>Cumulative distance along <see cref="RoadLink.Points"/> (shared by the lanes of one link).</summary>
        public float[] S;
        /// <summary>Lane links a vehicle may go on to at <see cref="RoadLink.To"/> (indices into <see cref="TrafficNet.Lanes"/>; no U-turn).</summary>
        public int[] Next;
        /// <summary>The lane's middle point (EPSG:25833), for the spawn ring's distance test.</summary>
        public double2 Mid;
        /// <summary>Allowed speed (m/s) per <see cref="TrafficNet.ProfileStep"/> m from the start (limit and curve speed; filled on first use).</summary>
        public float[] Vmax;
        public float Length => S[S.Length - 1];

        /// <summary>The graded road height <paramref name="s"/> m along the link.</summary>
        public float Height(float s)
        {
            var h = Link.Heights;
            int n = S.Length;
            if (h == null || h.Length != n) return 0f;
            s = math.clamp(s, 0f, S[n - 1]);
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (S[mid] <= s) lo = mid; else hi = mid; }
            float seg = S[hi] - S[lo];
            return seg > 1e-4f ? math.lerp(h[lo], h[hi], (s - S[lo]) / seg) : h[lo];
        }

        /// <summary>The lane centre and unit tangent <paramref name="s"/> m along the link (clamped to its ends), in EPSG:25833.</summary>
        public void Pose(float s, out double2 position, out double2 tangent)
        {
            var p = Link.Points;
            int n = p.Count;
            s = math.clamp(s, 0f, S[n - 1]);
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (S[mid] <= s) lo = mid; else hi = mid; }
            double2 a = p[lo], b = p[hi];
            float seg = S[hi] - S[lo];
            double t = seg > 1e-4f ? (s - S[lo]) / seg : 0;
            // A repeated point (a zero-length segment) has no direction: take the tangent from the nearest real segment.
            int ta = lo, tb = hi;
            while (S[tb] - S[ta] < 1e-3f && tb < n - 1) tb++;
            while (S[tb] - S[ta] < 1e-3f && ta > 0) ta--;
            tangent = math.normalizesafe(p[tb] - p[ta], new double2(0, 1));
            position = math.lerp(a, b, t) + new double2(-tangent.y, tangent.x) * Offset;
        }
    }

    /// <summary>
    /// The directed lane graph traffic drives on, built from the loaded <see cref="RoadGraph"/> links (plan_20261212_traffic P0): one lane link per
    /// lane of every link a car may drive (never against a one-way, never Private, Closed or bus-only, no tracks), right-hand traffic, with the
    /// lane links a vehicle may take at the link's end. It covers the loaded graph, so it is released with the regions the graph drops; it is
    /// rebuilt (sliced by <see cref="WorkBudget"/>) when <see cref="RoadGraph.Version"/> changes, and the old net serves until the new one is done.
    /// </summary>
    public sealed class TrafficNet
    {
        public readonly List<LaneLink> Lanes = new List<LaneLink>();
        readonly Dictionary<RoadLink, int> firstLane = new Dictionary<RoadLink, int>();
        /// <summary>The <see cref="RoadGraph.Version"/> this net was built from (−1: never built).</summary>
        public int Version { get; private set; } = -1;

        public bool Stale(RoadGraph g) => g.Version != Version;

        /// <summary>The lane link of <paramref name="link"/>'s lane <paramref name="lane"/> (clamped), or −1 when the link carries no traffic.</summary>
        public int Find(RoadLink link, int lane = 0)
        {
            if (link == null || !firstLane.TryGetValue(link, out int i)) return -1;
            int count = 1;
            while (i + count < Lanes.Count && Lanes[i + count].Link == link) count++;
            return i + math.clamp(lane, 0, count - 1);
        }

        /// <summary>A link traffic may drive in its direction: not against a one-way, public or motorway, class 0–4.</summary>
        public static bool Drivable(RoadLink l)
            => l.Oneway >= 0 && (l.Access == RoadAccess.Public || l.Access == RoadAccess.Motorway) && l.RoadClass <= 4 && l.Points != null && l.Points.Count >= 2;

        /// <summary>Lanes in the link's direction: OSM <c>lanes</c> (halved on a two-way road), else one; a ring has one.</summary>
        public static int LanesOf(RoadLink l)
        {
            if (l.Roundabout) return 1;
            if (l.Lanes <= 0) return 1;
            return math.clamp(l.Oneway != 0 ? l.Lanes : l.Lanes / 2, 1, 4);
        }

        /// <summary>
        /// The lane centre's offset along the left normal, lane <paramref name="lane"/> counted from the right edge: a two-way road splits its right
        /// half into lanes of Half / lanes, a one-way road its whole width, a roundabout ring keeps its one lane 0.4·Half from the outer (right) edge.
        /// </summary>
        public static float LaneOffset(RoadLink l, int lane)
        {
            float half = l.Half > 0 ? l.Half : 3f;
            if (l.Roundabout) return -0.6f * half;
            int n = LanesOf(l);
            float w = (l.Oneway != 0 ? 2f * half : half) / n;
            return -(half - (lane + 0.5f) * w);
        }

        /// <summary>Metres between the samples of a lane's speed profile.</summary>
        public const float ProfileStep = 5f;

        /// <summary>The posted limit (km/h) at a point when the link has no OSM <c>maxspeed</c>: NVDB's zone (Gameplay sets it), else 0.</summary>
        public System.Func<double2, int> ZoneKmh;

        /// <summary>A link's limit in km/h: OSM <c>maxspeed</c>, else NVDB's zone at its middle, else the class default (RoadMarkings.DefaultKmh).</summary>
        public int KmhOf(LaneLink l)
        {
            if (l.Link.Kmh > 0) return l.Link.Kmh;
            int z = ZoneKmh != null ? ZoneKmh(l.Mid) : 0;
            if (z > 0) return z;
            switch (l.Link.RoadClass)
            {
                case 0: return l.Link.Access == RoadAccess.Motorway && l.Link.Oneway != 0 && l.Link.Half >= 3.4f ? 100 : 80;
                case 1: case 2: return 80;
                case 3: return 60;
                default: return 50;
            }
        }

        /// <summary>
        /// The lane's allowed speed every <see cref="ProfileStep"/> m: the limit, and the curve speed √(a_lat·R) with R from the turn over ±15 m
        /// (a_lat 2.0 m/s², cars). Built once per lane link.
        /// </summary>
        public float[] Profile(LaneLink l)
        {
            if (l.Vmax != null) return l.Vmax;
            float len = l.Length, limit = KmhOf(l) / 3.6f;
            int n = (int)math.ceil(len / ProfileStep) + 1;
            var v = new float[n];
            for (int i = 0; i < n; i++)
            {
                float s = math.min(i * ProfileStep, len);
                // The radius of the circle through the lane centre 15 m either side (as drawn, lane offset included).
                l.Pose(math.max(0f, s - 15f), out var a, out _);
                l.Pose(s, out var b, out _);
                l.Pose(math.min(len, s + 15f), out var c, out _);
                double ab = math.distance(a, b), bc = math.distance(b, c), ca = math.distance(c, a);
                double area2 = math.abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                float r = area2 > 1e-6 ? (float)(ab * bc * ca / (2 * area2)) : 1e4f;
                v[i] = math.min(limit, Idm.CurveSpeed(r));
            }
            return l.Vmax = v;
        }

        /// <summary>Build at once (tests, tools).</summary>
        /// <summary>A link closed right across (a boom at the border, Rally.Roads.BorderBooms): nobody drives it, in either direction. Null: none.</summary>
        public System.Func<RoadLink, bool> Shut;

        /// <summary>
        /// The links <see cref="Shut"/> names, and those that lead to nothing else, back to the last junction with another way on: no vehicle starts towards a closed boom to queue there, none comes
        /// from it. Null when there are none.
        /// </summary>
        HashSet<RoadLink> ShutLinks(RoadGraph g, List<long> nodes)
        {
            if (Shut == null) return null;
            HashSet<RoadLink> shut = null; var ends = new Queue<long>();
            void Add(RoadLink l) { if (shut.Add(l)) { ends.Enqueue(l.From); ends.Enqueue(l.To); } }
            foreach (long n in nodes)
                foreach (var l in g.LinksFrom(n))
                    if (l.Points != null && Shut(l)) { shut ??= new HashSet<RoadLink>(); Add(l); }
            while (shut != null && ends.Count > 0)
            {
                // At a shut link's end one road is left, and it goes nowhere from here: it is shut too (a way split on the way to the border).
                long n = ends.Dequeue(); RoadLink only = null; bool more = false;
                var from = g.LinksFrom(n); if (from == null) continue;
                foreach (var l in from) if (l.Points != null && !shut.Contains(l) && l.RoadClass <= 4) { if (only == null) only = l; else more = true; }
                if (only == null || more) continue;
                Add(only);
                var back = g.LinksFrom(only.To); if (back != null) foreach (var l in back) if (l.Id == only.Id && l.To == n) Add(l);
            }
            return shut;
        }

        public void Build(RoadGraph g) { var it = BuildSteps(g, null); while (it.MoveNext()) { } }

        /// <summary>
        /// Build from the graph's current links, yielding while <paramref name="budgetLeft"/> (default <see cref="WorkBudget.Left"/>) says the frame's
        /// time is spent. The net is swapped in only at the end, so a half-built net is never seen.
        /// </summary>
        public IEnumerator BuildSteps(RoadGraph g, System.Func<bool> budgetLeft)
        {
            budgetLeft ??= () => WorkBudget.Left;
            int version = g.Version;
            var nodes = new List<long>(g.LinkNodes);
            var lanes = new List<LaneLink>(nodes.Count * 2);
            var first = new Dictionary<RoadLink, int>(nodes.Count * 2);
            var byNode = new Dictionary<long, List<int>>(nodes.Count, LongKeys.Comparer);
            if (!budgetLeft()) yield return null;
            var shut = ShutLinks(g, nodes);
            for (int k = 0; k < nodes.Count; k++)
            {
                if ((k & 63) == 63 && !budgetLeft()) yield return null;
                var from = g.LinksFrom(nodes[k]);
                if (from == null) continue;
                foreach (var l in from)
                {
                    if (!Drivable(l) || shut != null && shut.Contains(l)) continue;
                    var s = new float[l.Points.Count];
                    for (int i = 1; i < s.Length; i++) s[i] = s[i - 1] + (float)math.distance(l.Points[i], l.Points[i - 1]);
                    int n = LanesOf(l);
                    first[l] = lanes.Count;
                    if (!byNode.TryGetValue(l.From, out var list)) byNode[l.From] = list = new List<int>(4);
                    for (int i = 0; i < n; i++)
                    {
                        list.Add(lanes.Count);
                        var ll = new LaneLink { Link = l, Lane = i, Offset = LaneOffset(l, i), S = s };
                        ll.Pose(s[s.Length - 1] * 0.5f, out ll.Mid, out _);
                        lanes.Add(ll);
                    }
                }
            }
            var next = new List<int>(8);
            for (int i = 0; i < lanes.Count; i++)
            {
                if ((i & 255) == 255 && !budgetLeft()) yield return null;
                var a = lanes[i];
                next.Clear();
                if (byNode.TryGetValue(a.Link.To, out var outs))
                    foreach (int j in outs)
                    {
                        var b = lanes[j];
                        if (b.Link.Id == a.Link.Id && b.Link.To == a.Link.From) continue;   // the same way back: a U-turn
                        if (b.Lane != math.min(a.Lane, LanesOf(b.Link) - 1)) continue;      // keep the lane (the rightmost when the road narrows)
                        next.Add(j);
                    }
                a.Next = next.ToArray();
            }
            Lanes.Clear(); Lanes.AddRange(lanes);
            firstLane.Clear(); foreach (var kv in first) firstLane[kv.Key] = kv.Value;
            Version = version;
        }
    }
}
