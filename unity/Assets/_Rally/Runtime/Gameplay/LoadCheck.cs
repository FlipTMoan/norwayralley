using System;
using System.Collections.Generic;
using System.Text;
using Rally.Geo;

namespace Rally.Gameplay
{
    /// <summary>
    /// The load check (2026-12-02: "not all signs are loaded … a checklist when loading is done showing any missing bits giving
    /// the user a chance to retry"): per data type how many of the wanted tiles have it, and for the signs how many plates were
    /// drawn and how many were dropped away from every drawn road. Pure, so tests can read it; the HUD shows it with RETRY.
    /// </summary>
    public static class LoadCheck
    {
        public readonly struct Row
        {
            public readonly string Name; public readonly int Done, Total; public readonly string Note;
            /// <summary>Everything in (a note alone, like dropped plates, is a warning, not a gap).</summary>
            public bool Complete => Done >= Total;
            public Row(string name, int done, int total, string note = null) { Name = name; Done = done; Total = total; Note = note; }
            public override string ToString() => $"{(Complete ? (Note != null ? "!" : "OK") : "MISSING")} {Name} {Done}/{Total}{(Note != null ? " - " + Note : "")}";
        }

        /// <summary>
        /// The rows: terrain (<paramref name="terrainReady"/> of <paramref name="terrainWanted"/>), each overlay type over
        /// <paramref name="tiles"/> (types without a source are left out, as <see cref="OverlayFetch.Outstanding"/> does), then the
        /// signs drawn. A type still missing tiles names its service's pause.
        /// </summary>
        public static List<Row> Rows(int terrainReady, int terrainWanted, IEnumerable<TileOverlay> tiles, OverlayFetch fetch)
        {
            int n = 0, roads = 0, features = 0, surfaces = 0, signs = 0, lights = 0, signals = 0, cover = 0, signsDone = 0, placed = 0, offRoad = 0;
            foreach (var d in tiles)
            {
                n++;
                if (d.Roads != null) roads++;
                if (d.Features != null) features++;
                if (d.Surfaces != null) surfaces++;
                if (d.Signs != null) signs++;
                if (d.Lights != null) lights++;
                if (d.Signals != null) signals++;
                if (d.Cover != null) cover++;
                if (d.SignsDone) { signsDone++; placed += d.SignsPlaced; offRoad += d.SignsOffRoad; }
            }
            var b = fetch.Breakers;
            string Pause(CircuitBreaker c) => c.IsOpen ? $"{b.NameOf(c)} paused {Math.Ceiling(c.RemainingMs / 1000)} s" : null;
            var rows = new List<Row>
            {
                new Row("Terrain", terrainReady, terrainWanted, terrainReady < terrainWanted ? Pause(b.Dtm) : null),
                new Row("OSM roads", roads, n, roads < n ? Pause(b.Overpass) : null),
                new Row("OSM houses and water", features, n, features < n ? Pause(b.Overpass) : null),
            };
            if (fetch.Surfaces != null) rows.Add(new Row("NVDB road surfaces", surfaces, n, surfaces < n ? Pause(b.Nvdb) : null));
            if (fetch.Signs != null) rows.Add(new Row("NVDB signs", signs, n, signs < n ? Pause(b.Nvdb) : null));
            if (fetch.Lights != null) rows.Add(new Row("NVDB street lights", lights, n, lights < n ? Pause(b.Nvdb) : null));
            if (fetch.Signals != null) rows.Add(new Row("NVDB traffic lights", signals, n, signals < n ? Pause(b.Nvdb) : null));
            rows.Add(new Row("Forest", cover, n, cover < n ? Pause(b.Sr16) : null));
            if (fetch.Signs != null)
                rows.Add(new Row("Signs placed", signsDone, signs, offRoad > 0 ? $"{placed} drawn, {offRoad} with no drawn road within {Rally.World.SignPlacement.SearchRadius:0} m" : $"{placed} drawn"));
            return rows;
        }

        /// <summary>Anything missing (a tile without some data, or signs not placed yet).</summary>
        public static bool AnyMissing(List<Row> rows) { foreach (var r in rows) if (!r.Complete) return true; return false; }

        /// <summary>A line per row for the log.</summary>
        public static string Text(List<Row> rows)
        {
            var sb = new StringBuilder();
            foreach (var r in rows) sb.Append(sb.Length > 0 ? "; " : "").Append(r);
            return sb.ToString();
        }
    }
}
