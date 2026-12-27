using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks;
using Rally.Core; using Rally.Geo; using Rally.Gameplay; using Rally.Roads; using Rally.World; using Unity.Mathematics;
/// How often a junction up on a bridge lies over another road, in the whole country (run by over.sh; the regions are Tools/roadscan's all.txt): the junctions whose piece was the ground of the road below (27 Dec 2026).
public class Over
{
    sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }
    [Test] public void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; string V(string n) => Environment.GetEnvironmentVariable(n);
        var list = File.ReadAllLines(V("OVER_LIST")).Select(l => l.Split(' ')).Select(v => (i: int.Parse(v[0]), j: int.Parse(v[1]))).ToList(); var sh = V("OVER_SHARD").Split('/').Select(int.Parse).ToArray();
        var bundle = BundleSource.InDirectory(V("OVER_DATA")); var osm = new OverpassSource(null, null) { Bundle = bundle }; var dem = new BundleDem(bundle, new NoTerrain()); var ct = CancellationToken.None; using var o = new StreamWriter(V("OVER_OUT"));
        var regions = new RoadRegions((b, c) => osm.FetchRoads(b, c)); var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c)); var tubes = new NeighbourTubes(); var wait = new object(); int done = 0, bridgeNodes = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        void Drive(IEnumerator e) { int idle = 0; while (e.MoveNext()) if (e.Current == wait) { if (++idle > 20000) throw new Exception("waiting for data"); Thread.Sleep(1); } }
        for (int q = 0; q < list.Count; q++)
        {
            if (q / 30 % sh[1] != sh[0]) continue; var r = new RegionKey(list[q].i, list[q].j);
            try
            {
                var data = regions.Region(new RoadRegions.Key(r.I, r.J), ct).Result; if (data == null || data.Ways.Count == 0) continue; if (!data.Ways.Any(w => Bridges.IsBridgeTag(w.Tags))) { done++; continue; }
                List<RoadWay> context = null; SharedTubes shared = null; Drive(tubes.Steps(r, data, regions, ground, wait, (c, x) => { context = c; shared = x; }));
                var under = RoadGraph.GroundTilesFor(r, data, context); while (!ground.Ready(under, ct)) Thread.Sleep(1); ground.Hold(under); RoadNetwork net = null;
                try { Drive(RoadNetwork.BuildSteps(r, data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, x => net = x, 1e9, context, shared)); } finally { ground.Release(under); }
                if (net == null) continue; var arms = new Dictionary<long, List<(int p, int s)>>();
                for (int k = 0; k < net.Pieces.Count; k++) foreach (var (node, s) in net.Pieces[k].Nodes) { if (!arms.TryGetValue(node, out var l)) arms[node] = l = new List<(int, int)>(); l.Add((k, s)); }
                foreach (var kv in arms)
                {
                    int ends = 0; bool deck = false; foreach (var (k, s) in kv.Value) { var p = net.Pieces[k]; int n = p.Points.Count; ends += s > 0 && s < n - 1 ? 2 : 1; for (int d = -8; d <= 8; d++) deck |= p.Bridge != null && s + d >= 0 && s + d < n && p.Bridge[s + d]; }
                    if (ends < 3 || !deck) continue; var (k0, s0) = kv.Value[0]; var at = net.Pieces[k0].Points[s0]; double y = net.Pieces[k0].Heights[s0]; if (at.x < r.I * 0) continue; bridgeNodes++;
                    double least = 9e9, down = 0; long way = 0;
                    for (int k = 0; k < net.Pieces.Count; k++)
                    {
                        if (kv.Value.Any(a => a.p == k)) continue; var p = net.Pieces[k]; double half = p.Spec.Half; if (p.Tunnel == TunnelKind.Tube) continue;
                        for (int i = 0; i + 1 < p.Points.Count; i++) { var a = p.Points[i]; if (math.abs(a.x - at.x) > 60 || math.abs(a.y - at.y) > 60) continue; var ab = p.Points[i + 1] - a; double t = math.saturate(math.dot(at - a, ab) / math.max(1e-6, math.lengthsq(ab))), d = math.distance(at, a + ab * t) - half, h = math.lerp(p.Heights[i], p.Heights[i + 1], t); if (y - h > 2 && y - h < 40 && d < least) { least = d; down = y - h; way = p.Way; } }
                    }
                    if (least < 25) { var ll = Proj.ToLatLon(new Utm33(at.x, at.y)); o.WriteLine($"OVER {ll.Lat:0.00000},{ll.Lon:0.00000} arms {ends} road {way} {down:0.0} m below, edge {least:0.0} m from the node"); }
                }
                done++; if (done % 100 == 0) { Console.WriteLine($"{V("OVER_SHARD")}: {done} regions, {sw.Elapsed.TotalSeconds:0} s"); o.Flush(); }
            }
            catch (Exception e) { o.WriteLine($"REGION {r.I} {r.J} FAILED {(e is AggregateException a ? a.InnerException : e).Message}"); }
        }
        o.WriteLine($"DONE {done} regions, {bridgeNodes} junctions on bridges"); Console.WriteLine("done");
    }
}
