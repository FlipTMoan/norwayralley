using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Traffic
{
    /// <summary>Traffic P1 (tasks/plan_20261212_traffic.md): IDM following, speed profile, spawn ring, seeding, junction box lock, player contacts.</summary>
    public class TrafficSimTests
    {
        static float Flat(Utm33 p) => 100f;
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        /// <summary>A 5 × 5 street grid, 200 m blocks, from (200, 200) to (1000, 1000).</summary>
        static TrafficNet Grid(out RoadGraph g, string kind = "secondary")
        {
            var d = new RoadGraphData();
            long id = 1;
            for (int k = 0; k < 5; k++)
            {
                var h = new List<double>(); var v = new List<double>();
                for (int m = 0; m < 5; m++) { h.Add(200 + 200 * m); h.Add(200 + 200 * k); v.Add(200 + 200 * k); v.Add(200 + 200 * m); }
                d.Ways.Add(Way(id++, kind, h.ToArray()));
                d.Ways.Add(Way(id++, kind, v.ToArray()));
            }
            g = new RoadGraph(); g.SetTile(Key, d, Flat);
            var net = new TrafficNet(); net.Build(g);
            return net;
        }

        static TrafficNet Straight(out RoadGraph g, double e0 = 0, double n0 = 0, string maxspeed = "80")
        {
            var w = Way(1, "primary", e0 + 100, n0 + 500, e0 + 600, n0 + 500, e0 + 1100, n0 + 500, e0 + 1600, n0 + 500, e0 + 2000, n0 + 500);
            w.Tags["maxspeed"] = maxspeed; w.Tags["width"] = "7";
            var d = new RoadGraphData(); d.Ways.Add(w);
            g = new RoadGraph(); g.SetTile(TileKey.At(TileKind.Coarse, new Utm33(e0 + 1000, n0 + 500)), d, Flat);
            var net = new TrafficNet(); net.Build(g);
            return net;
        }

        [Test]
        public void IdmSteadyFollowingGapIsTheTwoSecondRule()
        {
            // A leader at 10 m/s on an 80 km/h road: the follower settles within 10 % of s0 + v·T.
            float v = 22f, x = 0f, lead = 200f, vl = 10f, v0 = 80f / 3.6f, T = 2f, s0 = 2f, len = 4.5f;
            for (int i = 0; i < 60 * 300; i++)
            {
                float a = Idm.Accel(v, v0, lead - x - len, v - vl, 1.5f, 2f, s0, T, Idm.EmergencyCar);
                v = math.max(0, v + a / 60f); x += v / 60f; lead += vl / 60f;
                Assert.Greater(lead - x - len, 0f, "no contact");
            }
            Assert.AreEqual(vl, v, 0.05f);
            Assert.AreEqual(s0 + vl * T, lead - x - len, 0.1f * (s0 + vl * T));
        }

        [Test]
        public void BendSpeedIsTheCurveSpeed()
        {
            // A quarter circle of R = 50 m (segments of 2.5 m), limit 80: the profile in the bend stays ≤ √(2·50) + 5 %.
            var pts = new List<double>();
            for (int i = 0; i <= 31; i++) { double a = 0.5 * math.PI_DBL * i / 31; pts.Add(500 + 50 * math.cos(a)); pts.Add(500 + 50 * math.sin(a)); }
            var w = Way(1, "primary", pts.ToArray()); w.Tags["maxspeed"] = "80";
            var d = new RoadGraphData(); d.Ways.Add(Way(2, "primary", 550, 300, 550, 500)); d.Ways.Add(w); d.Ways.Add(Way(3, "primary", 500, 550, 300, 550));
            var g = new RoadGraph(); g.SetTile(Key, d, Flat);
            var net = new TrafficNet(); net.Build(g);
            int seen = 0;
            foreach (var l in net.Lanes)
            {
                if (l.Link.Id != 1) continue;
                var prof = net.Profile(l);
                for (int i = 3; i < prof.Length - 3; i++)
                {
                    // The radius of the lane as drawn (the circle through the lane centre 15 m either side): R ≈ 50 ± the lane offset.
                    float s = i * TrafficNet.ProfileStep;
                    l.Pose(s - 15, out var a, out _); l.Pose(s, out var b, out _); l.Pose(s + 15, out var c, out _);
                    double ab = math.distance(a, b), bc = math.distance(b, c), ca = math.distance(c, a);
                    double area2 = math.abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
                    float r = (float)(ab * bc * ca / (2 * area2));
                    Assert.AreEqual(50f, r, 8f, $"sample {i}: the drawn bend");
                    Assert.LessOrEqual(prof[i], math.sqrt(2f * r) * 1.05f, $"sample {i}: R {r:0.0} m");
                    seen++;
                }
            }
            Assert.Greater(seen, 0);
            // The straight approach keeps the posted limit.
            foreach (var l in net.Lanes) if (l.Link.Id == 2) Assert.AreEqual(80f / 3.6f, net.Profile(l)[10], 0.01f);
        }

        static TrafficSim Run(TrafficNet net, double2 player, double2 view, float seconds, float density = 4f, List<TrafficObstacle> obs = null, System.Action<TrafficSim> each = null)
        {
            var sim = new TrafficSim(net) { Density = density };
            for (int f = 0; f < seconds * 30; f++) { sim.Step(1f / 30, player, view, obs); each?.Invoke(sim); }
            return sim;
        }

        [Test]
        public void NeverAboveTheLimitTimesTheDriverFactorAndNoOverlapOrNaNOver1000Seconds()
        {
            var net = Grid(out _);
            int maxLive = 0, overlaps = 0, jumps = 0, turns = 0, slowTurns = 0, fastTurns = 0;
            var sim = new TrafficSim(net) { Density = 6f };
            var last = new Dictionary<int, double2>();
            var jumpLog = new System.Text.StringBuilder();
            for (int f = 0; f < 1000 * 20; f++)
            {
                sim.Step(1f / 20, new double2(600, 600), new double2(0, 1), null);
                maxLive = math.max(maxLive, sim.LiveCount);
                for (int i = 0; i < TrafficSim.Capacity; i++)
                {
                    var c = sim.Cars[i];
                    if (!c.Alive) continue;
                    Assert.IsFalse(float.IsNaN(c.V) || float.IsNaN(c.S), "NaN");
                    // Smooth across nodes: no step much longer than the distance driven (lane centres blend into the next link; a turn cuts its corner).
                    sim.Pose(i, out var pNow, out _, out _);
                    if (last.TryGetValue(c.Id, out var pWas) && math.distance(pNow, pWas) > 1.8f * c.V / 20f + 0.3f)
                    {
                        if (jumps < 4) jumpLog.Append(FormattableString.Invariant($"[id {c.Id} lane {c.Lane} prev {c.Prev} next {c.Next} S {c.S:0.00}/{net.Lanes[c.Lane].Length:0.0} V {c.V:0.00} moved {math.distance(pNow, pWas):0.00} state {c.State}] "));
                        jumps++;
                    }
                    last[c.Id] = pNow;
                    if (c.Indicator != 0) turns++;
                    if (c.Prev >= 0 && c.S < 1f && c.Indicator == 0)
                    {
                        // Just through a node: a right-angle turn's curve speed is √(2 · 12 m / (π/2)) ≈ 3.9 m/s (6.1 m/s allowed: IDM eases onto it).
                        net.Lanes[c.Prev].Pose(net.Lanes[c.Prev].Length, out _, out var te);
                        net.Lanes[c.Lane].Pose(0f, out _, out var ts);
                        if (math.abs(math.dot(te, ts)) < 0.3)
                        {
                            if (c.V < 6.1f) slowTurns++; else fastTurns++;
                        }
                    }
                    Assert.LessOrEqual(c.V, net.KmhOf(net.Lanes[c.Lane]) / 3.6f * c.Factor + 0.05f, "above the limit × factor");
                    if (f % 10 != 0) continue;
                    sim.Pose(i, out var p, out var t, out _);
                    var ti = VehicleSheet.All[c.Type];
                    for (int j = i + 1; j < TrafficSim.Capacity; j++)
                    {
                        if (!sim.Cars[j].Alive) continue;
                        sim.Pose(j, out var q, out var u, out _);
                        var tj = VehicleSheet.All[sim.Cars[j].Type];
                        if (Obb.Overlap(p, t, ti.Length * 0.45f, ti.Width * 0.45f, q, u, tj.Length * 0.45f, tj.Width * 0.45f, out _)) overlaps++;
                    }
                }
            }
            Assert.AreEqual(32, maxLive, "the cap binds on a busy grid");
            Assert.AreEqual(0, overlaps, "AI vehicles never overlap (IDM + the junction box)");
            Assert.AreEqual(0, jumps, "no sideways jump at a node " + jumpLog);
            Assert.Greater(turns, 0, "vehicles turn at the grid's junctions and signal it");
            Assert.Greater(slowTurns, 0, "and slow down for the turn");
            Assert.AreEqual(0, fastTurns, "never through a right-angle turn much above its curve speed");
        }

        [Test]
        public void SpawnsOutOfViewNearAndRetiresFar()
        {
            var net = Grid(out _);
            var player = new double2(600, 400); var view = new double2(0, 1);
            var sim = new TrafficSim(net) { Density = 6f };
            var seen = new HashSet<int>();
            for (int f = 0; f < 120 * 10; f++)
            {
                sim.Step(0.1f, player, view, null);
                for (int i = 0; i < TrafficSim.Capacity; i++)
                {
                    var c = sim.Cars[i];
                    if (!c.Alive || !seen.Add(c.Id)) continue;
                    sim.Pose(i, out var p, out _, out _);
                    var d = p - player; double len = math.length(d);
                    bool inView = math.dot(d / len, view) > -0.2;
                    if (inView) Assert.GreaterOrEqual(len, 250.0, "no spawn in view within 250 m");
                }
            }
            Assert.Greater(seen.Count, 10);
            // The player teleports 5 km away: every vehicle is retired at the next ring step.
            sim.Step(0.6f, new double2(6000, 6000), view, null);
            Assert.AreEqual(0, sim.LiveCount);
        }

        [Test]
        public void TheCapFillsTheNearRoadsFirstInATown()
        {
            // A 2 km town grid (100 m blocks): far more road than the cap. The vehicles must be near the player, not thinned over the ring.
            var d = new RoadGraphData();
            long id = 1;
            for (int k = 0; k <= 20; k++)
            {
                d.Ways.Add(Way(id++, "secondary", 0, 100 * k, 1000, 100 * k, 2000, 100 * k));
                d.Ways.Add(Way(id++, "secondary", 100 * k, 0, 100 * k, 1000, 100 * k, 2000));
            }
            var g = new RoadGraph(); g.SetTile(Key, d, Flat);
            var net = new TrafficNet(); net.Build(g);
            var player = new double2(1000, 1000);
            var sim = Run(net, player, new double2(0, 1), 120, density: 1f);
            Assert.Less(sim.SpawnRadius, TrafficSim.SpawnMax, "the cap binds: a smaller spawn ring");
            int live = 0;
            for (int i = 0; i < TrafficSim.Capacity; i++)
            {
                if (!sim.Cars[i].Alive) continue;
                live++;
                sim.Pose(i, out var p, out _, out _);
                Assert.LessOrEqual(math.distance(p, player), sim.SpawnRadius + TrafficSim.RetireMargin + 1, "every vehicle near the player");
            }
            Assert.GreaterOrEqual(live, sim.Cap * 3 / 4, "and the cap is still used");
        }

        // 2026-12-21 QUALITY ladder: a lower cap (full traffic off) and a smaller ring (far traffic off) take effect on a running sim.
        [Test]
        public void ALowerCapAndASmallerRingThinTheRunningTraffic()
        {
            var d = new RoadGraphData();
            long id = 1;
            for (int k = 0; k <= 20; k++)
            {
                d.Ways.Add(Way(id++, "secondary", 0, 100 * k, 1000, 100 * k, 2000, 100 * k));
                d.Ways.Add(Way(id++, "secondary", 100 * k, 0, 100 * k, 1000, 100 * k, 2000));
            }
            var g = new RoadGraph(); g.SetTile(Key, d, Flat);
            var net = new TrafficNet(); net.Build(g);
            var player = new double2(1000, 1000);
            var sim = new TrafficSim(net) { Density = 4f };
            for (int f = 0; f < 60 * 30; f++) sim.Step(1f / 30, player, new double2(0, 1), null);
            int before = sim.LiveCount;
            Assert.Greater(before, 24, "the town fills the cap of 32");
            sim.Cap = 16;
            for (int f = 0; f < 2 * 30; f++) sim.Step(1f / 30, player, new double2(0, 1), null);
            Assert.LessOrEqual(sim.LiveCount, 16, "half the cap: the farthest retired at the next ring update");
            sim.Cap = 32; sim.Reach = 600f;
            for (int f = 0; f < 60 * 30; f++) sim.Step(1f / 30, player, new double2(0, 1), null);
            Assert.LessOrEqual(sim.SpawnRadius, 600f, "the ring stays within the reach");
            for (int i = 0; i < TrafficSim.Capacity; i++)
            {
                if (!sim.Cars[i].Alive) continue;
                sim.Pose(i, out var p, out _, out _);
                Assert.LessOrEqual(math.distance(p, player), 600f + TrafficSim.RetireMargin + 1, "every vehicle within the smaller ring");
            }
        }

        [Test]
        public void SameSeedGivesTheSameTraffic()
        {
            var net = Grid(out _);
            var a = Run(net, new double2(600, 600), new double2(0, 1), 60);
            var net2 = Grid(out _);
            var b = Run(net2, new double2(600, 600), new double2(0, 1), 60);
            for (int i = 0; i < TrafficSim.Capacity; i++)
            {
                Assert.AreEqual(a.Cars[i].Alive, b.Cars[i].Alive);
                if (!a.Cars[i].Alive) continue;
                Assert.AreEqual(a.Cars[i].Type, b.Cars[i].Type);
                Assert.AreEqual(a.Cars[i].Plate, b.Cars[i].Plate);
                Assert.AreEqual(a.Cars[i].S, b.Cars[i].S, 1e-4f);
                Assert.AreEqual(net.Lanes[a.Cars[i].Lane].Link.Id, net2.Lanes[b.Cars[i].Lane].Link.Id);
            }
        }

        [Test]
        public void RebaseSafeFarFromTheOrigin()
        {
            // Real EPSG:25833 coordinates (Lillehammer is near E 580 000, N 6 780 000): the lane centre is still exact to the millimetre.
            var net = Straight(out _, 579484, 6780000);
            LaneLink east = null;
            foreach (var l in net.Lanes) if (l.Link.Points[0].x < l.Link.Points[l.Link.Points.Count - 1].x) east = l;
            Assert.IsNotNull(east);
            east.Pose(123.456f, out var p, out _);
            Assert.AreEqual(6780500 - 1.75, p.y, 0.001);
            Assert.AreEqual(east.Link.Points[0].x + 123.456, p.x, 0.001);
        }

        [Test]
        public void PlayerStoppedInTheLaneIsBrakedForWithinTheCap()
        {
            var net = Straight(out _);
            var sim = new TrafficSim(net) { Density = 0f };
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            Assert.GreaterOrEqual(lane, 0);
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 100, V = 22f, Type = 0, Factor = 1, Headway = 2 };
            // The player stands in the lane 60 m ahead (a cut-in): it is the leader.
            net.Lanes[lane].Pose(160, out var pp, out var pt);
            var obs = new List<TrafficObstacle> { new TrafficObstacle { Position = pp, Forward = pt, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400 } };
            float minA = 0;
            for (int f = 0; f < 30 * 20; f++)
            {
                sim.Step(1f / 30, new double2(0, 0), new double2(1, 0), obs);
                minA = math.min(minA, sim.Cars[0].A);
                Assert.AreEqual(0, sim.Hits.Count, "no contact when avoidable");
            }
            Assert.GreaterOrEqual(minA, -Idm.EmergencyCar - 1e-4f, "deceleration within the cap");
            Assert.Less(sim.Cars[0].V, 0.1f, "stopped behind the player");
            Assert.Greater(160 - sim.Cars[0].S, 2.2f + VehicleSheet.All[0].Length * 0.5f, "and not in it");
        }

        [Test]
        public void ContactRaisesOneEventAndTheVehicleStops()
        {
            var net = Straight(out _);
            var sim = new TrafficSim(net) { Density = 0f };
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 300, V = 15f, Type = 0, Factor = 1, Headway = 2 };
            sim.Pose(0, out var p, out var t, out _);
            // The player's car side-on across the lane, just in front: too close to stop.
            var obs = new List<TrafficObstacle> { new TrafficObstacle { Position = p + t * 3.0, Forward = new double2(-t.y, t.x), Velocity = new double2(-t.y, t.x) * 10, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400 } };
            int hits = 0;
            for (int f = 0; f < 30 * 10; f++)
            {
                sim.Step(1f / 30, new double2(0, 0), new double2(1, 0), obs);
                hits += sim.Hits.Count;
                if (sim.Hits.Count > 0) { Assert.AreEqual(0, sim.Hits[0].Car); Assert.Greater(sim.Hits[0].ClosingSpeed, 1f); }
            }
            Assert.AreEqual(1, hits, "one event per contact (the vehicle stops in the box; 2 s cooldown)");
            Assert.AreEqual(CarState.Crashed, sim.Cars[0].State);
            Assert.AreEqual(0f, sim.Cars[0].V, 1e-4f, "crashed vehicles stop");
        }

        [Test]
        public void OverlapGivesTheDepthThatSeparatesTheBoxes()
        {
            var f = new double2(0, 1);
            Assert.IsTrue(Obb.Overlap(new double2(0, 0), f, 2.4f, 1.0f, new double2(1.5, 0), f, 2.2f, 0.9f, out var n, out double depth));
            Assert.AreEqual(1.0, n.x, 1e-9, "least overlap sideways, from A to B");
            Assert.AreEqual(0.4, depth, 1e-6, "1.0 + 0.9 - 1.5");
            Assert.IsFalse(Obb.Overlap(new double2(0, 0), f, 2.4f, 1.0f, new double2(1.5 + 0.4 + 1e-6, 0), f, 2.2f, 0.9f, out _, out _), "moved by the depth: apart");
        }

        [Test]
        public void AVehicleIsSolidWhileTouchingAndItsBoxHasAMargin()
        {
            var net = Straight(out _);
            var sim = new TrafficSim(net) { Density = 0f };
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 300, V = 0f, Type = 0, Factor = 1, Headway = 2 };
            sim.Pose(0, out var p, out var t, out _);
            var side = new double2(-t.y, t.x);
            var type = VehicleSheet.All[0];
            // Beside the vehicle, 5 cm closer than the bare body sizes allow: inside the margin, so it pushes.
            double gap = type.Width * 0.5 + 0.9 - 0.05;
            var obs = new List<TrafficObstacle> { new TrafficObstacle { Position = p + side * gap, Forward = t, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400 } };
            for (int k = 0; k < 3; k++)
            {
                sim.Step(1f / 30, new double2(0, 0), new double2(1, 0), obs);
                Assert.AreEqual(1, sim.Pushes.Count, "a push every step while touching, not only on the first");
                Assert.AreEqual(TrafficSim.ContactMargin + 0.05, sim.Pushes[0].Depth, 0.01);
                Assert.Greater(math.dot(sim.Pushes[0].Normal, side), 0.99, "out sideways, away from the vehicle");
            }
        }

        [Test]
        public void DeadEndsPark()
        {
            var net = Straight(out _);
            var sim = new TrafficSim(net) { Density = 0f };
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 1700, V = 20f, Type = 0, Factor = 1, Headway = 2 };
            for (int f = 0; f < 30 * 60; f++) sim.Step(1f / 30, new double2(1000, 500), new double2(1, 0), null);
            Assert.AreEqual(CarState.Parked, sim.Cars[0].State);
            Assert.LessOrEqual(sim.Cars[0].S, net.Lanes[lane].Length);
        }

        [Test]
        public void HourCurveIsLowAtNightAndPeaksInTheAfternoon()
        {
            Assert.Less(TrafficSim.HourFactor(3f), 0.15f);
            Assert.AreEqual(1f, TrafficSim.HourFactor(12f), 1e-4f);
            Assert.Greater(TrafficSim.HourFactor(16f), 1.5f);
        }
    }
}
