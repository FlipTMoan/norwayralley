using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTubeBorders FILE</c>: do two road regions work out the same height, width and shape for a tunnel that crosses the border between them? (2026-12-24, Vallaviktunnelen on Rv 13: a 4 m step on
    /// N 6733824.) FILE lists the crossings (way, E, N, region I J, region I J, ...; a scan of the bundle's tunnel ways); both regions' networks are built from the bundle as the game does it, no
    /// pictures. borders.txt: every crossing with both heights and shapes, sorted by the difference in height. The ground comes from this machine only: a tile the bundle lacks is reported, never asked for.
    /// </summary>
    public static partial class PreviewShots
    {
        static string borderFile; static bool borderTrace; static IEnumerator borderRun; static readonly NeighbourTubes borderTubes = new NeighbourTubes();

        sealed class NoDem : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }

        /// <summary>One tick of the run; true when it is done.</summary>
        static bool BordersTick()
        {
            borderRun ??= netsFile != null ? TubeNets() : Borders();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 200) if (!borderRun.MoveNext()) return true; else if (borderRun.Current != null) return false;   // (something to wait for)
            return false;
        }

        static IEnumerator Borders()
        {
            T Of<T>(string field) => (T)typeof(GameController).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var regions = Of<RoadRegions>("roadRegions"); var dem = new BundleDem(Of<BundleSource>("bundle"), new NoDem());
            var ground = new RoadGround((b, cell, ct) => dem.Fetch(b, cell, ct));
            var pairs = new List<(RegionKey a, RegionKey b, List<(long way, double2 p, string rest)> at)>();
            foreach (var line in File.ReadAllLines(borderFile))
            {
                var f = line.Split(' '); var iv = System.Globalization.CultureInfo.InvariantCulture;
                var a = new RegionKey(int.Parse(f[3]), int.Parse(f[4])); var b = new RegionKey(int.Parse(f[5]), int.Parse(f[6])); if (b.CompareTo(a) < 0) (a, b) = (b, a);
                int k = pairs.FindIndex(x => x.a.Equals(a) && x.b.Equals(b)); if (k < 0) { k = pairs.Count; pairs.Add((a, b, new List<(long, double2, string)>())); }
                pairs[k].at.Add((long.Parse(f[0]), new double2(double.Parse(f[1], iv), double.Parse(f[2], iv)), string.Join(" ", f, 7, f.Length - 7)));
            }
            pairs.Sort((x, y) => { int c = x.a.CompareTo(y.a); return c != 0 ? c : x.b.CompareTo(y.b); });
            var nets = new Dictionary<RegionKey, RoadNetwork>(); var order = new Queue<RegionKey>(); var rows = new List<(double d, string s)>(); var steep = new SortedDictionary<string, (double g, string s)>(); int done = 0, missing = 0, other = 0;
            foreach (var (a, b, at) in pairs)
            {
                foreach (var r in new[] { a, b })
                {
                    if (nets.ContainsKey(r)) continue;
                    RoadNetwork net = null;
                    for (var build = BorderNet(r, regions, ground, n => net = n); build.MoveNext();) yield return build.Current;
                    if (net != null) Steep(net, steep);
                    nets[r] = net; order.Enqueue(r); if (order.Count > 24) nets.Remove(order.Dequeue());
                }
                foreach (var (way, p, rest) in at)
                {
                    double ya = BorderHeight(nets[a], way, p), yb = BorderHeight(nets[b], way, p), d = math.abs(ya - yb); if (double.IsNaN(d)) missing++;
                    string sa = BorderShape(nets[a], way), sb = BorderShape(nets[b], way); if (sa != sb && !double.IsNaN(d)) other++;
                    rows.Add((double.IsNaN(d) ? -1 : d, FormattableString.Invariant($"{d:0.00} {LL(p)} {ya:0.00} {yb:0.00} {way} {a} {b} {p.x:0.0} {p.y:0.0} {sa} {(sa == sb ? "=" : sb)} {rest}")));
                }
                if (++done % 10 == 0) RallyLog.Info($"borders: {done} of {pairs.Count} pairs, {rows.FindAll(x => x.d > 0.1).Count} crossings over 10 cm");
            }
            rows.Sort((x, y) => y.d.CompareTo(x.d));
            int Over(double m) => rows.FindAll(x => x.d > m).Count;
            var text = $"borders: {rows.Count} crossings, {missing} not built, over 2 cm {Over(0.02)}, over 10 cm {Over(0.1)}, over 1 m {Over(1)}, another width or shape {other}\n# apart latlon height_a height_b way region_a region_b E N shape_a shape_b net_m regions bridge kind name\n" + string.Join("\n", rows.ConvertAll(x => x.s)) + "\n";
            File.WriteAllText(Path.Combine(outDir, "borders.txt"), text);
            var list = new List<(double g, string s)>(steep.Values); list.Sort((x, y) => y.g.CompareTo(x.g));
            File.WriteAllText(Path.Combine(outDir, "steep.txt"), $"steep: {list.Count} pieces of tubes over 15 %\n" + string.Join("\n", list.ConvertAll(x => x.s)) + "\n");
            ground.Dispose();
        }

        /// <summary>steep.txt: every piece of a tube over 15 % in the networks built (each place once), 1.5 m long and more.</summary>
        static void Steep(RoadNetwork net, SortedDictionary<string, (double g, string s)> into)
        {
            foreach (var pc in net.Pieces)
            {
                if (pc.Tunnel != TunnelKind.Tube || pc.Heights == null) continue;
                for (int i = pc.OpenStart; i + 1 < pc.Points.Count - pc.OpenEnd; i++)
                {
                    double len = math.distance(pc.Points[i], pc.Points[i + 1]), g = math.abs(pc.Heights[i + 1] - pc.Heights[i]) / math.max(len, 1e-3); if (len < 1.5 || g <= 0.15) continue;
                    into[FormattableString.Invariant($"{pc.Way} {pc.Points[i].x:0} {pc.Points[i].y:0}")] = (g, FormattableString.Invariant($"{g * 100:0} % {LL(pc.Points[i])} {pc.Heights[i]:0.0} {pc.Heights[i + 1]:0.0} in {len:0.0} m way {pc.Way} {pc.Raw?.Tag("highway")} {(pc.Raw?.Tag("name") ?? "-").Replace(' ', '_')}"));
                }
            }
        }

        static string BorderShape(RoadNetwork net, long way) => net?.Pieces.Find(pc => pc.Way == way) is { } pc ? Shape(pc) : "-";

        static double BorderHeight(RoadNetwork net, long way, double2 p)
        {
            double best = 2, y = double.NaN; if (net == null) return y;
            foreach (var pc in net.Pieces)
                if (pc.Way == way && pc.Heights != null)
                    foreach (int i in new[] { 0, pc.Points.Count - 1 }) { double d = math.distance(pc.Points[i], p); if (d < best) { best = d; y = pc.Heights[i]; } }
            return y;
        }

        /// <summary>A region's network as GameController builds it: its answer, the regions its tubes go on into, the ground, the steps.</summary>
        static IEnumerator BorderNet(RegionKey r, RoadRegions regions, RoadGround ground, Action<RoadNetwork> got)
        {
            var wait = new object(); var t = regions.Region(new RoadRegions.Key(r.I, r.J), CancellationToken.None);
            while (!t.IsCompleted) yield return wait;
            var data = t.Status == TaskStatus.RanToCompletion ? t.Result : null; if (data == null) { RallyLog.Info($"borders: {r} no answer"); yield break; }
            List<RoadWay> context = null; SharedTubes shared = null; var sw = System.Diagnostics.Stopwatch.StartNew();
            for (var around = borderTubes.Steps(r, data, regions, ground, wait, (c, s) => { context = c; shared = s; }); around.MoveNext();)
            {
                if (sw.ElapsedMilliseconds > 60000) { RallyLog.Info($"borders: {r} a neighbour's ground not on this machine"); yield break; }
                yield return around.Current;
            }
            var tiles = RoadGraph.GroundTilesFor(r, data, context); sw.Restart();
            while (!ground.Ready(tiles, CancellationToken.None))
            {
                if (sw.ElapsedMilliseconds > 30000) { RallyLog.Info($"borders: {r} ground not on this machine"); yield break; }
                yield return wait;
            }
            ground.Hold(tiles);
            var sea = new WaterProbe(null, ground.HeightAt);
            var told = new StringBuilder(); if (borderTrace) Tunnels.Trace = x => told.Append(x).Append('\n');
            for (var build = RoadNetwork.BuildSteps(r, data, ground.HeightAt, sea.Wet, got, 4, context, shared); build.MoveNext();) yield return null;
            Tunnels.Trace = null; if (borderTrace) File.WriteAllText(Path.Combine(outDir, $"trace_{r.I}_{r.J}.txt"), told.ToString());
            ground.Release(tiles);
        }
    }
}
