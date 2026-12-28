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
        static TrafficNet Grid(out RoadGraph g, string kind = "secondary", string maxspeed = null)
        {
            var d = new RoadGraphData();
            long id = 1;
            for (int k = 0; k < 5; k++)
            {
                var h = new List<double>(); var v = new List<double>();
                for (int m = 0; m < 5; m++) { h.Add(200 + 200 * m); h.Add(200 + 200 * k); v.Add(200 + 200 * k); v.Add(200 + 200 * m); }
                d.Ways.Add(Way(id++, kind, h.ToArray()));
                d.Ways.Add(Way(id++, kind, v.ToArray()));
                if (maxspeed != null) { d.Ways[d.Ways.Count - 1].Tags["maxspeed"] = maxspeed; d.Ways[d.Ways.Count - 2].Tags["maxspeed"] = maxspeed; }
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

        /// <summary>High beam on a dark, empty road; dipped for the player and for each other, by day and in town (owner 2026-12-27).</summary>
        [Test]
        public void TheTrafficDipsForWhomeverItMeets()
        {
            var net = Straight(out _); var sim = new TrafficSim(net) { Cap = 0, Dark = true };
            int lane = 0; for (int i = 0; i < net.Lanes.Count; i++) { net.Lanes[i].Pose(10f, out _, out var t); if (t.x > 0.9 && net.Lanes[i].Length > net.Lanes[lane].Length * 0.99f) { lane = i; break; } }
            var player = new List<TrafficObstacle> { new TrafficObstacle { Position = new double2(1900, 502), Forward = new double2(-1, 0), HalfLength = 2, HalfWidth = 1, Mass = 1400 } };
            void Put(float s) { sim.Clear(); sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, S = s, V = 20f, Next = -1, Prev = -1, Factor = 1f, Headway = 2f }; }
            bool High(float s, bool alone, bool dark)
            {
                sim.Dark = dark; Put(s); sim.Cap = 1;
                player[0] = new TrafficObstacle { Position = alone ? new double2(100, 5000) : player[0].Position, Forward = new double2(-1, 0), HalfLength = 2, HalfWidth = 1, Mass = 1400 };
                for (int i = 0; i < 40; i++) { sim.Step(1f / 60f, new double2(1000, 500), new double2(0, 1), player); }
                bool h = sim.Cars[0].High; player[0] = new TrafficObstacle { Position = new double2(1900, 502), Forward = new double2(-1, 0), HalfLength = 2, HalfWidth = 1, Mass = 1400 }; return h;
            }
            sim.Step(1f / 60f, new double2(1000, 500), new double2(0, 1), player);
            net.Lanes[lane].Pose(0f, out var p0, out _);
            Assert.IsTrue(High(200f, true, true), "alone in the dark"); Assert.IsFalse(High(200f, true, false), "by day");
            Assert.IsFalse(High((float)(1900 - 250 - p0.x), false, true), "the player 250 m ahead, coming"); Assert.IsTrue(High((float)(1900 - 500 - p0.x), false, true), "still 500 m off");
            Assert.IsTrue(sim.MeetsAny(new double2(p0.x + 1600, 502), new float2(-1, 0), false), "and the player dips for him");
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

        /// <summary>
        /// The odd cyclist and walker (owner 2026-12-25): the traffic never touches them, passes with room when nobody comes, waits behind them while somebody
        /// does, and goes back into its lane.
        /// </summary>
        [Test]
        public void TrafficGoesRoundPeopleOrWaitsBehindThem([Values(true, false)] bool oncoming, [Values(true, false)] bool cyclist)
        {
            var net = Straight(out var g);
            var sim = new TrafficSim(net) { Cap = 1 };
            int east = -1; for (int i = 0; i < net.Lanes.Count; i++) { net.Lanes[i].Pose(5f, out _, out var t); if (t.x > 0.9) east = i; }
            var lane = net.Lanes[east]; float half = lane.Link.Half;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = east, Next = -1, Prev = -1, S = 50f, V = 20f, Factor = 1f, Headway = 2f };
            double px = 300, speed = cyclist ? 5 : -1.4, py = cyclist ? 500 - half + 0.5 : 500 - half - 0.3;   // both on the right of the car's lane
            var type = VehicleSheet.All[0]; double nearest = 99, least = 99, over = 0; float passed = -1f;
            var other = new List<TrafficObstacle> { new TrafficObstacle { Position = new double2(-5000, 0), Forward = new double2(1, 0) }, default };
            for (int i = 0; i < 60 * 60; i++)
            {
                px += speed / 60;
                sim.People.Clear(); sim.People.Add(new TrafficPerson { Position = new double2(px, py), Velocity = new double2(speed, 0), HalfLength = cyclist ? 0.9f : 0.25f });
                // A queue comes the other way for the first 25 s.
                double ox = oncoming && i < 60 * 25 ? 0 : 1e6;
                sim.Pose(0, out var p, out _, out _);
                other[1] = new TrafficObstacle { Position = new double2(p.x + 30 + ox, 500 + half * 0.5), Velocity = new double2(-15, 0), Forward = new double2(-1, 0), HalfLength = 2, HalfWidth = 0.9f };
                sim.Step(1f / 60, new double2(p.x - 30, 500), new double2(1, 0), other);
                if (!sim.Cars[0].Alive) break;
                sim.Pose(0, out p, out var tan, out _);
                double along = math.abs(px - p.x) - type.Length * 0.5 - (cyclist ? 0.9 : 0.25), side = math.abs(py - p.y) - type.Width * 0.5 - 0.3;
                if (along < 0) nearest = math.min(nearest, side); else if (side < 0) least = math.min(least, along);
                if (oncoming && i < 60 * 25) over = math.max(over, p.y + type.Width * 0.5 - 500);
                if (passed < 0f && p.x > px + 6) passed = i / 60f;
            }
            TestContext.WriteLine($"beside by {nearest:0.00} m, never nearer behind than {least:0.0} m, past after {passed:0.0} s, over the middle {over:0.00} m");
            Assert.Greater(nearest, TrafficSim.PassRoomLeast * 0.7, "room beside them"); Assert.Greater(least, 0.5, "and never into their back");
            Assert.Greater(passed, 0f, "got by"); if (oncoming) { Assert.Less(over, 0.35, "not into the oncoming traffic"); }
            Assert.AreEqual(0f, sim.Cars[0].Dodge, 0.05f, "back in its lane");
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
                if (f == 85) { Assert.AreEqual(CarState.Crashed, sim.Cars[0].State); Assert.AreEqual(0f, sim.Cars[0].V, 1e-4f, "crashed vehicles stop"); }
            }
            Assert.AreEqual(1, hits, "one event per contact (the vehicle stops in the box; 2 s cooldown)");
            Assert.AreEqual(CarState.Driving, sim.Cars[0].State, "it had rolled past him: it drives on after a while");
        }

        /// <summary>28 Dec 2026: nose to nose after a hit both stood for good. The other one backs away after three seconds, not into somebody behind it, and drives on when the player is by.</summary>
        [Test]
        public void AfterAHitTheOtherCarGivesWay([Values(false, true)] bool somebodyBehind)
        {
            var net = Straight(out _); var sim = new TrafficSim(net) { Density = 0f }; int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            TrafficCar Car(int id, float s, float v) => new TrafficCar { Alive = true, Id = id, Lane = lane, Next = -1, Prev = -1, S = s, V = v, Type = 0, Factor = 1, Headway = 2 };
            sim.Cars[0] = Car(1, 300, 0f); if (somebodyBehind) sim.Cars[1] = Car(2, 293.5f, 0f);
            sim.Pose(0, out var p, out var t, out _); float half = VehicleSheet.All[0].Length * 0.5f;
            var obs = new List<TrafficObstacle> { new TrafficObstacle { Position = p + t * (half + 2.2), Forward = -t, Velocity = -t * 5, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1200 } };
            void Run(float seconds) { for (int f = 0; f < 30 * seconds; f++) sim.Step(1f / 30, p, t, obs); }
            Run(2f); Assert.AreEqual(CarState.Crashed, sim.Cars[0].State); Assert.AreEqual(300f, sim.Cars[0].S, 1f, "it waits first");
            Run(10f); if (somebodyBehind) Assert.AreEqual(300f, sim.Cars[0].S, 1f, "not into the one behind"); else Assert.That(300f - sim.Cars[0].S, Is.InRange(6f, 10f), "it has backed away and stands there");
            obs[0] = new TrafficObstacle { Position = p - t * 40, Forward = -t, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1200 };
            Run(4f); Assert.AreEqual(CarState.Driving, sim.Cars[0].State, "the player is by"); Assert.Greater(sim.Cars[0].V, 2f);
        }

        /// <summary>28 Dec 2026, Lillehammer: a car hit from behind started again, the player leaned on it at 0.5 km/h and that stopped it anew, every three seconds.</summary>
        [Test]
        public void ACarLeanedOnFromBehindDrivesOn()
        {
            var net = Straight(out _); var sim = new TrafficSim(net) { Density = 0f }; int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 300, V = 0f, Type = 0, Factor = 1, Headway = 2 }; sim.Pose(0, out var p, out var t, out _); float half = VehicleSheet.All[0].Length * 0.5f;
            var obs = new List<TrafficObstacle> { new TrafficObstacle { Position = p - t * (half + 2.2), Forward = t, Velocity = t * 5, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1200 } };
            sim.Step(1f / 30, p, t, obs); Assert.AreEqual(1, sim.Hits.Count, "a real hit stops it"); int hits = 0;
            for (int f = 0; f < 30 * 8; f++) { sim.Pose(0, out p, out t, out _); obs[0] = new TrafficObstacle { Position = p - t * (half + 2.2), Forward = t, Velocity = t * (sim.Cars[0].V + 0.3), HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1200 }; sim.Step(1f / 30, p, t, obs); hits += sim.Hits.Count; }
            Assert.AreEqual(0, hits); Assert.Greater(sim.Cars[0].V, 3f, "after the wait it is off");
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
            /// <summary>The eastbound lane of <see cref="Straight"/> and a signal plant with one eastbound stop line at E = 1300 (offset 0, group 0).</summary>
        static (int lane, TrafficPlant plant) SignalOnStraight(TrafficNet net)
        {
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            var plant = new TrafficPlant { Id = 1, Kind = PlantKind.Cycle, Centre = new double2(1310, 500), Offset = 0 };
            plant.Lines.Add(new StopLine { Point = new double2(1300, 500), Dir = new double2(1, 0), Half = 7, Group = 0 });
            return (lane, plant);
        }

        [Test]
        public void RedStopsBeforeTheLineAndGreenGoes()
        {
            var net = Straight(out _, maxspeed: "50");
            var (lane, plant) = SignalOnStraight(net);
            var sim = new TrafficSim(net) { Density = 0f };
            sim.Plants.Add(plant);
            sim.SignalTime = 22.6;   // group 0 red from 22.5 until 50, red+amber to 51.5, then green
            Assert.AreEqual(SignalState.Red, SignalCycle.Vehicle(0, 0, sim.SignalTime));
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 1000, V = 14f, Type = 0, Factor = 1, Headway = 2 };
            float half = VehicleSheet.All[0].Length * 0.5f;
            bool stopped = false; double crossedAt = -1;
            for (int f = 0; f < 30 * 40; f++)
            {
                sim.Step(1f / 30, new double2(1000, 500), new double2(1, 0), null);
                sim.SignalTime += 1.0 / 30;
                sim.Pose(0, out var p, out _, out _);
                double front = p.x + half;
                if (crossedAt < 0 && front >= 1300) crossedAt = sim.SignalTime;
                if (sim.Cars[0].V < 0.1f && front < 1300 && front > 1300 - 6) stopped = true;
            }
            Assert.IsTrue(stopped, "waited at the line, within 6 m of it");
            Assert.Greater(crossedAt, 51.5 - 1e-3, "crossed only on green");
            Assert.Less(crossedAt, 60, "and went when it turned green");
        }

        [Test]
        public void AmberStopsOnlyThoseWhoCanStop()
        {
            var net = Straight(out _, maxspeed: "50");
            var (lane, plant) = SignalOnStraight(net);
            float half = VehicleSheet.All[0].Length * 0.5f;
            // Amber from 19.5 to 22.5 s (group 0, offset 0): far enough to stop comfortably → stops; too close → clears on amber.
            foreach (var (gapToLine, expectStop) in new[] { (80f, true), (12f, false) })
            {
                var sim = new TrafficSim(net) { Density = 0f };
                sim.Plants.Add(plant);
                sim.SignalTime = 19.6;
                Assert.AreEqual(SignalState.Amber, SignalCycle.Vehicle(0, 0, sim.SignalTime));
                net.Lanes[lane].Pose(0, out var p0, out _);
                float s = (float)(1300 - p0.x) - half - gapToLine;
                sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = s, V = 13.5f, Type = 0, Factor = 1, Headway = 2 };
                bool crossedOnRed = false, crossed = false;
                for (int f = 0; f < 30 * 10; f++)
                {
                    sim.Step(1f / 30, new double2(1000, 500), new double2(1, 0), null);
                    sim.SignalTime += 1.0 / 30;
                    sim.Pose(0, out var p, out _, out _);
                    if (!crossed && p.x + half >= 1300) { crossed = true; crossedOnRed = SignalCycle.MustStop(plant, 0, sim.SignalTime, 0); }
                }
                Assert.AreEqual(!expectStop, crossed, $"{gapToLine} m from the line at amber");
                Assert.IsFalse(crossedOnRed, "never over the line on red");
            }
        }

        [Test]
        public void TownStreetsCarryThreeTimesTheClassDensity()
        {
            var town = Straight(out _, maxspeed: "50");
            var rural = Straight(out _, maxspeed: "80");
            Assert.IsTrue(TrafficSim.TownStreet(town.Lanes[0].Link));
            Assert.IsFalse(TrafficSim.TownStreet(rural.Lanes[0].Link));
            Assert.AreEqual(TrafficSim.TownFactor * TrafficSim.KOf(rural.Lanes[0].Link), TrafficSim.KOf(town.Lanes[0].Link), 1e-4f);
            Assert.IsFalse(TrafficSim.TownStreet(new RoadLink { Kmh = 50, RoadClass = 0 }), "trunk roads keep their own (already high) density");
            Assert.IsFalse(TrafficSim.TownStreet(new RoadLink { Kmh = 0, RoadClass = 4 }), "an untagged minor road is rural");
        }

        /// <summary>The mean number of vehicles within <paramref name="radius"/> m of the player over the last half of <paramref name="seconds"/>.</summary>
        static float MeanNear(TrafficNet net, int cap, float density, float seconds, float reach = TrafficSim.SpawnMax, float radius = 300f)
        {
            var sim = new TrafficSim(net) { Density = density, Cap = cap, Reach = reach };
            var player = new double2(600, 600);
            double sum = 0; int n = 0;
            for (int f = 0; f < seconds * 20; f++)
            {
                sim.Step(1f / 20, player, new double2(1, 0), null);
                if (f < seconds * 10) continue;
                int near = 0;
                for (int i = 0; i < TrafficSim.Capacity; i++)
                {
                    if (!sim.Cars[i].Alive) continue;
                    sim.Pose(i, out var p, out _, out _);
                    if (math.distance(p, player) <= radius) near++;
                }
                sum += near; n++;
            }
            return (float)(sum / n);
        }

        [Test]
        public void RushHourTownStreetHasCarsInViewAtEveryLadderStep()
        {
            // A town grid of 50 km/h secondary streets at 16:30 on a weekday, the player in the middle. At every QUALITY step, on desktop and
            // on the phone budget, cars pass within 300 m (a car in view); the town streets are clearly busier than the same grid untagged.
            var town = Grid(out _, maxspeed: "50");
            float rush = TrafficSim.HourFactor(16.5f);
            foreach (bool phone in new[] { false, true })
                foreach (int step in new[] { 0, (int)Rally.Core.QualityFeature.FullTraffic + 1, Rally.Core.QualityLadder.Steps })
                {
                    var lim = Rally.Gameplay.GameController.TrafficLimits(Rally.Gameplay.TrafficLevel.Normal, phone, step);
                    Assert.GreaterOrEqual(MeanNear(town, lim.cap, rush, 120f, lim.reach), 1.5f, $"phone {phone}, step {step}, cap {lim.cap}");
                }
            var rural = Grid(out _);
            float tn = MeanNear(town, 32, rush, 120f), rn = MeanNear(rural, 32, rush, 120f);
            Assert.Greater(tn, 1.5f * rn, $"town ×3 (town {tn:0.0}, untagged {rn:0.0} within 300 m)");
        }
            [Test]
        public void MooseInTheLaneStopsTheTrafficWithNoContact()
        {
            // Plan P2: an animal standing in the lane is a leader (an obstacle after the player, which alone can be a contact).
            var net = Straight(out _);
            var sim = new TrafficSim(net) { Density = 0f };
            int lane = -1;
            for (int i = 0; i < net.Lanes.Count; i++) if (net.Lanes[i].Link.Points[0].x < 200) lane = i;
            sim.Cars[0] = new TrafficCar { Alive = true, Id = 1, Lane = lane, Next = -1, Prev = -1, S = 600, V = 22f, Type = 0, Factor = 1, Headway = 2 };
            net.Lanes[lane].Pose(750, out var mp, out _);
            var obs = new List<TrafficObstacle>
            {
                new TrafficObstacle { Position = new double2(100, 900), Forward = new double2(1, 0), HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400 },
                new TrafficObstacle { Position = mp, Forward = new double2(0, 1), HalfLength = 1.3f, HalfWidth = 1.3f, Mass = 400 },
            };
            for (int f = 0; f < 30 * 30; f++)
            {
                sim.Step(1f / 30, new double2(1000, 500), new double2(1, 0), obs);
                Assert.AreEqual(0, sim.Hits.Count);
            }
            Assert.Less(sim.Cars[0].V, 0.1f, "stopped for the moose");
            Assert.Greater(750 - sim.Cars[0].S, 1.3f + VehicleSheet.All[0].Length * 0.5f, "short of it");
        }
    }
}
