using System;
using System.Collections.Generic;
using System.Globalization;

namespace Rally.Core
{
    /// <summary>One run on a route's top 10 (tasks/plan_20261213_route_top10.md §2).</summary>
    public struct TopTenEntry
    {
        public string Name, Player, Car, Tyres, Version;
        /// <summary>The stage clock with penalties, as the finish shows it.</summary>
        public double TimeMs;
        /// <summary>When it was driven (Unix ms).</summary>
        public double Date;
        /// <summary>Driven in learner mode: shown with the red L, kept on this device only (never sent to or taken from friends).</summary>
        public bool Learner;
        /// <summary>The clock (ms) about every 2 km of the route (StageRecord); null: not known (runs before 2026-12-22).</summary>
        public double[] Splits;
    }

    /// <summary>One route's list: its display name, when it was last driven here, the ten best drivers, and this player's best learner run.</summary>
    public sealed class TopTenRoute
    {
        public string Name;
        public double Last;
        public readonly List<TopTenEntry> Entries = new List<TopTenEntry>();
        public TopTenEntry? Learner;
    }

    /// <summary>
    /// The route top 10, merged between friends (plan_20261213_route_top10): one best normal run per player id, sorted by time,
    /// then date, then player id (so a merge gives the same list on every device), at most ten. Learner runs (owner 2026-12-15):
    /// only this player's own single best learner run per route is kept, beside the list; it never replaces a normal best, takes no
    /// one of the ten places, and is shown (marked L) only while it beats the player's own normal run on the list, or they have none.
    /// </summary>
    public static class TopTen
    {
        public const int Max = 10, MaxName = 16, MaxRoutes = 200;
        /// <summary>Faster than this (km/h over the route) is not a real run.</summary>
        public const double MaxKmh = 400;

        /// <summary>The key of a route with a fixed start and finish: <c>r1:</c> + a stable hash of profile and the two ends (5 decimals); the way driven counts.</summary>
        public static string RouteKey(string profile, double latA, double lonA, double latB, double lonB)
        {
            string s = string.Format(CultureInfo.InvariantCulture, "{0}|{1:0.00000},{2:0.00000}>{3:0.00000},{4:0.00000}", profile ?? "", latA, lonA, latB, lonB);
            ulong h = 14695981039346656037UL;   // FNV-1a 64
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return "r1:" + h.ToString("x16", CultureInfo.InvariantCulture);
        }

        /// <summary>A name as stored and shown: trimmed, printable, at most <see cref="MaxName"/> characters (null when nothing is left).</summary>
        public static string CleanName(string name)
        {
            if (name == null) return null;
            var sb = new System.Text.StringBuilder();
            foreach (char c in name.Trim()) if (!char.IsControl(c) && c != '<' && c != '>') sb.Append(c);   // no tags: labels read them
            string s = sb.ToString().Trim();
            if (s.Length > MaxName) s = s.Substring(0, MaxName).TrimEnd();
            return s.Length > 0 ? s : null;
        }

        /// <summary>A run that may go on a list: a time over zero and no faster than <see cref="MaxKmh"/> over <paramref name="routeM"/> (0: unknown), a printable name, a player id.</summary>
        public static bool Valid(in TopTenEntry e, double routeM = 0)
        {
            if (!(e.TimeMs > 0) || double.IsInfinity(e.TimeMs)) return false;
            if (routeM > 0 && e.TimeMs < routeM / (MaxKmh / 3.6) * 1000) return false;
            if (string.IsNullOrEmpty(e.Player) || e.Player.Length > 40) return false;
            return e.Name != null && CleanName(e.Name) == e.Name;
        }

        /// <summary>a before b: faster, then earlier, then the lower player id.</summary>
        public static int Compare(TopTenEntry a, TopTenEntry b)
        {
            int c = a.TimeMs.CompareTo(b.TimeMs);
            if (c == 0) c = a.Date.CompareTo(b.Date);
            if (c == 0) c = string.CompareOrdinal(a.Player, b.Player);
            return c;
        }

