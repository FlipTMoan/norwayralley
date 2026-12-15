using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.UI;
using UnityEditor;
using UnityEngine.UIElements;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// The L plate toggle (owner 2026-12-15): learner mode switched at any moment, on the start screen or while driving; a run with
    /// LEARNER on at any moment is a learner run (switching it off later does not clear that); on for a new player; carried by links.
    /// </summary>
    public class LearnerToggleTests
    {
        static GameFlow Racing(bool learner) { var g = new GameFlow { Learner = learner }; g.WorldReady(); g.StartEngine(); g.Update(3f); Assert.AreEqual(Phase.Racing, g.Phase); return g; }

        [Test]
        public void OnThenOffMidRunStaysALearnerRun()
        {
            var g = Racing(true);
            Assert.IsTrue(g.LearnerRun);
            g.Learner = false;
            g.Update(5f);
            Assert.IsTrue(g.LearnerRun, "switching it off again does not clear the mark");
            g.OnRedLight();
            Assert.AreEqual(GameFlow.RedLightPenaltySeconds, g.PenaltyTime, 1e-4f, "but penalties count again once off");
        }

        [Test]
        public void SwitchedOnWhileDrivingOrInTheCountdownMarksTheRun()
        {
            var g = Racing(false);
            Assert.IsFalse(g.LearnerRun);
            g.Learner = true; g.Learner = false;
            Assert.IsTrue(g.LearnerRun, "a moment with LEARNER on while racing counts");

            var c = new GameFlow(); c.WorldReady(); c.StartEngine();
            Assert.AreEqual(Phase.Countdown, c.Phase);
            c.Learner = true; c.Learner = false; c.Update(3f);
            Assert.IsTrue(c.LearnerRun, "on during the countdown counts");
        }

        [Test]
        public void ANewRunStartsClean_AndTheStartScreenCountsOnlyWhatIsCarriedOn()
        {
            var g = Racing(true);
            g.Learner = false;
            g.Restart(); g.Update(3f);
            Assert.IsFalse(g.LearnerRun, "a restart from the line with LEARNER off is a normal run");

            g.ToMenu();                         // paused on the start screen
            g.Learner = true; g.Learner = false;   // tried and switched back before carrying on
            g.StartEngine();
            Assert.AreEqual(Phase.Racing, g.Phase);
            Assert.IsFalse(g.LearnerRun, "not driven with it");
            g.ToMenu(); g.Learner = true; g.StartEngine();
            Assert.IsTrue(g.LearnerRun, "carried on with LEARNER on");
        }

        [Test]
        public void OnForANewPlayer_ASavedChoiceAndALinkWin()
        {
            Assert.IsTrue(LearnerGuide.Parse(null));
            Assert.IsTrue(LearnerGuide.Parse(""));
            Assert.IsFalse(LearnerGuide.Parse("0"));
            Assert.AreEqual(false, LearnerGuide.FromQuery("?learner=0"));
        }

        [Test]
        public void TheWelcomeCardSaysWhenLearnerIsOn()
        {
            StringAssert.Contains("LEARNER is on", WelcomeCard.GoalFor(true));
            Assert.AreEqual(WelcomeCard.Goal, WelcomeCard.GoalFor(false));
        }

        [Test]
        public void LinksCarryTheLearnerState()
        {
            var link = ShareLinks.Parse("?drive=59.9,10.7").Value;
            Assert.AreEqual("?drive=59.9,10.7&learner=1", ShareLinks.Compose(link, new ShareLinks.State { Learner = true }));
            Assert.AreEqual("?drive=59.9,10.7&learner=0", ShareLinks.Compose(link, new ShareLinks.State { Learner = false }));
            Assert.AreEqual(false, ShareLinks.ParseState("?drive=59.9,10.7&learner=0").Learner);
            Assert.AreEqual(true, ShareLinks.ParseState("?drive=59.9,10.7&learner=on").Learner);
            Assert.AreEqual("?drive=59.9,10.7&learner=1", ShareLinks.Address("?drive=59.9,10.7&learner=0", "?drive=59.9,10.7&learner=1"), "written once, not repeated");
        }

        [Test]
        public void PlatesAreGrayWhileOffOnBothScreens()
        {
            var root = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>("Assets/_Rally/Runtime/UI/Hud.uxml").CloneTree();
            foreach (var name in new[] { "learnerBtn", "learnerBadge" })
            {
                var b = root.Q<Button>(name);
                Assert.IsNotNull(b, name);
                Assert.IsTrue(b.ClassListContains("learnerToggle"), name);
                Assert.IsNotNull(b.Q<Label>(className: "learnerPlate"), name + " shows the L plate");
                HudController.ShowLearner(root, false);
                Assert.IsTrue(b.ClassListContains("off"), name + " gray while off");
                HudController.ShowLearner(root, true);
                Assert.IsFalse(b.ClassListContains("off"), name + " red while on");
            }
        }
    }
}
