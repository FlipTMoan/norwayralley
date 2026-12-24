namespace Rally.Gameplay
{
    /// <summary>
    /// Nothing loads before START ENGINE (owner 2026-12-19: "Do not start loading location data at start. Instead use a generated
    /// background image. Only start loading game data when user clicks start (for current location if no route or spot is chosen,
    /// if chosen use that)"; tasks/plan_20261219_slow_start.md). Pure decisions for GameController.StartChoice.cs: what START loads
    /// (<see cref="Of"/>) and the few starts that still load at once (<see cref="LoadsAtOnce"/>).
    /// </summary>
    public static class StartChoice
    {
        /// <summary>What START ENGINE loads: the chosen route, the chosen spot, or free drive where the player is (asked then).</summary>
        public enum Where : byte { Route, Spot, Here }

        /// <summary>
        /// A link (or a route picked on CHOOSE ROUTE) with <c>route=</c> or <c>seed=</c> is a route; <c>drive=</c> or an <c>at=</c> alone is a
        /// spot; nothing of these (settings and debug flags do not count) is "where you are".
        /// </summary>
        public static Where Of(string query)
        {
            var link = ShareLinks.Parse(query);
            if (link != null) return link.Value.Kind == ShareLinks.Kind.Free ? Where.Spot : Where.Route;
            return ShareLinks.ParseState(query).At != null ? Where.Spot : Where.Here;
        }

        /// <summary>
        /// The starts that load without waiting for START: a drive the phone dropped and the game carries on (it was running),
        /// <c>?bench</c> and <c>&amp;qsweep</c> (measurements that drive or stand by themselves), and editor / batch runs (PreviewShots,
        /// PlayMode tests: no browser, no player). Everything else, on every device, waits for START.
        /// </summary>
        public static bool LoadsAtOnce(bool resumed, bool bench, bool qsweep, bool editor) => resumed || bench || qsweep || editor;

        /// <summary>The start screen's line while nothing is loaded.</summary>
        public static string Prompt(Where w) => w switch
        {
            Where.Route => "START ENGINE LOADS THE CHOSEN ROUTE",
            Where.Spot => "START ENGINE LOADS FREE DRIVE AT THE CHOSEN SPOT",
            _ => "START ENGINE LOADS FREE DRIVE WHERE YOU ARE",
        };

        /// <summary>A located start's query (<c>?drive=…</c> first, GameController.LoadHere) without the fix: a second try asks where the player is
        /// again, and the coordinates stay out of the link.</summary>
        public static string WithoutSpot(string query) => query.IndexOf('&') is var i && i >= 0 ? query.Substring(i + 1) : "";

        /// <summary>The start screen's line after a load that failed; START ENGINE loads the same choice again (GameController.StartChoice.cs).</summary>
        public static string Failed(System.Exception e) => $"LOAD FAILED: {e.Message.TrimEnd('.', ' ')} · START ENGINE TRIES AGAIN";

        /// <summary>
        /// The route button's text (owner 2026-12-22): CHOOSE ROUTE until something is chosen, then the chosen route's or place's
        /// <paramref name="name"/>; without one the place nearest the start (<paramref name="from"/>), and for a route also the one
        /// nearest its finish (<paramref name="to"/>, null when it has none).
        /// </summary>
        public static string ButtonText(Where w, string name, string from, string to)
        {
            if (w == Where.Here) return "CHOOSE ROUTE";
            string text = !string.IsNullOrEmpty(name) ? name
                : string.IsNullOrEmpty(from) ? "CHOOSE ROUTE"
                : w == Where.Route && !string.IsNullOrEmpty(to) && to != from ? from + " → " + to : from;
            return text.ToUpperInvariant();
        }

        /// <summary>The LOG's words (never coordinates).</summary>
        public static string Words(Where w) => w switch
        {
            Where.Route => "the chosen route",
            Where.Spot => "free drive at the chosen spot",
            _ => "free drive where you are (asking the browser now)",
        };
    }
}
