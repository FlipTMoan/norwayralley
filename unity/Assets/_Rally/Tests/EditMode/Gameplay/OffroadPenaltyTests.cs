using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>Off-road driving (2026-12-02): penalty seconds per km, wear on suspension and body, and the "why slow" reason.</summary>
    public class OffroadPenaltyTests
    {
        static GameFlow Racing() { var g = new GameFlow(); g.WorldReady(); g.StartEngine(); g.Update(3f); return g; }

        [Test]
        public void AKmOffTheRoadAddsTenSecondsCountedPerMetre()
        {
            var g = Racing();
            for (int i = 0; i < 100; i++) g.AddOffroad(10f);
            Assert.AreEqual(1000f, g.OffroadMetres, 1e-3f);
            Assert.AreEqual(GameFlow.OffroadSecondsPerKm, g.PenaltyTime, 1e-3f);
            g.AddOffroad(150f);
            Assert.AreEqual(GameFlow.OffroadSecondsPerKm * 1.15f, g.PenaltyTime, 1e-3f);
        }

        [Test]
        public void OffRoadCountsOnlyWhileRacingAStageAndRestartClearsIt()
        {
            var g = new GameFlow(); g.WorldReady();
            g.AddOffroad(500f);
            Assert.AreEqual(0f, g.PenaltyTime, "not before the start");
            g.StartEngine(); g.AddOffroad(500f);
            Assert.AreEqual(0f, g.PenaltyTime, "not in the countdown");
            g.Update(3f); g.AddOffroad(500f);
            Assert.AreEqual(5f, g.PenaltyTime, 1e-4f);
            g.Restart();
            Assert.AreEqual(0f, g.OffroadMetres); Assert.AreEqual(0f, g.PenaltyTime);
            var free = Racing(); free.FreeDrive = true; free.AddOffroad(1000f);
            Assert.AreEqual(0f, free.PenaltyTime, "free drive has no clock to charge");
        }

        [Test]
        public void WearHitsSuspensionAndBodyMoreAtSpeedButNeverTheEngine()
        {
            var dice = new RallyRandom(7);
            var slow = new CarDamage(); slow.WearOffroad(1000f, CarDamage.WearReferenceSpeed, ref dice);
            Assert.AreEqual(CarDamage.WearSuspensionPerKm, slow.SuspensionAverage, 1e-5f);
            Assert.AreEqual(CarDamage.WearBodyPerKm, slow.Body, 1e-5f);
            var fast = new CarDamage(); fast.WearOffroad(1000f, CarDamage.WearReferenceSpeed * 2f, ref dice);
            Assert.Greater(fast.SuspensionAverage, slow.SuspensionAverage);
            var long_ = new CarDamage();
            for (int i = 0; i < 1000; i++) long_.WearOffroad(1000f, 40f, ref dice);
            Assert.AreEqual(0f, long_.Engine); Assert.IsFalse(long_.Wrecked);
            Assert.AreEqual(1f, long_.SuspensionAverage, 1e-5f);
            Assert.LessOrEqual(long_.Total, 0.51f, "wear alone costs at most the suspension and body share of health, plus flat tyres");
        }

        [Test]
        public void TheSimWearsTheCarOnlyOffTheRoad()
        {
            var spec = CarSpec.For(default);
            var s = new CarState { Grounded = true, Speed = 15f, OnRoad = false };
            CarSim.UpdateDrivetrain(ref s, spec, new CarInput(), 1f);
            Assert.Greater(s.Damage.SuspensionAverage, 0f);
            var on = new CarState { Grounded = true, Speed = 15f, OnRoad = true };
            CarSim.UpdateDrivetrain(ref on, spec, new CarInput(), 1f);
            Assert.AreEqual(0f, on.Damage.SuspensionAverage);
        }

        [Test]
        public void SlowReasonNamesWhatHoldsTheCarBack()
        {
            var spec = CarSpec.For(default);
            var s = new CarState { OnRoad = true, SurfaceKind = Surface.Asphalt, Speed = 20f };
            Assert.AreEqual("", CarSim.SlowReason(s, spec));
            s.OnRoad = false;
            StringAssert.StartsWith("OFF ROAD - MAX", CarSim.SlowReason(s, spec));
            s.OnRoad = true; s.Damage.Engine = 0.5f; s.Damage.Radiator = 0.3f;
            StringAssert.StartsWith("ENGINE DAMAGED - POWER -30%", CarSim.SlowReason(s, spec));
            StringAssert.EndsWith("OVERHEATING", CarSim.SlowReason(s, spec));
            s.Damage = default; s.SurfaceKind = Surface.Gravel; s.Speed = 119f / 3.6f;
            StringAssert.StartsWith("GRAVEL - MAX 120", CarSim.SlowReason(s, spec));
            s.Damage.Wrecked = true;
            Assert.AreEqual("ENGINE DEAD", CarSim.SlowReason(s, spec));
        }
    }
}
