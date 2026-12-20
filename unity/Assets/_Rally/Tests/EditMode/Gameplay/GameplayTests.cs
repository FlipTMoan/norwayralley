using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    public class GameFlowTests
    {
        [Test]
        public void PhasesRunLoadingIntroCountdownRacingFinished()
        {
            var g = new GameFlow();
            Assert.AreEqual(Phase.Loading, g.Phase);
            g.StartEngine();
            Assert.AreEqual(Phase.Loading, g.Phase, "no start before the world is ready");
            g.WorldReady(); g.StartEngine();
            Assert.AreEqual(Phase.Countdown, g.Phase);
            g.Update(3.5f);
            Assert.AreEqual(Phase.Racing, g.Phase);
            g.Update(10f);
            g.Finish();
            Assert.AreEqual(Phase.Finished, g.Phase);
            Assert.AreEqual(10f, g.StageTime, 1e-4f);
        }

        [Test]
        public void StartEnginePressedWhileLoadingStartsTheCountdownWhenTheWorldIsReady()
        {
            var g = new GameFlow();
            int intros = 0;
            g.PhaseChanged += p => { if (p == Phase.Intro) intros++; };
            g.StartEngine();
            Assert.AreEqual(Phase.Loading, g.Phase, "the stage keeps loading: no countdown on a world that is not there");
            Assert.IsTrue(g.StartWanted, "the press is kept, not dropped");
            g.WorldReady();
            Assert.AreEqual(Phase.Countdown, g.Phase, "the countdown starts on the world that was loading, without a second press");
            Assert.AreEqual(GameFlow.CountdownSeconds, g.Countdown);
            Assert.IsFalse(g.StartWanted);
            Assert.AreEqual(1, intros, "the start screen's Intro phase still passes (rooms and the HUD see it)");
        }

        [Test]
        public void MenuWhileDrivingPausesAndStartEngineCarriesOn()
        {
            var g = new GameFlow();
            g.WorldReady(); g.StartEngine(); g.Update(3.5f); g.Update(42f);
            g.Sector();
            g.ToMenu();
            Assert.AreEqual(Phase.Intro, g.Phase, "the start screen (settings, car) is up");
            Assert.IsTrue(g.Paused);
            Assert.AreEqual(42f, g.StageTime, 1e-4f, "the clock is kept");
            Assert.AreEqual(1, g.Splits.Count, "the stage's record is kept");
            g.Update(5f);
            Assert.AreEqual(42f, g.StageTime, 1e-4f, "the clock stands while paused");
            g.ToMenu();
            Assert.IsTrue(g.Paused, "MENU again on the start screen keeps the pause");
            g.StartEngine();
            Assert.AreEqual(Phase.Racing, g.Phase, "no countdown: the drive carries on");
            Assert.IsFalse(g.Paused);
            g.Update(1f);
            Assert.AreEqual(43f, g.StageTime, 1e-4f);
        }

        [Test]
        public void RestartAndANewStageEndThePauseAndAFinishedStageGoesBackToTheLine()
        {
            var g = new GameFlow();
            g.WorldReady(); g.StartEngine(); g.Update(3.5f); g.Update(10f);
            g.ToMenu(); g.Restart();
            Assert.IsFalse(g.Paused); Assert.AreEqual(Phase.Countdown, g.Phase); Assert.AreEqual(0f, g.StageTime);
            g.Update(3.5f); g.ToMenu(); g.Reload();
            Assert.IsFalse(g.Paused); Assert.AreEqual(Phase.Loading, g.Phase);
            g.WorldReady(); g.StartEngine(); g.Update(3.5f); g.Update(5f); g.Finish();
            g.ToMenu();
            Assert.IsFalse(g.Paused, "after the finish MENU goes back to the line as before");
            Assert.AreEqual(0f, g.StageTime);
        }

        [Test]
        public void AFinishedRouteCarriesOnAsFreeDriveAndRestartGoesBackToTheRoute()
        {
            var g = new GameFlow();
            var seen = new System.Collections.Generic.List<Phase>();
            g.PhaseChanged += p => seen.Add(p);
            g.WorldReady(); g.StartEngine(); g.Update(3.5f); g.Update(60f); g.Finish();
            Assert.AreEqual(Phase.Finished, g.Phase); Assert.AreEqual(60f, g.StageTime, 1e-3f, "the result is there for the finish's listeners");
            g.ContinueFree();
            Assert.AreEqual(Phase.Racing, g.Phase); Assert.IsTrue(g.FreeDrive); Assert.AreEqual(0f, g.StageTime);
            CollectionAssert.AreEqual(new[] { Phase.Finished, Phase.Racing }, seen.GetRange(seen.Count - 2, 2));
            g.Finish();
            Assert.AreEqual(Phase.Racing, g.Phase, "free drive never finishes");
            g.BackToStage(); g.Restart();
            Assert.IsFalse(g.FreeDrive); Assert.AreEqual(Phase.Countdown, g.Phase);

            var r = new GameFlow();
            r.WorldReady(); r.StartEngine(); r.Update(3.5f); r.Retire(); r.ContinueFree();
            Assert.AreEqual(Phase.Finished, r.Phase, "a retirement stays finished");
        }

        [Test]
        public void ANewStageForgetsAStartPressedWhileLoading()
        {
            var g = new GameFlow();
            g.StartEngine();
            g.Reload();   // a route picked on the map, a room's stage: the player chooses again
            Assert.IsFalse(g.StartWanted);
            g.WorldReady();
            Assert.AreEqual(Phase.Intro, g.Phase);
        }

        [Test]
        public void TheLoadingBarFillsOnceStartAreaThenStartBufferNeverFallingBack()
        {
            Assert.AreEqual(0f, GameController.LoadingFraction(0f, false, 0f));
            Assert.AreEqual(0.5f, GameController.LoadingFraction(1f, false, 0f), 1e-6f, "the start area is the first half");
            Assert.AreEqual(0.5f, GameController.LoadingFraction(1f, true, 0f), 1e-6f, "the buffer starts where the area ended (it used to start again at 0 %)");
            Assert.AreEqual(1f, GameController.LoadingFraction(1f, true, 1f), 1e-6f);
            float last = 0f;
            for (int i = 0; i <= 10; i++) { float f = GameController.LoadingFraction(i / 10f, false, 0f); Assert.GreaterOrEqual(f, last); last = f; }
            for (int i = 0; i <= 10; i++) { float f = GameController.LoadingFraction(1f, true, i / 10f); Assert.GreaterOrEqual(f, last); last = f; }
        }

        [Test]
        public void HitsAddPenaltyNearMissesTakeASecondBackAndAWreckRetires()
        {
            var g = new GameFlow();
            g.WorldReady(); g.StartEngine(); g.Update(3f);
            g.OnHit(new ActorHit(ActorKind.Moose, 22.2f, 20f, 450f));
            Assert.AreEqual(20f, g.PenaltyTime);
            g.OnNearMiss();
            Assert.AreEqual(19f, g.PenaltyTime);
            g.Retire();
            Assert.IsTrue(g.Retired); Assert.AreEqual(Phase.Finished, g.Phase);
        }
    }

    public class ShareLinksTests
    {
        [Test]
        public void RoundTripsTheJsFormats()
        {
            var a = new LatLon(59.0320, 6.0650); var b = new LatLon(59.0180, 6.0400);
            var q = ShareLinks.Osrm(a, b, "cycling");
            Assert.AreEqual("?route=osrm:59.032,6.065;59.018,6.04;cycling", q);
            var l = ShareLinks.Parse(q).Value;
            Assert.AreEqual(ShareLinks.Kind.Osrm, l.Kind);
            Assert.AreEqual(a.Lat, l.A.Lat, 1e-9); Assert.AreEqual(b.Lon, l.B.Lon, 1e-9); Assert.AreEqual("cycling", l.Profile);
            Assert.AreEqual("driving", ShareLinks.Parse("?route=osrm:59,6;59.1,6.1;bogus").Value.Profile, "unknown profile falls back to driving");
            var demo = ShareLinks.Parse("?route=demo:58.98634,6.19051;58.99,6.2").Value;
            Assert.AreEqual(ShareLinks.Kind.Demo, demo.Kind);
            var d = ShareLinks.Parse("?drive=59.025,6.05").Value;
            Assert.AreEqual(ShareLinks.Kind.Free, d.Kind); Assert.AreEqual(6.05, d.A.Lon, 1e-9);
            Assert.AreEqual(ShareLinks.Kind.Free, ShareLinks.Parse("?route=osrm:59,6;59.1,6.1&drive=59.025,6.05").Value.Kind, "drive wins like parseShare");
            var e = ShareLinks.Parse(ShareLinks.Endless(0xBEEF, a)).Value;
            Assert.AreEqual(ShareLinks.Kind.Endless, e.Kind); Assert.AreEqual(0xBEEFUL, e.Seed);
            Assert.IsNull(ShareLinks.Parse("?x=1"));
            Assert.IsNull(ShareLinks.Parse("?route=osrm:a,b;c,d"));
            Assert.IsNull(ShareLinks.Parse("?drive=95,6"), "latitude out of range");
        }

        [Test]
        public void AReversedRouteIsTheSameLinkWithItsEndsSwapped()
        {
            var a = new LatLon(61.20770, 6.53320); var b = new LatLon(61.41340, 6.73700);
            Assert.AreEqual(ShareLinks.Osrm(a, b, "driving"), ShareLinks.Osrm(a, b, "driving", reverse: false));
            var q = ShareLinks.Osrm(a, b, "cycling", reverse: true);
            Assert.AreEqual("?route=osrm:61.4134,6.737;61.2077,6.5332;cycling", q, "the JS format, no new field: old clients read it");
            var l = ShareLinks.Parse(q).Value;
            Assert.AreEqual(ShareLinks.Kind.Osrm, l.Kind); Assert.AreEqual("cycling", l.Profile);
            Assert.AreEqual(b.Lat, l.A.Lat, 1e-9); Assert.AreEqual(b.Lon, l.A.Lon, 1e-9);   // starts at the old finish
            Assert.AreEqual(a.Lat, l.B.Lat, 1e-9); Assert.AreEqual(a.Lon, l.B.Lon, 1e-9);   // finishes at the old start
            Assert.AreEqual(ShareLinks.Osrm(a, b, "cycling"), ShareLinks.Osrm(l.A, l.B, l.Profile, reverse: true), "reversing twice is the original");
        }
    }
}