        /// <summary>
        /// A finished run onto the route's list. Normal: the player's better run replaces their entry; it returns the place (0-based)
        /// when the list changed, else −1. Learner: kept as the player's learner best when faster than the one before; it returns 0
        /// when it changed, else −1. A learner run never touches the normal entries.
        /// </summary>
        public static int Add(TopTenRoute route, TopTenEntry e)
        {
            if (!Valid(e)) return -1;
            if (e.Learner)
            {
                if (route.Learner is TopTenEntry old && old.Player == e.Player && Compare(old, e) <= 0) return -1;
                route.Learner = e;
                return 0;
            }
            var before = route.Entries.FindIndex(x => x.Player == e.Player);
            if (before >= 0 && Compare(route.Entries[before], e) <= 0) return -1;
            var merged = Merge(route.Entries, new[] { e });
            int at = merged.FindIndex(x => x.Player == e.Player && x.TimeMs == e.TimeMs && x.Date == e.Date);
            if (at < 0) return -1;
            route.Entries.Clear(); route.Entries.AddRange(merged);
            return at;
        }

        /// <summary>The union by player id with each player's best normal run, sorted, the first ten (commutative and idempotent). Learner and invalid runs are left out.</summary>
        public static List<TopTenEntry> Merge(IEnumerable<TopTenEntry> a, IEnumerable<TopTenEntry> b, double routeM = 0)
        {
            var best = new Dictionary<string, TopTenEntry>();
            void Take(IEnumerable<TopTenEntry> list)
            {
                if (list == null) return;
                foreach (var e in list)
                    if (!e.Learner && Valid(e, routeM) && (!best.TryGetValue(e.Player, out var o) || Compare(e, o) < 0)) best[e.Player] = e;
            }
            Take(a); Take(b);
            var all = new List<TopTenEntry>(best.Values);
            all.Sort(Compare);
            if (all.Count > Max) all.RemoveRange(Max, all.Count - Max);
            return all;
        }

        /// <summary>
        /// The rows to show: the ten normal entries, and this player's learner best placed by time when it beats their own normal
        /// entry (or they have none on the list). Place is 1..10 for normal rows and 0 for the learner row.
        /// </summary>
        public static List<(int Place, TopTenEntry Entry)> Rows(TopTenRoute route, string player)
        {
            var rows = new List<(int, TopTenEntry)>();
            for (int i = 0; i < route.Entries.Count; i++) rows.Add((i + 1, route.Entries[i]));
            if (route.Learner is TopTenEntry l && l.Player == player)
            {
                int own = route.Entries.FindIndex(x => x.Player == player);
                if (own < 0 || l.TimeMs < route.Entries[own].TimeMs)
                {
                    int at = rows.FindIndex(r => Compare(l, r.Item2) < 0);
                    rows.Insert(at < 0 ? rows.Count : at, (0, l));
                }
            }
            return rows;
        }
    }

    /// <summary>Every route's list, as saved in localStorage <c>rally.top10</c>; one owner (the game) changes it and saves it.</summary>
    public sealed class TopTenStore
    {
        public const int Version = 1;
        /// <summary>A newer game's save (v &gt; 1): kept untouched, never written over.</summary>
        public bool ReadOnly;
        public readonly Dictionary<string, TopTenRoute> Routes = new Dictionary<string, TopTenRoute>();

        public TopTenRoute Get(string key, string name)
        {
            if (!Routes.TryGetValue(key, out var r)) Routes[key] = r = new TopTenRoute { Name = name };
            if (string.IsNullOrEmpty(r.Name)) r.Name = name;
            return r;
        }

        /// <summary>Over <see cref="TopTen.MaxRoutes"/> routes, the ones driven longest ago go.</summary>
        public void Trim()
        {
            if (Routes.Count <= TopTen.MaxRoutes) return;
            var keys = new List<string>(Routes.Keys);
            keys.Sort((a, b) => Routes[b].Last.CompareTo(Routes[a].Last));
            for (int i = TopTen.MaxRoutes; i < keys.Count; i++) Routes.Remove(keys[i]);
        }
    }
}
