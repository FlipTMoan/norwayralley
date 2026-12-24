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
        static float Of(TestCar c, CarInput i, bool bare = true) => TyreSqueal.Level(i.Brake, i.Handbrake, c.S.TyreLimit, c.S.WheelSlip, c.S.Speed, bare, c.S.Grounded);

        static TestCar At(float kmh, CarKind k = CarKind.Porsche, Surface s = Surface.Asphalt)
        {
            var c = new TestCar(Worlds.Road(_ => 100f, 6000f, new Utm33(0, -2900), new Utm33(0, 2900), 6f, s), k);
            for (int i = 0; i < 60 * 40 && c.S.SpeedKmh < kmh; i++) c.Update(Dt, TestCar.Input(1f));
            return c;
        }

        [Test]
        public void HardBrakingFromSpeedScreechesUntilTheCarIsSlow()
        {
            var car = At(110f); var brake = TestCar.Input(0f, 1f);
            Assert.Less(Of(car, TestCar.Input(1f)), 0.1f, "driving straight on is quiet");
            Assert.Less(Of(car, TestCar.Input(0f, 0.3f)), 0.1f, "so is a light foot on the brake");
            car.Update(Dt, brake); Assert.Greater(Of(car, brake), 0.9f, "110 km/h");
            float last = 1f;
            for (int i = 0; i < 60 * 12 && car.S.SpeedKmh > 5f; i++)
            {
                car.Update(Dt, brake); float now = Of(car, brake);
                if (car.S.SpeedKmh > 95f) Assert.Greater(now, 0.8f, $"{car.S.SpeedKmh:0} km/h");
                Assert.LessOrEqual(now, last + 0.12f, "it dies away, it does not come and go"); last = now;
            }
            Assert.Less(last, 0.05f, "quiet before it stands");
            Assert.AreEqual(0f, Of(car, brake, false), "never on gravel, snow or ice");
        }

        [Test]
        public void TheTyresSingBeforeTheCarLetsGo_NotInAnEasyBend()
        {
            var easy = At(80f); float loudest = 0f;
            for (int i = 0; i < 60 * 2; i++) { var inp = TestCar.Input(0.3f, 0f, 0.15f); easy.Update(Dt, inp); loudest = math.max(loudest, Of(easy, inp)); }
            Assert.Less(loudest, 0.05f, "an easy bend");
            var hard = At(100f); float sung = -1f, slid = -1f;
            for (int i = 0; i < 60 * 3; i++)
            {
                var inp = TestCar.Input(0.6f, 0f, math.saturate(i / 40f)); hard.Mode = SlideMode.Loose; hard.Update(Dt, inp);
                if (sung < 0f && Of(hard, inp) > 0.1f) sung = i;
                if (slid < 0f && hard.S.TyreLimit > 1.3f) slid = i;
            }
            Assert.GreaterOrEqual(sung, 0f, "thrown into a bend they sing");
            if (slid >= 0f) Assert.Less(sung, slid, "before the grip is gone");
        }

        [Test]
        public void TheLoopHasNoClickWhereItCloses()
        {
            var noise = new float[4410]; var r = new RallyRandom(3); for (int i = 0; i < noise.Length; i++) noise[i] = r.NextFloat() * 0.6f - 0.3f;
            var x = TyreSqueal.Loop(22050, noise);
            float step = 0f, rms = 0f; for (int i = 1; i < x.Length; i++) { step = math.max(step, math.abs(x[i] - x[i - 1])); rms += x[i] * x[i]; }
            Assert.LessOrEqual(math.abs(x[0] - x[x.Length - 1]), step, "the seam is a step like the others");
            Assert.That(math.sqrt(rms / x.Length), Is.InRange(0.15f, 0.6f));
        }
    }
}
