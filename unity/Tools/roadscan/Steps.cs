using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks;
using Rally.Core; using Rally.Geo; using Rally.Gameplay; using Rally.Roads; using Rally.World; using Unity.Mathematics;
public class TestAttribute : Attribute { }
// Steps in the drawn road (over 5 cm within 25 cm, beside the road's own slope), along the centre line and both lanes, on the middle tile of every region of the list: SCAN_LIST, SCAN_OUT, SCAN_DATA, SCAN_SHARD as Scan.cs.
public class Steps
{
    sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }
    [Test] public void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; string V(string n) => Environment.GetEnvironmentVariable(n);
        var list = File.ReadAllLines(V("SCAN_LIST")).Select(l => l.Split(' ')).Select(v => (i: int.Parse(v[0]), j: int.Parse(v[1]))).ToList(); var sh = V("SCAN_SHARD").Split('/').Select(int.Parse).ToArray(); var ct = CancellationToken.None;
        var bundle = BundleSource.InDirectory(V("SCAN_DATA")); var osm = new OverpassSource(null, null) { Bundle = bundle }; var dem = new BundleDem(bundle, new NoTerrain());
        using var o = new StreamWriter(V("SCAN_OUT") + ".txt"); var regions = new RoadRegions((b, c) => osm.FetchRoads(b, c)); var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c)); var tubes = new NeighbourTubes(); var wait = new object(); int done = 0; double km = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int q = 0; q < list.Count; q++)
        {
            if (q / 30 % sh[1] != sh[0]) continue; var r = new RegionKey(list[q].i, list[q].j);
            try
            {
                var region = regions.Region(new RoadRegions.Key(r.I, r.J), ct); region.Wait(); var data = region.Result; if (data == null || data.Ways.Count == 0) continue;
                List<RoadWay> context = null; SharedTubes shared = null; Drive(tubes.Steps(r, data, regions, ground, wait, (c, x) => { context = c; shared = x; }), wait);
                var under = RoadGraph.GroundTilesFor(r, data, context); for (int k = 0; !ground.Ready(under, ct); k++) { if (k > 6000) throw new Exception("ground"); Thread.Sleep(k < 50 ? 0 : 5); }
                ground.Hold(under); var graph = new RoadGraph(); var wet = new WaterProbe(null, ground.HeightAt); Drive(graph.EnsureNetworkSteps(r, () => data, ground.HeightAt, wet.Wet, context, shared), wait);
                var at0 = V("SCAN_AT")?.Split(',').Select(double.Parse).ToArray(); var key = TileKey.At(TileKind.Coarse, at0 != null ? new Utm33(at0[0], at0[1]) : new Utm33(r.Bounds.MinE + 3072, r.Bounds.MinN + 3072)); var lines = graph.SetTile(key, data, ground.HeightAt, null, wet.Wet); if (lines.Count == 0) continue;
                RibbonMesh.Probe = (nv, vert, ni, idx) => km += Walk(o, lines, key, nv, vert, ni, idx); RibbonMesh.Build(lines, key.Origin, key.Bounds, null, null, p => ground.HeightAt(p));
                done++; if (done % 25 == 0) { Console.WriteLine($"{V("SCAN_SHARD")}: {done} tiles, {sw.Elapsed.TotalSeconds / done:0.00} s each"); o.Flush(); }
            }
            catch (Exception e) { o.WriteLine($"REGION {r.I} {r.J} FAILED {(e is AggregateException a ? a.InnerException : e).ToString().Replace('\n', '|')}"); }
        }
        o.WriteLine($"KM {km:0}"); Console.WriteLine($"{V("SCAN_SHARD")}: {done} tiles in {sw.Elapsed.TotalMinutes:0.0} min");
    }
    static double Walk(StreamWriter o, List<RoadPolyline> lines, TileKey key, int nv, Func<int, (float3 p, float jn, float tag)> vert, int ni, Func<int, int> idx)
    {
        var org = new double2(key.Origin.E, key.Origin.N); const float C = 8; var cells = new Dictionary<(int, int), List<int>>();
        for (int t = 0; t + 2 < ni; t += 3)
        {
            var a = vert(idx(t)); var b = vert(idx(t + 1)); var c = vert(idx(t + 2)); if (a.tag >= 90 || a.p.Equals(b.p) || b.p.Equals(c.p)) continue;
            float2 lo = math.min(a.p.xz, math.min(b.p.xz, c.p.xz)), hi = math.max(a.p.xz, math.max(b.p.xz, c.p.xz));
            for (int x = (int)math.floor(lo.x / C); x <= (int)math.floor(hi.x / C); x++) for (int y = (int)math.floor(lo.y / C); y <= (int)math.floor(hi.y / C); y++) { if (!cells.TryGetValue((x, y), out var l)) cells[(x, y)] = l = new List<int>(); l.Add(t); }
        }
        var dump = Environment.GetEnvironmentVariable("DUMP")?.Split(',').Select(double.Parse).ToArray();
        if (dump != null)
        {
            var seen = new HashSet<int>(); var c0 = new float2((float)(dump[0] - org.x), (float)(dump[1] - org.y));
            for (int t = 0; t + 2 < ni; t += 3) { var a = vert(idx(t)); var b = vert(idx(t + 1)); var c = vert(idx(t + 2)); if (math.distance(a.p.xz, c0) < dump[2] || math.distance(b.p.xz, c0) < dump[2] || math.distance(c.p.xz, c0) < dump[2]) o.WriteLine($"TRI {(a.jn < 0 ? "junction" : "ribbon")} {a.tag:0.0} {a.p.x - c0.x:0.0},{a.p.z - c0.y:0.0},{a.p.y:0.00} {b.p.x - c0.x:0.0},{b.p.z - c0.y:0.0},{b.p.y:0.00} {c.p.x - c0.x:0.0},{c.p.z - c0.y:0.0},{c.p.y:0.00}"); }
        }
        // The topmost drawn surface within 1.2 m of y: its height, and whether a junction polygon.
        (float h, bool jn, float tag) Top(float2 p, float y)
        {
            float best = float.NaN; bool jn = false; float tag = 0; if (!cells.TryGetValue(((int)math.floor(p.x / C), (int)math.floor(p.y / C)), out var l)) return (best, jn, tag);
            foreach (int t in l)
            {
                var a = vert(idx(t)); var b = vert(idx(t + 1)); var c = vert(idx(t + 2)); float2 u = b.p.xz - a.p.xz, v = c.p.xz - a.p.xz, w = p - a.p.xz; float d = u.x * v.y - u.y * v.x; if (math.abs(d) < 1e-7f) continue;
                float g = (w.x * v.y - w.y * v.x) / d, h = (u.x * w.y - u.y * w.x) / d; if (g < -1e-4f || h < -1e-4f || g + h > 1.0001f) continue; float z = a.p.y + g * (b.p.y - a.p.y) + h * (c.p.y - a.p.y);
                if (math.abs(z - y) < 1.2f && !(z <= best)) { best = z; jn = a.jn < 0; tag = a.tag; }
            }
            return (best, jn, tag);
        }
        double km = 0; var own = key.Bounds;
        foreach (var L in lines)
        {
            var s = L.Samples; if (s.Count < 2) continue; int rank = (int)RoadLaws.RankOf(L.Tags);
            foreach (float side in new[] { 0f, -0.5f, 0.5f })
            {
                float last = float.NaN; bool lj = false; float lt = 0, quiet = -9; float at = 0;
                for (int i = 0; i + 1 < s.Count; i++)
                {
                    double2 a = s[i].P - org, d = s[i + 1].P - s[i].P; float len = (float)math.length(d); if (len < 1e-3f || s[i].Tunnel) { last = float.NaN; at += len; continue; } var n = new double2(-d.y, d.x) / len * (side * L.Lanes.Half); int m = math.max(1, (int)math.ceil(len / 0.25f));
                    for (int k = 0; k < m; k++)
                    {
                        float f = k / (float)m; var p = a + d * f + n; if (p.x < 0 || p.y < 0 || p.x >= own.MaxE - own.MinE || p.y >= own.MaxN - own.MinN) { last = float.NaN; continue; }
                        float y = math.lerp(s[i].RoadY, s[i + 1].RoadY, f), slope = (s[i + 1].RoadY - s[i].RoadY) / len; var (h, jn, tag) = Top((float2)p, y + 0.1f); if (side == 0) km += len / m / 1000;
                        float step = h - last - slope * len / m, pos = at + len * f;
                        if (!float.IsNaN(h) && !float.IsNaN(last) && math.abs(step) > 0.05f && pos - quiet > 3) { quiet = pos;
                            // An edge or a steep ramp: halve the 25 cm until 1 cm is left, always the half with the greater change.
                            double2 pa = p - d / m, pb = p; float ha = last, hb = h; for (int z = 0; z < 5; z++) { var pm = (pa + pb) / 2; float hm = Top((float2)pm, y + 0.1f).h; if (float.IsNaN(hm)) break; if (math.abs(hm - ha) > math.abs(hb - hm)) { pb = pm; hb = hm; } else { pa = pm; ha = hm; } }
                            o.WriteLine($"{(math.abs(hb - ha) > 0.04f ? "Step" : "Ramp")} {(RoadLaws.Rank)rank} {(s[i].Bridge ? "Bridge" : "Plain")} {L.Id} {side:0.0} {org.x + p.x:0.0} {org.y + p.y:0.0} {step:0.000} {Name(lj, lt)}->{Name(jn, tag)} {pos:0.0}"); }
                        last = h; lj = jn; lt = tag;
                    }
                    at += len;
                }
            }
        }
        return km;
    }
    static string Name(bool jn, float tag) => !jn ? "ribbon" : tag == 1 ? "crossing" : tag == 2 ? "mouth" : tag == 7 ? "union" : tag == 8 ? "overlay" : tag == 9 ? "area" : "junction" + tag;
    static void Drive(IEnumerator e, object wait) { int idle = 0; while (e.MoveNext()) { if (e.Current == wait) { if (++idle > 20000) throw new Exception("waiting for data"); Thread.Sleep(1); } } }
}
