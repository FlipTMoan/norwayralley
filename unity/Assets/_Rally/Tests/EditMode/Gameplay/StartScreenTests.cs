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
        /// <summary>JUMP is a setting, off by default (owner 2026-12-26): a new car does not jump, and the key lines do not offer it.</summary>
        [Test]
        public void JumpIsASettingAndOffByDefault()
        {
            var go = new UnityEngine.GameObject("jump");
            try { Assert.IsFalse(go.AddComponent<Rally.Vehicle.CarController>().JumpOn); }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            Assert.AreEqual("JUMP: OFF", (string)Named("jumpBtn").Attribute("text"));
            CollectionAssert.Contains(NamesUnder("settingsScroll"), "jumpBtn");
            Assert.AreEqual("BIRDWATCHING: ON", (string)Named("birdingBtn").Attribute("text")); CollectionAssert.Contains(NamesUnder("settingsScroll"), "birdingBtn"); CollectionAssert.Contains(NamesUnder("settingsScroll"), "birdsRow");
            StringAssert.DoesNotContain("jump", (string)Named("helpLine").Attribute("text"));
        }

        static XElement doc;
        static XElement Doc => doc ??= XDocument.Load("Assets/_Rally/Runtime/UI/Hud.uxml").Root;
        static XElement Named(string name) => Doc.Descendants().First(e => (string)e.Attribute("name") == name);
        static HashSet<string> NamesUnder(string name) => new HashSet<string>(Named(name).Descendants().Select(e => (string)e.Attribute("name")).Where(n => n != null));

        [Test]
        public void TheHudHasNoSignItsFontCannotDraw()
        {
            // The web build has one font (Liberation Sans) and no system fonts: arrows and rings come out as nothing (the phones' steering buttons stood empty).
            string uxml = System.Text.RegularExpressions.Regex.Replace(System.IO.File.ReadAllText("Assets/_Rally/Runtime/UI/Hud.uxml"), "<!--.*?-->", "", System.Text.RegularExpressions.RegexOptions.Singleline);
            foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(uxml, "text=\"([^\"]*)\""))
                foreach (char c in m.Groups[1].Value)
                    Assert.IsTrue(c < 0x180 || "\u2013\u2014\u2018\u2019\u201c\u201d\u2022\u2026\u2212".IndexOf(c) >= 0, $"U+{(int)c:X4} in \"{m.Groups[1].Value}\"");
        }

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
        public void LearnerIsSwitchedOnTheLPlateWhileDrivingOnly()
        {
            Assert.IsFalse(Doc.Descendants().Any(e => (string)e.Attribute("name") == "learnerBtn"), "no LEARNER button on the start screen (owner 2026-12-22)");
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

        /// <summary>Owner 2026-12-31: no red X on the quick TIME and WEATHER bars (their lit button closes them); the weathers on one line, WIND and NORTHERN LIGHTS on the next.</summary>
        [Test]
        public void QuickBarsHaveNoRedX_AndTheirLinesDoNotWrap()
        {
            Assert.IsFalse(Named("quickBar").Descendants().Any(e => ((string)e.Attribute("class") ?? "").Contains("closeX")));
            string uss = System.IO.File.ReadAllText("Assets/_Rally/Runtime/UI/Hud.uss");
            StringAssert.Contains(".quickBar.weather .quickChips { flex-wrap: nowrap;", uss); StringAssert.Contains(".quickBar.weather .quickSeasons { flex-wrap: nowrap;", uss);
            StringAssert.Contains(".logButton.on, .logButton:active {", uss, "a button lights at the press");
            Assert.AreEqual("PARTLY", Rally.UI.HudController.QuickShort("PARTLY CLOUDY")); Assert.AreEqual("SNOW", Rally.UI.HudController.QuickShort("SNOW"));
        }

        [Test]
        public void ElementNamesAreUnique()
        {
            var dup = Doc.Descendants().Select(e => (string)e.Attribute("name")).Where(n => n != null).GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
            CollectionAssert.IsEmpty(dup, "HudController finds elements by name");
        }
    }
}
