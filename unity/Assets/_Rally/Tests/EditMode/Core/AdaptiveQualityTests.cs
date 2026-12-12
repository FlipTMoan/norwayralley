using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>QUALITY AUTO (tasks/adaptive_quality_20261210.md): when it steps, in which order, and that it never oscillates.</summary>
    public class AdaptiveQualityTests
    {
        float clock;
        readonly List<(float t, int d)> steps = new List<(float, int)>();

        /// <summary>Frames of <paramref name="ms"/> for <paramref name="seconds"/>; every step the controller asks for is recorded.</summary>
        void Run(AdaptiveQuality q, float seconds, float ms, bool driving = true)
        {
            for (float end = clock + seconds; clock < end; clock += ms / 1000f)
            {
                int d = q.Tick(ms / 1000f, driving);
                if (d != 0) steps.Add((clock, d));
            }
        }

        [SetUp] public void Clear() { clock = 0f; steps.Clear(); }

        [Test]
        public void AFastMachineKeepsEverythingOn()
        {
            var q = new AdaptiveQuality();
            Run(q, 600f, 16.7f);
            Run(q, 600f, 33.4f);   // a vsync-locked 30 fps is not slow
            Assert.AreEqual(0, q.Step);
            Assert.IsEmpty(steps);
        }

        [Test]
        public void NothingStepsWhileNotDrivingOrAfterAHiddenTab()
        {
            var q = new AdaptiveQuality();
            Run(q, 120f, 100f, driving: false);   // loading, start screen, countdown, paused
            Run(q, 120f, 2000f);                  // a hidden tab: 2 s frames are not the game's pace
            Assert.AreEqual(0, q.Step);
            for (int i = 0; i < 20; i++) { Run(q, 5f, 60f); Run(q, 1f, 60f, driving: false); }   // slow, but never 9 s of driving at once
            Assert.AreEqual(0, q.Step);
            for (int i = 0; i < 20; i++) { Run(q, 5f, 60f); q.Interrupt(); }   // a recover / teleport every 5 s
            Assert.AreEqual(0, q.Step);
        }

        [Test]
        public void StreamingHitchesAreNotSlowSteadyLoadIs()
        {
            var q = new AdaptiveQuality();
            for (int i = 0; i < 200; i++) { Run(q, 0.5f, 16f); Run(q, 1.2f, 400f); }   // three 400 ms hitches every 1.7 s: the average is ~50 ms
            Assert.AreEqual(0, q.Step, "the median frame is fast");
            var slow = new AdaptiveQuality();
            Run(slow, 10f, 45f);
            Assert.AreEqual(1, slow.Step, "45 ms every frame is slow: one step after the grace time and one window");
            var stalling = new AdaptiveQuality();
            for (int i = 0; i < 20; i++) { Run(stalling, 1f, 100f); Run(stalling, 1.5f, 1500f); }   // slow, with a 1.5 s stall every second
            Assert.Greater(stalling.Step, 0, "stalls are left out, not a reason to never measure");
        }

        [Test]
        public void OneStepPerCoolDownInLadderOrder()
        {
            var q = new AdaptiveQuality();
            Run(q, 300f, 80f);
            Assert.AreEqual(QualityLadder.Steps, q.Step, "a hopeless machine ends with everything off");
            Assert.AreEqual(QualityLadder.Steps, steps.Count);
            Assert.GreaterOrEqual(steps[0].t, AdaptiveQuality.GraceS + AdaptiveQuality.WindowS - 0.1f);
            for (int i = 1; i < steps.Count; i++)
            {
                Assert.AreEqual(1, steps[i].d);
                Assert.GreaterOrEqual(steps[i].t - steps[i - 1].t, AdaptiveQuality.GraceS + AdaptiveQuality.WindowS - 0.1f, "one step, then a cool-down");
            }
            Run(q, 60f, 80f);
            Assert.AreEqual(QualityLadder.Steps, steps.Count, "nothing below all off");

            var stage = new AdaptiveQuality();
            stage.NewStage();
            Run(stage, 3f, 16f, driving: false);   // the countdown
            Run(stage, AdaptiveQuality.StartGraceS + AdaptiveQuality.WindowS - 0.5f, 80f);
            Assert.AreEqual(0, stage.Step, "the first seconds of a stage (its world still loading) are not counted");
        }

        [Test]
        public void TheLadderTurnsFeaturesOffInOrder()
        {
            for (int step = 0; step <= QualityLadder.Steps; step++)
                for (int f = 0; f < QualityLadder.Steps; f++)
                    Assert.AreEqual(f >= step, QualityLadder.IsOn((QualityFeature)f, step), $"feature {(QualityFeature)f} at step {step}");
            Assert.AreEqual(1f, QualityLadder.RenderScale(0));
            Assert.AreEqual(1f, QualityLadder.RenderScale((int)QualityFeature.FullResolution));
            Assert.AreEqual(0.85f, QualityLadder.RenderScale((int)QualityFeature.FullResolution + 1));
            Assert.AreEqual(0.7f, QualityLadder.RenderScale(QualityLadder.Steps));
            Assert.AreEqual(0, QualityLadder.StepOf(QualityChoice.Auto), "AUTO starts with everything on");
            Assert.AreEqual(0, QualityLadder.StepOf(QualityChoice.High));
            Assert.Less(QualityLadder.StepOf(QualityChoice.High), QualityLadder.StepOf(QualityChoice.Medium));
            Assert.Less(QualityLadder.StepOf(QualityChoice.Medium), QualityLadder.StepOf(QualityChoice.Low));
            Assert.AreEqual(QualityLadder.Steps, QualityLadder.StepOf(QualityChoice.Low));
            foreach (var l in new[] { QualityChoice.Auto, QualityChoice.High, QualityChoice.Medium, QualityChoice.Low })
                Assert.AreEqual(l, QualityLadder.Parse(QualityLadder.ToStored(l)));
            Assert.IsNull(QualityLadder.Parse(null));
            Assert.IsNull(QualityLadder.Parse("ultra"));
        }

        // 2026-12-12: snow detail (glints, soft blue snow light, meltwater puddles; 1.5–2.2 ms) as an early AUTO step, off below HIGH.
        [Test]
        public void SnowDetailIsAnEarlyStepOffBelowHigh()
        {
            Assert.AreEqual((int)QualityFeature.WaterMirror + 1, (int)QualityFeature.SnowDetail, "next to SSAO and the water reflection");
            Assert.Less((int)QualityFeature.SnowDetail, (int)QualityFeature.Smaa);
            Assert.AreEqual(9, QualityLadder.Steps);
            Assert.AreEqual(0f, QualityLadder.SnowLite(QualityLadder.StepOf(QualityChoice.High)), "HIGH: the full snow");
            Assert.AreEqual(1f, QualityLadder.SnowLite(QualityLadder.StepOf(QualityChoice.Medium)), "MEDIUM: snow detail off");
            Assert.AreEqual(1f, QualityLadder.SnowLite(QualityLadder.StepOf(QualityChoice.Low)));
            Assert.IsFalse(QualityLadder.IsOn(QualityFeature.Smaa, QualityLadder.StepOf(QualityChoice.Medium)), "MEDIUM still FXAA");
            Assert.IsTrue(QualityLadder.IsOn(QualityFeature.Vegetation, QualityLadder.StepOf(QualityChoice.Medium)), "MEDIUM keeps the vegetation");
            // The global toggles exactly at its step: on before it, off from it on.
            for (int step = 0; step <= QualityLadder.Steps; step++)
                Assert.AreEqual(step > (int)QualityFeature.SnowDetail ? 1f : 0f, QualityLadder.SnowLite(step), $"step {step}");
            StringAssert.Contains("snow detail", QualityLadder.OffList((int)QualityFeature.SnowDetail + 1));
        }

        [Test]
        public void BackUpOnlyAfterALongFastSpellOncePerStageAndNeverAfterARelapse()
        {
            var q = new AdaptiveQuality();
            Run(q, 20f, 60f);
            int low = q.Step;
            Assert.AreEqual(2, low);
            Run(q, 50f, 10f);
            Assert.AreEqual(low, q.Step, "not back up before a minute well under the target");
            Run(q, 30f, 10f);
            Assert.AreEqual(low - 1, q.Step, "one step back up after a minute well under the target");
            Run(q, 600f, 10f);
            Assert.AreEqual(low - 1, q.Step, "once per stage");

            q.NewStage();
            Run(q, 100f, 10f);
            Assert.AreEqual(low - 2, q.Step, "a new stage may step up once more");
            Run(q, 12f, 60f);
            Assert.AreEqual(low - 1, q.Step, "slow again soon after the step up: down");
            q.NewStage();
            Run(q, 600f, 10f);
            Assert.AreEqual(low - 1, q.Step, "after a relapse it stays down for the session");
        }
    }
}
