using System.Text.RegularExpressions;

namespace Rally.Gameplay
{
    /// <summary>The LOG of the GPS tracking mode (GameController.Gps.cs): what it does, and nothing of where the player is. Pure, for tests.</summary>
    public static class GpsLog
    {
        /// <summary>What the mode does now, in words.</summary>
        public static string State(bool has, bool loading, bool leap, double age, bool still, in GpsPose p)
            => !has ? "waiting for the first position" : loading ? "loading the place" : leap ? "putting the car there" : !p.Valid ? "no position good enough for a road yet"
                : age > 5 && !still ? p.Tunnel ? "going on through a tunnel without a signal" : "no signal, going on along the road and slowing down" : p.OnRoad ? "following on the road" : "following off the roads";

        static readonly Regex Degrees = new Regex(@"(?<![\d.])(\d{1,2}\.\d\d)\d+"),
            Grid = new Regex(@"\bE-?\d{3,}(\.\d+)? N\d{5,}(\.\d+)?|(?<![\d.])-?\d{1,7},\d{7}\b|\((-?\d+), ?(-?\d{3,})\)|\bway \d+");

        /// <summary>A LOG line with nothing that tells where the player is closer than 0.01°: degrees cut to two decimals, grid places, map tiles and road numbers left out.</summary>
        public static string WithoutPlace(string line) => Degrees.Replace(Grid.Replace(line, "(place)"), "$1");
    }
}
