using System; using System.Collections; using System.Collections.Generic; using System.Globalization; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks;
using Rally.Core; using Rally.Geo; using Rally.Gameplay; using Rally.Roads; using Rally.World; using Unity.Mathematics;
public class TestAttribute : Attribute { }
public class Scan
{
    sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }
    // The scan: SCAN_OUT (prefix), SCAN_DATA, SCAN_LIST (file: "I J" a line), SCAN_SHARD i/n
    [Test] public void Run()
    {
        CultureInfo.CurrentCulture = CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture; string V(string n) => Environment.GetEnvironmentVariable(n);
        var list = File.ReadAllLines(V("SCAN_LIST")).Select(l => l.Split(' ')).Select(v => (i: int.Parse(v[0]), j: int.Parse(v[1]))).ToList(); var sh = V("SCAN_SHARD").Split('/').Select(int.Parse).ToArray();
        if (V("SCAN_LOG") != null) RallyLog.Written += Console.WriteLine; var bundle = BundleSource.InDirectory(V("SCAN_DATA")); var osm = new OverpassSource(null, null) { Bundle = bundle }; var dem = new BundleDem(bundle, new NoTerrain()); var ct = CancellationToken.None;
        using var o = new StreamWriter(V("SCAN_OUT") + ".txt"); using var prof = new BinaryWriter(File.Create(V("SCAN_OUT") + ".bin")); using var cuts = new StreamWriter(V("SCAN_OUT") + ".cuts");
        var regions = new RoadRegions((b, c) => osm.FetchRoads(b, c)); var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c)); var tubes = new NeighbourTubes(); var wait = new object(); int done = 0; var sw = System.Diagnostics.Stopwatch.StartNew();
        var km = new double[5]; var deckKm = 0.0; var rk = new double[8]; var tubeKm = 0.0;
        for (int q = 0; q < list.Count; q++)
        {
            if (q / 30 % sh[1] != sh[0]) continue; var r = new RegionKey(list[q].i, list[q].j);
            try
            {
                var region = regions.Region(new RoadRegions.Key(r.I, r.J), ct); region.Wait(); var data = region.Result; if (data == null) { o.WriteLine($"REGION {r.I} {r.J} no data"); continue; }
                if (data.Ways.Count == 0) continue;
                List<RoadWay> context = null; SharedTubes shared = null; Drive(tubes.Steps(r, data, regions, ground, wait, (c, x) => { context = c; shared = x; }), wait);
                var under = RoadGraph.GroundTilesFor(r, data, context); for (int k = 0; !ground.Ready(under, ct); k++) { if (k > 6000) throw new Exception("ground"); Thread.Sleep(k < 50 ? 0 : 5); }
                ground.Hold(under); RoadNetwork net = null; List<RoadLaws.Fault> faults = null; int miss = ground.MissingReads;
                try { Drive(RoadNetwork.BuildSteps(r, data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, x => net = x, 1e9, context, shared), wait); if (net != null) faults = RoadLaws.Check(net.Pieces, p => ground.HeightAt(new Utm33(p.x, p.y))); } finally { ground.Release(under); }
                if (net == null) { o.WriteLine($"REGION {r.I} {r.J} no network"); continue; }
                if (ground.MissingReads > miss) o.WriteLine($"REGION {r.I} {r.J} read {ground.MissingReads - miss} heights without ground");
                foreach (var p in net.Pieces)
                {
                    int rank = (int)RoadLaws.RankOf(p.Raw.Tags); double len = Math.Abs(p.S[p.S.Length - 1] - p.S[0]) / 1000; km[rank] += len; if (p.Tunnel != TunnelKind.None) tubeKm += len; else if (Bridges.IsBridgeTag(p.Raw.Tags)) deckKm += len;
                    if (!p.StartsWayEnd) cuts.WriteLine($"{p.Way} {p.S[0]:0.0} {p.Heights[0]:0.000} {rank} {p.Points[0].x:0} {p.Points[0].y:0}"); if (!p.EndsWayEnd) cuts.WriteLine($"{p.Way} {p.S[p.S.Length - 1]:0.0} {p.Heights[p.Heights.Length - 1]:0.000} {rank} {p.Points[p.Points.Count - 1].x:0} {p.Points[p.Points.Count - 1].y:0}");
                    if ((rank == 2 || rank == 3) && V("SCAN_ALL") == null) continue; prof.Write(p.Way); prof.Write((byte)rank); prof.Write((byte)(p.Tunnel != TunnelKind.None ? 1 : 0)); int n = p.Points.Count; prof.Write(n);
                    for (int i = 0; i < n; i++) { prof.Write((float)(p.Points[i].x - 500000)); prof.Write((float)(p.Points[i].y - 7000000)); prof.Write((float)p.Heights[i]); prof.Write((byte)((p.Bridge != null && p.Bridge[i] ? 1 : 0) | (p.Covered != null && p.Covered[i] ? 2 : 0))); }
                }
                Railings(net, o, rk);
                foreach (var f in faults) o.WriteLine($"{f.Law} {f.Rank} {f.Place} {f.Way} {f.Other} {f.At.x:0.0} {f.At.y:0.0} {f.Value:0.0000} {f.Limit} {f.Length:0} {f.Ground:0.000}");
                done++; if (done % 25 == 0) { Console.WriteLine($"{V("SCAN_SHARD")}: {done} regions, {sw.Elapsed.TotalSeconds / done:0.00} s each, {GC.GetTotalMemory(false) >> 20} MB"); o.Flush(); }
            }
            catch (Exception e) { o.WriteLine($"REGION {r.I} {r.J} FAILED {(e is AggregateException a ? a.InnerException : e).ToString().Replace('\n', '|')}"); }
        }
        o.WriteLine($"RAILS doubleOld {rk[0]:0} doubleNew {rk[1]:0} railOld {rk[2]:0} railNew {rk[3]:0} gravelShoulderDeck {rk[4]:0} kerbedDeck {rk[5]:0} blocked {rk[6]:0} onDeck {rk[7]:0}");
        o.WriteLine($"KM {km[0]:0} {km[1]:0} {km[2]:0} {km[3]:0} {km[4]:0} decks {deckKm:0} tubes {tubeKm:0}"); Console.WriteLine($"{V("SCAN_SHARD")}: {done} regions in {sw.Elapsed.TotalMinutes:0.0} min");
    }
    // Railings (metres): two rails of different ways within 1 m of each other at about one height, by the old rule (each deck its own at both edges) and by DeckRails; paved decks with a gravel shoulder before the deck flag.
    static void Railings(RoadNetwork net, StreamWriter o, double[] sum)
    {
        var lines = new List<RoadPolyline>(); double2 at = default; bool any = false;
        foreach (var p in net.Pieces)
        {
            var l = new RoadPolyline { Id = p.Way, Lanes = p.Spec, Paved = ProfileGrader.IsPaved(p.Raw.Tags), Tags = p.Raw.Tags, Samples = new List<RoadSample>() }; int n = p.Points.Count;
            for (int i = 0; i < n; i++) l.Samples.Add(new RoadSample { P = p.Points[i], RoadY = (float)p.Heights[i], S = p.S[i], Bridge = p.Bridge != null && p.Bridge[i], Covered = p.Covered != null && p.Covered[i], Tunnel = p.Tunnel == TunnelKind.Tube, WayEnd = i == 0 && p.StartsWayEnd || i == n - 1 && p.EndsWayEnd });
            if (!any) { at = p.Points[0]; any = true; } lines.Add(l);
        }
        if (!any) return; var rails = new DeckRails(lines, at); List<DeckRails.Piece> now = new List<DeckRails.Piece>(), old = new List<DeckRails.Piece>();
        for (int li = 0; li < lines.Count; li++)
        {
            var s = lines[li].Samples; if (s.Count < 2) continue; float W = RoadConstants.DeckHalf(lines[li].Lanes.Half);
            foreach (var sp in BridgeMesh.Spans(s))
            {
                bool Open(int i) => i != 0 && i != s.Count - 1 || s[i].WayEnd && !lines.Exists(m => m != lines[li] && m.Samples.Count > 1 && (m.Samples[0].Bridge && m.Samples[1].Bridge && math.distance(m.Samples[0].P, s[i].P) < 0.5 || m.Samples[m.Samples.Count - 1].Bridge && m.Samples[m.Samples.Count - 2].Bridge && math.distance(m.Samples[m.Samples.Count - 1].P, s[i].P) < 0.5));
                foreach (var r in rails.Of(li, sp, Open(sp.I0), Open(sp.I1))) if (r.Drawn) { now.Add(r); if (r.OnDeck && !r.Shared) old.Add(r); }
                // the old rule where two decks lie side by side: a rail at its own edge unless 0.3 m inside the other's band
                foreach (var r in rails.Of(li, sp, false, false)) if (r.Shared) { var c = r; float2 mid = (r.A + r.B) / 2; float w = W - 0.12f; int k = 0; float bd = float.MaxValue; for (int i = sp.I0; i < sp.I1; i++) { float d = math.distance(((float2)(s[i].P - at) + (float2)(s[i + 1].P - at)) / 2, mid); if (d < bd) { bd = d; k = i; } }
                    c.A = (float2)(s[k].P - at) + r.Na * w; c.B = (float2)(s[k + 1].P - at) + r.Nb * w; float gap = 2 * (math.distance((float2)(s[k].P - at), r.A) - W); if (gap > -0.3f - 0.24f) old.Add(c); }
                if (lines[li].Paved) { double m = s[sp.I1].S - s[sp.I0].S; if (RoadMarkings.IsTownStreet(lines[li].Tags)) sum[5] += m; else sum[4] += m; }
            }
        }
        rails.Free();
        double Double(List<DeckRails.Piece> l, string name)
        {
            double m = 0; var cells = new Dictionary<(int, int), List<int>>(); for (int i = 0; i < l.Count; i++) { var c = (l[i].A + l[i].B) / 2; var key = ((int)math.floor(c.x / 10), (int)math.floor(c.y / 10)); if (!cells.TryGetValue(key, out var q)) cells[key] = q = new List<int>(); q.Add(i); }
            for (int i = 0; i < l.Count; i++)
            {
                var a = l[i]; float2 c = (a.A + a.B) / 2, d = math.normalizesafe(a.B - a.A); bool hit = false;
                for (int x = -1; x <= 1 && !hit; x++) for (int y = -1; y <= 1 && !hit; y++) if (cells.TryGetValue(((int)math.floor(c.x / 10) + x, (int)math.floor(c.y / 10) + y), out var q)) foreach (int j in q)
                {
                    var b = l[j]; if (lines[b.Line].Id == lines[a.Line].Id) continue; float2 ab = b.B - b.A; float t = math.dot(c - b.A, ab) / math.max(1e-6f, math.lengthsq(ab)); if (t < 0 || t > 1) continue;
                    if (math.distance(c, b.A + ab * t) < 1 && math.abs(math.dot(d, math.normalizesafe(ab))) > 0.96f && math.abs((a.Ya + a.Yb) / 2 - math.lerp(b.Ya, b.Yb, t)) < 1) { hit = true; if (name != null) o.WriteLine($"# {name} {lines[a.Line].Id} {lines[b.Line].Id} {at.x + c.x:0.0} {at.y + c.y:0.0} deck {a.OnDeck} {b.OnDeck}"); break; }
                }
                if (hit) m += math.distance(a.A, a.B);
            }
            return m / 2;
        }
        // A solid railing across another road's centre line at its height: the road is blocked.
        foreach (var r in now)
        {
            if (math.min(r.Ha, r.Hb) <= 0.9f) continue; bool hit = false;
            for (int li = 0; li < lines.Count && !hit; li++)
            {
                var m = lines[li].Samples; if (li == r.Line || m.Count < 2 || lines[li].Lanes.Half < 1) continue;
                for (int i = 0; i + 1 < m.Count && !hit; i++)
                {
                    float2 a = (float2)(m[i].P - at), v = (float2)(m[i + 1].P - at) - a; if (m[i].Tunnel || math.distancesq(a, r.A) > 900) continue;
                    float2 u = r.B - r.A, w = a - r.A; float den = u.x * v.y - u.y * v.x; if (math.abs(den) < 1e-6f) continue;
                    float t = (w.x * v.y - w.y * v.x) / den, q = (w.x * u.y - w.y * u.x) / den; if (t < 0 || t > 1 || q < 0 || q > 1) continue;
                    if (math.abs(math.lerp(m[i].RoadY, m[i + 1].RoadY, q) - math.lerp(r.Ya, r.Yb, t)) > 2) continue;
                    hit = true; sum[6] += 1; if (r.OnDeck) sum[7] += 1; o.WriteLine($"# BLOCK {lines[r.Line].Id} {lines[li].Id} {at.x + a.x:0.0} {at.y + a.y:0.0} deck {r.OnDeck} shared {r.Shared} road over the deck top {math.lerp(m[i].RoadY, m[i + 1].RoadY, q) - math.lerp(r.Ya, r.Yb, t):0.00}");
                }
            }
        }
        sum[0] += Double(old, null); sum[1] += Double(now, "DOUBLE"); foreach (var r in old) sum[2] += math.distance(r.A, r.B); foreach (var r in now) sum[3] += math.distance(r.A, r.B);
    }
    static void Drive(IEnumerator e, object wait) { int idle = 0; while (e.MoveNext()) { if (e.Current == wait) { if (++idle > 20000) throw new Exception("waiting for data"); Thread.Sleep(1); } } }
}
