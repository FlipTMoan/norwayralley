using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>
    /// The one reader every message from another player goes through (<see cref="Session.OnHostData"/>, <see cref="Session.OnGuestData"/>;
    /// plan_20261223_internet_multiplayer §4): a known type, no bigger than it can honestly be, only the fields the type has, numbers that
    /// are finite and possible, names and ids of the allowed characters. What comes out is a new message with nothing else in it, and that is
    /// what the game sees and the host passes on. A type it does not know comes out empty (a newer build's message: ignored, not a fault).
    /// </summary>
    public static class MessageCheck
    {
        /// <summary>Bytes of JSON: any message; the few that carry lists (<see cref="Long"/>). Over it peer.jslib does not even hand it on.</summary>
        public const int MaxBytes = 4096, MaxBytesLong = 65536;
        const double Far = 3e6, MaxSpeed = 200, Day = 86400000, Clock = 1e12;
        const int MaxPeers = 16, MaxRows = 64, MaxQuery = 300;

        static bool Long(string t) => t == "route" || t == "board" || t == RoomSky.MessageType || t == TopTenCodec.MessageType || t == RouteShare.MessageType;

        /// <summary>The message with only what belongs in it, or null when something in it is wrong.</summary>
        public static Dictionary<string, object> Clean(Dictionary<string, object> m, int bytes = 0)
        {
            string t = m?.Str("t");
            if (string.IsNullOrEmpty(t) || t.Length > 16 || bytes > (Long(t) ? MaxBytesLong : MaxBytes)) return null;
            var r = new Fields(m);
            r.To["t"] = t;
            r.May("seq", 1, int.MaxValue);
            switch (t)
            {
                case "s":
                    r.Need("x", -Far, Far); r.Need("y", -1000, 10000); r.Need("z", -Far, Far);
                    r.Need("h", -1e6, 1e6); r.Need("p", -10, 10); r.Need("r", -10, 10); r.Need("v", -MaxSpeed, MaxSpeed);
                    r.May("hp", 0, 100); r.May("sd", 0, Far); r.May("ln", 0, 1); r.May("pg", 0, 1e6);
                    r.May("vx", -MaxSpeed, MaxSpeed); r.May("vz", -MaxSpeed, MaxSpeed); r.May("w", -50, 50);
                    r.May("q", 0, int.MaxValue); r.May("at", -Clock, Clock);
                    r.Kind("k"); r.Name("n"); r.Id("from", true);
                    break;
                case Bump.MessageType:
                    if (!(Bump.Decode(m) is Bump b)) return null;
                    foreach (var kv in b.Encode()) r.To[kv.Key] = kv.Value;
                    r.May("at", -Clock, Clock); r.Id("to", true); r.Id("from", true);
                    break;
                case "ack": r.Need("seq", 0, int.MaxValue); break;
                case "hb": r.Need("ts", -Clock, Clock); break;
                case "hbr": r.Need("ts", -Clock, Clock); r.May("at", -Clock, Clock); break;
                case "go": r.Need("atMs", -Clock, Clock); break;
                case "leave": r.Need("id"); break;
                case "join": return Player(m, r) ? r.To : null;
                case "hello":
                {
                    r.Need("slot", 0, MaxRows); r.May("hs", 0, 1); r.Id("pass", false);
                    if (m.Obj("host") is Dictionary<string, object> h)
                    {
                        var host = new Fields(h);
                        host.Name("name"); host.Kind("kind");
                        r.To["host"] = host.To;
                    }
                    var peers = new List<object>();
                    foreach (var o in m.Arr("peers") ?? new List<object>())
                    {
                        if (peers.Count >= MaxPeers || !(o is Dictionary<string, object> po)) return null;
                        var p = new Fields(po);
                        if (!Player(po, p)) return null;
                        peers.Add(p.To);
                    }
                    r.To["peers"] = peers;
                    break;
                }
                case "wait": break;
                case "no": r.Id("why", false); break;
                case "rules": r.Need("hs", 0, 1); break;
                case "route":
                {
                    // A stage as a share link says it, "?route=osrm:59.1,6.1;59.2,6.2;driving": never an address. The game reads it with ShareLinks and
                    // builds its own from what it understood (GameController.OnRoomRoute). The old JS game sends other fields: without a query.
                    if (!(m.Obj("route") is Dictionary<string, object> from)) return null;
                    var route = new Fields(from);
                    route.Kind("kind");
                    if (from.Get("query") != null)
                    {
                        if (!(from.Str("query") is string q) || !IsStageQuery(q)) return null;
                        route.To["query"] = q;
                    }
                    route.May("seed", 0, double.MaxValue);
                    if (route.Bad) return null;
                    r.To["route"] = route.To;
                    break;
                }
                case "result": return Result(r) ? r.To : null;
                case "board":
                {
                    var rows = new List<object>();
                    foreach (var o in m.Arr("results") ?? new List<object>())
                    {
                        if (rows.Count >= MaxRows || !(o is Dictionary<string, object> ro)) return null;
                        var row = new Fields(ro);
                        if (!Result(row)) return null;
                        rows.Add(row.To);
                    }
                    r.To["results"] = rows;
                    break;
                }
                // These have their own readers, which drop bad entries one by one (TopTenCodec.Read, RouteShare.Read, RoomSky.Decode).
                case TopTenCodec.MessageType:
                    if (TopTenCodec.Read(m) == null) return null;
                    r.Copy("key", "name", "entries");
                    break;
                case RouteShare.MessageType:
                    if (RouteShare.Read(m) == null) return null;
                    r.Copy("id", "from", "routes");
                    break;
                case RoomSky.MessageType:
                    r.Need("utc", -4.1e12, 4.1e12); r.Need("at", -Clock, Clock); r.May("fs", 0, 100); r.May("pk", 0, 100);
                    r.May("pm", 0, 1000); r.May("mf", -1e6, 1e6); r.May("gf", -1e6, 1e6);
                    r.Copy("tc", "w", "wi", "fc", "au");
                    foreach (var o in m.Arr("fc") ?? new List<object>())
                        if (o is List<object> step)
                            for (int i = 1; i < step.Count; i++) if (step[i] is double d && !(Math.Abs(d) <= 5000)) return null;
                    break;
            }
            return r.Bad ? null : r.To;
        }

        static bool Player(Dictionary<string, object> from, Fields r)
        {
            r.Need("id"); r.Name("name"); r.Kind("kind"); r.May("slot", -1, MaxRows);
            return !r.Bad;
        }

        static bool Result(Fields r)
        {
            r.Name("name"); r.Need("timeMs", 0, Day); r.May("penaltyMs", 0, Day);
            return !r.Bad;
        }

        /// <summary>A share link's query for a stage and nothing that could be an address.</summary>
        static bool IsStageQuery(string q)
        {
            if (q.Length < 2 || q.Length > MaxQuery || q[0] != '?') return false;
            foreach (char c in q)
                if (!(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || "?&=:;,.-+%_".IndexOf(c) >= 0)) return false;
            return true;
        }

        /// <summary>Copies the fields that are right from a message; one that is wrong spoils it (<see cref="Bad"/>), one that is missing only when it is needed.</summary>
        sealed class Fields
        {
            readonly Dictionary<string, object> from;
            public readonly Dictionary<string, object> To = new Dictionary<string, object>();
            public bool Bad;
            public Fields(Dictionary<string, object> from) { this.from = from; }

            public void May(string key, double min, double max)
            {
                var v = from.Get(key);
                if (v == null) return;
                if (v is double d && d >= min && d <= max) To[key] = d; else Bad = true;   // NaN fails both comparisons
            }

            public void Need(string key, double min, double max) { if (from.Get(key) == null) Bad = true; else May(key, min, max); }

            /// <summary>A player's id that must be there and is not the host's.</summary>
            public void Need(string key) { if (from.Get(key) == null) Bad = true; else Id(key, false); }

            public void Id(string key, bool hostToo)
            {
                var v = from.Get(key);
                if (v == null) return;
                if (v is string s && RoomCodes.IsId(s) && (hostToo || s != "host")) To[key] = s; else Bad = true;
            }

            /// <summary>A name as it may be shown (one with nothing left of it is left out).</summary>
            public void Name(string key) { if (RoomCodes.CleanName(from.Str(key)) is string s) To[key] = s; }
            public void Kind(string key) { if (RoomCodes.CleanKind(from.Str(key)) is string s) To[key] = s; }
            public void Copy(params string[] keys) { foreach (var k in keys) if (from.Get(k) is object v) To[k] = v; }
        }
    }

    /// <summary>
    /// How much one connection may send and get wrong: <see cref="PerSecond"/> messages in the long run with a reserve that covers a game that
    /// stood still while it loaded (everything of that time arrives at once), and three strikes within a minute.
    /// </summary>
    public sealed class MessageGuard
    {
        public const double PerSecond = 60, Reserve = 1200, StrikeMs = 60000;
        public const int MaxStrikes = 3;
        double left = Reserve, at = double.NaN, lastFlood = double.NegativeInfinity;
        readonly Queue<double> strikes = new Queue<double>();

        /// <summary>One more message at <paramref name="nowMs"/>; false when it is one too many (dropped; a strike once a second while it goes on).</summary>
        public bool Take(double nowMs)
        {
            if (!double.IsNaN(at)) left = Math.Min(Reserve, left + Math.Max(0, nowMs - at) / 1000 * PerSecond);
            at = nowMs;
            if (left >= 1) { left--; return true; }
            if (nowMs - lastFlood >= 1000) { lastFlood = nowMs; Strike(nowMs); }
            return false;
        }

        public void Strike(double nowMs) { strikes.Enqueue(nowMs); }

        /// <summary>Three faults within a minute.</summary>
        public bool Out(double nowMs)
        {
            while (strikes.Count > 0 && nowMs - strikes.Peek() > StrikeMs) strikes.Dequeue();
            return strikes.Count >= MaxStrikes;
        }
    }
}
