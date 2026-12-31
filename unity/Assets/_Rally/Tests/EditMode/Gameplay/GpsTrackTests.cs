using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Gameplay
{
    /// <summary>
    /// GPS tracking mode (tasks/plan_20261226_gps_tracking.md): made-up drives over made-up roads, their positions spoilt as a phone's are (an error that
    /// wanders over half a minute, some noise each second, a course and a speed a little off, 0.1-0.4 s late, once a second), followed at 30 frames a
    /// second. Measured against the real car at the moment drawn (the car is drawn <see cref="GpsFollower.Lag"/> s behind).
    /// </summary>
    public class GpsTrackTests
    {
        static RoadWay Way(long id, string kind, string tags, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            foreach (var t in tags.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) { var kv = t.Split('='); w.Tags[kv[0]] = kv[1]; }
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static RoadGraph Graph(params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways);
            var g = new RoadGraph();
            foreach (var w in ways) foreach (var n in w.Nodes) { var k = TileKey.At(TileKind.Coarse, n); if (!g.HasTile(k)) g.SetTile(k, d, _ => 100f); }
            return g;
        }

        /// <summary>The real car: where it is, how fast, which way (OSM id) it is on (0: none), every 0.1 s.</summary>
        sealed class Drive
        {
            public readonly List<double2> P = new List<double2>();
            public readonly List<double> V = new List<double>();
            public readonly List<long> Id = new List<long>();
            public int Count => P.Count;

            public void Stand(double seconds) { for (int i = 0; i < seconds * 10; i++) { P.Add(P[P.Count - 1]); V.Add(0); Id.Add(Id[Id.Count - 1]); } }

            /// <summary>Along a line (points and the way each piece belongs to) at up to <paramref name="speed"/> m/s, from and to the given speeds, 2 m/s² either way.</summary>
            public void Along(List<(double2 p, long id)> line, Func<double, double> speed, double from, double to)
            {
                var s = new double[line.Count];
                for (int i = 1; i < s.Length; i++) s[i] = s[i - 1] + math.distance(line[i].p, line[i - 1].p);
                double end = s[s.Length - 1], x = 0, v = from; int k = 0;
                while (x < end - 0.05)
                {
                    double want = math.min(speed(x), math.sqrt(to * to + 4 * (end - x)));
                    for (double a = 5; a < 200; a += 5) if (x + a < end) want = math.min(want, math.sqrt(math.pow(speed(x + a), 2) + 4 * a));
                    v = math.max(0.4, v + math.clamp(want - v, -0.3, 0.2));
                    x = math.min(end, x + v * 0.1);
                    while (k < s.Length - 2 && s[k + 1] < x) k++;
                    P.Add(math.lerp(line[k].p, line[k + 1].p, (x - s[k]) / math.max(1e-6, s[k + 1] - s[k]))); V.Add(v); Id.Add(line[k + 1].id);
                }
            }
        }

        /// <summary>The right-hand lane along ways of the graph, from node to node (east, north).</summary>
        static List<(double2, long)> Lane(RoadGraph g, params double[] nodes)
        {
            var line = new List<(double2, long)>();
            for (int i = 0; i + 3 < nodes.Length; i += 2)
            {
                // One way from node to node (it may be cut where two map regions meet).
                long at = RoadGraph.NodeKey(new Utm33(nodes[i], nodes[i + 1])), to = RoadGraph.NodeKey(new Utm33(nodes[i + 2], nodes[i + 3]));
                var links = new List<RoadLink>();
                foreach (var o in g.LinksFrom(at))
                {
                    links.Clear();
                    for (var l = o; l != null && l.Oneway >= 0;)
                    {
                        links.Add(l);
                        if (l.To == to || links.Count > 9) break;
                        RoadLink n = null;
                        foreach (var x in g.LinksFrom(l.To)) if (x.Id == l.Id && x.To != l.From) n = x;
                        l = n;
                    }
                    if (links.Count > 0 && links[links.Count - 1].To == to) break;
                    links.Clear();
                }
                Assert.Greater(links.Count, 0, $"no way from ({nodes[i]}, {nodes[i + 1]}) to ({nodes[i + 2]}, {nodes[i + 3]})");
                for (int j = 0; j < links.Count; j++)
                {
                    var k = new GpsLink(links[j]);
                    double cutA = i > 0 && j == 0 ? 3 : 0, cutB = i + 5 < nodes.Length && j == links.Count - 1 ? 3 : 0;   // round the corner, not into it
                    for (double s = cutA; s <= k.Length - cutB; s += 2) { k.Pose(s, k.Lane, out var p, out _); line.Add((p, links[j].Id)); }
                }
            }
            return line;
        }

        struct Score
        {
            /// <summary>Shares of the time: on the right way (or within 10 m of a point where it turns into the next), more than 15 m from where the car was.</summary>
            public double Right, Far;
            public double SideMean, Side95, LongMean, Long95, YawMean, MaxStep;
            public int Jumps, Wrong;
            public override string ToString() => FormattableString.Invariant(
                $"right road {Right * 100:0.0} %, sideways {SideMean:0.0} m (95 %: {Side95:0.0}), lengthwise {LongMean:0.0} m (95 %: {Long95:0.0}), course {YawMean:0.0}°, jumps {Jumps}, most in a frame beyond its speed {MaxStep:0.00} m");
        }

        static double Gauss(ref RallyRandom r) => math.sqrt(-2 * math.log(math.max(1e-9, r.NextFloat()))) * math.cos(2 * math.PI_DBL * r.NextFloat());

        /// <param name="error">the typical distance (m, root mean square) of a position from the car</param>
        /// <param name="lost">seconds of the drive without a signal</param>
        static Score Follow(RoadGraph g, Drive car, double error, ulong seed, Func<double, bool> lost = null, bool bare = false, Action<double, GpsPose> see = null, double from = 10)
        {
            var r = new RallyRandom(seed);
            var f = new GpsFollower(g);
            double axis = error / math.sqrt(2), slow = axis * math.sqrt(0.85), fast = axis * math.sqrt(0.15);
            var drift = new double2(Gauss(ref r), Gauss(ref r)) * slow;
            const double dt = 1 / 30.0;
            double end = (car.Count - 1) * 0.1, nextFix = 0.2;
            var come = new Queue<(double at, GpsFix f)>();
            var side = new List<double>(); var along = new List<double>();
            double yaw = 0; int right = 0, far = 0, n = 0, jumps = 0; double most = 0;
            var last = default(GpsPose);
            double2 At(double t) { double x = math.clamp(t * 10, 0, car.Count - 1.001); int i = (int)x; return math.lerp(car.P[i], car.P[i + 1], x - i); }
            for (double now = 0; now < end; now += dt)
            {
                if (now >= nextFix)
                {
                    int i = math.min((int)(nextFix * 10), car.Count - 1);
                    double a = math.exp(-1 / 25.0);
                    drift = drift * a + new double2(Gauss(ref r), Gauss(ref r)) * slow * math.sqrt(1 - a * a);
                    double v = car.V[i];
                    double2 was = At(nextFix - 0.6), w = At(nextFix) - was;
                    double course = math.atan2(w.x, w.y) + math.radians(3) * Gauss(ref r) + 0.4 / math.max(v, 1) * Gauss(ref r);
                    var fix = new GpsFix
                    {
                        Time = nextFix, P = At(nextFix) + drift + new double2(Gauss(ref r), Gauss(ref r)) * fast, Accuracy = error * (0.8 + 0.5 * r.NextFloat()),
                        Speed = bare ? double.NaN : math.max(0, v + (v > 0 ? 0.3 : 0.1) * Gauss(ref r)), Course = bare || v < 1 ? double2.zero : new double2(math.sin(course), math.cos(course)),
                    };
                    if (lost == null || !lost(nextFix)) come.Enqueue((nextFix + 0.1 + 0.3 * r.NextFloat(), fix));
                    nextFix += 1;
                }
                while (come.Count > 0 && come.Peek().at <= now) f.Take(come.Dequeue().f);
                var p = f.Update(now, dt);
                if (!p.Valid) continue;
                see?.Invoke(now, p);
                if (p.Jump) jumps++;
                else if (last.Valid) most = math.max(most, math.distance(p.P, last.P) - p.Speed * dt);
                last = p;
                if (now < from) continue;
                double then = now - GpsFollower.Lag;
                int k = math.clamp((int)(then * 10), 1, car.Count - 2);
                double2 real = At(then), d = p.P - real, dir = math.normalizesafe(car.P[math.min(k + 5, car.Count - 1)] - car.P[math.max(0, k - 5)], new double2(math.sin(p.Yaw), math.cos(p.Yaw)));
                n++;
                bool ok = (p.OnRoad ? p.Link.Id : 0) == car.Id[k];
                for (int j = k; !ok && j < car.Count && math.distance(car.P[j], real) < 10; j++) ok = (p.OnRoad ? p.Link.Id : 0) == car.Id[j];
                for (int j = k; !ok && j >= 0 && math.distance(car.P[j], real) < 10; j--) ok = (p.OnRoad ? p.Link.Id : 0) == car.Id[j];
                if (ok) right++;
                if (math.length(d) > 15) far++;
                along.Add(math.abs(math.dot(d, dir))); side.Add(math.abs(d.x * -dir.y + d.y * dir.x));
                yaw += math.degrees(math.acos(math.clamp(math.dot(dir, new double2(math.sin(p.Yaw), math.cos(p.Yaw))), -1, 1)));
            }
            double Mean(List<double> l) { double s = 0; foreach (var x in l) s += x; return s / l.Count; }
            double P95(List<double> l) { l.Sort(); return l[(int)(0.95 * (l.Count - 1))]; }
            return new Score { Right = right / (double)n, Far = far / (double)n, SideMean = Mean(side), Side95 = P95(side), LongMean = Mean(along), Long95 = P95(along), YawMean = yaw / n, Jumps = jumps, MaxStep = most };
        }

        /// <summary>One drive at errors of 5, 10 and 15 m, eight drives of noise each; the mean of the scores, the worst share.</summary>
        static Score[] Many(string name, RoadGraph g, Drive car, Func<double, bool> lost = null, bool bare = false, double from = 10)
        {
            var o = new Score[3];
            for (int e = 0; e < 3; e++)
            {
                double err = 5 + 5 * e, least = 1; const int runs = 8;
                var m = new Score();
                for (ulong s = 1; s <= runs; s++)
                {
                    var x = Follow(g, car, err, s * 7919 + (ulong)e, lost, bare, null, from);
                    m.Right += x.Right / runs; m.Far += x.Far / runs; m.SideMean += x.SideMean / runs; m.Side95 += x.Side95 / runs; m.LongMean += x.LongMean / runs; m.Long95 += x.Long95 / runs; m.YawMean += x.YawMean / runs;
                    m.Jumps += x.Jumps; m.MaxStep = math.max(m.MaxStep, x.MaxStep); least = math.min(least, x.Right);
                }
                o[e] = m;
                TestContext.WriteLine(FormattableString.Invariant($"gps {name}{(bare ? " (positions only)" : "")}, error {err:0} m: {m}, worst drive {least * 100:0} %"));
            }
            return o;
        }

        static RoadGraph Town()
        {
            var ways = new List<RoadWay>(); long id = 1;
            for (int i = 0; i <= 6; i++)
            {
                var ew = new List<double>(); var ns = new List<double>();
                for (int j = 0; j <= 6; j++) { ew.Add(1000 + 80 * j); ew.Add(1000 + 80 * i); ns.Add(1000 + 80 * i); ns.Add(1000 + 80 * j); }
                ways.Add(Way(id++, "residential", "width=7", ew.ToArray())); ways.Add(Way(id++, "residential", "width=7", ns.ToArray()));
            }
            return Graph(ways.ToArray());
        }

        static Drive TownDrive(RoadGraph g, bool lights)
        {
            var d = new Drive();
            // 80 m blocks: east, north, east, north, west, north, with turns at 6 m/s.
            double[] a = { 1000, 1000, 1080, 1000, 1160, 1000, 1240, 1000, 1240, 1080, 1240, 1160, 1320, 1160, 1320, 1240 };
            double[] b = { 1320, 1240, 1320, 1320, 1240, 1320, 1160, 1320, 1080, 1320, 1080, 1400, 1080, 1480, 1160, 1480, 1240, 1480, 1320, 1480 };
            double Turns(double x) => math.abs(x % 80 - 40) > 32 ? 7 : 12;
            d.Along(Lane(g, a), Turns, 5, lights ? 0 : 7);
            if (lights) d.Stand(45);
            d.Along(Lane(g, b), Turns, lights ? 0 : 7, 3);
            return d;
        }

        [Test]
        public void TownGrid()
        {
            var g = Town();
            var s = Many("town grid of 80 m blocks", g, TownDrive(g, false));
            Assert.Greater(s[0].Right, 0.95); Assert.Greater(s[1].Right, 0.9);
        }

        [Test]
        public void TownGridWithPositionsOnly()
        {
            var g = Town();
            var s = Many("town grid of 80 m blocks", g, TownDrive(g, false), null, true);
            Assert.Greater(s[0].Right, 0.85);
        }

        [Test]
        public void StandingAtLightsTheCarStands()
        {
            var g = Town(); var car = TownDrive(g, true);
            int stop = 0; while (car.V[stop] > 0) stop++;
            double t0 = stop * 0.1 + GpsFollower.Lag + 4, t1 = t0 + 38;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                double2 a = default; double moved = 0; bool has = false;
                Follow(g, car, 10, seed, null, false, (t, p) => { if (t < t0 || t > t1) return; if (!has) { a = p.P; has = true; } moved = math.max(moved, math.distance(p.P, a)); });
                Assert.Less(moved, 0.5, $"drive {seed}: a car at the lights stands still");
            }
            Many("standing 45 s at lights", g, car);
        }

        static RoadGraph Motorway() => Graph(
            Way(1, "motorway", "oneway=yes lanes=2 width=9", 1000, 1000, 1400, 1000, 3000, 1000, 5000, 1000),
            Way(2, "motorway", "oneway=yes lanes=2 width=9", 5000, 1022, 3000, 1022, 1000, 1022),
            Way(3, "secondary", "width=7", 1000, 975, 3000, 975, 5000, 975),                       // an old road 25 m beside it
            Way(4, "motorway_link", "oneway=yes width=5", 3000, 1000, 3100, 997, 3200, 990, 3300, 978, 3380, 950, 3400, 900, 3400, 800),   // off to the right, over the old road
            Way(5, "tertiary", "width=6", 3400, 800, 3800, 800));

        [Test]
        public void MotorwayWithARoadBesideIt()
        {
            var g = Motorway();
            var d = new Drive(); d.Along(Lane(g, 1000, 1000, 3000, 1000, 5000, 1000), _ => 28, 28, 28);
            var s = Many("motorway, a road 25 m beside it", g, d);
            Assert.Greater(s[0].Right, 0.97); Assert.Greater(s[1].Right, 0.95);
            d = new Drive(); d.Along(Lane(g, 1000, 975, 5000, 975), _ => 21, 21, 21);
            s = Many("the road beside the motorway", g, d);
            Assert.Greater(s[0].Right, 0.97);
        }

        [Test]
        public void SlipRoad()
        {
            var g = Motorway();
            var d = new Drive(); d.Along(Lane(g, 1000, 1000, 3000, 1000, 3400, 800, 3800, 800), x => x < 2150 ? 28 : 14, 28, 10);
            var s = Many("off a motorway by a slip road", g, d);
            Assert.Greater(s[0].Right, 0.93);
        }

        [Test]
        public void Roundabout()
        {
            var ring = new List<double>();
            for (int i = 0; i <= 24; i++) { double a = i * math.PI_DBL / 12; ring.Add(2000 + 18 * math.cos(a)); ring.Add(2000 + 18 * math.sin(a)); }
            ring[48] = ring[0]; ring[49] = ring[1];
            var g = Graph(Way(9, "secondary", "junction=roundabout width=7", ring.ToArray()),
                Way(1, "secondary", "width=7", 1500, 2000, 1982, 2000), Way(2, "secondary", "width=7", 2018, 2000, 2500, 2000),
                Way(3, "secondary", "width=7", 2000, 2018, 2000, 2500), Way(4, "secondary", "width=7", 2000, 1982, 2000, 1500));
            var d = new Drive();
            // In from the west, round past the south and east arms, out to the north.
            d.Along(Lane(g, 1500, 2000, 1982, 2000, 2000, 1982, 2018, 2000, 2000, 2018, 2000, 2500), x => x > 465 && x < 580 ? 8 : 17, 17, 17);
            var s = Many("roundabout, left through it", g, d);
            Assert.Greater(s[0].Right, 0.9);
        }

        /// <summary>Over the motorway on a bridge and along it under another: neither is hopped to. (No bridge tag: the piers' table needs Unity; what counts is that they do not meet.)</summary>
        [Test]
        public void BridgesOverTheMotorway()
        {
            var g = Graph(Way(1, "motorway", "oneway=yes lanes=2 width=9", 1000, 1000, 2000, 1000, 3000, 1000), Way(2, "motorway", "oneway=yes lanes=2 width=9", 3000, 1022, 2000, 1022, 1000, 1022),
                Way(5, "tertiary", "width=6", 1500, 500, 1500, 900), Way(6, "tertiary", "width=6 layer=1", 1500, 900, 1500, 1120), Way(7, "tertiary", "width=6", 1500, 1120, 1500, 1500),
                Way(8, "tertiary", "width=6 layer=1", 1900, 900, 2300, 1120));   // at a sharp angle
            var d = new Drive(); d.Along(Lane(g, 1500, 500, 1500, 900, 1500, 1120, 1500, 1500), _ => 16, 16, 16);
            var s = Many("a bridge over a motorway", g, d);
            Assert.Greater(s[0].Right, 0.97); Assert.Greater(s[1].Right, 0.95);
            d = new Drive(); d.Along(Lane(g, 1000, 1000, 3000, 1000), _ => 28, 28, 28);
            s = Many("a motorway under two bridges", g, d);
            Assert.Greater(s[0].Right, 0.97); Assert.Greater(s[1].Right, 0.95);
        }

        static RoadGraph Tunnel() => Graph(
            Way(1, "primary", "width=7", 1000, 1000, 2000, 1000),
            Way(2, "primary", "width=7 tunnel=yes layer=-1", 2000, 1000, 3000, 1200, 4000, 1100, 4900, 1000),
            Way(3, "primary", "width=7", 4900, 1000, 6500, 1000),
            Way(4, "tertiary", "width=6", 2000, 1000, 2100, 900, 3000, 800, 4000, 850, 4800, 900, 4900, 1000));   // the old road round the outside

        [Test]
        public void TunnelOfThreeKilometres()
        {
            var g = Tunnel();
            var d = new Drive(); d.Along(Lane(g, 1000, 1000, 2000, 1000, 4900, 1000, 6500, 1000), x => x < 1000 ? 22 : x < 2500 ? 21 : 23, 22, 22);
            int a = 0; while (d.Id[a] != 2) a++;
            int b = a; while (d.Id[b] == 2) b++;
            var s = Many("tunnel of 3 km (no signal from 1 s before it to 4 s after)", g, d, t => t > a * 0.1 - 1 && t < b * 0.1 + 4);
            Assert.Greater(s[0].Right, 0.9); Assert.AreEqual(8, s[0].Jumps, "only the first position is a jump");
        }

        /// <summary>The real car goes at 60 in the tunnel instead of 80: the drawn one is far ahead when the signal is back, and is put right.</summary>
        [Test]
        public void SlowerInTheTunnel()
        {
            var g = Tunnel();
            var d = new Drive(); d.Along(Lane(g, 1000, 1000, 2000, 1000, 4900, 1000, 6500, 1000), x => x < 1000 ? 22 : x < 3920 ? 16.5 : 23, 22, 22);
            int a = 0; while (d.Id[a] != 2) a++;
            int b = a; while (d.Id[b] == 2) b++;
            for (ulong seed = 1; seed <= 8; seed++)
            {
                double late = 0; double from = b * 0.1 + 19; int jumps = 0;
                Follow(g, d, 10, seed, t => t > a * 0.1 - 1 && t < b * 0.1 + 4, false, (t, p) =>
                {
                    if (p.Jump) jumps++;
                    if (t > from && t < d.Count * 0.1 - 1) late = math.max(late, math.distance(p.P, d.P[(int)((t - GpsFollower.Lag) * 10)]));
                });
                Assert.LessOrEqual(jumps, 2); Assert.Less(late, 45, $"drive {seed}: back at the real car 15 s after the signal");
            }
        }

        /// <summary>The LOG while the mode is on tells nothing closer than 0.01° (about 1 km) of where the player is.</summary>
        [Test]
        public void TheLogDoesNotTellThePlace()
        {
            Assert.AreEqual("a site at 63.41,10.39, 120 m", GpsLog.WithoutPlace("a site at 63.41234,10.39876, 120 m"));
            Assert.AreEqual("near 63.41, 10.40, accuracy about 8 m", GpsLog.WithoutPlace("near 63.41, 10.40, accuracy about 8 m"));
            Assert.AreEqual("overlay: Coarse(place) speed cameras: 2 boxes", GpsLog.WithoutPlace("overlay: Coarse(1112,27466) speed cameras: 2 boxes"));
            Assert.AreEqual("roads 12 for (place) +888 m", GpsLog.WithoutPlace("roads 12 for " + BundleSource.Where(new Bounds25833(-11890, 6565898, -11002, 6566786))));
            Assert.AreEqual("at (place), (place)", GpsLog.WithoutPlace("at " + new Utm33(269712.3, 7037654.9) + ", way 41361089"));
            string own = "gps: on, following on the road; matched to a primary, 62 km/h; position 0.8 s old, accuracy 8 m; 30 come, 1 not used";
            Assert.AreEqual(own, GpsLog.WithoutPlace(own));
        }

        [Test]
        public void TheLogSaysWhatTheModeDoes()
        {
            var road = new GpsPose { Valid = true, OnRoad = true }; var tube = road; tube.Tunnel = true; var field = new GpsPose { Valid = true };
            Assert.AreEqual("waiting for the first position", GpsLog.State(false, false, false, double.PositiveInfinity, false, default));
            Assert.AreEqual("no position good enough for a road yet", GpsLog.State(true, false, false, 1, false, default));
            Assert.AreEqual("following on the road", GpsLog.State(true, false, false, 1, false, road));
            Assert.AreEqual("following off the roads", GpsLog.State(true, false, false, 1, false, field));
            StringAssert.Contains("no signal", GpsLog.State(true, false, false, 10, false, road));
            StringAssert.Contains("tunnel", GpsLog.State(true, false, false, 90, false, tube));
            Assert.AreEqual("following on the road", GpsLog.State(true, false, false, 60, true, road), "a phone in a standing car may say nothing new");
        }

        /// <summary>The game's traffic: a slower car ahead in our lane speeds up, one we would be inside leaves, the oncoming one stays.</summary>
        [Test]
        public void TheTrafficMakesWay()
        {
            var g = Graph(Way(1, "secondary", "width=8", 1000, 1000, 2000, 1000));
            var net = new Rally.Traffic.TrafficNet(); net.Build(g);
            int east = net.Lanes.FindIndex(l => l.Link.Points[0].x < 1500), west = net.Lanes.FindIndex(l => l.Link.Points[0].x > 1500);
            var sim = new Rally.Traffic.TrafficSim(net);
            Rally.Traffic.TrafficCar Car(int lane, float s) => new Rally.Traffic.TrafficCar { Alive = true, Lane = lane, Next = -1, Prev = -1, S = s, V = 10 };
            sim.Cars[0] = Car(east, 530); sim.Cars[1] = Car(east, 503); sim.Cars[2] = Car(west, 495);
            sim.MakeWay(new double2(1500, 998), new double2(1, 0), 25);
            Assert.IsTrue(sim.Cars[0].Alive); Assert.Greater(sim.Cars[0].V, 25f);
            Assert.IsFalse(sim.Cars[1].Alive); Assert.IsTrue(sim.Cars[2].Alive, "the oncoming one passes by");
        }

        [Test]
        public void TheLinkAsksForTheMode()
        {
            Assert.AreEqual(1, GameController.NextMode(0, 1)); Assert.AreEqual(2, GameController.NextMode(1, 1)); Assert.AreEqual(0, GameController.NextMode(2, 1)); Assert.AreEqual(2, GameController.NextMode(0, -1));   // FREE, RACE, FOLLOW GPS
            Assert.IsTrue(GameController.GpsFromQuery("?mode=gps")); Assert.IsFalse(GameController.GpsFromQuery("?mode=race"));
            Assert.IsTrue(GameController.GpsFromQuery("?car=porsche&track=gps")); Assert.IsFalse(GameController.GpsFromQuery("?track=gpsx")); Assert.IsFalse(GameController.GpsFromQuery(null));
            Assert.IsTrue(ShareLinks.StartsHere("?track=gps"), "no stage: it starts where the player is");
        }

        /// <summary>The real car is suddenly 700 m further on: one leap, to where it is, not to somewhere between and after it at twice the speed.</summary>
        [Test]
        public void ALeapGoesToWhereTheRealCarIs()
        {
            var f = new GpsFollower(Graph(Way(1, "secondary", "width=7", 1000, 1000, 3000, 1000)));
            int leaps = 0; GpsPose p = default; int next = 0;
            double Real(double t) => 1100 + 14 * t + (t >= 20 ? 700 : 0);
            for (double now = 0; now < 30; now += 1 / 30.0)
            {
                if (now >= next + 0.2) { f.Take(new GpsFix { Time = next, P = new double2(Real(next), 998), Accuracy = 6, Speed = 14, Course = new double2(1, 0) }); next++; }
                p = f.Update(now, 1 / 30.0);
                if (p.Jump) leaps++;
                if (now > 26) Assert.Less(p.Speed, 17f);
            }
            Assert.AreEqual(2, leaps, "the first position, and the leap"); Assert.AreEqual(Real(30 - GpsFollower.Lag), p.P.x, 8);
        }

        /// <summary>Drawn for the first time 8 s after its first fix, as after a load: at the real car, at its speed.</summary>
        [Test]
        public void FirstDrawnLateItIsWhereTheRealCarIs()
        {
            var f = new GpsFollower(Graph(Way(1, "secondary", "width=7", 1000, 1000, 3000, 1000)));
            for (int t = 0; t <= 8; t++) f.Take(new GpsFix { Time = t, P = new double2(1100 + 20 * t, 998), Accuracy = 6, Speed = 20, Course = new double2(1, 0) });
            var p = f.Update(8.2, 1 / 30.0);
            Assert.IsTrue(p.Jump); Assert.AreEqual(1100 + 20 * (8.2 - GpsFollower.Lag), p.P.x, 6); Assert.AreEqual(20f, p.Speed, 2f);
        }

        /// <summary>A minute without a signal on a car park, and it is back on a road 400 m away: the road at once, not after the old guesses have faded.</summary>
        [Test]
        public void AfterAGapOffTheRoadsItStartsAfresh()
        {
            var f = new GpsFollower(Graph(Way(1, "secondary", "width=7", 1000, 1000, 2000, 1000))) { Heading = 1 };
            GpsFix At(double t, double x, double y, double v) => new GpsFix { Time = t, P = new double2(x, y), Accuracy = 6, Speed = v, Course = new double2(v > 0 ? 1 : 0, 0) };
            f.Take(At(1, 1200, 1300, 0));
            var p = f.Update(1.5, 0.03);
            Assert.IsFalse(p.OnRoad); Assert.AreEqual(1f, p.Yaw, 1e-3f, "it faces as told until it moves");
            f.Take(At(61, 1600, 998, 15)); f.Take(At(62, 1615, 998, 15));
            Assert.IsTrue(f.Update(62.5, 0.03).OnRoad);
        }

        [Test]
        public void StrayAndRepeatedPositionsAreDropped()
        {
            var f = new GpsFilter();
            GpsFix At(double t, double x, double acc = 8) => new GpsFix { Time = t, P = new double2(x, 0), Accuracy = acc, Speed = 20, Course = new double2(1, 0) };
            var a = At(0, 0); Assert.IsTrue(f.Take(ref a));
            a = At(1, 20); Assert.IsTrue(f.Take(ref a));
            a = At(2, 20); Assert.IsFalse(f.Take(ref a), "the last position again: the signal has gone");
            a = At(2, 41, 400); Assert.IsFalse(f.Take(ref a), "too vague");
            a = At(3, 2000); Assert.IsFalse(f.Take(ref a), "a stray one");
            a = At(4, 80); Assert.IsTrue(f.Take(ref a));
            a = At(5, 9000); Assert.IsFalse(f.Take(ref a));
            a = At(6, 9020); Assert.IsTrue(f.Take(ref a), "said twice: it is there");
        }

        /// <summary>A ferry: no road for 8 km; the car follows the plain position, on and off the quays' roads.</summary>
        /// <summary>
        /// A driver turns round on the road itself, or at its end, and drives back (31 Dec 2026): the car stays on the road and turns with it. Before <see cref="GpsMatcher.TurnBack"/> it was drawn off the
        /// roads for 5 to 7 s, at most 12 to 23 m from the real one.
        /// </summary>
        [Test]
        public void TurningRoundOnTheRoad([Values(false, true)] bool atItsEnd, [Values(2.2, 4.2)] double speed)
        {
            var g = Graph(Way(1, "unclassified", "width=6", 1000, 1000, atItsEnd ? 1600 : 2200, 1000)); const double Lane = 1.6, R = 3.2; double turnAt = atItsEnd ? 1590 : 1600;
            var line = new List<(double2, long)>(); for (double x = 1010; x <= turnAt; x += 2) line.Add((new double2(x, 1000 - Lane), 1));
            for (double a = 0; a <= math.PI_DBL; a += 0.2) line.Add((new double2(turnAt + R * math.sin(a), 1000 - Lane + R * (1 - math.cos(a))), 1));
            for (double x = turnAt; x >= 1010; x -= 2) line.Add((new double2(x, 1000 + Lane), 1));
            var d = new Drive(); double turns = turnAt - 1010; d.Along(line, x => math.abs(x - turns - 5) < 12 ? speed : 14, 8, 3);
            double off = 0, wrong = 0, worst = 0; int runs = 6, jumps = 0;
            for (ulong s = 1; s <= (ulong)runs; s++) Follow(g, d, 6, s * 7919, null, false, (now, p) =>
            {
                double dt = 1 / 30.0; int k = math.clamp((int)((now - GpsFollower.Lag) * 10), 1, d.Count - 2); if (now < 10) return;
                if (p.Jump) jumps++; if (!p.OnRoad) off += dt; worst = math.max(worst, math.distance(p.P, d.P[k]));
                double2 dir = d.P[k + 1] - d.P[k - 1]; if (math.dot(dir, new double2(math.sin(p.Yaw), math.cos(p.Yaw))) < 0) wrong += dt;
            });
            TestContext.WriteLine(FormattableString.Invariant($"gps turning round {(atItsEnd ? "at the end" : "on the road")} at {speed * 3.6:0} km/h: off the roads {off / runs:0.0} s, pointing the wrong way {wrong / runs:0.0} s, at most {worst:0} m from the car, jumps {jumps} in {runs}"));
            Assert.Less(worst, 25); Assert.Less(off / runs, 2); Assert.Less(wrong / runs, 6); Assert.AreEqual(0, jumps);
        }

        [Test]
        public void Ferry()
        {
            var g = Graph(Way(1, "primary", "width=7", 1000, 1000, 2000, 1000), Way(2, "primary", "width=7", 7000, 3000, 8000, 3000));
            var d = new Drive();
            d.Along(Lane(g, 1000, 1000, 2000, 1000), _ => 15, 15, 0); d.Stand(60);
            d.Along(new List<(double2, long)> { (new double2(2000, 998), 0), (new double2(2400, 1100), 0), (new double2(6600, 2900), 0), (new double2(7000, 2998), 0) }, _ => 7, 0, 0); d.Stand(20);
            d.Along(Lane(g, 7000, 3000, 8000, 3000), _ => 15, 0, 15);
            var s = Many("ferry", g, d);
            Assert.Greater(s[0].Right, 0.9); Assert.AreEqual(8, s[0].Jumps);
        }

        [Test]
        public void StartOnACarPark()
        {
            var g = Graph(Way(1, "secondary", "width=7", 1000, 1000, 2000, 1000), Way(2, "secondary", "width=7", 2000, 1000, 3000, 1000));
            var d = new Drive { P = { new double2(1960, 1070) }, V = { 0 }, Id = { 0 } };
            d.Stand(30);
            d.Along(new List<(double2, long)> { (new double2(1960, 1070), 0), (new double2(1995, 1060), 0), (new double2(1998, 1010), 0), (new double2(2003, 998), 2) }, _ => 4, 0, 4);
            d.Along(Lane(g, 2000, 1000, 3000, 1000), _ => 16, 4, 16);
            var s = Many("start on a car park 70 m off the road", g, d, null, false, 2);
            Assert.Greater(s[0].Right, 0.85);
        }
    }
}
