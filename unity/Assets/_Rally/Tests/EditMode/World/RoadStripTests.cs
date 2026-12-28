using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Phones: a neighbour region gives a tile only a strip of its road network (RoadNetwork.StripM). The tile's runs must be the ones the whole networks give.</summary>
    public class RoadStripTests
    {
        [TearDown] public void Back() { RoadGraph.Strips = false; RoadNetwork.RegionTiles = 3; }

        /// <summary>Streets every 170 to 260 m both ways over nine regions, some along the borders and some ending just past them, a bridge and a tunnel over a border.</summary>
        static RoadGraphData Town()
        {
            var d = new RoadGraphData(); var rnd = new System.Random(3); long id = 1; const double lo = -2300, hi = 4300;
            var xs = new List<double>(); var ys = new List<double>();
            for (double v = lo; v < hi; v += 170 + rnd.NextDouble() * 90) xs.Add(v); for (double v = lo; v < hi; v += 170 + rnd.NextDouble() * 90) ys.Add(v);
            xs.Add(2048 + 14); ys.Add(-9); xs.Sort(); ys.Sort();
            Utm33 At(int i, int j) => new Utm33(xs[i], ys[j]);
            void Way(string kind, List<Utm33> nodes, string tag = null) { var w = new RoadWay { Id = id++, Nodes = nodes }; w.Tags["highway"] = kind; if (tag != null) w.Tags[tag] = "yes"; d.Ways.Add(w); }
            for (int i = 0; i < xs.Count; i++) for (int j = 0; j + 1 < ys.Count; j += 5) { var n = new List<Utm33>(); for (int k = j; k <= j + 5 && k < ys.Count; k++) n.Add(At(i, k)); Way(i % 4 == 0 ? "secondary" : "residential", n); }
            for (int j = 0; j < ys.Count; j++) for (int i = 0; i + 1 < xs.Count; i += 5) { var n = new List<Utm33>(); for (int k = i; k <= i + 5 && k < xs.Count; k++) n.Add(At(k, j)); Way(j % 3 == 0 ? "tertiary" : "residential", n); }
            Way("secondary", new List<Utm33> { new Utm33(1950, 700), new Utm33(2150, 760) }, "bridge"); Way("secondary", new List<Utm33> { new Utm33(900, 1900), new Utm33(960, 2250) }, "tunnel");
            // A bridge 1.5 km long in three ways from the first tile into the next: its far end lies past the strip.
            Way("secondary", new List<Utm33> { new Utm33(1890, 1507), new Utm33(2260, 1507) }, "bridge"); Way("secondary", new List<Utm33> { new Utm33(2260, 1507), new Utm33(2900, 1513) }, "bridge"); Way("secondary", new List<Utm33> { new Utm33(2900, 1513), new Utm33(3390, 1507) }, "bridge");
            return d;
        }

        [Test]
        public void ATilesRunsAreTheSame_WithStripsOfItsNeighbours()
        {
            RoadNetwork.RegionTiles = 1; var town = Town(); float Ground(Utm33 p) => (float)(120 + 25 * math.sin(p.E / 310) + 18 * math.cos(p.N / 270 + p.E / 900));
            var tiles = new[] { new TileKey(TileKind.Coarse, 0, 0), new TileKey(TileKind.Coarse, 1, 0) };
            RoadGraph Graph(bool strips, List<List<RoadPolyline>> runs, out int whole, out int part)
            {
                RoadGraph.Strips = strips; var g = new RoadGraph { HoldBuilt = false, KeepIdle = 16 }; whole = part = 0;
                foreach (var t in tiles)
                {
                    foreach (var r in RoadGraph.RegionsFor(t))
                    {
                        if (g.HasNetwork(r)) continue;
                        bool s = g.StripFor(t, r); if (s) part++; else whole++;
                        for (var e = s ? g.EnsureStripSteps(t, r, () => town, Ground, null) : g.EnsureNetworkSteps(r, () => town, Ground, null); e.MoveNext();) { }
                        Assert.IsTrue(s ? g.HasStrip(t, r) : g.HasNetwork(r));
                    }
                    runs.Add(g.SetTile(t, town, Ground));
                    foreach (var r in RoadGraph.RegionsFor(t)) Assert.IsFalse(g.HasStrip(t, r), "let go of once the runs are cut");
                }
                return g;
            }
            var a = new List<List<RoadPolyline>>(); var b = new List<List<RoadPolyline>>();
            var ga = Graph(false, a, out int wholeA, out int partA); var gb = Graph(true, b, out int wholeB, out int partB);
            Assert.AreEqual(0, partA); Assert.AreEqual(2, wholeB, "each tile's own network"); Assert.Greater(wholeA, 10); Assert.Greater(partB, 10);
            int samples = 0;
            for (int t = 0; t < tiles.Length; t++)
            {
                Assert.AreEqual(a[t].Count, b[t].Count, "runs"); var box = tiles[t].Bounds;
                for (int i = 0; i < a[t].Count; i++)
                {
                    var x = a[t][i]; var y = b[t][i]; Assert.AreEqual(x.Id, y.Id); Assert.AreEqual(x.Samples.Count, y.Samples.Count, "way " + x.Id);
                    for (int k = 0; k < x.Samples.Count; k++)
                    {
                        var p = x.Samples[k]; var q = y.Samples[k]; samples++;
                        Assert.AreEqual(p.P, q.P); Assert.AreEqual((p.Covered, p.Bridge, p.Pier, p.Tunnel, p.Portal, p.ShortSight), (q.Covered, q.Bridge, q.Pier, q.Tunnel, q.Portal, q.ShortSight), $"way {x.Id} at {p.P}");
                        Assert.AreEqual(p.RoadY, q.RoadY, 0.002f, $"way {x.Id} at {p.P}: the border's roads at one height"); Assert.AreEqual(p.Bank, q.Bank, 1e-4f);
                    }
                }
                foreach (double e in new[] { box.MinE + 3, box.MaxE - 3 }) for (double n = box.MinN + 5; n < box.MaxN; n += 40)   // the ground's question at the border
                {
                    var p = new Utm33(e, n); bool ha = ga.Nearest(p, 40, out var h), hb = gb.Nearest(p, 40, out var k); Assert.AreEqual(ha, hb); if (ha) { Assert.AreEqual(h.Id, k.Id); Assert.AreEqual(h.RoadY, k.RoadY, 0.002f); }
                }
            }
            Assert.Greater(samples, 5000);
        }
    }
}
