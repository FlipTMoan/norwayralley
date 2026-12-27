using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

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

        static readonly float2 North = new float2(0, 1), South = new float2(0, -1), East = new float2(1, 0);

        /// <summary>Owner 2026-12-27: "Make them tune down lights when approaching other vehicles": 300 m for who comes, 200 m for who is followed, nobody who is past or on a road beside.</summary>
        [Test]
        public void DippedForWhoComesAndForWhoIsFollowed()
        {
            Assert.AreEqual(HeadlightRule.Beam.Dipped, HeadlightRule.For(-1f, true, true)); Assert.AreEqual(HeadlightRule.Beam.Off, HeadlightRule.For(14f, true, true));
            Assert.IsTrue(HeadlightRule.Meets(new float2(-3, 295), North, South, false)); Assert.IsFalse(HeadlightRule.Meets(new float2(-3, 305), North, South, false));
            Assert.IsTrue(HeadlightRule.Meets(new float2(0, 195), North, North, false)); Assert.IsFalse(HeadlightRule.Meets(new float2(0, 210), North, North, false));
            Assert.IsTrue(HeadlightRule.Meets(new float2(60, 200), North, new float2(-1, 0), false), "out of a side road");
            Assert.IsFalse(HeadlightRule.Meets(new float2(-3, -2), North, South, true), "past");
            Assert.IsFalse(HeadlightRule.Meets(new float2(0, -20), North, North, true), "driven behind us");
            Assert.IsFalse(HeadlightRule.Meets(new float2(200, 60), North, South, false), "a road beside");
            Assert.IsTrue(HeadlightRule.Meets(new float2(0, 320), North, South, true), "dipped already: until it is clearly further off");
        }

        /// <summary>Two cars at 80 km/h meet, one follows another that keeps the distance about the limit: the lever goes down once and up once.</summary>
        [Test]
        public void DownOnceAndUpOnce()
        {
            const float Dt = 1f / 60f;
            int Changes(System.Func<float, float2> to, float2 other, float seconds, out float downAt)
            {
                var dip = new BeamDip(); int n = 0; downAt = float.NaN;
                for (float t = 0; t < seconds; t += Dt)
                {
                    bool was = dip.Dipped; bool now = dip.Step(HeadlightRule.Meets(to(t), North, other, was), Dt);
                    if (now != was) { n++; if (now) downAt = math.length(to(t)); }
                }
                return n;
            }
            Assert.AreEqual(2, Changes(t => new float2(-3.5f, 600f - 44.4f * t), South, 20f, out float at)); Assert.Greater(at, 298f, "in good time");
            Assert.AreEqual(1, Changes(t => new float2(0f, 200f + 15f * math.sin(t)), North, 60f, out _), "no flicker at the limit");
            var d = new BeamDip(); d.Step(true, Dt); int frames = 0; while (d.Step(false, Dt)) frames++;
            Assert.AreEqual(BeamDip.ClearS, frames * Dt, 0.05f, "a moment of empty road first");
        }
    }
}
