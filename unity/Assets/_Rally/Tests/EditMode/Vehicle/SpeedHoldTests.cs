using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>Holding the speed (owner 2026-12-24: "a quick double tap on gas button").</summary>
    public class SpeedHoldTests
    {
        const float Dt = 1f / 60f;

        /// <summary>Presses of the touch GAS: (down s, up s) … ; how often the hold was asked for.</summary>
        static int Asked(params (float down, float up)[] presses)
        {
            var h = new SpeedHold(); int n = 0;
            for (float t = 0; t < 1f; t += Dt) h.Taps(false, Dt);
            foreach (var (down, up) in presses)
            {
                for (float t = 0; t < down; t += Dt) if (h.Taps(true, Dt)) n++;
                for (float t = 0; t < up; t += Dt) if (h.Taps(false, Dt)) n++;
            }
            return n;
        }

        [Test]
        public void TwoQuickTapsAskOnce_AndDrivingDoesNot()
        {
            Assert.AreEqual(1, Asked((0.1f, 0.15f), (0.1f, 1f)), "tap tap");
            Assert.AreEqual(1, Asked((3f, 0.5f), (0.1f, 0.15f), (0.1f, 1f)), "after driving on");
            Assert.AreEqual(1, Asked((3f, 0.1f), (0.1f, 0.1f), (0.1f, 1f)), "straight from driving on, without a pause");
            Assert.AreEqual(1, Asked((0.1f, 0.15f), (4f, 1f)), "tap, press on to the speed wanted, let go");
            Assert.AreEqual(0, Asked((0.1f, 1f)), "one tap");
            Assert.AreEqual(0, Asked((3f, 0.1f), (2f, 1f)), "a short lift in a bend");
            Assert.AreEqual(0, Asked((0.1f, 0.6f), (0.1f, 1f)), "two slow taps");
            Assert.AreEqual(1, Asked((0.1f, 0.15f), (0.1f, 0.15f), (0.1f, 0.15f), (0.1f, 0.15f), (0.1f, 1f)), "feathering: the second tap only, and the third ends that hold");
        }

        static TestCar At(CarKind k, float kmh, float slope, out SpeedHold hold)
        {
            var ground = Worlds.Road(p => 100f + slope * p.y, 9000f, new Utm33(0, -4400), new Utm33(0, 4400), 3.4f, Surface.Asphalt);
            var car = new TestCar(ground, k);
            hold = new SpeedHold();
            for (int i = 0; i < 60 * 60 && car.S.SpeedKmh < kmh; i++) car.Update(Dt, TestCar.Input(1f));
            Assert.GreaterOrEqual(car.S.SpeedKmh, kmh - 0.1f, $"{k} got to {kmh} km/h");
            var on = hold.Apply(car.S, new CarInput(), true, false, Dt);
            Assert.IsTrue(hold.On); car.Update(Dt, on);
            return car;
        }

        [Test]
        public void EveryCarKeepsItsSpeedOnTheFlatAndOnHills()
        {
            foreach (var k in Garage.Choosable)
                foreach (float slope in new[] { 0f, 0.06f, -0.06f })
                {
                    var car = At(k, 70f, slope, out var hold);
                    float want = hold.Kmh; int gear = car.S.Gear, shifts = 0;
                    for (int i = 0; i < 60 * 25; i++)
                    {
                        car.Update(Dt, hold.Apply(car.S, new CarInput(), false, false, Dt));
                        if (car.S.Gear != gear) { shifts++; gear = car.S.Gear; }
                        if (i > 60 * 5) Assert.That(car.S.SpeedKmh, Is.InRange(want - 4f, want + 4f), $"{k}, slope {slope}, after {i / 60f:0} s, gear {gear}");
                    }
                    Assert.IsTrue(hold.On, $"{k}, slope {slope}");
                    Assert.LessOrEqual(shifts, 5, $"{k}, slope {slope}: the box settles");
                    if (slope == 0f) Assert.Less(car.S.RoadRpm, car.Spec.Upshift * 0.85f, $"{k}: no howling in a low gear (gear {gear})");
                }
        }

        [Test]
        public void TheKeyWithTheGasDownHoldsTheSpeedWhenTheGasIsLetUp()
        {
            var car = At(CarKind.Porsche, 60f, 0f, out var h); h.Off();
            var gas = new CarInput { Throttle = 1f };
            Assert.AreEqual(1f, h.Apply(car.S, gas, true, true, Dt).Throttle); Assert.IsFalse(h.On, "the foot is still on the gas");
            for (int i = 0; i < 60; i++) car.Update(Dt, h.Apply(car.S, gas, false, false, Dt));
            float kmh = car.S.SpeedKmh; h.Apply(car.S, new CarInput(), false, false, Dt);
            Assert.IsTrue(h.On); Assert.AreEqual(kmh, h.Kmh, 0.5f);
            h.Off(); h.Apply(car.S, gas, true, true, Dt); h.Apply(car.S, new CarInput { Brake = 1f }, false, false, Dt); h.Apply(car.S, new CarInput(), false, false, Dt);
            Assert.IsFalse(h.On, "the brake says no");
        }

        /// <summary>1 Jan 2027, Skar in Maridalen: LEARNER took a bend at 50 with 114 km/h held, the hold took that for an obstacle and the car stood there. What the game slows is taken up again; a real hit still ends it.</summary>
        [Test]
        public void WhereTheGameSlowsTheCarTheSpeedStaysHeldAndIsTakenUpAgain()
        {
            void Drive(TestCar car, SpeedHold hold, float cap, float seconds) { for (float t = 0; t < seconds; t += Dt) { car.S.Governor = cap; car.S.GovernorPull = cap > 0f ? 8f : 0f; car.Update(Dt, hold.Apply(car.S, new CarInput(), false, false, Dt)); } }
            foreach (var (what, cap) in new[] { ("a bend at 40 km/h", 11f), ("a red light", 0.01f) })
            {
                var car = At(CarKind.Porsche, 110f, 0f, out var hold); float want = hold.Kmh;
                Drive(car, hold, cap, 12f); Assert.IsTrue(hold.On, what); Assert.AreEqual(want, hold.Kmh, 0.01f); Assert.Less(car.S.Speed, cap + 1.5f, what);
                float most = 0f; for (int i = 0; i < 40; i++) { Drive(car, hold, 0f, 0.5f); most = math.max(most, car.S.SpeedKmh); }
                Assert.IsTrue(hold.On, what + ", over"); Assert.AreEqual(want, car.S.SpeedKmh, 4f, what + ", over"); Assert.Less(most, want + 6f, "not past it");
                Drive(car, hold, cap, 5f); hold.Apply(car.S, new CarInput { Brake = 1f }, false, false, Dt); Assert.IsFalse(hold.On, "the driver's brake ends it there too");
            }
            // Hit something: in the bend, and while it gathers speed after a red light.
            var c = At(CarKind.Porsche, 110f, 0f, out var h); Drive(c, h, 11f, 6f); var hit = c.S; hit.VF = 1f; hit.Governor = 11f;
            for (float t = 0; t < 2f; t += Dt) h.Apply(hit, new CarInput(), false, false, Dt);
            Assert.IsFalse(h.On, "a hit in the bend");
            c = At(CarKind.Porsche, 110f, 0f, out h); Drive(c, h, 0.01f, 10f); hit = c.S; hit.VF = 0f; hit.Governor = 0f;
            for (float t = 0; t < 6f; t += Dt) h.Apply(hit, new CarInput(), false, false, Dt);
            Assert.IsFalse(h.On, "green, and it does not get away");
            // LEARNER's roadside takes the speed in a tight roundabout, nothing is touched: on again after it. The same with something touched, or when the car does not get away: no more.
            foreach (bool guided in new[] { true, false })
            {
                c = At(CarKind.Porsche, 60f, 0f, out h); h.Guided = guided; float held = h.Kmh; c.S.Vel = 0f; CarSim.SyncBodyVelocity(ref c.S); c.S.Speed = 0f;
                Drive(c, h, 0f, 20f); Assert.AreEqual(guided, h.On, $"guided {guided}"); if (guided) Assert.AreEqual(held, c.S.SpeedKmh, 4f);
            }
            c = At(CarKind.Porsche, 60f, 0f, out h); h.Guided = true; hit = c.S; hit.VF = 0f;
            for (float t = 0; t < 6f; t += Dt) h.Apply(hit, new CarInput(), false, false, Dt);
            Assert.IsFalse(h.On, "stuck");
        }

        [Test]
        public void AnyPedalEndsIt_TheKeyTogglesIt()
        {
            foreach (var pedal in new[] { new CarInput { Brake = 1f }, new CarInput { Throttle = 1f }, new CarInput { Handbrake = true } })
            {
                var car = At(CarKind.Porsche, 60f, 0f, out var hold);
                var got = hold.Apply(car.S, pedal, false, false, Dt);
                Assert.IsFalse(hold.On); Assert.AreEqual(pedal.Throttle, got.Throttle); Assert.AreEqual(pedal.Brake, got.Brake); Assert.IsFalse(got.Cruise);
            }
            var c = At(CarKind.Porsche, 60f, 0f, out var h);
            h.Apply(c.S, new CarInput(), true, true, Dt); Assert.IsFalse(h.On, "X again");
            h.Apply(c.S, new CarInput(), true, true, Dt); Assert.IsTrue(h.On, "and again");
            h.Apply(c.S, new CarInput { Steer = 1f }, false, false, Dt); Assert.IsTrue(h.On, "steering does not");
            var slow = c.S; slow.VF = 3f;
            for (float t = 0; t < 3f; t += Dt) h.Apply(slow, new CarInput(), false, false, Dt);
            Assert.IsFalse(h.On, "a car that hit something stops asking for gas");
            h.Apply(slow, new CarInput(), true, false, Dt); Assert.IsFalse(h.On, "nothing is held at walking pace");
        }
    }
}
