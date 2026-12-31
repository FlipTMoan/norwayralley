using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// A tunnel that crosses the border between two road regions has one floor there (2026-12-24, Vallaviktunnelen on Rv 13, 60.48923, 6.82294: 4 m up in 5 m of road on N 6733824). Each region
    /// works the whole tube network out for the pieces it draws; the height a bridge pins the portal to was known to the region with the bridge only.
    /// </summary>
    public class TubeBorderTests
    {
        const double E = 3000; static readonly double Border = RegionKey.Size;   // regions (0,0) and (0,1)
        static readonly RegionKey South = new RegionKey(0, 0), North = new RegionKey(0, 1);

        /// <summary>A valley the bridge spans, its banks at 40 m, a cliff to 62 m where the tunnel starts at N 5000, a 300 m mountain over the border, out again at N 7500.</summary>
        static float Ground(Utm33 p)
        {
            (double n, double h)[] line = { (0, 40), (4600, 40), (4650, 15), (4900, 15), (4950, 40), (4980, 42), (5000, 62), (5400, 300), (7100, 300), (7500, 60), (9000, 60), (99999, 60) };
            for (int i = 0; i + 1 < line.Length; i++) if (p.N < line[i + 1].n) return (float)math.lerp(line[i].h, line[i + 1].h, math.saturate((p.N - line[i].n) / (line[i + 1].n - line[i].n)));
            return 60f;
        }

        static RoadWay Way(long id, double n0, double n1, string key = null)
        {
            var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk"; if (key != null) { w.Tags[key] = "yes"; w.Tags["layer"] = key == "tunnel" ? "-1" : "1"; }
            int k = math.max(1, (int)math.round((n1 - n0) / 50)); for (int i = 0; i <= k; i++) w.Nodes.Add(new Utm33(E, math.lerp(n0, n1, i / (double)k)));
            return w;
        }

        /// <summary>As the bundle answers: every way with a node in the region.</summary>
        static Task<RoadGraphData> Answer(Bounds25833 b, CancellationToken ct)
        {
            var d = new RoadGraphData();
            foreach (var w in new[] { Way(1, 4000, 4600), Way(2, 4600, 4950, "bridge"), Way(3, 4950, 5000), Way(4, 5000, 6000, "tunnel"), Way(5, 6000, 7500, "tunnel"), Way(6, 7500, 8200) })
                if (w.Nodes.Exists(p => p.E >= b.MinE && p.E < b.MaxE && p.N >= b.MinN && p.N < b.MaxN)) d.Ways.Add(w);
            return Task.FromResult(d);
        }

        /// <summary>The same with a tunnel in the north region that crosses over the main one 400 m from the border, both 60 m under the mountain, no node in common.</summary>
        static Task<RoadGraphData> Crossed(Bounds25833 b, CancellationToken ct)
        {
            var d = Answer(b, ct).Result; if (b.MinN < Border - 1) return Task.FromResult(d);
            RoadWay Across(long id, double e0, double e1, bool tube)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = "primary"; if (tube) { w.Tags["tunnel"] = "yes"; w.Tags["layer"] = "-2"; }
                int k = (int)math.round((e1 - e0) / 50); for (int i = 0; i <= k; i++) w.Nodes.Add(new Utm33(math.lerp(e0, e1, i / (double)k), Border + 400));
                return w;
            }
            d.Ways.AddRange(new[] { Across(7, E - 1200, E - 1000, false), Across(8, E - 1000, E + 1000, true), Across(9, E + 1000, E + 1200, false) });
            return Task.FromResult(d);
        }

        static Task<HeightGrid> Dem(Bounds25833 b, float cell, CancellationToken ct)
        {
            var g = new HeightGrid(TileScheduler.Samples, cell, new Utm33(b.MinE, b.MinN));
            for (int row = 0; row < g.N; row++) for (int col = 0; col < g.N; col++) g.Heights[row * g.N + col] = Ground(new Utm33(b.MinE + col * cell, b.MinN + row * cell));
            return Task.FromResult(g);
        }

        static double AtBorder(RegionKey r, RoadRegions regions, RoadGround ground, NeighbourTubes tubes, bool joined)
        {
            foreach (var pc in Net(r, regions, ground, tubes, joined).Pieces)
                if (pc.Way == 5) foreach (int i in new[] { 0, pc.Points.Count - 1 }) if (math.abs(pc.Points[i].y - Border) < 0.5) return pc.Heights[i];
            Assert.Fail($"{r}: no piece of the tunnel ends at the border"); return 0;
        }

        static RoadNetwork Net(RegionKey r, RoadRegions regions, RoadGround ground, NeighbourTubes tubes, bool joined)
        {
            void Run(IEnumerator steps) { for (int guard = 0; steps.MoveNext(); guard++) { WorkBudget.Reset(); Assert.Less(guard, 100000); } }
            var data = regions.Region(new RoadRegions.Key(r.I, r.J), default).Result; List<RoadWay> context = null; SharedTubes shared = null; RoadNetwork net = null;
            Run(tubes.Steps(r, data, regions, ground, new object(), (c, j) => { context = c; shared = j; }));
            var tiles = RoadGraph.GroundTilesFor(r, data, context); for (int i = 0; i < 9 && !ground.Ready(tiles, default); i++) { }
            Run(RoadNetwork.BuildSteps(r, data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, n => net = n, 50, context, joined ? shared : null));
            return net;
        }

        /// <summary>A bridge to a tunnel mouth just south of the border, the tunnel goes on north. The north's answer holds the bridge too, but not the road under its end that lifts it: 4 m lower by
        /// its word (Kvellandsbrua and Rossåstunnelen, 58.18473, 7.10520: 88.96 and 100.40 m). The south's word counts, for the tube, the bridge and the road between.</summary>
        [Test]
        public void TheRegionThePortalLiesInDecidesItsHeight([Values(false, true)] bool northFirst)
        {
            double b = Border; var mouth = new double2(3000, b - 5); var end = new double2(2965, b - 20);
            RoadWay Line(long id, string key, params double2[] pts)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = "trunk"; if (key != null) { w.Tags[key] = "yes"; w.Tags["layer"] = key == "tunnel" ? "-1" : "1"; }
                foreach (var p in pts) w.Nodes.Add(new Utm33(p.x, p.y)); return w;
            }
            RoadGraphData Ask(Bounds25833 o)
            {
                var d = new RoadGraphData();
                foreach (var w in new[] { Line(1, null, new double2(1900, b - 40), new double2(2300, b - 40)), Line(2, "bridge", new double2(2300, b - 40), new double2(2450, b - 40)),
                    Line(3, "bridge", new double2(2450, b - 40), new double2(2700, b + 5), new double2(2900, b - 20), end), Line(4, null, end, new double2(2975, b + 2), mouth),
                    Line(5, "tunnel", mouth, new double2(3000, b + 1000), new double2(3000, b + 2000)), Line(6, null, new double2(3000, b + 2000), new double2(3000, b + 2400)), Line(7, null, new double2(2955, b - 300), new double2(2955, b - 1)) })
                    if (w.Nodes.Exists(p => p.E >= o.MinE && p.E < o.MaxE && p.N >= o.MinN && p.N < o.MaxN)) d.Ways.Add(w);
                return d;
            }
            float Height(Utm33 p)
            {
                if (p.E < 2975) return (float)(p.E < 2300 ? 40 : p.E < 2350 ? math.lerp(40, 34, (p.E - 2300) / 50) : p.E < 2900 ? 34 : math.lerp(34, 45, (p.E - 2900) / 75));
                return (float)math.min(300, math.min(62 + 0.6 * math.max(0, p.N - mouth.y), 60 + 0.6 * math.max(0, b + 2000 - p.N)));
            }
            void Run(IEnumerator steps) { while (steps.MoveNext()) WorkBudget.Reset(); }
            var both = Array.ConvertAll(northFirst ? new[] { North, South } : new[] { South, North }, k => { var d = Ask(k.Bounds); return (key: k, data: d, of: new SharedTubes.Structures(d)); });
            SharedTubes Shared(params RegionKey[] say)
            {
                var s = new SharedTubes(); Run(s.FindSteps(both, () => false)); s.GroundTiles(both);
                Run(s.FillSteps(Array.FindAll(both, r => Array.IndexOf(say, r.key) >= 0), Height, _ => false, () => false)); return s;
            }
            long portal = RoadGraph.NodeKey(new Utm33(mouth.x, mouth.y));
            var shared = Shared(South, North); double pin = shared.Pins[portal];
            Assert.AreEqual(Shared(South).Pins[portal], pin, 1e-9); Assert.IsFalse(Shared(North).Pins.ContainsKey(portal), "the north has no say about a mouth in the south");
            Assert.Greater(pin, Height(new Utm33(end.x, end.y)) + 2, "the fixture: the road under it lifts the bridge's end over its ground, which is all the north knows");
            var d0 = Array.Find(both, r => r.key.Equals(South)).data; RoadNetwork net = null;
            Run(RoadNetwork.BuildSteps(South, d0, Height, _ => false, n => net = n, 50, null, shared));
            foreach (var (way, at) in new[] { (5L, mouth), (4L, mouth), (4L, end), (3L, end) })
            {
                double best = 1, h = double.NaN;
                foreach (var pc in net.Pieces) if (pc.Way == way) for (int i = 0; i < pc.Points.Count; i++) if (math.distance(pc.Points[i], at) < best) { best = math.distance(pc.Points[i], at); h = pc.Heights[i]; }
                Assert.AreEqual(pin, h, 0.3, $"way {way} at {at}");
            }
        }

        /// <summary>The tunnel's registered profile (NVDB 67) is in the north's answer only: both sides draw and grade the same tube (Bjørvikatunnelen, 59.89936, 10.75726).</summary>
        [Test]
        public void BothRegionsGiveATunnelTheSameProfile([Values(false, true)] bool northFirst)
        {
            Task<RoadGraphData> Profiled(Bounds25833 b, CancellationToken ct)
            {
                var d = Answer(b, ct).Result;
                if (b.MinN > Border - 1) d.TubeRuns.Add(new NvdbTubeRun { Id = 1, Tunnel = 9, Name = "Prøvetunnelen", Length = 2500, Profile = "T12", Type = "Berg", Points = new List<double3> { new double3(E, 5000, 0), new double3(E, 7500, 0) } });
                TubeTags.Apply(d);   // as OverpassSource does it, region by region
                // A driveway in each region: with one the answer is pruned (RoadStubs), and until 2026-12-25 the tunnels then lost their profiles in both.
                var drive = new RoadWay { Id = b.MinN > Border - 1 ? 10 : 11 }; drive.Tags["highway"] = "service"; double at = b.MinN > Border - 1 ? 7800 : 4300; drive.Nodes.Add(new Utm33(E, at)); drive.Nodes.Add(new Utm33(E + 30, at)); d.Ways.Add(drive);
                return Task.FromResult(d);
            }
            var regions = new RoadRegions(Profiled); var ground = new RoadGround(Dem); var tubes = new NeighbourTubes();
            string Shape(RegionKey r) => regions.Region(new RoadRegions.Key(r.I, r.J), default).Result.Ways.Find(w => w.Id == 5).Tag(TubeTags.ShapeTag);
            try
            {
                string shape = Shape(North); Assert.IsNotNull(shape); Assert.AreNotEqual(shape, Shape(South), "the fixture: each by itself");
                Assert.IsEmpty(regions.Region(new RoadRegions.Key(North.I, North.J), default).Result.TubeRuns, "the fixture: pruned");
                double a = AtBorder(northFirst ? North : South, regions, ground, tubes, true), b = AtBorder(northFirst ? South : North, regions, ground, tubes, true);
                Assert.AreEqual(shape, Shape(North)); Assert.AreEqual(shape, Shape(South)); Assert.AreEqual(a, b, 0.02);
            }
            finally { ground.Dispose(); }
        }

        /// <summary>Which service tubes are left out is decided for all the regions of a tunnel system together: a mine's tube over the border is left out in both, the road tunnel in neither (Ålesund, 62.48380, 6.18358: each by itself kept what the other left out, and the tunnel had two floors).</summary>
        [Test]
        public void TheRegionsLeaveOutTheSameServiceTubes()
        {
            RoadWay Mine() { var w = new RoadWay { Id = 20 }; w.Tags["highway"] = "service"; w.Tags["tunnel"] = "yes"; for (int i = 0; i <= 20; i++) w.Nodes.Add(new Utm33(E + 900, Border - 500 + i * 50)); return w; }
            (RegionKey, RoadGraphData, SharedTubes.Structures) Of(RegionKey k) { var d = Answer(k.Bounds, default).Result; d.Ways.Add(Mine()); return (k, d, new SharedTubes.Structures(d)); }
            var both = Array.ConvertAll(new[] { South, North }, Of); var shared = new SharedTubes(); for (var steps = shared.FindSteps(both, () => false); steps.MoveNext();) { }
            CollectionAssert.AreEquivalent(new long[] { 20 }, shared.Dropped); CollectionAssert.AreEquivalent(new long[] { 4, 5, 20 }, shared.Judged);
        }

        /// <summary>A bridge in two ways: the first ends 17 m past the border, the second is in the north's answer only, and a road the south has not passes under it. Both regions give the deck one height at the border (Trondheim, 63.42335, 10.39424: 7.5 m apart; the south took the deck's end for an abutment down on the ground).</summary>
        [Test]
        public void BothRegionsGiveADeckTheSameHeightAtTheBorder([Values(false, true)] bool northFirst)
        {
            double b = Border; const double x = 3000;
            Task<RoadGraphData> Ask(Bounds25833 o, CancellationToken ct)
            {
                RoadWay Line(long id, bool deck, params double2[] pts) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "primary"; if (deck) { w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; } foreach (var p in pts) w.Nodes.Add(new Utm33(p.x, p.y)); return w; }
                var d = new RoadGraphData();
                foreach (var w in new[] { Line(1, false, new double2(x, b - 400), new double2(x, b - 60)), Line(2, true, new double2(x, b - 60), new double2(x, b + 17)), Line(3, true, new double2(x, b + 17), new double2(x, b + 160)), Line(4, false, new double2(x, b + 160), new double2(x, b + 500)),
                    Line(5, false, new double2(x - 200, b + 60), new double2(x + 200, b + 60)) })
                    if (w.Nodes.Exists(p => p.E >= o.MinE && p.E < o.MaxE && p.N >= o.MinN && p.N < o.MaxN)) d.Ways.Add(w);
                return Task.FromResult(d);
            }
            // A valley: 30 m on the banks, 18 m under the deck.
            Task<HeightGrid> Valley(Bounds25833 o, float cell, CancellationToken ct) { var g = new HeightGrid(TileScheduler.Samples, cell, new Utm33(o.MinE, o.MinN)); for (int row = 0; row < g.N; row++) for (int col = 0; col < g.N; col++) { double n = o.MinN + row * cell - b; g.Heights[row * g.N + col] = n > -50 && n < 150 ? 18 : 30; } return Task.FromResult(g); }
            var regions = new RoadRegions(Ask); var ground = new RoadGround(Valley); var tubes = new NeighbourTubes();
            try
            {
                double At(RegionKey r) { foreach (var pc in Net(r, regions, ground, tubes, true).Pieces) if (pc.Way == 2) foreach (int i in new[] { 0, pc.Points.Count - 1 }) if (math.abs(pc.Points[i].y - b) < 0.5) return pc.Heights[i]; Assert.Fail($"{r}: no piece of the deck ends at the border"); return 0; }
                var south = RegionKey.Of(new double2(x, b - 100)); var north = RegionKey.Of(new double2(x, b + 100)); double first = At(northFirst ? north : south), then = At(northFirst ? south : north);
                Assert.AreEqual(first, then, 0.05); Assert.Greater(first, 27, "up on the bridge, not down in the valley");
            }
            finally { ground.Dispose(); }
        }

        /// <summary>What two regions still differ by at the border is evened out where a tile joins the way's parts: half on each side, not past a node shared with another road.</summary>
        [Test]
        public void AStepAtTheBorder_IsEvenedOut()
        {
            var h = new double[41]; var s = new List<float>(); for (int i = 0; i < h.Length; i++) { s.Add(i * 5); h[i] = i <= 20 ? 10 : 11; }
            RoadGraph.MeetAtBorder(h, s, new List<(long, int)> { (7, 30) }, 20, 1);
            Assert.AreEqual(10.5, h[20], 1e-9); Assert.AreEqual(10, h[10], 1e-9); Assert.AreEqual(11, h[30], 1e-9, "the shared node stays"); for (int i = 1; i < h.Length; i++) Assert.LessOrEqual(math.abs(h[i] - h[i - 1]), 0.15, $"no step at {i}");
            // A shared node 5 m from the border on one side: the other side takes nearly all of it.
            for (int i = 0; i < h.Length; i++) h[i] = i <= 20 ? 10 : 13; RoadGraph.MeetAtBorder(h, s, new List<(long, int)> { (7, 19), (8, 30) }, 20, 3);
            Assert.AreEqual(10, h[19], 1e-9); Assert.AreEqual(13, h[30], 1e-9); for (int i = 1; i < h.Length; i++) Assert.LessOrEqual(math.abs(h[i] - h[i - 1]), 0.5, $"no step at {i}, with a node close by");
            // 63.46307, 9.44045: a tunnel's mouth at 27.6 m 12 m before the border, the road beyond pinned to the ground at 23 m: no jump, it goes down evenly.
            var y = new[] { 27.6, 26.1, 23.8, 22.9, 22.3, 21.8, 21.2, 20.7, 20.2, 19.7, 19.1, 18.6, 18.1, 17.6, 17.2, 16.7, 16.3, 16.0, 15.8, 15.7 }; var at = new List<float>(); for (int i = 0; i < y.Length; i++) at.Add(i * 5);
            RoadGraph.MeetAtBorder(y, at, new List<(long, int)> { (7, 0) }, 2, -0.9); Assert.AreEqual(27.6, y[0], 1e-9); for (int i = 1; i < y.Length; i++) Assert.LessOrEqual(math.abs(y[i] - y[i - 1]) / 5, 0.16, $"no jump at {i}");
        }

        /// <summary>A tunnel that goes on into a region that is not known is not shared: what it is there cannot be said here.</summary>
        [Test]
        public void ATunnelWhoseOtherRegionIsNotKnown_IsNotShared()
        {
            (RegionKey, RoadGraphData, SharedTubes.Structures) Of(RegionKey k) { var d = Answer(k.Bounds, default).Result; return (k, d, new SharedTubes.Structures(d)); }
            SharedTubes Find(params RegionKey[] keys) { var s = new SharedTubes(); for (var steps = s.FindSteps(Array.ConvertAll(keys, Of), () => false); steps.MoveNext();) { } return s; }
            CollectionAssert.AreEquivalent(new long[] { 4, 5 }, Find(South, North).Ways);
            Assert.IsEmpty(Find(North, new RegionKey(1, 1)).Ways);
        }

        [Test]
        public void BothRegionsGiveATunnelTheSameHeightAtTheBorder([Values(false, true)] bool northFirst, [Values(false, true)] bool crossed)
        {
            var regions = new RoadRegions(crossed ? (Func<Bounds25833, CancellationToken, Task<RoadGraphData>>)Crossed : Answer); var ground = new RoadGround(Dem); var tubes = new NeighbourTubes();
            try
            {
                double s, n;
                if (northFirst) { n = AtBorder(North, regions, ground, tubes, true); s = AtBorder(South, regions, ground, tubes, true); }
                else { s = AtBorder(South, regions, ground, tubes, true); n = AtBorder(North, regions, ground, tubes, true); }
                Assert.AreEqual(s, n, 0.02, "one floor");
                if (!crossed) Assert.Greater(math.abs(AtBorder(North, regions, ground, tubes, false) - s), 1, "the fixture: without the south's bridge the north has another one");
                else Assert.Greater(math.abs(AtBorder(South, new RoadRegions(Answer), ground, new NeighbourTubes(), true) - s), 1, "the fixture: the tunnel that crosses in the north moves the floor, and the south's own answer does not hold it");
            }
            finally { ground.Dispose(); }
        }
    }
}
