using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// What a road region has to know of the regions its tubes go on into, so that a tube split into ways is one tube with the same floor whichever region works it out: their tubes, the roads at the
    /// tubes' nodes, and what the regions agree on about them (<see cref="SharedTubes"/>, worked out once for all of them). Tiles that ask for the same region step the same work.
    /// </summary>
    public sealed class NeighbourTubes
    {
        /// <summary>Longest piece of work (ms) before it yields, and results kept.</summary>
        const double SliceMs = 4; const int KeepGroups = 32, KeepRegions = 4;

        sealed class Work { public RoadGraphData Data; public IEnumerator Steps; public bool Done; public List<RoadWay> Context; public SharedTubes Shared; }
        sealed class Group { public readonly SharedTubes Tubes = new SharedTubes(); public IEnumerator Steps; public bool Done; }

        readonly Dictionary<RegionKey, Work> works = new Dictionary<RegionKey, Work>(); readonly Queue<RegionKey> finished = new Queue<RegionKey>();
        readonly Dictionary<string, Group> groups = new Dictionary<string, Group>();
        readonly ConditionalWeakTable<RoadGraphData, SharedTubes.Structures> structures = new ConditionalWeakTable<RoadGraphData, SharedTubes.Structures>();
        readonly Stopwatch slice = new Stopwatch(); bool read;   // this piece read a region's answer or a ground tile (the bundle has them at hand: it is done on the spot, and cannot be cut here)
        bool Pause() => slice.Elapsed.TotalMilliseconds > SliceMs || !WorkBudget.Left;

        /// <summary>Steps until region <paramref name="r"/>'s neighbours are known; yields <paramref name="wait"/> while data is on its way, null between pieces of work. <paramref name="done"/> gets the
        /// tubes and roads of other regions and what is shared (null, null: its tubes stay in it).</summary>
        public IEnumerator Steps(RegionKey r, RoadGraphData data, RoadRegions regions, RoadGround ground, object wait, Action<List<RoadWay>, SharedTubes> done)
        {
            if (!works.TryGetValue(r, out var w) || w.Data != data) { works[r] = w = new Work { Data = data }; w.Steps = Timed(RegionSteps(w, r, regions, ground, wait), r); }
            while (!w.Done)
            {
                if (w.Steps.MoveNext()) { yield return w.Steps.Current; continue; }
                w.Done = true; finished.Enqueue(r);
                if (finished.Count > KeepRegions) { var old = finished.Dequeue(); if (!old.Equals(r) && works.TryGetValue(old, out var o) && o.Done) works.Remove(old); }
            }
            done(w.Context, w.Shared);
        }

        /// <summary>The work with its clock: restarted for each piece, the sum and the longest in the log, those that read data by themselves.</summary>
        IEnumerator Timed(IEnumerator work, RegionKey r)
        {
            double sum = 0, longest = 0, reading = 0; int pieces = 0;
            for (;;)
            {
                slice.Restart(); read = false; bool more = work.MoveNext(); double ms = slice.Elapsed.TotalMilliseconds; sum += ms; pieces++; if (read) reading = math.max(reading, ms); else longest = math.max(longest, ms);
                if (!more) break;
                yield return work.Current;
            }
            if (pieces > 1) RallyLog.Info(FormattableString.Invariant($"roads: {r} and its neighbours about shared tubes: {sum:0} ms in {pieces} pieces, longest {longest:0.0} ms, reading data {reading:0.0} ms"));
        }

        SharedTubes.Structures Of(RoadGraphData d) => structures.GetValue(d, x => new SharedTubes.Structures(x));

        IEnumerator RegionSteps(Work work, RegionKey r, RoadRegions regions, RoadGround ground, object wait)
        {
            // The tubes joined to this region's or passing them, region by region, until no more come.
            var all = new SortedDictionary<RegionKey, RoadGraphData> { [r] = work.Data }; var asked = new HashSet<RegionKey> { r };
            var grid = new SharedTubes.Grid(); var have = new HashSet<long>(); var context = new List<RoadWay>(); var next = new HashSet<RegionKey>();
            void Take(RoadWay w) { have.Add(w.Id); grid.Add(0, w); SharedTubes.RegionsOf(w, next); }
            foreach (var w in Of(work.Data).Tubes) Take(w);
            for (;;)
            {
                next.ExceptWith(asked); if (next.Count == 0 || asked.Count > Tunnels.ContextRegions) break;
                var ask = new List<RegionKey>(next); ask.Sort(); next.Clear();
                foreach (var m in ask)
                {
                    if (asked.Count > Tunnels.ContextRegions) break;
                    asked.Add(m); read = true; var other = regions.Region(new RoadRegions.Key(m.I, m.J), CancellationToken.None);
                    while (!other.IsCompleted) yield return wait;
                    if (other.Status == TaskStatus.RanToCompletion && other.Result != null) all[m] = other.Result;
                    if (Pause()) yield return null;
                    if (all.TryGetValue(m, out var d)) { Of(d); if (Pause()) yield return null; }
                }
                for (bool grew = true; grew;)
                {
                    grew = false;
                    foreach (var d in all.Values)
                    {
                        if (d == work.Data) continue;
                        foreach (var w in Of(d).Tubes) if (!have.Contains(w.Id) && grid.Meets(w)) { context.Add(w); Take(w); grew = true; }
                        if (Pause()) yield return null;
                    }
                }
            }
            if (all.Count == 1) yield break;
            // What they agree on: one calculation for all the regions of it.
            var known = string.Join(" ", all.Keys);
            if (!groups.TryGetValue(known, out var g))
            {
                if (groups.Count >= KeepGroups) { var old = new List<string>(); foreach (var kv in groups) if (kv.Value.Done) old.Add(kv.Key); foreach (var k in old) groups.Remove(k); }
                groups[known] = g = new Group(); g.Steps = GroupSteps(g.Tubes, all, ground, wait);
            }
            while (!g.Done) if (g.Steps.MoveNext()) yield return g.Steps.Current; else g.Done = true;
            foreach (var d in all.Values) g.Tubes.Tag(Of(d));
            // The roads at the other regions' tubes: a node with one is a portal.
            var roads = new Dictionary<long, RoadWay>(); foreach (var w in g.Tubes.AtNodes) roads[w.Id] = w;
            if (context.Exists(w => !g.Tubes.Ways.Contains(w.Id)))
            {
                // Tubes of a network with more regions than are read: their roads too.
                var nodes = new HashSet<long>(); foreach (var w in context) foreach (var p in w.Nodes) nodes.Add(RoadGraph.NodeKey(p));
                foreach (var d in all.Values)
                    for (int i = 0; i < d.Ways.Count; i++)
                    {
                        if ((i & 63) == 63 && Pause()) yield return null;
                        var w = d.Ways[i]; if (w?.Nodes != null && w.Nodes.Count > 1 && !roads.ContainsKey(w.Id) && Tunnels.KindOf(w.Tags) != TunnelKind.Tube && w.Nodes.Exists(p => nodes.Contains(RoadGraph.NodeKey(p)))) roads[w.Id] = w;
                    }
            }
            for (int i = 0; i < work.Data.Ways.Count; i++) if (work.Data.Ways[i] != null) roads.Remove(work.Data.Ways[i].Id);
            context.AddRange(roads.Values);
            work.Context = context; work.Shared = g.Tubes;
        }

        IEnumerator GroupSteps(SharedTubes tubes, SortedDictionary<RegionKey, RoadGraphData> all, RoadGround ground, object wait)
        {
            var regions = new List<(RegionKey, RoadGraphData, SharedTubes.Structures)>(); foreach (var (k, d) in all) regions.Add((k, d, Of(d)));
            for (var steps = tubes.FindSteps(regions, Pause); steps.MoveNext();) yield return null;
            if (Pause()) yield return null;
            var tiles = tubes.GroundTiles(regions);
            ground.Hold(tiles);
            try
            {
                // Asked for one by one: a tile the bundle has at hand is made on the spot.
                foreach (var t in tiles) { read = true; ground.Ready(new List<TileKey> { t }, CancellationToken.None); if (Pause()) yield return null; }
                while (!ground.Ready(tiles, CancellationToken.None)) yield return wait;
                for (var steps = tubes.FillSteps(regions, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, Pause); steps.MoveNext();) yield return null;
            }
            finally { ground.Release(tiles); }
        }
    }
}
