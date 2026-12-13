using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Tilt steering (owner 2026-12-13): roll per screen orientation, deadzone and full lock, calibration, smoothing, the setting.</summary>
    public class TiltSteerTests
    {
        [Test]
        public void PortraitRollIsTheLeftRightTilt()
        {
            Assert.AreEqual(0f, TiltSteer.RollDeg(60f, 0f, 0f), 1e-3f, "upright-ish, level: no roll");
            Assert.AreEqual(20f, TiltSteer.RollDeg(0f, 20f, 0f), 1e-3f, "flat, right edge down 20°");
            Assert.AreEqual(-20f, TiltSteer.RollDeg(0f, -20f, 0f), 1e-3f, "flat, left edge down");
            Assert.Greater(TiltSteer.RollDeg(50f, 15f, 0f), 5f, "held up at 50°, tipped right: still a right roll");
        }

        [Test]
        public void BothLandscapesAndUpsideDownSteerTheScreensWay()
        {
            // Landscape, top of the phone to the left (angle 90): the screen's right edge is the phone's bottom; lowering it
            // raises the top, beta grows.
            Assert.AreEqual(15f, TiltSteer.RollDeg(15f, -60f, 90f), 1e-3f);
            Assert.AreEqual(-15f, TiltSteer.RollDeg(-15f, -60f, 90f), 1e-3f);
            // The other landscape (angle 270 or window.orientation −90): mirrored.
            Assert.AreEqual(-15f, TiltSteer.RollDeg(15f, 60f, 270f), 1e-3f);
            Assert.AreEqual(-15f, TiltSteer.RollDeg(15f, 60f, -90f), 1e-3f, "window.orientation −90 is 270");
            // Upside-down portrait: gamma's sense flips.
            Assert.AreEqual(-20f, TiltSteer.RollDeg(0f, 20f, 180f), 1e-3f);
        }

        [Test]
        public void LandscapeHeldUprightNearGimbalLockStaysContinuous()
        {
            // Landscape held almost vertical: browsers report gamma near ±90 and beta may jump by 180; the roll must not.
            float a = TiltSteer.RollDeg(10f, -89.5f, 90f), b = TiltSteer.RollDeg(170f, 89.5f, 90f);
            Assert.AreEqual(a, b, 0.2f, "two Euler spellings of nearly the same pose");
        }

        [Test]
        public void DeadzoneThenLinearToFullLock()
        {
            Assert.AreEqual(0f, TiltSteer.Map(0f));
            Assert.AreEqual(0f, TiltSteer.Map(TiltSteer.DeadzoneDeg * 0.9f), "inside the deadzone");
            Assert.AreEqual(0.5f, TiltSteer.Map((TiltSteer.DeadzoneDeg + TiltSteer.FullLockDeg) / 2f), 1e-4f);
            Assert.AreEqual(1f, TiltSteer.Map(TiltSteer.FullLockDeg), 1e-4f);
            Assert.AreEqual(1f, TiltSteer.Map(80f), "clamped");
            Assert.AreEqual(-1f, TiltSteer.Map(-40f), "left");
            Assert.Less(TiltSteer.Map(TiltSteer.DeadzoneDeg + 0.1f), 0.01f, "no jump at the deadzone's edge");
            Assert.AreEqual(0f, TiltSteer.Map(float.NaN), "no reading, no steer");
        }

        [Test]
        public void NeutralIsHowThePhoneIsHeldAtTheStart()
        {
            var t = new TiltSteer();
            Assert.AreEqual(0f, t.Update(12f, 0.016f), "first reading after a re-centre: neutral, straight ahead");
            Assert.AreEqual(12f, t.Neutral);
            float s = 0f;
            for (int i = 0; i < 30; i++) s = t.Update(12f + TiltSteer.FullLockDeg, 0.016f);
            Assert.AreEqual(1f, s, 1e-3f, "full lock right of the held angle");
            for (int i = 0; i < 30; i++) s = t.Update(12f - TiltSteer.FullLockDeg, 0.016f);
            Assert.AreEqual(-1f, s, 1e-3f, "full lock left");
            t.Recentre();
            Assert.AreEqual(0f, t.Update(-5f, 0.016f), "re-centred where it is held now");
            Assert.AreEqual(-5f, t.Neutral);
        }

        [Test]
        public void SmoothingIsShortAndFrameRateIndependent()
        {
            var a = new TiltSteer(); a.Update(0f, 0.016f);
            float one = a.Update(TiltSteer.FullLockDeg, 0.05f);
            var b = new TiltSteer(); b.Update(0f, 0.016f);
            float many = 0f;
            for (int i = 0; i < 5; i++) many = b.Update(TiltSteer.FullLockDeg, 0.01f);
            Assert.AreEqual(one, many, 1e-4f, "five 10 ms steps = one 50 ms step");
            Assert.Greater(one, 0.7f, "most of the way within 50 ms: no lag the driver feels");
            float s = 0f;
            for (int i = 0; i < 20; i++) s = b.Update(TiltSteer.FullLockDeg, 0.016f);
            Assert.AreEqual(1f, s, 1e-3f, "settles within ~0.4 s");
        }

        [Test]
        public void SettingDefaultsToButtonsAndLinkParamIsRead()
        {
            Assert.IsFalse(TiltSteer.Parse(null));
            Assert.IsFalse(TiltSteer.Parse("buttons"));
            Assert.IsTrue(TiltSteer.Parse(TiltSteer.ToStored(true)));
            Assert.AreEqual("TILT", TiltSteer.Name(true));
            Assert.AreEqual(true, TiltSteer.FromQuery("drive=60,10&steer=tilt"));
            Assert.AreEqual(false, TiltSteer.FromQuery("?steer=buttons&t=2026-01-15T12:00"));
            Assert.IsNull(TiltSteer.FromQuery("drive=60,10"));
            Assert.IsNull(TiltSteer.FromQuery("steer=wheel"));
            Assert.IsNull(TiltSteer.FromQuery("oversteer=tilt"));
        }
    }
}
