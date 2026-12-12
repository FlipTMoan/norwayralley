using System;
using System.Globalization;

namespace Rally.Geo
{
    /// <summary>
    /// The version sweep (owner, 2026-12-11: cached data is "not removed unless versioning requires it or user asks for it"): the
    /// only automatic deletion besides a damaged entry fetched again. An entry is obsolete when its key carries a version no
    /// reader of either game asks for any more:
    /// <list type="bullet">
    /// <item><c>osmroads{N}:…</c> (Unity's road regions) with N below <see cref="OldestRoadsVersionRead"/>: bumped with
    /// <see cref="OverpassQuery.RoadsVersion"/> (a change of <see cref="OverpassQuery.BuildRoads"/> or its tags). A change that
    /// keeps reading the previous version as a fallback (as <c>overpass2/3</c> are) must lower <see cref="OldestRoadsVersionRead"/>.</item>
    /// <item>bundle files (<c>…/data/{folder}/{file}?v={stamp}</c>) whose stamp is not the manifest's stamp for that folder now
    /// (<see cref="BundleSource.StaleRule"/>): a re-bake of one folder (bake_global.py "stamps") removes that folder's old copies,
    /// the rest stays.</item>
    /// <item>weather forecasts (<c>{url}#yyyy-MM-ddTHH</c>, kind "weather") more than an hour before the current one: only the current
    /// hour is ever read.</item>
    /// </list>
    /// Kept on purpose: <c>overpass2:</c>/<c>overpass3:</c> (still read where no current <c>overpass{N}:</c> answer is cached), <c>overpass4:</c> (before glaciers; not read, kept),
    /// <c>overpass:</c> (the JS game's key on the same origin) and every key the JS game writes. A change of the cache's own
    /// record format would add a rule here.
    /// </summary>
    public static class CacheVersions
    {
        /// <summary>The oldest road-region version a reader still asks for; older <c>osmroads</c> keys are swept.</summary>
        public const int OldestRoadsVersionRead = OverpassQuery.RoadsVersion;

        /// <summary>Is the entry obsolete by a version in its key (the roads and weather rules; the bundle rule is separate)?</summary>
        public static bool Obsolete(CacheEntryInfo e, DateTime nowUtc)
        {
            string k = e.Key ?? "";
            if (k.StartsWith("osmroads", StringComparison.Ordinal))
            {
                int colon = k.IndexOf(':');
                return colon > 8 && int.TryParse(k.Substring(8, colon - 8), NumberStyles.None, CultureInfo.InvariantCulture, out int v) && v < OldestRoadsVersionRead;
            }
            if (e.Kind == "weather")
            {
                int hash = k.LastIndexOf('#');
                return hash >= 0 && DateTime.TryParseExact(k.Substring(hash + 1), "yyyy-MM-ddTHH", CultureInfo.InvariantCulture,
                           DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var hour)
                       && hour < new DateTime(nowUtc.Year, nowUtc.Month, nowUtc.Day, nowUtc.Hour, 0, 0, DateTimeKind.Utc).AddHours(-1);
            }
            return false;
        }
    }
}
