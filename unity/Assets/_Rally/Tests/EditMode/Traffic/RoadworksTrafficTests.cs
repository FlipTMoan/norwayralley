using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.World;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Traffic
{
    /// <summary>Traffic at a roadworks site: both ways get through for hours, one way at a time, round the closed lane.</summary>
    [Timeout(1200000)]   // an hour of traffic a case: 60 to 390 s with other Unity jobs beside it; at the usual 180 s it went red three times on 2026-12-28 with nothing wrong
    public class RoadworksTrafficTests
    {
        static TrafficSim Sim(out RoadworksSite site, string width = "6.5", float length = 60f, float density = 6f, bool joints = false)
        {
            // joints: OSM often cuts a road into ways where a limit or a surface changes, also inside a site and just before a stop line
            var g = !joints ? RoadworksTests.Graph(null, RoadworksTests.Straight("primary", "80", width))
                : RoadworksTests.Graph(null, RoadworksTests.Way(1, "primary", "80", width, 50, 1000, 500, 1000, 935, 1000), RoadworksTests.Way(2, "primary", "70", width, 935, 1000, 1010, 1000),
                    RoadworksTests.Way(3, "primary", "80", width, 1010, 1000, 1500, 1000, 2000, 1000));
            site = RoadworksTests.Site(g, length);
            var net = new TrafficNet(); net.Build(g);
            var sim = new TrafficSim(net) { Density = density };
            sim.Works.Add(site); sim.Plants.Add(site.LightA); sim.Plants.Add(site.LightB);
            return sim;
        }

        sealed class Counts { public int East, West, Met, InClosed, InSiteMax; public double EmptiestEast, EmptiestWest; public readonly Dictionary<int, float> Last = new Dictionary<int, float>(); public double LastEast, LastWest; }

        static void Watch(TrafficSim sim, RoadworksSite w, Counts n, double t)
        {
            int with = 0, against = 0;
            for (int i = 0; i < TrafficSim.Capacity; i++)
            {
                if (!sim.Cars[i].Alive) continue;
                sim.Pose(i, out var p, out var dir, out _);
                if (!w.Project(p, out float s, out float lat, 8f)) continue;
                bool a = math.dot(dir, w.Tangent(s)) > 0;
                var type = VehicleSheet.All[sim.Cars[i].Type];
                float nose = a ? s + type.Length * 0.5f : s - type.Length * 0.5f, tail = a ? s - type.Length * 0.5f : s + type.Length * 0.5f;
                if (math.max(nose, tail) > -20f && math.min(nose, tail) < w.Length + 22f) { if (a) with++; else against++; }
                foreach (float x in new[] { -0.5f, 0f, 0.5f })
                    foreach (float y in new[] { -0.5f, 0.5f })
                        if (w.Closed(p + dir * (type.Length * x) + new double2(dir.y, -dir.x) * (type.Width * y))) { n.InClosed++; break; }
                if (n.Last.TryGetValue(sim.Cars[i].Id, out float was))
                {
                    if (a && was < w.Length * 0.5f && s >= w.Length * 0.5f) { n.East++; n.EmptiestEast = math.max(n.EmptiestEast, t - n.LastEast); n.LastEast = t; }
                    if (!a && was > w.Length * 0.5f && s <= w.Length * 0.5f) { n.West++; n.EmptiestWest = math.max(n.EmptiestWest, t - n.LastWest); n.LastWest = t; }
                }
                n.Last[sim.Cars[i].Id] = s;
            }
            if (with > 0 && against > 0 && n.Met++ == 0)
            {
                var log = new System.Text.StringBuilder($"met at {t:0.0} s, lights {SignalCycle.Vehicle(w.LightA, 0, t)} / {SignalCycle.Vehicle(w.LightB, 1, t)}, phase {SignalCycle.Phase(w.LightA.Offset, 0, t, w.Timing):0.0} of {w.Timing.Cycle:0.0}:");
                for (int i = 0; i < TrafficSim.Capacity; i++)
                    if (sim.Cars[i].Alive) { sim.Pose(i, out var p, out var d, out _); if (w.Project(p, out float s, out float lat)) log.Append($" [{(d.x > 0 ? "E" : "W")} s {s:0.0} lat {lat:0.0} v {sim.Cars[i].V:0.0}]"); }
                System.Console.WriteLine(log);
            }
            n.InSiteMax = math.max(n.InSiteMax, with + against);
        }

        [TestCase("6", 40f, false)]
        [TestCase("6.5", 60f, true)]
        [TestCase("8.5", 120f, false)]
        public void BothWaysGetThroughForAnHourAndNoneMeetInTheLane(string width, float length, bool joints)
        {
            var sim = Sim(out var w, width, length, joints: joints);
            var n = new Counts();
            const float dt = 1f / 15;
            for (int f = 0; f < 3600 * 15; f++)
            {
                sim.SignalTime = f * (double)dt;
                sim.Step(dt, new double2(1000, 1500), new double2(0, 1), null);
                if (f % 4 == 0) Watch(sim, w, n, f * dt);
            }
            System.Console.WriteLine($"{width} m, works {length} m: east {n.East}, west {n.West} in 1 h, longest wait between two east {n.EmptiestEast:0} s, west {n.EmptiestWest:0} s, met {n.Met}, in the closed lane {n.InClosed}, most in it {n.InSiteMax}, cycle {w.Timing.Cycle:0} s");
            Assert.AreEqual(0, n.Met, "never two ways in the one lane");
            Assert.AreEqual(0, n.InClosed, "nobody drives through the works");
            Assert.Greater(n.East, 50); Assert.Greater(n.West, 50);
            Assert.Less(n.EmptiestEast, 600); Assert.Less(n.EmptiestWest, 600);
            Assert.Less(3600 - n.LastEast, 400, "still going at the hour's end"); Assert.Less(3600 - n.LastWest, 400);
        }

        [Test]
        public void ASideRoadRightBeforeTheStopLineLocksNothing()
        {
            // the queue at the red stands over a junction 36 m behind the line
            var g = RoadworksTests.Graph(null, RoadworksTests.Way(1, "primary", "80", "6.5", 50, 1000, 500, 1000, 905, 1000), RoadworksTests.Way(3, "primary", "80", "6.5", 905, 1000, 1500, 1000, 2000, 1000),
                RoadworksTests.Way(2, "tertiary", "60", "6.5", 905, 1000, 905, 1400, 905, 2040));
            var w = RoadworksTests.Site(g);
            var net = new TrafficNet(); net.Build(g);
            var sim = new TrafficSim(net) { Density = 6f };
            sim.Works.Add(w); sim.Plants.Add(w.LightA); sim.Plants.Add(w.LightB);
            var n = new Counts();
            for (int f = 0; f < 3600 * 15; f++) { sim.SignalTime = f / 15.0; sim.Step(1f / 15, new double2(1000, 700), new double2(0, -1), null); if (f % 4 == 0) Watch(sim, w, n, f / 15.0); }
            System.Console.WriteLine($"side road: east {n.East}, west {n.West} in 1 h, longest wait east {n.EmptiestEast:0} s, west {n.EmptiestWest:0} s, met {n.Met}");
            Assert.Less(3600 - n.LastEast, 400, "still going at the hour's end"); Assert.Less(3600 - n.LastWest, 400);
            Assert.AreEqual(0, n.Met); Assert.Greater(n.East, 40); Assert.Greater(n.West, 40); Assert.Less(n.EmptiestEast, 600); Assert.Less(n.EmptiestWest, 600);
        }

        /// <summary>The lights keep the real clock, so the traffic must take a long frame in full (GameController steps it): with one 0.05 s step
        /// a frame at 10 frames a second, 41 of 50 greens came with an oncoming car still in the one lane.</summary>
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(5)]
        public void NobodyComesOutAgainstAGreenLightWhenFramesAreLong(int steps)
        {
            var sim = Sim(out var w, "6", 60f); int greens = 0, bad = 0, seen = 0; bool wasA = true, wasB = true; double frame = steps * 0.05;
            for (int f = 0; f * frame < 1800.0; f++)
            {
                double t = sim.SignalTime = f * frame;
                for (int k = 0; k < steps; k++) sim.Step(0.05f, new double2(1000, 1500), new double2(0, 1), null);
                bool a = SignalCycle.Vehicle(w.LightA, 0, t) == SignalState.Green, b = SignalCycle.Vehicle(w.LightB, 1, t) == SignalState.Green;
                int lane = sim.InLane(w); seen |= lane;
                if (a && !wasA) { greens++; if ((lane & 2) != 0) bad++; }
                if (b && !wasB) { greens++; if ((lane & 1) != 0) bad++; }
                wasA = a; wasB = b;
            }
            Assert.AreEqual(3, seen, "both ways were in the lane at some time");
            Assert.Greater(greens, 40);
            Assert.AreEqual(0, bad, "greens with an oncoming car in the lane");
        }

        [Test]
        public void ADriverWhoRanTheRedStopsTheOthersAtTheirLineAndThenTheyGo()
        {
            var sim = Sim(out var w);
            var player = new TrafficObstacle { Position = w.At(30f, w.FreeMid), Forward = w.Tangent(30f), HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400f };
            var obs = new List<TrafficObstacle> { player };
            var n = new Counts();
            const float dt = 1f / 20; int f = 0;
            // the player stands in the lane facing east for five minutes: nobody comes at him from the east end
            for (; f < 300 * 20; f++)
            {
                sim.SignalTime = f * (double)dt; sim.Step(dt, new double2(1000, 1500), new double2(0, 1), obs);
                Assert.AreEqual(0, sim.Hits.Count);
                for (int i = 0; f > 60 * 20 && i < TrafficSim.Capacity; i++)
                    if (sim.Cars[i].Alive) { sim.Pose(i, out var p, out var dir, out _); if (dir.x < 0 && w.Project(p, out float s, out _)) Assert.IsFalse(s < w.LineB - 3f && s > 35f, $"a car came to {s:0} m towards the player"); }
            }
            obs.Clear();
            for (int k = 0; k < 900 * 20; k++, f++) { sim.SignalTime = f * (double)dt; sim.Step(dt, new double2(1000, 1500), new double2(0, 1), obs); if (k % 4 == 0) Watch(sim, w, n, k * dt); }
            Assert.Greater(n.East, 10); Assert.Greater(n.West, 10); Assert.AreEqual(0, n.Met);
        }

        [Test]
        public void ACarHitInTheOneLaneDoesNotBlockItForGood()
        {
            var sim = Sim(out var w);
            const float dt = 1f / 20; int f = 0, hit = -1;
            for (; f < 1200 * 20 && hit < 0; f++)
            {
                sim.SignalTime = f * (double)dt; sim.Step(dt, new double2(1000, 1500), new double2(0, 1), null);
                for (int i = 0; i < TrafficSim.Capacity; i++) if (sim.Cars[i].Alive) { sim.Pose(i, out var p, out _, out _); if (w.Project(p, out float s, out _) && s > 20 && s < 40) hit = i; }
            }
            Assert.GreaterOrEqual(hit, 0);
            int id = sim.Cars[hit].Id;
            sim.Cars[hit].State = CarState.Crashed;
            var n = new Counts();
            for (int k = 0; k < 1200 * 20; k++, f++) { sim.SignalTime = f * (double)dt; sim.Step(dt, new double2(1000, 1500), new double2(0, 1), null); if (k % 4 == 0) Watch(sim, w, n, k * dt); }
            Assert.IsFalse(sim.Cars[hit].Alive && sim.Cars[hit].Id == id && sim.Cars[hit].State == CarState.Crashed, "driven on");
            Assert.Greater(n.East, 10); Assert.Greater(n.West, 10); Assert.AreEqual(0, n.Met);
        }
    }
}
