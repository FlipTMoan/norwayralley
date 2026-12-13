using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Steering-wheel force feedback (owner 2026-12-13): spring by speed, aligning torque that goes light in a slide, texture, jolts, recentre, caps, the setting.</summary>
    public class WheelForceModelTests
    {
        const float Dt = 1f / 60f;

        static WheelForceInput Drive(float speed, float slip = 0f, Surface s = Surface.Asphalt)
            => new WheelForceInput { Driving = true, Speed = speed, FrontSlip = slip, Surface = s };

        /// <summary>Runs the model for <paramref name="seconds"/> on one input; the last output, and the smallest / largest force seen.</summary>
        static WheelForceOutput Run(WheelForceModel m, WheelForceInput i, float seconds, out float min, out float max, WheelForceLevel l = WheelForceLevel.Normal)
        {
            var o = new WheelForceOutput();
            min = float.MaxValue; max = float.MinValue;
            for (float t = 0f; t < seconds; t += Dt)
            {
                o = m.Step(i, l, Dt);
                min = System.Math.Min(min, o.Force); max = System.Math.Max(max, o.Force);
            }
            return o;
        }

        [Test]
        public void TheSpringIsLightWhenParkedAndFirmAtSpeed()
        {
            float slow = Run(new WheelForceModel(), Drive(1f), 2f, out _, out _).Spring;
            float fast = Run(new WheelForceModel(), Drive(30f), 2f, out _, out _).Spring;
            Assert.Less(slow, 0.15f, "rolling at walking pace: light");
            Assert.Greater(fast, 0.4f, "at 108 km/h: firm");
            Assert.LessOrEqual(fast, WheelForceModel.SpringCap(WheelForceLevel.Normal) + 1e-4f, "within the level's cap");
            Assert.Greater(Run(new WheelForceModel(), Drive(30f), 2f, out _, out _, WheelForceLevel.Strong).Spring, fast, "STRONG is firmer");
        }

        [Test]
        public void TheFrontsPullTheWheelBackOutOfABend()
        {
            // A right-hand bend: the front tyres' path lags the wheels, slip negative; the aligning torque turns the wheel left (−).
            float right = Run(new WheelForceModel(), Drive(20f, -0.05f), 1f, out _, out _).Force;
            float left = Run(new WheelForceModel(), Drive(20f, 0.05f), 1f, out _, out _).Force;
            Assert.Less(right, -0.05f);
            Assert.AreEqual(-right, left, 1e-4f, "symmetric");
        }

        [Test]
        public void TheWheelGoesLightWhenTheFrontsSlide()
        {
            float p = WheelForceModel.PeakSlip;
            float small = -Run(new WheelForceModel(), Drive(20f, -0.3f * p), 1f, out _, out _).Force;
            float atPeak = -Run(new WheelForceModel(), Drive(20f, -p), 1f, out _, out _).Force;
            float sliding = -Run(new WheelForceModel(), Drive(20f, -3f * p), 1f, out _, out _).Force;
            Assert.Greater(atPeak, small, "grows up to the tyres' peak");
            Assert.Less(sliding, 0.15f * atPeak, "past it the wheel goes light");
            Assert.AreEqual(1f, WheelForceModel.AlignShape(p, p), 1e-5f);
        }

        [Test]
        public void IceAndLooseGroundAlignLessThanAsphalt()
        {
            float asphalt = -Run(new WheelForceModel(), Drive(20f, -0.06f), 1f, out _, out _).Force;
            float ice = -Run(new WheelForceModel(), Drive(20f, -0.06f, Surface.Ice), 1f, out _, out _).Force;
            Assert.Less(ice, 0.3f * asphalt);
        }

        [Test]
        public void GravelShakesTheWheelAndAsphaltDoesNot()
        {
            Run(new WheelForceModel(), Drive(20f), 2f, out float aMin, out float aMax);
            Assert.AreEqual(0f, aMax - aMin, 1e-5f, "asphalt, straight: no texture");
            var g = new WheelForceModel();
            Run(g, Drive(20f, 0f, Surface.Gravel), 1f, out _, out _);   // settle
            Run(g, Drive(20f, 0f, Surface.Gravel), 1f, out float gMin, out float gMax);
            Run(new WheelForceModel(), Drive(20f, 0f, Surface.Offroad), 1f, out float oMin, out float oMax);
            Assert.Greater(gMax - gMin, 0.02f, "gravel: a small shake");
            Assert.Less(gMax - gMin, 0.2f, "small");
            Assert.Greater(oMax - oMin, gMax - gMin, "off road shakes more than gravel");
        }

        [Test]
        public void AJoltKicksAndDiesAway()
        {
            var m = new WheelForceModel();
            Run(m, Drive(20f), 1f, out _, out _);
            var hit = Drive(20f); hit.Jolt = 1f;
            float kick = m.Step(hit, WheelForceLevel.Normal, Dt).Force;
            Assert.Greater(kick, 0.1f, "kicks the way the knock says (+: right)");
            float after = Run(m, Drive(20f), 0.3f, out _, out _).Force;
            Assert.Less(System.Math.Abs(after), 0.1f * kick, "gone within 0.3 s");
        }

        [Test]
        public void StoppedOrNotDrivingRecentresWithoutPulling()
        {
            var m = new WheelForceModel();
            Run(m, Drive(25f, -0.08f), 1f, out _, out _);
            var countdown = Drive(25f, -0.08f); countdown.Driving = false;
            var o = Run(m, countdown, 1.5f, out _, out _);
            Assert.AreEqual(0f, o.Force, 1e-3f, "no pull on the start screen, in the countdown or after a reset");
            Assert.AreEqual(WheelForceModel.SafeSpring, o.Spring, 0.01f, "a moderate spring brings the wheel back to straight");
            o = Run(new WheelForceModel(), Drive(0f, 0.2f), 1.5f, out _, out _);
            Assert.AreEqual(0f, o.Force, 1e-3f, "stopped: no pull");
            Assert.AreEqual(WheelForceModel.SafeSpring, o.Spring, 0.01f, "stopped: recentred");
        }

        [Test]
        public void AirborneTheWheelGoesLight()
        {
            var air = Drive(25f, -0.08f, Surface.Offroad); air.Airborne = true;
            var o = Run(new WheelForceModel(), air, 1f, out float min, out float max);
            Assert.AreEqual(0f, o.Force, 1e-3f);
            Assert.Less(o.Spring, 0.1f);
        }

        [Test]
        public void NothingExceedsTheLevelsCap()
        {
            foreach (WheelForceLevel l in new[] { WheelForceLevel.Light, WheelForceLevel.Normal, WheelForceLevel.Strong })
            {
                var m = new WheelForceModel();
                for (int k = 0; k < 600; k++)
                {
                    var i = Drive(40f, k % 2 == 0 ? -WheelForceModel.PeakSlip * 1.6f : WheelForceModel.PeakSlip * 1.6f, Surface.Offroad);
                    i.Jolt = k % 7 == 0 ? (k % 14 == 0 ? 5f : -5f) : 0f;
                    var o = m.Step(i, l, Dt);
                    Assert.LessOrEqual(System.Math.Abs(o.Force), WheelForceModel.ForceCap(l) + 1e-5f, l.ToString());
                    Assert.LessOrEqual(o.Spring, 0.6f + 1e-5f);
                }
                Assert.LessOrEqual(WheelForceModel.ForceCap(l), 0.6f, "never more than 60 % of the wheel");
            }
        }

        [Test]
        public void OffSendsNothing()
        {
            var o = Run(new WheelForceModel(), Drive(30f, -0.08f, Surface.Gravel), 1f, out float min, out float max, WheelForceLevel.Off);
            Assert.AreEqual(0f, o.Spring);
            Assert.AreEqual(0f, min); Assert.AreEqual(0f, max);
        }

        [Test]
        public void TheSettingIsStoredAndSteps()
        {
            Assert.AreEqual(WheelForceLevel.Normal, WheelForceModel.Parse(null), "default NORMAL");
            Assert.AreEqual(WheelForceLevel.Normal, WheelForceModel.Parse("bogus"));
            foreach (WheelForceLevel l in new[] { WheelForceLevel.Off, WheelForceLevel.Light, WheelForceLevel.Normal, WheelForceLevel.Strong })
                Assert.AreEqual(l, WheelForceModel.Parse(WheelForceModel.ToStored(l)));
            Assert.AreEqual(WheelForceLevel.Light, WheelForceModel.Next(WheelForceLevel.Off, 1));
            Assert.AreEqual(WheelForceLevel.Strong, WheelForceModel.Next(WheelForceLevel.Off, -1));
            Assert.AreEqual(WheelForceLevel.Off, WheelForceModel.Next(WheelForceLevel.Strong, 1));
            Assert.AreEqual("NORMAL", WheelForceModel.Name(WheelForceLevel.Normal));
        }
    }
}
