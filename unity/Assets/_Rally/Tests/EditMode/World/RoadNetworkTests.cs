using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// The road network per region with fitted heights (plan_20261127_road_network_heights): results independent of tile load
    /// order, one height per shared node, decks keeping their own profile, a fit that stays near the ground on flat and steep
    /// roads and through hairpins, pieces meeting exactly at a region border, and the solver against a dense solve.
    /// </summary>
    public class RoadNetworkTests
    {
        static float Hill(Utm33 p) => (float)(400 + 250 * math.sin(p.N / 1000) + 10 * math.sin(p.E / 300));

        static RoadWay Line(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        /// <summary>A straight way with a node every <paramref name="step"/> m.</summary>
        static RoadWay Straight(long id, string kind, double e0, double n0, double e1, double n1, double step = 20)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            int k = math.max(1, (int)math.ceil(math.distance(new double2(e0, n0), new double2(e1, n1)) / step));
            for (int i = 0; i <= k; i++) w.Nodes.Add(new Utm33(math.lerp(e0, e1, i / (double)k), math.lerp(n0, n1, i / (double)k)));
            return w;
        }

        static RoadGraphData Data(params RoadWay[] ways) { var d = new RoadGraphData(); d.Ways.AddRange(ways); return d; }

        static float YAt(List<RoadSample> s, float S)
        {
            for (int i = 0; i + 1 < s.Count; i++)
                if (S >= s[i].S - 1e-3f && S <= s[i + 1].S + 1e-3f)
                {
                    float t = s[i + 1].S > s[i].S ? math.saturate((S - s[i].S) / (s[i + 1].S - s[i].S)) : 0;
                    return math.lerp(s[i].RoadY, s[i + 1].RoadY, t);
                }
            return float.NaN;
        }

        /// <summary>A junction on the border of two tiles (N 2048) on a hillside: a secondary west–east through it, a tertiary from the
        /// north ending on it, a residential crossing south, and a service road with a bend near the node.</summary>
        static RoadGraphData BorderJunction()
        {
            var main = Straight(1, "secondary", 200, 2048, 1800, 2048);
            var side = Straight(2, "tertiary", 1000, 2048, 1030, 2900);
            var south = Straight(3, "residential", 1000, 2048, 980, 1300);
            var bend = Line(4, "service", 1400, 2048, 1420, 2070, 1460, 2075, 1500, 2160);
            return Data(main, side, south, bend);
        }

        static string Dump(List<RoadPolyline> lines, List<RoadJunction> table)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var l in lines)
            {
                sb.Append(FormattableString.Invariant($"L {l.Id} {l.Lanes.Half} {l.Paved} {l.WayLength:R}\n"));
                foreach (var q in l.Samples) sb.Append(FormattableString.Invariant($" {q.P.x:R} {q.P.y:R} {q.RoadY:R} {q.S:R} {q.Covered} {q.Bridge} {q.ShortSight}\n"));
                if (l.Nodes != null) foreach (var (k, s) in l.Nodes) sb.Append(FormattableString.Invariant($" N {k} {s:R}\n"));
            }
            foreach (var j in table)
            {
                sb.Append(FormattableString.Invariant($"J {j.Key} {j.Kind} {j.Reason}"));
                foreach (var a in j.Arms) sb.Append(FormattableString.Invariant($" | {a.Way} {a.Forward} {a.Through} {a.S:R} {a.Y:R}"));
                sb.Append('\n');
            }
            return sb.ToString();
        }

        static string BuildTile(RoadGraph g, TileKey key, RoadGraphData data)
        {
            var lines = g.SetTile(key, data, Hill);
            List<RoadJunction> table = null;
            var old = RibbonMesh.JunctionsBuilt;
            RibbonMesh.JunctionsBuilt = (own, js, l) => table = js;
            Mesh mesh = null;
            try { mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds); }
            finally { RibbonMesh.JunctionsBuilt = old; if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); }
            return Dump(lines, table ?? new List<RoadJunction>());
        }

        /// <summary>
        /// A region network held for a tile (built from the region's whole answer) is not trimmed by other regions' builds before
        /// the tile is set: once dropped, the tile's own set-up rebuilt it from the tile's ways alone, and every road of the region
        /// beyond the tile was missing, cut off at the region border.
        /// </summary>
        [Test]
        public void HeldRegionNetwork_SurvivesOtherBuilds_AndKeepsTheWholeRegion()
        {
            var g = new RoadGraph();
            var tile = new TileKey(TileKind.Coarse, 1, 1);                       // the middle of region (0,0): touches it alone
            var region = new RegionKey(0, 0);
            // The region's answer: a way through the held tile and one far from it in the same region.
            var near = Straight(1, "secondary", 2200, 3000, 3900, 3100);
            var far = Straight(2, "secondary", 300, 5800, 1700, 5900);
            var regionData = Data(near, far);
            g.HoldRegions(tile);
            for (var e = g.EnsureNetworkSteps(region, () => regionData, Hill, null); e.MoveNext();) { }
            Assert.IsTrue(g.HasNetwork(region));
            // Other tiles in RoadGraph.KeepNetworks + 2 other regions are set and dropped meanwhile.
            for (int k = 1; k <= RoadGraph.KeepNetworks + 2; k++)
            {
                var other = new TileKey(TileKind.Coarse, k * 3 * 2 + 1, 1);
                double e0 = other.Bounds.MinE + 500, n0 = other.Bounds.MinN + 500;
                g.SetTile(other, Data(Straight(100 + k, "residential", e0, n0, e0 + 600, n0)), Hill);
                g.RemoveTile(other);
            }
            Assert.IsTrue(g.HasNetwork(region), "the held network stays while its tile is being set up");
            // The tile is set with its own ways only (as the game passes them): the network keeps the region's far way.
            g.SetTile(tile, Data(near), Hill);
            bool hasFar = false;
            foreach (var pc in g.NetworkOf(region).Pieces) hasFar |= pc.Way == 2;
            Assert.IsTrue(hasFar, "the network is the region's, not one rebuilt from the tile's ways");
            g.RemoveTile(tile);
        }

        [Test]
        public void TilesInAnyOrder_SameRunsHeightsAndJunctionTables_AtAJunctionOnATileBorder()
        {
            var south = new TileKey(TileKind.Coarse, 0, 0); var north = new TileKey(TileKind.Coarse, 0, 1);
            var data = BorderJunction();
            var g1 = new RoadGraph();
            string s1 = BuildTile(g1, south, data), n1 = BuildTile(g1, north, data);
            var g2 = new RoadGraph();
            string n2 = BuildTile(g2, north, data), s2 = BuildTile(g2, south, data);
            // A third order with a tile dropped and set again in between.
            var g3 = new RoadGraph();
            BuildTile(g3, north, data); g3.RemoveTile(north);
            string s3 = BuildTile(g3, south, data), n3 = BuildTile(g3, north, data);
            Assert.IsTrue(s1.Contains("J "), "the south tile's table has the junction");
            Assert.IsTrue(n1.Contains("J "), "and so has the north tile's");
            Assert.AreEqual(s1, s2, "south tile: identical runs, heights, stations, flags and junction table in either order");
            Assert.AreEqual(n1, n2, "north tile: likewise");
            Assert.AreEqual(s1, s3, "south tile after a tile was dropped and set again");
            Assert.AreEqual(n1, n3, "north tile after a tile was dropped and set again");
            // Both tiles see the junction the same way: the same arms, kinds and heights.
            string node = $"J {RoadGraph.NodeKey(new Utm33(1000, 2048))} ";
            string Table(string dump) { foreach (var line in dump.Split('\n')) if (line.StartsWith(node)) return line; return "(none)"; }
            Assert.AreNotEqual("(none)", Table(s1), "the border node is a junction of the south tile");
            Assert.AreEqual(Table(s1), Table(n1), "the two tiles build the same table for the border node");
        }

        [Test]
        public void SharedNodeHeights_AreExact_OnASlopedNetwork()
        {
            var key = new TileKey(TileKind.Coarse, 0, 1);
            var data = BorderJunction();
            var cross = Straight(5, "unclassified", 600, 2500, 1600, 2500);                     // an X with the side road at a shared node
            var sideWay = data.Ways.Find(w => w.Id == 2);
            var xNode = new Utm33(1000 + 30 * (452.0 / 852), 2500);
            sideWay.Nodes.Insert(23, xNode); cross.Nodes.Insert(21, xNode);
            data.Ways.Add(cross);
            data.Ways.Add(Line(6, "residential", 1030, 2900, 1200, 3100, 1400, 3150));          // on from the side road's end
            var lines = new RoadGraph().SetTile(key, data, Hill);
            var at = new Dictionary<long, List<float>>();
            foreach (var l in lines)
                if (l.Nodes != null)
                    foreach (var (k, s) in l.Nodes) { if (!at.TryGetValue(k, out var hl)) at[k] = hl = new List<float>(); hl.Add(YAt(l.Samples, s)); }
            int shared = 0;
            foreach (var kv in at)
            {
                if (kv.Value.Count < 2) continue;
                shared++;
                float lo = float.MaxValue, hi = float.MinValue;
                foreach (var y in kv.Value) { Assert.IsFalse(float.IsNaN(y)); lo = math.min(lo, y); hi = math.max(hi, y); }
                Assert.Less(hi - lo, 1e-3f, $"node {kv.Key}: every way through it has one height ({lo:0.000} … {hi:0.000})");
            }
            Assert.GreaterOrEqual(shared, 4, "the T, the X, the joint and the service road's node");
        }

        [Test]
        public void BridgeDeck_KeepsTheExistingDeckGrading()
        {
            // A tagged bridge over a 30 m deep valley between two approaches (shared end nodes).
            static float Valley(Utm33 p) { double x = (p.E - 1000) / 60; return (float)(200 + 0.02 * p.E - 30 * math.exp(-x * x)); }
            var west = Straight(1, "secondary", 400, 1500, 900, 1500);
            var deck = Straight(2, "secondary", 900, 1500, 1100, 1500, 50); deck.Tags["bridge"] = "yes"; deck.Tags["layer"] = "1";
            var east = Straight(3, "secondary", 1100, 1500, 1600, 1500);
            var key = new TileKey(TileKind.Coarse, 0, 0);
            var lines = new RoadGraph().SetTile(key, Data(west, deck, east), Valley);
            // The existing deck grading of the bridge way alone (RoadGraph before the network): ground, bank to bank, smoothed, arched.
            var raw = new List<double2>(); foreach (var p in deck.Nodes) raw.Add(new double2(p.E, p.N));
            var pts = ProfileGrader.ResampleEven(raw, ProfileGrader.SampleStep);
            int n = pts.Count;
            var st = new double[n]; for (int i = 1; i < n; i++) st[i] = st[i - 1] + math.distance(pts[i], pts[i - 1]);
            var g = new double[n]; for (int i = 0; i < n; i++) g[i] = math.max(RoadGraph.MinGradeGround, Valley(new Utm33(pts[i].x, pts[i].y)));
            var spans = new List<BridgeSpan> { new BridgeSpan(0, n - 1) };
            Bridges.BridgeRaw(g, st, spans);
            var expect = ProfileGrader.SmoothRoadHeights(g, ProfileGrader.SampleStep, pinEnds: true);
            Bridges.ApplyProfile(pts, st, expect, spans, new bool[n], q => Valley(new Utm33(q.x, q.y)));
            RoadPolyline run = lines.Find(l => l.Id == 2);
            Assert.IsNotNull(run);
            Assert.AreEqual(n, run.Samples.Count, "the deck's samples are the existing grading's samples");
            for (int i = 0; i < n; i++)
            {
                Assert.AreEqual(pts[i].x, run.Samples[i].P.x, 1e-6);
                Assert.AreEqual(expect[i], run.Samples[i].RoadY, 1e-3, $"deck sample {i}");
                Assert.IsTrue(run.Samples[i].Bridge);
            }
            // The approaches meet the deck ends exactly.
            float wEnd = lines.Find(l => l.Id == 1).Samples[^1].RoadY, eStart = lines.Find(l => l.Id == 3).Samples[0].RoadY;
            Assert.AreEqual(run.Samples[0].RoadY, wEnd, 1e-3f);
            Assert.AreEqual(run.Samples[^1].RoadY, eStart, 1e-3f);
        }

        static (float maxDev, float maxGrade) Profile(List<RoadPolyline> lines, long id, Func<Utm33, float> ground)
        {
            float dev = 0, grade = 0;
            foreach (var l in lines)
            {
                if (l.Id != id) continue;
                var s = l.Samples;
                float mound = RoadBody.Mound(l.Kind, l.Kmh, null, null);   // the fit's target is the ground plus the road body's mound (plan_20261212_embankment)
                for (int i = 0; i < s.Count; i++)
                {
                    dev = math.max(dev, math.abs(s[i].RoadY - mound - ground(new Utm33(s[i].P.x, s[i].P.y))));
                    if (i > 0 && s[i].S - s[i - 1].S > 1) grade = math.max(grade, math.abs(s[i].RoadY - s[i - 1].RoadY) / (s[i].S - s[i - 1].S));
                }
            }
            return (dev, grade);
        }

        [Test]
        public void Fit_StaysNearTheGround_OnFlatAndOnSteepRoads()
        {
            var key = new TileKey(TileKind.Coarse, 0, 0);
            // Flat with 30 cm bumps every 40 m: the road irons them out and stays within them.
            static float Flat(Utm33 p) => (float)(100 + 0.3 * math.sin(p.E * 2 * math.PI / 40));
            var flat = Straight(1, "tertiary", 100, 1000, 1900, 1000);
            var (devF, gradeF) = Profile(new RoadGraph().SetTile(key, Data(flat), Flat), 1, Flat);
            Assert.Less(devF, 0.45f, "flat: within the bumps (the end ground is a line fitted through them)");
            Assert.Less(gradeF, 0.01f, "flat: no grade from 40 m bumps");
            // A 15 % slope with 3 m humps every 150 m: the road follows the slope, cuts and fills at most a few metres.
            static float Steep(Utm33 p) => (float)(100 + 0.15 * p.E + 3 * math.sin(p.E * 2 * math.PI / 150));
            var steep = Straight(2, "tertiary", 100, 1000, 1900, 1000);
            var (devS, gradeS) = Profile(new RoadGraph().SetTile(key, Data(steep), Steep), 2, Steep);
            Assert.Less(devS, 3.2f, "steep: the cut and fill stay within the humps");
            Assert.Less(gradeS, 0.15f + 0.07f, "steep: the grade is the slope's, the humps mostly smoothed");
            Assert.Greater(gradeS, 0.14f, "steep: and the slope is kept");
        }

        [Test]
        public void Hairpins_KeepTheirClimb()
        {
            // A track zigzagging up a 30 % slope (rising north): three legs joined by hairpins of ~12 m radius.
            static float Slope(Utm33 p) => (float)(300 + 0.30 * p.N);
            var w = Line(1, "track", 500, 1000, 800, 1060, 812, 1072, 800, 1084, 500, 1140, 488, 1152, 500, 1164, 800, 1220);
            var key = new TileKey(TileKind.Coarse, 0, 0);
            var lines = new RoadGraph().SetTile(key, Data(w), Slope);
            var (dev, _) = Profile(lines, 1, Slope);
            Assert.Less(dev, 2.5f, "the road stays on the hillside through the hairpins (not flattened across them)");
            // Each hairpin apex: the drawn line passes within 4 m of it and at its ground height.
            foreach (var apex in new[] { new double2(812, 1072), new double2(488, 1152) })
            {
                double best = double.MaxValue; RoadSample at = default;
                foreach (var l in lines) foreach (var q in l.Samples) { double d = math.distance(q.P, apex); if (d < best) { best = d; at = q; } }
                Assert.Less(best, 4.0, $"apex {apex}: the curve keeps the hairpin");
                Assert.AreEqual(Slope(new Utm33(at.P.x, at.P.y)), at.RoadY, 2.0, $"apex {apex}: at the hillside's height");
            }
        }

        [Test]
        public void RegionBorder_PiecesMeetWithOnePositionHeightAndStation()
        {
            // A tertiary over the border of two regions (E 6144) on the hillside, a junction 40 m west of it, tiles either side.
            double border = RegionKey.Size;
            var road = Line(1, "tertiary", border - 900, 2500, border - 300, 2540, border + 20, 2470, border + 700, 2600);
            var side = Straight(2, "residential", border - 40, 2400, border - 40, 2700);
            road.Nodes.Insert(2, new Utm33(border - 40, 2500.5));   // the junction node on the road (shared with the side road)
            side.Nodes.Insert(6, new Utm33(border - 40, 2500.5));
            var data = Data(road, side);
            var west = TileKey.At(TileKind.Coarse, new Utm33(border - 100, 2500)); var east = TileKey.At(TileKind.Coarse, new Utm33(border + 100, 2500));
            var gw = new RoadGraph(); var linesW = gw.SetTile(west, data, Hill);
            var ge = new RoadGraph(); var linesE = ge.SetTile(east, data, Hill);
            // The run of the west piece ends at the border point; the east piece starts there (both tiles hold both pieces in their pad).
            RoadSample? endW = null, startE = null;
            foreach (var l in linesW) if (l.Id == 1) foreach (var q in l.Samples) if (math.abs(q.P.x - border) < 1e-6 && endW == null) endW = q;
            foreach (var l in linesE) if (l.Id == 1) foreach (var q in l.Samples) if (math.abs(q.P.x - border) < 1e-6 && startE == null) startE = q;
            Assert.IsTrue(endW.HasValue && startE.HasValue, "both tiles have the border sample");
            Assert.Less(math.distance(endW.Value.P, startE.Value.P), 1e-3, "one position");
            Assert.AreEqual(endW.Value.RoadY, startE.Value.RoadY, 1e-3f, "one height");
            Assert.AreEqual(endW.Value.S, startE.Value.S, 1e-3f, "one station");
            // Within one tile the two pieces of the way join end to end without a step.
            var west1 = linesW.FindAll(l => l.Id == 1);
            float before = float.NaN, after = float.NaN;
            foreach (var l in west1) foreach (var q in l.Samples) { if (q.P.x < border && q.P.x > border - 8) before = q.RoadY; if (q.P.x > border && q.P.x < border + 8 && float.IsNaN(after)) after = q.RoadY; }
            Assert.Less(math.abs(after - before), 1.0f, "no step across the border");
        }

        [Test]
        public void NetworkFit_MatchesADenseSolve()
        {
            // Three sequences sharing a node and a fixed value: the chain elimination + separator factor equals the normal equations solved densely.
            var fit = new NetworkFit();
            var rnd = new System.Random(5);
            int Var() => fit.AddVariable();
            int node = Var();
            var seqs = new List<int[]>();
            for (int s = 0; s < 3; s++)
            {
                int n = 30 + 7 * s;
                var v = new int[n]; var at = new double[n];
                for (int i = 0; i < n; i++) { v[i] = i == n / 2 ? node : Var(); at[i] = i * 5 + (i % 3) * 0.7; }
                fit.AddSequence(v, at, 2000 * (s + 1));
                seqs.Add(v);
            }
            for (int k = 0; k < fit.Count; k++) fit.AddData(k, 10 * math.sin(k * 0.37) + rnd.NextDouble(), 1 + (k % 4));
            fit.Fix(seqs[2][0], 4.0);
            var it = fit.SolveSteps(); while (it.MoveNext()) { }
            // Dense: minimise the same energy.
            int m = fit.Count;
            var A = new double[m, m]; var b = new double[m];
            for (int k = 0; k < m; k++) { double w = 1 + (k % 4); A[k, k] += w; b[k] += w * (10 * math.sin(k * 0.37)); }
            rnd = new System.Random(5);
            for (int k = 0; k < m; k++) b[k] += (1 + (k % 4)) * rnd.NextDouble();
            for (int s = 0; s < 3; s++)
            {
                var v = seqs[s]; int n = v.Length;
                for (int i = 1; i + 1 < n; i++)
                {
                    double a0x = (i - 1) * 5 + ((i - 1) % 3) * 0.7, a1x = i * 5 + (i % 3) * 0.7, a2x = (i + 1) * 5 + ((i + 1) % 3) * 0.7;
                    double h1 = a1x - a0x, h2 = a2x - a1x, c0 = 2 / (h1 * (h1 + h2)), c2 = 2 / (h2 * (h1 + h2)), c1 = -(c0 + c2), w = 2000 * (s + 1) * (h1 + h2) / 2;
                    int[] vv = { v[i - 1], v[i], v[i + 1] }; double[] cc = { c0, c1, c2 };
                    for (int x = 0; x < 3; x++) for (int y = 0; y < 3; y++) A[vv[x], vv[y]] += w * cc[x] * cc[y];
                }
            }
            int f = seqs[2][0];
            for (int k = 0; k < m; k++) { b[k] -= A[k, f] * 4.0; A[k, f] = 0; A[f, k] = 0; }
            A[f, f] = 1; b[f] = 4.0;
            // Gaussian elimination with partial pivoting.
            var x0 = new double[m];
            for (int c = 0; c < m; c++)
            {
                int p = c; for (int r = c + 1; r < m; r++) if (math.abs(A[r, c]) > math.abs(A[p, c])) p = r;
                if (p != c) { for (int k = 0; k < m; k++) { var t = A[c, k]; A[c, k] = A[p, k]; A[p, k] = t; } var tb = b[c]; b[c] = b[p]; b[p] = tb; }
                for (int r = c + 1; r < m; r++) { double q = A[r, c] / A[c, c]; if (q == 0) continue; for (int k = c; k < m; k++) A[r, k] -= q * A[c, k]; b[r] -= q * b[c]; }
            }
            for (int r = m - 1; r >= 0; r--) { double s = b[r]; for (int k = r + 1; k < m; k++) s -= A[r, k] * x0[k]; x0[r] = s / A[r, r]; }
            for (int k = 0; k < m; k++) Assert.AreEqual(x0[k], fit.X[k], 1e-5, $"variable {k}");
            Assert.AreEqual(4.0, fit.X[f], 1e-12);
        }

        /// <summary>
        /// A bridge that ends on the middle of another of its layer joins it (Kværner, 59.90345, 10.78325: 3 m apart at the node): the lower comes up, the higher stays, no deck sinks. Where a deck lies
        /// close over the one that would rise, both stay as they were.
        /// </summary>
        [Test]
        public void ADeckThatEndsOnAnothersMiddleJoinsIt()
        {
            // A valley 10 m deep between N 940 and N 1060; the side deck comes from the valley's floor.
            static float Valley(Utm33 p) => 100 - 10 * (float)(math.saturate((p.E - 910) / 20) * math.saturate((1090 - p.E) / 20)); var key = new TileKey(TileKind.Coarse, 0, 0);
            Dictionary<long, List<RoadSample>> At(bool on, bool over)
            {
                RoadWay Deck(long id, string layer, params (double e, double n)[] at) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "secondary"; w.Tags["bridge"] = "yes"; w.Tags["layer"] = layer; foreach (var (e, n) in at) w.Nodes.Add(new Utm33(e, n)); return w; }
                bool was = RoadNetwork.DeckNodes; RoadNetwork.DeckNodes = on;
                try
                {
                    var ways = new List<RoadWay> { Deck(1, "1", (900, 1000), (1000, 1000), (1100, 1000)), Deck(2, "1", (1000, 1000), (1000, 1050), (1000, 1200)) }; if (over) ways.Add(Deck(3, "2", (900, 1030), (1100, 1030)));
                    var d = new Dictionary<long, List<RoadSample>>(); foreach (var l in new RoadGraph().SetTile(key, Data(ways.ToArray()), Valley)) d[l.Id] = l.Samples; return d;
                }
                finally { RoadNetwork.DeckNodes = was; }
            }
            static float Near(List<RoadSample> l, double e, double n) { var best = l[0]; foreach (var q in l) if (math.distance(q.P, new double2(e, n)) < math.distance(best.P, new double2(e, n))) best = q; return best.RoadY; }
            var off = At(false, false); var now = At(true, false); float before = Near(off[1], 1000, 1000) - Near(off[2], 1000, 1000);
            Assert.Greater(before, 1f, "before: the side deck ends under the main one (else this shows nothing)");
            Assert.AreEqual(Near(now[1], 1000, 1000), Near(now[2], 1000, 1000), 0.02f, "one height at the node"); Assert.AreEqual(Near(off[1], 1000, 1000), Near(now[1], 1000, 1000), 0.02f, "the higher deck stays");
            for (int i = 0; i < now[2].Count; i++) Assert.GreaterOrEqual(now[2][i].RoadY, off[2][i].RoadY - 0.02f, $"sample {i}: no deck sinks");
            for (int i = 1; i < now[2].Count; i++) Assert.Less(math.abs(now[2][i].RoadY - now[2][i - 1].RoadY - (off[2][i].RoadY - off[2][i - 1].RoadY)) / math.max(1, math.distance(now[2][i].P, now[2][i - 1].P)), 0.06f, "it comes up at a gentle grade");
            // A slip road that leaves the main deck at a small angle has the main deck's height as long as the two overlap (Drammen, 59.62282, 10.19574: its slab stood out of the E18's lane).
            {
                RoadWay Deck(long id, params (double e, double n)[] at) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "secondary"; w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; foreach (var (e, n) in at) w.Nodes.Add(new Utm33(e, n)); return w; }
                bool was = RoadNetwork.DeckNodes; RoadNetwork.DeckNodes = true;
                try
                {
                    var main = new List<RoadSample>(); var slip = new List<RoadSample>(); foreach (var l in new RoadGraph().SetTile(key, Data(Deck(1, (800, 1000), (1000, 1000), (1200, 1000)), Deck(2, (1000, 1000), (1060, 1004), (1140, 1030))), Valley)) (l.Id == 1 ? main : slip).AddRange(l.Samples);
                    int seen = 0; foreach (var q in slip) if (q.P.y < 1006 && q.P.x > 1002) { seen++; Assert.AreEqual(Near(main, q.P.x, 1000), q.RoadY, 0.15f, $"slip road at E {q.P.x:0}, {q.P.y - 1000:0.0} m beside the main deck's middle"); }
                    Assert.Greater(seen, 5);
                }
                finally { RoadNetwork.DeckNodes = was; }
            }
            var offOver = At(false, true); var nowOver = At(true, true); float room = Near(offOver[3], 1000, 1030) - Near(offOver[2], 1000, 1030);
            TestContext.WriteLine($"apart {before:0.00}, room under the third deck {room:0.00}");
            if (room - before < RoadConstants.OverpassClearance) Assert.AreEqual(Near(offOver[2], 1000, 1000), Near(nowOver[2], 1000, 1000), 0.02f, "a deck close over it: left as it was");
        }

        /// <summary>A street leaves another at a small angle up a bank of 4 m: as long as their carriageways overlap they are one surface. Two streets side by side that share no node keep their own heights.</summary>
        [Test]
        public void AForkIsOneSurface_UntilTheLanesAreClear()
        {
            static float Terrace(Utm33 p) => 100 + 0.02f * (float)(p.E - 1000) + 4 * (float)math.saturate((p.N - 1000.5) / 5); var key = new TileKey(TileKind.Coarse, 0, 0);
            float Apart(bool on, bool joined)
            {
                RoadWay Street(long id, params (double e, double n)[] at) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "residential"; w.Tags["width"] = "6"; foreach (var (e, n) in at) w.Nodes.Add(new Utm33(e, n)); return w; }
                bool was = RoadNetwork.TieAbreast; RoadNetwork.TieAbreast = on;
                try
                {
                    var main = Street(1, (700, 1000), (900, 1000), (1000, 1000), (1100, 1000), (1300, 1000)); var side = joined ? Street(2, (1000, 1000), (1040, 1005), (1080, 1020), (1140, 1050)) : Street(2, (1010, 1004), (1040, 1005), (1080, 1020), (1140, 1050));
                    var lines = new RoadGraph().SetTile(key, Data(main, side), Terrace); var a = lines.Find(l => l.Id == 1).Samples; var b = lines.Find(l => l.Id == 2).Samples; float most = 0;
                    foreach (var q in b) { if (q.P.y - 1000 > 5) continue; int i = a.FindIndex(p => p.P.x >= q.P.x); if (i < 1) continue; most = math.max(most, math.abs(q.RoadY - math.lerp(a[i - 1].RoadY, a[i].RoadY, (float)((q.P.x - a[i - 1].P.x) / (a[i].P.x - a[i - 1].P.x))))); }
                    return most;
                }
                finally { RoadNetwork.TieAbreast = was; }
            }
            float off = Apart(false, true), now = Apart(true, true); Assert.Greater(off, 0.35f, $"before: the side street climbs beside the main one's lanes ({off:0.00} -> {now:0.00})"); Assert.Less(now, off * 0.5f, $"together while the lanes overlap (before {off:0.00})");
            Assert.AreEqual(Apart(false, false), Apart(true, false), 0.02f, "no node shared: as it was");
        }
    }
}
