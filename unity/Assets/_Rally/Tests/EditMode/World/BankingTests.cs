using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Banked bends (owner 2026-12-09; check-road-surface-norms "Banked turns"): the superelevation follows the bend radius and the
    /// design speed within the caps, runs off gradually (the cross slope changes by at most RoadConstants.BankRate per metre), is 0 on
    /// straights and through public junctions, and the car's ground (TileWorld.HeightAt) and the carved terrain follow the one banked cross
    /// section (RoadConstants.BankHeight) on a graded road carved into a real tile.
    /// </summary>
    public class BankingTests
    {
        const double E0 = 1000, N0 = 300;
        const float Radius = 100f;

        /// <summary>North 500 m, a right-hand quarter circle of <see cref="Radius"/>, east 500 m (nodes every 10 m).</summary>
        static List<Utm33> Bend()
        {
            var pts = new List<Utm33>();
            for (double n = N0; n < N0 + 500; n += 10) pts.Add(new Utm33(E0, n));
            double cx = E0 + Radius, cy = N0 + 500;
            for (int k = 0; k <= 16; k++) { double a = math.PI - k * (math.PI / 2) / 16; pts.Add(new Utm33(cx + Radius * math.cos(a), cy + Radius * math.sin(a))); }
            for (double e = cx + 10; e <= cx + 500; e += 10) pts.Add(new Utm33(e, cy + Radius));
            return pts;
        }

        static RoadGraphData Data(bool junction, int kmh = 80)
        {
            var main = new RoadWay { Id = 1 }; main.Tags["highway"] = "secondary"; main.Tags["maxspeed"] = kmh.ToString();
            main.Nodes.AddRange(Bend());
            var d = new RoadGraphData();
            d.Ways.Add(TestWidths.Legacy(main));
            if (junction)
            {
                // A track across the middle of the bend, through its node there.
                var mid = main.Nodes[50 + 8];
                var side = new RoadWay { Id = 2 }; side.Tags["highway"] = "tertiary";
                var dir = math.normalize(new double2(mid.E - (E0 + Radius), mid.N - (N0 + 500)));
                for (int k = -6; k <= 6; k++) side.Nodes.Add(k == 0 ? mid : new Utm33(mid.E + dir.x * k * 20, mid.N + dir.y * k * 20));
                d.Ways.Add(TestWidths.Legacy(side));
            }
            return d;
        }

        static readonly TileKey Key = TileKey.At(TileKind.Coarse, new Utm33(E0, 1000));
        static float Flat(Utm33 p) => 100f;

        static List<RoadSample> MainSamples(List<RoadPolyline> lines)
        {
            var all = new List<RoadSample>();
            foreach (var l in lines) if (l.Id == 1) all.AddRange(l.Samples);
            all.Sort((a, b) => a.S.CompareTo(b.S));
            return all;
        }

        [Test]
        public void SuperelevationFollowsRadiusAndSpeedWithinTheCaps()
        {
            Assert.AreEqual(0f, RoadConstants.Superelevation(5000f, 80), "a wide bend stays flat");
            Assert.Greater(RoadConstants.Superelevation(400f, 80), RoadConstants.Superelevation(800f, 80), "tighter: more");
            Assert.Greater(RoadConstants.Superelevation(800f, 90), RoadConstants.Superelevation(800f, 60), "faster: more");
            Assert.AreEqual(RoadConstants.BankShare * 80f * 80f / (127f * 1000f), RoadConstants.Superelevation(1000f, 80), 1e-5f, "e = share × V² / 127 R");
            Assert.AreEqual(RoadConstants.BankMaxRural, RoadConstants.Superelevation(50f, 80), 1e-6f, "rural cap 8 %");
            Assert.AreEqual(RoadConstants.BankMaxTown, RoadConstants.Superelevation(20f, 50), 1e-6f, "town cap 6 %");
            Assert.AreEqual(0f, RoadConstants.Superelevation(0f, 80));
        }

        [Test]
        public void ABendIsBankedTowardsItsInsideAndRunsOffGradually()
        {
            var lines = new RoadGraph().SetTile(Key, Data(false), Flat);
            var s = MainSamples(lines);
            Assert.Greater(s.Count, 100);
            float arcStart = 500f, arcEnd = 500f + math.PI / 2 * Radius, peak = 0f, rate = 0f;
            for (int i = 0; i < s.Count; i++)
            {
                float sa = s[i].S;
                if (sa > arcStart + 25 && sa < arcEnd - 25) Assert.AreEqual(RoadConstants.BankMaxRural, s[i].Bank, 0.004f, $"in the bend at S {sa:0}: right-hand, left side up, at the cap");
                if (sa < arcStart - 60 || sa > arcEnd + 60) Assert.AreEqual(0f, s[i].Bank, 1e-5f, $"on the straight at S {sa:0}");
                peak = math.max(peak, s[i].Bank);
                if (i > 0 && s[i].S - s[i - 1].S > 0.05f) rate = math.max(rate, math.abs(s[i].Bank - s[i - 1].Bank) / (s[i].S - s[i - 1].S));
            }
            Assert.AreEqual(0f, s[0].Bank, 1e-6f, "flat at the way's ends");
            Assert.AreEqual(0f, s[s.Count - 1].Bank, 1e-6f);
            Assert.LessOrEqual(rate, RoadConstants.BankRate * 1.05f, $"run-off: at most {RoadConstants.BankRate} per metre, was {rate:0.0000}");
            Assert.Greater(peak, 0.07f);
        }

        [Test]
        public void ALeftHandBendTiltsTheOtherWay()
        {
            var d = Data(false);
            d.Ways[0].Nodes.Reverse();   // driven the other way: a left-hand bend
            var s = MainSamples(new RoadGraph().SetTile(Key, d, Flat));
            float low = 0f;
            foreach (var q in s) low = math.min(low, q.Bank);
            Assert.AreEqual(-RoadConstants.BankMaxRural, low, 0.004f, "left-hand bend: right side up (negative bank)");
        }

        [Test]
        public void TheRoadIsFlatThroughAJunction()
        {
            var lines = new RoadGraph().SetTile(Key, Data(true), Flat);
            var s = MainSamples(lines);
            var node = Bend()[58];
            float nodeS = float.NaN; double best = double.MaxValue;
            foreach (var q in s) { double dd = math.distance(q.P, new double2(node.E, node.N)); if (dd < best) { best = dd; nodeS = q.S; } }
            Assert.Less(best, 0.5);
            float rate = 0f;
            for (int i = 0; i < s.Count; i++)
            {
                if (math.abs(s[i].S - nodeS) <= RoadConstants.BankJunctionFlat) Assert.AreEqual(0f, s[i].Bank, 1e-6f, $"within {RoadConstants.BankJunctionFlat} m of the junction (S {s[i].S:0})");
                if (i > 0 && s[i].S - s[i - 1].S > 0.05f) rate = math.max(rate, math.abs(s[i].Bank - s[i - 1].Bank) / (s[i].S - s[i - 1].S));
            }
            Assert.LessOrEqual(rate, RoadConstants.BankRate * 1.05f, "and runs off into it gradually");
            foreach (var l in lines) if (l.Id == 2) foreach (var q in l.Samples)
                        if (math.distance(q.P, new double2(node.E, node.N)) <= RoadConstants.BankJunctionFlat) Assert.AreEqual(0f, q.Bank, 1e-6f, "the side road too");
        }

        [Test]
        public void TheCarsGroundAndTheCarveFollowTheBankedCrossSection()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            try
            {
                var roads = new RoadGraph();
                var lines = roads.SetTile(Key, Data(false), Flat);
                world.Roads = roads;
                world.Scheduler.Update(new Utm33(E0, 1000), double2.zero, new List<Utm33>());
                var dtm = new NativeArray<float>(TileScheduler.Samples * TileScheduler.Samples, Allocator.Temp);
                for (int i = 0; i < dtm.Length; i++) dtm[i] = 100f;
                world.OnTileData(Key, dtm, null, null, 60.0);
                dtm.Dispose();
                var s = MainSamples(lines);
                float half = lines[0].Lanes.Half, edge = RoadConstants.FlatHalf(half);
                float worstGround = 0f, worstTerrain = float.NegativeInfinity; int checkedPts = 0;
                for (int i = 1; i + 1 < s.Count; i++)
                {
                    if (math.abs(s[i].Bank) < 0.05f) continue;
                    var t = math.normalize(s[i + 1].P - s[i - 1].P);
                    var nrm = new double2(-t.y, t.x);
                    for (float u = -edge + 0.25f; u <= edge - 0.25f; u += 0.5f)
                    {
                        var p = s[i].P + nrm * u;
                        float rib = s[i].RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(math.abs(u), half) + RoadConstants.BankHeight(s[i].Bank, u, edge);
                        worstGround = math.max(worstGround, math.abs(world.HeightAt(new float2((float)p.x, (float)p.y)) - rib));
                        worstTerrain = math.max(worstTerrain, world.CarvedHeightAt(new Utm33(p.x, p.y)) - rib);
                        checkedPts++;
                    }
                }
                Assert.Greater(checkedPts, 200);
                Assert.Less(worstGround, 0.02f, $"the car's ground is the banked ribbon within 2 cm (worst {worstGround:0.000} m over {checkedPts} points)");
                Assert.Less(worstTerrain, 0.0f, $"the carved terrain stays under the banked road (highest {worstTerrain:+0.000} m)");
            }
            finally { world.Dispose(); }
        }
    }
}
