using NUnit.Framework;
using Rally.Gameplay;

namespace Rally.Tests.Gameplay
{
    public class GcPaceTests
    {
        [Test]
        public void PhonesWaitForLess() { Assert.Less(GcPace.WaitMB(true), GcPace.WaitMB(false)); Assert.Greater(GcPace.WaitMB(true), 16, "Unity's own"); }

        [Test]
        public void TheLineSaysHowOftenHowLongAndHowMuch()
            => Assert.AreEqual("collector: 14 stops a minute, longest 96 ms, 1.1 s in all | 238 of 376 MB of the game's heap in use", GcPace.Line(13.6f, 96, 1120, 238, 376));
    }
}
