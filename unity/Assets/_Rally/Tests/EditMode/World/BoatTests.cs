using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Boats (tasks/plan_20261216_boats.md): the season and weather rules, berths along piers, capacity, winter storage on land,
    /// ferry lines, sailboats on the sea, rowing boats on large lakes, the motion, determinism, the harbour table and the models.
    /// A test world: sea south of N 1000 (the shore), land north of it with an east-west road at N 1040.
    /// </summary>
    public class BoatTests
    {
        const double Shore = 1000, RoadN = 1040;

        sealed class TestWorld : IBoatWorld, IRoadQuery
        {
            public readonly List<FootprintBox> HouseList = new List<FootprintBox>();
            public WaterBodies.Lake Lake;   // tile-local to the origin 0,0
            public bool Ready(Utm33 p) => true;
            public float Water(Utm33 p, out float surface, out bool sea)
            {
                if (Lake != null && Lake.Contains(new float2((float)p.E, (float)p.N))) { surface = Lake.Level; sea = false; return 3f; }
                sea = p.N < Shore; surface = sea ? Rally.World.Water.SeaLevel : 0f;
                return sea ? 2.5f : 0f;
            }
            public float Ground(Utm33 p) => p.N < Shore ? -2f : 2f + (float)(p.N - Shore) * 0.01f;
            public IRoadQuery Roads => this;
            public void Houses(Bounds25833 b, List<FootprintBox> output) => output.AddRange(HouseList);
            public void LakesNear(Utm33 p, double radius, List<(Utm33 origin, WaterBodies.Lake lake)> output) { if (Lake != null) output.Add((new Utm33(0, 0), Lake)); }
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - RoadN);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, RoadN), Tangent = new double2(1, 0), Half = 3f };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static readonly DateTime July = new DateTime(2026, 7, 10), January = new DateTime(2026, 1, 20);

        /// <summary>A marina on the shore at E 0 with two piers running 80 m out into the sea.</summary>
        static Harbour Marina(int capacity = 0, HarbourKind kind = HarbourKind.Marina)
        {
            var h = new Harbour { Id = 4242, Kind = kind, Centre = new Utm33(0, Shore), Radius = 60, Capacity = capacity };
            foreach (float x in new[] { -25f, 25f })
            {
                var p = new Pier();
                p.Points.Add(new float2(x, 0)); p.Points.Add(new float2(x, -80));
                h.Piers.Add(p);
            }
            return h;
        }

        static List<Boat> Place(Harbour h, DateTime date, bool summer, TestWorld w, BoatStats st, Func<Utm33, float, bool> ferry = null)
        {
            var list = new List<Boat>();
            BoatPlacement.Harbour(h, date, summer, 240f, w, ferry, list, st);
            return list;
        }

        [Test]
        public void SummerIsMayToSeptember()
        {
            Assert.IsTrue(BoatRules.Summer(July, 59.9, true));
            Assert.IsFalse(BoatRules.Summer(January, 59.9, true));
            Assert.IsFalse(BoatRules.Summer(new DateTime(2026, 10, 15), 59.9, true));
            Assert.IsTrue(BoatRules.Summer(new DateTime(2026, 5, 20), 59.9, true));
            Assert.IsFalse(BoatRules.Summer(new DateTime(2026, 4, 25), 59.9, true));
        }

        [Test]
        public void WeatherGatesSailingAndRowing()
        {
            var nice = WeatherState.Layers(0.2f, 0, 0, 0, WeatherSource.Chosen, 5f, 240f);
            Assert.IsTrue(BoatRules.SailingWeather(true, nice, 14));
            Assert.IsFalse(BoatRules.SailingWeather(false, nice, 14), "winter");
            Assert.IsFalse(BoatRules.SailingWeather(true, nice, 23), "night");
            var rain = nice; rain.PrecipMmH = 1.5f;
            Assert.IsFalse(BoatRules.SailingWeather(true, rain, 14), "rain");
            var gale = nice; gale.WindMs = 15f;
            Assert.IsFalse(BoatRules.SailingWeather(true, gale, 14), "gale");
            var calm = nice; calm.WindMs = 1f;
            Assert.IsFalse(BoatRules.SailingWeather(true, calm, 14), "no wind to sail");
            Assert.IsTrue(BoatRules.RowingWeather(true, calm, 14));
            Assert.IsFalse(BoatRules.RowingWeather(true, nice, 14), "5 m/s is not calm");
        }

        [Test]
        public void SummerBoatsLieAtThePiersAfloatAndApart()
        {
            var w = new TestWorld(); var st = new BoatStats();
            var h = Marina();
            var boats = Place(h, July, true, w, st);
            int berths = BoatPlacement.Berths(h).Count;
            Assert.Greater(berths, 40);
            Assert.Greater(boats.Count, berths / 2, st.ToString());
            Assert.LessOrEqual(boats.Count - st.Moored, berths);
            foreach (var b in boats)
            {
                Assert.IsTrue(b.Afloat);
                Assert.AreEqual(BoatState.Moored, b.State);
                Assert.Less(b.Pos.N, Shore, "in the sea");
                Assert.AreEqual(Rally.World.Water.SeaLevel, b.Y, 1e-4f);
            }
            var s = BoatPlacement.Survey(boats, w, null);
            Assert.AreEqual(0, s.OnLand + s.InWater + s.OnRoad + s.Overlap, s.ToString());
            Span<double2> pts = stackalloc double2[BoatPlacement.SampleCount];
            foreach (var b in boats)
            {
                BoatPlacement.Samples(b.Pos, b.Yaw, BoatRules.Length(b.Kind), BoatRules.Beam(b.Kind), pts);
                for (int i = 0; i < pts.Length; i++) Assert.IsFalse(BoatPlacement.PierHit(h, pts[i], 0f), "a boat on a pier");
            }
        }

        [Test]
        public void CapacityCapsTheBoats()
        {
            var st = new BoatStats();
            var boats = Place(Marina(capacity: 7), July, true, new TestWorld(), st);
            Assert.LessOrEqual(boats.Count, 7);
            Assert.Greater(st.Capped, 0);
        }

        [Test]
        public void WinterBoatsAreCoveredMostOnLandOffTheRoad()
        {
            var w = new TestWorld(); var st = new BoatStats();
            var boats = Place(Marina(), January, false, w, st);
            int land = 0, afloat = 0;
            foreach (var b in boats)
            {
                if (b.State == BoatState.OnLand)
                {
                    land++;
                    Assert.Greater(b.Pos.N, Shore, "stored on land");
                    Assert.Greater(b.Y - BoatRules.Draft(b.Kind), w.Ground(b.Pos), "the keel over the ground");
                }
                else { afloat++; Assert.AreEqual(BoatState.Covered, b.State); }
            }
            Assert.Greater(land, afloat, st.ToString());
            var s = BoatPlacement.Survey(boats, w, null);
            Assert.AreEqual(0, s.OnLand + s.InWater + s.OnRoad + s.Overlap, s.ToString());
        }

        [Test]
        public void FishingHarbourKeepsItsBoatsAfloatInWinter()
        {
            var boats = Place(Marina(kind: HarbourKind.Fishing), January, false, new TestWorld(), new BoatStats());
            foreach (var b in boats) Assert.IsTrue(b.Afloat);
            Assert.IsTrue(boats.Exists(b => b.Kind == BoatKind.FishingBoat && b.State == BoatState.Moored));
        }

        [Test]
        public void SameDateSameBoatsAndABerthKeepsItsBoat()
        {
            var a = Place(Marina(), July, true, new TestWorld(), new BoatStats());
            var b = Place(Marina(), July, true, new TestWorld(), new BoatStats());
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].Pos.E, b[i].Pos.E); Assert.AreEqual(a[i].Kind, b[i].Kind); Assert.AreEqual(a[i].Hull, b[i].Hull); }
            var c = Place(Marina(), July.AddDays(1), true, new TestWorld(), new BoatStats());
            int same = 0;
            foreach (var x in a) foreach (var y in c) if (math.distance(new double2(x.Pos.E, x.Pos.N), new double2(y.Pos.E, y.Pos.N)) < 0.01 && x.State == y.State) { Assert.AreEqual(x.Kind, y.Kind, "the berth's own boat"); same++; }
            Assert.Greater(same, 0);
        }

        [Test]
        public void BoatsKeepOffAFerryLine()
        {
            var layer = new BoatLayer(new HarbourTable(), new TestWorld());
            layer.AddFerryLane(new List<Utm33> { new Utm33(-2000, 900), new Utm33(2000, 900) });
            var st = new BoatStats();
            var boats = Place(Marina(), July, true, new TestWorld(), st, layer.NearFerry);
            Assert.Greater(st.SkipFerry, 0);
            foreach (var b in boats) Assert.Greater(math.abs(b.Pos.N - 900), BoatPlacement.FerryClear - 1);
            layer.Dispose();
        }

        [Test]
        public void SurveyCountsWhatPlacementMustAvoid()
        {
            var w = new TestWorld();
            var a = new Boat { Kind = BoatKind.Motorboat, State = BoatState.Moored, Pos = new Utm33(0, 900) };
            var b = a; b.Pos = new Utm33(1, 901);
            var c = a; c.Pos = new Utm33(0, 1010);   // afloat on land
            var d = a; d.State = BoatState.OnLand; d.Pos = new Utm33(50, 1040);   // stored on the road
            var s = BoatPlacement.Survey(new List<Boat> { a, b, c, d }, w, null);
            Assert.AreEqual(1, s.Overlap); Assert.AreEqual(1, s.OnLand); Assert.AreEqual(1, s.OnRoad);
        }

        [Test]
        public void SailboatsSailOnTheSeaAcrossTheWind()
        {
            var w = new TestWorld();
            var list = new List<BoatCourse>();
            var focus = new Utm33(0, -3000);
            BoatPlacement.Sailing(focus, 3000, July, 240f, 6f, w, null, list);
            Assert.Greater(list.Count, 0);
            Assert.LessOrEqual(list.Count, BoatPlacement.MaxSailing);
            foreach (var c in list)
            {
                Assert.AreEqual(BoatKind.Sailboat, c.Kind);
                Assert.Less(math.max(c.A.N, c.B.N), Shore - 40 + 1e-3, "40 m off the shore");
                var d = c.B.Minus(c.A);
                float hd = math.degrees(math.atan2((float)d.x, (float)d.y));
                float off = math.abs(((hd - 240f) % 180f + 180f) % 180f - 90f);
                Assert.Less(off, 26f, "across the wind");
            }
            var again = new List<BoatCourse>();
            BoatPlacement.Sailing(focus, 3000, July, 240f, 6f, w, null, again);
            Assert.AreEqual(list.Count, again.Count);
            for (int i = 0; i < list.Count; i++) Assert.AreEqual(list[i].A.E, again[i].A.E);
        }

        [Test]
        public void MotionIsContinuousAndStaysOnTheCourse()
        {
            var c = new BoatCourse { Kind = BoatKind.Sailboat, A = new Utm33(0, 0), B = new Utm33(300, 0), Speed = 3f, Phase = 0.3f };
            BoatPlacement.Pose(c, 0, out var p0, out float y0);
            for (double t = 0.1; t < 400; t += 0.1)
            {
                BoatPlacement.Pose(c, t, out var p, out float y);
                Assert.LessOrEqual(math.distance(new double2(p.E, p.N), new double2(p0.E, p0.N)), 3f * 0.1f + 1e-3);
                float dy = math.abs(((y - y0) % 6.2831853f + 9.424778f) % 6.2831853f - 3.1415927f);
                Assert.Less(dy, 0.2f, $"heading jump at {t:0.0}");
                Assert.IsTrue(p.E >= -1e-6 && p.E <= 300 + 1e-6 && math.abs(p.N) < 1e-6);
                p0 = p; y0 = y;
            }
        }

        [Test]
        public void RowingBoatsStayOnALargeLakeNearTheShore()
        {
            var w = new TestWorld();
            var ring = new List<float2> { new float2(5000, 5000), new float2(7000, 5000), new float2(7000, 7000), new float2(5000, 7000) };
            w.Lake = new WaterBodies.Lake { Ring = ring, Level = 120f, Min = new float2(5000, 5000), Max = new float2(7000, 7000) };
            w.HouseList.Add(new FootprintBox { Centre = new double2(5000, 6000), HalfLength = 5, HalfWidth = 4 });
            var list = new List<BoatCourse>();
            BoatPlacement.Rowing(new Utm33(5100, 6000), 1800, July, w, list);
            Assert.Greater(list.Count, 0);
            foreach (var c in list)
            {
                Assert.IsTrue(c.Kind == BoatKind.Rowboat || c.Kind == BoatKind.Canoe);
                Assert.AreEqual(120f, c.Y);
                foreach (var p in new[] { c.A, c.B })
                {
                    Assert.IsTrue(w.Lake.Contains(new float2((float)p.E, (float)p.N)));
                    float shore = (float)math.min(math.min(p.E - 5000, 7000 - p.E), math.min(p.N - 5000, 7000 - p.N));
                    Assert.GreaterOrEqual(shore, 12f);
                }
            }
            var small = new WaterBodies.Lake { Ring = new List<float2> { new float2(0, 0), new float2(500, 0), new float2(500, 500), new float2(0, 500) }, Min = 0, Max = 500 };
            Assert.IsFalse(BoatPlacement.Large(small));
            Assert.IsTrue(BoatPlacement.Large(w.Lake));
        }

        [Test]
        public void HarbourTableHasTheReferenceMarinas()
        {
            var t = HarbourTable.Load();
            Assert.Greater(t.All.Count, 2000);
            var oslo = Proj.ToUtm(new LatLon(59.913, 10.700));   // Frognerkilen
            var near = new List<Harbour>();
            t.Near(oslo, 500, near);
            Assert.IsTrue(near.Exists(h => h.Kind == HarbourKind.Marina && h.Piers.Count > 5), "Frognerkilen's piers");
            near.Clear();
            t.Near(Proj.ToUtm(new LatLon(68.233, 14.567)), 1000, near);   // Svolvær
            Assert.Greater(near.Count, 0);
        }

        [Test]
        public void EveryModelBuildsWithinTheBudget()
        {
            foreach (BoatKind k in Enum.GetValues(typeof(BoatKind)))
                foreach (BoatState s in Enum.GetValues(typeof(BoatState)))
                {
                    var m = BoatMesh.Build(k, s, 1, -1);
                    Assert.Greater(m.vertexCount, 30);
                    Assert.Less(m.vertexCount, 3000, $"{k} {s}");
                    UnityEngine.Object.DestroyImmediate(m);
                }
            var c = BoatMesh.BuildCradle();
            Assert.AreEqual(1f, c.bounds.max.y, 1e-4f);
            UnityEngine.Object.DestroyImmediate(c);
        }
    }
}
