using System;
using NUnit.Framework;
using Rally.Gameplay;

namespace Rally.Tests.Edit.Gameplay
{
    /// <summary>The debug window's text and place (owner 2026-12-11: copyable, more information, not under the position map).</summary>
    public class DebugReportTests
    {
        [Test]
        public void ClockGivesUtcAndOsloTime()
        {
            Assert.AreEqual("2026-12-11 10:15:03 UTC · 11:15:03 Oslo", DebugReport.Clock(new DateTime(2026, 12, 11, 10, 15, 3, DateTimeKind.Utc)));
            Assert.AreEqual("2026-07-01 22:30:00 UTC · 00:30:00 Oslo", DebugReport.Clock(new DateTime(2026, 7, 1, 22, 30, 0, DateTimeKind.Utc)), "summer time");
        }

        [Test]
        public void SnapshotStartsWithStampPageAndHere()
        {
            string page = DebugReport.PageUrl("https://example.org/norwayralley/unity/", "?route=osrm:60.1,6.2;60.2,6.3;driving&t=2026-12-24T15:00");
            Assert.AreEqual("https://example.org/norwayralley/unity/?route=osrm:60.1,6.2;60.2,6.3;driving&t=2026-12-24T15:00", page);
            Assert.AreEqual("https://example.org/unity/", DebugReport.PageUrl("https://example.org/unity/", ""));
            string snap = DebugReport.Snapshot("LINE 1\nLINE 2", new DateTime(2026, 12, 11, 10, 15, 3, DateTimeKind.Utc), page, "");
            var lines = snap.Split('\n');
            Assert.AreEqual("Grand Tour Norway debug snapshot 2026-12-11T10:15:03Z", lines[0]);
            Assert.AreEqual("page " + page, lines[1]);
            Assert.AreEqual("here -", lines[2], "no car: no here link");
            StringAssert.Contains("\n\nLINE 1\nLINE 2\n", snap);
        }

        [Test]
        public void HereKeepsTheSettingsAndDropsTheStage()
        {
            Assert.AreEqual("drive=61.1148,10.46429&car=porsche&w=fog&t=2026-12-24T15:00",
                DebugReport.HereQuery("route=osrm:60.1,6.2;60.2,6.3;driving&car=porsche&w=fog&t=2026-12-24T15:00", "?drive=61.1148,10.46429"));
            Assert.AreEqual("drive=1,2", DebugReport.HereQuery("?seed=ab12;59,10", "?drive=1,2"));
            Assert.AreEqual("drive=1,2", DebugReport.HereQuery("", "?drive=1,2"));
        }

        [Test]
        public void RoadLineLeavesOutWhatIsUnknown()
        {
            Assert.AreEqual("road Rv13 Vossevegen · primary · OSM way 4045 · 7.5 m wide · limit 60 km/h (sign 60) · 1.2 m from the centre line · bridge",
                DebugReport.Road("Vossevegen", "Rv13", "primary", 4045, 7.5f, 60, 60, 1.23, true, false));
            Assert.AreEqual("road Storgata · residential · OSM way 7 · 6.0 m wide · limit 30 km/h (sign) · 0.0 m from the centre line",
                DebugReport.Road("Storgata", null, "residential", 7, 6f, 0, 30, 0.01, false, false));
            Assert.AreEqual("road E6 · 3.4 m from the centre line · tunnel", DebugReport.Road("E6", "E6", null, 0, 0f, 0, 0, 3.4, false, true));
            Assert.AreEqual("road (no name) · track · OSM way 9 · 3.0 m wide · limit 80 km/h (OSM) · 2.0 m from the centre line",
                DebugReport.Road(null, null, "track", 9, 3f, 80, 0, 2, false, false));
        }

        [Test]
        public void RecentProblemsAreTheLastWarningsOldestFirst()
        {
            var log = new[]
            {
                "10:00:00.000 INFO a", "10:00:01.000 WARN one", "10:00:02.000 ERR  two", "10:00:03.000 INFO b",
                "10:00:04.000 WARN three", "10:00:05.000 WARN " + new string('x', 300), "10:00:06.000 INFO c",
            };
            string got = DebugReport.RecentProblems(log.Length, i => log[i], 3, 40);
            var lines = got.Split('\n');
            Assert.AreEqual(3, lines.Length);
            Assert.AreEqual("10:00:02.000 ERR  two", lines[0]);
            Assert.AreEqual("10:00:04.000 WARN three", lines[1]);
            Assert.AreEqual(40, lines[2].Length, "cut to the width");
            StringAssert.EndsWith("...", lines[2]);
            Assert.AreEqual("", DebugReport.RecentProblems(1, i => log[0]));
        }

