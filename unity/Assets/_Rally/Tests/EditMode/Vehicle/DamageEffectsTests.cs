using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// Damage you can feel (2026-12-02): flat tyres from hard hits and rocks off the road (pull, speed cap, sunk wheel), and a
    /// damaged engine that misfires.
    /// </summary>
    public class DamageEffectsTests
    {
        const float Car = 1200f, Kmh = 1f / 3.6f;

        [Test]
        public void HardHitsBurstTheTyreOnTheSideThatTookThem()
        {
            var soft = new CarDamage(); soft.Apply(new float3(1f, 0f, 0f), 20f * Kmh, Car);
            Assert.AreEqual(0, soft.Flats, "a nudge at 20 km/h");
            var side = new CarDamage(); side.Apply(new float3(1f, 0f, 0f), 50f * Kmh, Car);   // obstacle on the left
            Assert.IsTrue(side.Flat(0)); Assert.AreEqual(1, side.FlatCount);
            var hard = new CarDamage(); hard.Apply(new float3(-1f, 0f, 0f), 75f * Kmh, Car);  // on the right, harder
            Assert.IsTrue(hard.Flat(1) && hard.Flat(3)); Assert.AreEqual(2, hard.FlatCount);
            var front = new CarDamage(); front.Apply(new float3(0.3f, 0f, -1f), 70f * Kmh, Car);
            Assert.IsTrue(front.Flat(0) && !front.Flat(1), "front hit leaning left: front left tyre");
            hard.Repair();
            Assert.AreEqual(0, hard.Flats, "the service park fits new tyres");
        }

        [Test]
        public void RocksOffTheRoadPunctureAboutOnceEveryFourKm()
        {
            var dice = new RallyRandom(11);
            int punctured = 0, runs = 2000;
            for (int r = 0; r < runs; r++)
            {
                var d = new CarDamage();
                for (int m = 0; m < 1000; m += 5) d.WearOffroad(5f, CarDamage.WearReferenceSpeed, ref dice);
                if (d.Flats != 0) punctured++;
            }
            float expected = 1f - math.exp(-CarDamage.PuncturesPerKm);
            Assert.AreEqual(expected, punctured / (float)runs, 0.04f, "share of 1 km runs with a puncture");
        }

        [Test]
        public void AFlatTyrePullsCapsTheSpeedAndSinksTheWheel()
        {
            var healthy = new TestCar(Worlds.FlatRoad(Surface.Asphalt, 40f), CarKind.Porsche, setRoute: false);
            var flat = new TestCar(Worlds.FlatRoad(Surface.Asphalt, 40f), CarKind.Porsche, setRoute: false);
            healthy.Reset(0f, -1400f, 0f); flat.Reset(0f, -1400f, 0f);
            flat.S.Damage.Puncture(1);   // front right
            float top = 0f;
            for (int i = 0; i < 60 * 30; i++)
            {
                healthy.Update(1f / 60f, TestCar.Input(1f)); flat.Update(1f / 60f, TestCar.Input(1f));
                top = math.max(top, flat.S.SpeedKmh);
            }
            Assert.LessOrEqual(top, CarSim.FlatMaxSpeed1 * 3.6f + 2f, "on the rim");
            Assert.Greater(healthy.S.SpeedKmh, top + 30f);
            Assert.Greater(CarSim.FlatPull(flat.S.Damage), 0f, "pulls right, towards the flat");
            Assert.Greater(flat.S.Yaw, healthy.S.Yaw + 0.05f, "with the wheel held straight the car turns towards the flat side");
            Assert.Less(flat.S.WheelY[1], flat.S.WheelY[0] - 0.03f, "the flat wheel sits lower in the arch");
            var onRoad = flat.S; onRoad.OnRoad = true;   // it has pulled itself off the 40 m road by now
            StringAssert.StartsWith("FLAT TYRE - MAX 90 KM/H", CarSim.SlowReason(onRoad, flat.Spec));
            flat.S.Damage.Puncture(2);
            Assert.AreEqual(CarSim.FlatMaxSpeed2, CarSim.FlatSpeedCap(flat.S.Damage));
        }

        [Test]
        public void ADamagedEngineMisfiresUnderThrottleAHealthyOneNever()
        {
            var spec = CarSpec.For(default);
            int Misfires(float engine)
            {
                var s = CarState.Create(spec, 3); s.Damage.Engine = engine;
                int n = 0; bool was = false;
                for (int i = 0; i < 60 * 20; i++)
                {
                    CarSim.UpdateDrivetrain(ref s, spec, new CarInput { Throttle = 1f }, 1f / 60f);
                    if (s.Misfire > 0f && !was) n++;
                    was = s.Misfire > 0f;
                }
                return n;
            }
            Assert.AreEqual(0, Misfires(0f)); Assert.AreEqual(0, Misfires(CarSim.MisfireFrom - 0.01f));
            int bad = Misfires(0.6f);
            Assert.That(bad, Is.InRange(15, 60), "about 1.8 a second over 20 s");
            var s2 = new CarState { OnRoad = true, SurfaceKind = Surface.Asphalt }; s2.Damage.Engine = 0.6f;
            StringAssert.Contains("MISFIRING", CarSim.SlowReason(s2, spec));
        }
    }
}
