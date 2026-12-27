using NUnit.Framework;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Vehicle
{
    /// <summary>A car that is moved, not driven (GPS tracking mode): what shows and sounds follows from the way it moves.</summary>
    public class CarMoveTests
    {
        /// <summary>A road up a 6 % hill, sea past x = 500.</summary>
        sealed class Hill : IGround
        {
            public float HeightAt(float2 xz) => xz.x > 500 ? -20f : 10f + 0.06f * xz.y;
            public Surface SurfaceAt(float2 xz) => xz.x > 500 ? Surface.Offroad : Surface.Asphalt;
            public WaterSample WaterAt(float2 xz) => xz.x > 500 ? new WaterSample(20f, 0f) : WaterSample.Dry;
            public bool IsLoaded(float2 xz) => true;
        }

        static CarState Car(out CarSpec spec) { spec = CarSpec.For(CarKind.Porsche); return CarState.Create(spec, 1); }

        [Test]
        public void ItStandsOnTheRoadAndItsWheelsTurnByTheSpeed()
        {
            var s = Car(out var spec); var g = new Hill();
            float z = 0, spin = s.WheelSpin; CarInput input = default;
            for (int i = 0; i < 120; i++)
            {
                z += 20f / 60f;
                input = CarMove.Step(ref s, spec, g, new CarTrack { XZ = new float2(0, z), Speed = 20f, Level = 10f + 0.06f * z, OnRoad = true }, 1 / 60f);
            }
            Assert.AreEqual(10f + 0.06f * z, s.Pos.y, 0.1f);
            Assert.AreEqual(-math.atan(0.06f), s.Pitch, 0.02f, "nose up the hill");
            Assert.AreEqual(40f, (s.WheelSpin - spin) * spec.WheelRadius, 1f, "rolled as far as it went");
            Assert.AreEqual(72f, s.SpeedKmh, 0.1f); Assert.Greater(s.Gear, 2); Assert.AreEqual(0f, input.Brake);
            Assert.AreEqual(0f, s.SteerAngle, 1e-3f); Assert.IsTrue(s.OnRoad);
            Assert.AreEqual(0f, s.Damage.Total);
        }

        [Test]
        public void ItSteersIntoABendAndBrakesForAStop()
        {
            var s = Car(out var spec); var g = new Hill(); float yaw = 0; CarInput input = default;
            for (int i = 0; i < 90; i++) { yaw += 10f / 50f / 60f; CarMove.Step(ref s, spec, g, new CarTrack { Yaw = yaw, Speed = 10f, Level = float.NaN }, 1 / 60f); }
            Assert.AreEqual(math.atan(spec.Wheelbase / 50f), s.SteerAngle, 0.005f, "a right-hand bend of 50 m");
            for (float v = 10f; v > 0; v -= 3f / 60f) input = CarMove.Step(ref s, spec, g, new CarTrack { Yaw = yaw, Speed = v, Level = float.NaN }, 1 / 60f);
            Assert.Greater(input.Brake, 0.1f, "the brake lamps");
            for (int i = 0; i < 60; i++) input = CarMove.Step(ref s, spec, g, new CarTrack { Yaw = yaw, Speed = 0f, Level = float.NaN }, 1 / 60f);
            Assert.AreEqual(1, s.Gear); Assert.AreEqual(spec.Idle, s.Rpm, 60f); Assert.Less(s.Throttle, 0.1f);
        }

        [Test]
        public void OnTheWaterItStandsLevelOnTheFerry()
        {
            var s = Car(out var spec);
            CarMove.Step(ref s, spec, new Hill(), new CarTrack { XZ = new float2(600, 0), Speed = 7f, Level = float.NaN }, 1 / 60f);
            Assert.AreEqual(0f, s.Pos.y); Assert.AreEqual(0f, s.WaterDepth); Assert.AreEqual(0f, s.Pitch);
        }
    }
}
