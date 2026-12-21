using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace Rally.UI
{
    /// <summary>
    /// WHAT'S NEW at the bottom of Help (owner 2026-12-21: "a short change log with dates and changes for the last 5 entries"):
    /// the newest <see cref="Count"/> Unity sections of CHANGES.md, one line each, "date  title". A section counts when its heading
    /// is <c>## YYYY-MM-DD[ (…)] — Unity…: title</c>; data, bake and docs-only sections (no "Unity" title) are left out. The title
    /// loses its "Unity: " prefix and markdown marks and is cut to <see cref="MaxChars"/>: whole "; " clauses while they fit, else
    /// at a word, with "..." (the UI font has no "…"; "—" and "–" become "-" to be safe). <c>Editor/WhatsNewAsset</c> writes the
    /// result to <c>Resources/WhatsNew.txt</c> (not in git) before every web build and when the editor loads, so it always matches
    /// CHANGES.md.
    /// </summary>
    public static class WhatsNew
    {
        public const int Count = 5, MaxChars = 120;
        public const string ResourceName = "WhatsNew";

        static readonly Regex Heading = new Regex(@"^##\s+(\d{4}-\d{2}-\d{2})\b[^—]*—\s*Unity[^:]*:\s*(.+)$");

        /// <summary>The newest <paramref name="count"/> Unity sections of CHANGES.md as (date, short title), newest first.</summary>
        public static List<(string date, string text)> Parse(string changesMd, int count = Count)
        {
            var list = new List<(string, string)>();
            foreach (var raw in changesMd.Split('\n'))
            {
                var m = Heading.Match(raw.TrimEnd('\r'));
                if (!m.Success) continue;
                list.Add((m.Groups[1].Value, Shorten(Clean(m.Groups[2].Value))));
                if (list.Count == count) break;
            }
            return list;
        }

        /// <summary>The lines shown in Help: "2026-12-21  title", one per entry.</summary>
        public static string Format(List<(string date, string text)> entries)
        {
            var sb = new StringBuilder();
            foreach (var (date, text) in entries) sb.Append(date).Append("  ").Append(text).Append('\n');
            return sb.ToString();
        }

        static string Clean(string s) => s.Replace("**", "").Replace("`", "").Replace('—', '-').Replace('–', '-').Replace("…", "...").Trim();

        /// <summary>Whole "; " clauses while they fit in <see cref="MaxChars"/>; a first clause too long is cut at a word; " ..." marks the cut.</summary>
        public static string Shorten(string s)
        {
            if (s.Length <= MaxChars) return s;
            var clauses = s.Split(new[] { "; " }, System.StringSplitOptions.None);
            string kept = clauses[0];
            if (kept.Length <= MaxChars)
            {
                for (int i = 1; i < clauses.Length && kept.Length + 2 + clauses[i].Length <= MaxChars - 4; i++) kept += "; " + clauses[i];
                return kept + " ...";
            }
            int cut = kept.LastIndexOf(' ', MaxChars - 4);
            return kept.Substring(0, cut > 0 ? cut : MaxChars - 4).TrimEnd(',', ';', ' ') + " ...";
        }
    }
}
