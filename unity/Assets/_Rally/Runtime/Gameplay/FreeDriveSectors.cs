using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// One free-drive sector: a piece of one road link (a way between two junctions, <see cref="RoadLink"/>), the link cut into
    /// equal pieces of about <see cref="FreeDriveSectors.SectorLength"/> m along its canonical direction (from the smaller node
    /// key). <see cref="Key"/> and <see cref="Seed"/> come from the way and its two junctions only, so the same road always gets
    /// the same animals, whoever drives it and whenever (friends rooms, a second visit).
    /// </summary>
    public sealed class FreeSector
    {
        public long Key;
        public ulong Seed;
        public int Index;
        /// <summary>The link in its canonical direction; <see cref="S0"/>..<see cref="S1"/> are metres along it.</summary>
        public RoadLink Link;
        public float S0, S1;
        public bool Tunnel => Link.Tunnel;
        /// <summary>
        /// The range to hand the stage planners (SpawnRules, WildlifeRules): they keep the first 100 m and the last 50 m of a sector
        /// clear (a stage's start and finish) and sample every 25 m, so asking from 100 m before <see cref="S0"/> to 25 m past
        /// <see cref="S1"/> plans exactly [S0, S1): road after road, the same rate as a stage over the same road.
        /// </summary>
        public float PlanFrom => S0 - 100f;
        public float PlanTo => S1 + 50f - SpawnRules.SampleStep;
        /// <summary>Metres along the link at each of its points.</summary>
        public float[] Along;
        /// <summary>Centre of the sector and half its length: no point of it is nearer to anything than |p − Mid| − Reach.</summary>
        public double2 Mid;
        public float Reach;

        /// <summary>The point <paramref name="s"/> m along the link (clamped), with the unit tangent and the graded road height.</summary>
        public double2 At(float s, out double2 tangent, out float height) => FreeDriveSectors.At(Link, Along, s, out tangent, out height);
    }

    /// <summary>
    /// Plans the road around a free-driving car in sectors (owner 2026-12-11: animals "also in free drive"). Free drive has no
    /// stage line, so the road graph is the plan's map: the link the car is on and the way it drives, then the links ahead out to
    /// <see cref="Ahead"/> m along the straightest path, a branch costing <see cref="TurnCost"/> × (1 − cos turn) / 2 m more (a T
    /// junction's arms get ~1.4 km, a fork straight on nearly the whole 2 km). Every link reached is cut into sectors
    /// (<see cref="FreeSector"/>); a sector nobody wants any more is retired once it is <see cref="RetireDistance"/> m away, which is
    /// beyond the 1.5 km a dead animal is kept (ActorManager.DeadKeepBehind), so a sector is never planned twice while one of its
    /// animals is still about. Tunnel links are passed through but never handed out (no animals in tunnels). Pure: the graph
    /// comes in as two functions (RoadGraph.LinksFrom, RoadGraph.NearestLink).
    /// </summary>
    public sealed class FreeDriveSectors
    {
        public const float SectorLength = 1000f;
        public const float Ahead = 2000f;
        public const float Behind = 100f;
        public const float TurnCost = 1200f;
        public const float RetireDistance = 1600f;
        /// <summary>The car stays on its tracked link while within this many metres of it (or of a link at its ends).</summary>
        public const double Track = 60;
        /// <summary>A lost car looks for the nearest link within this many metres (only when a road is that near at all).</summary>
        public const double Find = 60;
        public const int MaxLinks = 400;
        /// <summary>The free-drive seed ("freeDriv"): mixed with the way and junction keys, never with the time or the visit.</summary>
        public const ulong BaseSeed = 0x6672656544726976UL;
        /// <summary>The sector key of the debug-link animals (never retired by the planner).</summary>
        public const long DebugSector = -1;

        public delegate RoadLink NearestLinkFn(Utm33 p, double limit, out int sample);

        readonly Func<long, IReadOnlyList<RoadLink>> linksFrom;
        readonly NearestLinkFn nearestLink;
        readonly Func<Utm33, double, bool> anyNear;
        readonly Dictionary<long, FreeSector> planned = new Dictionary<long, FreeSector>();

        /// <summary>The link the car is on, in the direction it drives, and its nearest point there; null when off the roads.</summary>
        public RoadLink Current { get; private set; }
        public int CurrentSample { get; private set; }
        public IReadOnlyDictionary<long, FreeSector> Planned => planned;

        /// <param name="anyNear">a cheap "is any road this near" (RoadGraph.AnyNear, bucketed): <paramref name="nearestLink"/> scans every
        /// link, so a car driving off the roads only pays for it once it is back near one. Null: always ask.</param>
        public FreeDriveSectors(Func<long, IReadOnlyList<RoadLink>> linksFrom, NearestLinkFn nearestLink, Func<Utm33, double, bool> anyNear = null)
        {
            this.linksFrom = linksFrom; this.nearestLink = nearestLink; this.anyNear = anyNear;
        }

        public bool IsPlanned(long key) => planned.ContainsKey(key);

        /// <summary>Forget everything (a restart, a new stage): the next <see cref="Update"/> plans the road afresh.</summary>
        public void Clear() { planned.Clear(); Current = null; }

        /// <summary>
        /// The car at <paramref name="car"/> facing <paramref name="heading"/> (unit, east/north): sectors newly wanted go into
        /// <paramref name="added"/> (now planned; tunnel sectors are planned empty and not handed out), keys of sectors given up into
        /// <paramref name="retired"/>.
        /// </summary>
        public void Update(Utm33 car, float2 heading, List<FreeSector> added, List<long> retired)
        {
            added.Clear(); retired.Clear();
            var p = new double2(car.E, car.N);
            var wanted = new Dictionary<RoadLink, float2>();   // canonical link → wanted range along it
            if (Locate(p, heading))
            {
                var d = Current;
                var along = Cumulative(d);
                float sCar = along[CurrentSample], length = along[along.Length - 1];
                Want(wanted, d, length, math.max(0f, sCar - Behind), math.min(length, sCar + Ahead));
                if (length - sCar < Ahead) Expand(wanted, d, length - sCar);
            }
            var keys = new HashSet<long>();
            foreach (var kv in wanted)
            {
                var link = kv.Key;
                int n = math.max(1, (int)math.round(link.Length / SectorLength));
                float len = link.Length / n;
                int k0 = math.clamp((int)math.floor(kv.Value.x / len), 0, n - 1), k1 = math.clamp((int)math.floor((kv.Value.y - 0.01f) / len), 0, n - 1);
                float[] cum = null;
                long linkKey = LinkKey(link);
                for (int k = k0; k <= k1; k++)
                {
                    long key = SectorKey(linkKey, k);
                    keys.Add(key);
                    if (planned.ContainsKey(key)) continue;
                    cum ??= Cumulative(link);
                    float s0 = k * len, s1 = k == n - 1 ? link.Length : (k + 1) * len;
                    var sec = new FreeSector
                    {
                        Key = key, Seed = BaseSeed ^ (ulong)linkKey, Index = k, Link = link, S0 = s0, S1 = s1, Along = cum,
                        Mid = At(link, cum, (s0 + s1) * 0.5f, out _, out _), Reach = (s1 - s0) * 0.5f,
                    };
                    planned[key] = sec;
                    if (!sec.Tunnel) added.Add(sec);
                }
            }
            foreach (var kv in planned)
                if (!keys.Contains(kv.Key) && math.distance(kv.Value.Mid, p) - kv.Value.Reach > RetireDistance) retired.Add(kv.Key);
            foreach (var key in retired) planned.Remove(key);
        }

        /// <summary>
        /// The road straight on from the car, <paramref name="length"/> m of it (fewer at a dead end): the car's nearest point, then
        /// along its link and at every junction the straightest way on (never back). Empty when the car is off the roads.
        /// </summary>
        public List<double2> PathAhead(float length)
        {
            var pts = new List<double2>();
            var d = Current;
            if (d == null) return pts;
            float run = 0;
            for (int i = CurrentSample; i < d.Points.Count; i++) Add(d.Points[i]);
            for (int guard = 0; guard < 64 && run < length; guard++)
            {
                var arrive = EndDirection(d);
                RoadLink best = null; double bestCos = -2;
                var outs = linksFrom(d.To);
                if (outs != null)
                    foreach (var o in outs)
                    {
                        if (IsReverse(o, d)) continue;
                        double c = math.dot(arrive, StartDirection(o));
                        if (c > bestCos) { bestCos = c; best = o; }
                    }
                if (best == null) break;
                d = best;
                for (int i = 1; i < d.Points.Count; i++) Add(d.Points[i]);
            }
            return pts;

            void Add(double2 q)
            {
                if (run >= length) return;
                if (pts.Count > 0) run += (float)math.distance(pts[pts.Count - 1], q);
                pts.Add(q);
            }
        }

        // ---- the car on the graph ----------------------------------------------------------------------------------

        /// <summary>The link the car is on (the tracked one or a neighbour at its ends while within <see cref="Track"/> m, else the nearest
        /// within <see cref="Find"/>), turned to the direction the car faces.</summary>
        bool Locate(double2 p, float2 heading)
        {
            RoadLink best = null; int bestI = 0; double bestD = Track * Track;
            if (Current != null)
            {
                Consider(Current);
                foreach (var node in new[] { Current.From, Current.To })
                {
                    var ls = linksFrom(node);
                    if (ls != null) foreach (var l in ls) Consider(l);
                }
            }
            if (best == null)
            {
                var u = new Utm33(p.x, p.y);
                if (anyNear != null && !anyNear(u, Find)) { Current = null; return false; }
                best = nearestLink(u, Find, out bestI);
                if (best == null) { Current = null; return false; }
            }
            int n = best.Points.Count;
            var t = best.Points[math.min(bestI + 1, n - 1)] - best.Points[math.max(bestI - 1, 0)];
            if (math.dot(t, (double2)heading) < 0)
            {
                var back = Reverse(best);
                if (back != null) { best = back; bestI = n - 1 - bestI; }
            }
            Current = best; CurrentSample = bestI;
            return true;

            void Consider(RoadLink l)
            {
                for (int i = 0; i < l.Points.Count; i++)
                {
                    double d2 = math.distancesq(l.Points[i], p);
                    if (d2 < bestD) { bestD = d2; best = l; bestI = i; }
                }
            }
        }

        /// <summary>Dijkstra from the end of the car's link: every link within <see cref="Ahead"/> m of path cost (length plus turns).</summary>
        void Expand(Dictionary<RoadLink, float2> wanted, RoadLink from, float startCost)
        {
            var best = new Dictionary<RoadLink, float>();
            var open = new List<(RoadLink via, float cost)> { (from, startCost) };
            int expanded = 0;
            while (open.Count > 0 && expanded < MaxLinks)
            {
                int m = 0;
                for (int i = 1; i < open.Count; i++) if (open[i].cost < open[m].cost) m = i;
                var (via, cost) = open[m];
                open.RemoveAt(m);
                expanded++;
                var outs = linksFrom(via.To);
                if (outs == null) continue;
                var arrive = EndDirection(via);
                foreach (var o in outs)
                {
                    if (IsReverse(o, via)) continue;
                    float c = cost + TurnCost * (1f - (float)math.dot(arrive, StartDirection(o))) * 0.5f;
                    if (c >= Ahead || (best.TryGetValue(o, out var seen) && seen <= c)) continue;
                    best[o] = c;
                    Want(wanted, o, o.Length, 0f, math.min(o.Length, Ahead - c));
                    if (c + o.Length < Ahead) open.Add((o, c + o.Length));
                }
            }
        }

        /// <summary>Range [a, b] along the directed link <paramref name="d"/> into the wanted range of its canonical link.</summary>
        void Want(Dictionary<RoadLink, float2> wanted, RoadLink d, float length, float a, float b)
        {
            var link = Canonical(d);
            if (link == null) return;
            var r = link == d ? new float2(a, b) : new float2(length - b, length - a);
            wanted[link] = wanted.TryGetValue(link, out var had) ? new float2(math.min(had.x, r.x), math.max(had.y, r.y)) : r;
        }

        RoadLink Canonical(RoadLink d) => d.From < d.To ? d : Reverse(d);

        /// <summary>The same stretch of way the other way round (RoadGraph stores both directions).</summary>
        RoadLink Reverse(RoadLink d)
        {
            var ls = linksFrom(d.To);
            if (ls != null) foreach (var l in ls) if (IsReverse(l, d)) return l;
            return null;
        }

        static bool IsReverse(RoadLink a, RoadLink b) => a.Id == b.Id && a.From == b.To && a.To == b.From;

        /// <summary>The direction of the first ~20 m of a link (its last ~20 m for <see cref="EndDirection"/>).</summary>
        static double2 StartDirection(RoadLink l) => math.normalizesafe(l.Points[math.min(4, l.Points.Count - 1)] - l.Points[0]);
        static double2 EndDirection(RoadLink l) { int n = l.Points.Count; return math.normalizesafe(l.Points[n - 1] - l.Points[math.max(0, n - 5)]); }

        // ---- identity and geometry ---------------------------------------------------------------------------------

        /// <summary>A link's identity: its way and both junction keys (UTM to the cm), the same either way round.</summary>
        public static long LinkKey(RoadLink l)
        {
            ulong a = (ulong)math.min(l.From, l.To), b = (ulong)math.max(l.From, l.To);
            return (long)Mix(Mix((ulong)l.Id ^ 0x5745594C494E4BUL) ^ a * 0x9E3779B97F4A7C15UL ^ b * 0xC2B2AE3D27D4EB4FUL);
        }

        public static long SectorKey(long linkKey, int index) => (long)Mix((ulong)linkKey ^ ((ulong)(index + 1) * 0xD6E8FEB86659FD93UL)) & long.MaxValue;

        /// <summary>splitmix64's finaliser.</summary>
        static ulong Mix(ulong z)
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        public static float[] Cumulative(RoadLink l) => Cumulative(l.Points);

        /// <summary>Metres along a polyline at each of its points.</summary>
        public static float[] Cumulative(List<double2> pts)
        {
            var c = new float[pts.Count];
            for (int i = 1; i < c.Length; i++) c[i] = c[i - 1] + (float)math.distance(pts[i], pts[i - 1]);
            return c;
        }

        public static double2 At(RoadLink l, float[] along, float s, out double2 tangent, out float height) => At(l.Points, along, l.Heights, s, out tangent, out height);

        /// <summary>The point <paramref name="s"/> m along a polyline (clamped), its unit tangent and its height (0 without heights).</summary>
        public static double2 At(List<double2> pts, float[] along, float[] heights, float s, out double2 tangent, out float height)
        {
            int n = pts.Count;
            if (n < 2) { tangent = new double2(0, 1); height = heights != null && heights.Length > 0 ? heights[0] : 0f; return pts[0]; }
            s = math.clamp(s, 0f, along[n - 1]);
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (along[mid] <= s) lo = mid; else hi = mid; }
            float seg = math.max(1e-4f, along[hi] - along[lo]), t = math.saturate((s - along[lo]) / seg);
            tangent = math.normalizesafe(pts[hi] - pts[lo], new double2(0, 1));
            height = heights != null && heights.Length == n ? math.lerp(heights[lo], heights[hi], t) : 0f;
            return math.lerp(pts[lo], pts[hi], t);
        }
    }
}
