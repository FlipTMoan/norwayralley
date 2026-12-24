using System;
using System.Collections.Generic;

namespace Rally.Net
{
    /// <summary>The TEAM popup's state (<see cref="TeamStatus.StateOf"/>).</summary>
    public enum RoomState { Out, Joining, Host, Guest }

    /// <summary>One player of a friends room as the TEAM popup and the TEAM overlay show it (TeamStatus.Build).</summary>
    public struct TeamRow
    {
        public string Key, Name, Kind;
        public int Slot;
        /// <summary>The grid paint (RoomCodes.PaintForSlot), 0xRRGGBB.</summary>
        public int Paint;
        public bool Me, Host, Learner;
        /// <summary>Health %, −1 unknown (a JS player or an older build sends none).</summary>
        public int Health;
        /// <summary>Metres along the stage, −1 off a stage or unknown.</summary>
        public int StageM;
        /// <summary>Heartbeat round trip in ms, −1 unknown (and for yourself).</summary>
        public double PingMs;
        /// <summary>Milliseconds since anything was heard from the player (0 for yourself), +∞ before the first word.</summary>
        public double SilentMs;
        /// <summary>The link to a directly connected player: LAN direct / via internet / relayed / connecting; "" when not direct.</summary>
        public string Path;
        /// <summary>Stage time with penalties when finished (the room's board), −1 otherwise.</summary>
        public double FinishMs;
        /// <summary>The last known position in the room frame (StatePacket x / z).</summary>
        public double X, Z;
        public bool HasPos;
    }

    /// <summary>
    /// TEAM (owner 2026-12-17): the room's players with health, connection, progress and finish, built from a <see cref="Session"/>
    /// and our own row, sorted the way the popup and the driving overlay list them, plus the short texts they show. Pure: tests
    /// build it from a session over a fake transport.
    /// </summary>
    public static class TeamStatus
    {
        /// <summary>Silent longer than this: SLOW; longer than <see cref="Session.TimeoutMs"/>: NO SIGNAL.</summary>
        public const double SlowMs = 2000;

        /// <summary>The start screen's button: TEAM, or TEAM 3 in a room of three (TEAM while still connecting), TEAM 3 · 1 ASKS while somebody knocks.</summary>
        public static string ButtonText(Session s) => StateOf(s) is RoomState.Host or RoomState.Guest ? $"TEAM {s.PlayerCount}" + (s.Knocks.Count > 0 ? $" · {s.Knocks.Count} ASKS" : "") : "TEAM";

        public static bool InRoom(Session s) => s != null && !s.Closed && (!string.IsNullOrEmpty(s.Code) || s.ViaServer);

        /// <summary>
        /// Where the player stands (room UI tidy-up 2026-12-18): OUT of a room, JOINING (a guest whose host has not answered or not said yes yet, or
        /// who lost the host and is reconnecting), HOST or GUEST. A guest's code is set before the host answers, so "has a code" is
        /// not "is in the room".
        /// </summary>
        public static RoomState StateOf(Session s)
        {
            if (!InRoom(s)) return RoomState.Out;
            if (s.IsHost) return RoomState.Host;
            return s.Peers.ContainsKey("host") && !s.Waiting ? RoomState.Guest : RoomState.Joining;
        }

        /// <summary>What the TEAM popup shows in each state: the host / join row, the join card (QR, code, link), the player rows, LEAVE ROOM, the status line.</summary>
        public static (bool hostJoin, bool joinCard, bool players, bool leave, bool status) Sections(RoomState st) => st switch
        {
            RoomState.Out => (true, false, false, false, true),
            RoomState.Joining => (false, false, false, true, true),
            _ => (false, true, true, true, false),
        };

        /// <summary>The short line over the player rows: "PLAYERS · 3 · YOU HOST", "PLAYERS · 2 · GUEST", "CONNECTING TO ROOM KQ7M…".</summary>
        public static string Heading(Session s) => StateOf(s) switch
        {
            RoomState.Host => $"PLAYERS · {s.PlayerCount} · YOU HOST",
            RoomState.Guest => $"PLAYERS · {s.PlayerCount} · GUEST" + (s.HostAway ? " · HOST IS AWAY" : ""),
            RoomState.Joining => s.HostAway ? "THE HOST IS AWAY · WAITING…"
                : s.Waiting ? (s.Code != null ? $"ROOM {s.Code} · " : "") + "WAITING FOR THE HOST TO LET YOU IN…" : $"CONNECTING TO {(s.Code != null ? "ROOM " + s.Code : "THE ROOM")}…",
            _ => "",
        };

        /// <summary>Why a guest is not (or no longer) in the room, from the host's <c>no</c>.</summary>
        public static string WhyNot(string why) => why switch
        {
            "refused" => "The host said no.",
            "no-answer" => "The host did not answer.",
            "locked" => "The room is locked.",
            "full" => "The room is full.",
            "removed" => "The host removed you from this room.",
            "no-room" => "There is no room with this code.",
            "no-ticket" => "This invite has ended. Ask for a new link.",
            "no-place" => "The room does not know you any more: come in again by link or code.",
            "wait" => "Too many tries. Wait a minute and try again.",
            "other-version" => "You and the host have different versions of the game: reload the page, both of you.",
            "busy" => "Too many are waiting at this room. Try again in a minute.",
            "bad-message" => "The room server does not understand this version of the game: reload the page.",
            "host-left" => "The host closed the room.",
            "host-gone" => "The host was away for too long: the room is closed.",
            "elsewhere" => "You are in this room in another tab.",
            "messages" => "The host's game could not read what this game sent. Reload the page to get the newest version.",
            _ => "The host closed the connection.",
        };

