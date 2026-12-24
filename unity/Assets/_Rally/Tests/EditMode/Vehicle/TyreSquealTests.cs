using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>The tyres' squeal (owner 2026-12-24: "When braking at high speed there should be screeching sounds"; "Screeching when starting to lose control").</summary>
    public class TyreSquealTests
    {
        const float Dt = 1f / 60f;
        static TestCar At(float kmh, CarKind k = CarKind.Porsche, Surface s = Surface.Asphalt)
        {
            var c = new TestCar(Worlds.Road(_ => 100f, 6000f, new Utm33(0, -2900), new Utm33(0, 2900), 6f, s), k);
            for (int i = 0; i < 60 * 40 && c.S.SpeedKmh < kmh; i++) c.Update(Dt, TestCar.Input(1f));
            return c;
        }

        [Test]
        public void BrakingFromSpeedScreechesUntilTheCarIsSlowOrThePedalIsLetUp()
        {
            var car = At(110f); var brake = TestCar.Input(0f, 1f); bool biting = false;
            float Loud(CarInput i) { biting = TyreSqueal.Biting(biting, i.Brake, car.S.Speed); return TyreSqueal.Braking(biting, i.Handbrake, car.S.TyreLimit, car.S.WheelSlip, car.S.Speed); }
            Assert.Less(Loud(TestCar.Input(1f)), 0.1f, "driving straight on is quiet");
            Assert.Less(Loud(TestCar.Input(0f, 0.3f)), 0.1f, "so is a light foot on the brake");
            for (int i = 0; i < 60 * 12 && car.S.SpeedKmh > 3f; i++)
            {
                car.Update(Dt, brake); float now = Loud(brake);
                if (car.S.SpeedKmh > 40f) Assert.Greater(now, 0.95f, $"all the way down: {car.S.SpeedKmh:0} km/h");
                if (car.S.SpeedKmh < 9f) Assert.Less(now, 0.05f, $"slow: {car.S.SpeedKmh:0} km/h");
            }
            car = At(110f); biting = false; car.Update(Dt, brake); Assert.Greater(Loud(brake), 0.95f);
            Assert.Less(Loud(TestCar.Input(0f)), 0.1f, "the pedal let up");
            car = At(45f); biting = false; car.Update(Dt, brake); Assert.Less(Loud(brake), 0.1f, "braking in a town street does not");
        }

        [Test]
        public void TheTyresSingBeforeTheCarLetsGo_NotInAnEasyBend()
        {
            var easy = At(80f); float loudest = 0f;
            for (int i = 0; i < 60 * 2; i++) { easy.Update(Dt, TestCar.Input(0.3f, 0f, 0.15f)); loudest = math.max(loudest, TyreSqueal.Limit(easy.S.TyreLimit, easy.S.Speed)); }
            Assert.Less(loudest, 0.05f, "an easy bend");
            var hard = At(100f); float sung = -1f, slid = -1f; hard.Mode = SlideMode.Loose;
            for (int i = 0; i < 60 * 3; i++)
            {
                hard.Update(Dt, TestCar.Input(0.6f, 0f, math.saturate(i / 40f)));
                if (sung < 0f && TyreSqueal.Limit(hard.S.TyreLimit, hard.S.Speed) > 0.05f) sung = i;
                if (slid < 0f && TyreSqueal.Braking(false, false, hard.S.TyreLimit, 0f, hard.S.Speed) > 0.2f) slid = i;
            }
            Assert.GreaterOrEqual(sung, 0f, "thrown into a bend they sing");
            if (slid >= 0f) Assert.Less(sung, slid, "before the grip is gone");
        }

        [Test]
        public void TheLoopsAreThereAndCloseWithoutAClick()
        {
            foreach (var f in new[] { "squeal_brake", "squeal_limit" })
            {
                var x = TyreSqueal.Samples(System.IO.File.ReadAllBytes($"Assets/_Rally/Runtime/Vehicle/Resources/Tyres/{f}.bytes"));
                Assert.That(x.Length / (float)TyreSqueal.Rate, Is.InRange(1.5f, 4f), f);
                float step = 0f, rms = 0f; for (int i = 1; i < x.Length; i++) { step = math.max(step, math.abs(x[i] - x[i - 1])); rms += x[i] * x[i]; }
                Assert.LessOrEqual(math.abs(x[0] - x[x.Length - 1]), 0.5f * step, f + ": the seam is a step like the others");
                Assert.That(math.sqrt(rms / x.Length), Is.InRange(0.15f, 0.25f), f);
            }
        }
    }
}
