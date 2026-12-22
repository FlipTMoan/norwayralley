using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The LOG bar while driving (owner 2026-12-09): hidden when loading keeps up, back when it falls behind.</summary>
    public class LogBarRuleTests
    {
        [Test]
        public void AlwaysShownOutsideARun()
        {
            Assert.IsTrue(LogBarRule.Shown(false, false, false, 0f, 99f));
            Assert.IsTrue(LogBarRule.Shown(true, false, true, 5f, 0f));
        }

        [Test]
        public void WhileDrivingItHidesOnceLoadingKeepsUpAndComesBackWhenItLags()
        {
            Assert.IsTrue(LogBarRule.Shown(true, true, false, 0f, 2.9f), "still there just after loading caught up");
            Assert.IsFalse(LogBarRule.Shown(true, true, false, 0f, LogBarRule.HideAfter), "gone after 3 s of keeping up");
            Assert.IsFalse(LogBarRule.Shown(false, true, true, 0.5f, 0f), "a short stutter does not bring it back");
            Assert.IsTrue(LogBarRule.Shown(false, true, true, LogBarRule.ShowAfter, 0f), "back when loading lags for a second");
            Assert.IsTrue(LogBarRule.Shown(true, true, true, 0.1f, 0f), "stays while lagging");
            Assert.IsFalse(LogBarRule.Shown(true, true, true, LogBarRule.DrivingMax, 0f), "gone after 5 s of driving, still lagging or not (owner 2026-12-22)");
            Assert.IsTrue(LogBarRule.Shown(true, false, true, 60f, 0f), "but not before the drive");
        }

        [Test]
        public void HiddenWhileWaitingForStartUnlessThereAreWarnings()
        {
            Assert.IsFalse(LogBarRule.ShownBeforeStart(0), "nothing is loading before START ENGINE (owner 2026-12-21)");
            Assert.IsTrue(LogBarRule.ShownBeforeStart(1), "a warning at start-up still shows");
        }

        [Test]
        public void LaggingMeansTheRoadAheadOrTheWorldIsBehind()
        {
            Assert.IsFalse(LogBarRule.Lagging(1f, false, false));
            Assert.IsFalse(LogBarRule.Lagging(0.95f, false, false), "a few tiles still coming is not lagging");
            Assert.IsTrue(LogBarRule.Lagging(0.5f, false, false));
            Assert.IsTrue(LogBarRule.Lagging(1f, true, false));
            Assert.IsTrue(LogBarRule.Lagging(1f, false, true));
        }
    }
}
