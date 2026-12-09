using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Dipped and high beam by scene brightness (owner 2026-12-09: stronger light at night, "langlys").</summary>
    public class HeadlightRuleTests
    {
        [Test]
        public void DayNoBeamsDuskDippedNightHigh()
        {
            Assert.AreEqual(HeadlightRule.Beam.Off, HeadlightRule.For(14f, true), "noon");
            Assert.AreEqual(HeadlightRule.Beam.Dipped, HeadlightRule.For(7f, true), "dusk");
            Assert.AreEqual(HeadlightRule.Beam.High, HeadlightRule.For(-1f, true), "night");
            Assert.AreEqual(HeadlightRule.Beam.High, HeadlightRule.For(HeadlightRule.HighBelowEv - 0.01f, true));
        }

        [Test]
        public void HighBeamOffKeepsDippedAndNaNGivesNothing()
        {
            Assert.AreEqual(HeadlightRule.Beam.Dipped, HeadlightRule.For(-1f, false));
            Assert.AreEqual(HeadlightRule.Beam.Off, HeadlightRule.For(float.NaN, true));
        }
    }
}
