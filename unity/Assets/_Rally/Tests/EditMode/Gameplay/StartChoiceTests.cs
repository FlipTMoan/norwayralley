using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>
    /// Nothing loads before START ENGINE (owner 2026-12-19, tasks/plan_20261219_slow_start.md): what START loads — the chosen route, the
    /// chosen spot, or free drive where the player is (asked then, Oslo when refused / outside Norway / no answer) — and the few starts
    /// that load at once.
    /// </summary>
    public class StartChoiceTests
    {
        [Test]
        public void ARouteLinkLoadsTheRoute()
        {
            Assert.AreEqual(StartChoice.Where.Route, StartChoice.Of("?route=osrm:59.9,10.7;60.1,10.9;driving"));
            Assert.AreEqual(StartChoice.Where.Route, StartChoice.Of("route=demo:59.9,10.7;60.1,10.9&car=volvo"));
            Assert.AreEqual(StartChoice.Where.Route, StartChoice.Of("?seed=beef;59.6501,6.34968"));
            Assert.AreEqual(StartChoice.Where.Route, StartChoice.Of(ShareLinks.Osrm(new LatLon(61, 9), new LatLon(61.2, 9.3), "driving") + "&at=61.1,9.1,90"), "at= on a route stays the route");
        }

        [Test]
        public void ASpotLinkLoadsTheSpot()
        {
            Assert.AreEqual(StartChoice.Where.Spot, StartChoice.Of("?drive=61.1153,10.4662"));
            Assert.AreEqual(StartChoice.Where.Spot, StartChoice.Of("?drive=61.1153,10.4662&t=night&w=snow"));
            var at = ShareLinks.ParseState("?at=61.1153,10.4662,45").At;
            Assume.That(at, Is.Not.Null, "the at= form this test uses");
            Assert.AreEqual(StartChoice.Where.Spot, StartChoice.Of("?at=61.1153,10.4662,45"));
        }

        [Test]
        public void NothingChosenIsWhereYouAre()
        {
            Assert.AreEqual(StartChoice.Where.Here, StartChoice.Of(""));
            Assert.AreEqual(StartChoice.Where.Here, StartChoice.Of(null));
            Assert.AreEqual(StartChoice.Where.Here, StartChoice.Of("?car=porsche&tyres=winter&w=clear&gear=auto&slide=0&learner=1"), "settings are no choice of place");
            Assert.AreEqual(StartChoice.Where.Here, StartChoice.Of("?diag=1&gl=webgl2&probe"), "debug flags neither");
            Assert.AreEqual(ShareLinks.StartsHere("?car=volvo"), StartChoice.Of("?car=volvo") == StartChoice.Where.Here);
        }

        [Test]
        public void OnlyResumeBenchSweepAndTheEditorLoadAtOnce()
        {
            Assert.IsFalse(StartChoice.LoadsAtOnce(false, false, false, false), "a visit waits for START, on every device");
            Assert.IsTrue(StartChoice.LoadsAtOnce(true, false, false, false), "a dropped drive carries on");
            Assert.IsTrue(StartChoice.LoadsAtOnce(false, true, false, false), "?bench drives by itself");
            Assert.IsTrue(StartChoice.LoadsAtOnce(false, false, true, false), "&qsweep stands at the start by itself");
            Assert.IsTrue(StartChoice.LoadsAtOnce(false, false, false, true), "editor and batch runs (PreviewShots, PlayMode)");
        }

        [Test]
        public void ASettingChangedOnTheStartScreenIsNotTakenBackByTheLink()
        {
            const string link = "?drive=61.1153,10.4662&car=renault5&tyres=summer&w=clear&gl=webgl2";
            string q = ShareLinks.With(link, "car", null);
            Assert.IsNull(ShareLinks.ParseState(q).Car, "the link's car is gone, the chosen one stays");
            Assert.AreEqual(Tyres.Summer, ShareLinks.ParseState(q).Tyres, "the link's other settings stay");
            Assert.AreEqual(StartChoice.Where.Spot, StartChoice.Of(q));
            StringAssert.Contains("gl=webgl2", q);
            Assert.AreEqual(WindMode.Strong, ShareLinks.ParseState(ShareLinks.With(link, "wind", WindChoice.ToQuery(WindMode.Strong))).Wind, "wind: said, as w= alone means AUTO");
            Assert.AreEqual("?car=porsche", ShareLinks.With("", "car", "porsche"));
            Assert.AreEqual("", ShareLinks.With("?car=porsche", "car", null));
            // Every setting of the start screen tells the pending link (GameController.SettingChosen).
            string code = "";
            foreach (var f in System.IO.Directory.GetFiles("Assets/_Rally/Runtime/Gameplay", "GameController*.cs")) code += System.IO.File.ReadAllText(f);
            foreach (var key in new[] { "car", "gear", "slide", "tyres", "w", "wind", "aurora", "t", "cam", "sound" }) StringAssert.Contains($"SettingChosen(\"{key}\"", code);
        }

        [Test]
        public void AFailedLoadSaysWhyAndKeepsAFixOutOfTheNextTry()
        {
            Assert.AreEqual("LOAD FAILED: OSRM did not answer (HTTP 504) · START ENGINE TRIES AGAIN", StartChoice.Failed(new System.Exception("OSRM did not answer (HTTP 504).")));
            Assert.AreEqual("", StartChoice.WithoutSpot(ShareLinks.Drive(new LatLon(61.1, 9.2))));
            string rest = StartChoice.WithoutSpot(ShareLinks.Drive(new LatLon(61.1, 9.2)) + "&car=volvo&t=night");
            Assert.AreEqual("car=volvo&t=night", rest);
            Assert.AreEqual(StartChoice.Where.Here, StartChoice.Of(rest), "START asks where the player is again");
        }

        [Test]
        public void ThePromptSaysWhatStartLoads()
        {
            StringAssert.Contains("ROUTE", StartChoice.Prompt(StartChoice.Where.Route));
            StringAssert.Contains("SPOT", StartChoice.Prompt(StartChoice.Where.Spot));
            StringAssert.Contains("WHERE YOU ARE", StartChoice.Prompt(StartChoice.Where.Here));
            foreach (StartChoice.Where w in System.Enum.GetValues(typeof(StartChoice.Where)))
                StringAssert.DoesNotMatch(@"\d+\.\d+", StartChoice.Words(w), "the LOG never carries coordinates");
        }

        /// <summary>The answer at START: a position in Norway loads there; refused, no answer or outside Norway stays on the default (Oslo), said in the LOG.</summary>
        [Test]
        public void TheLocationAnswerAtStartPicksHereOrOslo()
        {
            Assert.AreEqual(LocatedStart.Act.Switch, LocatedStart.Decide(LocatedStart.Fix.Position, true, false, false, false, out _));
            foreach (var fix in new[] { LocatedStart.Fix.Denied, LocatedStart.Fix.Timeout, LocatedStart.Fix.Unavailable, LocatedStart.Fix.Error })
            {
                Assert.AreEqual(LocatedStart.Act.Stay, LocatedStart.Decide(fix, false, false, false, false, out string log), fix.ToString());
                StringAssert.Contains("Oslo", log);
            }
            Assert.AreEqual(LocatedStart.Act.Stay, LocatedStart.Decide(LocatedStart.Fix.Position, false, false, false, false, out string outside));
            StringAssert.Contains("outside Norway", outside);
            Assert.AreEqual(LocatedStart.Act.Ignore, LocatedStart.Decide(LocatedStart.Fix.Position, true, false, true, false, out _), "a stage picked while asking wins");
            Assert.Greater(LocatedStart.PromptWaitMs, LocatedStart.TimeoutMs, "a prompt gets longer than the browser's own timeout");
        }
    }
}
