using NUnit.Framework;
using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>An animal struck (owner 2026-12-11): the car slows by the animal's mass and takes front damage, never a wreck.</summary>
    public class AnimalHitTests
    {
        const float Moose = 500f, Muskox = 380f, Porsche = 1180f;

        static CarState Moving(float kmh)
        {
            var s = new CarState { Yaw = 0f };
            s.Vel = CarSim.Forward(0f) * (kmh / 3.6f);
            CarSim.SyncBodyVelocity(ref s);
            return s;
        }

        [Test]
        public void AKillCostsAQuarterToTwoFifthsOfTheSpeedForAMooseLessForAMuskox()
        {
            var s = Moving(80f);
            CarSim.ApplyAnimalHit(ref s, Porsche, Moose, true);
            float mooseLoss = 1f - s.SpeedKmh / 80f;
            Assert.That(mooseLoss, Is.InRange(0.25f, 0.4f), "a moose at 80 km/h");
            var m = Moving(80f);
            CarSim.ApplyAnimalHit(ref m, Porsche, Muskox, true);
            float muskoxLoss = 1f - m.SpeedKmh / 80f;
            Assert.Less(muskoxLoss, mooseLoss, "a lighter muskox costs less");
            Assert.Greater(muskoxLoss, 0.15f);
            var heavy = Moving(80f);
            CarSim.ApplyAnimalHit(ref heavy, 2100f, Moose, true);
            Assert.Less(1f - heavy.SpeedKmh / 80f, mooseLoss, "a heavy pickup keeps more of its speed");
        }

        [Test]
        public void ANudgeAtWalkingPaceCostsAlmostNothing()
        {
            var s = Moving(10f);
            CarSim.ApplyAnimalHit(ref s, Porsche, Moose, false);
            Assert.Greater(s.SpeedKmh, 9.4f);
            Assert.Less(s.SpeedKmh, 10f);
        }

        [Test]
        public void FrontDamageGrowsWithSpeedAndMassAndAMooseCanHoleTheRadiator()
        {
            var slow = new CarDamage(); slow.ApplyAnimal(30f / 3.6f, Moose);
            var fast = new CarDamage(); fast.ApplyAnimal(80f / 3.6f, Moose);
            var ox = new CarDamage(); ox.ApplyAnimal(80f / 3.6f, Muskox);
            Assert.Greater(fast.Engine, slow.Engine);
            Assert.Greater(fast.Radiator, ox.Radiator);
            Assert.Greater(fast.Radiator, 0.3f, "a moose at 80 km/h holes the radiator");
            Assert.Greater(fast.LightsL + fast.LightsR, 0.4f, "the headlights");
            Assert.AreEqual(0f, fast.Steering, "a head-on knock, not the steering");
            Assert.Less(slow.Total, 0.1f, "30 km/h: a dent");
            var nudge = new CarDamage(); nudge.ApplyAnimal(10f / 3.6f, Moose);
            Assert.Less(nudge.Total, 0.01f);
        }

        [Test]
        public void AnAnimalNeverWrecksTheCar()
        {
            var d = new CarDamage(); d.ApplyAnimal(160f / 3.6f, Moose);
            Assert.IsFalse(d.Wrecked);
            Assert.LessOrEqual(d.Engine, CarDamage.MaxAnimalEngine);
            Assert.AreEqual(1f, d.Radiator, "but the radiator is gone");
            var worn = new CarDamage { Engine = 0.85f };
            worn.ApplyAnimal(160f / 3.6f, Moose);
            worn.ApplyAnimal(160f / 3.6f, Moose);
            Assert.IsFalse(worn.Wrecked, "not even on a hurt engine");
            Assert.AreEqual(CarDamage.MaxAnimalEngine, worn.Engine, 1e-6f);
            var wall = new CarDamage { Engine = 0.85f };
            wall.Apply(new float3(0f, 0f, -1f), 160f / 3.6f, 1180f);
            Assert.IsTrue(wall.Wrecked, "a wall still can");
        }
    }
}
