using System; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Text; using System.Threading; using System.Threading.Tasks;
using Rally.Core; using Rally.Geo; using Rally.Gameplay; using Rally.Roads; using Rally.World; using Unity.Mathematics;
public class TestAttribute : Attribute { }
// Fixtures of places: FIX "name,E,N,R;..." -> SCAN_OUT.name.json: the roads with a node within R, clipped to 2 R; the ground the game has, every 20 m over 2.2 R either way (decimetres above the first)
public class Fix
{
    sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }
    [Test] public void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; string V(string n) => Environment.GetEnvironmentVariable(n); var ct = CancellationToken.None;
        var bundle = BundleSource.InDirectory(V("SCAN_DATA")); var osm = new OverpassSource(null, null) { Bundle = bundle }; var dem = new BundleDem(bundle, new NoTerrain()); var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c));
        foreach (var f in V("FIX").Split(';'))
        {
            var v = f.Split(','); double E = double.Parse(v[1]), N = double.Parse(v[2]), R = double.Parse(v[3]); var b = new Bounds25833(E - R, N - R, E + R, N + R); var t = osm.FetchRoads(b, ct); t.Wait(); var ways = new List<RoadWay>();
            foreach (var w in t.Result.Ways)
            {
                bool In(Utm33 p, double r) => math.abs(p.E - E) < r && math.abs(p.N - N) < r; int i0 = w.Nodes.FindIndex(p => In(p, R)); if (i0 < 0) continue; int i1 = w.Nodes.FindLastIndex(p => In(p, R));
                while (i0 > 0 && In(w.Nodes[i0 - 1], 2 * R)) i0--; while (i1 + 1 < w.Nodes.Count && In(w.Nodes[i1 + 1], 2 * R)) i1++; if (i1 <= i0) continue;
                var c = new RoadWay { Id = w.Id }; foreach (var kv in w.Tags) c.Tags[kv.Key] = kv.Value; c.Nodes.AddRange(w.Nodes.GetRange(i0, i1 - i0 + 1)); ways.Add(c);
            }
            double G = Math.Ceiling(2.2 * R / 20) * 20; int m = (int)(G / 10) + 1; double e0 = Math.Floor((E - G) / 20) * 20, n0 = Math.Floor((N - G) / 20) * 20; var keys = new List<TileKey>(); var seen = new HashSet<TileKey>();
            for (int i = 0; i < m; i++) for (int j = 0; j < m; j++) { var k = TileKey.At(TileKind.Coarse, new Utm33(e0 + i * 20, n0 + j * 20)); if (seen.Add(k)) keys.Add(k); }
            while (!ground.Ready(keys, ct)) Thread.Sleep(5);
            var s = new StringBuilder("{\"ways\":["); s.Append(string.Join(",", ways.Select(w => "{\"id\":" + w.Id + ",\"tags\":{" + string.Join(",", w.Tags.Select(kv => "\"" + kv.Key + "\":\"" + kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"")) + "},\"nodes\":[" + string.Join(",", w.Nodes.Select(p => $"[{p.E:0.00},{p.N:0.00}]")) + "]}")));
            s.Append($"],\"e0\":{e0:0},\"n0\":{n0:0},\"step\":20,\"side\":{m},\"dm\":["); var h = new int[m * m]; for (int j = 0; j < m; j++) for (int i = 0; i < m; i++) h[j * m + i] = (int)Math.Round(ground.HeightAt(new Utm33(e0 + i * 20, n0 + j * 20)) * 10); s.Append(string.Join(",", h)); s.Append("]}");
            File.WriteAllText(V("SCAN_OUT") + "." + v[0] + ".json", s.ToString()); Console.WriteLine($"{v[0]} {ways.Count} ways {m} x {m} {s.Length / 1024} KB");
        }
    }
}
