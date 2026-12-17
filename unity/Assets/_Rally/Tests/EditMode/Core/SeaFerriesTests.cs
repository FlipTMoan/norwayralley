using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>
    /// International ferries (Core/SeaFerries, tasks/plan_20261216_intl_ferries.md): every ship is at its quay at each timetabled
    /// departure and arrival (Oslo wall clock, winter and summer time), sails between, keeps clear of the other ferries, and the
    /// position follows from the clock alone (same in every client of a room).
    /// </summary>
    public class SeaFerriesTests
    {
        static double Dist(Utm33 a, Utm33 b) { double de = a.E - b.E, dn = a.N - b.N; return Math.Sqrt(de * de + dn * dn); }

        [TestCase(0)]       // December 2026, winter time
        [TestCase(200)]     // early July 2027, summer time
        public void AtTheQuayAtEveryTimetabledCall(int dayOffset)
        {
            for (int s = 0; s < SeaFerries.ShipCount; s++)
            {
                float half = SeaFerries.LengthOf(s) * 0.5f;
                for (int i = 0; i < SeaFerries.CallCount(s); i++)
                {
                    SeaFerries.CallAt(s, i, out var q, out int arr, out int dep, out int period, out int phase);
                    var quay = SeaFerries.QuayAt(q);
                    // the cycle that starts on or after dayOffset
                    int k = (int)Math.Ceiling((dayOffset - phase) / (double)period);
                    double day0 = (phase + k * period) * 1440.0;
                    foreach (int minute in new[] { arr + 1, (arr + dep) / 2, dep - 1 })
                    {
                        var p = SeaFerries.Pose(s, SeaFerries.SecondsOfLocal(day0 + minute));
                        Assert.IsTrue(p.Docked, $"{SeaFerries.LineOf(s)} #{s} call {i} ({q}) minute {minute}: docked");
                        Assert.AreEqual((int)q, p.Quay, $"#{s} call {i}: at {q}");
                        Assert.AreEqual(half, Dist(p.Pos, quay), 60.0, $"#{s} call {i}: bow at the quay {q}");
                    }
                    if (i + 1 < SeaFerries.CallCount(s))
                    {
                        SeaFerries.CallAt(s, i + 1, out var q2, out int arr2, out _, out _, out _);
                        var p = SeaFerries.Pose(s, SeaFerries.SecondsOfLocal(day0 + (dep + arr2) / 2.0));
                        Assert.IsFalse(p.Docked, $"#{s} sailing {q}→{q2} half way");
                        Assert.AreEqual((int)q2, p.Quay);
                        Assert.Greater(p.SpeedMs, 4f);
                        Assert.Less(p.SpeedMs, 16f, $"#{s} {q}→{q2}: a plausible speed (≤ 31 kn)");
                        Assert.Greater(Dist(p.Pos, quay), 3000.0, $"#{s}: left {q}");
                    }
                }
            }
        }

        [Test]
        public void ColorLineLeavesOsloAtTwoAndArrivesAtTen()
        {
            var oslo = SeaFerries.QuayAt(SeaFerries.Q.OslC);
            double t1355 = AirTraffic.Seconds(new DateTime(2026, 12, 16, 12, 55, 0, DateTimeKind.Utc));   // 13:55 Oslo
            double t1430 = AirTraffic.Seconds(new DateTime(2026, 12, 16, 13, 30, 0, DateTimeKind.Utc));
            int docked = 0, leaving = 0;
            for (int s = 0; s < SeaFerries.ShipCount; s++)
            {
                if (!SeaFerries.LineOf(s).Contains("Kiel")) continue;
                var a = SeaFerries.Pose(s, t1355); var b = SeaFerries.Pose(s, t1430);
                if (a.Docked && Dist(a.Pos, oslo) < 200) { docked++; if (!b.Docked && Dist(b.Pos, oslo) > 1000) leaving++; }
            }
            Assert.AreEqual(1, docked, "one Kiel ship at Hjortneskaia at 13:55");
            Assert.AreEqual(1, leaving, "and it has left by 14:30");
        }

        [Test]
        public void ShipsKeepApart()
        {
            double t0 = AirTraffic.Seconds(new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc));
            double worst = double.MaxValue; string where = "";
            var p = new ShipPose[SeaFerries.ShipCount];
            for (double t = t0; t < t0 + 4 * 86400; t += 60)
            {
                for (int s = 0; s < p.Length; s++) p[s] = SeaFerries.Pose(s, t);
                for (int a = 0; a < p.Length; a++)
                    for (int b = a + 1; b < p.Length; b++)
                    {
                        double d = Dist(p[a].Pos, p[b].Pos) - 0.5 * (p[a].LengthM + p[b].LengthM);
                        if (d < worst) { worst = d; where = $"#{a} and #{b} at {t - t0:0} s"; }
                    }
            }
            Assert.Greater(worst, 100.0, $"closest pass {worst:0} m ({where})");
        }

        [Test]
        public void SameClockSamePlace()
        {
            double t = AirTraffic.Seconds(new DateTime(2026, 12, 16, 15, 7, 31, DateTimeKind.Utc));
            for (int s = 0; s < SeaFerries.ShipCount; s++)
            {
                var a = SeaFerries.Pose(s, t); var b = SeaFerries.Pose(s, t);
                Assert.AreEqual(a.Pos.E, b.Pos.E); Assert.AreEqual(a.Pos.N, b.Pos.N);
            }
        }

        [Test]
        public void TravelledIsMonotoneAndEndsAtTheQuay()
        {
            double prev = -1;
            for (int i = 0; i <= 100; i++)
            {
                double d = SeaFerries.Travelled(i * 0.01 * 14000, 14000, 60000, out _);
                Assert.GreaterOrEqual(d, prev); prev = d;
            }
            Assert.AreEqual(60000, prev, 1e-6);
        }

        /// <summary>Entur's answer for 2026-12-17 (Journey Planner v3, FJL:Line:BGO-KRS and KRS-BGO), as fetched 2026-12-16.</summary>
        const string EnturDay = "{\"data\":{\"serviceJourneys\":[{\"id\":\"FJL:ServiceJourney:KRS-BGO-1430\",\"passingTimes\":[{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:57959\"}},\"arrival\":{\"time\":\"14:30:00\",\"dayOffset\":0},\"departure\":{\"time\":\"14:30:00\",\"dayOffset\":0}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:63632\"}},\"arrival\":{\"time\":\"18:15:00\",\"dayOffset\":0},\"departure\":{\"time\":\"19:15:00\",\"dayOffset\":0}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:57959\"}},\"arrival\":{\"time\":\"23:00:00\",\"dayOffset\":0},\"departure\":{\"time\":\"23:15:00\",\"dayOffset\":0}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:62026\"}},\"arrival\":{\"time\":\"07:00:00\",\"dayOffset\":1},\"departure\":{\"time\":\"07:30:00\",\"dayOffset\":1}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:64572\"}},\"arrival\":{\"time\":\"13:00:00\",\"dayOffset\":1},\"departure\":{\"time\":\"13:00:00\",\"dayOffset\":1}}]},{\"id\":\"FJL:ServiceJourney:BGO-KRS-1400\",\"passingTimes\":[{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:64572\"}},\"arrival\":{\"time\":\"14:00:00\",\"dayOffset\":0},\"departure\":{\"time\":\"14:00:00\",\"dayOffset\":0}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:62026\"}},\"arrival\":{\"time\":\"19:30:00\",\"dayOffset\":0},\"departure\":{\"time\":\"20:30:00\",\"dayOffset\":0}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:63632\"}},\"arrival\":{\"time\":\"08:00:00\",\"dayOffset\":1},\"departure\":{\"time\":\"09:30:00\",\"dayOffset\":1}},{\"quay\":{\"stopPlace\":{\"id\":\"NSR:StopPlace:57959\"}},\"arrival\":{\"time\":\"13:25:00\",\"dayOffset\":1},\"departure\":{\"time\":\"13:25:00\",\"dayOffset\":1}}]}]}}";

        [Test]
        public void EnturAnswerGivesTheBundledRotation()
        {
            try
            {
                double t0 = AirTraffic.Seconds(new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc));
                var before = new ShipPose[200];
                for (int k = 0; k < before.Length; k++) before[k] = SeaFerries.Pose(6 + k % 2, t0 + k * 1777);
                Assert.IsTrue(Rally.Geo.EnturFerries.Apply(EnturDay, "test"), "the live answer fits");
                Assert.AreEqual("test", SeaFerries.FjordLineSource);
                for (int k = 0; k < before.Length; k++)
                {
                    var p = SeaFerries.Pose(6 + k % 2, t0 + k * 1777);
                    Assert.AreEqual(before[k].Pos.E, p.Pos.E, 0.01); Assert.AreEqual(before[k].Pos.N, p.Pos.N, 0.01);
                }
                Assert.IsFalse(Rally.Geo.EnturFerries.Apply("{\"data\":{\"serviceJourneys\":[]}}", "empty"));
                Assert.IsFalse(Rally.Geo.EnturFerries.Apply("not json", "bad"));
                Assert.AreEqual("test", SeaFerries.FjordLineSource, "a bad answer changes nothing");
            }
            finally { SeaFerries.ResetFjordLine(); }
        }
    }
}
