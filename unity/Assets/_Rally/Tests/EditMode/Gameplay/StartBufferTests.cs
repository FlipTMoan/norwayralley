using System.Collections.Generic;
using NUnit.Framework;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The start buffer (StartBuffer.Estimate): rates and a speed profile in, metres to have ready before the start out.</summary>
    public class StartBufferTests
    {
        static List<float> Flat(float v, int n) { var l = new List<float>(); for (int i = 0; i < n; i++) l.Add(v); return l; }

        static StartBuffer.Rates Rates(double build, double download, double latency, double metresPerTile)
            => new StartBuffer.Rates { BuildSeconds = build, DownloadSeconds = download, LatencySeconds = latency, RouteMetresPerTile = metresPerTile };

        [Test]
        public void AStreamFasterThanTheCarNeedsOnlyTheMinimumLead()
        {
            // 700 m per tile every 5 s = 140 m/s against 50 m/s: the lead V·(latency + build) + margin = 50·(1 + 5) + 300.
            var r = StartBuffer.Estimate(Flat(50f, 400), 50, Rates(5, 1, 1, 700), 300);
            Assert.IsFalse(r.Deficit);
            Assert.AreEqual(140, r.Rate, 1e-9);
            Assert.AreEqual(600, r.MinLead, 1e-9);
            Assert.AreEqual(600, r.Buffer, 1e-9);
        }

        [Test]
        public void AStreamSlowerThanTheCarCoversTheDeficitOverTheRoute()
        {
            // R = 600 / 30 = 20 m/s, V = 40 m/s over 20 km, lead 40 · 30 + 300 = 1 500 m: the frontier must reach the end of the
            // route when the car is 1 500 m before it, at t = 18 500 / 40 = 462.5 s: B = 20 000 − 20 · 462.5 = 10 750 m.
            var r = StartBuffer.Estimate(Flat(40f, 400), 50, Rates(30, 0, 0, 600), 300);
            Assert.IsTrue(r.Deficit);
            Assert.AreEqual(20, r.Rate, 1e-9);
            Assert.AreEqual(10750, r.Buffer, 1e-6);
        }

        [Test]
        public void TheBufferNeverExceedsTheRoute()
        {
            var r = StartBuffer.Estimate(Flat(60f, 20), 50, Rates(100, 0, 5, 100), 300);   // 1 km route, very slow stream
            Assert.AreEqual(1000, r.Buffer, 1e-9);
            r = StartBuffer.Estimate(Flat(60f, 4), 50, Rates(1, 0, 0, 1000), 300);          // 200 m route, lead 360 m
            Assert.AreEqual(200, r.Buffer, 1e-9);
        }

        [Test]
        public void ANothingToBuildStreamNeedsTheFirstLeadOnly()
        {
            var r = StartBuffer.Estimate(Flat(50f, 400), 50, Rates(0, 0, 0, 700), 300);
            Assert.IsTrue(double.IsPositiveInfinity(r.Rate));
            Assert.AreEqual(300, r.Buffer, 1e-9);
        }

        [Test]
        public void SlowSectionsLetTheStreamCatchUp()
        {
            // The same 10 km at 40 m/s, then 10 km at 10 m/s, against R = 20 m/s: the deficit peaks where the fast part ends
            // (10 000 − 20 · 250 = 5 000 m plus the lead) and the slow part pays it back, so the buffer is far less than for 20 km fast.
            var profile = Flat(40f, 200); profile.AddRange(Flat(10f, 200));
            var r = StartBuffer.Estimate(profile, 50, Rates(30, 0, 0, 600), 300);
            var fast = StartBuffer.Estimate(Flat(40f, 400), 50, Rates(30, 0, 0, 600), 300);
            Assert.Less(r.Buffer, fast.Buffer);
            double leadAtPeak = StartBuffer.MinLead(40, Rates(30, 0, 0, 600), 300);   // 40 · 30 + 300 = 1 500
            Assert.AreEqual(5000 + leadAtPeak, r.Buffer, 50);
        }

        [Test]
        public void DownloadsSetThePaceWhenSlowerThanBuilding()
        {
            var r = Rates(2, 8, 3, 800);
            Assert.AreEqual(8, r.TileSeconds, 1e-9);
            Assert.AreEqual(100, r.MetresPerSecond, 1e-9);
        }

        [Test]
        public void MeasuredRatesScaleWithTheDrivingBudget()
        {
            var m = new StreamRates();
            for (int i = 0; i < 201; i++) { m.Frame(20, 10); m.RoadWork(10); }   // render 10 ms, all of the work on the way to the roads
            m.TileDone();                                                     // 201 frames × 10 ms = 2 010 ms of work for the first tile
            Assert.AreEqual(2010, m.WorkPerTileMs, 1e-6);
            Assert.AreEqual(10, m.RenderMs, 0.01);
            m.Asked(StreamRates.Kind.Coarse, 0); m.Asked(StreamRates.Kind.Coarse, 0);
            m.Answered(StreamRates.Kind.Coarse, 1, 1); m.Answered(StreamRates.Kind.Coarse, 2, 2);   // two in parallel over 2 s
            var r = m.RatesFor(5, 700, 500);
            // 2 010 ms of work at 5 ms per 15 ms frame = 6.03 s per tile; downloads one per second; latency the running mean 1.12 s.
            Assert.AreEqual(6.03, r.BuildSeconds, 1e-3);
            Assert.AreEqual(1.0, r.DownloadSeconds, 1e-9);
            Assert.AreEqual(1.12, r.LatencySeconds, 1e-9);
            Assert.AreEqual(700, r.RouteMetresPerTile, 1e-9);
        }

        [Test]
        public void WorkPerTileFollowsTheLastTiles()
        {
            var m = new StreamRates();
            for (int t = 0; t < 4; t++) { m.RoadWork(100); m.TileDone(); }       // 100 ms a tile
            Assert.AreEqual(100, m.WorkPerTileMs, 1e-9);
            for (int t = 0; t < 20; t++) { m.RoadWork(300); m.TileDone(); }      // a town: 300 ms a tile
            Assert.AreEqual(300, m.WorkPerTileMs, 1e-9, "the window has moved on to the town tiles");
        }

        [Test]
        public void BeforeAnyTileTheFallbackWorkIsUsed()
        {
            var m = new StreamRates();
            Assert.IsTrue(double.IsNaN(m.WorkPerTileMs));
            var r = m.RatesFor(10, 700, 400);
            Assert.Greater(r.BuildSeconds, 0);
            Assert.AreEqual(0, r.DownloadSeconds);
        }

        [Test]
        public void TheStartGoesWhenTheStreamIsIdleEvenWithoutTheFullBuffer()
        {
            // Android 2026-12-19: start area ready, 1.7 km of 2.7 km ready, nothing queued for 120 s -> it must start.
            Assert.IsFalse(StartBuffer.Met(true, true, 1700, 2700, 0), "busy stream: wait for the buffer");
            Assert.IsFalse(StartBuffer.Met(true, true, 1700, 2700, StartBuffer.IdleStart - 0.5), "idle only briefly: wait");
            Assert.IsTrue(StartBuffer.Met(true, true, 1700, 2700, StartBuffer.IdleStart), "idle: start with what is ready");
            Assert.IsTrue(StartBuffer.Met(true, true, 2700, 2700, 0), "the buffer met");
            Assert.IsFalse(StartBuffer.Met(true, false, 2700, 2700, 60), "never before the start area is ready");
            Assert.IsFalse(StartBuffer.Met(false, true, 2700, 2700, 60), "never before the estimate");
        }
    }
}
