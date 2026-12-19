using NUnit.Framework;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>When a picture of the drive is kept for the next start screen (owner 2026-12-19, GameController.LastView.cs).</summary>
    public class LastViewRuleTests
    {
        const float Dt = 0.1f;

        /// <summary>Drive <paramref name="seconds"/> in good conditions; the times (s of driving) a picture was taken.</summary>
        static System.Collections.Generic.List<float> Drive(LastViewRule r, float seconds, bool grounded = true, float kmh = 80f, bool tube = false, bool cap = false)
        {
            var at = new System.Collections.Generic.List<float>();
            for (float t = 0; t < seconds - 1e-4f; t += Dt)
                if (r.Tick(Dt, true, false, grounded, kmh, tube, cap)) at.Add(r.Driven);
            return at;
        }

        [Test]
        public void TheFirstAfterTwentySecondsThenEveryFortyFive()
        {
            var at = Drive(new LastViewRule(), 120f);
            Assert.AreEqual(3, at.Count, string.Join(", ", at));
            // each one may land a tick late, and the next is counted from it
            Assert.AreEqual(LastViewRule.FirstAfter, at[0], Dt + 0.01f);
            Assert.AreEqual(LastViewRule.FirstAfter + LastViewRule.Every, at[1], 2 * Dt + 0.01f);
            Assert.AreEqual(LastViewRule.FirstAfter + 2 * LastViewRule.Every, at[2], 3 * Dt + 0.01f);
        }

        [Test]
        public void NothingOutsideDrivingOrWhilePaused()
        {
            var r = new LastViewRule();
            for (int i = 0; i < 1000; i++)
            {
                Assert.IsFalse(r.Tick(Dt, false, false, true, 80f, false, false), "not driving (start screen, loading, countdown)");
                Assert.IsFalse(r.Tick(Dt, true, true, true, 80f, false, false), "paused");
            }
            Assert.AreEqual(0f, r.Driven, "paused and other phases do not count as driving");
        }

        [TestCase(false, 80f, false, false, TestName = "Airborne")]
        [TestCase(true, 10f, false, false, TestName = "Slow or standing")]
        [TestCase(true, 80f, true, false, TestName = "Camera in a tunnel")]
        [TestCase(true, 80f, false, true, TestName = "Loading cap on (scenery not ready)")]
        public void ABadMomentWaitsForAGoodOne(bool grounded, float kmh, bool tube, bool cap)
        {
            var r = new LastViewRule();
            Assert.IsEmpty(Drive(r, 60f, grounded, kmh, tube, cap), "never in a bad moment");
            var at = Drive(r, 1f);
            Assert.AreEqual(1, at.Count, "taken at the first good moment once due");
            Assert.AreEqual(60f + Dt, at[0], 0.11f);
        }

        [Test]
        public void ANewDriveStartsTheClockAgain()
        {
            var r = new LastViewRule();
            Drive(r, 100f);
            r.Reset();
            var at = Drive(r, 30f);
            Assert.AreEqual(1, at.Count);
            Assert.AreEqual(LastViewRule.FirstAfter, at[0], 0.11f);
        }
    }
}
