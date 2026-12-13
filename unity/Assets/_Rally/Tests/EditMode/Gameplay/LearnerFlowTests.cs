using NUnit.Framework;
using Rally.Actors;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// Learner mode on the clock (owner 2026-12-13, tasks/plan_20261213_learner_mode.md): no time is added for anything while it is on
    /// (red lights, off road, animals, RECOVER, repairs), the events are still counted and the clock runs; off, every penalty is back.
    /// </summary>
    public class LearnerFlowTests
    {
        static GameFlow Racing(bool learner) { var g = new GameFlow { Learner = learner }; g.WorldReady(); g.StartEngine(); g.Update(3f); return g; }

        static void Everything(GameFlow g)
        {
            g.OnRedLight();
            g.AddOffroad(800f);
            g.OnHit(new ActorHit(ActorKind.Moose, 22.2f, 20f, 450f));
            g.OnRecover();
            g.OnRepair(60f);
        }

        [Test]
        public void NoTimeIsAddedWhileLearnerIsOn()
        {
            var g = Racing(true);
            Everything(g);
            Assert.AreEqual(0f, g.PenaltyTime, "no penalty of any kind");
            Assert.AreEqual(1, g.RedLights, "the red light is still counted");
            Assert.AreEqual(800f, g.OffroadMetres, 1e-3f);
            Assert.AreEqual(1, g.Recoveries);
            Assert.AreEqual(1, g.Hits.Count);
            g.Update(2f);
            Assert.AreEqual(2f, g.StageTime, 1e-4f, "the clock runs");
            Assert.AreEqual(2f, g.TotalTime, 1e-4f);
        }

        [Test]
        public void WithLearnerOffEveryPenaltyCounts()
        {
            var g = Racing(false);
            Everything(g);
            Assert.AreEqual(GameFlow.RedLightPenaltySeconds + 8f + 20f + Recovery.PenaltySeconds + 60f, g.PenaltyTime, 1e-3f);
        }
    }
}
