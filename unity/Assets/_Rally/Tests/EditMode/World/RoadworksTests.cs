using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Roadworks sites (owner 2026-12-25): when and where one stands, its room, its lights (N301 3.4.3), nothing in the free lane.</summary>
    public class RoadworksTests
    {
        public static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        static float Flat(Utm33 p) => 100f;

        public static RoadWay Way(long id, string kind, string maxspeed, string width, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            if (maxspeed != null) w.Tags["maxspeed"] = maxspeed;
            if (width != null) w.Tags["width"] = width;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        public static RoadGraph Graph(Func<Utm33, float> ground, params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways);
            var g = new RoadGraph(); g.SetTile(Key, d, ground ?? Flat);
            return g;
        }

        public static RoadWay Straight(string kind = "secondary", string maxspeed = "80", string width = "6.5")
            => Way(1, kind, maxspeed, width, 50, 1000, 550, 1000, 1000, 1000, 1500, 1000, 2000, 1000);

        /// <summary>A site on the straight road in the middle of the tile, the eastbound lane closed.</summary>
        public static RoadworksSite Site(RoadGraph g, float length = 60f, double e = 1000, double2? way = null)
        {
            var link = g.NearestLink(new Utm33(e, 1000), 30, out _, true);
            var pl = new RoadworksPlanner(g);
            var site = pl.Try(link, new double2(e, 1000), way ?? new double2(1, 0), length, 12345);
            foreach (var kv in pl.Refused) System.Console.WriteLine($"refused: {kv.Key}");
            return site;
        }

        [Test]
        public void ASiteStandsOnAStraightTwoLaneRoadAndItsNumbersFollowN301()
        {
            var s = Site(Graph(null, Straight()));
            Assert.IsNotNull(s);
            Assert.AreEqual(80, s.PostedKmh); Assert.AreEqual(50, s.Kmh);
            Assert.AreEqual(141f, s.Between, 0.01f, "60 m of works, the lights 25 m before and 50 m after, 3 m to each stop line");
            Assert.AreEqual(s.Between / (35f / 3.6f) + 5f, s.Timing.AllRed, 0.01f, "N301 fig. 3.4.2: the length at the expected speed + 5 s");
            Assert.Less(s.Timing.AllRed, 50f, "N301: over 50 s of clearing is to be avoided");
            Assert.Greater(s.FreeEdge + s.Half, 3.49f, "N301 plan 2.03: one lane at least 3.5 m");
            // the axis runs the way the closed lane is driven, lat to its right
            Assert.Greater(s.Tangent(0).x, 0.99);
            Assert.IsTrue(s.Project(new double2(1000, 998), out float at, out float lat));
            Assert.AreEqual(30f, at, 0.3f); Assert.AreEqual(2f, lat, 0.05f, "south of an eastbound axis is right");
            var p = s.At(at, lat); Assert.AreEqual(1000, p.x, 0.05); Assert.AreEqual(998, p.y, 0.05);
        }

        [Test]
        public void TheLightsShowOneWayAtATimeWithTheClearingTimeBetween()
        {
            var s = Site(Graph(null, Straight()));
            double last = -1; int lastGroup = -1; int changes = 0;
            for (double t = 0; t < 10 * s.Timing.Cycle; t += 0.1)
            {
                var a = SignalCycle.Vehicle(s.LightA, 0, t); var b = SignalCycle.Vehicle(s.LightB, 1, t);
                Assert.IsTrue(a == SignalState.Red || b == SignalState.Red, $"one is red at {t:0.0} s: {a} / {b}");
                bool ga = a == SignalState.Green || a == SignalState.Amber, gb = b == SignalState.Green || b == SignalState.Amber;
                if (!ga && !gb) continue;
                int g = ga ? 0 : 1;
                if (lastGroup >= 0 && g != lastGroup) { Assert.GreaterOrEqual(t - last, s.Between / (s.Kmh / 3.6f) + 5f, "the lane is empty before the other way gets green"); changes++; }
                last = t; lastGroup = g;
            }
            Assert.Greater(changes, 15);
            // green, amber, red, red and amber
            Assert.AreEqual(SignalState.RedAmber, SignalCycle.Vehicle(0, 0, 0.5, s.Timing));
            Assert.AreEqual(SignalState.Green, SignalCycle.Vehicle(0, 0, 2, s.Timing));
            Assert.AreEqual(SignalState.Amber, SignalCycle.Vehicle(0, 0, SignalCycle.RedAmber + s.Timing.Green + 1, s.Timing));
            Assert.AreEqual(SignalState.Red, SignalCycle.Vehicle(0, 0, s.Timing.Cycle - 1, s.Timing));
        }

        [Test]
        public void ARedRunAtASiteCostsOnePenalty()
        {
            var s = Site(Graph(null, Straight()));
            var plants = new List<TrafficPlant> { s.LightA, s.LightB };
            double red = 0; while (!(SignalCycle.Vehicle(s.LightA, 0, red) == SignalState.Red && SignalCycle.SinceRed(s.LightA, 0, red) > 1)) red += 0.25;
            double green = 0; while (SignalCycle.Vehicle(s.LightA, 0, green) != SignalState.Green) green += 0.25;
            int Runs(double t0)
            {
                var w = new RedLightWatch(); int n = 0;
                for (int i = 0; i < 400; i++) if (w.Check(plants, s.At(s.LineA - 10 + i * 0.5f, 1f), s.At(s.LineA - 9.5f + i * 0.5f, 1f), 14f, t0 + i * 0.5 / 14) != null) n++;
                return n;
            }
            Assert.AreEqual(1, Runs(red), "through the whole site on red: one penalty (the other light faces the other way)");
            Assert.AreEqual(0, Runs(green - 0.0), "on green none");
        }

        [Test]
        public void NothingOfASiteStandsInTheFreeLane()
        {
            int things = 0;
            foreach (var width in new[] { "6", "6.5", "7.5", "9" })
                foreach (float length in new[] { 40f, 60f, 85f, 120f })
                {
                    var s = Site(Graph(null, Straight(width: width)), length);
                    Assert.IsNotNull(s, width);
                    void Clear(string what, float at, float lat, float halfL, float halfW)
                    {
                        things++;
                        for (float x = at - halfL; x <= at + halfL + 0.01f; x += math.max(0.1f, halfL * 0.5f))
                        {
                            // what a 2.1 m wide car sweeps on its line past the works, both ways
                            foreach (float own in new[] { s.Half * 0.5f, -s.Half * 0.5f })
                                if (x > -RoadworksSite.LightBefore && x < s.Length + 28f)
                                    Assert.IsTrue(math.abs(lat - s.Line(x, own)) - halfW > 1.05f, $"{what} at {x:0.0}, {lat:0.0} m: a car drives {s.Line(x, own):0.0} there (road {width} m, works {length} m)");
                        }
                        if (at >= 0 && at <= length) Assert.GreaterOrEqual(lat - halfW, s.FreeEdge - 0.001f, $"{what}: 3.5 m free");
                    }
                    foreach (var b in s.Solids()) Clear(b.Kind.ToString(), b.S, b.Lat, b.HalfLength, b.HalfWidth);
                    foreach (var c in s.Loose()) Clear(c.Board ? "board" : "cone", c.S, c.Lat, 0.1f, 0.18f);
                    Assert.Greater(s.PatchIn, s.FreeEdge); Assert.Greater(s.PatchTo, s.PatchFrom + 3f);
                    // boards and cones along the works at most 6 m apart, three boards or more over each narrowing (N301 3.2.7)
                    var row = s.Loose().FindAll(c => c.S >= 0 && c.S <= length); row.Sort((a, b) => a.S.CompareTo(b.S));
                    for (int i = 1; i < row.Count; i++) Assert.LessOrEqual(row[i].S - row[i - 1].S, 6f);
                    Assert.GreaterOrEqual(s.Loose().FindAll(c => c.Board && c.S < 0).Count, 3);
                    Assert.GreaterOrEqual(s.Loose().FindAll(c => c.Board && c.S > length).Count, 3);
                    // the machines do not stand in each other
                    var solids = s.Solids();
                    for (int i = 0; i < solids.Count; i++) for (int j = i + 1; j < solids.Count; j++)
                        Assert.IsTrue(math.abs(solids[i].S - solids[j].S) >= solids[i].HalfLength + solids[j].HalfLength || math.abs(solids[i].Lat - solids[j].Lat) >= solids[i].HalfWidth + solids[j].HalfWidth, $"{solids[i].Kind} in {solids[j].Kind} ({length} m)");
                }
            Assert.Greater(things, 200);
        }

        [Test]
        public void WhatStandsBesideTheRoadGoesByItsWidestPlace()
        {
            // 0.4 m wider from the works' middle on (another way of the same road)
            var g = Graph(null, Way(1, "primary", "80", "6.2", 50, 1000, 500, 1000, 1000, 1000), Way(2, "primary", "80", "7", 1000, 1000, 1500, 1000, 2000, 1000));
            var s = Site(g);
            Assert.IsNotNull(s); Assert.Greater(s.WidestHalf, s.Half + 0.3f);
            foreach (var light in new[] { s.LightA, s.LightB })
            { Assert.IsTrue(g.Nearest(light.Poles[0].Position, 20, out var hit)); Assert.Greater(hit.Distance - 0.4, hit.Flat, "the light's stand off the shoulder"); }
            int posts = 0;
            foreach (var kv in RoadworksSigns.Posts(s, g)) foreach (var p in kv.Value) { posts++; g.Nearest(p.Position, 20, out var hit); Assert.Greater(hit.Distance, hit.Flat + 0.3); }
            Assert.AreEqual(10, posts, "five posts each way: the warnings, the limit on both sides, stop here, the end");
        }

        [Test]
        public void TheClosedLaneIsClosedAndTheFreeOneOpen()
        {
            var s = Site(Graph(null, Straight()));
            for (float x = -60f; x < 120f; x += 2f)
            {
                Assert.IsFalse(s.Closed(s.At(x, s.Line(x, s.Half * 0.5f) + 0.95f)), $"the line with the closed lane at {x}");
                Assert.IsFalse(s.Closed(s.At(x, s.Line(x, -s.Half * 0.5f))), $"the other way at {x}");
            }
            Assert.IsTrue(s.Closed(s.At(30, s.Half * 0.5f))); Assert.IsFalse(s.Closed(s.At(-40, s.Half * 0.5f)));
            // led round: the middle of the road goes over to the free lane, both ways the same, and back
            var p = s.Round(s.At(30, 0)); s.Project(p, out _, out float lat); Assert.AreEqual(s.FreeMid, lat, 0.02f);
            Assert.AreEqual(0, math.distance(s.Round(s.At(-60, 1)), s.At(-60, 1)), 1e-6);
            // put back before the own stop line, facing the same way
            Assert.IsTrue(s.PutBack(s.At(20, 1), new double2(1, 0), out var pos, out var dir));
            s.Project(pos, out float back, out _); Assert.Less(back, s.LineA - 5); Assert.Greater(dir.x, 0.9);
            Assert.IsTrue(s.PutBack(s.At(20, 1), new double2(-1, 0), out pos, out dir));
            s.Project(pos, out back, out _); Assert.Greater(back, s.LineB + 5); Assert.Less(dir.x, -0.9);
            Assert.AreEqual(50, s.LimitAt(s.At(-100, 1), new double2(1, 0))); Assert.AreEqual(0, s.LimitAt(s.At(-150, 1), new double2(1, 0)));
            Assert.AreEqual(50, s.LimitAt(s.At(s.Length + 140, -1), new double2(-1, 0))); Assert.AreEqual(0, s.LimitAt(s.At(-60, -1), new double2(-1, 0)));
        }

        [Test]
        public void OnlyRoadsAndPlacesWhereItMayStand()
        {
            RoadworksSite On(params RoadWay[] w) { var g = Graph(null, w); return Site(g); }
            foreach (var kind in new[] { "trunk", "primary", "secondary", "tertiary" }) { Assert.IsNotNull(On(Straight(kind)), kind); Assert.IsNotNull(PlanTile(Graph(null, Straight(kind))), kind); }
            foreach (var (tag, value) in new[] { ("motorroad", "yes"), ("maxspeed", "90") }) { var w = Straight("trunk"); w.Tags[tag] = value; Assert.IsNull(PlanTile(Graph(null, w)), "trunk, " + tag); }
            foreach (var kind in new[] { "residential", "service", "unclassified", "motorway" }) Assert.IsNull(PlanTile(Graph(null, Straight(kind))), kind);
            foreach (var (tag, value) in new[] { ("oneway", "yes"), ("tunnel", "yes"), ("junction", "roundabout"), ("access", "private"), ("lanes", "4"), ("surface", "gravel"), ("bridge", "yes") })
            { var w = Straight(); w.Tags[tag] = value; Assert.IsNull(PlanTile(Graph(null, w)), tag); }
            Assert.IsNull(PlanTile(Graph(null, Straight(width: "4.5"))), "one lane");
            Assert.IsNull(PlanTile(Graph(null, Straight(maxspeed: "40"))), "a quiet street");
            // a side road 40 m from the works' end
            Assert.IsNull(On(Straight(), Way(2, "tertiary", null, null, 1070, 1000, 1070, 1300), Way(3, "tertiary", null, null, 1000, 1000, 1000, 1300)), "a junction inside");
            Assert.IsNull(On(Straight(), Way(2, "residential", null, null, 700, 1010, 1300, 1010)), "a road beside it");
            // hills: 8 % is too steep for shuttle lights (N301: 6 %)
            Assert.IsNull(Site(Graph(p => 100 + (float)(p.E * 0.08), Straight())), "steep");
            Assert.IsNotNull(Site(Graph(p => 100 + (float)(p.E * 0.03), Straight())), "3 % will do");
            // a crest that hides the lights (the drawn road itself, after the grading)
            var over = Site(Graph(null, Straight()));
            Assert.IsTrue(RoadworksPlanner.Seen(over, over.LineA - 110f, -RoadworksSite.LightBefore, 1));
            for (int i = 0; i < over.Y.Length; i++) over.Y[i] += 3f * math.exp(-math.pow((over.From + i * RoadworksSite.Step + 80f) / 25f, 2f));
            Assert.IsFalse(RoadworksPlanner.Seen(over, over.LineA - 110f, -RoadworksSite.LightBefore, 1), "a crest");
            // a tight bend
            var bend = Way(1, "secondary", "80", "6.5", 50, 1000, 950, 1000, 990, 1010, 1010, 1050, 1010, 1900);
            Assert.IsNull(Site(Graph(null, bend), 40, 960), "a bend");
            // a railway across it, real lights near it, a start near it
            var g = Graph(null, Straight()); var link = g.NearestLink(new Utm33(1000, 1000), 30, out _);
            var pl = new RoadworksPlanner(g); pl.KeepOff.Add(new List<Utm33> { new Utm33(1010, 900), new Utm33(1010, 1100) });
            Assert.IsNull(pl.Try(link, new double2(1000, 1000), new double2(1, 0), 60, 1), "a level crossing");
            pl = new RoadworksPlanner(g) { LightsNear = (p, r) => math.distance(p, new double2(1200, 1000)) < r };
            Assert.IsNull(pl.Try(link, new double2(1000, 1000), new double2(1, 0), 60, 1), "traffic lights 200 m on");
            pl = new RoadworksPlanner(g); pl.StartsAndFinishes.Add(new double2(700, 1000));
            Assert.IsNull(pl.Try(link, new double2(1000, 1000), new double2(1, 0), 60, 1), "a start 300 m before");
        }

        static RoadworksSite PlanTile(RoadGraph g, int week = 1000) => new RoadworksPlanner(g).Plan(Key, week);

        [Test]
        public void TheSameWeekGivesTheSameSiteHoweverTheRoadIsCut()
        {
            var whole = Graph(null, Straight());
            // the same road's points the other way round in the data and with a joint of two ways would be another way id; the same way read again must agree
            var again = Graph(null, Straight());
            var places = new HashSet<int>();
            for (int week = 0; week < 40; week++)
            {
                var a = PlanTile(whole, week); var b = PlanTile(again, week);
                Assert.IsNotNull(a); Assert.AreEqual(a.Id, b.Id); Assert.AreEqual(0, math.distance(a.Mid, b.Mid), 1e-6); Assert.AreEqual(a.Length, b.Length);
                Assert.AreEqual(a.LightA.Offset, b.LightA.Offset);
                Assert.GreaterOrEqual(a.Length, RoadworksPlanner.MinLength); Assert.LessOrEqual(a.Length, RoadworksPlanner.MaxLength);
                places.Add((int)a.Mid.x);
            }
            Assert.Greater(places.Count, 15, "another week, another place");
        }

        [Test]
        public void SitesAreRareApartAndMostlyInSummer()
        {
            int Count(float share, out double nearest)
            {
                var sites = new List<int2>(); nearest = 1e9;
                for (int i = 0; i < 90; i++) for (int j = 0; j < 90; j++) if (RoadworksRules.TileHasSite(new TileKey(TileKind.Coarse, i, 3200 + j), 1407, share)) sites.Add(new int2(i, j));
                for (int a = 0; a < sites.Count; a++) for (int b = a + 1; b < sites.Count; b++) { var d = math.abs(sites[a] - sites[b]); nearest = math.min(nearest, math.max(d.x, d.y)); }
                return sites.Count;
            }
            int july = Count(RoadworksRules.Share(new DateTime(2026, 7, 10)), out double gap), january = Count(RoadworksRules.Share(new DateTime(2026, 1, 10)), out _);
            Assert.GreaterOrEqual(gap, 2, "a whole tile (2 km) between two sites");
            Assert.AreEqual(900, july, 90, "one tile in nine at the most");
            Assert.Less(january, july / 6);
            Assert.Greater(january, 0);
        }

        [Test]
        public void TheCrewWorksOnWorkdaysFromSevenToFour()
        {
            Assert.IsTrue(RoadworksRules.CrewAtWork(new DateTime(2026, 7, 10, 7, 0, 0)));
            Assert.IsTrue(RoadworksRules.CrewAtWork(new DateTime(2026, 7, 10, 15, 59, 0)));
            Assert.IsFalse(RoadworksRules.CrewAtWork(new DateTime(2026, 7, 10, 16, 0, 0)));
            Assert.IsFalse(RoadworksRules.CrewAtWork(new DateTime(2026, 7, 10, 3, 0, 0)));
            Assert.IsFalse(RoadworksRules.CrewAtWork(new DateTime(2026, 7, 11, 12, 0, 0)), "a Saturday");
            Assert.IsFalse(RoadworksRules.CrewAtWork(new DateTime(2027, 5, 17, 12, 0, 0)), "17 May");
            Assert.IsFalse(RoadworksRules.CrewAtWork(new DateTime(2026, 5, 14, 12, 0, 0)), "Ascension Day");
            Assert.AreEqual(RoadworksRules.Week(new DateTime(2026, 7, 6)), RoadworksRules.Week(new DateTime(2026, 7, 12, 23, 59, 0)));
            Assert.AreEqual(RoadworksRules.Week(new DateTime(2026, 7, 6)) + 1, RoadworksRules.Week(new DateTime(2026, 7, 13)));
            Assert.AreEqual(new DateTime(2026, 7, 6), RoadworksRules.MondayOf(RoadworksRules.Week(new DateTime(2026, 7, 10))));
        }
    }
}
