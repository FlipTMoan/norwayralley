using System.Globalization;
using System.Text;

namespace Rally.Core
{
    /// <summary>
    /// A name or title from a player, a map or a link as one line that every label, the room server and a file can take: no control characters,
    /// no format characters (joiners, direction marks: they are not seen and change what is read), no half of a cut emoji, no private-use characters
    /// and no tags (labels read them).
    /// </summary>
    public static class PlainText
    {
        /// <param name="gap">true: a space where a control character or a tag's bracket stood; false: nothing</param>
        /// <returns>null when nothing is left</returns>
        public static string Clean(string text, int max, bool gap)
        {
            if (text == null) return null;
            var sb = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    var pair = CharUnicodeInfo.GetUnicodeCategory(text, i);
                    if (pair != UnicodeCategory.PrivateUse && pair != UnicodeCategory.Format) sb.Append(c).Append(text[i + 1]);
                    i++;
                    continue;
                }
                switch (char.GetUnicodeCategory(c))
                {
                    case UnicodeCategory.Control: case UnicodeCategory.LineSeparator: case UnicodeCategory.ParagraphSeparator: if (gap) sb.Append(' '); break;
                    case UnicodeCategory.Format: case UnicodeCategory.Surrogate: case UnicodeCategory.PrivateUse: break;
                    default: if (c != '<' && c != '>') sb.Append(c); else if (gap) sb.Append(' '); break;
                }
            }
            string s = sb.ToString().Trim();
            if (s.Length > max) s = s.Substring(0, char.IsHighSurrogate(s[max - 1]) ? max - 1 : max).TrimEnd();   // never half a pair
            return s.Length > 0 ? s : null;
        }
    }
}
