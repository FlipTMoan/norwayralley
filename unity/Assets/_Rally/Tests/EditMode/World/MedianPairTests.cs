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
    public class MedianPairTests
    {
        static string Dir => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/World/Fixtures/Median");
        static readonly Utm33 Spot = new Utm33(255216.33, 6798674.74);
        const long North = 93654169, South = 196249837;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new InvalidOperationException("the fixture's terrain cells answer every tile: " + b);
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        static RoadGraphData Ways(string name)
        {
            var data = new RoadGraphData();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, name + "_ways.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var w = new RoadWay { Id = d.Long("id") };
                foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); }
                data.Ways.Add(w);
            }
            return data;
        }

        static List<RoadSurfaceLine> Widths(string name)
        {
            var list = new List<RoadSurfaceLine>();
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, name + "_widths.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var l = new RoadSurfaceLine { Width = Convert.ToSingle(d["width"]), WidthType = 838, BothWays = (bool)d["both"] };
                foreach (var p in d.Arr("pts")) { var xy = (List<object>)p; l.Points.Add(new Utm33(Convert.ToDouble(xy[0]), Convert.ToDouble(xy[1]))); }
                list.Add(l);
            }
            return list;
        }

        static (List<RoadPolyline> lines, Func<Utm33, float> ground) Build(string name, Utm33 spot)
        {
            var data = Ways(name);
            var dem = new BundleDem(BundleSource.InDirectory(Path.Combine(Dir, name)), new NoDem());
            var key = TileKey.At(TileKind.Coarse, spot);
            var want = new List<TileKey> { key };
            foreach (var r in RoadGraph.RegionsFor(key)) want.AddRange(RoadGraph.GroundTilesFor(r, data));
            var grids = new Dictionary<TileKey, HeightGrid>();
            foreach (var k in want) if (!grids.ContainsKey(k)) grids[k] = dem.Fetch(k.Bounds, k.CellM, CancellationToken.None).Sync();
            float Ground(Utm33 p) => grids.TryGetValue(TileKey.At(TileKind.Coarse, p), out var g) ? g.Sample(p) : float.NaN;
            FloatingOrigin.Set(key.Origin);
            var roads = new RoadGraph();
            var lines = roads.SetTile(key, data, Ground, Widths(name));
            return (lines, Ground);
        }

        [Test]
        public void Probe_Granrudmoen()
        {
            try { RoadNetwork.PairGrading = false; Probe("OFF"); RoadNetwork.PairGrading = true; Probe("ON"); }
            finally { RoadNetwork.PairGrading = true; }
        }

        static void Probe(string tag)
        {
            var (lines, ground) = Build("granrudmoen", Spot);
            var sb = new System.Text.StringBuilder();
            foreach (var l in lines)
            {
                if (l.Id != North && l.Id != South) continue;
                sb.AppendLine($"line {l.Id} kind {l.Kind} half {l.Lanes.Half} oneway {l.Oneway} n {l.Samples.Count} len {l.Length:0}");
                foreach (var q in l.Samples)
                {
                    if (math.distance(q.P, new double2(Spot.E, Spot.N)) > 400) continue;
                    // nearest point on the other way
                    float best = 1e9f, oy = float.NaN; double2 op = default;
                    foreach (var m in lines)
                    {
                        if (m.Id != (l.Id == North ? South : North)) continue;
                        for (int i = 0; i + 1 < m.Samples.Count; i++)
                        {
                            var a = m.Samples[i]; var b = m.Samples[i + 1]; var ab = b.P - a.P; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                            double t = math.saturate(math.dot(q.P - a.P, ab) / l2); var c = a.P + t * ab; float d = (float)math.distance(c, q.P);
                            if (d < best) { best = d; oy = math.lerp(a.RoadY, b.RoadY, (float)t); op = c; }
                        }
                    }
                    sb.AppendLine(FormattableString.Invariant($"  {q.P.x - Spot.E:0} {q.P.y - Spot.N:0} y {q.RoadY:0.00} g {ground(new Utm33(q.P.x, q.P.y)):0.00} br {q.Bridge} cov {q.Covered} bank {q.Bank:0.000} other d {best:0.0} y {oy:0.00} dy {q.RoadY - oy:0.00}"));
                }
            }
            Debug.Log("MEDIANPROBE " + tag + "\n" + sb);
        }

        static Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }

        [Test]
        public void PairedWays_SameRefOneWayNoLinks()
        {
            var a = T("highway", "trunk", "oneway", "yes", "ref", "E 6", "motorroad", "yes");
            Assert.IsTrue(RoadNetwork.PairedWays(a, T("highway", "trunk", "oneway", "yes", "ref", "E6")));
            Assert.IsFalse(RoadNetwork.PairedWays(a, T("highway", "trunk_link", "oneway", "yes", "ref", "E6")), "a ramp");
            Assert.IsFalse(RoadNetwork.PairedWays(a, T("highway", "trunk", "ref", "E6")), "two-way");
            Assert.IsFalse(RoadNetwork.PairedWays(a, T("highway", "trunk", "oneway", "yes", "ref", "E16")), "another road");
            Assert.IsFalse(RoadNetwork.PairedWays(a, T("highway", "trunk", "oneway", "yes", "ref", "E6", "layer", "-1")), "stacked, another layer");
            Assert.IsTrue(RoadNetwork.PairedWays(T("highway", "primary", "oneway", "yes", "name", "Storgata"), T("highway", "primary", "oneway", "yes", "name", "Storgata")));
            Assert.IsFalse(RoadNetwork.PairedWays(T("highway", "primary", "oneway", "yes"), T("highway", "primary", "oneway", "yes")), "no ref, no name");
        }

        [Test]
        public void PairTarget_MeetsInTheMiddle_KeepsTheAllowance()
        {
            Assert.AreEqual(101.0, RoadNetwork.PairTarget(102, 100, 0), 1e-9);
            Assert.AreEqual(101.25, RoadNetwork.PairTarget(102, 100, 0.5), 1e-9);
            Assert.AreEqual(98.75, RoadNetwork.PairTarget(98, 100, 0.5), 1e-9);
            Assert.AreEqual(100.2, RoadNetwork.PairTarget(100.2, 100, 0.5), 1e-9, "within the allowance: as fitted");
        }

        static RoadPolyline Line(long id, int oneway, float half, float y, Dictionary<string, string> tags, params double[] xy)
        {
            var s = new List<RoadSample>();
            for (int i = 0; i + 1 < xy.Length; i += 2) s.Add(new RoadSample { P = new double2(xy[i], xy[i + 1]), RoadY = y });
            // 5 m samples
            var d = new List<RoadSample> { s[0] };
            for (int i = 1; i < s.Count; i++)
            {
                double len = math.distance(s[i - 1].P, s[i].P); int n = (int)math.ceil(len / 5);
                for (int k = 1; k <= n; k++) d.Add(new RoadSample { P = math.lerp(s[i - 1].P, s[i].P, k / (double)n), RoadY = y });
            }
            return new RoadPolyline { Id = id, Kind = tags["highway"], Oneway = oneway, Lanes = new LaneSpec(half, 1), Samples = d, Tags = tags };
        }

        [Test]
        public void MedianBarrier_MidwayOnTheMedian_BrokenAtACrossover_OnlyOnBarrierRoads()
        {
            var tags = T("highway", "trunk", "oneway", "yes", "ref", "E6", "motorroad", "yes");
            var north = Line(1, 1, 2.2f, 10f, tags, 0, 0, 0, 300);
            var south = Line(2, -1, 2.2f, 10f, tags, 8, 0, 8, 300);   // drawn northwards, traffic southwards
            var chains = MedianBarrier.Lines(new List<RoadPolyline> { north, south });
            Assert.AreEqual(1, chains.Count);
            foreach (var (p, y) in chains[0]) { Assert.AreEqual(4.0, p.x, 0.01, "midway"); Assert.AreEqual(10f, y, 1e-4f); }
            Assert.Greater(MedianBarrier.Metres(chains), 290f);
            // A crossover road across the median at N 150 breaks it.
            var cross = Line(3, 0, 2.5f, 10f, T("highway", "service"), -20, 150, 30, 150);
            chains = MedianBarrier.Lines(new List<RoadPolyline> { north, south, cross });
            Assert.AreEqual(2, chains.Count);
            foreach (var c in chains) foreach (var (p, _) in c) Assert.Greater(math.abs(p.y - 150), 2.5 + MedianBarrier.CrossingClear - 5.01);
            // Not on an ordinary dual carriageway (no motorroad), nor where the median has no room (centres 4.6 m apart).
            var plain = T("highway", "primary", "oneway", "yes", "ref", "40");
            Assert.AreEqual(0, MedianBarrier.Lines(new List<RoadPolyline> { Line(1, 1, 2.2f, 10f, plain, 0, 0, 0, 300), Line(2, -1, 2.2f, 10f, plain, 8, 0, 8, 300) }).Count);
            Assert.AreEqual(0, MedianBarrier.Lines(new List<RoadPolyline> { north, Line(2, -1, 2.2f, 10f, tags, 4.6, 0, 4.6, 300) }).Count);
        }

        /// <summary>
        /// The owner's spot (E6 at Granrudmoen, 61.24540, 10.43634): the two carriageways (OSM 93654169 north, 196249837 south, 6.5 m apart)
        /// are graded on one cross section: at every station within 400 m their heights differ by no more than the norm allows, and a
        /// median barrier stands between them.
        /// </summary>
        [Test]
        public void MedianBarrier_OfCarriagewaysOnTwoLevels_StandsBesideTheHigherOne()
        {
            // The ramp beside it lies 6 m lower (Bjørvika): between the two heights the barrier hung in the air.
            var tags = T("highway", "trunk", "oneway", "yes", "ref", "E6", "motorroad", "yes"); double off = 2.2 + RoadConstants.ShoulderOf(2.2f);
            foreach (bool upperFirst in new[] { true, false })
            {
                var a = Line(1, 1, 2.2f, upperFirst ? 10f : 4f, tags, 0, 0, 0, 300); var b = Line(2, -1, 2.2f, upperFirst ? 4f : 10f, tags, 10, 0, 10, 300);
                var chains = MedianBarrier.Lines(new List<RoadPolyline> { a, b }); Assert.AreEqual(1, chains.Count);
                foreach (var (p, y) in chains[0]) { Assert.AreEqual(10f, y, 1e-4f); Assert.AreEqual(upperFirst ? off : 10 - off, p.x, 0.01); }
            }
        }

        [Test]
        public void Granrudmoen_Carriageways_OneCrossSection_AndAMedianBarrier()
        {
            var (lines, _) = Build("granrudmoen", Spot);
            int stations = 0; double worst = 0;
            foreach (var l in lines)
            {
                if (l.Id != North) continue;
                foreach (var q in l.Samples)
                {
                    if (math.distance(q.P, new double2(Spot.E, Spot.N)) > 400) continue;
                    float best = 1e9f, oy = 0, oh = 0;
                    foreach (var m in lines)
                    {
                        if (m.Id != South) continue;
                        for (int i = 0; i + 1 < m.Samples.Count; i++)
                        {
                            var a = m.Samples[i]; var b = m.Samples[i + 1]; var ab = b.P - a.P; double l2 = math.lengthsq(ab); if (l2 < 1e-9) continue;
                            double t = math.saturate(math.dot(q.P - a.P, ab) / l2); float d = (float)math.distance(a.P + t * ab, q.P);
                            if (d < best) { best = d; oy = math.lerp(a.RoadY, b.RoadY, (float)t); oh = m.Lanes.Half; }
                        }
                    }
                    if (best > RoadNetwork.PairMaxGap) continue;
                    stations++;
                    worst = math.max(worst, math.abs(q.RoadY - oy) - RoadNetwork.PairAllowance(best, l.Lanes.Half, oh));
                }
            }
            Assert.Greater(stations, 100);
            Assert.LessOrEqual(worst, 0.1, "height step across the median beyond the norm cross section");
            var chains = MedianBarrier.Lines(lines);
            Assert.Greater(MedianBarrier.Metres(chains), 300f, "the central barrier between the E6 carriageways");
        }

        static RoadSurfaceLine RailLine(int kind, params double[] xy)
        {
            var l = new RoadSurfaceLine { Rail = kind };
            for (int i = 0; i + 1 < xy.Length; i += 2) l.Points.Add(new Utm33(xy[i], xy[i + 1]));
            return l;
        }

        /// <summary>One carriageway wider than the other (1 Jan 2027: a barrier 1.1 m in the lane, 59.91047, 10.79343): it stands in the middle of the strip between them, by the default rule and from the register.</summary>
        [Test]
        public void MedianBarrier_BetweenUnequalCarriageways_StandsInNeitherLane([Values(true, false)] bool register)
        {
            var tags = T("highway", "motorway", "oneway", "yes", "ref", "E18"); var lines = new List<RoadPolyline> { Line(1, 1, 2.8f, 10f, tags, 0, 0, 0, 300), Line(2, 1, 6.3f, 10f, tags, 12, 300, 12, 0) };
            var chains = register ? MedianBarrier.FromData(lines, new List<RoadSurfaceLine> { RailLine(RoadSurfaceLine.RailSteel, 5, 20, 5, 280) }, out _) : MedianBarrier.Lines(lines);
            Assert.Greater(MedianBarrier.Metres(chains), 200f);
            foreach (var c in chains) foreach (var (p, _) in c) Assert.AreEqual(2.8 + (12 - 2.8 - 6.3) / 2, p.x, 0.05);
        }

        /// <summary>NVDB's central barrier on a 2+1 road drawn as one two-way way: on its centre line, between the directions, broken at a crossing road.</summary>
        [Test]
        public void MedianBarrier_FromData_OneWayForBothDirections_OnTheCentreLine_BrokenAtACrossing()
        {
            var road = Line(1, 0, 4.5f, 20f, T("highway", "trunk", "ref", "E6"), 0, 0, 0, 300);
            var rails = new List<RoadSurfaceLine> { new RoadSurfaceLine { Rail = RoadSurfaceLine.RailsKnown }, RailLine(RoadSurfaceLine.RailSteel, 0.4, 10, 0.4, 290) };
            var chains = MedianBarrier.FromData(new List<RoadPolyline> { road }, rails, out var kinds);
            Assert.AreEqual(1, chains.Count);
            Assert.AreEqual(RoadSurfaceLine.RailSteel, kinds[0]);
            foreach (var (p, y) in chains[0]) { Assert.AreEqual(0.0, p.x, 0.01, "on the centre line"); Assert.AreEqual(20f, y, 1e-4f); }
            Assert.Greater(MedianBarrier.Metres(chains), 270f);
            var cross = Line(3, 0, 3f, 20f, T("highway", "tertiary"), -30, 150, 30, 150);
            chains = MedianBarrier.FromData(new List<RoadPolyline> { road, cross }, rails, out _);
            Assert.AreEqual(2, chains.Count);
            foreach (var c in chains) foreach (var (p, _) in c) Assert.Greater(math.abs(p.y - 150), 3 + MedianBarrier.CrossingClear - 0.01);
        }

        /// <summary>A registered concrete barrier between paired carriageways stands midway (wherever NVDB's line lies in the median), and is drawn as data says even on a road the default rule skips.</summary>
        [Test]
        public void MedianBarrier_FromData_PairedCarriageways_Midway_ConcreteAsRegistered()
        {
            var tags = T("highway", "primary", "oneway", "yes", "ref", "40");
            var north = Line(1, 1, 2.2f, 10f, tags, 0, 0, 0, 200);
            var south = Line(2, -1, 2.2f, 10.8f, tags, 9, 0, 9, 200);   // (2 m apart they lie on two levels since 2027-01-01)
            var rails = new List<RoadSurfaceLine> { new RoadSurfaceLine { Rail = RoadSurfaceLine.RailsKnown }, RailLine(RoadSurfaceLine.RailConcrete, 5.5, 0, 5.5, 200) };
            var lines = new List<RoadPolyline> { north, south };
            Assert.AreEqual(0, MedianBarrier.Lines(lines).Count, "no motorroad: no default barrier");
            var chains = MedianBarrier.FromData(lines, rails, out var kinds);
            Assert.AreEqual(1, chains.Count);
            Assert.AreEqual(RoadSurfaceLine.RailConcrete, kinds[0]);
            foreach (var (p, y) in chains[0]) { Assert.AreEqual(4.5, p.x, 0.01, "midway"); Assert.AreEqual(10.4f, y, 1e-4f); }
            // Data known for the tile but no barrier registered: nothing, not the default rule.
            var mesh = MedianBarrier.Build(new List<RoadPolyline> { Line(1, 1, 2.2f, 10f, T("highway", "motorway", "oneway", "yes", "ref", "E18"), 0, 0, 0, 200), Line(2, -1, 2.2f, 10f, T("highway", "motorway", "oneway", "yes", "ref", "E18"), 9, 0, 9, 200) },
                new List<RoadSurfaceLine> { new RoadSurfaceLine { Rail = RoadSurfaceLine.RailsKnown } }, new Utm33(0, 0), out _, out float m, out _);
            Assert.IsNull(mesh); Assert.AreEqual(0f, m);
        }

        [Test]
        public void ParseMedianRail_SteelOrConcrete()
        {
            Dictionary<string, object> O(string type) => (Dictionary<string, object>)Json.Parse("{\"geometri\":{\"wkt\":\"LINESTRING (10 20, 30 40)\"},\"egenskaper\":[{\"id\":1089,\"verdi\":\"" + type + "\"}]}");
            Assert.AreEqual(RoadSurfaceLine.RailConcrete, NvdbSource.ParseMedianRail(O("Betong, New Jersey")).Rail);
            var steel = NvdbSource.ParseMedianRail(O("Stålrør m/sigma stålstolper"));
            Assert.AreEqual(RoadSurfaceLine.RailSteel, steel.Rail);
            Assert.AreEqual(2, steel.Points.Count);
        }

        /// <summary>The owner's spot with NVDB's registered barrier (376564196, steel pipe rail, from the median test bundle): drawn along it between the carriageways.</summary>
        [Test]
        public void Granrudmoen_RegisteredBarrier_Drawn()
        {
            var (lines, _) = Build("granrudmoen", Spot);
            var rails = new List<RoadSurfaceLine> { new RoadSurfaceLine { Rail = RoadSurfaceLine.RailsKnown } };
            foreach (var o in (List<object>)Json.Parse(File.ReadAllText(Path.Combine(Dir, "granrudmoen_rails.json"))))
            {
                var d = (Dictionary<string, object>)o;
                var l = new RoadSurfaceLine { Rail = RoadSurfaceLine.RailSteel };
                foreach (var p in d.Arr("pts")) { var xy = (List<object>)p; l.Points.Add(new Utm33(Convert.ToDouble(xy[0]), Convert.ToDouble(xy[1]))); }
                rails.Add(l);
            }
            var chains = MedianBarrier.FromData(lines, rails, out _);
            Assert.Greater(MedianBarrier.Metres(chains), 500f);
            foreach (var c in chains)
                foreach (var (p, _) in c)
                    foreach (var l in lines)
                        if (l.Id == North || l.Id == South)
                            foreach (var q in l.Samples) Assert.Greater(math.distance(q.P, p), MedianBarrier.DataLaneClear - 0.05, "never on a lane");
        }
    }
}
