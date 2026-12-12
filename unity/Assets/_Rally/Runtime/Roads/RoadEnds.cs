using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Street ends closed to cars: a drivable way ends where nothing drivable goes on, and straight ahead, across a short gap, another
    /// way ends facing it. The street goes on in reality, but the piece between is not for cars (a pedestrian street, a construction
    /// site, a bus gate), so the game has no road there. Universitetsgata at Pilestredet, Oslo (owner 2026-12-11, "the road is cut"):
    /// w884806335 and w221069101 (both highway=residential) end 21 m apart; the piece between is construction=pedestrian
    /// (w1058275682), a construction=footway crossing (w128896852) and Pilestredet itself is highway=construction (Ring 1, opening
    /// 2027-07-01). Drawn as they were, both ribbons stopped in the verge. The game puts a road barrier (N300 930 Sperremarkering) across
    /// each such end (Rally.World.SignPlacement.ClosedEndBarrier). A cul-de-sac with nothing facing it is left as it is.
    /// </summary>
    public static class RoadEnds
    {
        /// <summary>The longest gap between the two ends (a crossing street and its pavements).</summary>
        public const double MaxGap = 40;
        /// <summary>Shorter: the two ends meet (a split way, not a closed street).</summary>
        public const double MinGap = 1;
        /// <summary>Each end points at the other within this angle (cos 35°).</summary>
        const double FacingCos = 0.82;
        /// <summary>The end's direction is taken over this much of its way (a short last segment is not its direction).</summary>
        const double DirectionRun = 10;
        /// <summary>An end this far (plus the other road's flat half width) from another drivable way ends on that road: not closed.</summary>
        const double OnRoadMargin = 1;

        public struct ClosedEnd
        {
            public long Way;
            /// <summary>The way's last node.</summary>
            public Utm33 At;
            /// <summary>Unit (E, N) direction out of the way at its end, towards the gap.</summary>
            public double2 Outward;
        }

        struct End { public int Way; public double2 P, Out; }

        /// <summary>
        /// The closed ends inside <paramref name="within"/>. <paramref name="data"/> must hold every way near them (a tile's road answer
        /// holds its own and the eight neighbours' road regions). Accesses (service, track), bridges and tunnels are not judged.
        /// </summary>
        public static List<ClosedEnd> Find(RoadGraphData data, Bounds25833 within)
        {
            var found = new List<ClosedEnd>();
            if (data?.Ways == null) return found;
            var count = new Dictionary<long, int>(LongKeys.Comparer);
            var mine = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in data.Ways)
            {
                if (w.Nodes == null) continue;
                mine.Clear();
                foreach (var p in w.Nodes)
                {
                    long k = RoadGraph.NodeKey(p);
                    if (mine.Add(k)) count[k] = count.TryGetValue(k, out var c) ? c + 1 : 1;
                }
            }
            var ends = new List<End>();
            for (int wi = 0; wi < data.Ways.Count; wi++)
            {
                var w = data.Ways[wi];
                if (!Judged(w)) continue;
                int n = w.Nodes.Count;
                if (RoadGraph.NodeKey(w.Nodes[0]) == RoadGraph.NodeKey(w.Nodes[n - 1])) continue;   // a loop
                for (int e = 0; e < 2; e++)
                {
                    var end = w.Nodes[e == 0 ? 0 : n - 1];
                    if (count[RoadGraph.NodeKey(end)] > 1) continue;
                    ends.Add(new End { Way = wi, P = P(end), Out = Outward(w.Nodes, e == 0) });
                }
            }
            for (int i = 0; i < ends.Count; i++)
            {
                var a = ends[i];
                if (!within.Contains(new Utm33(a.P.x, a.P.y))) continue;
                bool facing = false;
                for (int j = 0; j < ends.Count && !facing; j++)
                {
                    var b = ends[j];
                    if (j == i || b.Way == a.Way) continue;
                    double2 gap = b.P - a.P; double len = math.length(gap);
                    if (len < MinGap || len > MaxGap) continue;
                    gap /= len;
                    facing = math.dot(a.Out, gap) >= FacingCos && math.dot(b.Out, -gap) >= FacingCos;
                }
                if (!facing || OnAnotherRoad(data, a)) continue;
                var w = data.Ways[a.Way];
                found.Add(new ClosedEnd { Way = w.Id, At = new Utm33(a.P.x, a.P.y), Outward = a.Out });
            }
            return found;
        }

        /// <summary>A drawn street or road on the ground: no access, bridge or tunnel.</summary>
        static bool Judged(RoadWay w)
        {
            if (w.Nodes == null || w.Nodes.Count < 2 || RoadMarkings.IsAccess(w.Kind) || ProfileGrader.LaneSpecFor(w.Tags) == null) return false;
            var bridge = w.Tag("bridge"); var tunnel = w.Tag("tunnel");
            return (bridge == null || bridge == "no") && (tunnel == null || tunnel == "no");
        }

        static double2 P(Utm33 u) => new double2(u.E, u.N);

        /// <summary>From the point <see cref="DirectionRun"/> m back along the way (or its far end) to its end.</summary>
        static double2 Outward(List<Utm33> nodes, bool start)
        {
            int n = nodes.Count, step = start ? 1 : -1, k = start ? 0 : n - 1;
            double2 end = P(nodes[k]), back = end;
            double run = 0;
            for (int i = k + step; i >= 0 && i < n && run < DirectionRun; i += step)
            {
                run += math.distance(P(nodes[i]), back);
                back = P(nodes[i]);
            }
            return math.normalizesafe(end - back, new double2(1, 0));
        }

        /// <summary>The end lies on another drivable way's flat band (a side road ending on a road without a shared node). A way the end's own way
        /// shares a node with does not count: a 4 m pedestrian stub going on from a street's end lies within the street's band, yet it ends
        /// where the street really stops (Universitetsgata: Tullinpassasjen, tasks/road_types_20261211.md).</summary>
        static bool OnAnotherRoad(RoadGraphData data, End a)
        {
            var own = data.Ways[a.Way];
            var ownNodes = new HashSet<long>(LongKeys.Comparer);
            foreach (var p in own.Nodes) ownNodes.Add(RoadGraph.NodeKey(p));
            for (int wi = 0; wi < data.Ways.Count; wi++)
            {
                if (wi == a.Way) continue;
                var w = data.Ways[wi];
                if (w.Nodes != null && w.Nodes.Exists(p => ownNodes.Contains(RoadGraph.NodeKey(p)))) continue;
                var spec = w.Nodes != null && w.Nodes.Count >= 2 ? ProfileGrader.LaneSpecFor(w.Tags) : null;
                if (spec == null) continue;
                double reach = RoadConstants.FlatHalf(spec.Value.Half) + OnRoadMargin;
                for (int k = 0; k + 1 < w.Nodes.Count; k++)
                {
                    double2 p0 = P(w.Nodes[k]), ab = P(w.Nodes[k + 1]) - p0;
                    double l2 = math.lengthsq(ab);
                    double t = l2 < 1e-12 ? 0 : math.saturate(math.dot(a.P - p0, ab) / l2);
                    if (math.distance(a.P, p0 + ab * t) <= reach) return true;
                }
            }
            return false;
        }
    }
}
