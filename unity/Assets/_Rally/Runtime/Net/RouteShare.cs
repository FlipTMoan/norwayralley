using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>A saved route as friends see it: its name, profile, two ends and length; <see cref="Friend"/> is who sent it.</summary>
    public sealed class SharedRoute
    {
        public string Name, Profile, Friend;
        public LatLon A, B;
        public double LengthM;
        /// <summary>The top 10 route key (<see cref="TopTen.RouteKey"/>): the same ends and profile are the same route.</summary>
        public string Key => TopTen.RouteKey(Profile, A.Lat, A.Lon, B.Lat, B.Lon);
        /// <summary>The key of the same route driven the other way.</summary>
        public string KeyReversed => TopTen.RouteKey(Profile, B.Lat, B.Lon, A.Lat, A.Lon);
    }

    /// <summary>
    /// MY ROUTES shared in a room (tasks/plan_20261215_route_sync.md): the message <c>{ t: 'routes', id, from, routes: [{ name,
    /// profile, a: [lat, lon], b: [lat, lon], km }] }</c> (only the two ends a player picked, as a share link carries them) and
    /// the friends' lists in memory, one per sender id, the newest replacing the one before. Old clients ignore the type.
    /// </summary>
    public static class RouteShare
    {
        public const string MessageType = "routes";
        public const int MaxRoutes = 50, MaxFriends = 8, MaxName = 60;
        public const double MaxKm = 3000;
        static readonly string[] Profiles = { "driving", "cycling", "foot" };

        static List<object> Point(LatLon p) => new List<object> { Math.Round(p.Lat, 5), Math.Round(p.Lon, 5) };

        /// <summary>A route name as shown: trimmed, no control characters, at most <see cref="MaxName"/> characters (null when nothing is left).</summary>
        public static string CleanName(string name)
        {
            if (name == null) return null;
            var sb = new System.Text.StringBuilder();
            foreach (char c in name) sb.Append(char.IsControl(c) || c == '<' || c == '>' ? ' ' : c);   // no tags: labels read them
            string s = sb.ToString().Trim();
            if (s.Length > MaxName) s = s.Substring(0, MaxName).TrimEnd();
            return s.Length > 0 ? s : null;
        }

        /// <summary>A route that may be shown and kept: a name, a known profile, both ends in Norway and apart, a sane length.</summary>
        public static bool Valid(SharedRoute r) =>
            r != null && r.Name != null && CleanName(r.Name) == r.Name && Array.IndexOf(Profiles, r.Profile) >= 0
            && NorwayOutline.IsInNorway(r.A) && NorwayOutline.IsInNorway(r.B)
            && (Math.Abs(r.A.Lat - r.B.Lat) > 2e-5 || Math.Abs(r.A.Lon - r.B.Lon) > 2e-5)
            && r.LengthM >= 0 && r.LengthM <= MaxKm * 1000;

        /// <summary>Our routes to the room (at most <see cref="MaxRoutes"/>, the first ones: newest first in MY ROUTES).</summary>
        public static Dictionary<string, object> Message(string playerId, string playerName, IEnumerable<SharedRoute> routes)
        {
            var list = new List<object>();
            foreach (var r in routes)
            {
                if (list.Count >= MaxRoutes) break;
                list.Add(new Dictionary<string, object>
                {
                    { "name", r.Name ?? "" }, { "profile", r.Profile ?? "driving" }, { "a", Point(r.A) }, { "b", Point(r.B) }, { "km", Math.Round(r.LengthM / 1000, 3) },
                });
            }
            return new Dictionary<string, object> { { "t", MessageType }, { "id", playerId ?? "" }, { "from", playerName ?? "" }, { "routes", list } };
        }

        static LatLon? ReadPoint(List<object> l) =>
            l != null && l.Count >= 2 && l[0] is double lat && l[1] is double lon && !double.IsNaN(lat) && !double.IsNaN(lon) ? new LatLon(lat, lon) : (LatLon?)null;

        /// <summary>A received message: the sender id and name and its valid routes (at most <see cref="MaxRoutes"/> read; bad ones dropped and counted). Null without a sender id.</summary>
        public static (string Id, string From, List<SharedRoute> Routes, int Dropped)? Read(Dictionary<string, object> msg)
        {
            string id = msg?.Str("id");
            if (string.IsNullOrEmpty(id) || id.Length > 40) return null;
            string from = TopTen.CleanName(msg.Str("from")) ?? "friend";
            var routes = new List<SharedRoute>();
            int dropped = 0;
            var list = msg.Arr("routes");
            if (list != null)
                for (int i = 0; i < list.Count; i++)
                {
                    if (i >= MaxRoutes) { dropped += list.Count - MaxRoutes; break; }
                    var d = list[i] as Dictionary<string, object>;
                    var a = ReadPoint(d?.Arr("a")); var b = ReadPoint(d?.Arr("b"));
                    double km = d?.Num("km", 0) ?? 0;
                    var r = d == null || a == null || b == null ? null : new SharedRoute
                    {
                        Name = CleanName(d.Str("name")), Profile = d.Str("profile") ?? "driving", A = a.Value, B = b.Value, LengthM = double.IsNaN(km) ? -1 : km * 1000, Friend = from,
                    };
                    if (Valid(r)) routes.Add(r); else dropped++;
                }
            return (id, from, routes, dropped);
        }
    }

    /// <summary>The friends' routes of this room session: one list per friend, shown once per route and not when it is our own.</summary>
    public sealed class FriendRoutes
    {
        readonly Dictionary<string, List<SharedRoute>> byFriend = new Dictionary<string, List<SharedRoute>>();
        readonly List<string> order = new List<string>();

        public int FriendCount => byFriend.Count;

        /// <summary>A friend's list replaces the one before (their deletes and renames show). Over <see cref="RouteShare.MaxFriends"/>, the first sender goes. True when it changed.</summary>
        public bool Set(string friendId, List<SharedRoute> routes)
        {
            if (string.IsNullOrEmpty(friendId)) return false;
            if (byFriend.TryGetValue(friendId, out var old) && Same(old, routes)) return false;
            if (!order.Contains(friendId)) order.Add(friendId);
            byFriend[friendId] = routes ?? new List<SharedRoute>();
            while (order.Count > RouteShare.MaxFriends) { byFriend.Remove(order[0]); order.RemoveAt(0); }
            return true;
        }

        static bool Same(List<SharedRoute> a, List<SharedRoute> b)
        {
            if (a.Count != (b?.Count ?? 0)) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Key != b[i].Key || a[i].Name != b[i].Name || a[i].Friend != b[i].Friend) return false;
            return true;
        }

        public void Clear() { byFriend.Clear(); order.Clear(); }

        /// <summary>
        /// The rows to show: each route once (the same key either way from two friends: the first friend's), never one that
        /// <paramref name="mine"/> says is already in MY ROUTES (by key, either way), friends in the order they first sent.
        /// </summary>
        public List<SharedRoute> Rows(Func<SharedRoute, bool> mine)
        {
            var seen = new HashSet<string>();
            var rows = new List<SharedRoute>();
            foreach (var f in order)
                foreach (var r in byFriend[f])
                {
                    if (seen.Contains(r.Key) || seen.Contains(r.KeyReversed) || (mine != null && mine(r))) continue;
                    seen.Add(r.Key);
                    rows.Add(r);
                }
            return rows;
        }
    }
}
