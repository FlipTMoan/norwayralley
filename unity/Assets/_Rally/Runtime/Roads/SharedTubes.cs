using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// What the road regions agree on about the tubes that run through more than one of them: one profile, mouth and name (TubeTags), the roads over them, the heights the bridges give their
    /// portals, and which are drawn open. Each region works a tube network out for the pieces it draws (<see cref="Tunnels.NetworkProfiles"/>) and used to do so from its own answer: with only its
    /// own bridges, roads and NVDB lines known it got another floor than its neighbour (2026-12-24: 37 of 355 tunnels stood more than 10 cm apart on the border, Vallaviktunnelen 4 m,
    /// Rossåstunnelen 12 m). All of it is worked out once for all the regions (<see cref="FindSteps"/>, <see cref="FillSteps"/>; Gameplay.NeighbourTubes), and each uses this and not its own word:
    /// neither side nor the order they load in shows. Only the roads near those tubes are looked at, and the work yields where <c>pause</c> says so.
    /// </summary>
    public sealed class SharedTubes
    {
        /// <summary>The tube ways of the networks (tubes joined, or within <see cref="Tunnels.ContextNear"/> of each other) that lie in more than one region, and those regions are all known.</summary>
        public readonly HashSet<long> Ways = new HashSet<long>(LongKeys.Comparer);
        /// <summary>The nodes at their ends: the portals among them are decided here.</summary>
        public readonly HashSet<long> EndNodes = new HashSet<long>(LongKeys.Comparer);
        /// <summary>Those drawn as open roads (<see cref="RoadNetwork.OpenUnderpasses"/>).</summary>
        public readonly HashSet<long> Opened = new HashSet<long>(LongKeys.Comparer);
        /// <summary>The NVDB runs and portals of all the regions.</summary>
        public NvdbTubes Nvdb;
        /// <summary>The tubes these regions left out together (<see cref="Tunnels.DroppedTubes"/>, and a tube mapped twice), of all they know (<see cref="Judged"/>). Each by itself saw another part of a tunnel system: one left out what the other kept, and the
        /// undersea tunnel at Ålesund had two floors 14.6 m apart on a phone (62.48380, 6.18358).</summary>
        public readonly HashSet<long> Dropped = new HashSet<long>(LongKeys.Comparer), Judged = new HashSet<long>(LongKeys.Comparer);
        /// <summary>Roads, railways and paths over each (Tunnels.NetworkProfiles: over).</summary>
        public readonly Dictionary<long, List<(double s, double ground, double reach)>> Over = new Dictionary<long, List<(double, double, double)>>(LongKeys.Comparer);
        /// <summary>Structure joins (<see cref="RoadNetwork.StructureJoins"/>): the height of a portal, of the bridge's end and of the road between them (way id). The region a portal lies in decides:
        /// one that knew only a part of the bridge got another height (Rossåstunnelen by Kvellandsbrua, 88.96 and 100.40 m).</summary>
        public readonly Dictionary<long, double> Pins = new Dictionary<long, double>(LongKeys.Comparer), Ends = new Dictionary<long, double>(LongKeys.Comparer), Links = new Dictionary<long, double>(LongKeys.Comparer);
        /// <summary>The roads that are no tubes at the shared tubes' nodes, of every region: they make a node a portal.</summary>
        public readonly List<RoadWay> AtNodes = new List<RoadWay>();

        readonly List<RoadWay> tubes = new List<RoadWay>();   // each shared way once
        readonly Dictionary<long, string[]> tags = new Dictionary<long, string[]>(LongKeys.Comparer);
        readonly Dictionary<RegionKey, HashSet<RoadWay>> decks = new Dictionary<RegionKey, HashSet<RoadWay>>();

        /// <summary>The tubes and the bridges of a region's answer, looked up once.</summary>
        public sealed class Structures
        {
            public readonly List<RoadWay> Tubes = new List<RoadWay>(), Bridges = new List<RoadWay>();
            public Structures(RoadGraphData d)
            {
                foreach (var w in d.Ways)
                {
                    if (w?.Nodes == null || w.Nodes.Count < 2) continue;
                    if (Tunnels.KindOf(w.Tags) == TunnelKind.Tube) Tubes.Add(w); else if (Roads.Bridges.IsBridgeTag(w.Tags)) Bridges.Add(w);
                }
            }
        }

        /// <summary>Tubes to ask which others are joined to them or run within <see cref="Tunnels.ContextNear"/>.</summary>
        public sealed class Grid
        {
            const double Cell = 60, Step = 30;
            readonly Dictionary<int2, List<(int i, double2 a, double2 b)>> near = new Dictionary<int2, List<(int, double2, double2)>>();
            readonly Dictionary<long, int> nodes = new Dictionary<long, int>(LongKeys.Comparer);

            /// <summary>The cells a line passes, every <see cref="Step"/> m of it.</summary>
            static IEnumerable<int2> Along(double2 a, double2 b)
            {
                int n = (int)math.ceil(math.distance(a, b) / Step); var last = new int2(int.MinValue);
                for (int k = 0; k <= n; k++) { var c = (int2)math.floor(math.lerp(a, b, n == 0 ? 0 : k / (double)n) / Cell); if (math.all(c == last)) continue; last = c; yield return c; }
            }

            public void Add(int i, RoadWay w)
            {
                foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); if (!nodes.ContainsKey(k)) nodes[k] = i; }
                for (int s = 0; s + 1 < w.Nodes.Count; s++)
                {
                    double2 a = P(w.Nodes[s]), b = P(w.Nodes[s + 1]);
                    foreach (var c in Along(a, b))
                        for (int dx = -1; dx <= 1; dx++)
                            for (int dy = -1; dy <= 1; dy++)
                            {
                                if (!near.TryGetValue(c + new int2(dx, dy), out var l)) near[c + new int2(dx, dy)] = l = new List<(int, double2, double2)>(4);
                                if (l.Count == 0 || l[l.Count - 1].i != i || math.any(l[l.Count - 1].a != a)) l.Add((i, a, b));
                            }
                }
            }

            /// <summary>Whether <paramref name="w"/> meets one; with <paramref name="all"/> every one it meets goes in there (for joined ones: one tube of each node).</summary>
            public bool Meets(RoadWay w, HashSet<int> all = null)
            {
                bool any = false;
                foreach (var p in w.Nodes) if (nodes.TryGetValue(RoadGraph.NodeKey(p), out int i)) { if (all == null) return true; all.Add(i); any = true; }
                for (int s = 0; s + 1 < w.Nodes.Count; s++)
                {
                    double2 a = P(w.Nodes[s]), b = P(w.Nodes[s + 1]);
                    foreach (var c in Along(a, b))
                        if (near.TryGetValue(c, out var l))
                            foreach (var (i, p, q) in l)
                            {
                                if (all != null && all.Contains(i) || Tunnels.Apart(a, b, p, q) > Tunnels.ContextNear) continue;
                                if (all == null) return true; all.Add(i); any = true;
                            }
                }
                return any;
            }
        }

        static double2 P(Utm33 p) => new double2(p.E, p.N);

        /// <summary>The regions a way passes, a corner without a node in it too.</summary>
        public static void RegionsOf(RoadWay w, HashSet<RegionKey> into)
        {
            for (int s = 0; s + 1 < w.Nodes.Count; s++)
            {
                double2 a = P(w.Nodes[s]), b = P(w.Nodes[s + 1]); var ka = RegionKey.Of(a); var kb = RegionKey.Of(b); into.Add(ka); into.Add(kb);
                if (ka.Equals(kb)) continue;
                for (int i = math.min(ka.I, kb.I); i <= math.max(ka.I, kb.I); i++)
                    for (int j = math.min(ka.J, kb.J); j <= math.max(ka.J, kb.J); j++) { var k = new RegionKey(i, j); var r = k.Bounds; if (RoadGraph.Crosses(a, b, r.MinE, r.MinN, r.MaxE, r.MaxN)) into.Add(k); }
            }
        }

        /// <summary>The shared networks of <paramref name="regions"/>, their profiles, mouths and names (<see cref="Tag"/>), NVDB's lines together.</summary>
        public IEnumerator FindSteps(IReadOnlyList<(RegionKey key, RoadGraphData data, Structures of)> regions, Func<bool> pause)
        {
            var known = new HashSet<RegionKey>(); foreach (var r in regions) known.Add(r.key);
            var ways = new List<RoadWay>(); var seen = new HashSet<long>(LongKeys.Comparer);
            foreach (var r in regions) foreach (var w in r.of.Tubes) if (seen.Add(w.Id)) ways.Add(w);
            ways.Sort((a, b) => a.Id.CompareTo(b.Id));
            var net = new int[ways.Count]; int Net(int i) { while (net[i] != i) i = net[i] = net[net[i]]; return i; }
            var grid = new Grid(); var met = new HashSet<int>();
            for (int i = 0; i < net.Length; i++)
            {
                net[i] = i; met.Clear(); grid.Meets(ways[i], met); foreach (int o in met) net[Net(o)] = Net(i);
                grid.Add(i, ways[i]);
                if (pause()) yield return null;
            }
            var lies = new Dictionary<int, HashSet<RegionKey>>();
            for (int i = 0; i < net.Length; i++) { if (!lies.TryGetValue(Net(i), out var l)) lies[Net(i)] = l = new HashSet<RegionKey>(); RegionsOf(ways[i], l); }
            for (int i = 0; i < net.Length; i++)
            {
                var l = lies[Net(i)]; if (l.Count < 2 || !l.IsSubsetOf(known)) continue;
                var w = ways[i]; tubes.Add(w); Ways.Add(w.Id); EndNodes.Add(RoadGraph.NodeKey(w.Nodes[0])); EndNodes.Add(RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]));
            }
            if (pause()) yield return null;
            // NVDB's portals and runs of all of them. (A pruned answer has no runs for the floor, RoadStubs.KeepNvdbTubes, but those its tags came from.)
            var portals = new Dictionary<(double, double), Utm33>(); var mids = new Dictionary<(double, double), double3>();
            foreach (var (_, d, _) in regions) { foreach (var p in d.TubePortals) portals[(p.E, p.N)] = p; foreach (var p in d.TubePortalMids) mids[(p.x, p.y)] = p; }
            Nvdb = new NvdbTubes(Runs(regions, d => d.TubeRuns), portals.Values, mids.Values);
            if (pause()) yield return null;
            Judged.UnionWith(seen); Dropped.UnionWith(Tunnels.DroppedTubes(ways, Nvdb)); if (pause()) yield return null;
            var twice = new List<(long dup, long of)>(); for (var steps = RoadNetwork.DuplicateWaysSteps(ways, pause, twice); steps.MoveNext();) yield return null;
            foreach (var (dup, _) in twice) Dropped.Add(dup);
            foreach (var w in tubes) foreach (var t in TubeTags.Own) w.Tags.Remove(t);
            TubeTags.Apply(new RoadGraphData { Ways = tubes, TubeRuns = Runs(regions, d => d.TaggedFrom) });
            foreach (var w in tubes) tags[w.Id] = Array.ConvertAll(TubeTags.Own, t => w.Tag(t));
        }

        /// <summary>The runs of all the regions, each once, with the portals every region has for it (a region's answer holds the portals in its own bounds).</summary>
        static List<NvdbTubeRun> Runs(IReadOnlyList<(RegionKey key, RoadGraphData data, Structures of)> regions, Func<RoadGraphData, List<NvdbTubeRun>> list)
        {
            var runs = new Dictionary<(long, double, double), NvdbTubeRun>();
            foreach (var (_, d, _) in regions)
                foreach (var r in list(d) ?? new List<NvdbTubeRun>())
                {
                    var k = (r.Id, r.Points[0].x, r.Points[0].y);
                    if (!runs.TryGetValue(k, out var had)) { runs[k] = r; continue; }
                    if (r.Portals.TrueForAll(p => had.Portals.Exists(q => q.points[0].Equals(p.points[0])))) continue;
                    var both = new NvdbTubeRun { Id = had.Id, Tunnel = had.Tunnel, Type = had.Type, Name = had.Name, Length = had.Length, Profile = had.Profile, BoxWidth = had.BoxWidth, BoxHeight = had.BoxHeight, Points = had.Points };
                    both.Portals.AddRange(had.Portals); foreach (var p in r.Portals) if (!both.Portals.Exists(q => q.points[0].Equals(p.points[0]))) both.Portals.Add(p);
                    both.Portals.Sort((a, b) => a.points[0].x != b.points[0].x ? a.points[0].x.CompareTo(b.points[0].x) : a.points[0].y.CompareTo(b.points[0].y)); runs[k] = both;
                }
            var all = new List<NvdbTubeRun>(runs.Values); all.Sort((a, b) => a.Id != b.Id ? a.Id.CompareTo(b.Id) : a.Points[0].x.CompareTo(b.Points[0].x)); return all;
        }

        /// <summary>The shared profile, mouth and name onto a region's own copies of the tubes (an answer read anew has its own again).</summary>
        public void Tag(Structures of)
        {
            foreach (var w in of.Tubes)
                if (tags.TryGetValue(w.Id, out var v)) for (int t = 0; t < v.Length; t++) if (v[t] != null) w.Tags[TubeTags.Own[t]] = v[t]; else w.Tags.Remove(TubeTags.Own[t]);
        }

        /// <summary>The coarse tiles whose ground <see cref="FillSteps"/> reads: along the tubes and the bridges by their mouths.</summary>
        public List<TileKey> GroundTiles(IReadOnlyList<(RegionKey key, RoadGraphData data, Structures of)> regions)
        {
            var set = new HashSet<TileKey>();
            foreach (var r in regions) { var by = RoadNetwork.DecksByTubes(r.of.Bridges, tubes); if (by.Count > 0) decks[r.key] = by; foreach (var w in by) RoadGraph.TilesAlong(w, set); }
            foreach (var w in tubes) RoadGraph.TilesAlong(w, set);
            return new List<TileKey>(set);
        }

        const double Hot = 50, MouthM = 150;

        /// <summary>Each region's word on the shared tubes: the roads over them, the ones drawn open, the portals its bridges hold.</summary>
        public IEnumerator FillSteps(IReadOnlyList<(RegionKey key, RoadGraphData data, Structures of)> regions, Func<Utm33, float> ground, Func<double2, bool> wet, Func<bool> pause)
        {
            // Only what is near: along the tubes, round their mouths, along the bridges there.
            var hot = new HashSet<int2>();
            void Heat(double2 p, int r) { var c = (int2)math.floor(p / Hot); for (int x = -r; x <= r; x++) for (int y = -r; y <= r; y++) hot.Add(c + new int2(x, y)); }
            void HeatAlong(RoadWay w) { for (int s = 0; s + 1 < w.Nodes.Count; s++) { double2 a = P(w.Nodes[s]), b = P(w.Nodes[s + 1]); int n = (int)math.ceil(math.distance(a, b) / Hot); for (int k = 0; k <= n; k++) Heat(math.lerp(a, b, n == 0 ? 0 : k / (double)n), 1); } }
            var nodes = new HashSet<long>(LongKeys.Comparer);
            foreach (var w in tubes)
            {
                HeatAlong(w); foreach (int e in new[] { 0, w.Nodes.Count - 1 }) Heat(P(w.Nodes[e]), (int)(MouthM / Hot)); foreach (var p in w.Nodes) nodes.Add(RoadGraph.NodeKey(p));
                if (pause()) yield return null;
            }
            foreach (var by in decks.Values) foreach (var w in by) HeatAlong(w);
            bool Near(RoadWay w)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2) return false;
                for (int s = 0; s + 1 < w.Nodes.Count; s++)
                {
                    double2 a = P(w.Nodes[s]), b = P(w.Nodes[s + 1]); int n = (int)math.ceil(math.distance(a, b) / Hot);
                    for (int k = 0; k <= n; k++) if (hot.Contains((int2)math.floor(math.lerp(a, b, n == 0 ? 0 : k / (double)n) / Hot))) return true;
                }
                return false;
            }
            if (pause()) yield return null;
            var small = new List<RoadGraphData>(); var met = new HashSet<long>(LongKeys.Comparer);
            foreach (var r in regions)
            {
                var d = new RoadGraphData(); small.Add(d); decks.TryGetValue(r.key, out var by);
                foreach (var (from, to) in new[] { (r.data.Ways, d.Ways), (r.data.Rails, d.Rails), (r.data.Paths, d.Paths) })
                    for (int i = 0; from != null && i < from.Count; i++)
                    {
                        if ((i & 63) == 63 && pause()) yield return null;
                        var w = from[i];
                        if (to == d.Ways && w != null && Tunnels.KindOf(w.Tags) == TunnelKind.Tube) { if (Ways.Contains(w.Id)) to.Add(w); continue; }
                        if (!Near(w) || to == d.Ways && Bridges.IsBridgeTag(w.Tags) && (by == null || !by.Contains(w))) continue;   // (no bridge but those by the tubes)
                        to.Add(w);
                        if (to == d.Ways && !met.Contains(w.Id) && w.Nodes.Exists(p => nodes.Contains(RoadGraph.NodeKey(p)))) { met.Add(w.Id); AtNodes.Add(w); }
                    }
            }
            foreach (var d in small)
            {
                var ways = new List<RoadWay>(tubes); foreach (var w in d.Ways) if (Tunnels.KindOf(w.Tags) != TunnelKind.Tube) ways.Add(w);
                Opened.UnionWith(RoadNetwork.OpenUnderpasses(ways, new HashSet<long>(), d.Rails, d.Paths, ground));
                if (pause()) yield return null;
            }
            foreach (var d in small)
            {
                var grid = new Dictionary<(int, int), List<(RoadWay, int)>>();
                foreach (var w in d.Ways) if (Tunnels.KindOf(w.Tags) != TunnelKind.Tube && !Bridges.IsBridgeTag(w.Tags) && ProfileGrader.LaneSpecFor(w.Tags) != null) { RoadNetwork.IntoGrid(grid, w); if (pause()) yield return null; }
                foreach (var w in d.Ways)
                {
                    if (Tunnels.KindOf(w.Tags) != TunnelKind.Tube || Opened.Contains(w.Id)) continue;
                    var l = RoadNetwork.RoadsOver(w, grid, d.Rails, d.Paths, ground);
                    if (l != null && l.Count > 0) { if (!Over.TryGetValue(w.Id, out var had)) Over[w.Id] = l; else foreach (var c in l) if (!had.Contains(c)) had.Add(c); }
                    if (pause()) yield return null;
                }
            }
            for (int k = 0; k < regions.Count; k++)
            {
                if (!decks.ContainsKey(regions[k].key))   // no bridge by a mouth here: only when a large one's end is near a mouth (RoadNetwork.ReachOf)
                {
                    if (!BridgeTable.On) continue;
                    var reach = RoadNetwork.ReachOf(small[k].Ways); bool near = false; foreach (long e in reach.Keys) near |= EndNodes.Contains(e);
                    if (pause()) yield return null;
                    if (!near) continue;
                }
                var here = new HashSet<long>(LongKeys.Comparer); foreach (var w in small[k].Ways) here.Add(w.Id);
                var context = new List<RoadWay>(); foreach (var w in tubes) if (!here.Contains(w.Id)) context.Add(w); foreach (var w in AtNodes) if (!here.Contains(w.Id)) context.Add(w);
                for (var steps = RoadNetwork.BuildSteps(regions[k].key, small[k], ground, wet, null, tubeContext: context, shared: this, pinsOnly: true); steps.MoveNext();) yield return null;
            }
        }
    }
}
