using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.World
{
    /// <summary>Snow poles, snowbanks and the road's winter / wet globals (tasks/plan_20261212_roadlook.md), and unmarked residential streets.</summary>
    public class RoadsideWinterTests
    {
        static DateTime D(int y, int m, int d) => new DateTime(y, m, d);
        const double E0 = 260000, N0 = 6780000;   // a tile corner (multiples of the coarse size are not needed: bounds are given)

        /// <summary>A run of way <paramref name="id"/>: samples every 5 m from S = <paramref name="s0"/> along <paramref name="pts"/> (local metres).</summary>
        static RoadPolyline Line(long id, string kind, int kmh, float paved, float y, float s0, params double2[] pts)
        {
            var sm = new List<RoadSample>();
            float s = s0;
            for (int k = 0; k + 1 < pts.Length; k++)
            {
                double len = math.distance(pts[k], pts[k + 1]);
                int n = (int)math.ceil(len / 5);
                for (int j = 0; j < n; j++)
                {
                    var p = math.lerp(pts[k], pts[k + 1], j / (double)n);
                    sm.Add(new RoadSample { P = new double2(E0, N0) + p, RoadY = y, S = s });
                    s += (float)(len / n);
                }
            }
            sm.Add(new RoadSample { P = new double2(E0, N0) + pts[pts.Length - 1], RoadY = y, S = s });
            return new RoadPolyline { Id = id, Kind = kind, Kmh = kmh, Lanes = LaneSpec.OfWidth(paved), Paved = true, Samples = sm, Length = s - s0,
                                      Nodes = new List<(long, float)>(), Style = RoadMarkings.StyleOf(new Dictionary<string, string> { { "highway", kind } }, true) };
        }

        static Bounds25833 Box(double x0, double y0, double x1, double y1) => new Bounds25833(E0 + x0, N0 + y0, E0 + x1, N0 + y1);
        static readonly Bounds25833 All = Box(-5000, -5000, 5000, 5000);

        static List<SnowPole> Poles(Bounds25833 own, float treeLine, params RoadPolyline[] lines)
        {
            var o = new List<SnowPole>();
            RoadsideWinter.Poles(new List<RoadPolyline>(lines), own, null, treeLine, o);
            return o;
        }

        /// <summary>Owner 26 Dec 2026: "The snow sticks should not stop the car wen driven into, the should bend down and pop back up when car has passed".</summary>
        [Test]
        public void ASnowPoleBendsUnderACarAndSwingsBackUp([Values(60f, 12f)] float fps)
        {
            var b = new PoleBend(); var foot = new double2(100.9, 50); float dt = 1f / fps; float most = 0f, back = 0f; int up = -1;
            PoleBend.Body At(double n) => new PoleBend.Body { At = new double2(100, n), Yaw = 0f, HalfLength = 2.2f, HalfWidth = 0.95f, Way = 1f };
            Assert.IsFalse(PoleBend.Covers(At(40), foot)); Assert.IsTrue(PoleBend.Covers(At(49), foot));
            double pos = 30;
            for (int k = 0; k < 4f * fps; k++)
            {
                pos += 20.0 / fps; b.Touch(At(pos), foot); b.Step(dt);
                float a = b.Poles.Count > 0 ? b.Poles[0].Angle : 0f; most = math.max(most, a); if (pos > 53) back = math.min(back, a);
                if (pos > 53 && b.Poles.Count == 0 && up < 0) up = k;
            }
            Assert.AreEqual(PoleBend.Flat, most, 0.01f, "flat under the car"); Assert.Less(back, -0.1f, "it swings past upright"); Assert.Greater(up, 0, "and stands again");
        }

        [Test]
        public void PolesShowFromOctoberToFebruaryOnlyWithSnow()
        {
            Assert.IsTrue(RoadsideWinter.PoleSeason(D(2027, 1, 15), 1f));
            Assert.IsTrue(RoadsideWinter.PoleSeason(D(2026, 10, 1), 0.5f), "October with snow");
            Assert.IsTrue(RoadsideWinter.PoleSeason(D(2027, 2, 28), RoadsideWinter.PoleSnow), "February, patchy snow");
            Assert.IsFalse(RoadsideWinter.PoleSeason(D(2026, 12, 20), 0.1f), "December without snow (the coast): none");
            Assert.IsFalse(RoadsideWinter.PoleSeason(D(2027, 3, 1), 1f), "March: none, even in the snow");
            Assert.IsFalse(RoadsideWinter.PoleSeason(D(2026, 9, 30), 1f), "September: none");
            Assert.IsFalse(RoadsideWinter.PoleSeason(D(2027, 7, 1), 0f));
        }

        [Test]
        public void PublicRoadsOutsideTownCentresGetPoles()
        {
            Assert.IsTrue(RoadsideWinter.WantsPoles("trunk", 80, false));
            Assert.IsTrue(RoadsideWinter.WantsPoles("secondary", 60, false));
            Assert.IsTrue(RoadsideWinter.WantsPoles("unclassified", 50, false), "a small rural road (class default 50 km/h)");
            Assert.IsTrue(RoadsideWinter.WantsPoles("tertiary", 50, false), "a village road; lit streets are left out by their street lights");
            Assert.IsFalse(RoadsideWinter.WantsPoles("tertiary", 40, false), "a town centre's 40 zone");
            Assert.IsTrue(RoadsideWinter.WantsPoles("residential", 60, false), "a rural residential road");
            Assert.IsFalse(RoadsideWinter.WantsPoles("residential", 50, false), "a town street");
            Assert.IsFalse(RoadsideWinter.WantsPoles("motorway", 110, false));
            Assert.IsFalse(RoadsideWinter.WantsPoles("service", 80, false));
            Assert.IsFalse(RoadsideWinter.WantsPoles("track", 80, false));
            Assert.IsFalse(RoadsideWinter.WantsPoles("primary", 80, true), "a roundabout ring");
            Assert.AreEqual(0, Poles(All, float.PositiveInfinity, Line(1, "residential", 0, 7, 100, 0, new double2(0, 0), new double2(1000, 0))).Count,
                "residential: class default 50 km/h");
            Assert.Greater(Poles(All, float.PositiveInfinity, Line(2, "unclassified", 0, 4, 100, 0, new double2(0, 0), new double2(1000, 0))).Count, 30,
                "an unclassified road without a maxspeed tag");
        }

        [Test]
        public void MainRoadsAreSaltedBareWhereSmallRoadsBesideThemArePackedSnow()
        {
            // Lillehammer, 20 January, 200 m: the model's cover is full winter.
            var date = D(2027, 1, 20);
            Assert.AreEqual(WinterClass.DkA, WinterRoads.ClassFor("trunk", true, 61.1, 200f));
            Assert.AreEqual(WinterClass.DkB, WinterRoads.ClassFor("primary", true, 61.1, 200f));
            Assert.AreEqual(WinterClass.DkC, WinterRoads.ClassFor("secondary", true, 61.1, 200f));
            Assert.AreEqual(WinterClass.DkD, WinterRoads.ClassFor("tertiary", true, 61.1, 200f));
            Assert.AreEqual(WinterClass.DkD, WinterRoads.ClassFor("primary", false, 61.1, 200f), "every gravel road");
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(date, 61.1, 200f, false, WinterRoads.ClassFor("trunk", true, 61.1, 200f)), "E6: salted bare");
            Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(date, 61.1, 200f, false, WinterRoads.ClassFor("primary", true, 61.1, 200f)), "bare wheel tracks");
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(date, 61.1, 200f, false, WinterRoads.ClassFor("unclassified", true, 61.1, 200f)), "a small road: packed");
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(date, 61.1, 200f, false, WinterRoads.ClassFor("track", false, 61.1, 200f)), "a gravel road: packed");
            // The spring day the model's cover is thin (0.5–0.9): DkC (secondary) icy, DkD still packed snow.
            var march = D(2027, 2, 15);
            while (WinterRoads.SnowCover(march, 61.1, 200f, false) >= 0.9f) march = march.AddDays(1);
            Assert.That(WinterRoads.SnowCover(march, 61.1, 200f, false), Is.InRange(0.5f, 0.9f), $"a thin-cover day ({march:yyyy-MM-dd})");
            Assert.AreEqual(WinterRoad.Ice, WinterRoads.At(march, 61.1, 200f, false, WinterClass.DkC));
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(march, 61.1, 200f, false, WinterClass.DkD));
            // Up north and in the mountains the main roads run as DkC: packed in the cold middle of the winter.
            Assert.AreEqual(WinterClass.DkC, WinterRoads.ClassFor("trunk", true, 69.6, 20f));
            Assert.AreEqual(WinterRoad.PackedSnow, WinterRoads.At(D(2027, 2, 15), 69.6, 20f, false, WinterRoads.ClassFor("trunk", true, 69.6, 20f)));
            Assert.AreEqual(WinterClass.DkC, WinterRoads.ClassFor("primary", true, 61.4, 1000f));
            // Summer: every class bare.
            foreach (WinterClass c in Enum.GetValues(typeof(WinterClass))) Assert.AreEqual(WinterRoad.Bare, WinterRoads.At(D(2027, 7, 1), 61.1, 200f, false, c));
            // The ribbon carries the class for Rally/Road (the same rule as ClassFor's road classes).
            Dictionary<string, string> T(string k) => new Dictionary<string, string> { { "highway", k } };
            Assert.AreEqual(RoadMarkings.WinterBitA, RoadMarkings.StyleOf(T("trunk"), true));
            Assert.AreEqual(RoadMarkings.WinterBitB, RoadMarkings.StyleOf(T("primary"), true));
            Assert.AreEqual(RoadMarkings.WinterBitA | RoadMarkings.WinterBitB, RoadMarkings.StyleOf(T("secondary"), true));
            Assert.AreEqual(0, RoadMarkings.StyleOf(T("trunk"), false), "gravel: DkD");
        }

        [Test]
        public void PolesStandBothSidesBeyondTheShoulderEvery50mOnALowlandStraight()
        {
            var line = Line(7, "secondary", 80, 7, 100, 0, new double2(0, 0), new double2(1000, 0));
            var poles = Poles(All, 900f, line);
            float flat = RoadConstants.FlatHalf(3.5f);
            int left = 0, right = 0;
            foreach (var p in poles)
            {
                double y = p.P.y - N0;
                Assert.That(math.abs(y), Is.InRange(flat + RoadsideWinter.PoleOut - RoadsideWinter.PoleJitter - 0.01, flat + RoadsideWinter.PoleOut + RoadsideWinter.PoleJitter + 0.01), "beyond the flat band");
                Assert.That(p.Height, Is.InRange(1.85f, 2.15f), "a lowland pole is about 2 m");
                if (y > 0) left++; else right++;
            }
            Assert.That(left, Is.InRange(19, 21)); Assert.That(right, Is.InRange(19, 21));
        }

        [Test]
        public void PolesAreTheSameInEveryTileLayoutAndRun()
        {
            var whole = Line(42, "primary", 80, 8, 100, 0, new double2(0, 0), new double2(600, 0), new double2(900, 300), new double2(1500, 300));
            var a = Poles(All, float.PositiveInfinity, whole);
            // Two tiles split at x = 700: each owns the poles whose foot is inside it.
            var split = Poles(Box(-5000, -5000, 700, 5000), float.PositiveInfinity, whole);
            split.AddRange(Poles(Box(700, -5000, 5000, 5000), float.PositiveInfinity, whole));
            Assert.AreEqual(a.Count, split.Count, "no pole lost or doubled at the tile border");
            // A later run of the same way (cut at a tile, its S counted from the way's start) puts its poles where the whole run does.
            var cut = Line(42, "primary", 80, 8, 100, 600, new double2(600, 0), new double2(900, 300), new double2(1500, 300));
            var b = Poles(All, float.PositiveInfinity, cut);
            Assert.Greater(b.Count, 10);
            foreach (var p in b)
            {
                double best = double.MaxValue;
                foreach (var q in a) best = math.min(best, math.distance(p.P, q.P));
                Assert.Less(best, 0.05, "a pole of the cut run stands where the whole run has one");
            }
        }

        [Test]
        public void PolesThickenInBendsAndInTheMountainsAndKeepClearOfJunctionsAndBridges()
        {
            // A lowland straight vs the same road over the tree line.
            var low = Poles(All, 1000f, Line(3, "secondary", 80, 7, 200, 0, new double2(0, 0), new double2(1000, 0)));
            var high = Poles(All, 1000f, Line(3, "secondary", 80, 7, 1100, 0, new double2(0, 0), new double2(1000, 0)));
            Assert.That(high.Count, Is.GreaterThan(low.Count * 1.8), "every 25 m in the mountains");
            foreach (var p in high) Assert.That(p.Height, Is.InRange(3.35f, 3.65f), "tall mountain poles");
            // A tight zigzag keeps every lattice pole.
            var bend = Poles(All, float.PositiveInfinity, Line(4, "secondary", 80, 7, 200, 0, new double2(0, 0), new double2(100, 0), new double2(100, 100), new double2(200, 100), new double2(200, 200), new double2(300, 200)));
            Assert.That(bend.Count, Is.GreaterThan(2 * 500 / 50 + 4), "more than every 50 m through the bends");
            // A junction node at S = 500 and a bridge from S = 700 to 800.
            var line = Line(5, "secondary", 80, 7, 200, 0, new double2(0, 0), new double2(1000, 0));
            line.Nodes.Add((123L, 500f));
            for (int i = 0; i < line.Samples.Count; i++) { var s = line.Samples[i]; if (s.S >= 700 && s.S <= 800) { s.Bridge = true; line.Samples[i] = s; } }
            foreach (var p in Poles(All, 1000f, line))
            {
                double x = p.P.x - E0;
                Assert.That(math.abs(x - 500), Is.GreaterThan(RoadsideWinter.JunctionClear - 1.0), "clear of the junction");
                Assert.IsFalse(x > 694 && x < 806, "none on the bridge");
            }
        }

        [Test]
        public void BanksRunOnAcrossAWayJoinAndBreakOnlyForASideRoadsMouth()
        {
            // Owner 2026-12-16: "make sure the piles run along the roads, but not blocking exits/side roads". A primary road made of two OSM
            // ways joined end to end at x = 400 (node 7) and a 4 m side road joining it at x = 700 (node 8, the side road's start).
            var a = Line(21, "primary", 80, 7, 100, 0, new double2(0, 0), new double2(400, 0));
            var b = Line(22, "primary", 80, 7, 100, 0, new double2(400, 0), new double2(1000, 0));
            var side = Line(23, "residential", 50, 4, 100, 0, new double2(700, 0), new double2(700, 200));
            a.WayLength = 400; b.WayLength = 600; side.WayLength = 200;
            a.Nodes.Add((7L, 400f)); b.Nodes.Add((7L, 0f)); b.Nodes.Add((8L, 300f)); side.Nodes.Add((8L, 0f));
            var o = new List<BankPoint>();
            RoadsideWinter.Banks(new List<RoadPolyline> { a, b, side }, All, new Utm33(E0, N0), o);
            var xs = new List<float>();
            foreach (var p in o) if (p.P.y == 0) xs.Add(p.P.x);
            xs.Sort();
            float gapJoin = float.MaxValue, gapMouth = 0;
            for (int k = 0; k + 1 < xs.Count; k++)
            {
                if (xs[k] <= 400 && xs[k + 1] >= 400) gapJoin = xs[k + 1] - xs[k];
                if (xs[k] < 700 && xs[k + 1] > 700) gapMouth = xs[k + 1] - xs[k];
            }
            Assert.LessOrEqual(gapJoin, RoadsideWinter.BankStep + 0.01f, "no gap where the road just goes on as the next way");
            foreach (var p in o) if (p.P.y == 0 && math.abs(p.P.x - 400) < 0.01f) Assert.IsTrue(p.Joined, "and no slope down to the ground at the join");
            float mouth = 2 * (RoadConstants.FlatHalf(side.Lanes.Half) + RoadsideWinter.MouthMargin);
            Assert.GreaterOrEqual(gapMouth, mouth - 0.01f, "the side road's mouth stays open");
            Assert.LessOrEqual(gapMouth, mouth + 2 * RoadsideWinter.BankStep, "and only about its width");
        }

        [Test]
        public void BanksRunAlongPublicRoadsWithGapsAtJunctionsAndBridges()
        {
            var line = Line(9, "primary", 80, 7, 100, 0, new double2(0, 0), new double2(1000, 0));
            line.Nodes.Add((5L, 300f));
            for (int i = 0; i < line.Samples.Count; i++) { var s = line.Samples[i]; if (s.S >= 600 && s.S <= 650) { s.Bridge = true; line.Samples[i] = s; } }
            var service = Line(10, "service", 0, 4, 100, 0, new double2(0, 50), new double2(500, 50));
            var joining = Line(14, "secondary", 60, 12, 100, 0, new double2(300, 0), new double2(300, -45));   // a wide road joining at node 5
            joining.WayLength = 45; joining.Nodes.Add((5L, 0f)); line.WayLength = 1000;
            var ped = Line(11, "pedestrian", 0, 6, 100, 0, new double2(0, -50), new double2(500, -50));
            var res = Line(12, "residential", 0, 6, 100, 0, new double2(0, 100), new double2(500, 100));
            var o = new List<BankPoint>();
            RoadsideWinter.Banks(new List<RoadPolyline> { line, service, ped, res, joining }, All, new Utm33(E0, N0), o);
            int starts = 0;
            foreach (var b in o)
            {
                Assert.AreNotEqual(50f, b.P.y, "no bank along a service road"); Assert.AreNotEqual(-50f, b.P.y, "none along a pedestrian street");
                if (b.P.y != 0) continue;
                if (b.Start) starts++;
                Assert.That(math.abs(b.P.x - 300), Is.GreaterThan(RoadsideWinter.BankClear - 0.01), "a gap at the junction");
                Assert.IsFalse(b.P.x > 599 && b.P.x < 651, "a gap on the bridge");
                Assert.That(b.Base, Is.InRange(RoadsideWinter.MainBank * 0.75f - 1e-3f, RoadsideWinter.MainBank * 1.25f + 1e-3f));
                Assert.IsTrue(b.Main);
            }
            Assert.AreEqual(3, starts, "three runs: before the junction, to the bridge, after it");
            Assert.IsTrue(o.Exists(b => b.P.y == 100 && !b.Main), "a residential street gets a lower bank");
            // A station every 5 m sample on the straight (the bank's lumps need them), less the gaps.
            int main = o.FindAll(b => b.P.y == 0).Count;
            Assert.That(main, Is.InRange(180, 202));
        }

        [Test]
        public void RoadWindowIsTheGripModelsSnowCover()
        {
            foreach (var (lat, coast) in new[] { (61.1, false), (59.9, false), (60.4, true), (69.6, false) })
                foreach (var date in new[] { D(2027, 1, 15), D(2026, 11, 20), D(2027, 3, 25), D(2027, 4, 20), D(2026, 12, 12) })
                    foreach (float h in new[] { 0f, 300f, 900f, 1400f })
                    {
                        var p = RoadsideWinter.RoadShaderParams(date, lat, coast);
                        float t = math.saturate(math.min(p.x + p.y * h, p.z)), shader = t * t * (3 - 2 * t);
                        Assert.AreEqual(WinterRoads.SnowCover(date, lat, h, coast), shader, 0.02f, $"{date:yyyy-MM-dd} {lat} {h} m coast {coast}");
                        Assert.AreEqual(coast ? 1f : 0f, p.w);
                    }
        }

        [Test]
        public void ThawAndTheWetLink()
        {
            Assert.AreEqual(1f, RoadsideWinter.Thaw(0.6f, 0f, float.NaN), 1e-4, "snow beside a bare road: meltwater");
            Assert.AreEqual(0f, RoadsideWinter.Thaw(1f, 1f, float.NaN), 1e-4, "full winter: packed, not thawing");
            Assert.AreEqual(0f, RoadsideWinter.Thaw(0f, 0f, 12f), 1e-4, "summer");
            Assert.Greater(RoadsideWinter.Thaw(1f, 1f, 4f), 0.9f, "above freezing on a snowy road");
            Assert.Less(RoadsideWinter.Thaw(0.6f, 0f, -8f), 0.5f, "a hard frost holds the melt");
            Assert.AreEqual((0.7f, 0.7f), RoadsideWinter.WetFromQuery("?drive=61,10&wet=0.7").Value);
            Assert.AreEqual((0.5f, 0.25f), RoadsideWinter.WetFromQuery("?wet=0.5,0.25&t=noon").Value, "after the rain: a half dry film, puddles left");
            Assert.AreEqual(1f, RoadsideWinter.WetFromQuery("wet=3").Value.film, 1e-5);
            Assert.IsNull(RoadsideWinter.WetFromQuery("?drive=61,10"));
        }

        [Test]
        public void ResidentialAndServiceStreetsAreUnmarked()
        {
            Dictionary<string, string> T(string k) => new Dictionary<string, string> { { "highway", k } };
            // Town streets also carry the kerb bit (KerbTests, owner 2026-12-17): the markings are the bits under it.
            int M(string k) => RoadMarkings.StyleOf(T(k), true) & ~RoadMarkings.KerbBit;
            Assert.AreEqual(RoadMarkings.UnmarkedBit, M("residential"));
            Assert.AreEqual(RoadMarkings.UnmarkedBit, M("living_street"));
            Assert.AreEqual(RoadMarkings.UnmarkedBit, M("service"));
            Assert.AreEqual(0, RoadMarkings.StyleOf(T("tertiary"), true), "a tertiary road keeps its N302 lines");
            Assert.AreEqual(0, M("unclassified"));
            Assert.AreEqual(RoadMarkings.PlainBit, RoadMarkings.StyleOf(T("pedestrian"), true));
        }

        [Test]
        public void PolesKeepSixMetresFromAJunctionNodeAndEveryOtherLatticePointStays()
        {
            // A mountain road (every 25 m lattice point kept) with a junction node at S = 500.
            var line = Line(5, "secondary", 80, 7, 1100, 0, new double2(0, 0), new double2(1000, 0));
            line.Nodes.Add((123L, 500f));
            var poles = Poles(All, 1000f, line);
            float phase = RoadsideWinter.Rand(5, 0, 11) * RoadsideWinter.PoleStep;
            int expected = 0;
            for (float s = phase; s <= 1000f; s += RoadsideWinter.PoleStep)
                if (math.abs(s - 500f) >= RoadsideWinter.JunctionClear) expected += 2;
            Assert.AreEqual(6f, RoadsideWinter.JunctionClear, "6 m along the way from a shared node (the junction's drawn surface is kept clear separately)");
            Assert.AreEqual(expected, poles.Count, "every lattice point 6 m or more from the node keeps its pair");
            foreach (var p in poles) Assert.That(math.abs(p.P.x - E0 - 500), Is.GreaterThan(RoadsideWinter.JunctionClear - 0.8), "none at the node");
        }

        [Test]
        public void StreetLightsKeepPolesOffStreetsAndSlowRoadsOnly()
        {
            Assert.IsFalse(RoadsideWinter.LitCheck("trunk", 80), "a lit main road keeps its poles");
            Assert.IsFalse(RoadsideWinter.LitCheck("secondary", 60));
            Assert.IsTrue(RoadsideWinter.LitCheck("tertiary", 50), "a lit village road at 50: no poles near the lights");
            Assert.IsTrue(RoadsideWinter.LitCheck("residential", 70), "a lit residential road");
            Assert.IsTrue(RoadsideWinter.LitCheck("living_street", 60));
            Assert.IsTrue(Poles(All, float.PositiveInfinity, Line(8, "unclassified", 50, 5, 100, 0, new double2(0, 0), new double2(500, 0))).TrueForAll(p => p.LitCheck));
            Assert.IsTrue(Poles(All, float.PositiveInfinity, Line(9, "trunk", 80, 8, 100, 0, new double2(0, 0), new double2(500, 0))).TrueForAll(p => !p.LitCheck));
            // In the layer: a street light beside an 80 km/h road leaves its poles standing, beside a 50 km/h road it takes the near ones.
            var key = TileKey.At(TileKind.Coarse, new Utm33(E0 + 10, N0 + 10));
            var o = key.Origin;
            foreach (var (kmh, kept) in new[] { (80, true), (50, false) })
            {
                var parent = new GameObject("ribbon");
                var line = Line(10, "tertiary", kmh, 7, 1100, 0, new double2(o.E - E0 + 100, o.N - N0 + 500), new double2(o.E - E0 + 1100, o.N - N0 + 500));
                var light = new double2(o.E + 600, o.N + 507);
                var layer = new RoadsideWinterLayer(p => 1100f, null, (b, list) => { if (b.Contains(new Utm33(light.x, light.y))) list.Add(light); });
                try
                {
                    layer.SetSeason(true, SnowCover.ShaderParams(D(2027, 1, 20), 61.1, false));
                    layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, 1000f);   // over the tree line: a pole every 25 m
                    var all = new List<SnowPole>();
                    RoadsideWinter.Poles(new List<RoadPolyline> { line }, key.Bounds, null, 1000f, all);
                    int near = all.FindAll(p => math.distance(p.P, light) < RoadsideWinterLayer.LitClear).Count;
                    Assert.Greater(near, 0);
                    layer.BuildAll(new Utm33(o.E + 600, o.N + 500));
                    int built = 0; foreach (var mf in parent.GetComponentsInChildren<MeshFilter>()) if (mf.gameObject.name == "Snow poles") built += mf.sharedMesh.vertexCount / 20;
                    Assert.AreEqual(kept ? all.Count : all.Count - near, built, kmh + " km/h");
                }
                finally { layer.Dispose(); UnityEngine.Object.DestroyImmediate(parent); }
            }
        }

        [Test]
        public void NoPoleWhereTheGroundIsAnotherRoadsSurface()
        {
            // A side road's mouth across x = 600 (the game's check: another road's flat band or a junction polygon).
            var key = TileKey.At(TileKind.Coarse, new Utm33(E0 + 10, N0 + 10));
            var o = key.Origin;
            var parent = new GameObject("ribbon");
            var line = Line(11, "secondary", 80, 7, 1100, 0, new double2(o.E - E0 + 100, o.N - N0 + 500), new double2(o.E - E0 + 1100, o.N - N0 + 500));
            Func<double2, bool> mouth = p => math.abs(p.x - (o.E + 600)) < 12;
            var layer = new RoadsideWinterLayer(p => 1100f, mouth, null);
            try
            {
                layer.SetSeason(true, SnowCover.ShaderParams(D(2027, 1, 20), 61.1, false));
                layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, 1000f);
                var all = new List<SnowPole>();
                RoadsideWinter.Poles(new List<RoadPolyline> { line }, key.Bounds, null, 1000f, all);
                int inMouth = all.FindAll(p => mouth(p.P)).Count;
                Assert.Greater(inMouth, 0, "the lattice reaches into the mouth");
                layer.BuildAll(new Utm33(o.E + 600, o.N + 500));
                int built = 0; foreach (var mf in parent.GetComponentsInChildren<MeshFilter>()) if (mf.gameObject.name == "Snow poles") built += mf.sharedMesh.vertexCount / 20;
                Assert.AreEqual(all.Count - inMouth, built, "none stands in the mouth");
            }
            finally { layer.Dispose(); UnityEngine.Object.DestroyImmediate(parent); }
        }

        /// <summary>The raised bank vertices of the tile's built "Snowbanks" mesh, in UTM (share × full height &gt; 0).</summary>
        static List<double2> RaisedBankPoints(GameObject parent, Utm33 o)
        {
            var raised = new List<double2>();
            foreach (var mf in parent.GetComponentsInChildren<MeshFilter>())
            {
                if (mf.gameObject.name != "Snowbanks") continue;
                var v = mf.sharedMesh.vertices; var uv = mf.sharedMesh.uv;
                for (int k = 0; k < v.Length; k++)
                    if (uv[k].x * uv[k].y > 0) { var w = mf.transform.TransformPoint(v[k]); raised.Add(new double2(o.E + w.x - parent.transform.position.x, o.N + w.z - parent.transform.position.z)); }
            }
            return raised;
        }

        [Test]
        public void CarNeverUnderDrawnSnow_BankRisesOnlyOutsideEveryDrivableSurface()
        {
            // Rule 2026-12-15: no drawn snow on a road, its shoulder, a junction or a car park. A car park beside the road (x 580..640, north
            // side) is a drivable surface: no bank there; the bank everywhere rises only outside the road's flat band.
            var key = TileKey.At(TileKind.Coarse, new Utm33(E0 + 10, N0 + 10));
            var o = key.Origin;
            var line = Line(12, "secondary", 80, 7, 300, 0, new double2(o.E - E0 + 100, o.N - N0 + 500), new double2(o.E - E0 + 1100, o.N - N0 + 500));
            float flat = RoadConstants.FlatHalf(line.Lanes.Half);
            bool Park(double2 p) => p.x > o.E + 580 && p.x < o.E + 640 && p.y > o.N + 500 + flat && p.y < o.N + 530;
            Func<double2, long, int> drivable = (p, way) => Park(p) ? 3 : 0;   // (its own road: the game's check, not this test's)
            foreach (bool withRule in new[] { false, true })
            {
                var parent = new GameObject("ribbon");
                var layer = new RoadsideWinterLayer(p => 300f, null, null, withRule ? drivable : null);
                try
                {
                    layer.SetSeason(true, SnowCover.ShaderParams(D(2027, 1, 20), 61.1, false));
                    layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, float.PositiveInfinity);
                    layer.BuildAll(new Utm33(o.E + 600, o.N + 500));
                    var raised = RaisedBankPoints(parent, o);
                    Assert.Greater(raised.Count, 100, "a bank along the road");
                    foreach (var p in raised) Assert.GreaterOrEqual(math.abs(p.y - (o.N + 500)), flat + 0.25, "the bank rises only beyond the shoulder");
                    int onPark = raised.FindAll(Park).Count;
                    if (withRule) Assert.AreEqual(0, onPark, "no bank on the car park"); else Assert.Greater(onPark, 0, "without the check the bank lies on the car park");
                }
                finally { layer.Dispose(); UnityEngine.Object.DestroyImmediate(parent); }
            }
        }

        [Test]
        public void BankStandsOutsideTheNetworksWiderBandAndRunsOn()
        {
            // 2026-12-16: where the road network's band (the car's ground) is wider than the run's, the bank moves out and keeps running,
            // instead of being left flat in pieces.
            var key = TileKey.At(TileKind.Coarse, new Utm33(E0 + 10, N0 + 10));
            var o = key.Origin;
            var line = Line(13, "secondary", 80, 7, 300, 0, new double2(o.E - E0 + 100, o.N - N0 + 500), new double2(o.E - E0 + 1100, o.N - N0 + 500));
            float wide = RoadConstants.FlatHalf(line.Lanes.Half) + 1.5f;
            Func<double2, long, int> drivable = (p, way) => math.abs(p.y - (o.N + 500)) < wide - 0.05 ? 2 : 0;   // its own (network) band
            var parent = new GameObject("ribbon");
            var layer = new RoadsideWinterLayer(p => 300f, null, null, drivable, (p, way) => wide);
            try
            {
                layer.SetSeason(true, SnowCover.ShaderParams(D(2027, 1, 20), 61.1, false));
                layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, float.PositiveInfinity);
                layer.BuildAll(new Utm33(o.E + 600, o.N + 500));
                var raised = RaisedBankPoints(parent, o);
                Assert.Greater(raised.Count, 600, "the bank runs along the whole kilometre, both sides");
                foreach (var p in raised) Assert.GreaterOrEqual(math.abs(p.y - (o.N + 500)), wide + 0.25, "outside the network's band");
            }
            finally { layer.Dispose(); UnityEngine.Object.DestroyImmediate(parent); }
        }

        [Test]
        public void LayerBuildsPolesAndBanksOnlyInTheirSeason()
        {
            var parent = new GameObject("ribbon");
            var key = TileKey.At(TileKind.Coarse, new Utm33(E0 + 10, N0 + 10));
            var o = key.Origin;
            var line = Line(77, "secondary", 80, 7, 300, 0, new double2(o.E - E0 + 100, o.N - N0 + 500), new double2(o.E - E0 + 1100, o.N - N0 + 500));
            var layer = new RoadsideWinterLayer(p => 300f, null, null);
            try
            {
                var car = new Utm33(o.E + 600, o.N + 500);
                layer.SetSeason(false, float4.zero);
                layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, float.PositiveInfinity);
                Assert.Greater(layer.PoleCount, 30);
                Assert.IsFalse(layer.KeepBanks, "summer: no bank stations held");
                layer.BuildAll(car);
                Assert.AreEqual(0, layer.BuiltPoleTiles, "summer: no poles"); Assert.AreEqual(0, layer.BuiltBankTiles, "no snow: no bank");
                layer.SetSeason(true, SnowCover.ShaderParams(D(2027, 1, 20), 61.1, false));
                Assert.IsTrue(layer.KeepBanks);
                layer.SetTile(key, parent.transform, new List<RoadPolyline> { line }, null, float.PositiveInfinity);   // the tile built again in winter
                layer.BuildAll(car);
                Assert.AreEqual(1, layer.BuiltPoleTiles); Assert.AreEqual(1, layer.BuiltBankTiles);
                var meshes = parent.GetComponentsInChildren<MeshFilter>();
                Assert.AreEqual(3, meshes.Length, "poles, their reflectors' glow, banks");
                int poleVerts = 0, glowVerts = 0;
                foreach (var mf in meshes) { if (mf.gameObject.name == "Snow poles") poleVerts = mf.sharedMesh.vertexCount; if (mf.gameObject.name == "Snow pole reflectors") glowVerts = mf.sharedMesh.vertexCount; }
                Assert.AreEqual(poleVerts / 20 * 4, glowVerts, "one glow sprite (4 vertices) per pole, so every built pole can shine out to 400 m");
                foreach (var mf in meshes)
                {
                    Assert.IsNotNull(mf.sharedMesh);
                    Assert.Greater(mf.sharedMesh.vertexCount, 0);
                    Assert.AreEqual(0u, mf.sharedMesh.GetIndexCount(0) % 3);
                }
                layer.SetSeason(false, float4.zero);
                layer.Update(car);
                Assert.AreEqual(0, layer.BuiltPoleTiles, "the poles come in after the season"); Assert.AreEqual(0, layer.BuiltBankTiles);
            }
            finally { layer.Dispose(); UnityEngine.Object.DestroyImmediate(parent); }
        }
    }
}
