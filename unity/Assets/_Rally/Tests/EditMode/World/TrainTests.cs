using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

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
            Assert.AreEqual(342, Table.Stations.Length); Assert.AreEqual(33, Table.Lines.Length); Assert.AreEqual(321, Table.Patterns.Length);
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

        [Test]
        public void HolidaysRunAsSundays()
        {
            Assert.AreEqual(1, TrainTable.DayBit(new DateTime(2027, 1, 13, 9, 0, 0))); Assert.AreEqual(2, TrainTable.DayBit(new DateTime(2027, 1, 16))); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 1, 17)));
            Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2026, 12, 26)), "second Christmas Day, a Saturday"); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 3, 25)), "Maundy Thursday"); Assert.AreEqual(4, TrainTable.DayBit(new DateTime(2027, 5, 17)));
        }

        static TrainConsist On(string line, string from, string to, int start)
        {
            var p = Find(line, from, to, start);
            foreach (var r in Clock.Day(1)) if (r.Pattern == p && r.Start == start) return r.Consist;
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
            float later = TrainTable.Pose(p, t + 0.5f, run.Consist.Length * 0.5f).S + run.Consist.Length * 0.5f;
            if (TrainTable.Pose(p, t + 0.5f, 60f).Leg == pose.Leg) Assert.AreEqual(30f, TrainClock.SecondsTo(n, later, 60f), 1f);
            Assert.AreEqual(0f, TrainClock.SecondsTo(n, pose.S, 60f)); Assert.Greater(TrainClock.SecondsTo(n, later + 9000f, 60f), 60f); Assert.Less(TrainClock.SecondsTo(n, pose.S - 140f, 60f), 0f);
        }
    }
}
