using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Gameplay;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// Animals in free drive (owner 2026-12-11: "Yes also in free drive"): the road around the car planned in sectors of road links
    /// (FreeDriveSectors), seeded by the road only, ahead of the car and retired behind it, at the stage's rates, none in tunnels;
    /// the placed plans come out 150–350 m ahead (ActorManager.AddPlaced); a hit in free drive costs no time.
    /// </summary>
    public class FreeDriveAnimalTests
    {
        /// <summary>A hand-made road graph: straight links with points every 5 m, both directions, as RoadGraph stores them.</summary>
        sealed class Net
        {
            readonly Dictionary<long, List<RoadLink>> links = new Dictionary<long, List<RoadLink>>();

            public void Link(long way, double2 a, double2 b, bool tunnel = false)
            {
                long ka = RoadGraph.NodeKey(new Utm33(a.x, a.y)), kb = RoadGraph.NodeKey(new Utm33(b.x, b.y));
                double len = math.distance(a, b);
                int n = math.max(1, (int)math.round(len / 5));
                var pts = new List<double2>();
                for (int i = 0; i <= n; i++) pts.Add(math.lerp(a, b, i / (double)n));
                var back = new List<double2>(pts); back.Reverse();
                Add(new RoadLink { Id = way, From = ka, To = kb, Length = (float)len, Tunnel = tunnel, Points = pts, Heights = new float[pts.Count] });
                Add(new RoadLink { Id = way, From = kb, To = ka, Length = (float)len, Tunnel = tunnel, Points = back, Heights = new float[pts.Count] });
            }

            void Add(RoadLink l) { if (!links.TryGetValue(l.From, out var ls)) links[l.From] = ls = new List<RoadLink>(); ls.Add(l); }

            public IReadOnlyList<RoadLink> From(long node) => links.TryGetValue(node, out var l) ? l : null;

            public RoadLink Nearest(Utm33 p, double limit, out int sample)
            {
                RoadLink best = null; sample = 0; double bd = limit * limit;
                foreach (var ls in links.Values)
                    foreach (var l in ls)
                        for (int i = 0; i < l.Points.Count; i++)
                        {
                            double d = math.distancesq(l.Points[i], new double2(p.E, p.N));
                            if (d < bd) { bd = d; best = l; sample = i; }
                        }
                return best;
            }

            public FreeDriveSectors Planner() => new FreeDriveSectors(From, Nearest);
        }

        static readonly float2 North = new float2(0, 1), South = new float2(0, -1);
        static Utm33 At(double e, double n) => new Utm33(e, n);

        /// <summary>A T: way 1 runs north from (0, −3000) to the junction at (0, 1200) and on to (0, 8000); way 2 runs east from the junction.</summary>
        static Net TJunction()
        {
            var net = new Net();
            net.Link(1, new double2(0, -3000), new double2(0, 1200));
            net.Link(1, new double2(0, 1200), new double2(0, 8000));
            net.Link(2, new double2(0, 1200), new double2(3000, 1200));
            return net;
        }

        static bool HasSectorOn(IEnumerable<FreeSector> secs, long way, Func<FreeSector, bool> where = null) => secs.Any(s => s.Link.Id == way && (where == null || where(s)));

        static double2 Mid(FreeSector s) => s.At((s.S0 + s.S1) * 0.5f, out _, out _);

        [Test]
        public void PlansTheRoadAheadAndItsBranchesNotBehind()
        {
            var planner = TJunction().Planner();
            var added = new List<FreeSector>(); var retired = new List<long>();
            planner.Update(At(0, 200), North, added, retired);
            Assert.IsNotNull(planner.Current, "the car is on way 1");
            Assert.Greater(added.Count, 0);
            // Straight on: way 1 north of the junction out to ~2 km from the car (the car is 1 km before the junction).
            Assert.IsTrue(HasSectorOn(added, 1, s => Mid(s).y > 1200 && s.S0 < 1000), "straight on past the junction");
            Assert.IsFalse(HasSectorOn(added, 1, s => Mid(s).y > 1200 && s.S0 >= 1100), "no further than ~2 km of road");
            // The branch east costs a turn: planned, but shorter than straight on (2000 − 1000 − 600 = 400 m).
            Assert.IsTrue(HasSectorOn(added, 2), "the junction's branch");
            Assert.IsFalse(added.Any(s => math.max(s.At(s.S0, out _, out _).y, s.At(s.S1, out _, out _).y) < 200 - FreeDriveSectors.Behind), "nothing behind the car (but the 100 m it keeps)");

            // Facing south from the same place: way 1 to the south, nothing past the junction.
            var back = TJunction().Planner();
            back.Update(At(0, 200), South, added, retired);
            Assert.IsTrue(added.All(s => s.Link.Id == 1 && Mid(s).y < 1200), "driving south plans the road south");
        }

        [Test]
        public void SectorsBehindAreRetiredOnceFarAndTheRoadAheadFollowsTheCar()
        {
            var planner = TJunction().Planner();
            var added = new List<FreeSector>(); var retired = new List<long>();
            var all = new Dictionary<long, FreeSector>();
            planner.Update(At(0, 200), North, added, retired);
            foreach (var s in added) all[s.Key] = s;
            var first = new HashSet<long>(added.Select(s => s.Key));
            var gone = new HashSet<long>();
            for (double n = 400; n <= 6000; n += 200)
            {
                planner.Update(At(0, n), North, added, retired);
                foreach (var s in added) { Assert.IsFalse(all.ContainsKey(s.Key) && !gone.Contains(s.Key), "a planned sector is never handed out twice"); all[s.Key] = s; }
                foreach (var k in retired)
                {
                    Assert.Greater(math.distance(Mid(all[k]), new double2(0, n)) - (all[k].S1 - all[k].S0) * 0.5, FreeDriveSectors.RetireDistance, "retired only once far from the car");
                    gone.Add(k);
                }
                foreach (var kv in planner.Planned)
                    Assert.Less(math.distance(Mid(kv.Value), new double2(0, n)), 4500, "nothing far away stays planned");
            }
            Assert.IsTrue(first.IsSubsetOf(gone), "the sectors planned at the start are all retired 5.8 km later");
            Assert.IsTrue(planner.Planned.Values.Any(s => s.Link.Id == 1 && Mid(s).y > 6000 && Mid(s).y < 8000), "the road ahead of the car is planned");
        }

        [Test]
        public void TheSameRoadGivesTheSameSectorsSeedsAndAnimalsWhicheverWayAndWhenever()
        {
            var added = new List<FreeSector>(); var retired = new List<long>();
            var a = TJunction().Planner(); a.Update(At(0, 2000), North, added, retired);
            var north = added.ToDictionary(s => s.Key);
            var b = TJunction().Planner(); b.Update(At(0, 6000), South, added, retired);   // a new graph, the other way
            var south = added.ToDictionary(s => s.Key);
            var both = north.Keys.Intersect(south.Keys).ToList();
            Assert.Greater(both.Count, 0, "the two drives share road");
            var when = new WildTime(new DateTime(2027, 1, 15, 12, 0, 0), 5.0);
            WildSite Karasjok(float s) => new WildSite(69.47, 25.51, 130f);
            float dense = 2f * 30f / WildlifeRules.ReindeerFinnmarkPer100Km;   // 30 herds per 100 km: enough to compare
            foreach (var k in both)
            {
                FreeSector x = north[k], y = south[k];
                Assert.AreEqual(x.Seed, y.Seed); Assert.AreEqual(x.Index, y.Index);
                Assert.AreEqual(x.S0, y.S0, 1e-3); Assert.AreEqual(x.S1, y.S1, 1e-3);
                Assert.AreEqual(Mid(x).y, Mid(y).y, 1e-3, "the same piece of road");
                var px = WildlifeRules.Plan(x.Seed, x.Index, x.PlanFrom, x.PlanTo, Karasjok, when, dense);
                var py = WildlifeRules.Plan(y.Seed, y.Index, y.PlanFrom, y.PlanTo, Karasjok, when, dense);
                Assert.AreEqual(px.Count, py.Count);
                for (int i = 0; i < px.Count; i++) { Assert.AreEqual(px[i].S, py[i].S); Assert.AreEqual(px[i].Move, py[i].Move); Assert.AreEqual(px[i].Side, py[i].Side); }
            }
            var c = TJunction().Planner(); c.Update(At(0, 200), North, added, retired);   // three links: way 1 both sides of the junction, way 2
            var seeds = added.Select(s => (s.Seed, s.Index)).ToList();
            Assert.AreEqual(seeds.Count, seeds.Distinct().Count(), "every sector has its own stream");
            int linksSeen = added.Select(s => FreeDriveSectors.LinkKey(s.Link)).Distinct().Count();
            Assert.AreEqual(3, linksSeen);
            Assert.AreEqual(linksSeen, added.Select(s => s.Seed).Distinct().Count(), "another road link, another seed");
        }

        [Test]
        public void RatesAlongTheRoadMatchAStageOverTheSameRoad()
        {
            // 1000 km of straight road in 5 km links, driven in free drive; the same line as one stage sector (5 seeds).
            var net = new Net();
            const int links = 200; const double piece = 5000;
            for (int i = 0; i < links; i++) net.Link(7, new double2(0, i * piece), new double2(0, (i + 1) * piece));
            var planner = net.Planner();
            var added = new List<FreeSector>(); var retired = new List<long>();
            var sectors = new Dictionary<long, FreeSector>();
            for (double n = 10; n < links * piece; n += 250)
            {
                planner.Update(At(0, n), North, added, retired);
                foreach (var s in added) sectors[s.Key] = s;
            }
            float covered = sectors.Values.Sum(s => s.S1 - s.S0);
            Assert.Greater(covered, links * piece * 0.99, "the whole road was planned");

            var winter = new WildTime(new DateTime(2027, 1, 15, 12, 0, 0), 5.0);
            WildSite Finnmark(float s) => new WildSite(69.47, 25.51, 130f);
            // Counted at the densities of the old rates (30 reindeer herds per 100 km, 3 moose and 0.7 muskox herds per km) so there
            // are enough to compare; the real rates are far lower (owner 2026-12-17, WildlifeRateTests) and scale with the density.
            float herdDense = 2f * 30f / WildlifeRules.ReindeerFinnmarkPer100Km, mooseDense = 3f / SpawnRules.ZoneDensity, muskoxDense = 0.7f / SpawnRules.MuskoxDensity;
            int freeHerds = 0, freeMoose = 0, freeMuskox = 0;
            foreach (var s in sectors.Values)
            {
                freeHerds += WildlifeRules.Plan(s.Seed, s.Index, s.PlanFrom, s.PlanTo, Finnmark, winter, herdDense).Count(p => p.Kind == ActorKind.Reindeer && p.Member == 0);
                freeMoose += SpawnRules.Plan(s.Seed, s.Index, s.PlanFrom, s.PlanTo, _ => true, mooseDense).Count;
                freeMuskox += SpawnRules.PlanMuskox(s.Seed, s.Index, s.PlanFrom, s.PlanTo, _ => true, muskoxDense).Count(p => p.Member == 0);
            }
            float stageHerds = 0, stageMoose = 0, stageMuskox = 0;
            ulong[] stageSeeds = { 1, 0xC0FFEE, 0xBEEF, 77, 0x5EED };
            foreach (var seed in stageSeeds)
            {
                stageHerds += WildlifeRules.Plan(seed, 0, 0, (float)(links * piece), Finnmark, winter, herdDense).Count(p => p.Kind == ActorKind.Reindeer && p.Member == 0);
                stageMoose += SpawnRules.Plan(seed, 0, 0, (float)(links * piece), _ => true, mooseDense).Count;
                stageMuskox += SpawnRules.PlanMuskox(seed, 0, 0, (float)(links * piece), _ => true, muskoxDense).Count(p => p.Member == 0);
            }
            stageHerds /= stageSeeds.Length; stageMoose /= stageSeeds.Length; stageMuskox /= stageSeeds.Length;
            string report = $"per 100 km: reindeer herds free {freeHerds / 10f:0.0} stage {stageHerds / 10f:0.0}, moose free {freeMoose / 10f:0.0} stage {stageMoose / 10f:0.0}, muskox herds free {freeMuskox / 10f:0.0} stage {stageMuskox / 10f:0.0}";
            Console.WriteLine(report);
            Assert.AreEqual(stageHerds, freeHerds, stageHerds * 0.12f, report);
            Assert.AreEqual(stageMoose, freeMoose, stageMoose * 0.08f, report);
            Assert.AreEqual(stageMuskox, freeMuskox, stageMuskox * 0.12f, report);
        }

        [Test]
        public void TunnelsGetNoSectors()
        {
            var net = new Net();
            net.Link(3, new double2(0, 0), new double2(0, 1000));
            net.Link(3, new double2(0, 1000), new double2(0, 2500), tunnel: true);
            net.Link(3, new double2(0, 2500), new double2(0, 6000));
            var planner = net.Planner();
            var added = new List<FreeSector>(); var retired = new List<long>();
            var handed = new List<FreeSector>();
            for (double n = 100; n < 5800; n += 200) { planner.Update(At(0, n), North, added, retired); handed.AddRange(added); }
            Assert.IsFalse(handed.Any(s => s.Tunnel), "no tunnel sector is handed out for animals");
            Assert.IsTrue(handed.Any(s => Mid(s).y > 2500), "the road past the tunnel is planned");
            Assert.IsTrue(handed.Any(s => Mid(s).y < 1000), "and the road before it");
        }

        [Test]
        public void PathAheadFollowsTheStraightestRoad()
        {
            var planner = TJunction().Planner();
            planner.Update(At(0, 200), North, new List<FreeSector>(), new List<long>());
            var path = planner.PathAhead(2000f);
            Assert.AreEqual(200, path[0].y, 5);
            Assert.AreEqual(2200, path[path.Count - 1].y, 10, "2 km straight on, past the junction");
            Assert.IsTrue(path.All(p => math.abs(p.x) < 1e-6), "never turns into the branch");
        }

        // ---- placed plans (ActorManager) -------------------------------------------------------------------------------

        static SpawnPlan Moose => new SpawnPlan { Kind = ActorKind.Moose, Side = 1, Offset = 8, SpeedFactor = 1, Move = ActorMove.Walk, Trigger = 100, StandTime = 5 };

        [Test]
        public void PlacedPlansComeOutAheadNeverBesideOrBehindTheCarAndGoWhenFar()
        {
            var mgr = new ActorManager(s => throw new InvalidOperationException("free drive has no route"));
            RoadPoint OnRoad(float y) => new RoadPoint(new float2(0, y), 0f, 3f);
            var near = Moose; near.S = 100;     // 100 m ahead: too close, would pop up in sight
            var ahead = Moose; ahead.S = 300;   // 300 m ahead: comes out
            var behind = Moose; behind.S = -300;
            mgr.AddPlaced(1, new[] { near }, OnRoad);
            mgr.AddPlaced(2, new[] { ahead, behind }, OnRoad);
            mgr.Update(0.02f, 0f, float2.zero, 0f, 1f, default, North);
            Assert.AreEqual(1, mgr.Live.Count, "only the plan 150-350 m ahead");
            Assert.AreEqual(300f, mgr.Live[0].Road.Xz.y, 1e-3);
            Assert.AreEqual(2, mgr.PlacedCount);

            mgr.ForgetSector(1);
            Assert.AreEqual(1, mgr.PlacedCount, "a retired sector's waiting plans are dropped");
            mgr.Shift(new float2(0, 50));
            Assert.AreEqual(250f, mgr.Live[0].Road.Xz.y, 1e-3, "a rebase moves live animals");

            // The car turns round 100 m back: the plan behind it (at −350 after the shift) is 250 m ahead now and comes out.
            mgr.Update(0.02f, 0f, new float2(0, -100), 0f, 1f, default, South);
            Assert.AreEqual(2, mgr.Live.Count, "the plan behind comes out once the car faces it");

            // Far away (> 450 m): retired.
            mgr.Update(0.02f, 0f, new float2(0, -700), 0f, 1f, default, South);
            Assert.AreEqual(1, mgr.Live.Count, "the animal 950 m away is retired");
            mgr.Update(0.02f, 0f, new float2(2000, 2000), 0f, 1f, default, South);
            Assert.AreEqual(0, mgr.Live.Count);
        }

        [Test]
        public void PlacedPlansAskAcceptWithTheirRoadPoint()
        {
            var mgr = new ActorManager(s => default) { Accept = (p, road) => road.Xz.x < 50f };   // e.g. "not in a tunnel there"
            var a = Moose; a.S = 0; var b = Moose; b.S = 0;
            mgr.AddPlaced(1, new[] { a }, s => new RoadPoint(new float2(0, 250), 0f, 3f));
            mgr.AddPlaced(2, new[] { b }, s => new RoadPoint(new float2(100, 250), 0f, 3f));
            mgr.Update(0.02f, 0f, float2.zero, 0f, 1f, default, North);
            Assert.AreEqual(1, mgr.Live.Count);
            Assert.AreEqual(0f, mgr.Live[0].Road.Xz.x, 1e-3);
            Assert.AreEqual(0, mgr.PlacedCount, "a refused plan is not asked again");
        }

        [Test]
        public void AHitInFreeDriveCostsNoTime()
        {
            var hit = new ActorHit(ActorKind.Moose, 20f, ActorSpec.For(ActorKind.Moose).PenaltySeconds, 450f, true);
            var stage = new GameFlow();
            stage.OnHit(hit);
            Assert.AreEqual(hit.PenaltySeconds, stage.PenaltyTime, 1e-3, "a stage charges the hit");
            var free = new GameFlow { FreeDrive = true };
            free.OnHit(hit);
            Assert.AreEqual(0f, free.PenaltyTime, "free drive has no clock");
            Assert.AreEqual(1, free.Hits.Count, "the hit is still counted");
        }
    }
}
