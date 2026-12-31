using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Traffic
{
    /// <summary>Parked cars (owner 2026-12-26): when a place is taken, where a car may stand, its four wheels on the ground, nobody comes or goes in view, a hit.</summary>
    public class ParkedCarsTests
    {
        static readonly TileKey Here = TileKey.At(TileKind.Coarse, new Utm33(263000, 6650000));
        static double2 O => new double2(Here.Origin.E, Here.Origin.N) + 600;

        /// <summary>A village on a slope of <see cref="Slope"/>: a street with villas on both sides, a cross street, a shop with a car park, a cabin, a farm and a track out of it.</summary>
        sealed class Village : IParkedWorld
        {
            public readonly Features F = new Features();
            public readonly RoadGraphData W = new RoadGraphData();
            public readonly RoadGraph G = new RoadGraph();
            public float Slope; public bool In = true, Works; public readonly List<double3> Trees = new List<double3>();
            static long id = 1000;
            public Village()
            {
                Street("residential", new double2(0, 0), new double2(420, 0)); Street("residential", new double2(200, 0), new double2(200, 260)); Street("tertiary", new double2(0, -300), new double2(420, -300)); Street("track", new double2(300, -300), new double2(300, -160));
                for (int i = 0; i < 16; i++) { double x = 15 + 25 * i; if (math.abs(x - 200) < 22) continue; House("house", new double2(x, 16), 11, 8); House("house", new double2(x, -16), 11, 8); }
                House("retail", new double2(250, 150), 30, 20);
                var lot = new RoadArea { Id = id++, Kind = "parking" }; foreach (var p in new[] { new double2(215, 95), new double2(290, 95), new double2(290, 130), new double2(215, 130) }) lot.Outer.Add(U(p)); W.Areas.Add(lot);
                FloatingOrigin.Set(Here.Origin);
                WorkBudget.Reset();
                G.SetTile(Here, W, _ => 100f);
            }
            static Utm33 U(double2 p) => new Utm33(O.x + p.x, O.y + p.y);
            void Street(string kind, double2 a, double2 b)
            {
                var w = new RoadWay { Id = id++ }; w.Tags["highway"] = kind; w.Tags["surface"] = kind == "track" ? "gravel" : "asphalt";
                int n = (int)(math.distance(a, b) / 20); for (int i = 0; i <= n; i++) w.Nodes.Add(U(math.lerp(a, b, i / (double)n)));
                W.Ways.Add(w);
            }
            public void House(string tag, double2 c, double l, double w)
            {
                var b = new Building { Id = id++ }; b.Tags["building"] = tag;
                foreach (var k in new[] { new double2(-l, -w), new double2(l, -w), new double2(l, w), new double2(-l, w) }) b.Polygon.Add(U(c + k * 0.5));
                F.Buildings.Add(b);
            }
            public bool Tile(TileKey key, out Features features, out RoadGraphData ways) { features = F; ways = W; return In; }
            public RoadGraph Roads => G;
            public float PlanGround(double2 p) => 100f + Slope * (float)(p.x - O.x);
            public float Ground(double2 p, float level) => PlanGround(p);
            public bool Dry(double2 p) => true;
            public void Obstacles(Bounds25833 b, List<double3> output) => output.AddRange(Trees);
            public void Stops(Bounds25833 b, List<double3> output) { }
            public bool LotDrawn(double2 p) => true;
            public bool Farmed(double2 p) => false;
            public bool InHouse(double2 p, double2 f, float hl, float hw) => false;
            public bool Closed(double2 p) => Works;
        }

        static readonly DateTime Night = new DateTime(2026, 5, 12, 23, 30, 0), Noon = new DateTime(2026, 5, 12, 12, 0, 0);   // a Tuesday
        static ParkedScene At(DateTime t) => new ParkedScene { Local = t, DrawM = 260f, Cap = 140 };
        static double2 Middle => O + new double2(200, 0);

        static List<ParkedSpot> AllOf(IParkedMap v)
        {
            var planner = new ParkedPlanner(); var all = new List<ParkedSpot>(); var one = new List<ParkedSpot>();
            int2 a = ParkedPlanner.CellOf(O - 200), b = ParkedPlanner.CellOf(O + 600);
            for (int y = a.y; y <= b.y; y++) for (int x = a.x; x <= b.x; x++) { planner.Plan(v, new int2(x, y), one); all.AddRange(one); }
            return all;
        }

        [Test]
        public void HomesFillAtNightAndShopsByDay()
        {
            var day = new DateTime(2026, 5, 12);
            foreach (var k in new[] { ParkedKind.House, ParkedKind.Row, ParkedKind.LotHome, ParkedKind.Street }) Assert.Greater(ParkedRules.Share(k, day, DayPart.Night), 1.5f * ParkedRules.Share(k, day, DayPart.Day), k.ToString());
            foreach (var k in new[] { ParkedKind.Shop, ParkedKind.LotWork }) Assert.Greater(ParkedRules.Share(k, day, DayPart.Day), 5f * ParkedRules.Share(k, day, DayPart.Night), k.ToString());
            Assert.AreEqual(ParkedRules.ChurchShare, ParkedRules.Share(ParkedKind.Church, new DateTime(2026, 5, 10), DayPart.Day), "a Sunday");
            Assert.Less(ParkedRules.Share(ParkedKind.Church, day, DayPart.Day), 0.2f);
            Assert.AreEqual(ParkedRules.CabinShare, ParkedRules.Share(ParkedKind.Cabin, new DateTime(2026, 4, 3), DayPart.Day), "Good Friday");
            Assert.AreEqual(ParkedRules.CabinShare, ParkedRules.Share(ParkedKind.Cabin, new DateTime(2026, 7, 15), DayPart.Night), "July");
            Assert.Less(ParkedRules.Share(ParkedKind.Cabin, day, DayPart.Night), 0.2f);
            // One night is one part of one date, over midnight.
            Assert.AreEqual(DayPart.Night, ParkedRules.PartOf(Night)); Assert.AreEqual(ParkedRules.DateOf(Night), ParkedRules.DateOf(Night.AddHours(5)));
            Assert.AreNotEqual(ParkedRules.DateOf(Night), ParkedRules.DateOf(Night.AddHours(9)));
            // Whoever is home by day is home that night too.
            for (ulong s = 1; s < 3000; s++) if (ParkedRules.Taken(s, ParkedKind.House, day, DayPart.Day)) Assert.IsTrue(ParkedRules.Taken(s, ParkedKind.House, day, DayPart.Night));
        }

        [Test]
        public void AStreetCarLeavesTheLaneFree()
        {
            for (float half = 1.25f; half < 8f; half += 0.05f)
                foreach (int lanes in new[] { 1, 2 })
                {
                    float w = half / lanes, over = ParkedRules.Intrusion(half, w);
                    if (over < 0f) { Assert.Less(2f * half, 3f); continue; }
                    float lane = half - 0.5f * w;   // TrafficNet.LaneOffset of the outermost lane
                    if (over > 0f) Assert.GreaterOrEqual(half - over - lane, 2.02f * 0.5f + 0.34f, "half " + half);
                    Assert.GreaterOrEqual(2f * half - over, 3f, "half " + half);
                }
        }

        [Test]
        public void EveryCarStandsClearInItsOwnCell()
        {
            var v = new Village(); var all = AllOf(v);
            Assert.Greater(all.Count(s => s.Kind == ParkedKind.House), 14, "by most of the villas"); Assert.Greater(all.Count(s => s.Kind == ParkedKind.LotWork), 20, "on the shop's car park"); Assert.Greater(all.Count(s => s.Kind == ParkedKind.Street), 0, "in the street");
            foreach (var s in all)
            {
                var t = s.Vehicle; double hl = t.Length * 0.5, hw = t.Width * 0.5; double2 f = s.Forward, r = new double2(f.y, -f.x); string id = $"{s.Kind} at {s.P - O}";
                foreach (var b in v.F.Buildings) Assert.IsFalse(ParkedPlanner.Meets(s.P, f, hl, hw, b.Polygon, true), id + " in a house");
                var cell = ParkedPlanner.CellOf(s.P);
                for (int k = 0; k < 4; k++)
                {
                    var q = s.P + f * ((k & 1) == 0 ? hl : -hl) + r * ((k & 2) == 0 ? hw : -hw);
                    Assert.AreEqual(cell, ParkedPlanner.CellOf(q), id + " over its cell's edge");
                    if (!v.G.Nearest(new Utm33(q.x, q.y), 20, RoadLayer.Ground, out var hit)) continue;
                    if (s.Kind == ParkedKind.Street) Assert.Less(hit.Half - hit.Distance, 0.6, id + " in the lane"); else Assert.Greater(hit.Distance, hit.Half, id + " on a road");
                }
                if (s.Kind == ParkedKind.Street) { var d = math.abs(s.P - O - new double2(200, 0)); Assert.Greater(math.max(d.x, d.y), 5.0, id + " in the crossing"); }
                foreach (var o in all) if (o.Seed != s.Seed || !o.P.Equals(s.P)) Assert.IsFalse(Obb.Overlap(o.P, o.Forward, o.Vehicle.Length * 0.5f, o.Vehicle.Width * 0.5f, s.P, f, (float)hl, (float)hw, out _), id + " in another car");
            }
            // The same again, and from another visit's order.
            var again = AllOf(v); Assert.AreEqual(all.Count, again.Count);
            for (int i = 0; i < all.Count; i++) { Assert.AreEqual(all[i].P, again[i].P); Assert.AreEqual(all[i].Type, again[i].Type); }
        }

        /// <summary>One big car park round a place, its house drawn as a landmark.</summary>
        sealed class ParkAt : IParkedMap
        {
            readonly Features f = new Features(); readonly RoadGraphData w = new RoadGraphData(); readonly RoadGraph g = new RoadGraph();
            public ParkAt(LandmarkSpec s)
            {
                Utm33 U(double x, double y) => new Utm33(s.Anchor.x + x, s.Anchor.y + y);
                var lot = new RoadArea { Id = 7, Kind = "parking" }; foreach (var (x, y) in new[] { (-32, -32), (32, -32), (32, 32), (-32, 32) }) lot.Outer.Add(U(x, y)); w.Areas.Add(lot);
                foreach (int y in new[] { -22, 22 }) { var way = new RoadWay { Id = 100 + y }; way.Tags["highway"] = "service"; way.Tags["service"] = "parking_aisle"; for (int x = -30; x <= 30; x += 10) way.Nodes.Add(U(x, y)); w.Ways.Add(way); }
                var b = new Building { Id = s.Id }; b.Tags["building"] = "toilets"; foreach (var q in s.Footprint) b.Polygon.Add(U(q.x, q.y)); f.Buildings.Add(b);
                var key = TileKey.At(TileKind.Coarse, U(0, 0)); FloatingOrigin.Set(key.Origin); WorkBudget.Reset(); g.SetTile(key, w, _ => 100f);
            }
            public bool Tile(TileKey key, out Features features, out RoadGraphData ways) { features = f; ways = w; return true; }
            public RoadGraph Roads => g;
            public float PlanGround(double2 p) => 100f;
            public bool Dry(double2 p) => true;
            public void Obstacles(Bounds25833 b, List<double3> output) { }
            public void Stops(Bounds25833 b, List<double3> output) { }
            public bool LotDrawn(double2 p) => true;
            public bool Farmed(double2 p) => false;
            public bool InHouse(double2 p, double2 f, float hl, float hw) => false;
        }

        /// <summary>The coordinator, 2026-12-31: at Flotane a parked car stood right against the building's corner. A metre at least, from what is drawn.</summary>
        [Test]
        public void ParkedCarsKeepAMetreFromTheRestStops([Values("flotane", "gulldassen", "akkarvikodden", "hellaga", "ureddplassen", "strombu")] string slug)
        {
            var s = Array.Find(LandmarkTable.All, x => x.Slug == slug); var cars = new List<ParkedSpot>(); var one = new List<ParkedSpot>(); var planner = new ParkedPlanner(); var map = new ParkAt(s);
            int2 a = ParkedPlanner.CellOf(s.Anchor - 40), b = ParkedPlanner.CellOf(s.Anchor + 40);
            for (int y = a.y; y <= b.y; y++) for (int x = a.x; x <= b.x; x++) { planner.Plan(map, new int2(x, y), one); cars.AddRange(one); }
            Assert.Greater(cars.Count, 0, "a car park with nobody on it says nothing");
            var edges = new List<(double2 a, double2 b, double half)>(); Landmarks.OutlinesIn(s.Anchor - 60, s.Anchor + 60, (p, q, h) => edges.Add((p, q, h))); Assert.Greater(edges.Count, 0);
            foreach (var c in cars)
            {
                var v = c.Vehicle; double2 f = c.Forward;
                foreach (var e in edges) Assert.IsFalse(ParkedPlanner.SegmentIn(e.a, e.b, c.P, f, v.Length * 0.5 + e.half + 0.9, v.Width * 0.5 + e.half + 0.9), $"{slug}: a car {c.P - s.Anchor} stands against it");
            }
        }

        [Test]
        public void ATreeOrASteepBankKeepsTheCarAway()
        {
            var v = new Village(); var all = AllOf(v); var s = all.First(x => x.Kind == ParkedKind.House);
            v.Trees.Add(new double3(s.P, 0.2));
            Assert.IsFalse(AllOf(v).Any(x => math.distance(x.P, s.P) < 0.5), "in the tree");
            v.Trees.Clear(); v.Slope = 0.3f;
            Assert.AreEqual(0, AllOf(v).Count(x => x.Kind == ParkedKind.House && math.abs(x.Forward.x) > 0.9), "up a 30 % bank");
        }

        [Test]
        public void FourWheelsOnTheGround()
        {
            var v = new Village { Slope = 0.08f }; var s = AllOf(v).First(x => x.Kind == ParkedKind.House);
            for (int turn = 0; turn < 8; turn++)
            {
                s.Yaw = turn * 0.8f;
                var k = new ParkedCars.Car { Spot = s }; ParkedCars.Seat(v, ref k);
                Assert.IsTrue(k.Seated); Assert.IsFalse(k.Bad);
                var t = s.Vehicle;
                foreach (float z in new[] { t.FrontAxleZ, t.RearAxleZ })
                    foreach (float x in new[] { -0.8f, 0.8f })
                    {
                        var q = k.Turn * new Vector3(x, 0, z);
                        Assert.AreEqual(v.Ground(s.P + new double2(q.x, q.z), float.NaN), k.Y + q.y, 0.03f, "a wheel");
                    }
                Assert.Greater(Vector3.Dot(k.Turn * Vector3.forward, new Vector3((float)s.Forward.x, 0, (float)s.Forward.y)), 0.99f);
            }
        }

        [Test]
        public void NobodyComesOrGoesInViewUnlessTheClockJumps()
        {
            var v = new Village(); var p = new ParkedCars(v); var t = new DateTime(2026, 5, 12, 21, 59, 0);
            p.BuildAll(Middle, At(t));
            var was = Out(p); Assert.Greater(was.Count, 10);
            for (int i = 1; i <= 300; i++) p.Update(Middle, At(t.AddSeconds(i)), i, false);   // over 22:00
            CollectionAssert.AreEqual(was, Out(p), "the evening's cars stay while they are seen");
            p.Update(Middle, At(new DateTime(2026, 5, 13, 11, 0, 0)), 301, false);   // TIME set by hand
            CollectionAssert.AreNotEqual(was, Out(p));
            // Another player who comes at that hour finds the same.
            var q = new ParkedCars(v); q.BuildAll(Middle, At(new DateTime(2026, 5, 13, 11, 0, 0)));
            CollectionAssert.AreEqual(Out(q), Out(p));
            // A race: its road is closed; roadworks: no car in them; the snowbanks: none in the street.
            var race = At(t); race.Race = true; q.BuildAll(Middle, race); Assert.IsFalse(q.All.Any(c => c.Out && c.Spot.Kind == ParkedKind.Street));
            var snow = At(t); snow.Snow = new float4(1, 0, 1, 0); q = new ParkedCars(v); q.BuildAll(Middle, snow); Assert.IsFalse(q.All.Any(c => c.Out && c.Spot.Kind == ParkedKind.Street)); Assert.Greater(q.Still.Take(q.Count).Max(c => c.Snow), 0.5f);
        }
        static List<string> Out(ParkedCars p) => p.All.Where(c => c.Out).Select(c => $"{c.Spot.P}").OrderBy(x => x).ToList();

        [Test]
        public void MoreAtNightAndNeverMoreThanTheCap()
        {
            var v = new Village(); var p = new ParkedCars(v);
            p.BuildAll(Middle, At(Night)); int home = p.All.Count(c => c.Stands && c.Spot.Kind <= ParkedKind.SecondCar), shop = p.All.Count(c => c.Stands && c.Spot.Kind == ParkedKind.LotWork);
            p.BuildAll(Middle, At(Noon)); Assert.Greater(home, p.All.Count(c => c.Stands && c.Spot.Kind <= ParkedKind.SecondCar)); Assert.Less(shop, p.All.Count(c => c.Stands && c.Spot.Kind == ParkedKind.LotWork));
            var few = At(Noon); few.Cap = 12; p.BuildAll(Middle, few); Assert.LessOrEqual(p.Count, 12); Assert.Less(p.Reach, 260f);
            Assert.AreEqual((260f, 140), ParkedRules.Limits(false, 0));
            float d = 999; int cap = 999;
            for (int step = 0; step <= QualityLadder.Steps; step++) { var l = ParkedRules.Limits(false, step); Assert.LessOrEqual(l.drawM, d); Assert.LessOrEqual(l.cap, cap); (d, cap) = l; Assert.LessOrEqual(ParkedRules.Limits(true, step).cap, cap); }
        }

        [Test]
        public void AParkedCarIsHitOnceAndNotDrivenThrough()
        {
            var v = new Village(); var p = new ParkedCars(v); p.BuildAll(Middle, At(Night));
            var c = p.All.First(x => x.Stands); var f = c.Spot.Forward; int hits = 0, pushes = 0; float speed = 0; double2 n = 0;
            var me = new TrafficObstacle { Position = c.Spot.P - f * 3.5, Forward = f, Velocity = f * 10, HalfLength = 2f, HalfWidth = 0.9f, Mass = 1400 };
            for (int i = 0; i < 5; i++) p.Contacts(me, c.Y, 10f + i * 0.02f, (a, depth) => { pushes++; n = a; Assert.Greater(depth, 0f); }, (a, closing, type) => { hits++; speed = closing; });
            Assert.AreEqual(1, hits); Assert.AreEqual(5, pushes); Assert.AreEqual(10f, speed, 0.01f); Assert.Less(math.dot(n, f), -0.99, "back the way it came");
            p.Contacts(me, c.Y + 6f, 20f, (a, d) => Assert.Fail("on a bridge over it"), (a, b, d) => Assert.Fail());
            Assert.IsTrue(p.StandsAt(c.Spot.P, 0f, 0f)); Assert.IsFalse(p.BesideAt(O - 500, 0f, 0f));
        }

        [Test]
        public void LevelsGetCoarserWithTheDistance()
        {
            foreach (bool detailed in new[] { true, false }) { int was = 0; for (float d = 0; d < 300; d += 5) { int l = TrafficView.StillLevel(d, detailed); Assert.GreaterOrEqual(l, was); was = l; } Assert.AreEqual(3, was); }
            Assert.AreEqual(1, TrafficView.StillLevel(5f, false), "no full body on a phone");
        }
    }
}
