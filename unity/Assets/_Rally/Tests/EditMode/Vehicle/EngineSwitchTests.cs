using NUnit.Framework;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>The drift button is the ignition while the car stands (owner 2026-12-25).</summary>
    public class EngineSwitchTests
    {
        const float Dt = 1f / 60f;

        static CarInput Run(ref EngineSwitch e, float seconds, float speed = 0f, bool handbrake = false, float gas = 0f, float brake = 0f, bool frozen = false)
        {
            CarInput i = default;
            for (float t = 0; t < seconds; t += Dt) { i = new CarInput { Handbrake = handbrake, Throttle = gas, Brake = brake }; e.Step(ref i, speed, frozen, Dt); }
            return i;
        }

        [Test]
        public void StandingThePressStopsItAndTheNextStartsIt()
        {
            var e = new EngineSwitch();
            Run(ref e, 1f); Assert.IsTrue(e.IsIgnition, "the button is the ignition"); Assert.IsFalse(e.Off);
            Run(ref e, 0.3f, handbrake: true); Assert.IsTrue(e.Off, "held, it does not flip back");
            var i = Run(ref e, 1f, brake: 1f);
            Assert.IsTrue(e.Off); Assert.IsTrue(i.Handbrake, "held on a slope"); Assert.AreEqual(0f, i.Brake, "no reversing with the engine off");
            Run(ref e, 0.2f, handbrake: true); Assert.IsFalse(e.Off, "the second press starts it");
        }

        [Test]
        public void TheGasStartsIt()
        {
            var e = new EngineSwitch { Off = true };
            var i = Run(ref e, 0.1f, gas: 1f);
            Assert.IsFalse(e.Off); Assert.AreEqual(1f, i.Throttle); Assert.IsFalse(i.Handbrake);
        }

        [Test]
        public void DrivingItIsTheHandbrake()
        {
            var e = new EngineSwitch();
            var i = Run(ref e, 1f, speed: 20f, handbrake: true);
            Assert.IsFalse(e.Off); Assert.IsTrue(i.Handbrake); Assert.IsFalse(e.IsIgnition);
            Run(ref e, 2f, speed: 0f, handbrake: true); Assert.IsFalse(e.Off, "a slide to a stop with the button still down stops nothing");
        }

        [Test]
        public void TheCountdownAndANewStartNeverStopIt()
        {
            var e = new EngineSwitch();
            Run(ref e, 3f, handbrake: true, frozen: true); Run(ref e, 1f, handbrake: true); Assert.IsFalse(e.Off, "held through the countdown for a quick start");
            Run(ref e, 1f); Run(ref e, 0.1f, handbrake: true); Assert.IsTrue(e.Off);
            e.Reset(); Assert.IsFalse(e.Off); Assert.IsFalse(e.IsIgnition);
        }
    }
}
