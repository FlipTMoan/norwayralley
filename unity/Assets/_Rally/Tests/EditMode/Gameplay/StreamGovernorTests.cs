using NUnit.Framework;
using Rally.Gameplay;
using Rally.Tests.Edit.Vehicle;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// The soft top speed while the road ahead loads (StreamGovernor, 2026-12-19: it replaced the LOADING AHEAD hold that froze the
    /// car) and the drivable-road-first order of the overlays (GameController.DeferredForRoads).
    /// </summary>
    public class StreamGovernorTests
    {
        const float Inf = float.PositiveInfinity;

        [Test]
        public void TheCapAlwaysStopsTheCarWithinTheReadyRoadOrIsTheCrawlOnReadyGround()
        {
            foreach (float rate in new[] { 0f, 5f, 15f, 30f, 60f })
                for (float ahead = 0f; ahead <= 4000f; ahead += 10f)
                {
                    float cap = StreamGovernor.CapFor(ahead, Inf, rate);
                    bool stops = StreamGovernor.StopDistance(cap) <= math.max(0f, ahead - StreamGovernor.Margin) + 1e-2f;
                    Assert.IsTrue(stops || cap <= StreamGovernor.Crawl + 1e-4f, $"ahead {ahead} m, rate {rate}: cap {cap * 3.6f:0} km/h");
                    Assert.GreaterOrEqual(cap, StreamGovernor.Crawl - 1e-4f, "never under the crawl while there is ground");
                    // With the ground ending too, the cap stops the car on it.
                    for (float ground = ahead; ground <= ahead + 400f; ground += 100f)
                    {
                        float c = StreamGovernor.CapFor(ahead, ground, rate);
                        Assert.IsTrue(StreamGovernor.StopDistance(c) <= math.max(0f, ground - StreamGovernor.Margin) + 1e-2f || StreamGovernor.StopDistance(c) <= math.max(0f, ahead - StreamGovernor.Margin) + 1e-2f,
                            $"ahead {ahead} ground {ground}: cap {c * 3.6f:0} km/h");
                    }
                }
            Assert.AreEqual(0f, StreamGovernor.CapFor(0f, 0f, 0f), 1e-4f, "no road and no ground at all: the only case the cap reaches 0");
        }

        [Test]
        public void TheCapLiftsWhenTheRoadAheadIsReady()
        {
            var g = new StreamGovernor();
            for (int i = 0; i < 40; i++) g.Update(i * 0.25, 0f, 300f, Inf);   // 300 m ready and not growing
            Assert.Less(g.Cap, 60f / 3.6f, "short ready road: capped");
            Assert.GreaterOrEqual(g.Cap, StreamGovernor.Crawl, "but never under the crawl");
            g.Update(10.25, 8f, Inf, Inf);
            Assert.IsTrue(float.IsPositiveInfinity(g.Cap), "all of the line ready: no cap");
            Assert.IsTrue(float.IsPositiveInfinity(StreamGovernor.CapFor(Inf, Inf, 0f)));
        }

        [Test]
        public void TheExpectedStreamRateCountsWhenReadinessHasNotStepped()
        {
            // Readiness comes a 2 km tile at a time: a window can see no growth while the stream is busy on the next tile.
            var blind = new StreamGovernor(); var told = new StreamGovernor();
            for (int i = 0; i < 40; i++) { blind.Update(i * 0.25, 0f, 400f, Inf); told.Update(i * 0.25, 0f, 400f, Inf, 20f); }
            Assert.AreEqual(20f, told.Rate, 1e-3f);
            Assert.Greater(told.Cap, blind.Cap, "the model's rate lifts the cap");
            Assert.LessOrEqual(told.Cap, StreamGovernor.StopCap(400f) + 1e-3f, "but never past stopping within the ready road");
        }

        [Test]
        public void TheHorizonGrowsWithSpeedAndHoldingItMeansNoCap()
        {
            float last = 0f;
            foreach (float v in new[] { 10f, 20f, 33f, 50f, 70f })
            {
                float h = StreamGovernor.Horizon(v);
                Assert.Greater(h, last, $"{v} m/s");
                last = h;
                Assert.GreaterOrEqual(StreamGovernor.CapFor(h, Inf, 0f), v - 1e-3f, $"{h:0} m ready at {v} m/s: not capped below the speed");
            }
            // The stream draws the tiles off the route nearest the point the car reaches in Tau seconds (GameController.Urgency).
            var at = new Rally.Core.Utm33(500000, 6600000);
            var slow = StreamGovernor.AheadPoint(at, 0f, 10f); var fast = StreamGovernor.AheadPoint(at, 0f, 30f); var faster = StreamGovernor.AheadPoint(at, 0f, 300f);
            Assert.AreEqual(10f * StreamGovernor.Tau, slow.N - at.N, 1e-3, "north at 10 m/s");
            Assert.Greater(fast.N - at.N, slow.N - at.N, "farther ahead at speed");
            Assert.AreEqual(StreamGovernor.MaxAhead, faster.N - at.N, 1e-3, "capped");
            Assert.AreEqual(at.E, StreamGovernor.AheadPoint(at, 0f, 0f).E, 1e-6, "standing: the car's own place");
        }

        /// <summary>A car that wants 120 km/h behind a stream that grows the ready road at <paramref name="rate"/> m/s.</summary>
        static (float final, float lowest) Chase(float rate, float startAhead, float seconds)
        {
            var g = new StreamGovernor();
            float want = 120f / 3.6f, v = want, car = 0f, end = startAhead, lowest = v;
            const float dt = 0.25f;
            for (float t = 0f; t < seconds; t += dt)
            {
                end += rate * dt;
                float moved = v * dt; car += moved;
                float cap = g.Update(t, moved, math.max(0f, end - car), Inf);
                float target = math.min(want, cap);
                v = v > target ? math.max(target, v - CarSim.GovernorDecel * dt) : math.min(target, v + 3f * dt);
                lowest = math.min(lowest, v);
            }
            return (v, lowest);
        }

        [Test]
        public void WithASlowStreamTheCarSettlesAtItsRateAndNeverStops()
        {
            foreach (float rate in new[] { 12f, 18f, 25f })
            {
                var (final, lowest) = Chase(rate, 600f, 300f);
                Assert.AreEqual(rate, final, 1.5f, $"stream {rate * 3.6f:0} km/h: the car cruises at {final * 3.6f:0} km/h");
                Assert.Greater(lowest, 2f / 3.6f, "never a stop");
            }
            // A stream slower than the crawl, or none at all: the car rolls on at the crawl on the ground there is.
            foreach (float rate in new[] { 0f, 3f })
            {
                var (final, lowest) = Chase(rate, 300f, 200f);
                Assert.AreEqual(StreamGovernor.Crawl, final, 0.5f, $"stream {rate} m/s");
                Assert.GreaterOrEqual(lowest, StreamGovernor.Crawl - 0.5f, "never below the crawl");
            }
        }

        [Test]
        public void TheCapEasesTheCarDownGentlyAndDoesNoDamage()
        {
            var car = new TestCar(Worlds.FlatRoad());
            car.Reset(0f, -1400f, 0f);
            var flatOut = TestCar.Input(1f);
            for (int i = 0; i < 60 * 25; i++) car.Update(1f / 60f, flatOut);
            Assert.Greater(car.Speed, 30f, "up to speed on the road");
            var before = car.S.Damage;
            car.S.Governor = 15f;
            float prev = car.Speed, worst = 0f;
            for (int i = 0; i < 60 * 20; i++) { car.Update(1f / 60f, flatOut); worst = math.max(worst, (prev - car.Speed) * 60f); prev = car.Speed; }
            Assert.AreEqual(15f, car.Speed, 0.6f, "held at the cap with the throttle down");
            Assert.Less(worst, 5f, $"eased down, never braked hard: worst {worst:0.0} m/s²");
            Assert.AreEqual(before.Engine, car.S.Damage.Engine); Assert.AreEqual(before.Radiator, car.S.Damage.Radiator); Assert.AreEqual(before.Flats, car.S.Damage.Flats);
            car.S.Governor = 0f;
            for (int i = 0; i < 60 * 10; i++) car.Update(1f / 60f, flatOut);
            Assert.Greater(car.Speed, 25f, "lifted: the car pulls away again");
        }

        [Test]
        public void TheFaultIsSeededAndNeverTheSameTwiceInARow()
        {
            foreach (int seed in new[] { 1, 7, 123456, -99 })
            {
                int prev = -1; var seen = new System.Collections.Generic.HashSet<int>();
                for (int e = 0; e < 40; e++)
                {
                    int f = StreamGovernor.Fault(seed, e);
                    Assert.AreEqual(f, StreamGovernor.Fault(seed, e), "the same for everyone on the stage");
                    Assert.AreNotEqual(prev, f, $"seed {seed} episode {e}");
                    prev = f; seen.Add(f);
                }
                Assert.Greater(seen.Count, 2, "more than one fault over a drive");
            }
            StringAssert.Contains("MAX 70 KM/H", StreamGovernor.Reason(0, 70f / 3.6f));
        }

        [Test]
        public void SceneryNeverRunsBeforeAPendingRoad()
        {
            var scenery = OverlayData.Features | OverlayData.Cover | OverlayData.Signs | OverlayData.Lights | OverlayData.Signals;
            Assert.AreEqual(scenery, GameController.DeferredForRoads(scenery, true), "another tile's roads wait: all scenery waits");
            Assert.AreEqual(OverlayData.Features, GameController.DeferredForRoads(OverlayData.Features, true));
            Assert.AreEqual(OverlayData.None, GameController.DeferredForRoads(scenery, false), "no roads waiting: scenery goes on");
            Assert.AreEqual(OverlayData.None, GameController.DeferredForRoads(scenery | OverlayData.Roads, true), "its own roads go first (AfterOtherRoads holds the rest)");
            Assert.AreEqual(OverlayData.None, GameController.DeferredForRoads(OverlayData.Surfaces, true));
        }

        /// <summary>1 Jan 2027, Bjørvikatunnelen: at 125 km/h with 300 m ready the car rolled at 30 km/h into a stretch of tunnel not drawn yet. It stops before it and goes on when it is there.</summary>
        [Test]
        public void InATunnelTheCarStopsBeforeTheGap([Values(125f, 60f)] float kmh, [Values(0f, 20f)] float rate)
        {
            var g = new StreamGovernor(); float v = kmh / 3.6f, left = 300f; const float dt = 0.25f; double now = 0;
            void Run(float seconds, bool closed, float ready) { for (float t = 0; t < seconds; t += dt) { now += dt; float cap = g.Update(now, v * dt, ready >= 0 ? ready : left, Inf, rate, closed); v = math.max(0f, v > cap ? math.max(cap, v - CarSim.GovernorDecel * dt) : math.min(cap, v + 3f * dt)); left -= v * dt; } }
            Run(28f, true, -1f); Assert.That(left, Is.InRange(5f, 100f), "before the gap"); Assert.Less(v, 3f, "slower and slower with nothing loading");
            float at = left; Run(5f, true, 2000f); Assert.Less(left, at - 20f, "the tube is there: on");
            Assert.GreaterOrEqual(StreamGovernor.CapFor(0f, Inf, 0f), StreamGovernor.Crawl, "on open ground it rolls on as before"); Assert.AreEqual(0f, StreamGovernor.CapFor(0f, Inf, 0f, true));
        }

        [Test]
        public void BeforeAGapThatNeverFillsItStandsHalfAMinuteAtMost()
        {
            var g = new StreamGovernor(); double now = 500; float cap = 0f; while (now < 500 + StreamGovernor.MostStood - 2) cap = g.Update(now += 0.25, 0f, 50f, Inf, 0f, true); Assert.AreEqual(0f, cap);
            for (int i = 0; i < 12; i++) cap = g.Update(now += 0.25, 0f, 50f, Inf, 0f, true); Assert.AreEqual(StreamGovernor.Crawl, cap, 1e-3f);
            cap = g.Update(now += 0.25, 2.4f, 48f, Inf, 0f, true); Assert.AreEqual(StreamGovernor.Crawl, cap, 1e-3f, "and it goes on"); cap = g.Update(now += 0.25, 2.4f, 45f, Inf, 0f, false); cap = g.Update(now += 0.25, 2.4f, 45f, Inf, 0f, true); Assert.AreEqual(0f, cap, "the next gap anew");
        }

        [Test]
        public void SceneryRoundTheCarNeverWaitsForOtherTilesRoads()
        {
            // Central Oslo 2026-12-19: the start tile's houses came ~3 min after START, behind every road tile of the town.
            Assert.IsFalse(GameController.SceneryWaits(true, 0), "the car's own tile");
            Assert.IsFalse(GameController.SceneryWaits(true, GameController.SceneryNearM), "a neighbour within reach");
            Assert.IsTrue(GameController.SceneryWaits(true, GameController.SceneryNearM + 1), "a far tile still waits");
            Assert.IsFalse(GameController.SceneryWaits(false, 5000), "no roads waiting: nothing waits");
        }
    }
}
