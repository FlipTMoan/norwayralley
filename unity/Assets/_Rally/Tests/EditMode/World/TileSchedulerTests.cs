using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The ring logic of stream.js / fine.js: what loads and unloads as the car moves.</summary>
    public class TileSchedulerTests
    {
        static List<TileKey> Drain(TileScheduler s, TileKind kind)
        {
            var got = new List<TileKey>();
            while (s.TryDequeue(out var k)) { if (k.Kind == kind) got.Add(k); s.MarkReady(k); }
            return got;
        }

        [Test]
        public void CoarseTilesWithinLoadRadiusAreCreated_CentreFirst()
        {
            var s = new TileScheduler();
            var created = new List<TileKey>();
            s.Created += k => created.Add(k);
            var focus = new Utm33(1000, 1000);
            s.Update(focus, double2.zero, null);
            foreach (var k in created)
                if (k.Kind == TileKind.Coarse) Assert.LessOrEqual(k.RectDistance(focus), TileScheduler.LoadRadius, k.ToString());
            Assert.IsTrue(created.Contains(new TileKey(TileKind.Coarse, 0, 0)));
            Assert.IsTrue(created.Contains(new TileKey(TileKind.Coarse, 2, 0)), "4096 m east: within 4400 m of the edge");
            Assert.IsFalse(created.Contains(new TileKey(TileKind.Coarse, 3, 3)), "far corner is outside the load radius");
            // Fine tiles (under the car) dequeue before the coarse ones; the first coarse tile is the one under the car.
            Assert.IsTrue(s.TryDequeue(out var first));
            Assert.AreEqual(TileKind.Fine, first.Kind);
            s.MarkReady(first);
            var coarse = Drain(s, TileKind.Coarse);
            Assert.AreEqual(new TileKey(TileKind.Coarse, 0, 0), coarse[0]);
        }

        [Test]
        public void FineTilesFromKeptRoadPointsAreTheSameAsWorkedOutEveryFrame()
        {
            // Road points along a winding line; the car drives along it while the points stay (one road-index cell of the led point).
            var points = new List<Utm33>();
            for (int i = 0; i < 2000; i++) points.Add(new Utm33(1000 + i * 0.6, 1000 + 120 * System.Math.Sin(i * 0.01)));
            var every = new TileScheduler();
            var kept = new TileScheduler();
            var a = new List<TileKey>(); var b = new List<TileKey>();
            every.Created += k => a.Add(k); every.Disposed += k => a.Remove(k);
            kept.Created += k => b.Add(k); kept.Disposed += k => b.Remove(k);
            for (int f = 0; f < 60; f++)
            {
                var focus = new Utm33(1000 + f * 15, 1000 + f * 3);
                every.Update(focus, new double2(50, 10), points);         // −1: worked out
                kept.Update(focus, new double2(50, 10), points, 7);       // the same stamp: kept
                if (f % 7 == 0) { while (every.TryDequeue(out var k)) every.MarkReady(k); while (kept.TryDequeue(out var k)) kept.MarkReady(k); }
                CollectionAssert.AreEqual(a, b, $"frame {f}");
            }
            Assert.Greater(a.FindAll(k => k.Kind == TileKind.Fine).Count, 5);
        }

        [Test]
        public void VelocityLeadsTheLoadPoint()
        {
            var led = TileScheduler.LedPoint(new Utm33(0, 0), new double2(40, 0));   // 40 m/s east → 140 m ahead (3.5 s)
            Assert.AreEqual(140, led.E, 1e-9);
            led = TileScheduler.LedPoint(new Utm33(0, 0), new double2(0, 5000));      // capped at LEAD_DISTANCE
            Assert.AreEqual(TileScheduler.LeadDistance, led.N, 1e-9);
        }

        [Test]
        public void TheViewRingReachesJustPastTheFogHorizonAndFitsTheAtlas()
        {
            float horizon = TileScheduler.HorizonFor(0.00035f, 12000f);
            Assert.AreEqual(5651f, horizon, 5f, "exp² fog at 0.00035 leaves 2 % of the colour at ~5.65 km");
            var s = new TileScheduler();
            s.SetHorizon(horizon);
            Assert.AreEqual(horizon + TileScheduler.HorizonMargin, s.ViewRadius, 1e-3f);
            var focus = new Utm33(1000, 1000);
            s.Update(focus, new double2(40, 0), null);          // 144 km/h east: lead ring 2.8 km ahead
            int coarse = 0;
            foreach (var k in s.Keys)
                if (k.Kind == TileKind.Coarse) coarse++;
            for (int a = 0; a < 360; a += 15)                   // every direction around the car is covered to the horizon
            {
                var p = focus + new double2(System.Math.Cos(a * System.Math.PI / 180) * horizon, System.Math.Sin(a * System.Math.PI / 180) * horizon);
                Assert.IsTrue(s.Contains(TileKey.At(TileKind.Coarse, p)), $"no tile at the horizon towards {a}°");
            }
            Assert.Less(coarse, TileWorld.CoarseSlices, "the rings must fit the coarse atlas");
            Assert.Greater(s.DropRadius, TileScheduler.LeadDistance + TileScheduler.LoadRadius, "ready tiles the lead ring wants are not dropped (no thrash)");
        }

        [Test]
        public void MovingFarDisposesReadyTilesBeyondKeepRadius()
        {
            var s = new TileScheduler();
            var disposed = new List<TileKey>();
            s.Disposed += k => disposed.Add(k);
            s.Update(new Utm33(1000, 1000), double2.zero, null);
            Drain(s, TileKind.Coarse);
            var far = new Utm33(1000 + 20000, 1000);
            s.Update(far, double2.zero, null);
            Assert.IsTrue(disposed.Contains(new TileKey(TileKind.Coarse, 0, 0)), "the tile left 20 km behind is dropped");
            foreach (var k in s.Keys) Assert.LessOrEqual(k.RectDistance(far), s.DropRadius + TileScheduler.CoarseSize, k.ToString());
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Coarse, far)));
        }

        [Test]
        public void FineTilesFollowTheRoadPointsAndCapAtMaxLive()
        {
            var s = new TileScheduler();
            var focus = new Utm33(5000, 5000);
            var road = new List<Utm33>();
            for (int i = 0; i < 400; i++) road.Add(new Utm33(5000 + i * 10, 5000));   // 4 km of road east
            s.Update(focus, double2.zero, road);
            int fine = 0;
            foreach (var k in s.Keys) if (k.Kind == TileKind.Fine) { fine++; Assert.LessOrEqual(k.RectDistance(focus), TileScheduler.FineKeep); }
            Assert.LessOrEqual(fine, TileScheduler.FineMaxLive);
            Assert.Greater(fine, 4, "the band around the road gives several tiles");
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Fine, focus)));
            Assert.IsFalse(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5000, 5000 - 400))), "400 m off the road: outside the band");
        }

        [Test]
        public void TheRouteAheadLoadsByDistanceAlongItBeforeTheFarRing()
        {
            // A route 6 km north from the car: its tiles and their side neighbours come by distance along it, the tile under
            // it before its sides, and the far end before ring tiles that are nearer to the car but off the route.
            var s = new TileScheduler();
            var focus = new Utm33(1000, 1000);
            var path = new List<Utm33>();
            for (int i = 0; i <= 150; i++) path.Add(new Utm33(1000, 1000 + i * 40));
            s.SetPrefetchPath(path);
            s.Update(focus, double2.zero, null);
            var far = new TileKey(TileKind.Coarse, 0, 2);       // under the route, ~4.1 km along it
            Assert.AreEqual(4096 - 1000, s.RouteDistance(far), 40.0);
            Assert.Greater(s.RouteDistance(new TileKey(TileKind.Coarse, 1, 2)), s.RouteDistance(far), "a side tile after the tile under the route");
            Assert.IsTrue(double.IsNaN(s.RouteDistance(new TileKey(TileKind.Coarse, 3, 0))), "off the route");
            var order = Drain(s, TileKind.Coarse);
            Assert.Less(order.IndexOf(far), order.IndexOf(new TileKey(TileKind.Coarse, -2, -1)), "the route's far end before an off-route ring tile");
            Assert.IsTrue(order.Contains(new TileKey(TileKind.Coarse, 0, 2)));
        }

        [Test]
        public void OnAStageTheFineTilesFollowTheRouteBandNotTheRoadsNearTheCar()
        {
            // A route 3 km north from the car, and a road 600 m east of it: the 1 m tiles are the ones within 300 m of the route,
            // by distance along it, and none for the road off the route.
            var s = new TileScheduler();
            var focus = new Utm33(5000, 5000);
            var path = new List<Utm33>();
            for (int i = 0; i <= 75; i++) path.Add(new Utm33(5000, 5000 + i * 40));
            var road = new List<Utm33>();
            for (int i = 0; i < 100; i++) road.Add(new Utm33(5600, 4500 + i * 10));
            s.SetPrefetchPath(path);
            s.Update(focus, double2.zero, road);
            // Rectangle distance from a tile to the route segment (E = 5000, N 5000 … 8000).
            double ToRoute(TileKey k) => math.min(k.RectDistance(new Utm33(5000, math.clamp(k.J * 256.0 + 128, 5000, 8000))),
                math.min(k.RectDistance(new Utm33(5000, 5000)), k.RectDistance(new Utm33(5000, 8000))));
            var fine = new List<TileKey>();
            foreach (var k in s.Keys) if (k.Kind == TileKind.Fine) fine.Add(k);
            Assert.AreEqual(TileScheduler.RouteFineMaxLive, fine.Count, "the band holds more tiles than the cap: all slots used");
            foreach (var k in fine) Assert.LessOrEqual(ToRoute(k), TileScheduler.RouteFineBand + 1e-6, k.ToString());
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5280, 5100))), "280 m east of the route");
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Fine, new Utm33(4720, 5100))), "280 m west of the route");
            Assert.IsFalse(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5600, 5000))), "the road 600 m off the route");
            Assert.IsFalse(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5450, 5500))), "450 m off the route");
            int farthest = 0;
            foreach (var k in fine) farthest = math.max(farthest, k.J * 256);
            Assert.GreaterOrEqual(farthest - 5000, 1500, "the cap reaches ~1.5 km and more ahead along the route");
            // Nearest along the route first: the tile under the car before the far ones.
            Assert.IsTrue(s.TryDequeue(out var first));
            Assert.AreEqual(TileKind.Fine, first.Kind);
            Assert.LessOrEqual(first.RectDistance(focus), TileScheduler.RouteFineBand, first.ToString());

            // 1 km on: the route renewed from the car; the tiles behind its band are dropped (ready or not) and the slots go ahead.
            while (s.TryDequeue(out var k)) s.MarkReady(k);
            var on = new Utm33(5000, 6000);
            path.Clear();
            for (int i = 0; i <= 75; i++) path.Add(new Utm33(5000, 6000 + i * 40));
            s.SetPrefetchPath(path);
            s.Update(on, double2.zero, road);
            int count = 0;
            foreach (var k in s.Keys)
            {
                if (k.Kind != TileKind.Fine) continue;
                count++;
                Assert.GreaterOrEqual(k.J * 256 + 256, 6000 - TileScheduler.RouteFineBand, "nothing behind the band: " + k);
            }
            Assert.AreEqual(TileScheduler.RouteFineMaxLive, count);

            // The stage over (no path): back to the roads near the car.
            s.SetPrefetchPath(null);
            s.Update(on, double2.zero, road);
            foreach (var k in s.Keys) if (k.Kind == TileKind.Fine && k.RectDistance(on) <= TileScheduler.FineKeep && s.TryGetState(k, out var st) && st == TileState.Queued)
                Assert.LessOrEqual(math.abs(k.I * 256 + 128 - 5600), 128 + TileScheduler.FineBand, "free drive: queued tiles follow the road " + k);
        }

        [Test]
        public void FineTilesThatAreNotAllowedLeaveTheirPlaceToOthersAndComeOnceTheyAre()
        {
            var s = new TileScheduler();
            var focus = new Utm33(5000, 5000);
            var path = new List<Utm33>();
            for (int i = 0; i <= 75; i++) path.Add(new Utm33(5000, 5000 + i * 40));
            s.SetPrefetchPath(path);
            s.FineAllowed = k => k.RectDistance(new Utm33(5000, math.clamp(k.J * 256.0 + 128, 5000, 8000))) <= TileScheduler.FineBand;   // the map data holds 100 m beside the road
            s.Update(focus, double2.zero, null);
            int farthest = 0;
            foreach (var k in s.Keys)
            {
                if (k.Kind != TileKind.Fine) continue;
                farthest = math.max(farthest, k.J * 256);
                Assert.LessOrEqual(math.abs(k.I * 256.0 + 128 - 5000), 128 + TileScheduler.FineBand, "within 100 m of the line: " + k);
            }
            Assert.GreaterOrEqual(farthest - 5000, 2700, "the tiles left out give their places to the road further ahead (the whole 3 km path)");
            Assert.IsFalse(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5280, 5100))), "280 m beside the line and not in the map data");
            s.FineAllowed = null;
            s.Update(focus, double2.zero, null);
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Fine, new Utm33(5280, 5100))), "asked every frame: it comes once it is allowed");
        }

        [Test]
        public void HoleMaskMarksReadyFineTilesInTheirCoarseTile()
        {
            var s = new TileScheduler();
            var road = new List<Utm33> { new Utm33(2048 + 256 * 1 + 10, 256 * 3 + 10) };   // fine (9, 3) → coarse (1, 0), cell (1, 3)
            s.Update(new Utm33(2300, 800), double2.zero, road);
            Assert.AreEqual(0UL, s.HoleMask(1, 0));
            s.MarkReady(new TileKey(TileKind.Fine, 9, 3));
            Assert.AreNotEqual(0UL, s.HoleMask(1, 0) & (1UL << (1 + 8 * 3)));
            s.Update(new Utm33(2300 + 20000, 800), double2.zero, null);   // far away: the fine tile is dropped and the hole closes
            Assert.AreEqual(0UL, s.HoleMask(1, 0));
        }

        [Test]
        public void FineHoldKeepsTheOneMetreTilesToTheStartUntilLifted()
        {
            // The start waits without the route's 1 m tiles (data delivery "start buffer without dtm1", 2026-12-21): only those
            // within the hold of the start pin are wanted; lifted, the route band's tiles come and fade in.
            var s = new TileScheduler { FineHold = 150f };
            var focus = new Utm33(5000, 5000);
            var path = new List<Utm33>();
            for (int i = 0; i <= 75; i++) path.Add(new Utm33(5000, 5000 + i * 40));
            s.SetPrefetchPath(path);
            s.Update(focus, double2.zero, path);
            int held = 0;
            foreach (var k in s.Keys) if (k.Kind == TileKind.Fine) { held++; Assert.LessOrEqual(k.RectDistance(focus), 150.0, k.ToString()); }
            Assert.Greater(held, 0, "the car's own ground at 1 m");
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Fine, focus)));
            Assert.IsTrue(s.Contains(TileKey.At(TileKind.Coarse, new Utm33(5000, 7500))), "the coarse road ahead is not held");
            s.FineHold = float.PositiveInfinity;
            s.Update(focus, double2.zero, path);
            int all = 0;
            foreach (var k in s.Keys) if (k.Kind == TileKind.Fine) all++;
            Assert.AreEqual(TileScheduler.RouteFineMaxLive, all, "lifted: the route band");
        }
    }
}
