using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>What an opened invite link says before anything connects (the server's <c>card</c>).</summary>
    public struct InviteCard
    {
        public string Host, Stage;
        public int Players, Max;
        public bool HostAway, Locked, Ask;
    }

    /// <summary>
    /// A room on the room server (server/PROTOCOL.md; plan_20261223_internet_multiplayer step 3): the server knows who is in, asks the host,
    /// keeps the places over a reload or a lost line, and passes the WebRTC handshake on; nobody learns anybody's address before they are in.
    /// Driving is as in a PeerJS room: the direct channels carry the same messages, and this only decides who may open them. The newcomer
    /// calls, the host answers. No server found: Session.Host / Join go on with PeerJS.
    /// </summary>
    public sealed partial class Session
    {
        /// <summary>What our builds say to each other while driving. Raise it when old and new builds can no longer drive together.</summary>
        public const int GameProtocol = 1;
        public const string PlaceKey = "rally.place";

        /// <summary>The room is on the room server.</summary>
        public bool ViaServer { get; private set; }
        /// <summary>Host: the invite link's ticket.</summary>
        public string Ticket { get; private set; }
        /// <summary>The host has no line to the server (reloading, or in another app): it keeps the room for ten minutes.</summary>
        public bool HostAway { get; private set; }
        /// <summary>Somebody's build is too old: true = ours (RELOAD helps), false = the host's or the server.</summary>
        public event Action<bool> OtherVersion;
        /// <summary><c>?server=</c> in the link names this unknown server: may it be used? (<see cref="PeerBridge.RoomAllow"/>)</summary>
        public event Action<string> AskServer;

        sealed class Member { public string Name, Kind; public int Slot; }
        readonly Dictionary<string, Member> members = new Dictionary<string, Member>();
        string roomId, myId, secret, stageName = "";
        bool greeted;                                    // the WebSocket is up
        bool line;                                       // and we are in the room on it
        bool returning;                                  // we have asked for the place we had before a reload
        /// <summary>Host: removed members the server has not confirmed yet, and whether they are banned.</summary>
        readonly Dictionary<string, bool> gone = new Dictionary<string, bool>();
        double lineAt = double.PositiveInfinity, lineBackoffMs;

        static Dictionary<string, object> Msg(string t, params (string k, object v)[] more)
        {
            var m = new Dictionary<string, object> { { "t", t } };
            foreach (var (k, v) in more) if (v != null) m[k] = v;
            return m;
        }

        // ---- finding it, coming in ----

        /// <summary>The server found and greeted; false: there is none (or it is newer than us and we reload): use PeerJS.</summary>
        /// <param name="only">this address or none: what we are about to say is for that server alone</param>
        async Task<bool> OpenServer(string only = null)
        {
            if (greeted) return true;
            Listen();
            var r = await Handshake(() => PeerBridge.RoomConnect(GameProtocol, only), e => e.Ev != "server" ? null
                : e.Type == "none" || e.Type == "lost" ? "none" : e.Type != "msg" ? null
                : e.Msg?.Str("t") == "welcome" ? "ok" : e.Msg?.Str("t") == "reload" ? "none" : null, AnswerMs, e => e.Ev == "server" && e.Type == "ask" ? QuestionMs : 0);
            if (r != "ok") CloseServer();
            return r == "ok";
        }

        void CloseServer() { PeerBridge.RoomClose(); greeted = false; }

        /// <summary>Ask the server something and wait for one of <paramref name="answers"/>; a <c>no</c> to it becomes an exception with the words; null when it
        /// cannot help here (no such room, full of rooms, a word of ours it does not take): then PeerJS.</summary>
        async Task<string> AskServerFor(Dictionary<string, object> ask, params string[] answers)
        {
            string t = ask.Str("t"), why = null;
            var r = await Handshake(() => PeerBridge.RoomSend(ask), e =>
            {
                if (e.Ev != "server") return null;
                if (e.Type == "lost") { why = "lost"; return "no"; }
                string got = e.Msg?.Str("t");
                if (got == "no" && (e.Msg.Str("to") == t || e.Msg.Str("to") == "knock" && t == "join")) { why = e.Msg.Str("why"); return "no"; }
                return Array.IndexOf(answers, got) >= 0 ? got : null;
            }, AnswerMs, e => e.Ev == "server" && e.Msg?.Str("t") == "waiting" ? KnockMs + AnswerMs : 0);   // the host has been asked: its time and a little
            if (r == null) why = "lost";
            else if (r != "no") return r;
            if (why == "no-room" || t == "create" && (why == "busy" || why == "lost") || why == "bad-message" && (t == "create" || t == "knock")) return null;
            throw new Exception(why == "lost" ? "The line to the room server dropped. Try again." : TeamStatus.WhyNot(why));
        }

        async Task<bool> HostOnServer()
        {
            if (!await OpenServer()) return false;
            if (await AskServerFor(Msg("create", ("name", Name), ("car", Kind), ("stage", stageName)), "in") != null) return true;
            CloseServer();
            return false;
        }

        /// <summary>By code: knock and wait for the host's yes. False: no server, or no such room on it (an older build's, or the host fell back).</summary>
        async Task<bool> KnockOnServer(string code)
        {
            if (code.Length != RoomCodes.CodeLength || !await OpenServer()) return false;
            Code = code;
            if (await AskServerFor(Msg("knock", ("code", code), ("name", Name), ("car", Kind)), "in") == null) { Waiting = false; CloseServer(); return false; }
            await ReachHost();
            return true;
        }

        /// <summary>What an invite link offers; nothing connects to anybody and the host is not told. Null: no server.</summary>
        public async Task<InviteCard?> Look(string ticket)
        {
            IsHost = false;
            if (!await OpenServer()) return null;
            InviteCard? card = null;
            void Read(PeerEvent e)
            {
                if (e.Ev != "server" || e.Msg?.Str("t") != "card") return;
                card = new InviteCard
                {
                    Host = RoomCodes.CleanName(e.Msg.Str("host")) ?? "A friend", Stage = RouteShare.CleanName(e.Msg.Str("stage")) ?? "",
                    Players = (int)e.Msg.Num("players", 0), Max = (int)e.Msg.Num("max", MaxPlayers),
                    HostAway = e.Msg.Get("hostAway") is bool a && a, Locked = e.Msg.Get("locked") is bool l && l, Ask = e.Msg.Get("ask") is bool k && k,
                };
            }
            PeerBridge.Event += Read;
            try { await AskServerFor(Msg("peek", ("ticket", ticket)), "card"); }
            finally { PeerBridge.Event -= Read; }
            return card;
        }

        /// <summary>JOIN on the invite card (after <see cref="Look"/>).</summary>
        public async Task JoinInvite(string ticket)
        {
            if (!await OpenServer()) throw new Exception("The room server does not answer. Ask your friend for the room code.");
            await AskServerFor(Msg("join", ("ticket", ticket), ("name", Name), ("car", Kind)), "in");
            await ReachHost();
        }

        /// <summary>After a reload of the page: our place back, from this tab's storage. False: there is none, or the room is gone.</summary>
        public async Task<bool> Return(string place)
        {
            var o = Json.ParseObject(place);
            string url = o.Str("url");
            if (string.IsNullOrEmpty(url)) return false;
            roomId = o.Str("room"); myId = o.Str("you"); secret = o.Str("secret"); Ticket = o.Str("ticket");
            locked = o.Get("locked") is bool l && l;
            foreach (var g in o.Arr("gone") ?? new List<object>()) if (g is string id) gone[id] = true;
            if (!await OpenServer(url)) return false;   // the secret is that server's: a link to another one must not get it
            returning = true;
            await AskServerFor(Msg("back", ("room", roomId), ("id", myId), ("secret", secret)), "in");
            if (!IsHost && !HostAway) await ReachHost();
            return true;
        }

        /// <summary>The code of the room a stored place is in; null when it came by an invite link or cannot be read.</summary>
        public static string PlaceCode(string place) { try { return Json.ParseObject(place).Str("code"); } catch (FormatException) { return null; } }

        /// <summary>Whether a stored place was the host's.</summary>
        public static bool PlaceIsHosts(string place) { try { return Json.ParseObject(place).Get("mine") is bool b && b; } catch (FormatException) { return false; } }

        /// <summary>Guest: the direct connection to the host, within a time a relay needs too.</summary>
        async Task ReachHost()
        {
            if (HostAway) return;   // it is called at 'here'
            string ok = await Handshake(() => PeerBridge.RoomCall(hostId), e => e.Ev == "conn-open" && e.Id == hostId && e.Label == "" ? "ok" : null, JoinTimeoutMs);
            if (ok != "ok") throw new Exception("In the room, but no direct connection to the host: one of the two networks blocks it.");
            Status?.Invoke("Connected to the room.");
        }

        // ---- what the server says ----

        void OnServerEvent(PeerEvent e)
        {
            if (e.Type == "ask") AskServer?.Invoke(e.Message);
            else if (e.Type == "lost") LineLost(0);
            else if (e.Type == "msg" && e.Msg != null) OnServer(e.Msg);
        }

        /// <summary>One message of the protocol. Public for the tests.</summary>
        public void OnServer(Dictionary<string, object> m)
        {
            string id = m.Str("id");
            switch (m.Str("t"))
            {
                case "welcome":
                    greeted = true;
                    if (ViaServer && !line && secret != null) PeerBridge.RoomSend(Msg("back", ("room", roomId), ("id", myId), ("secret", secret)));   // after a lost line
                    break;
                case "reload": OtherVersion?.Invoke(m.Str("old") == "game"); break;
                case "waiting":
                    Waiting = true;
                    HostAway = m.Get("hostAway") is bool ha && ha;
                    Status?.Invoke(HostAway ? "The host is away; waiting…" : "Waiting for the host to let you in…");
                    break;
                case "in": In(m); break;
                case "came":
                    if (m.Obj("member") is Dictionary<string, object> c) Add(c);
                    break;
                case "left":
                    if (id == null) break;
                    members.Remove(id);
                    if (gone.Remove(id)) KeepPlace();   // the server has taken the REMOVE
                    transport.Disconnect(id);
                    if (IsHost) DropPeer(id, "left");
                    break;
                case "away":
                case "here":
                {
                    bool away = m.Str("t") == "away";
                    if (id != hostId || IsHost) break;
                    HostAway = away;
                    if (Peers.ContainsKey(HostKey)) break;   // the direct connection goes on
                    if (away) { rejoinAt = double.PositiveInfinity; Status?.Invoke("The host is away, the room waits for up to ten minutes."); }
                    else { RejoinBackoffMs = 0; rejoinAt = now(); }   // it reloaded: call it again
                    break;
                }
                case "knock":
                {
                    var k = new Knock { Id = m.Str("knock"), Name = RoomCodes.CleanName(m.Str("name")) ?? "guest", Kind = RoomCodes.CleanKind(m.Str("car")) ?? "porsche", At = double.PositiveInfinity, Server = true };
                    if (Knocks.Exists(o => o.Id == k.Id)) break;   // told again after a lost line
                    Knocks.Add(k);
                    Knocked?.Invoke(k);
                    break;
                }
                case "knock-gone": Knocks.RemoveAll(k => k.Id == m.Str("knock")); break;
                case "room": locked = m.Get("locked") is bool l && l; break;
                case "link": Ticket = m.Str("ticket"); KeepPlace(); break;
                case "no":
                    if (m.Str("why") == "other-version") OtherVersion?.Invoke(m.Num("you", 0) < m.Num("host", 0));
                    else if (m.Str("to") == "back" && ViaServer) ServerRoomGone();
                    break;
                case "bye":
                    LineLost(Math.Max(500, m.Num("retryMs", 2000)));
                    if (!(m.Get("kept") is bool kept && kept)) ServerRoomGone();
                    break;
                case "closed":
                {
                    string why = m.Str("why") ?? "";
                    if (why == "idle" || why == "too-fast" || why == "bad-messages") break;   // the line ends, not the room: 'lost' follows
                    ForgetPlace();
                    Close();
                    Refused?.Invoke(why);
                    break;
                }
            }
        }

        void In(Dictionary<string, object> m)
        {
            bool ours = ViaServer || returning;   // back in a room we had: a host's REMOVE and LOCK from while the line was down count
            roomId = m.Str("room"); myId = m.Str("you"); secret = m.Str("secret") ?? secret;
            Ticket = m.Str("ticket") ?? Ticket;
            Code = m.Str("code") ?? Code;
            bool lockedThere = m.Get("locked") is bool l && l;
            string host = m.Str("host");
            IsHost = host == myId;
            if (!IsHost || !ours) locked = lockedThere;
            if (!IsHost) hostId = host;
            ViaServer = line = true;
            returning = false;
            Waiting = HostAway = false;
            lineAt = double.PositiveInfinity; lineBackoffMs = 0;
            members.Clear();
            foreach (var o in m.Arr("members") ?? new List<object>())
                if (o is Dictionary<string, object> c)
                {
                    Add(c);
                    if (c.Str("id") == host && !IsHost) HostAway = c.Get("away") is bool a && a;
                }
            if (members.TryGetValue(myId, out var me)) Name = me.Name;   // after a reload: what the others know us as
            if (IsHost)
            {
                if (stageName.Length > 0) PeerBridge.RoomSend(Msg("set", ("stage", stageName)));
                if (locked != lockedThere) PeerBridge.RoomSend(Msg("set", ("locked", locked)));
                foreach (var id in new List<string>(gone.Keys)) if (members.Remove(id)) PeerBridge.RoomSend(Msg("remove", ("id", id), ("ban", gone[id]))); else gone.Remove(id);
            }
            KeepPlace();
        }

        void Add(Dictionary<string, object> c)
        {
            if (c.Str("id") is string id && RoomCodes.IsId(id) && id != HostKey)
                members[id] = new Member { Name = RoomCodes.CleanName(c.Str("name")) ?? "guest", Kind = RoomCodes.CleanKind(c.Str("car")) ?? "porsche", Slot = (int)Math.Max(0, Math.Min(MaxPlayers - 1, c.Num("slot", 1))) };
        }

        /// <summary>Host: a direct connection opened. Only a member's can (one we removed is none, also when the server has not heard it: In): the server passed the handshake on, and the names are the server's.</summary>
        void MemberConnected(string id)
        {
            if (!members.TryGetValue(id, out var m)) { transport.Disconnect(id); return; }
            rememberedSlots[m.Name] = (m.Slot, now());
            AcceptGuest(id, m.Name, m.Kind, ctl: true);
        }

        /// <summary>Host: a member is out for good. Remembered until the server says <c>left</c>: it may not hear us just now.</summary>
        void RemoveMember(string id, bool ban)
        {
            members.Remove(id);
            gone[id] = ban;
            PeerBridge.RoomSend(Msg("remove", ("id", id), ("ban", ban)));
            KeepPlace();
        }

        void AnswerKnock(Knock k, bool yes)
        {
            Knocks.Remove(k);
            PeerBridge.RoomSend(Msg("answer", ("knock", k.Id), ("yes", yes)));
        }

        /// <summary>The stage's name on the invite card (at most 80 characters).</summary>
        public void SetStageName(string name)
        {
            name = RouteShare.CleanName(name) ?? "";
            if (name == stageName) return;
            stageName = name;
            if (ViaServer && IsHost) PeerBridge.RoomSend(Msg("set", ("stage", name)));
        }

        /// <summary>NEW LINK: the one before stops working.</summary>
        public void RenewLink() { if (ViaServer && IsHost) PeerBridge.RoomSend(Msg("link")); }

        // ---- the line to the server ----

        /// <summary>Driving goes on over the direct connections; we knock at the server again after 1, 2, 4 … 30 s.</summary>
        void LineLost(double retryMs)
        {
            greeted = line = false;
            if (!ViaServer || Closed || secret == null) return;
            lineBackoffMs = retryMs > 0 ? retryMs : lineBackoffMs <= 0 ? 1000 : Math.Min(lineBackoffMs * 2, 30000);
            lineAt = now() + lineBackoffMs;
        }

        /// <summary>The server does not know the room any more: nobody new can come, those who are connected drive on.</summary>
        void ServerRoomGone()
        {
            ForgetPlace();
            secret = null; Ticket = null;
            lineAt = double.PositiveInfinity;
            Status?.Invoke("The room server has lost this room: you drive on together, but nobody new can join.");
        }

        void KeepPlace()
        {
            if (roomId == null || secret == null) return;
            var place = Msg("place", ("url", PeerBridge.RoomUrl), ("room", roomId), ("you", myId), ("secret", secret), ("ticket", Ticket), ("mine", IsHost), ("code", Code), ("locked", IsHost && locked));
            if (gone.Count > 0) place["gone"] = gone.Keys.Cast<object>().ToList();
            PeerBridge.SessionSet(PlaceKey, Json.Stringify(place));
        }

        static void ForgetPlace() => PeerBridge.SessionSet(PlaceKey, "");

        void TickServer(double nowMs)
        {
            if (!ViaServer || nowMs < lineAt) return;
            lineAt = double.PositiveInfinity;
            PeerBridge.RoomConnect(GameProtocol);
        }

        /// <summary>LEAVE ROOM, or a new session: our place on the server goes with us (the host's leaving ends the room).</summary>
        void LeaveServer()
        {
            if (ViaServer) { PeerBridge.RoomSend(Msg("leave")); ForgetPlace(); }
            if (listening) CloseServer();
            ViaServer = line = false;
        }
    }
}
