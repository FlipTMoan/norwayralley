using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTubeNets FILE</c>: the road network of every region listed (I J a line), built from the bundle as the game does it, and every tube's floor in it written down, so that two runs can be
    /// compared: this code with another, one order of loading with another (<c>-previewTubeOrder SEED</c> shuffles the regions). nets.txt: "tube" a piece of a tube way in a region with all its heights,
    /// "mouth" a portal with the heights inside and on each road outside, 40 m each way, "time" the region's own work. Each tube with its shape too (<see cref="Shape"/>): heights alone did not show that tunnels over a border had lost their registered width (2026-12-25). A run that was stopped goes on. Nothing is asked from outside this machine.
    /// </summary>
    public static partial class PreviewShots
    {
        static string netsFile; static int netsOrder;

        static IEnumerator TubeNets()
        {
            T Of<T>(string field) => (T)typeof(GameController).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var regions = Of<RoadRegions>("roadRegions"); var dem = new BundleDem(Of<BundleSource>("bundle"), new NoDem()); var iv = CultureInfo.InvariantCulture;
            var ground = new RoadGround((b, cell, ct) => dem.Fetch(b, cell, ct));
            var list = new List<RegionKey>(); foreach (var line in File.ReadAllLines(netsFile)) { var f = line.Split(' '); list.Add(new RegionKey(int.Parse(f[0]), int.Parse(f[1]))); }
            if (netsOrder != 0) { var rnd = new System.Random(netsOrder); for (int i = list.Count - 1; i > 0; i--) { int k = rnd.Next(i + 1); (list[i], list[k]) = (list[k], list[i]); } }
            int done = 0, none = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
            // A run that was stopped goes on where it was: what stands after the last region's "end" is dropped, the regions before it are not built again.
            var file = Path.Combine(outDir, "nets.txt"); var kept = File.Exists(file) ? new List<string>(File.ReadAllLines(file)) : new List<string>();
            int upTo = kept.FindLastIndex(l => l.StartsWith("end ")) + 1; kept.RemoveRange(upTo, kept.Count - upTo); File.WriteAllLines(file, kept);
            var before = new HashSet<string>(); foreach (var l in kept) if (l.StartsWith("end ")) before.Add(l.Substring(4));
            done = list.RemoveAll(r => before.Contains($"{r.I} {r.J}")); int all = done + list.Count; if (done > 0) RallyLog.Info($"nets: {done} regions there from before");
            using var o = new StreamWriter(file, true);
            foreach (var r in list)
            {
                RoadNetwork net = null;
                for (var build = BorderNet(r, regions, ground, n => net = n); build.MoveNext();) yield return build.Current;
                if (++done % 25 == 0) RallyLog.Info($"nets: {done} of {all} regions, {none} not built, {clock.Elapsed.TotalSeconds:0} s");
                if (net == null) { none++; o.WriteLine($"none {r.I} {r.J}\nend {r.I} {r.J}"); o.Flush(); continue; }
                o.WriteLine(FormattableString.Invariant($"time {r.I} {r.J} {net.PhaseMs[0]:0} {net.Steps} {net.WorstStepMs:0.0}"));
                string Y(double y) => y.ToString("0.00", iv);
                var at = new Dictionary<long, List<(NetPiece pc, int i)>>();
                foreach (var pc in net.Pieces) if (pc.Tunnel != TunnelKind.Tube && pc.Heights != null && pc.Nodes != null) foreach (var (node, sample) in pc.Nodes) { if (!at.TryGetValue(node, out var l)) at[node] = l = new List<(NetPiece, int)>(2); l.Add((pc, sample)); }
                // Up to 40 m along a piece from sample i in one direction: metres:height.
                string Along(NetPiece pc, int i, int step)
                {
                    var s = new System.Text.StringBuilder(); double d = 0;
                    for (int k = i; k >= 0 && k < pc.Points.Count && d <= 40; k += step) { s.Append(s.Length > 0 ? " " : "").Append(d.ToString("0.0", iv)).Append(':').Append(Y(pc.Heights[k])); int n = k + step; if (n >= 0 && n < pc.Points.Count) d += math.distance(pc.Points[k], pc.Points[n]); }
                    return s.ToString();
                }
                foreach (var pc in net.Pieces)
                {
                    if (pc.Tunnel != TunnelKind.Tube || pc.Heights == null) continue;
                    int last = pc.Points.Count - 1; var a = pc.Points[0]; var b = pc.Points[last]; string tag = Shape(pc), kind = pc.Raw?.Tag("highway") ?? "-", name = (pc.Raw?.Tag("name") ?? "-").Replace(' ', '_');
                    o.WriteLine(FormattableString.Invariant($"tube {r.I} {r.J} {pc.Way} {a.x:0.00} {a.y:0.00} {b.x:0.00} {b.y:0.00} {(pc.StartsWayEnd ? 1 : 0)}{(pc.EndsWayEnd ? 1 : 0)}{(pc.JointStart ? 1 : 0)}{(pc.JointEnd ? 1 : 0)} {pc.OpenStart} {pc.OpenEnd} {pc.RawLength:0.0} {tag} {kind} {name} | ") + string.Join(" ", Array.ConvertAll(pc.Heights, y => Y(y))));
                    for (int e = 0; e < 2; e++)
                    {
                        if (!(e == 0 ? pc.StartsWayEnd && !pc.JointStart : pc.EndsWayEnd && !pc.JointEnd)) continue;
                        int i = e == 0 ? 0 : last; long node = RoadGraph.NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1]); var s = new System.Text.StringBuilder(); s.Append("in ").Append(Along(pc, i, e == 0 ? 1 : -1));
                        if (at.TryGetValue(node, out var roads)) foreach (var (q, k) in roads) { if (k + 1 < q.Points.Count) s.Append(" out ").Append(q.Way).Append(' ').Append(Along(q, k, 1)); if (k > 0) s.Append(" out ").Append(q.Way).Append(' ').Append(Along(q, k, -1)); }
                        o.WriteLine(FormattableString.Invariant($"mouth {r.I} {r.J} {pc.Way} {pc.Points[i].x:0.00} {pc.Points[i].y:0.00} {(e == 0 ? pc.OpenStart : pc.OpenEnd)} {kind} {name} | ") + s);
                    }
                }
                o.WriteLine($"end {r.I} {r.J}"); o.Flush();
            }
            RallyLog.Info($"nets: {done} of {all} regions, {none} not built, {clock.Elapsed.TotalSeconds:0} s; done");
            ground.Dispose();
        }

        /// <summary>What the tube of a piece looks like, beside its height: the registered width and roof, the road's half width, the wall's and the crown it is drawn with, where the tube begins, its name.</summary>
        static string Shape(NetPiece pc)
        {
            var w = pc.Raw; if (w == null || ProfileGrader.LaneSpecFor(w.Tags) is not { } spec) return "-";
            float paved = 2f * spec.Half; var tube = TubeTags.ShapeOf(w.Tags, ref paved);
            return FormattableString.Invariant($"{w.Tag(TubeTags.ShapeTag) ?? "-"},{pc.Spec.Half:0.00},{RoadConstants.TunnelHalf(spec.Half, tube):0.00},{RoadConstants.TunnelCrown(spec.Half, tube):0.00},{w.Tag(TubeTags.MouthTag) ?? "-"},{(w.Tag(TubeTags.NameTag) ?? "-").Replace(' ', '_')}");
        }
    }
}
