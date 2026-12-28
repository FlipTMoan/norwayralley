using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Rally.Tests.Gameplay
{
    /// <summary>The page's own window when the game stops (owner's iPhone, 2026-12-28: the graphics memory taken back, and Unity's error in the browser's alert box). The page is JavaScript: this keeps its parts together.</summary>
    public class StoppedPageTests
    {
        static readonly string Page = File.ReadAllText(Path.Combine(Application.dataPath, "WebGLTemplates/Rally/index.html"));

        [Test]
        public void UnitysAlertNeverOpensAndALostContextHasItsWindow()
        {
            StringAssert.IsMatch(@"errorHandler: function \(error\) \{ rallyStop\(.*return true; \}", Page, "without true Unity's loader opens the browser's alert box");
            StringAssert.IsMatch(@"'webglcontextlost', function \(\) \{.*rallyStop\('lost'\)", Page);
            foreach (var id in new[] { "stop-box", "stop-title", "stop-text", "stop-raw", "stop-copy", "stop-reload", "stop-close" }) StringAssert.Contains($"id=\"{id}\"", Page);
        }

        [Test]
        public void ReloadAfterALostContextIsLightAndOnlyATapReloads()
        {
            StringAssert.Contains("if (light) try { localStorage.setItem('rally.lost'", Page);
            StringAssert.Contains("if (unfinished || window.rallyLight) localStorage.setItem('rally.safeStart', '1')", Page, "GameController.PhoneBudget.cs reads it");
            int at = Page.IndexOf("window.rallyStop = function"), end = Page.IndexOf("stop-copy').onclick", at);
            string stop = Page.Substring(at, end - at);
            Assert.AreEqual(1, stop.Split(new[] { "location.reload()" }, System.StringSplitOptions.None).Length - 1);
            Assert.Greater(stop.IndexOf("location.reload()"), stop.IndexOf("stop-reload').onclick"));
        }
    }
}
