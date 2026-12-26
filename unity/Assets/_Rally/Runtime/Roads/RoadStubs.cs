using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Short dead-end accesses left out of the road network: a service road or track under <see cref="MaxLength"/> m that only one of its
    /// nodes joins to another road (a driveway, a parking aisle, a field entrance). Drawn, they were stubs leading nowhere, the more so
    /// where the houses they serve had not loaded (owner 2026-12-06: "such small stubs of a road may be better removed").
    /// Only ways whose nodes all lie in <c>complete</c> are judged: there the answer holds every way meeting them.
    /// </summary>
    public static class RoadStubs
    {
        /// <summary>The longest access left out (the driveway length of RibbonMesh's MinorLength).</summary>
        public const double MaxLength = 60;

        /// <summary>
        /// NVDB 69 portal heights (<see cref="RoadGraphData.TubePortalMids"/>) go with the pruned ways: the structure joins need them
        /// (RoadNetwork.StructureJoins). NVDB's tube runs and portal positions are still dropped here, as since 2026-12-06: carrying them too
        /// moved drawn portals (RoadNetwork.PortalAt) in every pruned region (Bergen: TUBE_GAP 17 → 3, but a 19 m pit at Sædalstunnelen),
        /// a change of its own for the owner (2026-12-18). A/B switch for previews: false drops the heights too.
        /// </summary>
        public static bool KeepNvdbTubes = true;

        public static RoadGraphData Prune(RoadGraphData data, Bounds25833 complete)
        {
            if (data?.Ways == null) return data;
            var count = new Dictionary<long, int>(LongKeys.Comparer);
            var mine = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in data.Ways)
            {
                if (w.Nodes == null) continue;
                mine.Clear();
                foreach (var p in w.Nodes)
                    if (mine.Add(RoadGraph.NodeKey(p))) count[RoadGraph.NodeKey(p)] = count.TryGetValue(RoadGraph.NodeKey(p), out var c) ? c + 1 : 1;
            }
            // NVDB 69 portal heights go with the ways (KeepNvdbTubes); its runs and portal positions do not (see there).
            var kept = new RoadGraphData { Rails = data.Rails, Areas = data.Areas, Paths = data.Paths, TaggedFrom = data.TaggedFrom };
            if (KeepNvdbTubes) kept.TubePortalMids = data.TubePortalMids;
            int dropped = 0;
            foreach (var w in data.Ways)
            {
                if (IsStub(w, count, complete)) { dropped++; continue; }
                kept.Ways.Add(w);
            }
            if (dropped > 0) RallyLog.Info($"roads: {dropped} short dead-end accesses left out");
            return dropped > 0 ? kept : data;
        }

        static bool IsStub(RoadWay w, Dictionary<long, int> count, Bounds25833 b)
        {
            if (w.Nodes == null || w.Nodes.Count < 2 || !RoadMarkings.IsAccess(w.Kind)) return false;
            long a = RoadGraph.NodeKey(w.Nodes[0]), z = RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]);
            if (a == z) return false;                                   // a loop
            if (count[a] > 1 && count[z] > 1) return false;              // joined at both ends
            // Joined at an end and again along it: the link to the road branching there, not a dead end (owner 2026-12-20, Tåsen, Oslo: the 55 m
            // aisle off Nordbergveien that the longer car-park road starts from mid-way was left out, and OSRM's route turned into a ditch).
            int joined = 0;
            foreach (var p in w.Nodes) if (count[RoadGraph.NodeKey(p)] > 1 && ++joined > 1) return false;
            double length = 0;
            for (int i = 0; i < w.Nodes.Count; i++)
            {
                var p = w.Nodes[i];
                if (p.E < b.MinE || p.E > b.MaxE || p.N < b.MinN || p.N > b.MaxN) return false;
                if (i > 0) length += math.distance(new double2(p.E, p.N), new double2(w.Nodes[i - 1].E, w.Nodes[i - 1].N));
            }
            return length < MaxLength;
        }
    }
}
