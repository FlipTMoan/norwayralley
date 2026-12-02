using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>
    /// A car left standing with no input on a slope its tyres hold stays where it is (CarSim.StandSpeed). It used to creep
    /// down the hill at a steady 0.1–0.3 m/s, along the road and sideways across a hillside: the ground seemed to slide under it.
    /// </summary>
    public class StandingTests
    {
        static float Drift(TestCar car, float seconds = 20f)
        {
            var p0 = car.S.Pos.xz;
            var none = TestCar.Input(0f);
            for (int i = 0; i < 60 * seconds; i++) car.Update(1f / 60f, none);
            return math.distance(p0, car.S.Pos.xz);
        }

        [Test]
        public void StandingOnAnUphillAndADownhillRoadTheCarDoesNotRoll()
        {
            foreach (var yaw in new[] { 0f, math.PI })
            {
                var car = new TestCar(Worlds.Road(Worlds.Sloped(1200f, 0.08f), 1200f, new Utm33(0, -500), new Utm33(0, 500), 3.4f, Surface.Asphalt));
                car.Reset(0f, 0f, yaw);
                float d = Drift(car);
                Assert.Less(d, 0.15f, $"8 % road, yaw {yaw:F2}: moved {d:F2} m in 20 s");
            }
        }

        [Test]
        public void StandingAcrossAHillsideTheCarDoesNotSlideSideways()
        {
            var car = new TestCar(Worlds.Road(xz => 100f + 0.15f * xz.x, 1200f, new Utm33(-300, -500), new Utm33(-300, 500), 3.4f, Surface.Gravel), CarKind.Porsche, setRoute: false);
            car.Reset(80f, 0f, 0f);   // facing north, the 15 % slope falls to the west: across the car
            float d = Drift(car);
            Assert.IsFalse(car.S.OnRoad);
            Assert.Less(d, 0.15f, $"15 % side slope: moved {d:F2} m in 20 s");
        }

        [Test]
        public void TheCarStillDrivesOffFromStandingUphill()
        {
            var car = new TestCar(Worlds.Road(Worlds.Sloped(1200f, 0.08f), 1200f, new Utm33(0, -500), new Utm33(0, 500), 3.4f, Surface.Asphalt));
            car.Reset(0f, 0f, 0f);
            Drift(car, 2f);
            float z0 = car.S.Pos.z;
            for (int i = 0; i < 60 * 3; i++) car.Update(1f / 60f, TestCar.Input(1f));
            Assert.Greater(car.S.Pos.z - z0, 10f, "drives off up the hill");
        }
    }
}