        /// <summary>
        /// The TEAM key (Y, gamepad d-pad up, the TEAM chip): on the start screen it opens or closes the popup; while driving it
        /// switches the compact overlay (the game keeps running) and never leaves the popup open over the drive.
        /// </summary>
        public static (bool popup, bool overlay) Toggle(bool startScreen, bool popup, bool overlay)
            => startScreen ? (!popup, overlay) : (false, !overlay);

        /// <summary>
        /// Everyone in the room: <paramref name="me"/> (Me set, health, stage metres, learner and position filled by the game) and each
        /// peer of <paramref name="s"/>, with the room board's finish times by name. Finished first by time, then furthest along the
        /// stage, then by grid slot.
        /// </summary>
        public static List<TeamRow> Build(Session s, TeamRow me, double nowMs)
        {
            var rows = new List<TeamRow>();
            me.Me = true; me.Host = s.IsHost; me.Slot = s.IsHost ? 0 : Math.Max(0, s.Slot); me.SilentMs = 0; me.PingMs = -1; me.Path = "";
            me.Name ??= s.Name; me.Kind ??= s.Kind;
            rows.Add(me);
            foreach (var kv in s.Peers)
            {
                var p = kv.Value;
                double heard = Math.Max(p.LastHeard, p.Track.LastSeen);
                var r = new TeamRow
                {
                    Key = kv.Key, Name = p.Name ?? p.Track.Name, Kind = p.Kind, Slot = p.Slot, Host = kv.Key == "host",
                    Learner = p.Learner, Health = p.Health, StageM = p.StageM, PingMs = p.PingMs,
                    SilentMs = double.IsNegativeInfinity(heard) ? double.PositiveInfinity : Math.Max(0, nowMs - heard),
                    Path = s.IsHost || kv.Key == "host" ? Session.PathLabel(p.Path) : "",   // a guest links only to the host
                };
                if (p.Track.TrySample(nowMs, out var pose)) { r.X = pose.X; r.Z = pose.Z; r.HasPos = true; }
                rows.Add(r);
            }
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                r.Paint = RoomCodes.PaintForSlot(r.Slot);
                r.FinishMs = -1;
                foreach (var res in s.Results) if (res.Name == r.Name) { r.FinishMs = res.TotalMs; break; }
                rows[i] = r;
            }
            rows.Sort((a, b) =>
            {
                bool fa = a.FinishMs >= 0, fb = b.FinishMs >= 0;
                if (fa != fb) return fa ? -1 : 1;
                if (fa) return a.FinishMs.CompareTo(b.FinishMs);
                if (a.StageM != b.StageM) return b.StageM.CompareTo(a.StageM);
                return (a.Slot < 0 ? int.MaxValue : a.Slot).CompareTo(b.Slot < 0 ? int.MaxValue : b.Slot);
            });
            return rows;
        }

        /// <summary>The connection in a word or two: "" for us (the name says YOU), JOINING, NO SIGNAL, SLOW, else the link and the ping ("via internet · 48 ms").</summary>
        public static string Connection(in TeamRow r)
        {
            if (r.Me) return "";
            if (double.IsPositiveInfinity(r.SilentMs)) return "JOINING";
            if (r.SilentMs > Session.TimeoutMs) return "NO SIGNAL";
            string ping = r.PingMs >= 0 ? FormattableString.Invariant($"{Math.Round(r.PingMs):0} ms") : "";
            string link = string.IsNullOrEmpty(r.Path) || r.Path == "connecting" ? "" : r.Path;
            string ok = r.SilentMs > SlowMs ? "SLOW" : link;
            if (ok.Length > 0 && ping.Length > 0) return ok + " · " + ping;
            return ok.Length > 0 ? ok : ping.Length > 0 ? ping : "connected";
        }

        /// <summary>
        /// Where a player is relative to us: on a stage "+120 m" ahead or "-80 m" behind along it; in free drive the straight distance
        /// ("350 m away", "2.4 km away"); "" for us or when unknown.
        /// </summary>
        public static string Gap(in TeamRow r, in TeamRow me)
        {
            if (r.Me) return "";
            if (r.StageM >= 0 && me.StageM >= 0)
            {
                int d = r.StageM - me.StageM;
                return d == 0 ? "level" : (d > 0 ? "+" : "-") + Distance(Math.Abs(d));
            }
            if (r.HasPos && me.HasPos)
            {
                double dx = r.X - me.X, dz = r.Z - me.Z;
                return Distance(Math.Sqrt(dx * dx + dz * dz)) + " away";
            }
            return "";
        }

        /// <summary>Progress along the stage: "P2 · 3.40 km", or "" when nobody in the room is on a stage.</summary>
        public static string Place(IReadOnlyList<TeamRow> rows, int i)
        {
            var r = rows[i];
            if (r.FinishMs >= 0) return $"P{i + 1} · FINISHED";
            if (r.StageM < 0) return "";
            return FormattableString.Invariant($"P{i + 1} · {r.StageM / 1000.0:0.00} km");
        }

        static string Distance(double m) => m < 1000 ? FormattableString.Invariant($"{Math.Round(m):0} m") : FormattableString.Invariant($"{m / 1000.0:0.0} km");

        /// <summary>A stage time as the HUD clock shows it: 7:21.04.</summary>
        public static string Time(double ms)
        {
            if (ms < 0) return "";
            var t = TimeSpan.FromMilliseconds(ms);
            return $"{(int)t.TotalMinutes}:{t.Seconds:00}.{t.Milliseconds / 10:00}";
        }
    }
}
