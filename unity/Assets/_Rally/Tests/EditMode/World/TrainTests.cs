using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Gameplay;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit
{
    /// <summary>The timetable's trains (tasks/plan_20261226_trains.md): the tables as they are read, where a train is, which type runs which line.</summary>
    public sealed class TrainTests
    {
        static TrainClock clock;
        public static TrainClock Clock
        {
            get
            {
                if (clock != null) return clock;
                const string dir = "Assets/_Rally/Runtime/World/Resources/Trains/";
                return clock = new TrainClock(new RailLines(File.ReadAllBytes(dir + "Lines.bytes"), File.ReadAllBytes(dir + "Timetable.bytes")));
            }
        }
        static TrainTable Table => Clock.Table;

        static TrainPattern Find(string line, string from, string to, int start)
        {
            foreach (var p in Table.Patterns)
                if (Table.Lines[p.Line].Code == line && Table.Stations[p.RawStation[0]].Name == from && Table.Stations[p.RawStation[p.RawStation.Length - 1]].Name == to && Array.IndexOf(p.Start, start) >= 0) return p;
            return null;
        }

        /// <summary>Lines of the baker's readable dump (trains.txt): code, from, to, stops, minutes, the first start and its days.</summary>
        [Test]
        public void TheTimetableReadsAsTheBakerWroteIt()
        {
            Assert.AreEqual(342, Table.Stations.Length); Assert.AreEqual(33, Table.Lines.Length); Assert.AreEqual(463, Table.Patterns.Length);
            foreach (var (line, from, to, stops, minutes, start, days) in new[] {
                ("F4", "Bergen", "Oslo S", 21, 438, 11 * 60 + 49, 7), ("F5", "Oslo S", "Stavanger", 29, 538, 22 * 60 + 23, 5), ("R45", "Flåm", "Myrdal", 9, 44, 540, 7),
                ("FLY1", "Oslo Lufthavn", "Drammen", 9, 69, 340, 7), ("L1", "Lillestrøm", "Spikkestad", 31, 83, 310, 1), ("F7", "Trondheim S", "Bodø", 28, 592, 7 * 60 + 49, 7), ("R75", "Bodø", "Rognan", 7, 64, 24 * 60 + 54, 2) })
            {
                var p = Find(line, from, to, start); Assert.IsNotNull(p, line + " " + from);
                int all = 0; for (int k = 1; k < p.Run.Length; k++) all += p.Run[k] + p.Dwell[k];
                Assert.AreEqual(stops, p.RawStation.Length, line); Assert.AreEqual(minutes, all, line); Assert.AreEqual(days, p.Days[Array.IndexOf(p.Start, start)], line);
            }
        }

        [Test]
        public void TrainsADay()
        {
            Assert.That(Clock.Day(1).Length, Is.InRange(1440, 1463)); Assert.That(Clock.Day(2).Length, Is.InRange(960, 986)); Assert.That(Clock.Day(4).Length, Is.InRange(890, 912));
        }

        /// <summary>Within a minute of the timetable at every stop, and standing at the station's track.</summary>
        [Test]
        public void ATrainIsAtItsStationsOnTime()
        {
            float worst = 0; int n = 0;
            foreach (var p in Table.Patterns)
            {
                if (p.Legs.Length == 0) continue;
                int skip = 0; while (p.RawStation[skip] != p.Station[0]) skip++;
                float t = 0; for (int k = 1; k <= skip; k++) t += p.Run[k] + p.Dwell[k];
                for (int k = 1; k < p.Station.Length; k++)
                {
                    t += p.Run[skip + k]; if (k < p.Station.Length - 1) t += p.Dwell[skip + k];
                    worst = math.max(worst, math.abs(p.Leave[k] - t)); n++;
                    var pose = TrainTable.Pose(p, (p.Arrive[k] + p.Leave[k]) * 0.5f, 50f);
                    Assert.IsTrue(pose.Stands && pose.Stop == k);
                    if (k == p.Station.Length - 1 && p.ToAbroad) continue;
                    var at = Clock.At(p.Legs[pose.Leg], pose.S, out _, out _, out _); var st = Table.Stations[p.Station[k]]; var u = Proj.ToUtm(new LatLon(st.Lat, st.Lon));
                    Assert.Less(math.distance(at, new double2(u.E, u.N)), 260, st.Name);
                }
            }
            Assert.Greater(n, 5000); Assert.Less(worst, 1f, "minutes off the timetable");
        }

        [Test]
        public void ATrainNeverJumpsAndNeverRunsTooFast()
        {
            foreach (var p in Table.Patterns)
            {
                if (p.Legs.Length == 0 || p.Index % 9 != 0) continue;
                double2 was = default; bool had = false; float end = p.Arrive[p.Arrive.Length - 1];
                for (float t = -1; t < end + 1; t += 1f / 30f)   // two seconds
                {
                    var pose = TrainTable.Pose(p, t, 53f); var at = Clock.At(p.Legs[pose.Leg], pose.S, out _, out _, out _);
                    if (had) Assert.Less(math.distance(at, was), 2 * 72f, $"pattern {p.Index} at {t:0.0}");   // 72 m/s: 259 km/h where whole minutes ask for it
                    was = at; had = true;
                }
            }
        }

        [Test]
        public void RunsKeepTheirTimeAndDistance()
        {
            foreach (var (D, T) in new[] { (1000f, 80f), (5000f, 200f), (60000f, 1500f), (900f, 63.3f) })
            {
                TrainTable.Run(D, T, 0, out float a, out float va); TrainTable.Run(D, T, T, out float b, out float vb); TrainTable.Run(D, T, T * 0.5f, out float c, out float vc);
                Assert.AreEqual(0, a, 1e-2f); Assert.AreEqual(D, b, D * 1e-3f); Assert.AreEqual(D * 0.5f, c, D * 1e-3f); Assert.AreEqual(0, va, 1e-2f); Assert.AreEqual(0, vb, 1e-2f); Assert.Greater(vc, 0);
            }
        }

        /// <summary>On a single line one waits at a station until the other one is by: it stands there that much longer and is that much later afterwards.</summary>
        [Test]
        public void AWaitHoldsTheTrainAtItsStation()
        {
            var p = Find("R45", "Flåm", "Myrdal", 540); var on = new TrainRun { Pattern = p, Start = 540, Consist = TrainSets.All[TrainSets.VyFlam] }; var held = new TrainRun { Pattern = p, Start = 540, Consist = on.Consist, Waits = new[] { new TrainWait { Stop = 3, Minutes = 2f } } };
            double leave = p.Leave[3]; Assert.AreEqual(on.Pose(leave - 1).S, held.Pose(leave - 1).S, 0.01); Assert.IsTrue(held.Pose(leave + 1.9).Stands); Assert.AreEqual(3, held.Pose(leave + 1.9).Stop);
            Assert.IsFalse(held.Pose(leave + 2.1).Stands); Assert.That(held.Arrive[4] - p.Arrive[4], Is.InRange(0.2f, 2f), "late, but catching up"); Assert.LessOrEqual(held.End, on.End + 2);
            // in a passing loop on the way: it brakes, stands, runs on, and comes in that much later without a jump
            float D = TrainTable.Metres(p, 4); var loop = new TrainRun { Pattern = p, Start = 540, Consist = on.Consist, Waits = new[] { new TrainWait { Stop = 3, Metres = math.round(D * 0.05f) * 10f, Minutes = 3f } } };
            double last = loop.Pose(leave).S; bool stood = false; for (double t = leave; t < p.Arrive[4] + 3.2; t += 1.0 / 60) { var q = loop.Pose(t); Assert.GreaterOrEqual(q.S, last - 0.05); Assert.Less(q.S - last, 62); stood |= t > leave + 0.3 && t < p.Arrive[4] + 2.5 && q.V == 0; last = q.S; }
            Assert.IsTrue(stood); Assert.AreEqual(on.Pose(p.Arrive[4] + 0.01).S, loop.Pose(loop.Arrive[4] + 0.01).S, 0.5); Assert.AreEqual(p.Arrive[4] + 3f, loop.Arrive[4], 0.6f);
            int waits = 0; float most = 0; foreach (var q in Table.Patterns) foreach (var w in q.Waits) if (w != null) { waits++; float all = 0; foreach (var x in w) all += x.Minutes; most = math.max(most, all); }
            Assert.Greater(waits, 50); Assert.LessOrEqual(most, 22f);
        }

        /// <summary>The waits for each other cost little: half the stops to the minute, 95 % within eight.</summary>
        [Test]
        public void TrainsKeepNearTheTimetable()
        {
            var l = new List<float>(); foreach (var r in Clock.Day(1)) for (int k = 1; k < r.Arrive.Length; k++) { Assert.GreaterOrEqual(r.Arrive[k], r.Leave[k - 1]); l.Add(math.abs(r.Arrive[k] - r.Pattern.Arrive[k])); }
            l.Sort(); Assert.Less(l[l.Count / 2], 0.5f); Assert.Less(l[l.Count * 95 / 100], 8f); Assert.Less(l[l.Count - 1], 25f);
        }

        [Test]
        public void HolidaysRunAsSundays()
        {
            Assert.AreEqual(1, TrainTable.DayBit(new DateTime(2027, 1, 13, 9, 0, 0))); Assert.AreEqual(2, TrainTable.DayBit(new DateTime(2027, 1, 16))); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 1, 17)));
            Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2026, 12, 26)), "second Christmas Day, a Saturday"); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 3, 25)), "Maundy Thursday"); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 5, 17)));
        }

        static TrainConsist On(string line, string from, string to, int start)
        {
            var p = Find(line, from, to, start);
            foreach (var r in Clock.Day(1)) if (r.Pattern == p && math.abs(r.Start - start) <= 4) return r.Consist;
            return null;
        }

        [Test]
        public void TheRightTrainOnEveryLine()
        {
            foreach (byte day in new byte[] { 1, 2, 4 })
                foreach (var r in Clock.Day(day))
                {
                    var l = Table.Lines[r.Pattern.Line]; string n = r.Consist.Name;
                    if (l.Operator == "flt") StringAssert.StartsWith("Flytoget", n);
                    if (l.Operator == "sjn") Assert.IsTrue(n.StartsWith("SJ") || n.StartsWith("Di 4"), n);
                    if (l.Operator == "goa") Assert.IsTrue(n.StartsWith("Sørtoget") || n.StartsWith("Arendals") || n.StartsWith("Jær"), n);
                    if (l.Operator == "vyg") Assert.IsTrue(n.StartsWith("Type") || n.StartsWith("El 18") || n == "Flåmsbana", n);
                    if (l.Code == "R45") Assert.AreEqual("Flåmsbana", n);
                }
            Assert.AreEqual("Sørtoget night train", On("F5", "Oslo S", "Stavanger", 22 * 60 + 23).Name); Assert.AreEqual("Sørtoget type 73", On("F5", "Oslo S", "Stavanger", 7 * 60 + 23).Name);
            Assert.AreEqual("Di 4 and coaches, Nordlandsbanen", On("F7", "Trondheim S", "Bodø", 7 * 60 + 49).Name); Assert.AreEqual("SJ type 93", On("R75", "Bodø", "Rognan", 16 * 60 + 10).Name);
        }

        [Test]
        public void SetsHaveTheirLengthsAndTheirPivotsInsideTheirCars()
        {
            foreach (var c in TrainSets.All)
            {
                float at = 0; Assert.IsNotNull(c.ColourSource); Assert.That(c.Length, Is.InRange(35f, 220f), c.Name);
                foreach (var k in c.Cars) { at += k.Length; Assert.That(k.Front, Is.InRange(1f, k.Length * 0.5f + 0.01f)); Assert.That(k.Rear, Is.InRange(1f, k.Length * 0.5f + 0.01f)); }
                Assert.AreEqual(c.Length, at, 0.01f);
            }
            Assert.AreEqual(105.5f, TrainSets.All[TrainSets.Vy75].Length, 0.1f); Assert.AreEqual(112.6f, TrainSets.All[TrainSets.Sj76].Length, 0.2f); Assert.AreEqual(38.2f, TrainSets.All[TrainSets.Sj93].Length, 0.1f);
        }

        /// <summary>Flåmsbana climbs 865 m, Finse lies at 1,222 m, Oslo S by the sea.</summary>
        [Test]
        public void TracksLieAtTheirRealHeights()
        {
            float At(string station)
            {
                int i = Array.FindIndex(Table.Stations, s => s.Name == station); Assert.GreaterOrEqual(i, 0, station); Assert.Greater(Clock.Rail.Places[i].Length, 0, station);
                var (link, s0) = Clock.Rail.Places[i][0]; return Clock.Rail.Height(link, s0);
            }
            Assert.AreEqual(1222, At("Finse"), 4); Assert.AreEqual(866, At("Myrdal"), 4); Assert.AreEqual(2, At("Flåm"), 3); Assert.AreEqual(3, At("Oslo S"), 4); Assert.AreEqual(1017, At("Hjerkinn"), 5);
        }

        [Test]
        public void ACrossingKnowsWhenItsTrainComes()
        {
            var p = Find("R45", "Flåm", "Myrdal", 540); var run = new TrainRun { Pattern = p, Start = 540, Consist = TrainSets.All[TrainSets.VyFlam] };
            float t = 5f; var pose = TrainTable.Pose(p, t, run.Consist.Length * 0.5f); var n = new TrainNow { Run = run, T = t, Pose = pose };
            float later = (float)TrainTable.Pose(p, t + 0.5f, run.Consist.Length * 0.5f).S + run.Consist.Length * 0.5f;
            if (TrainTable.Pose(p, t + 0.5f, 60f).Leg == pose.Leg) Assert.AreEqual(30f, TrainClock.SecondsTo(n, later, 60f), 1f);
            Assert.AreEqual(0f, TrainClock.SecondsTo(n, (float)pose.S, 60f)); Assert.Greater(TrainClock.SecondsTo(n, later + 9000f, 60f), 60f); Assert.Less(TrainClock.SecondsTo(n, (float)pose.S - 140f, 60f), 0f);
        }

        // ---- level crossings ----------------------------------------------------------------------------------------------------------

        [Test]
        public void BarriersAreDownInGoodTimeAndUpAgain()
        {
            Assert.AreEqual((0f, false), LevelCrossings.At(60f)); Assert.AreEqual((0f, true), LevelCrossings.At(35f)); Assert.AreEqual((1f, true), LevelCrossings.At(20f)); Assert.AreEqual((1f, true), LevelCrossings.At(0f));
            Assert.AreEqual((1f, true), LevelCrossings.At(-1f)); Assert.AreEqual((0f, false), LevelCrossings.At(-8f)); Assert.That(LevelCrossings.At(27f).closed, Is.InRange(0.3f, 0.7f)); Assert.That(LevelCrossings.At(-4f).closed, Is.InRange(0.2f, 0.8f));
        }

        [Test]
        public void ACrossingStopsBothWaysBeforeTheTracks()
        {
            // two tracks along the N axis 4.5 m apart, the road along E, 6 m wide
            var nodes = new List<double2> { new double2(0, 0), new double2(4.5, 0) };
            var c = LevelCrossings.Plan(7, 3, nodes, new double2(0, 1), new double2(2.25, 0), new double2(1, 0), 3f);
            Assert.AreEqual(2, c.Plant.Lines.Count); Assert.AreEqual(PlantKind.Dark, c.Plant.Kind);
            var east = c.Plant.Lines[0]; var west = c.Plant.Lines[1]; Assert.Less(east.Point.x, -4); Assert.Greater(west.Point.x, 8.5); Assert.Greater(east.Dir.x, 0.9); Assert.Less(west.Dir.x, -0.9);
            Assert.Less(c.Post[0].y, -3.5, "right of the traffic going east"); Assert.Greater(c.Post[1].y, 3.5); Assert.That(c.Post[0].x, Is.InRange(-6, -3)); Assert.That(c.Post[1].x, Is.InRange(7.5, 10.5));
            Assert.AreEqual(3.35f, c.Arm, 0.01f); Assert.IsNull(LevelCrossings.Plan(7, 1, nodes, new double2(0, 1), nodes[0], new double2(1, 0), 3f)); Assert.IsNull(LevelCrossings.Plan(7, 3, nodes, new double2(1, 0), nodes[0], new double2(1, 0), 3f));
            Assert.AreEqual(3, LevelCrossings.KindOn(0, "residential")); Assert.AreEqual(1, LevelCrossings.KindOn(0, "track")); Assert.AreEqual(4, LevelCrossings.KindOn(4, "track"));
            // red for everybody while a train comes
            Assert.IsFalse(SignalCycle.MustStop(c.Plant, 0, 0)); c.Plant.Flashing = true; Assert.IsTrue(SignalCycle.MustStop(c.Plant, 0, 0));
        }

        /// <summary>A crossing NVDB has registered gets the game's lamps and stop lines, and one set of them (Hørsandvegen by Hamar, 60.79212, 11.27437).</summary>
        [Test]
        public void ARegisteredCrossingFlashesAndStopsTheTrafficToo()
        {
            var rail = Clock.Rail; int site = Array.FindIndex(rail.SiteKind, k => k == 3); var at = rail.SiteAt[site]; double2 track = default; foreach (var k in rail.Crossings) if (k.Site == site) rail.At(k.Link, k.S, out track);
            var road = new double2(track.y, -track.x); var w = new RoadWay { Id = 5 }; w.Tags["highway"] = "secondary"; for (int i = -30; i <= 30; i++) { var q = at + road * i * 10; w.Nodes.Add(new Utm33(q.x, q.y)); }
            var d = new RoadGraphData(); d.Ways.Add(w); var key = TileKey.At(TileKind.Coarse, new Utm33(at.x, at.y)); var g = new RoadGraph(); g.SetTile(key, d, _ => 100f);
            var root = new GameObject("crossing test"); var own = new TrafficPlant { Id = 77, Kind = PlantKind.Dark, Use = LevelCrossings.NvdbUse, Centre = at + 3 }; own.Poles.Add(new SignalPole { Id = 1 }); var plants = new List<TrafficPlant> { own };
            var x = new LevelCrossings(Clock, root.transform, null, _ => 100f);
            try
            {
                x.SetTile(key, g, plants); LevelCrossings.Crossing c = null; foreach (var y in x.All) if (y.Site == site) c = y;
                Assert.IsNotNull(c); Assert.AreEqual(1, plants.Count, "one set of lamps"); Assert.AreSame(c.Plant, plants[0]); Assert.AreEqual(2, c.Plant.Lines.Count);
                foreach (var pole in c.Plant.Poles) Assert.IsTrue(pole.Heads.Exists(h => h.Kind == SignalHeadKind.RedFlash), "a red lamp at every barrier");
                foreach (int way in new[] { -1, 1 }) Assert.Less(LevelCrossings.Cap(c.Plant.Lines, at - road * way * 40, road * way), 20f, "stops from both sides");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        [Test]
        public void LearnerStopsBeforeTheLineAndNotBehindIt()
        {
            var c = LevelCrossings.Plan(7, 3, new List<double2> { new double2(0, 0) }, new double2(0, 1), default, new double2(1, 0), 3f); var line = c.Plant.Lines[0]; var east = new double2(1, 0);
            double x = line.Point.x - 180; float v = 25f; for (int i = 0; i < 6000 && v > 0.05f; i++) { float cap = LevelCrossings.Cap(c.Plant.Lines, new double2(x, -1.5), east); if (v > cap) v = math.max(cap, v - 2.5f * 0.02f); x += v * 0.02; }
            Assert.That(x, Is.InRange(line.Point.x - 4.5, line.Point.x - 2), "its front before the line"); Assert.AreEqual(float.PositiveInfinity, LevelCrossings.Cap(c.Plant.Lines, new double2(0, -1.5), east), "on the track: drive on");
            // a fast car (170 km/h, seen 400 m off) and one 50 m off at 75 km/h (44 m of braking) when the barriers are down: both stop with LEARNER's brakes
            foreach (var (from, fast) in new[] { (400.0, 47f), (50.0, 21f) })
            {
                x = line.Point.x - from; v = fast; for (int i = 0; i < 9000 && v > 0.05f; i++) { float cap = LevelCrossings.Cap(c.Plant.Lines, new double2(x, -1.5), east); if (v > cap) v = math.max(cap, v - LevelCrossings.Brake * 0.02f); x += v * 0.02; }
                Assert.Less(x, line.Point.x - 1.5, "stops from " + fast);
            }
            Assert.AreEqual(float.PositiveInfinity, LevelCrossings.Cap(c.Plant.Lines, line.Point - east * 20, east, 22f), "20 m off at 80 km/h when the lamps begin: it drives on"); Assert.Less(LevelCrossings.Cap(c.Plant.Lines, line.Point - east * 60, east, 22f), 20f);
            Assert.AreEqual(float.PositiveInfinity, LevelCrossings.Cap(c.Plant.Lines, new double2(-60, 40), east), "another road"); Assert.AreEqual(float.PositiveInfinity, LevelCrossings.Cap(c.Plant.Lines, new double2(-60, 1.5), -east), "driving away");
        }

        /// <summary>Every train that passes a crossing closes it in good time and not long before, over a weekday for some patterns.</summary>
        [Test]
        public void EveryTrainClosesItsCrossings()
        {
            int n = 0;
            foreach (var r in Clock.Day(1))
            {
                if (r.Pattern.Index % 13 != 0) continue;
                for (int l = 0; l < r.Pattern.Legs.Length; l++)
                {
                    var leg = r.Pattern.Legs[l]; var list = Clock.Crossings(leg); float half = r.Consist.Length * 0.5f;
                    for (int i = 0; i < list.Length; i += 5)
                    {
                        if (list[i].s < leg.StopS[0] + 2500 || list[i].s > leg.StopS[leg.StopS.Length - 1] - 500) continue;
                        double a = r.Leave[leg.First], b = r.End;
                        for (int k = 0; k < 24; k++) { double m = (a + b) * 0.5; var q = r.Pose(m); if (q.Leg > l || q.Leg == l && q.S + half >= list[i].s) b = m; else a = m; }
                        TrainNow At(double t) => new TrainNow { Run = r, T = t, Pose = r.Pose(t) };
                        float before = TrainClock.SecondsTo(At(b - 20.0 / 60), list[i].s, LevelCrossings.Warn);
                        Assert.AreEqual(20f, before, 0.5f); Assert.AreEqual(1f, LevelCrossings.At(before).closed);
                        Assert.IsFalse(LevelCrossings.At(TrainClock.SecondsTo(At(b - 50.0 / 60), list[i].s, LevelCrossings.Warn)).flash); n++;
                    }
                }
            }
            Assert.Greater(n, 200);
        }

        // ---- the device, the link ------------------------------------------------------------------------------------------------------

        [Test]
        public void ScalesWithTheDeviceAndReadsItsLink()
        {
            var pc = GameController.TrainLimits(false, 0); var low = GameController.TrainLimits(false, QualityLadder.Steps); var phone = GameController.TrainLimits(true, 0);
            Assert.Greater(pc.most, low.most); Assert.Greater(pc.draw, low.draw); Assert.Greater(low.most, 0); Assert.LessOrEqual(phone.most, 2); Assert.Less(phone.full, pc.full); Assert.LessOrEqual(phone.draw, 1000f);
            Assert.IsNull(GameController.TrainsFromQuery("?drive=59,10")); Assert.IsFalse(GameController.TrainsFromQuery("?drive=1&trains=0").Value.on); Assert.AreEqual(30f, GameController.TrainsFromQuery("trains=30&x=1").Value.soon); Assert.IsTrue(GameController.TrainsFromQuery("trains=on").Value.on);
        }

        [Test]
        public void TheNextTrainPastAPlaceIsFound()
        {
            int fin = Array.FindIndex(Table.Stations, s => s.Name == "Finse"); var (link, s0) = Clock.Rail.Places[fin][0]; var at = Clock.Rail.At(link, Clock.Rail.Links[link].Length * 0.5f, out _); var now = new DateTime(2027, 1, 13, 10, 0, 0);
            Assert.IsTrue(Clock.NextPast(at, 300, now, out var when, out var what)); StringAssert.StartsWith("F4", what); Assert.That((when - now).TotalHours, Is.InRange(0, 6));
            var near = new List<TrainNow>(); Clock.Near(when, at, 1500, near); Assert.Greater(near.Count, 0); Assert.Less(near[0].Distance, 60);
        }

        [Test]
        public void TheIndexFindsTheNearestTrack()
        {
            var rail = Clock.Rail; var rnd = new Unity.Mathematics.Random(5); int found = 0;
            for (int n = 0; n < 150; n++)
            {
                int link = rnd.NextInt(rail.Links.Length); var p = rail.At(link, rnd.NextFloat(rail.Links[link].Length), out var d) + rnd.NextDouble2(-60, 60); double best = 40;
                for (int i = 0; i < rail.Links.Length; i++)
                {
                    if (math.any(p < rail.Links[i].Lo - 40) || math.any(p > rail.Links[i].Hi + 40)) continue;
                    for (int k = 0; k + 1 < rail.Links[i].Count; k++)
                    {
                        double2 a = rail.PointOf(i, k, out _), v = rail.PointOf(i, k + 1, out _) - a; double l2 = math.lengthsq(v); if (l2 < 1e-9) continue;
                        best = math.min(best, math.distance(p, a + v * math.saturate(math.dot(p - a, v) / l2)));
                    }
                }
                bool any = rail.Nearest(p, default, 40, out int on, out float s, out double off); Assert.AreEqual(best < 40, any); if (!any) continue;
                found++; Assert.AreEqual(best, off, 1e-6); Assert.AreEqual(off, math.distance(rail.At(on, s, out _), p), 0.02);
            }
            Assert.Greater(found, 60);
        }

        // ---- the drawn track (needs Unity: meshes) --------------------------------------------------------------------------------------

        /// <summary>On bumpy ground the bed of a train's track lies at the table's even height, its rails on it; over a bridge it has a deck with rails at that height.</summary>
        [Test]
        public void TheDrawnTrackLiesAtTheTablesHeight()
        {
            var rail = Clock.Rail; int link = -1; RailLines.Span bridge = default;
            for (int i = 0; i < rail.Links.Length && link < 0; i++)
                for (int k = rail.Links[i].Span0; k < rail.Links[i].Span0 + rail.Links[i].Spans; k++) { var sp = rail.Spans[k]; if (sp.Kind == RailLines.Bridge && sp.To - sp.From > 60 && sp.From > 250 && rail.Links[i].Length - sp.To > 250 && rail.KindAt(i, sp.From - 200) == RailLines.Ground) { link = i; bridge = sp; } }
            Assert.GreaterOrEqual(link, 0);
            RoadWay Way(long id, float a, float b, bool on) { var w = new RoadWay { Id = id }; w.Tags["railway"] = "rail"; if (on) w.Tags["bridge"] = "yes"; for (float s = a; s < b + 5; s += 10) { var p = rail.At(link, math.min(s, b), out _); w.Nodes.Add(new Utm33(p.x, p.y)); } return w; }
            var d = new RoadGraphData(); d.Rails.Add(Way(1, bridge.From - 240, bridge.From, false)); d.Rails.Add(Way(2, bridge.From, bridge.To, true)); d.Rails.Add(Way(3, bridge.To, bridge.To + 240, false));
            float even = rail.Height(link, bridge.From); float Ground(Utm33 p) => even + 1.5f * math.sin((float)(p.E * 0.11 + p.N * 0.07));
            var key = TileKey.At(TileKind.Coarse, new Utm33(rail.At(link, (bridge.From + bridge.To) * 0.5f, out _).x, rail.At(link, (bridge.From + bridge.To) * 0.5f, out _).y)); Mesh mesh = null, tracks = null; var was = RailTracks.Lines;
            try
            {
                RailTracks.Lines = rail; foreach (var w in d.Rails) Assert.IsTrue(RailTracks.Carries(w));
                var roads = new RoadGraph(); var lines = roads.SetTile(key, d, Ground);
                mesh = RibbonMesh.Build(lines, key.Origin, key.Bounds, null, d.Areas, Ground, RibbonMesh.LineAreasOf(d)); roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
                int n = 0; for (float s = bridge.From - 230; s < bridge.To + 230; s += 7)
                {
                    var p = rail.At(link, s, out _); if (!RibbonMesh.Owns(key.Bounds, p) || rail.KindAt(link, s - 3) != RailLines.Ground || rail.KindAt(link, s + 3) != RailLines.Ground) continue;
                    Assert.AreEqual(rail.Height(link, s) + RailTracks.Top, RailMesh.SurfaceY(roads, p), 0.12f, "bed at " + s); n++;
                }
                Assert.Greater(n, 5);
                tracks = RailMesh.Build(d.Rails, key.Origin, key.Bounds, (double2 p, out bool st) => RailMesh.SurfaceY(roads, p, out st), out float metres, p => even - 9f, null); Assert.IsNotNull(tracks);
                float top = float.MinValue, foot = float.MaxValue; var mid = rail.At(link, (bridge.From + bridge.To) * 0.5f, out _); if (!RibbonMesh.Owns(key.Bounds, mid)) return;
                foreach (var v in tracks.vertices) if (math.distance(new double2(v.x + key.Origin.E, v.z + key.Origin.N), mid) < 14) { top = math.max(top, v.y); foot = math.min(foot, v.y); }
                Assert.That(top - rail.Height(link, (bridge.From + bridge.To) * 0.5f), Is.InRange(0.3f, 1.2f), "the deck's edge over the track bed"); Assert.Less(foot, even - 0.5f, "the deck's underside, its piers");
            }
            finally { RailTracks.Lines = was; if (mesh != null) UnityEngine.Object.DestroyImmediate(mesh); if (tracks != null) UnityEngine.Object.DestroyImmediate(tracks); }
        }

        /// <summary>Behind every railway tunnel's mouth the hill is the tunnel's, before it the bed's cut (Hovedbanen in Oslo, 59.90873, 10.79450: a crater of 10 m round and over the mouth, 1 January 2027).</summary>
        [Test]
        public void ARailwayTunnelHoldsTheHillBehindItsMouth()
        {
            var was = RailTracks.Lines; var at = Proj.ToUtm(new LatLon(59.90873, 10.79450)); var segs = new List<CarveSegment>();
            try
            {
                RailTracks.Lines = Clock.Rail; var lo = new double2(at.E - 300, at.N - 300); var mouths = RailTracks.Portals(lo, lo + 600); Assert.Greater(mouths.Count, 0, "a mouth is there");
                RailTracks.Claims(new Bounds25833(at.E - 400, at.N - 400, at.E + 400, at.N + 400), at, segs);
                bool Held(double2 p) { var q = (float2)(p - new double2(at.E, at.N)); foreach (var s in segs) { float2 ab = s.B - s.A; float t = math.dot(q - s.A, ab) / math.lengthsq(ab); if (t >= 0 && t <= 1 && math.distance(q, s.A + ab * t) < s.HalfWidth) return true; } return false; }
                foreach (var s in segs) Assert.AreEqual(CarveSegment.TunnelOnly, s.Flags);
                int free = 0; foreach (var m in mouths) { Assert.IsTrue(Held(m.At - m.Out * 4), "4 m inside"); if (!Held(m.At + m.Out * 4)) free++; }
                Assert.Greater(free, 0, "before a mouth the cut stays, but for a track beside it that is in its tunnel already");
            }
            finally { RailTracks.Lines = was; }
        }

        /// <summary>Every car is built at both levels, its triangles inside its length and a train's width.</summary>
        [Test]
        public void EveryCarIsBuilt()
        {
            foreach (var c in TrainSets.All)
                foreach (var car in c.Cars)
                    for (int level = 0; level < 2; level++)
                    {
                        var (p, _, _, _, t) = TrainMesh.Raw(car, level); Assert.That(t.Count / 3, level == 0 ? Is.InRange(250, 1300) : Is.InRange(60, 420), c.Name);
                        foreach (var v in p) { Assert.LessOrEqual(math.abs(v.z), car.Length * 0.5f + 1.9f, c.Name + " (a shared bogie reaches under the next car)"); Assert.LessOrEqual(math.abs(v.x), 1.6f, c.Name); Assert.That(v.y, Is.InRange(-0.02f, 5.6f), c.Name); }
                    }
        }
    }
}
