using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// The tunnel / solids / duplicates round (tasks/plan_20261214_tunnels_audit.md §10, owner decisions 2026-12-14) on real places.
    /// Fixtures/Tunnels/NAME.json: the map's roads, rails and paths around the place, NVDB 67 Tunnelløp with their surveyed heights and
    /// NVDB 69 portals (the bundle re-baked with heights on 67, bake/bake_nvdb.py Z_LINE_TYPES), power lines; Fixtures/Tunnels/data:
    /// the bundle's DTM cells around them (Kartverket DTM 10, CC BY 4.0). The region's network is built as in the game.
    /// </summary>
    public class TunnelRoundTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Tunnels");

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static List<RoadWay> Lines(List<object> list)
        {
            var ways = new List<RoadWay>();
            foreach (var o in list)
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                ways.Add(w);
            }
            return ways;
        }

        internal static (RoadGraphData data, Dictionary<string, object> raw) Load(string name)
        {
            var raw = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, name + ".json")));
            var data = new RoadGraphData();
            data.Ways.AddRange(Lines(raw.Arr("ways")));
            data.Rails.AddRange(Lines(raw.Arr("rails")));
            data.Paths.AddRange(Lines(raw.Arr("paths")));
            foreach (var o in raw.Arr("runs"))
            {
                var d = (Dictionary<string, object>)o;
                var run = new NvdbTubeRun { Id = d.Long("id"), Type = d.Get("type") as string };
                foreach (var p in d.Arr("pts")) { var v = (List<object>)p; run.Points.Add(new double3((double)v[0], (double)v[1], v[2] is double z ? z : double.NaN)); }
                data.TubeRuns.Add(run);
            }
            foreach (var p in raw.Arr("portals")) { var v = (List<object>)p; data.TubePortals.Add(new Utm33((double)v[0], (double)v[1])); }
            return (data, raw);
        }

        sealed class Site : IDisposable
        {
            public RoadNetwork Net; public RoadGraphData Data; public Func<Utm33, float> Ground;
            public readonly Dictionary<TileKey, HeightGrid> Grids = new Dictionary<TileKey, HeightGrid>();
            public void Dispose() { foreach (var g in Grids.Values) g?.Dispose(); }
        }

        /// <summary>The network of the region holding <paramref name="at"/>, fitted on the fixture's terrain as in the game.</summary>
        static Site Build(string name, Utm33 at)
        {
            var site = new Site();
            site.Data = Load(name).data;
            var region = RegionKey.Of(new double2(at.E, at.N));
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            foreach (var k in RoadGraph.GroundTilesFor(region, site.Data))
                if (!site.Grids.ContainsKey(k))
                    try { site.Grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync(); }
                    catch (Exception) { }   // beyond the fixture's terrain cells (the region's far edge): no ground there, none of the tested ways
            site.Ground = p => site.Grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
            var graph = new RoadGraph();
            for (var e = graph.EnsureNetworkSteps(region, () => site.Data, site.Ground, null); e.MoveNext();) { }
            site.Net = graph.NetworkOf(region);
            return site;
        }

        static Utm33 Utm(double lat, double lon) => Proj.ToUtm(new LatLon(lat, lon));

        /// <summary>Per sample of the way's tube pieces: |floor − NVDB's height| where a run of the fixture matches (as the game matches).</summary>
        static (double max, int matched) FloorVsNvdb(Site site, long way)
        {
            var nv = new NvdbTubes(site.Data.TubeRuns, site.Data.TubePortals);
            double max = 0; int n = 0;
            foreach (var pc in site.Net.Pieces)
            {
                if (pc.Way != way || pc.Tunnel != TunnelKind.Tube) continue;
                for (int i = 0; i < pc.Points.Count; i++)
                {
                    var dir = pc.Points[math.min(i + 1, pc.Points.Count - 1)] - pc.Points[math.max(i - 1, 0)];
                    double z = nv.HeightAt(pc.Points[i], dir, pc.Heights[i]);
                    if (double.IsNaN(z)) continue;
                    max = math.max(max, math.abs(pc.Heights[i] - z)); n++;
                }
            }
            return (max, n);
        }

        [Test]
        public void Stabekklokket_E18_LidFloorFollowsNvdbsSurveyedRoad()
        {
            // 59.90712, 10.61658: the E18 under the Stabekk lid (NVDB 67 type Lokk). Before: a straight line between portals pinned to the
            // ground, 4.8 m over NVDB's road height (the audit's case #2; the tube stood out of the ground in a field).
            using var site = Build("stabekk", Utm(59.90712, 10.61658));
            var (max, n) = FloorVsNvdb(site, 110458354);
            Assert.Greater(n, 20, "NVDB's run is matched along the tube");
            Assert.Less(max, 1.0, "the floor within 1 m of NVDB's surveyed height everywhere it is matched");
        }

        [Test]
        public void Hansjordnestunnelen_Tromso_NoPortalAtTheUndergroundJunction()
        {
            // 69.65818, 18.95546: an untagged connector meets the tube inside the mountain. Before: a "portal" there at the ground (62 m)
            // where NVDB's road is at 8 m; the tube climbed 50 m to it and ran 260 m above the terrain.
            using var site = Build("hansjordnes", Utm(69.65818, 18.95546));
            foreach (long way in new long[] { 152867211, 11710150 })
            {
                var (max, n) = FloorVsNvdb(site, way);
                Assert.Greater(n, 5, $"way {way}: NVDB matched");
                Assert.Less(max, 3.0, $"way {way}: the floor within 3 m of NVDB (no climb to a fake portal)");
            }
        }

        /// <summary>Heights of two pieces where their centre lines cross in plan (first crossing found), NaN when they do not.</summary>
        static (double a, double b, float halfA) Crossing(Site site, long wayA, long wayB)
        {
            foreach (var pa in site.Net.Pieces)
            {
                if (pa.Way != wayA) continue;
                foreach (var pb in site.Net.Pieces)
                {
                    if (pb.Way != wayB) continue;
                    for (int i = 0; i + 1 < pa.Points.Count; i++)
                        for (int j = 0; j + 1 < pb.Points.Count; j++)
                        {
                            double2 a0 = pa.Points[i], da = pa.Points[i + 1] - a0, b0 = pb.Points[j], db = pb.Points[j + 1] - b0;
                            double den = da.x * db.y - da.y * db.x;
                            if (math.abs(den) < 1e-9) continue;
                            double2 w = b0 - a0;
                            double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                            if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                            return (math.lerp(pa.Heights[i], pa.Heights[i + 1], t), math.lerp(pb.Heights[j], pb.Heights[j + 1], u), pa.Spec.Half);
                        }
                }
            }
            return (double.NaN, double.NaN, 0);
        }

        [Test]
        public void Ratunnelen_Bergen_FanavegenPassesOverTheTube()
        {
            // 60.28921, 5.32563: Fanavegen (179733411) crosses the Råtunnelen ramp (1108387261) 4 m from its OSM portal. Before: Fanavegen
            // 3.7 m under the tube's top, the arch across it. NVDB's floor puts the tube under the street with its crown and roof.
            using var site = Build("raa", Utm(60.28921, 5.32563));
            var (tube, road, half) = Crossing(site, 1108387261, 179733411);
            Assert.IsFalse(double.IsNaN(tube), "the two cross in the fixture");
            double top = tube + RoadConstants.TunnelCrown(half) + Tunnels.UnderpassRoof;
            Assert.GreaterOrEqual(road, top - 0.05, $"Fanavegen {road:F2} m over the tube's roof {top:F2} m");
        }

        [Test]
        public void BridgeOverRv4_Gran_NoPierOnTheTrunkRoad()
        {
            // 60.68601, 10.61013: the 37 m bridge 19387942 over Rv 4 (trunk 839797378). Before: its one pier at mid-span, in the trunk's lanes.
            using var site = Build("rv4pier", Utm(60.68601, 10.61013));
            var under = new List<(double2, double2, double)>();
            foreach (var w in site.Data.Ways)
                if (w.Id == 839797378)
                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                        under.Add((new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N), RoadConstants.FlatHalf(ProfileGrader.LaneSpecFor(w.Tags).Value.Half)));
            int piers = 0, bridgePieces = 0;
            foreach (var pc in site.Net.Pieces)
            {
                if (pc.Way != 19387942) continue;
                bridgePieces++;
                for (int i = 0; i < pc.Points.Count; i++)
                {
                    if (!pc.Pier[i]) continue;
                    piers++;
                    var t = math.normalizesafe(pc.Points[math.min(i + 1, pc.Points.Count - 1)] - pc.Points[math.max(i - 1, 0)]);
                    Assert.IsFalse(Bridges.PierOn(pc.Points[i], t, RoadConstants.FlatHalf(pc.Spec.Half) * 0.55, under), $"pier at sample {i} stands on Rv 4");
                }
            }
            Assert.Greater(bridgePieces, 0, "the bridge is in the network");
        }

        [Test]
        public void Rv658_Alesund_RoadMappedTwiceIsDrawnOnce()
        {
            // 62.47, 6.16: Rv 658 by the tunnel is in OSM twice (25301428 and 789283349 lie on each other over 612 m).
            using var site = Build("rv658", Utm(62.4700, 6.1600));
            bool a = false, b = false;
            foreach (var pc in site.Net.Pieces) { if (pc.Way == 25301428) a = true; if (pc.Way == 789283349) b = true; }
            Assert.IsTrue(a ^ b, $"exactly one of the two mappings is drawn (25301428: {a}, 789283349: {b})");
        }
    }
}
