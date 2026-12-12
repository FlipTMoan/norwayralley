using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The analogue speedometer (owner 2026-12-12): scale per car, sweep, needle easing, the SETTINGS choice.</summary>
    public class SpeedDialTests
    {
        [Test]
        public void ScaleEndsAtTheNext20AboveTheCarsTopSpeed()
        {
            Assert.AreEqual(240, SpeedDial.ScaleMax(225f), "rally car: the classic 0-240");
            Assert.AreEqual(280, SpeedDial.ScaleMax(260f));
            Assert.AreEqual(140, SpeedDial.ScaleMax(125f), "tractor-slow car");
            Assert.AreEqual(120, SpeedDial.ScaleMax(60f), "never shorter than 120");
            Assert.AreEqual(300, SpeedDial.ScaleMax(400f), "never longer than 300");
            Assert.AreEqual(240, SpeedDial.ScaleMax(0f), "unknown car");
        }

        [Test]
        public void NumbersStayReadable()
        {
            Assert.AreEqual(20, SpeedDial.LabelStep(240, false));
            Assert.AreEqual(40, SpeedDial.LabelStep(280, false), "past 240 every 40");
            Assert.AreEqual(40, SpeedDial.LabelStep(240, true), "the small touch dial every 40");
            Assert.AreEqual(5, SpeedDial.MinorStep(140));
            Assert.AreEqual(10, SpeedDial.MinorStep(240));
        }

        [Test]
        public void SweepRunsFromLowerLeftToLowerRight()
        {
            Assert.AreEqual(-135f, SpeedDial.AngleDeg(0f, 240), 1e-4f);
            Assert.AreEqual(0f, SpeedDial.AngleDeg(120f, 240), 1e-4f, "half the scale points straight up");
            Assert.AreEqual(135f, SpeedDial.AngleDeg(240f, 240), 1e-4f);
            Assert.AreEqual(-135f, SpeedDial.AngleDeg(-20f, 240), 1e-4f, "reversing rests on the stop");
            Assert.Less(SpeedDial.AngleDeg(999f, 240), 141f, "over the scale: just past the end");
        }

        [Test]
        public void NeedleEasesSmoothlyAndIndependentOfFrameRate()
        {
            float a = SpeedDial.Ease(0f, 100f, 0.1f);
            Assert.Greater(a, 50f); Assert.Less(a, 100f);
            float b = 0f;
            for (int i = 0; i < 10; i++) b = SpeedDial.Ease(b, 100f, 0.01f);
            Assert.AreEqual(a, b, 0.01f, "ten small steps = one large step");
            Assert.AreEqual(100f, SpeedDial.Ease(float.NaN, 100f, 0.016f), "first frame snaps");
            Assert.AreEqual(100f, SpeedDial.Ease(0f, 100f, 2f), 0.01f, "settles");
        }

        [Test]
        public void SettingDefaultsToTheDial()
        {
            Assert.IsTrue(SpeedDial.ParseDial(null));
            Assert.IsTrue(SpeedDial.ParseDial("dial"));
            Assert.IsFalse(SpeedDial.ParseDial("digital"));
            Assert.AreEqual("digital", SpeedDial.ToStored(false));
            Assert.IsTrue(SpeedDial.ParseDial(SpeedDial.ToStored(true)));
        }
    }
}
