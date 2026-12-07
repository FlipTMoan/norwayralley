using System.Collections.Generic;
using NUnit.Framework;
using Rally.Vehicle;

namespace Rally.Tests.Edit.Vehicle
{
    /// <summary>Port of legacy-js/tests/wheel.test.mjs: a Logitech G923 as Chrome reports it without a standard mapping.</summary>
    public class WheelInputTests
    {
        const string Id = "Logitech G923 Racing Wheel for PlayStation and PC (Vendor: 046d Product: c266)";
        readonly Dictionary<string, string> store = new Dictionary<string, string>();
        [SetUp] public void ClearStore() => store.Clear();
        WheelInput New() => new WheelInput(k => store.TryGetValue(k, out var v) ? v : null, (k, v) => store[k] = v);

        // Windows/Chrome order: 0 wheel, 1 clutch, 2 gas, 5 brake; pedals rest at +1, floored at -1, read 0 until touched.
        static WheelInput.Output G923(WheelInput w, float wheel = 0f, float gas = 0f, float brake = 0f, params int[] down)
        {
            var axes = new float[] { wheel, 0f, gas, 0f, 0f, brake, 0f, 0f, 0f, 0f };
            var buttons = new float[24];
            foreach (int b in down) buttons[b] = 1f;
            return w.Update(Id, axes, axes.Length, buttons, buttons.Length);
        }

        static WheelInput.Output Learn(WheelInput w)
        {
            StringAssert.Contains("GAS", G923(w).Prompt);
            G923(w, gas: 1f);
            StringAssert.Contains("release the GAS", G923(w, gas: -1f).Prompt);
            StringAssert.Contains("BRAKE", G923(w, gas: 1f).Prompt);
            G923(w, gas: 1f, brake: 1f);
            return G923(w, gas: 1f, brake: -1f);
        }

        [Test]
        public void PedalsAreLearntOnceAndRememberedPerDevice()
        {
            StringAssert.Contains("learnt", Learn(New()).Prompt);
            Assert.IsTrue(store.ContainsKey(WheelInput.StoragePrefix + Id));
            var w = New();
            var o = G923(w, gas: 0f, brake: 1f);
            Assert.AreEqual("", o.Prompt);
            Assert.AreEqual(2, w.Learnt.throttle.axis); Assert.AreEqual(-1, w.Learnt.throttle.dir);
            Assert.AreEqual(5, w.Learnt.brake.axis); Assert.AreEqual(-1, w.Learnt.brake.dir);
            Assert.AreEqual(0f, o.Throttle, "an untouched pedal reading 0 is released, not half pressed");
            Assert.AreEqual(1f, G923(w, gas: -1f, brake: 1f).Throttle);
            Assert.AreEqual(0.25f, G923(w, gas: 0.5f, brake: 1f).Throttle, 1e-6f);
            Assert.AreEqual(1f, G923(w, gas: 1f, brake: -1f).Brake);
        }

        [Test]
        public void TheJsGamesCalibrationIsRead()
        {
            store[WheelInput.StoragePrefix + Id] = "{\"throttle\":{\"axis\":2,\"dir\":-1},\"brake\":{\"axis\":5,\"dir\":-1}}";
            var w = New();
            Assert.AreEqual("", G923(w, gas: -1f, brake: 1f).Prompt);
            Assert.AreEqual(1f, G923(w, gas: -1f, brake: 1f).Throttle);
        }

        [Test]
        public void NoPedalInputWhileLearningAndALightTouchIsNotAFlooredGas()
        {
            var w = New();
            G923(w);
            G923(w, gas: 0.9f);
            var o = G923(w, gas: 0.4f);
            Assert.AreEqual(0f, o.Throttle);
            StringAssert.Contains("press the GAS", o.Prompt);
            Assert.IsNull(w.Learnt);
        }

        [Test]
        public void SteeringPaddlesAndButtons()
        {
            Learn(New());
            var w = New();
            Assert.AreEqual(0.5f, G923(w, wheel: 0.2f).Steer, 1e-6f);
            Assert.AreEqual(-1f, G923(w, wheel: -0.9f).Steer);
            Assert.IsTrue(G923(w, down: 4).ShiftUp);
            Assert.IsFalse(G923(w, down: 4).ShiftUp, "one shift per pull");
            Assert.IsTrue(G923(w, down: 5).ShiftDown);
            Assert.IsTrue(G923(w, down: 0).Handbrake);
            Assert.IsTrue(G923(w, down: 3).Jump);
            Assert.IsFalse(G923(w, down: 3).Jump);
        }

        [Test]
        public void OtherAxisOrdersAreLearntTheSameWayAndPRelearns()
        {
            var w = New();
            WheelInput.Output Pad(float gas, float brake)
            {
                var axes = new[] { 0f, -1f, gas, brake, 0f, 0f };
                return w.Update("G923 linux", axes, axes.Length, new float[20], 20);
            }
            Pad(-1f, -1f); Pad(1f, -1f); Pad(-1f, -1f); Pad(-1f, 1f);
            Assert.AreEqual(2, w.Learnt.throttle.axis); Assert.AreEqual(1, w.Learnt.throttle.dir);
            Assert.AreEqual(3, w.Learnt.brake.axis);
            Assert.AreEqual(0.5f, Pad(0f, -1f).Throttle, 1e-6f);
            w.Relearn();
            StringAssert.Contains("GAS", Pad(-1f, -1f).Prompt);
        }
    }
}
