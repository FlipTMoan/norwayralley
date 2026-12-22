using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

namespace Rally.Tests.Edit
{
    /// <summary>
    /// The start screen (Hud.uxml, owner 2026-12-12): the car is chosen in SETTINGS and only shown on the start screen, and
    /// every function has one place - the start screen keeps START ENGINE, CHOOSE ROUTE, SETTINGS, TEAM (the rooms), SHARE, HELP and
    /// the credits; car, tyres, time and the cache are SETTINGS rows only.
    /// </summary>
    public class StartScreenTests
    {
        static XElement doc;
        static XElement Doc => doc ??= XDocument.Load("Assets/_Rally/Runtime/UI/Hud.uxml").Root;
        static XElement Named(string name) => Doc.Descendants().First(e => (string)e.Attribute("name") == name);
        static HashSet<string> NamesUnder(string name) => new HashSet<string>(Named(name).Descendants().Select(e => (string)e.Attribute("name")).Where(n => n != null));

        [Test]
        public void StartScreenShowsTheCarAndKeepsTheMainActions()
        {
            var start = NamesUnder("startScreen");
            foreach (var n in new[] { "carShown", "carShownName", "carShownPicture", "mapBtn", "startButton", "startInfo", "settingsBtn", "teamBtn", "shareBtn", "helpBtn" })
                Assert.IsTrue(start.Contains(n), n + " on the start screen");
            Assert.IsTrue(Named("startScreen").Descendants().Any(e => ((string)e.Attribute("text") ?? "").Contains("Kartverket")), "the credits line stays");
            foreach (var n in new[] { "hostButton", "joinButton" })
                Assert.IsTrue(NamesUnder("teamOverlay").Contains(n), n + " in the TEAM popup (owner 2026-12-17)");
        }

        [Test]
        public void LearnerIsSwitchedOnTheStartScreenAndShownWhileDriving()
        {
            Assert.IsTrue(NamesUnder("startScreen").Contains("learnerBtn"), "the L plate next to SETTINGS (owner 2026-12-13, plate 2026-12-15)");
            Assert.IsFalse(NamesUnder("settingsOverlay").Contains("learnerBtn"), "not a SETTINGS row");
            var badge = Named("learnerBadge");
            Assert.IsFalse(NamesUnder("startScreen").Contains("learnerBadge"));
            StringAssert.Contains("drivingHud", (string)badge.Attribute("class"), "hidden on the start screen with the rest of the driving HUD");
            Assert.AreEqual("Button", badge.Name.LocalName, "a click on the L plate switches learner mode while driving (owner 2026-12-15)");
        }

        [Test]
        public void StartScreenHasNoSecondCopyOfASetting()
        {
            var start = NamesUnder("startScreen");
            foreach (var n in new[] { "carCards", "timePickBtn", "tyrePromptBtn", "cacheClear", "cacheInfo", "startControls" })
                Assert.IsFalse(start.Contains(n), n + " was a duplicate of a SETTINGS row or the help");
            Assert.IsFalse(Named("startScreen").Descendants().Any(e => ((string)e.Attribute("class") ?? "").Contains("settingValue")), "no SETTINGS row on the start screen");
            var settings = NamesUnder("settingsOverlay");
            foreach (var n in new[] { "carBtn", "carBtnPicture", "tyresBtn", "timeBtn", "cacheClearBtn" })
                Assert.IsTrue(settings.Contains(n), n + " in SETTINGS");
        }

        [Test]
        public void TheQuickTimeBarHasABoxForADateAndTime()
        {
            var box = Named("quickTimeField");
            Assert.AreEqual("quickBar", (string)box.Parent.Attribute("name"), "beside NOW ... NIGHT (owner 2026-12-22)");
            Assert.AreEqual("16", (string)box.Attribute("max-length"), "2026-12-24 15:00");
        }

        [Test]
        public void ElementNamesAreUnique()
        {
            var dup = Doc.Descendants().Select(e => (string)e.Attribute("name")).Where(n => n != null).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            CollectionAssert.IsEmpty(dup, "HudController finds elements by name");
        }
    }
}
