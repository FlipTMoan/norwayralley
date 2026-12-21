using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using Rally.UI;

namespace Rally.Tests.Edit
{
    /// <summary>Help's WHAT'S NEW (owner 2026-12-21): the last 5 Unity entries of CHANGES.md, dated, short, at the bottom of Help.</summary>
    public class WhatsNewTests
    {
        const string Sample =
            "# Changes\n\n_Updated 2026-12-21 (…)_\n\n" +
            "## 2026-12-21 (afternoon) — Unity: change log at the bottom of Help\n\n- text\n\n" +
            "## 2026-12-21 — Data: building types for all of Norway\n\n" +
            "## 2026-12-20 (evening) — Unity: `Tåsentunnelen` drivable; **no step** on a bridge\r\n\n" +
            "## 2026-12-19 — bake: heights per window (trial)\n\n" +
            "## 2026-12-19 — Unity web: smaller memory growth\n\n" +
            "## 2026-12-18 — Unity: one — October–February …\n## 2026-12-17 — Unity: two\n## 2026-12-16 — Unity: three\n" +
            "## 2026-12-09\n\n### Unity: an old untitled day\n";

        [Test]
        public void ParsesTheNewestFiveUnitySectionsWithTheirDates()
        {
            var e = WhatsNew.Parse(Sample);
            Assert.AreEqual(5, e.Count);
            CollectionAssert.AreEqual(new[] { "2026-12-21", "2026-12-20", "2026-12-19", "2026-12-18", "2026-12-17" }, e.Select(x => x.date).ToArray());
            Assert.AreEqual("change log at the bottom of Help", e[0].text);
            Assert.AreEqual("Tåsentunnelen drivable; no step on a bridge", e[1].text, "prefix, markdown marks and \\r gone");
            Assert.AreEqual("smaller memory growth", e[2].text, "\"Unity web:\" counts; Data and bake sections are skipped");
            Assert.AreEqual("one - October-February ...", e[3].text, "the UI font has no ellipsis glyph; dashes as -");
            Assert.AreEqual("2026-12-21  change log at the bottom of Help\n", WhatsNew.Format(e.Take(1).ToList()));
        }

        [Test]
        public void LongTitlesKeepWholeClausesOrCutAtAWord()
        {
            string clauses = string.Join("; ", Enumerable.Range(0, 20).Select(i => "clause number " + i));
            string s = WhatsNew.Shorten(clauses);
            Assert.LessOrEqual(s.Length, WhatsNew.MaxChars);
            StringAssert.StartsWith("clause number 0; clause number 1; ", s);
            StringAssert.EndsWith("clause number 5 ...", s, "whole clauses only");
            string words = string.Join(" ", Enumerable.Repeat("word", 60));
            s = WhatsNew.Shorten(words);
            Assert.LessOrEqual(s.Length, WhatsNew.MaxChars);
            StringAssert.EndsWith("word ...", s, "cut at a word");
            Assert.AreEqual("short", WhatsNew.Shorten("short"));
        }

        [Test]
        public void TheRealChangeLogGivesFiveDatedLines()
        {
            var e = WhatsNew.Parse(File.ReadAllText("../CHANGES.md"));
            Assert.AreEqual(WhatsNew.Count, e.Count);
            foreach (var (date, text) in e)
            {
                StringAssert.IsMatch(@"^\d{4}-\d{2}-\d{2}$", date);
                Assert.That(text.Length, Is.InRange(1, WhatsNew.MaxChars));
            }
            for (int i = 1; i < e.Count; i++) Assert.LessOrEqual(string.CompareOrdinal(e[i].date, e[i - 1].date), 0, "newest first");
            // The generated asset (Editor/WhatsNewAsset, written on editor load and before each web build) matches CHANGES.md.
            const string asset = "Assets/_Rally/Runtime/UI/Resources/WhatsNew.txt";
            if (File.Exists(asset)) Assert.AreEqual(WhatsNew.Format(e), File.ReadAllText(asset));
        }

        [Test]
        public void HelpEndsWithWhatsNew()
        {
            var doc = XDocument.Load("Assets/_Rally/Runtime/UI/Hud.uxml").Root;
            var scroll = doc.Descendants().First(x => (string)x.Attribute("name") == "helpScroll");
            var last = scroll.Elements().ToList();
            Assert.AreEqual("helpWhatsNew", (string)last[last.Count - 1].Attribute("name"), "the change log is the last thing in Help");
            Assert.AreEqual("helpWhatsNewHead", (string)last[last.Count - 2].Attribute("name"));
            Assert.AreEqual("WHAT'S NEW", (string)last[last.Count - 2].Attribute("text"));
        }
    }
}
