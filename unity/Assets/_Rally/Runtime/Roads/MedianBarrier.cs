using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Roads
{
    /// <summary>
    /// The central barrier (midtrekkverk) between paired carriageways (owner 2026-12-15: "if there is a mid-divider make sure it is
    /// rendered"): on a motorway or a motortrafikkvei (<c>motorroad=yes</c>) whose two directions OSM draws as two one-way ways of one
    /// road (<see cref="RoadNetwork.PairedWays"/>, opposite traffic, centre lines within <see cref="RoadNetwork.PairMaxGap"/> m), a steel
    /// guard rail on posts runs midway across the median, at the height between the two graded carriageways. It stands only where the
    /// median is wide enough (<see cref="MinClear"/> clear of both carriageways' paved edges: never on a lane), not on a deck or in a
    /// tube (they have their own rails and walls), and breaks where any other road comes within <see cref="CrossingClear"/> m of it (a
    /// crossover or junction across the median).
    /// <para>Where the data bundle holds NVDB's central barriers (type 5 Rekkverk, Bruksområde Midtdeler: <see cref="RoadSurfaceLine.Rail"/>)
    /// they are drawn instead (<see cref="FromData"/>), and only they: midway between paired carriageways, or on the centre line of a road
    /// drawn as one way (a 2+1 or four-lane road with a barrier between the directions), steel or concrete as registered. The default
    /// rule (<see cref="Lines"/>, N100: a central barrier on motorways and motortrafikkveier with separate carriageways) is the fallback
    /// where the bundle has no barrier data.</para>
    /// Solid band on the collider (layer Buildings), as the bridge rails: the car hits it.
    /// </summary>
    public static class MedianBarrier
    {
        public const float RailHeight = 0.75f, MinClear = 0.4f, CrossingClear = 1.5f, MaxLink = 8f;
        /// <summary>A registered barrier between paired carriageways stands at least this far from each centre line (half a 3.5 m lane plus
        /// 0.25 m): NVDB says it is there, so the drawn widths (paved width, inner shoulders included) may meet over it.</summary>
        public const double DataLaneClear = 2.0;
        /// <summary>Carriageways that differ by more than this (m) lie on two levels (<see cref="Between"/>).</summary>
        public const float SplitLevel = 1f;
        /// <summary>Off: no barrier (A/B surveys only).</summary>
        public static bool Enabled = true;
        static readonly Color32 Rail = new Color32(0xc4, 0xc7, 0xc6, 255), Post = new Color32(0x77, 0x79, 0x7a, 255),
            Concrete = new Color32(0xa6, 0xa3, 0x9b, 255), ConcreteDark = new Color32(0x6a, 0x68, 0x63, 255);
        /// <summary>A registered barrier is placed on a road whose centre line is this near (m); NVDB's line runs along the median.</summary>
        public const double DataReach = 12;
        /// <summary>Barrier data sampled every this many metres.</summary>
        public const double DataStep = 4;

        /// <summary>A road that gets a central barrier where its carriageways are paired.</summary>
        public static bool BarrierRoad(IReadOnlyDictionary<string, string> tags)
            => tags != null && (tags.TryGetValue("highway", out var h) && h == "motorway" || tags.TryGetValue("motorroad", out var m) && m == "yes");

        /// <summary>
        /// The tile's road pieces in 32 m cells, each in every cell within its reach of it, in the order of the lines: a point's lookup reads one cell
        /// instead of every sample of the tile (an Oslo tile has 16 000 and thousands of barrier points: 1.6 s in one frame, 2026-12-24).
        /// </summary>
        sealed class Near
        {
            const double Cell = 32;
            static readonly List<(int line, int k)> none = new List<(int, int)>();
            readonly Dictionary<long, List<(int line, int k)>> cells = new Dictionary<long, List<(int, int)>>(LongKeys.Comparer);

            public Near(List<RoadPolyline> lines, System.Func<RoadPolyline, double> reach)
            {
                for (int li = 0; li < lines.Count; li++)
                {
                    var s = lines[li].Samples; double r = s != null ? reach(lines[li]) : -1;
                    if (r < 0) continue;
                    for (int k = 0; k + 1 < s.Count; k++)
                    {
                        double2 lo = math.min(s[k].P, s[k + 1].P) - r, hi = math.max(s[k].P, s[k + 1].P) + r;
                        for (int x = (int)math.floor(lo.x / Cell); x <= (int)math.floor(hi.x / Cell); x++)
                            for (int y = (int)math.floor(lo.y / Cell); y <= (int)math.floor(hi.y / Cell); y++)
                            {
                                if (!cells.TryGetValue(Key(x, y), out var l)) cells[Key(x, y)] = l = new List<(int, int)>(8);
                                l.Add((li, k));
                            }
                    }
                }
            }

            static long Key(int x, int y) => ((long)x << 32) ^ (uint)y;
            /// <summary>The pieces that may be within their reach of <paramref name="p"/>, by line and then along it.</summary>
            public List<(int line, int k)> At(double2 p) => cells.TryGetValue(Key((int)math.floor(p.x / Cell), (int)math.floor(p.y / Cell)), out var l) ? l : none;
        }

        /// <summary>The lookups of one tile's barriers (<see cref="Near"/>): the road a registered point is on, its paired carriageway, other roads near.</summary>
        sealed class Lookup
        {
            public readonly Near Host, Pair, Other;
            readonly Dictionary<long, bool> paired = new Dictionary<long, bool>(LongKeys.Comparer);
            readonly List<RoadPolyline> lines;
            public Lookup(List<RoadPolyline> lines)
            {
                this.lines = lines;
                Host = new Near(lines, l => l.Roundabout ? -1 : DataReach);
                Pair = new Near(lines, l => l.Oneway == 0 ? -1 : RoadNetwork.PairMaxGap);
                Other = new Near(lines, l => l.Lanes.Half + CrossingClear);
            }

            /// <summary><see cref="RoadNetwork.PairedWays"/> of two lines, compared once.</summary>
            public bool Paired(int a, int b)
            {
                long key = ((long)a << 32) | (uint)b;
                if (!paired.TryGetValue(key, out bool p)) paired[key] = p = RoadNetwork.PairedWays(lines[a].Tags, lines[b].Tags);
                return p;
            }
        }

        /// <summary>
        /// Where the barrier stands between two centre lines <paramref name="apart"/> m apart (0 at the first, 1 at the second): in the middle of the strip between the carriageways, not of the lines. Midway between the lines it stood
        /// up to 1.1 m in the lane of the wider one (59.91047, 10.79343; 173 m of 3.2 km in Oslo, Bergen and Trondheim, 1 Jan 2027). Where the drawn carriageways meet: midway.
        /// </summary>
        public static double Across(double apart, double half, double otherHalf)
        {
            double free = apart - half - otherHalf;
            return free > 0 ? (half + free / 2) / apart : 0.5;
        }

        /// <summary>
        /// Where the barrier of two carriageways stands and how high: on one level in the middle of the strip between them (<see cref="Across"/>); where one lies more than <see cref="SplitLevel"/> over the other, along
        /// the higher one, outside its lane and shoulder, at its height. Between the two heights it hung in the air over a ramp 6 m lower (Bjørvika, 59.90597, 10.74419; 2027-01-01). Never on the lower one's lanes.
        /// </summary>
        static (double2 at, float y) Between(double2 a, float ya, float halfA, double2 b, float yb, float halfB)
        {
            double d = math.distance(a, b);
            if (math.abs(ya - yb) <= SplitLevel) { double t = Across(d, halfA, halfB); return (math.lerp(a, b, t), math.lerp(ya, yb, (float)t)); }
            if (ya < yb) { (a, b) = (b, a); ya = yb; (halfA, halfB) = (halfB, halfA); }
            double off = math.min(halfA + RoadConstants.ShoulderOf(halfA), math.max(halfA, d - halfB - MinClear)); return (math.lerp(a, b, math.min(off, d) / math.max(d, 1e-6)), ya);
        }

        /// <summary>The barrier line: chains of (plan point, height) midway between paired carriageways, one chain per stretch.</summary>
        public static List<List<(double2 p, float y)>> Lines(List<RoadPolyline> lines)
        {
            var result = new List<List<(double2, float)>>();
            double minCos = math.cos(math.radians(RoadNetwork.PairMaxTurnDeg));
            Lookup near = null;   // made at the first motorway
            for (int li = 0; li < lines.Count; li++)
            {
                var L = lines[li];
                if (L.Oneway == 0 || L.Roundabout || L.Samples == null || L.Samples.Count < 2 || !BarrierRoad(L.Tags)) continue;
                near ??= new Lookup(lines);
                var pts = new List<double2>(L.Samples.Count); foreach (var q in L.Samples) pts.Add(q.P);
                List<(double2, float)> chain = null;
                for (int i = 0; i < pts.Count; i++)
                {
                    var q = L.Samples[i];
                    var dir = RoadNetwork.TrafficDir(pts, i, L.Oneway);
                    RoadPolyline best = null; double bestD = double.PositiveInfinity; double2 foot = default; float footY = 0; bool footLayered = false;
                    foreach (var (mi, k) in near.Pair.At(q.P))   // a carriageway farther than PairMaxGap is no pair anyway
                    {
                        var M = lines[mi];
                        if (mi == li || M.Id == L.Id || !near.Paired(li, mi)) continue;
                        var a = M.Samples[k]; var b = M.Samples[k + 1]; var ab = b.P - a.P;
                        double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                        if (math.dot(dir, ab / math.sqrt(l2) * M.Oneway) > -minCos) continue;
                        double tRaw = math.dot(q.P - a.P, ab) / l2;
                        if (tRaw < -0.01 || tRaw > 1.01) continue;
                        double t = math.saturate(tRaw); var c = a.P + ab * t; double d = math.distance(c, q.P);
                        if (d < bestD) { bestD = d; best = M; foot = c; footY = math.lerp(a.RoadY, b.RoadY, (float)t); footLayered = a.Bridge || b.Bridge || a.Tunnel || b.Tunnel; }
                    }
                    bool ok = best != null && bestD <= RoadNetwork.PairMaxGap && L.Id < best.Id   // one barrier per pair: the lower way id draws it
                        && !q.Bridge && !q.Tunnel && !footLayered
                        && bestD - L.Lanes.Half - best.Lanes.Half >= 2 * MinClear;
                    var (mid, y) = best == null ? (q.P, q.RoadY) : Between(q.P, q.RoadY, L.Lanes.Half, foot, footY, best.Lanes.Half);
                    if (ok && OtherRoadNear(lines, near, L, best, mid)) ok = false;
                    if (!ok) { chain = null; continue; }
                    if (chain != null && math.distance(chain[chain.Count - 1].Item1, mid) > MaxLink) chain = null;
                    if (chain == null) { chain = new List<(double2, float)>(); result.Add(chain); }
                    chain.Add((mid, y));
                }
            }
            result.RemoveAll(c => c.Count < 2);
            return result;
        }

        /// <summary>
        /// The registered barriers (<paramref name="rails"/>: <see cref="RoadSurfaceLine.Rail"/> lines) placed on the roads: each point
        /// every <see cref="DataStep"/> m goes to the nearest road within <see cref="DataReach"/> m; on a paired carriageway it stands midway
        /// to the other one (at least <see cref="DataLaneClear"/> m from each centre line: never on a lane), on a two-way road on its centre line, between the directions.
        /// Not in tubes nor on twin decks (one deck for both directions carries it), broken where another road comes near (<see cref="CrossingClear"/>). <paramref name="kinds"/>: the
        /// <see cref="RoadSurfaceLine.Rail"/> kind per chain.
        /// </summary>
        public static List<List<(double2 p, float y)>> FromData(List<RoadPolyline> lines, IReadOnlyList<RoadSurfaceLine> rails, out List<int> kinds)
        {
            var result = new List<List<(double2, float)>>(); kinds = new List<int>();
            var near = new Lookup(lines);
            double minCos = math.cos(math.radians(RoadNetwork.PairMaxTurnDeg));
            foreach (var rail in rails)
            {
                if (rail.Rail <= 0 || rail.Points.Count < 2) continue;
                List<(double2, float)> chain = null;
                for (int s = 0; s + 1 < rail.Points.Count; s++)
                {
                    double2 a0 = new double2(rail.Points[s].E, rail.Points[s].N), a1 = new double2(rail.Points[s + 1].E, rail.Points[s + 1].N);
                    double len = math.distance(a0, a1); int steps = math.max(1, (int)math.ceil(len / DataStep));
                    for (int k = s == 0 ? 0 : 1; k <= steps; k++)
                    {
                        var q = math.lerp(a0, a1, k / (double)steps);
                        bool ok = Why(lines, near, q, minCos, out var at, out float y) == Reason.Drawn;
                        if (!ok) { chain = null; continue; }
                        if (chain != null && math.distance(chain[chain.Count - 1].Item1, at) > MaxLink) chain = null;
                        if (chain == null) { chain = new List<(double2, float)>(); result.Add(chain); kinds.Add(rail.Rail); }
                        chain.Add((at, y));
                    }
                }
            }
            for (int i = result.Count - 1; i >= 0; i--) if (result[i].Count < 2) { result.RemoveAt(i); kinds.RemoveAt(i); }
            return result;
        }

        /// <summary>Where a registered barrier point <paramref name="q"/> stands: see <see cref="FromData"/>.</summary>
        /// <summary>Why a registered barrier point is drawn or not (<see cref="Why"/>; the -previewPairs survey counts them).</summary>
        public enum Reason { Drawn, NoRoad, Layered, NoPair, NoRoom, CrossRoad }

        /// <summary>Where a registered barrier point stands (<paramref name="at"/>, <paramref name="y"/>), or why it is not drawn.</summary>
        public static Reason Why(List<RoadPolyline> lines, double2 q, double minCos, out double2 at, out float y) => Why(lines, new Lookup(lines), q, minCos, out at, out y);

        static Reason Why(List<RoadPolyline> lines, Lookup near, double2 q, double minCos, out double2 at, out float y)
        {
            var r = Place(lines, near, q, minCos, out at, out y, out var host, out var other);
            if (r == Reason.Drawn && OtherRoadNear(lines, near, host, other ?? host, at)) return Reason.CrossRoad;
            return r;
        }

        static bool OtherRoadNear(List<RoadPolyline> lines, Lookup near, RoadPolyline a, RoadPolyline b, double2 p)
        {
            foreach (var (li, k) in near.Other.At(p))
            {
                var o = lines[li];
                if (o.Id == a.Id || o.Id == b.Id) continue;
                var s0 = o.Samples[k].P; var ab = o.Samples[k + 1].P - s0;
                double l2 = math.lengthsq(ab);
                double t = l2 < 1e-9 ? 0 : math.saturate(math.dot(p - s0, ab) / l2);
                if (math.distance(p, s0 + ab * t) <= o.Lanes.Half + CrossingClear) return true;
            }
            return false;
        }

        static Reason Place(List<RoadPolyline> lines, Lookup near, double2 q, double minCos, out double2 at, out float y, out RoadPolyline host, out RoadPolyline other)
        {
            at = q; y = 0; host = null; other = null;
            double best = DataReach; double2 foot = default; float fy = 0; int fk = 0, hi = 0; bool layered = false, deck = false;
            foreach (var (li, k) in near.Host.At(q))
            {
                var l = lines[li];
                var a = l.Samples[k]; var b = l.Samples[k + 1]; var ab = b.P - a.P; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                double t = math.saturate(math.dot(q - a.P, ab) / l2); var c = a.P + ab * t; double d = math.distance(c, q);
                if (d < best) { best = d; host = l; hi = li; foot = c; fy = math.lerp(a.RoadY, b.RoadY, (float)t); fk = k; layered = a.Tunnel || b.Tunnel; deck = a.Bridge || b.Bridge; }
            }
            if (host == null) return Reason.NoRoad;
            if (layered) return Reason.Layered;
            if (host.Oneway == 0) { at = foot; y = fy; return Reason.Drawn; }   // also on a deck: one deck for both directions
            if (deck) return Reason.Layered;   // twin decks: each has its own rails   // one way for both directions: the barrier between them, on the centre line
            // A carriageway: midway to its pair.
            var dir = math.normalizesafe(host.Samples[math.min(fk + 1, host.Samples.Count - 1)].P - host.Samples[math.max(fk - 1, 0)].P) * host.Oneway;   // RoadNetwork.TrafficDir
            double bd = RoadNetwork.PairMaxGap; double2 of = default; float oy = 0;
            foreach (var (li, k) in near.Pair.At(foot))
            {
                var m = lines[li];
                if (m == host || m.Id == host.Id) continue;
                var a = m.Samples[k]; var b = m.Samples[k + 1]; var ab = b.P - a.P; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                if (math.dot(dir, ab / math.sqrt(l2) * m.Oneway) > -minCos) continue;
                double t = math.saturate(math.dot(foot - a.P, ab) / l2); var c = a.P + ab * t; double d = math.distance(c, foot);
                if (d < bd && near.Paired(hi, li)) { bd = d; other = m; of = c; oy = math.lerp(a.RoadY, b.RoadY, (float)t); if (a.Bridge || b.Bridge || a.Tunnel || b.Tunnel) layered = true; }
            }
            if (other == null) return Reason.NoPair;
            if (layered) return Reason.Layered;
            if (bd < 2 * DataLaneClear) return Reason.NoRoom;
            (at, y) = Between(foot, fy, host.Lanes.Half, of, oy, other.Lanes.Half);
            return Reason.Drawn;
        }

        /// <summary>Metres of barrier in <paramref name="chains"/> owned by the tile (<see cref="RibbonMesh.Owns"/>).</summary>
        public static float Metres(List<List<(double2 p, float y)>> chains, Bounds25833? own = null)
        {
            float m = 0;
            foreach (var c in chains)
                for (int i = 0; i + 1 < c.Count; i++)
                    if (RibbonMesh.Owns(own, (c[i].p + c[i + 1].p) / 2)) m += (float)math.distance(c[i].p, c[i + 1].p);
            return m;
        }

        /// <summary>Drawn mesh (null: no barrier) and the solid band for a MeshCollider, in metres from <paramref name="origin"/>.</summary>
        /// <summary>
        /// Drawn mesh (null: no barrier) and the solid band for a MeshCollider, in metres from <paramref name="origin"/>: from the registered
        /// barriers when <paramref name="surfaces"/> holds them (<see cref="RoadSurfaceLine.RailsKnown"/>), else the default rule.
        /// <paramref name="segments"/>: each drawn piece (for the survey).
        /// </summary>
        public static Mesh Build(List<RoadPolyline> lines, IReadOnlyList<RoadSurfaceLine> surfaces, Utm33 origin, out Mesh collider, out float metres,
            out List<(double2 a, double2 b)> segments, Bounds25833? own = null)
        {
            List<List<(double2 p, float y)>> chains; List<int> kinds = null;
            bool known = false;
            if (surfaces != null) foreach (var l in surfaces) if (l.Rail == RoadSurfaceLine.RailsKnown) { known = true; break; }
            if (!Enabled) chains = new List<List<(double2 p, float y)>>();
            else if (known) chains = FromData(lines, surfaces, out kinds);
            else chains = Lines(lines);
            var draw = new BridgeMesh.Buf(); var solid = new BridgeMesh.Buf();
            var o = new double2(origin.E, origin.N);
            metres = 0; segments = new List<(double2, double2)>();
            for (int ci = 0; ci < chains.Count; ci++)
            {
                var c = chains[ci]; bool concrete = kinds != null && kinds[ci] == RoadSurfaceLine.RailConcrete;
                for (int i = 0; i + 1 < c.Count; i++)
                {
                    if (!RibbonMesh.Owns(own, (c[i].p + c[i + 1].p) / 2)) continue;
                    float2 pa = (float2)(c[i].p - o), pb = (float2)(c[i + 1].p - o);
                    float len = math.distance(pa, pb); if (len < 1e-3f) continue;
                    metres += len; segments.Add((c[i].p, c[i + 1].p));
                    float2 seg = (pb - pa) / len, mid = (pa + pb) / 2;
                    float ya = c[i].y + RoadConstants.RoadLift, yb = c[i + 1].y + RoadConstants.RoadLift, ym = (ya + yb) / 2;
                    if (concrete)
                    {
                        // A concrete barrier (New Jersey profile, simplified): a wide foot and a narrower top.
                        draw.Box(new float3(mid.x, ym + 0.2f, mid.y), seg, len / 2 + 0.01f, 0.3f, 0.2f, Concrete, ConcreteDark);
                        draw.Box(new float3(mid.x, ym + 0.6f, mid.y), seg, len / 2 + 0.01f, 0.12f, 0.21f, Concrete, ConcreteDark);
                    }
                    else
                    {
                        // Two-sided steel rail (a beam each side of the posts) and a post at each station.
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float2 r = mid + new float2(-seg.y, seg.x) * (0.1f * side);
                            draw.Box(new float3(r.x, ym + RailHeight - 0.15f, r.y), seg, len / 2 + 0.02f, 0.04f, 0.15f, Rail, Rail);
                        }
                        draw.Box(new float3(pa.x, ya + RailHeight / 2, pa.y), seg, 0.05f, 0.06f, RailHeight / 2 + 0.3f, Post, Post);
                    }
                    float y0 = ym - 0.4f, y1 = ym + RailHeight + 0.4f;
                    solid.Box(new float3(mid.x, (y0 + y1) / 2, mid.y), seg, len / 2 + 0.2f, concrete ? 0.3f : 0.2f, (y1 - y0) / 2, Post, Post);
                }
            }
            collider = null;
            if (draw.V.Count == 0) return null;
            collider = BridgeMesh.ToSolid(solid, "MedianSolid");
            return BridgeMesh.ToMesh(draw, "Median");
        }
    }
}
