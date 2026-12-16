using NUnit.Framework;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The drive saved for a reload after a phone dropped the tab (ResumeSnapshot, GameController.Resume.cs): codec and staleness.</summary>
    public class ResumeSnapshotTests
    {
        const long Now = 1_800_000_000_000L;

        static ResumeSnapshot Sample() => new ResumeSnapshot
        {
            savedAt = Now, build = "1.0/abc", address = "?a=61.2,6.5&b=61.4,6.7&car=volvo",
            query = "?a=61.2,6.5&b=61.4,6.7&car=volvo&at=61.3,6.6,90", stageTime = 83.5f, penaltyTime = 10f, racing = true,
            damage = new float[] { 0.1f, 0, 0, 0, 0, 0, 0, 0.2f, 0.3f, 0, 0, 0, 2, 0 }, room = "ABCD",
        };

        [Test]
        public void RoundTrip()
        {
            var b = ResumeSnapshot.Decode(Sample().Encode());
            Assert.IsNotNull(b);
            Assert.AreEqual(Now, b.savedAt);
            Assert.AreEqual("1.0/abc", b.build);
            Assert.AreEqual(Sample().query, b.query);
            Assert.AreEqual(Sample().address, b.address);
            Assert.AreEqual(83.5f, b.stageTime);
            Assert.AreEqual(10f, b.penaltyTime);
            Assert.IsTrue(b.racing);
            Assert.AreEqual(14, b.damage.Length);
            Assert.AreEqual(2f, b.damage[12]);
            Assert.AreEqual("ABCD", b.room);
        }

        [Test]
        public void BrokenEmptyOrOtherFormatIsNull()
        {
            Assert.IsNull(ResumeSnapshot.Decode(null));
            Assert.IsNull(ResumeSnapshot.Decode(""));
            Assert.IsNull(ResumeSnapshot.Decode("{not json"));
            Assert.IsNull(ResumeSnapshot.Decode("{\"v\":1}"));                       // no stage
            var s = Sample(); s.v = 99;
            Assert.IsNull(ResumeSnapshot.Decode(s.Encode()));
        }

        [Test]
        public void StaleAfterThirtyMinutesOrAnotherBuild()
        {
            var s = Sample();
            Assert.IsTrue(s.Fresh(Now + 1000, "1.0/abc"));
            Assert.IsTrue(s.Fresh(Now + ResumeSnapshot.MaxAgeMs, "1.0/abc"));
            Assert.IsFalse(s.Fresh(Now + ResumeSnapshot.MaxAgeMs + 1, "1.0/abc"));
            Assert.IsFalse(s.Fresh(Now + 1000, "1.1/def"));
            Assert.IsFalse(s.Fresh(Now - 10 * 60 * 1000, "1.0/abc"));                   // saved "in the future": a wrong clock
            Assert.IsTrue(s.Fresh(Now - 30 * 1000, "1.0/abc"));                         // small skew allowed
        }

        [Test]
        public void OnlyTheSamePageOrABareAddress()
        {
            var s = Sample();
            Assert.IsTrue(s.Matches(s.address));
            Assert.IsTrue(s.Matches(s.address.TrimStart('?')));
            Assert.IsTrue(s.Matches(""));
            Assert.IsTrue(s.Matches(null));
            Assert.IsFalse(s.Matches("?a=59.9,10.7&b=60.0,10.8"));
        }

        [Test]
        public void FlowResumesPausedWithTheClock()
        {
            var f = new GameFlow();
            f.Resume(50f, 5f);                       // still loading: ignored
            Assert.AreEqual(0f, f.StageTime);
            f.WorldReady();
            f.Resume(50f, 5f);
            Assert.AreEqual(Phase.Intro, f.Phase);
            Assert.IsTrue(f.Paused);
            Assert.AreEqual(50f, f.StageTime);
            Assert.AreEqual(5f, f.PenaltyTime);
            f.StartEngine();                         // carries on, no countdown
            Assert.AreEqual(Phase.Racing, f.Phase);
            f.Update(1f);
            Assert.AreEqual(51f, f.StageTime);
        }
    }
}
