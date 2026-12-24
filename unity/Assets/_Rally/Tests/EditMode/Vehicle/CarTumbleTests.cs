using System;
using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>Owner 2026-12-24: "Even in learner mode when car crashes w other cars it might fly into the air and roll over if crashing at high speed" (CarTumble).</summary>
    public class CarTumbleTests
    {
        const float Dt = 1f / 60f;
        struct Flight { public bool Started, OnWheels; public float High, LeastUp, Time, Far, Deepest, MostSpeed; }

        /// <summary>A car at <paramref name="kmh"/> meets one of its own weight coming at <paramref name="other"/> km/h from <paramref name="from"/> (car space, the way to the other car).</summary>
        static Flight Crash(CarKind kind, float kmh, float other, float2 from, ulong seed, float headroom = 50f, float slope = 0f)
        {
            var car = new TestCar(Worlds.Road(p => 100f + slope * p.x, 6000f, new Utm33(0, -2900), new Utm33(0, 2900), 6f, Surface.Asphalt), kind);
            car.S.Random = new RallyRandom(seed);
            for (int i = 0; i < 30; i++) car.Update(Dt, TestCar.Input(0f));
            var f = CarSim.Forward(car.S.Yaw); var r = CarSim.Right(car.S.Yaw); var n = -math.normalize(r * from.x + f * from.y);
            car.S.Vel = f * kmh / 3.6f; CarSim.SyncBodyVelocity(ref car.S);
            float closing = (kmh * math.max(0f, from.y) + other) / 3.6f, dv = 1.15f * closing * 0.5f;
            car.S.Vel += n * dv; CarSim.SyncBodyVelocity(ref car.S);
            var res = new Flight { LeastUp = 1f, Deepest = 9f, Started = CarTumble.TryStart(ref car.S, car.Spec, n, dv, closing, headroom) }; float2 at = car.S.Pos.xz;
            for (int i = 0; i < 60 * 14 && car.S.Tumbling; i++)
            {
                car.Update(Dt, TestCar.Input(1f)); res.Time += Dt;
                Assert.IsTrue(math.all(math.isfinite(car.S.Pos)) && math.all(math.isfinite(car.S.VisualRotation.value)), $"{kind} {seed}");
                var mid = car.S.Pos + math.mul(car.S.VisualRotation, new float3(0, 0.55f, 0)); float over = mid.y - car.GroundAt(mid.x, mid.z);
                res.High = math.max(res.High, over - 0.55f); res.Deepest = math.min(res.Deepest, over); res.LeastUp = math.min(res.LeastUp, math.mul(car.S.VisualRotation, new float3(0, 1, 0)).y);
                res.MostSpeed = math.max(res.MostSpeed, car.S.Speed);
            }
            res.OnWheels = !car.S.Tumbling && car.S.Grounded; res.Far = math.distance(at, car.S.Pos.xz);
            for (int i = 0; i < 60 * 6; i++) car.Update(Dt, TestCar.Input(1f));   // it may have landed facing the way it came from
            if (res.Started) Assert.Greater(car.S.Speed, 2f, $"{kind} {seed}: it drives on");
            return res;
        }

        [Test]
        public void AHardCrashThrowsTheCarUpAndOver_ASlowOneDoesNot()
        {
            Assert.IsFalse(Crash(CarKind.Porsche, 40f, 10f, new float2(0, 1), 1).Started, "50 km/h between them");
            int flew = 0, rolled = 0, n = 0;
            foreach (var kind in Garage.Choosable)
                for (ulong seed = 1; seed <= 12; seed++)
                {
                    var from = seed % 3 == 0 ? new float2(1, 0) : seed % 3 == 1 ? new float2(0.1f, 1) : new float2(-0.7f, 0.7f);
                    var c = Crash(kind, 100f, 80f, from, seed); n++;
                    Assert.IsTrue(c.Started && c.OnWheels, $"{kind} {seed}: ends on its wheels ({c.Time:0.0} s)");
                    Assert.Less(c.High, 3.5f, $"{kind} {seed}"); Assert.Greater(c.Deepest, 0.1f, $"{kind} {seed}: not into the ground"); Assert.Less(c.Time, 11f, $"{kind} {seed}"); Assert.Less(c.MostSpeed, 45f, $"{kind} {seed}");
                    if (c.High > 0.5f) flew++; if (c.LeastUp < 0.3f) rolled++;
                    if (kind == CarKind.Porsche) Console.WriteLine($"{kind} {seed} from {from.x:0.0},{from.y:0.0}: up {c.High:0.00} m, least up {c.LeastUp:0.00}, {c.Time:0.0} s, {c.Far:0} m");
                }
            Console.WriteLine($"flew {flew} rolled {rolled} of {n}");
            Assert.Greater(flew, n * 6 / 10, "most fly"); Assert.Greater(rolled, n * 3 / 10, "many roll over"); Assert.Less(rolled, n, "not every time");
        }

        [Test]
        public void InATunnelItStaysUnderTheRoof_AndASlopeDoesNotKeepItRolling()
        {
            for (ulong seed = 1; seed <= 20; seed++)
            {
                var low = Crash(CarKind.Porsche, 110f, 90f, new float2(0.2f, 1), seed, 1.2f);
                Assert.IsTrue(low.OnWheels); Assert.Less(low.High, 1.35f, $"{seed}");
                Assert.IsTrue(Crash(CarKind.Volvo240, 100f, 80f, new float2(-1, 0.3f), seed, 50f, 0.12f).OnWheels, $"{seed}: on a slope");
            }
        }

        [Test]
        public void JustAboveTheLimitItOnlyHops()
        {
            for (ulong seed = 1; seed <= 10; seed++) { var c = Crash(CarKind.Porsche, 40f, 25f, new float2(0, 1), seed); Assert.IsTrue(c.OnWheels); Assert.Less(c.High, 0.5f); Assert.Greater(c.LeastUp, 0.7f, $"{seed}"); }
        }

        /// <summary>The wall rule at a touch and at a crash (2026-12-24: a car leaning on the wall of Bjørvikatunnelen stood at 6 km/h with the gas down).</summary>
        [Test]
        public void ACarLeaningOnAWallDrivesOn_AHitStillCosts()
        {
            var s = new CarState(); var n = new float2(-1f, 0f);
            for (int i = 0; i < 60 * 8; i++) { s.Vel += new float2(1.5f, 4f) * Dt; CarSim.ApplyWallHit(ref s, n, 0f); }   // gas, and a slight push into the wall on the right
            Assert.Greater(s.Vel.y, 50f / 3.6f, "it gets up to speed along the wall"); Assert.Less(math.abs(s.Vel.x), 0.5f);
            s.Vel = new float2(10f, 20f); Assert.AreEqual(10f, CarSim.ApplyWallHit(ref s, n, 0f), 1e-3f);
            Assert.AreEqual(20f * CarSim.WallScrape, s.Vel.y, 1e-3f); Assert.AreEqual(-10f * CarSim.WallBounce * CarSim.WallScrape, s.Vel.x, 1e-3f);
        }
    }
}
