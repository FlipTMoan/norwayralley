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
    /// "A huge hole in the ground" at Sørvågen (67.89550, 13.02971; owner 2026-12-16): Rostaddalen (w419932556) crosses a region border
    /// 0.47 m from a node, so its border pin and that node's height sat 0.47 m apart; the second difference over that tiny step carried
    /// their difference on as a steep slope and the stiff fit graded the street 24 m under the ground: a trench, drawn as a black hole.
    /// Fixtures/Trench: the region's roads from the bundle (© OpenStreetMap contributors) and its DTM cells (Kartverket DTM 10, CC BY 4.0).
    /// </summary>
    public class RoadTrenchTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Trench");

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

        [Test]
        public void Sorvagen_NoRoadGradedUnderTheGround_AtARegionBorderNextToANode()
        {
            var raw = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "sorvagen.json")));
            var data = new RoadGraphData();
            data.Ways.AddRange(Lines(raw.Arr("ways"))); data.Rails.AddRange(Lines(raw.Arr("rails"))); data.Paths.AddRange(Lines(raw.Arr("paths")));
            var at = Proj.ToUtm(new LatLon(67.895849, 13.030254));
            var region = RegionKey.Of(new double2(at.E, at.N));
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, "data")), new NoDem());
            var grids = new Dictionary<TileKey, HeightGrid>();
            try
            {
                foreach (var k in RoadGraph.GroundTilesFor(region, data))
                    try { grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync(); }
                    catch (Exception) { }   // sea beyond the fixture's cells
                Func<Utm33, float> ground = p => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : 0f;
                var graph = new RoadGraph();
                for (var e = graph.EnsureNetworkSteps(region, () => data, ground, null); e.MoveNext();) { }
                var net = graph.NetworkOf(region);
                double worst = 0; long worstWay = 0; int deep = 0;
                foreach (var pc in net.Pieces)
                {
                    if (pc.Tunnel != TunnelKind.None) continue;
                    for (int i = 0; i < pc.Points.Count; i++)
                    {
                        if (pc.Bridge[i]) continue;
                        double under = ground(new Utm33(pc.Points[i].x, pc.Points[i].y)) - pc.Heights[i];
                        if (under > 6) deep++;
                        if (pc.Way == 419932556 && under > worst) { worst = under; worstWay = pc.Way; }
                    }
                }
                Assert.Less(worst, 3.0, $"Rostaddalen at most 3 m under the ground (was 24 m): {worst:0.0} m");
                Assert.AreEqual(0, deep, "no road sample of the region graded over 6 m under the ground outside tunnels");
            }
            finally { foreach (var g in grids.Values) g?.Dispose(); }
        }

        [Test]
        public void NetworkFit_ATinyStepBetweenAPinAndANodeCarriesNoSlope()
        {
            // A border pin at 29 m and a node 0.47 m on held 1.5 m lower, then flat ground at 30 m: the road follows the ground.
            var fit = new NetworkFit();
            int n = 30; var v = new int[n]; var s = new double[n];
            for (int i = 0; i < n; i++) { v[i] = fit.AddVariable(); s[i] = i == 0 ? 0 : 0.47 + (i - 1) * 5; }
            fit.Fix(v[0], 29); fit.Fix(v[1], 27.5);
            for (int i = 2; i < n; i++) fit.AddData(v[i], 30, 5);
            fit.AddSequence(v, s, RoadNetwork.Lambda(3));
            for (var e = fit.SolveSteps(); e.MoveNext();) { }
            for (int i = 2; i < n; i++) Assert.Greater(fit.X[v[i]], 26.5, $"sample {i}: no trench (was carried down to ~0)");
        }
    }
}
