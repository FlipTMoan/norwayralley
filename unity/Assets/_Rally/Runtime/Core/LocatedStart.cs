using System.Collections.Generic;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// "The default start point if no route is selected is current location in free drive mode" (owner 2026-12-14,
    /// tasks/plan_20261214_start_here.md). Pure decisions for a link-less visit: what to do with the browser's answer
    /// (<see cref="Decide"/>), whether a position is in the country the game has data for (<see cref="Covered"/>), and on which
    /// level of road a start goes (<see cref="PickLayer"/>). The LOG lines never carry coordinates.
    /// </summary>
    public static class LocatedStart
    {
        /// <summary>How long the browser may take once asked (navigator.geolocation timeout; a prompt left open is timed here too).</summary>
        public const int TimeoutMs = 8000;
        /// <summary>A fix this old (ms) is good enough: the start only needs the area.</summary>
        public const int MaxAgeMs = 5 * 60 * 1000;
        /// <summary>START ENGINE waits this long (ms) for the answer, a permission prompt included; then the default start (Oslo).</summary>
        public const int PromptWaitMs = 15000;
        /// <summary>
        /// A position this close (m) to the ~1 km land outline (Geo NorwayOutline) still counts, when the route map's mask (land, fjords
        /// and sea out to the economic zone, land borders within 150 m: the template's norway-outline.json) could not be had: the
        /// outline cuts coastal towns (Kirkenes 0.5 km, Henningsvær 2.2 km outside it).
        /// </summary>
        public const double OutlineBuffer = 3000;
        /// <summary>A tunnel counts this much (m) further than an open road or a bridge deck: a phone over a tunnel is on the ground.</summary>
        public const double TunnelPenalty = 60;

        /// <summary>The browser's answer (geo.jslib RallyGeoRead's state).</summary>
        public enum Fix : byte { Pending = 0, Position = 1, Denied = 2, Unavailable = 3, Timeout = 4, Error = 5 }

        /// <summary>What to do: keep waiting, load free drive at the position, stay on the default start (logged), or drop a late answer.</summary>
        public enum Act : byte { Wait, Switch, Stay, Ignore }

        /// <summary>
        /// One answer (or none yet): <paramref name="covered"/> whether the position is in Norway (<see cref="Covered"/>),
        /// <paramref name="started"/> START ENGINE was pressed or the drive runs, <paramref name="otherStage"/> a route, room stage or
        /// saved route was loaded since, <paramref name="inRoom"/> a friends room is open. <paramref name="log"/> is the LOG line (no
        /// coordinates), null when there is nothing to say.
        /// </summary>
        public static Act Decide(Fix fix, bool covered, bool started, bool otherStage, bool inRoom, out string log)
        {
            log = null;
            if (fix == Fix.Pending) return Act.Wait;
            if (otherStage) { log = "location: a stage was picked first, staying on it"; return Act.Ignore; }
            if (fix != Fix.Position) { log = "location: " + Why(fix) + " - starting in Oslo"; return Act.Stay; }
            if (started) { log = "location: came after the drive started, staying here"; return Act.Ignore; }
            if (inRoom) { log = "location: not used in a friends room"; return Act.Ignore; }
            if (!covered) { log = "location: outside Norway - starting in Oslo"; return Act.Stay; }
            log = "location: starting free drive where you are";
            return Act.Switch;
        }

        /// <summary>The words for a fix that has no position.</summary>
        public static string Why(Fix fix) => fix switch
        {
            Fix.Denied => "not shared",
            Fix.Unavailable => "not available in this browser",
            Fix.Timeout => "no answer",
            _ => "not found",
        };

        /// <summary>
        /// Inside the rings (even-odd, as NorwayOutline.Contains and the route map's mask) or within <paramref name="bufferM"/> of one of
        /// their edges (an equirectangular distance: fine at a few km). The mask needs no buffer; the land outline <see cref="OutlineBuffer"/>.
        /// </summary>
        public static bool Covered(LatLon p, IReadOnlyList<List<LatLon>> rings, double bufferM = 0)
        {
            if (rings == null || rings.Count == 0) return false;
            bool inside = false;
            double kx = 111320.0 * math.cos(math.radians(p.Lat)), ky = 110574.0, best = double.PositiveInfinity;
            foreach (var ring in rings)
                for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
                {
                    var a = ring[i]; var b = ring[j];
                    if ((a.Lat > p.Lat) != (b.Lat > p.Lat) && p.Lon < (b.Lon - a.Lon) * (p.Lat - a.Lat) / (b.Lat - a.Lat) + a.Lon) inside = !inside;
                    var pa = new double2((a.Lon - p.Lon) * kx, (a.Lat - p.Lat) * ky);
                    var ab = new double2((b.Lon - a.Lon) * kx, (b.Lat - a.Lat) * ky);
                    double l2 = math.lengthsq(ab);
                    double t = l2 > 0 ? math.saturate(-math.dot(pa, ab) / l2) : 0;
                    best = math.min(best, math.length(pa + ab * t));
                }
            return inside || best <= bufferM;
        }

        /// <summary>
        /// Which road a start goes on, from the nearest car road's distance on each level (+infinity: none): 0 on the ground, 1 a
        /// bridge deck, 2 a tunnel (<see cref="TunnelPenalty"/> further), −1 none. Ties go to the ground, then the deck.
        /// </summary>
        public static int PickLayer(double ground, double deck, double tunnel)
        {
            double t = tunnel + TunnelPenalty;
            if (double.IsPositiveInfinity(ground) && double.IsPositiveInfinity(deck) && double.IsPositiveInfinity(tunnel)) return -1;
            if (ground <= deck && ground <= t) return 0;
            return deck <= t ? 1 : 2;
        }
    }
}