        [Test]
        public void ShortAgentNamesBrowserAndSystem()
        {
            Assert.AreEqual("Chrome 131 · Windows", DebugReport.ShortAgent("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36"));
            Assert.AreEqual("Edge 131 · Windows", DebugReport.ShortAgent("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36 Edg/131.0.2903.70"));
            Assert.AreEqual("Firefox 133 · Linux", DebugReport.ShortAgent("Mozilla/5.0 (X11; Linux x86_64; rv:133.0) Gecko/20100101 Firefox/133.0"));
            Assert.AreEqual("Safari 18 · iOS", DebugReport.ShortAgent("Mozilla/5.0 (iPhone; CPU iPhone OS 18_1 like Mac OS X) AppleWebKit/605.1.15 (KHTML, like Gecko) Version/18.1 Mobile/15E148 Safari/604.1"));
            Assert.AreEqual("Chrome 131 headless · Linux", DebugReport.ShortAgent("Mozilla/5.0 (X11; Linux x86_64) AppleWebKit/537.36 (KHTML, like Gecko) HeadlessChrome/131.0.0.0 Safari/537.36"));
            Assert.AreEqual("Chrome 130 · Android", DebugReport.ShortAgent("Mozilla/5.0 (Linux; Android 14; Pixel 8) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Mobile Safari/537.36"));
            Assert.AreEqual("-", DebugReport.ShortAgent(""));
        }

        [Test]
        public void ParseRectReadsFractionsOrNothing()
        {
            Assert.IsTrue(DebugReport.ParseRect("0.7,0.1,0.99,0.4", out var l, out var t, out var r, out var b));
            Assert.AreEqual(0.7f, l, 1e-6f); Assert.AreEqual(0.1f, t, 1e-6f); Assert.AreEqual(0.99f, r, 1e-6f); Assert.AreEqual(0.4f, b, 1e-6f);
            Assert.IsFalse(DebugReport.ParseRect("", out _, out _, out _, out _), "closed map");
            Assert.IsFalse(DebugReport.ParseRect("0.7,0.1,0.99", out _, out _, out _, out _));
            Assert.IsFalse(DebugReport.ParseRect("0.7,0.4,0.6,0.1", out _, out _, out _, out _), "inverted");
        }

        [Test]
        public void PanelStepsAsideFromTheMap()
        {
            // no map: right under the pace-note box
            var p = DebugReport.Placement(1280, 720, false, 0, 0, 0, 0);
            Assert.AreEqual(DebugReport.PanelTop, p.Top); Assert.AreEqual(DebugReport.Margin, p.Right);
            Assert.AreEqual(720 - DebugReport.PanelTop - DebugReport.BottomReserve, p.MaxHeight);

            // the map top right on a wide view (320 of 1280 px wide, from y 84 to 324): the panel goes to its left, at the same top
            float l = (1280 - 12 - 320) / 1280f, t = 84 / 720f, r = (1280 - 12) / 1280f, b = 324 / 720f;
            p = DebugReport.Placement(1280, 720, true, l, t, r, b);
            Assert.AreEqual(DebugReport.PanelTop, p.Top);
            float panelRight = 1280 - p.Right, mapLeft = l * 1280;
            Assert.LessOrEqual(panelRight, mapLeft - 1f, "the panel's right edge left of the map");
            Assert.GreaterOrEqual(panelRight - DebugReport.PanelWidth, DebugReport.Margin - 0.01f, "still on screen");

            // a narrow view (a phone, 34 vw map): no room beside it, so under it
            l = 0.62f; r = 0.98f; t = 0.12f; b = 0.42f;
            p = DebugReport.Placement(480, 720, true, l, t, r, b);
            Assert.AreEqual(DebugReport.Margin, p.Right);
            Assert.Greater(p.Top, b * 720, "under the map");
            Assert.GreaterOrEqual(p.MaxHeight, DebugReport.MinHeight);
        }
    }
}
