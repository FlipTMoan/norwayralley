using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;

namespace Rally.Net
{
    /// <summary>Where the data path runs, from the selected ICE candidate pair (peer.jslib 'path').</summary>
    public enum PathKind : byte { Unknown, Lan, Internet, Relay }

    /// <summary>Another player in the room.</summary>
    public sealed class PeerInfo
    {
        public string Name;
        public string Kind = "porsche";
        /// <summary>Grid slot; -1 when unknown (a state packet arrived before the roster).</summary>
        public int Slot = -1;
        public readonly GhostTrack Track = new GhostTrack();
        public PathKind Path;
        public string PathDetail = "";
        /// <summary>The peer has the reliable 'ctl' channel (a JS client has not: it gets roster messages on the state channel, unsequenced).</summary>
        public bool HasCtl;
        public double LastHeard = double.NegativeInfinity;
        /// <summary>TEAM (from the peer's state packets): health %, metres along the stage, learner; −1 / false while unknown.</summary>
        public int Health = -1, StageM = -1;
        public bool Learner;
        /// <summary>Heartbeat round trip in ms: measured on a direct link, or the host's figure for another guest (<c>pg</c>); −1 unknown.</summary>
        public double PingMs = -1;

        /// <summary>A state packet's TEAM fields (absent ones keep "unknown", so a JS peer shows no health).</summary>
        internal void Apply(in StatePacket s)
        {
            if (s.Health.HasValue) Health = s.Health.Value;
            StageM = s.StageM ?? -1;
            Learner = s.Learner;
            if (s.PingMs.HasValue) PingMs = s.PingMs.Value;
        }
        // reliable channel bookkeeping
        internal int NextSeq = 1, LastSeqIn;
        internal readonly List<Pending> Unacked = new List<Pending>();
        internal readonly Queue<Dictionary<string, object>> Queued = new Queue<Dictionary<string, object>>();
        internal double NextHeartbeatAt;
        /// <summary>Host: what this player shows to come straight back after a lost line, and the browser's own id (null from older builds).</summary>
        internal string Pass, Player;

        internal sealed class Pending { public int Seq; public Dictionary<string, object> Msg; public double SentAt; public int Tries; }
    }

    /// <summary>Somebody who opened the room's link or typed its code and waits for the host's yes.</summary>
    public sealed class Knock
    {
        public string Id, Name, Kind;
        internal bool Ctl;
        internal string Player;
        internal double At;
        /// <summary>At the room server's door: nothing is connected yet, and the server takes the answer.</summary>
        internal bool Server;
    }

    /// <summary>
    /// A room (port of multiplayer.js <c>Session</c>, extended for robust LAN play). Browsers cannot link
    /// phones over Bluetooth, so "nearby" multiplayer is a WebRTC data channel between the players'
    /// browsers, brokered by a short room code through the public PeerJS signalling server (only the
    /// handshake goes through it; on one LAN the data channel itself uses host candidates and stays on
    /// the LAN). The host relays: every guest sends its state to the host, the host fans it out, and the
    /// host tells joiners which stage everyone is driving.
    ///
    /// Wire format (shared with the JS game, which ignores unknown <c>t</c>): state channel <c>s</c>
    /// (80 ms, unreliable) and <c>bump</c> {to, nx, nz, v, j, m, at} (car contact, CarContact; the host relays it to <c>to</c> only); ctl channel (reliable, ordered, <c>seq</c> + <c>ack</c>) <c>hello</c>
    /// {slot, peers, host}, <c>join</c> {id, name, kind, slot}, <c>leave</c> {id}, <c>route</c>
    /// {route:{kind, query, seed}}, <c>go</c> {atMs}, <c>result</c> {name, timeMs, penaltyMs},
    /// <c>board</c> {results}, <c>hb</c> {ts} / <c>hbr</c> {ts, at}, <c>sky</c> (host to Unity guests: the room's time and weather,
    /// <see cref="RoomSky"/>).
    ///
    /// Coming in (2026-12-23): a new connection is a <see cref="Knock"/> until the host says yes (<see cref="LetIn"/>): it gets <c>wait</c> {} and
    /// answers to its heartbeats, nothing else, and nothing it sends is read. Then <c>hello</c> (with <c>pass</c>, which brings it straight back after
    /// a lost line, and <c>hs</c> 1 while only the host picks the stage; <c>rules</c> {hs} when that changes) or <c>no</c> {why} and the line is
    /// closed. An older build or the JS game just sees an empty room until the hello. Every message goes through <see cref="MessageCheck"/>.
    /// A guest listens to the host only, and says nothing about its routes and top 10 before the hello.
    /// A peer without a ctl channel (JS)
    /// gets hello/join/leave/route on the state channel, unsequenced, as the JS does. Transport and
    /// clock are injectable so the whole relay runs in EditMode tests without a network.
    /// </summary>
    public sealed partial class Session
    {
        public const double StateRateMs = 80;
        public const double HeartbeatMs = 1000;
        public const double TimeoutMs = 5000;
        public const double ResendMs = 1000;
        public const int MaxUnacked = 64;
        public const double RememberSlotMs = 120000;
        public const double RejoinMaxBackoffMs = 60000;
        /// <summary>No wait is without an end: a connection, an answer from a server, a question to the player.</summary>
        const double JoinTimeoutMs = 12000, AnswerMs = 15000, QuestionMs = 600000;
        const string HostKey = "host";
        /// <summary>The host and seven guests: the grid's paints.</summary>
        public const int MaxPlayers = 8;
        public const int MaxKnocks = 8;
        /// <summary>A knock the host does not answer ends after this; after a NO the same player is not asked about again for <see cref="AskAgainMs"/>.</summary>
        public const double KnockMs = 120000, AskAgainMs = 60000;
        /// <summary>Between the last word to somebody and closing the line, so that it arrives.</summary>
        const double LastWordMs = 500;

        string name;
        /// <summary>Our name as the room shows it (<see cref="RoomCodes.CleanName"/>).</summary>
        public string Name { get => name; set => name = RoomCodes.CleanName(value) ?? name ?? RoomCodes.MakeCallsign(); }
        /// <summary>This browser's own random id: a removed player's is not let in again.</summary>
        public string PlayerId;
        public string Kind;
        public string Code { get; private set; }
        public bool IsHost { get; set; }
        /// <summary>My place on the starting grid (host = 0).</summary>
        public int Slot { get; private set; }
        public readonly Dictionary<string, PeerInfo> Peers = new Dictionary<string, PeerInfo>();
        /// <summary>Host: the current stage message, re-sent to late joiners.</summary>
        public Dictionary<string, object> RouteMessage { get; private set; }
        /// <summary>Host: the room's time and weather (<see cref="SendSky"/>), re-sent to late joiners and rejoins; guest: the host's last one.</summary>
        public RoomSky Sky { get; private set; }
        /// <summary>The room leaderboard, best total first (host collects, everyone gets the board).</summary>
        public readonly List<StageResult> Results = new List<StageResult>();
        public bool Closed { get; private set; }
        public int PlayerCount => Peers.Count + 1;
        /// <summary>Guest: host clock alignment from the heartbeat replies.</summary>
        public ClockSync Clock;
        /// <summary>Host: who waits for a yes, first come first.</summary>
        public readonly List<Knock> Knocks = new List<Knock>();
        /// <summary>Host: nobody new may even knock (who is in may come back after a lost line).</summary>
        public bool Locked { get => locked; set { locked = value; if (ViaServer) { PeerBridge.RoomSend(Msg("set", ("locked", value))); KeepPlace(); } } }
        bool locked;
        /// <summary>Only the host picks the stage: the host's setting (<see cref="SetHostPicksStage"/>), on a guest what the host said.</summary>
        public bool HostPicksStage { get; private set; }
        /// <summary>Guest: connected, and the host has been asked.</summary>
        public bool Waiting { get; private set; }
        /// <summary>Guest: non-zero while a rejoin is scheduled (ms of backoff).</summary>
        public double RejoinBackoffMs { get; private set; }

        public event Action<string> Status;
        public event Action<string> Error;
        public event Action<string, string> PeerJoin;             // id, name
        public event Action<string, string> PeerLeave;            // id, reason ('left' | 'timeout' | 'closed')
        public event Action<string, StatePacket> State;           // id, state
        public event Action<Dictionary<string, object>, string> Route;  // route {kind, query, seed}, from (null on a guest)
        public event Action<int> SlotAssigned;
        public event Action<string, PathKind> PathChanged;        // id, kind
        /// <summary>The countdown ends at this LOCAL time (ms): the host's go time mapped through <see cref="Clock"/>.</summary>
        public event Action<double> Go;
        public event Action ResultsChanged;
        /// <summary>A friend's route top 10 (<c>top10</c>, TopTenCodec; the host relays it to the others). Old clients ignore the type.</summary>
        public event Action<Dictionary<string, object>> TopTenReceived;
        /// <summary>A friend's MY ROUTES (<c>routes</c>, RouteShare; the host relays it to the others). Old clients ignore the type.</summary>
        public event Action<Dictionary<string, object>> RoutesReceived;
        /// <summary>Another car hit ours (<c>bump</c>, CarContact): from (peer key), the validated bump. At most one per peer per <see cref="Bump.MinIntervalS"/>.</summary>
        public event Action<string, Bump> BumpReceived;
        /// <summary>Guest: the host's time and weather arrived (<c>sky</c>, RoomSky; <see cref="RoomSky.ReceivedAtMs"/> set). Old clients ignore the type.</summary>
        public event Action<RoomSky> SkyReceived;

        /// <summary>Host: somebody new knocks.</summary>
        public event Action<Knock> Knocked;
        /// <summary>Guest: not let in, or removed (TeamStatus.WhyNot has the words). The session is closed.</summary>
        public event Action<string> Refused;

        readonly IPeerTransport transport;
        readonly Func<double> now;
        readonly HashSet<string> conns = new HashSet<string>();  // host: guest ids with the state channel open; guest: the host id
        readonly Dictionary<string, (int slot, double at)> rememberedSlots = new Dictionary<string, (int, double)>();
        string hostId;                                            // guest: 'nrr-CODE'
        string myPass;                                            // guest: from the host's hello
        readonly Dictionary<string, MessageGuard> guards = new Dictionary<string, MessageGuard>();   // host, by connection
        readonly HashSet<string> removed = new HashSet<string>();  // host: players and names that may not come back
        readonly Dictionary<string, double> saidNo = new Dictionary<string, double>();
        readonly Dictionary<string, (string id, string name)> passes = new Dictionary<string, (string, string)>();
        readonly Dictionary<string, double> closing = new Dictionary<string, double>();
        readonly Dictionary<string, double> lastBumpIn = new Dictionary<string, double>();
        int nextSlot = 1;
        double lastSent = double.NegativeInfinity;
        int stateSeq;
        double rejoinAt = double.PositiveInfinity;
        bool listening, rejoining;
        /// <summary>Guest: the host said hello, so both have said yes.</summary>
        bool admitted;

        public Session(string name = null, string kind = "porsche", IPeerTransport transport = null, Func<double> nowMs = null)
        {
            Name = name;
            Kind = kind;
            this.transport = transport ?? new JslibTransport();
            now = nowMs ?? (() => PeerBridge.NowMs);
        }

        public static string PathLabel(PathKind k) => k switch
        {
            PathKind.Lan => "LAN direct", PathKind.Internet => "via internet", PathKind.Relay => "relayed", _ => "connecting",
        };

        /* ---------------------------------------------------------------- *
         *  Opening a room over the bridge                                   *
         * ---------------------------------------------------------------- */

        /// <summary>multiplayer.js <c>host()</c>: try up to four codes (a taken id answers 'unavailable-id').</summary>
        public async Task<string> Host()
        {
            IsHost = true;
            if (await HostOnServer()) { Status?.Invoke($"Room {Code} open. Friends: JOIN with this code, or send them the link."); return Code; }
            if (Closed) throw new Exception("Left before the room was open.");
            Listen();
            for (int attempt = 0; attempt < 4 && Code == null; attempt++)
            {
                string code = RoomCodes.MakeRoomCode();
                var outcome = await Handshake(() => PeerBridge.Host(code), e =>
                    e.Ev == "open" ? "ok" : e.Ev == "error" ? (e.Type == "unavailable-id" ? "retry" : e.Message ?? "failed") : null, AnswerMs);
                if (outcome == "ok") Code = code;
                else if (outcome != "retry") throw new Exception($"Could not open a room: {outcome ?? "no answer from the signalling server (is the internet reachable?)"}");
            }
            if (Code == null) throw new Exception("Could not find a free room code.");
            Status?.Invoke($"Room {Code} open. Friends: JOIN with this code.");
            return Code;
        }

        /// <summary>multiplayer.js <c>join()</c>; the same path is used for a rejoin (the host keeps our slot for 2 minutes).</summary>
        public async Task<string> Join(string codeText)
        {
            string code = RoomCodes.NormaliseCode(codeText);
            if (code.Length < RoomCodes.MinCodeLength) throw new Exception("Enter the room code.");
            IsHost = false;
            if (!rejoining && await KnockOnServer(code)) return code;   // Session.Server.cs; else a PeerJS room, and one of those is come back to there
            if (Closed) throw new Exception("Left before the host answered.");
            Code = code;
            hostId = RoomCodes.RoomPrefix + code;
            Listen();
            var opened = await Handshake(() => PeerBridge.Join(code, Name, Kind, PlayerId, myPass), e =>
                e.Ev == "open" ? "ok" : e.Ev == "error" ? e.Message ?? "failed" : null, JoinTimeoutMs);
            if (opened != "ok") throw new Exception(opened ?? "No answer from the signalling server (is the internet reachable?).");
            var connected = await Handshake(null, e =>
                e.Ev == "conn-open" && e.Id == hostId && e.Label == "" ? "ok"
                : e.Ev == "error" ? (e.Type == "peer-unavailable" ? $"Room {code} was not found." : e.Message ?? "failed") : null, JoinTimeoutMs);
            if (connected != "ok")
                throw new Exception(connected ?? $"No room {code} answered. Check the code and that the host is still on the start screen or driving.");
            Status?.Invoke($"Connected to room {code}.");
            return code;
        }

        /// <summary>
        /// Start something and wait for the event that <paramref name="classify"/> knows; null after <paramref name="timeoutMs"/>, counted on the frames
        /// (a page that stands still while it loads has not waited: the answer may be queued behind it). An event for which
        /// <paramref name="longer"/> says more than 0 gives that much from then on ("the host has been asked").
        /// </summary>
        async Task<string> Handshake(Action start, Func<PeerEvent, string> classify, double timeoutMs, Func<PeerEvent, double> longer = null)
        {
            var tcs = new TaskCompletionSource<string>();
            double left = timeoutMs, last = double.NaN;
            void OnEvent(PeerEvent e)
            {
                if (Closed) { tcs.TrySetException(new Exception("The room was left.")); return; }   // these are another session's events
                var r = classify(e);
                if (r != null) tcs.TrySetResult(r);
                else if (longer != null && longer(e) is double more && more > 0) left = more;
            }
            void OnTick(double t)
            {
                if (Closed) { tcs.TrySetException(new Exception("The room was left.")); return; }
                if (!double.IsNaN(last)) left -= Math.Min(t - last, 250);
                last = t;
                if (left <= 0) tcs.TrySetResult(null);
            }
            PeerBridge.Event += OnEvent;
            PeerBridge.Tick += OnTick;
            try
            {
                start?.Invoke();
                return await tcs.Task;
            }
            finally { PeerBridge.Event -= OnEvent; PeerBridge.Tick -= OnTick; }
        }

        void Listen()
        {
            if (listening) return;
            listening = true;
            PeerBridge.Ensure();
            PeerBridge.Event += OnBridgeEvent;
            PeerBridge.Tick += Tick;
        }

        /// <summary>What peer.jslib and room.jslib report. Public for the tests.</summary>
        public void OnBridgeEvent(PeerEvent e)
        {
            switch (e.Ev)
            {
                case "server": OnServerEvent(e); break;
                case "conn-open":
                    if (IsHost && ViaServer && e.Label == "") MemberConnected(e.Id);
                    else if (IsHost) { if (e.Label == PeerBridge.Ctl) { if (conns.Contains(e.Id)) OpenCtl(e.Id); } else KnockOn(e.Id, e.Metadata?.Str("name"), e.Metadata?.Str("kind"), e.Metadata?.Get("ctl") is bool c && c, e.Metadata?.Str("player"), e.Metadata?.Str("pass")); }
                    else if (e.Id == hostId) { if (e.Label == PeerBridge.Ctl) OpenCtl(HostKey); else HostConnected(e.Id); }
                    else transport.Disconnect(e.Id);   // a guest is connected to nobody but the host
                    break;
                case "data":
                    if (IsHost) OnHostData(e.Id, e.Msg, e.Bytes); else if (e.Id == hostId) OnGuestData(e.Msg, e.Bytes);   // what the host says decides over us: only the host says it
                    break;
                case "close":
                    if (IsHost) { if (e.Label == "") { Knocks.RemoveAll(k => k.Id == e.Id); guards.Remove(e.Id); closing.Remove(e.Id); DropPeer(e.Id, "left"); } else if (Peers.TryGetValue(e.Id, out var p)) p.HasCtl = false; }
                    else if (e.Id == hostId) { DropPeer(HostKey, "left"); ScheduleRejoin(); }
                    break;
                case "path":
                {
                    string key = IsHost ? e.Id : HostKey;
                    if (!IsHost && e.Id != hostId) break;
                    if (!Peers.TryGetValue(key, out var peer)) break;
                    var kind = e.Type == "host" ? PathKind.Lan : e.Type == "relay" ? PathKind.Relay : e.Type == null ? PathKind.Unknown : PathKind.Internet;
                    peer.Path = kind;
                    peer.PathDetail = $"{e.Local} → {e.Remote}";
                    PathChanged?.Invoke(key, kind);
                    break;
                }
                case "error":
                    if (Code != null) Error?.Invoke(e.Message ?? e.Type ?? "peer error");
                    break;
            }
        }

        /* ---------------------------------------------------------------- *
         *  Roster                                                           *
         * ---------------------------------------------------------------- */

        /// <summary>
        /// Host: a new connection. One that shows a pass was let in before and lost the line: straight back in. One that was removed, a locked or a
        /// full room: refused at once. Everybody else waits for <see cref="LetIn"/> or <see cref="Refuse"/>.
        /// </summary>
        public void KnockOn(string id, string name, string kind, bool ctl = false, string player = null, string pass = null)
        {
            if (conns.Contains(id) || closing.ContainsKey(id)) return;
            if (!RoomCodes.IsId(id) || id == HostKey) { transport.Disconnect(id); return; }   // a guest who calls itself "host" would speak for us
            var k = new Knock { Id = id, Name = RoomCodes.CleanName(name) ?? "guest", Kind = RoomCodes.CleanKind(kind) ?? "porsche", Ctl = ctl, Player = RoomCodes.IsId(player) ? player : null, At = now() };
            if (pass != null && passes.TryGetValue(pass, out var was))
            {
                DropPeer(was.id, "left");   // the old line may not have timed out yet
                k.Name = was.name;
                Accept(k, pass);
                return;
            }
            string no = removed.Contains(k.Name) || (k.Player != null && removed.Contains(k.Player)) ? "removed"
                : Locked ? "locked" : PlayerCount >= MaxPlayers ? "full"
                : saidNo.TryGetValue(k.Player ?? k.Name, out var at) && now() - at < AskAgainMs ? "refused" : null;
            if (no == null) Knocks.RemoveAll(o => o.Player != null && o.Player == k.Player);   // the same browser again
            if (no == null && Knocks.Count >= MaxKnocks) no = "full";
            if (no != null) { SayNo(id, no); return; }
            Knocks.Add(k);
            transport.Send(id, new Dictionary<string, object> { { "t", "wait" } }, "");
            Knocked?.Invoke(k);
        }

        /// <summary>Host: LET IN.</summary>
        public void LetIn(string id)
        {
            var k = Knocks.Find(o => o.Id == id);
            if (k == null) return;
            if (k.Server) { AnswerKnock(k, true); return; }
            Knocks.Remove(k);
            if (PlayerCount >= MaxPlayers) { SayNo(id, "full"); return; }
            Accept(k, BitConverter.ToString(PeerBridge.RandomBytes(16)).Replace("-", ""));
        }

        void Accept(Knock k, string pass)
        {
            var peer = GetOrAddPeer(k.Id);
            peer.Pass = pass; peer.Player = k.Player;
            passes[pass] = (k.Id, k.Name);
            AcceptGuest(k.Id, k.Name, k.Kind, k.Ctl);
        }

        /// <summary>Host: NO.</summary>
        public void Refuse(string id, string why = "refused")
        {
            var k = Knocks.Find(o => o.Id == id);
            if (k == null) return;
            if (k.Server) { AnswerKnock(k, false); return; }
            Knocks.Remove(k);
            if (why == "refused") saidNo[k.Player ?? k.Name] = now();
            SayNo(id, why);
        }

        /// <summary>Host: REMOVE a player, who may not come back into this room: neither this browser nor this name.</summary>
        public void Remove(string id)
        {
            if (!IsHost || !conns.Contains(id) || !Peers.TryGetValue(id, out var p)) return;
            if (p.Player != null) removed.Add(p.Player);
            if (p.Name != null) removed.Add(p.Name);
            Shut(id, "removed");
            if (ViaServer) RemoveMember(id, true);   // not back in from its address, and a new link
        }

        /// <summary>Out of the room, with the reason; its pass is void.</summary>
        void Shut(string id, string why)
        {
            if (Peers.TryGetValue(id, out var p))
            {
                if (p.Pass != null) passes.Remove(p.Pass);
                DropPeer(id, why);
                if (p.Name != null) rememberedSlots.Remove(p.Name);
            }
            SayNo(id, why);
            if (ViaServer && why == "messages") RemoveMember(id, false);
        }

        void SayNo(string id, string why)
        {
            var no = new Dictionary<string, object> { { "t", "no" }, { "why", why } };
            transport.Send(id, no, "");
            if (transport.IsOpen(id, PeerBridge.Ctl)) transport.Send(id, no, PeerBridge.Ctl);   // the sure one, once it is open
            closing[id] = now() + LastWordMs;
        }

        /// <summary>Host: whether guests may pick the stage too.</summary>
        public void SetHostPicksStage(bool on)
        {
            if (HostPicksStage == on) return;
            HostPicksStage = on;
            if (IsHost) BroadcastCtl(new Dictionary<string, object> { { "t", "rules" }, { "hs", on ? 1.0 : 0.0 } }, null);
        }

        /// <summary>
        /// multiplayer.js <c>acceptGuest</c> on the state channel's 'open': roster, slot (a callsign seen in
        /// the last 2 minutes gets its old slot back), hello, current stage, join broadcast.
        /// </summary>
        public void AcceptGuest(string id, string name, string kind, bool ctl = false)
        {
            conns.Add(id);
            name = RoomCodes.CleanName(name) ?? "guest";
            kind = RoomCodes.CleanKind(kind);
            int slot;
            if (rememberedSlots.TryGetValue(name, out var r) && now() - r.at < RememberSlotMs) slot = r.slot;
            else slot = nextSlot++;
            rememberedSlots.Remove(name);
            var peer = GetOrAddPeer(id);
            if (ctl) peer.HasCtl = true;   // a Unity guest announces its ctl channel: hello waits in the queue until it opens
            peer.Name = name; peer.Kind = kind ?? "porsche"; peer.Slot = slot; peer.LastHeard = now();
            PeerJoin?.Invoke(id, name);
            Status?.Invoke($"{name} joined ({PlayerCount} in the room).");
            var others = new List<object>();
            foreach (var kv in Peers)
                if (kv.Key != id) others.Add(new Dictionary<string, object> { { "id", kv.Key }, { "name", kv.Value.Name }, { "kind", kv.Value.Kind }, { "slot", (double)kv.Value.Slot } });
            var hello = new Dictionary<string, object>
            {
                { "t", "hello" }, { "slot", (double)slot }, { "peers", others },
                { "host", new Dictionary<string, object> { { "name", Name }, { "kind", Kind }, { "slot", 0.0 } } },
            };
            if (peer.Pass != null) hello["pass"] = peer.Pass;
            if (HostPicksStage) hello["hs"] = 1.0;
            SendCtl(id, hello);
            if (RouteMessage != null) SendCtl(id, RouteMessage);
            if (Sky != null && peer.HasCtl) SendCtl(id, Sky.At(now()).Encode());   // the scene's moment as of now, not as of the last change
            if (Results.Count > 0) SendCtl(id, BoardMessage());
            BroadcastCtl(new Dictionary<string, object> { { "t", "join" }, { "id", id }, { "name", name }, { "kind", kind }, { "slot", (double)slot } }, id);
        }

        /// <summary>The peer's reliable channel is up: from now on roster messages are sequenced and anything queued goes out.</summary>
        public void OpenCtl(string key)
        {
            var peer = GetOrAddPeer(key);
            peer.HasCtl = true;
            peer.LastHeard = now();
            peer.NextHeartbeatAt = now() + HeartbeatMs;
            while (peer.Queued.Count > 0) SendSequenced(key, peer, peer.Queued.Dequeue());
        }

        void HostConnected(string id)
        {
            conns.Add(id);
            var host = GetOrAddPeer(HostKey);
            host.Name ??= "host";
            host.Slot = 0;
            host.LastHeard = now();
            rejoinAt = double.PositiveInfinity;
            RejoinBackoffMs = 0;
            rejoining = false;
        }

        PeerInfo GetOrAddPeer(string key)
        {
            if (!Peers.TryGetValue(key, out var p)) Peers[key] = p = new PeerInfo();
            return p;
        }

        public void DropPeer(string id, string reason = "left")
        {
            if (!conns.Contains(id) && !Peers.ContainsKey(id)) return;
            conns.Remove(id);
            if (!IsHost && id == HostKey) admitted = false;
            string name = Peers.TryGetValue(id, out var p) ? p.Name : null;
            if (IsHost && p != null && name != null) rememberedSlots[name] = (p.Slot, now());
            Peers.Remove(id);
            PeerLeave?.Invoke(id, reason);
            if (IsHost)
            {
                BroadcastCtl(new Dictionary<string, object> { { "t", "leave" }, { "id", id } }, null);
                Status?.Invoke(reason == "timeout" ? $"{name ?? "A player"} lost (no answer for {TimeoutMs / 1000:0} s)." : reason == "removed" ? $"{name ?? "A player"} was removed." : $"{name ?? "A player"} left.");
            }
            else Status?.Invoke(reason == "timeout" ? "Lost the host; reconnecting…" : ViaServer ? "No line to the host." : "The host left the room.");
        }

        /* ---------------------------------------------------------------- *
         *  Receiving                                                        *
         * ---------------------------------------------------------------- */

        /// <summary>Common to both sides: heartbeat, ack and sequence handling. True when the message is consumed or a duplicate.</summary>
        bool Reliable(string key, Dictionary<string, object> msg)
        {
            var peer = GetOrAddPeer(key);
            peer.LastHeard = now();
            string t = msg.Str("t");
            if (t == "ack")
            {
                int seq = (int)msg.Num("seq", 0);
                peer.Unacked.RemoveAll(u => u.Seq <= seq);
                return true;
            }
            if (t == "hb") { transport.Send(key == HostKey ? hostId : key, new Dictionary<string, object> { { "t", "hbr" }, { "ts", msg.Num("ts", 0) }, { "at", now() } }, PeerBridge.Ctl); return true; }
            if (t == "hbr")
            {
                peer.PingMs = Math.Max(0, now() - msg.Num("ts", 0));   // TEAM: the round trip of this heartbeat
                if (!IsHost && msg.Get("at") is double at) Clock.OnReply(msg.Num("ts", 0), at, now());
                return true;
            }
            if (msg.Get("seq") is double d)
            {
                int seq = (int)d;
                transport.Send(key == HostKey ? hostId : key, new Dictionary<string, object> { { "t", "ack" }, { "seq", (double)seq } }, PeerBridge.Ctl);
                if (seq <= peer.LastSeqIn) return true;   // a retransmit of something already applied
                peer.LastSeqIn = seq;
            }
            return false;
        }

        /// <summary>What a guest sent, <paramref name="bytes"/> long as JSON (0: not known). Three faults in a minute, or a flood, and it is out.</summary>
        public void OnHostData(string id, Dictionary<string, object> msg, int bytes = 0)
        {
            if (closing.ContainsKey(id)) return;
            if (!guards.TryGetValue(id, out var guard)) guards[id] = guard = new MessageGuard();
            bool few = guard.Take(now());
            msg = few ? MessageCheck.Clean(msg, bytes) : null;
            if (few && msg == null) guard.Strike(now());
            if (guard.Out(now()))
            {
                RallyLog.Warn($"friends: {(Peers.TryGetValue(id, out var bad) ? bad.Name : id)} sent wrong messages or far too many: disconnected");
                Knocks.RemoveAll(k => k.Id == id);
                Shut(id, "messages");
                return;
            }
            if (msg == null) return;
            if (!conns.Contains(id))
            {
                // Still at the door: its game would give up after 5 s without an answer. Nothing else is read.
                if (msg.Str("t") != "hb" || !Knocks.Exists(k => k.Id == id)) return;
                transport.Send(id, new Dictionary<string, object> { { "t", "hbr" }, { "ts", msg.Num("ts") }, { "at", now() } }, PeerBridge.Ctl);
                transport.Send(id, new Dictionary<string, object> { { "t", "wait" } }, PeerBridge.Ctl);   // the first one can get lost
                return;
            }
            if (Reliable(id, msg)) return;
            string t = msg.Str("t");
            if (t == "s")
            {
                var state = StatePacket.Decode(msg);
                if (Peers.TryGetValue(id, out var peer))
                {
                    state.PingMs = null;   // a guest's own pg is not trusted: only the host measures it
                    if (!peer.Track.Push(state, now(), ToOwnClock(state.SentMs))) return;   // overtaken by a newer one, or a copy: not for the others either
                    if (!string.IsNullOrEmpty(state.Kind)) peer.Kind = state.Kind;
                    peer.Apply(state);
                }
                State?.Invoke(id, state);
                var relay = new Dictionary<string, object>(msg) { ["from"] = id };
                relay.Remove("seq");
                relay.Remove("pg");
                if (peer != null && peer.PingMs >= 0) relay["pg"] = Math.Round(peer.PingMs);   // TEAM: the others see this guest's ping to the host
                foreach (var c in conns) if (c != id) transport.Send(c, relay, "");
            }
            else if (t == Bump.MessageType)
            {
                // A guest's car hit another: ours, or relay it to the one it hit only (unreliable channel: a late bump is worse than none).
                if (!(Bump.Decode(msg) is Bump b)) return;
                b.From = id;
                if (b.To == HostKey) ReceiveBump(id, b);
                else if (b.To != id && conns.Contains(b.To) && AcceptBump(id)) transport.Send(b.To, b.Encode(), "");
            }
            else if (t == "route" && msg.Obj("route") != null)
            {
                if (HostPicksStage)
                {
                    if (RouteMessage != null) SendCtl(id, RouteMessage);   // an older build or the JS game loaded its own: back to ours
                    return;
                }
                // A guest picked a new stage: the host drives it too and passes it on (the game calls SendRoute(route, id) after applying it).
                Route?.Invoke(msg.Obj("route"), id);
            }
            else if (t == "result")
            {
                // Under its own name: what it says it is called now (the name can change in a room), but never somebody else's.
                string own = Peers.TryGetValue(id, out var p) ? p.Name : id, said = msg.Str("name"), key = p?.Pass ?? id;
                bool taken = said == Name || Results.Exists(r => r.Name == said && r.From != key);
                foreach (var o in Peers) if (o.Key != id && o.Value.Name == said) taken = true;
                // Back on a new line without a pass (an older build): the row it had is the one under its roster name.
                Results.RemoveAll(r => r.Name == own && r.From != key && r.From != HostKey && !conns.Contains(r.From) && !Peers.Values.Any(o => o.Pass == r.From));
                AddResult(new StageResult { From = key, Name = said == null || taken ? own : said, TimeMs = msg.Num("timeMs", 0), PenaltyMs = msg.Num("penaltyMs", 0) });
                BroadcastCtl(BoardMessage(), null);
            }
            else if (t == TopTenCodec.MessageType || t == RouteShare.MessageType)
            {
                var relay = new Dictionary<string, object>(msg);
                relay.Remove("seq");
                BroadcastCtl(relay, id);
                if (t == RouteShare.MessageType) RoutesReceived?.Invoke(msg); else TopTenReceived?.Invoke(msg);
            }
        }

        public void OnGuestData(Dictionary<string, object> msg, int bytes = 0)
        {
            msg = MessageCheck.Clean(msg, bytes);
            if (msg == null || Reliable(HostKey, msg)) return;
            switch (msg.Str("t"))
            {
                case "wait":
                    if (Waiting) break;
                    Waiting = true;
                    Status?.Invoke("Waiting for the host to let you in…");
                    break;
                case "no":
                {
                    string why = msg.Str("why") ?? "";
                    Close();
                    Refused?.Invoke(why);
                    break;
                }
                case "rules":
                    HostPicksStage = msg.Num("hs", 0) > 0.5;
                    break;
                case "hello":
                {
                    Waiting = false;
                    admitted = true;
                    myPass = msg.Str("pass");
                    HostPicksStage = msg.Num("hs", 0) > 0.5;
                    Slot = (int)msg.Num("slot", 0);
                    var host = msg.Obj("host");
                    var h = GetOrAddPeer(HostKey);
                    h.Name = host?.Str("name") ?? "host"; h.Kind = host?.Str("kind") ?? "porsche"; h.Slot = 0;
                    PeerJoin?.Invoke(HostKey, h.Name);
                    var peers = msg.Arr("peers");
                    if (peers != null)
                        foreach (var po in peers)
                            if (po is Dictionary<string, object> p)
                            {
                                Peers[p.Str("id")] = new PeerInfo { Name = p.Str("name"), Kind = p.Str("kind") ?? "porsche", Slot = (int)p.Num("slot", -1) };
                                PeerJoin?.Invoke(p.Str("id"), p.Str("name"));
                            }
                    SlotAssigned?.Invoke(Slot);
                    break;
                }
                case "join":
                    Peers[msg.Str("id")] = new PeerInfo { Name = msg.Str("name"), Kind = msg.Str("kind") ?? "porsche", Slot = (int)msg.Num("slot", -1) };
                    PeerJoin?.Invoke(msg.Str("id"), msg.Str("name"));
                    Status?.Invoke($"{msg.Str("name")} joined.");
                    break;
                case "leave":
                    Peers.Remove(msg.Str("id"));
                    PeerLeave?.Invoke(msg.Str("id"), "left");
                    break;
                case "s":
                {
                    var state = StatePacket.Decode(msg);
                    string id = state.From ?? HostKey;
                    if (!Peers.TryGetValue(id, out var peer))
                        Peers[id] = peer = new PeerInfo { Name = state.Name ?? id, Kind = state.Kind ?? "porsche", Slot = -1 };
                    if (!peer.Track.Push(state, now(), ToOwnClock(state.SentMs))) break;
                    if (!string.IsNullOrEmpty(state.Kind)) peer.Kind = state.Kind;
                    if (id == HostKey) state.PingMs = null;   // our own measured ping to the host stays
                    peer.Apply(state);
                    State?.Invoke(id, state);
                    break;
                }
                case "route":
                    if (msg.Obj("route") == null) break;
                    Results.Clear(); ResultsChanged?.Invoke();
                    Route?.Invoke(msg.Obj("route"), null);
                    break;
                case "go":
                {
                    // The host's clock not measured yet, or a time that cannot be meant: at once.
                    double at = Clock.Samples > 0 ? Clock.ToLocal(msg.Num("atMs", 0)) : now();
                    Go?.Invoke(Math.Abs(at - now()) < 60000 ? at : now());
                    break;
                }
                case RoomSky.MessageType:
                {
                    var sky = RoomSky.Decode(msg);
                    if (sky == null) break;
                    sky.ReceivedAtMs = now();
                    Sky = sky;
                    SkyReceived?.Invoke(sky);
                    break;
                }
                case Bump.MessageType:
                    if (Bump.Decode(msg) is Bump b) ReceiveBump(b.From ?? HostKey, b);
                    break;
                case TopTenCodec.MessageType:
                    TopTenReceived?.Invoke(msg);
                    break;
                case RouteShare.MessageType:
                    RoutesReceived?.Invoke(msg);
                    break;
                case "board":
                {
                    Results.Clear();
                    var rows = msg.Arr("results");
                    if (rows != null)
                        foreach (var ro in rows)
                            if (ro is Dictionary<string, object> r) Results.Add(new StageResult { Name = r.Str("name"), TimeMs = r.Num("timeMs", 0), PenaltyMs = r.Num("penaltyMs", 0) });
                    ResultsChanged?.Invoke();
                    break;
                }
            }
        }

        /* ---------------------------------------------------------------- *
         *  Sending                                                          *
         * ---------------------------------------------------------------- */

        /// <summary>Our time on the host's clock, which every send time is in; null for a guest that has no heartbeat reply yet.</summary>
        double? ToHostClock(double localMs) => IsHost ? localMs : Clock.Samples > 0 ? Clock.ToHost(localMs) : (double?)null;
        double? ToOwnClock(double? hostMs) => IsHost ? hostMs : Clock.Samples > 0 && hostMs.HasValue ? Clock.ToLocal(hostMs.Value) : (double?)null;

        string WireId(string key) => key == HostKey ? hostId : key;

        /// <summary>A roster/control message: sequenced on the ctl channel when the peer has one (queued while it is closed), else plain on the state channel (JS peer).</summary>
        void SendCtl(string key, Dictionary<string, object> msg)
        {
            var peer = GetOrAddPeer(key);
            if (!peer.HasCtl) { transport.Send(WireId(key), msg, ""); return; }
            if (!transport.IsOpen(WireId(key), PeerBridge.Ctl)) { peer.Queued.Enqueue(msg); return; }
            SendSequenced(key, peer, msg);
        }

        void SendSequenced(string key, PeerInfo peer, Dictionary<string, object> msg)
        {
            var copy = new Dictionary<string, object>(msg) { ["seq"] = (double)peer.NextSeq };
            var pending = new PeerInfo.Pending { Seq = peer.NextSeq++, Msg = copy, SentAt = now(), Tries = 1 };
            peer.Unacked.Add(pending);
            if (peer.Unacked.Count > MaxUnacked) peer.Unacked.RemoveAt(0);
            transport.Send(WireId(key), copy, PeerBridge.Ctl);
        }

        void BroadcastCtl(Dictionary<string, object> msg, string exceptId)
        {
            foreach (var id in new List<string>(conns)) if (id != exceptId) SendCtl(id, msg);
        }

        /// <summary>Throttled: call every frame, sends at most every 80 ms on the unreliable channel (multiplayer.js <c>sendState</c>).</summary>
        public bool SendState(StatePacket state, double? nowMs = null)
        {
            double t = nowMs ?? now();
            if (Waiting || t - lastSent < StateRateMs) return false;
            lastSent = t;
            state.Seq = ++stateSeq;
            state.SentMs = ToHostClock(t);
            if (IsHost) { state.From = HostKey; var m = state.Encode(); foreach (var id in conns) transport.Send(id, m, ""); }
            else if (hostId != null) transport.Send(hostId, state.Encode(), "");
            return true;
        }

        /// <summary>
        /// Tell the room which stage to load: <c>{kind, query, seed}</c> where query is the share-link query
        /// string, so a guest rebuilds the identical stage. The host broadcasts (and remembers it for late
        /// joiners), skipping <paramref name="exceptId"/> when relaying a guest's pick; a guest sends it to the host.
        /// </summary>
        public void SendRoute(Dictionary<string, object> route, string exceptId = null)
        {
            var message = new Dictionary<string, object> { { "t", "route" }, { "route", route } };
            if (IsHost) { RouteMessage = message; Results.Clear(); ResultsChanged?.Invoke(); BroadcastCtl(message, exceptId); }
            else if (hostId != null && !HostPicksStage && !Waiting) SendCtl(HostKey, message);
        }

        /// <summary>
        /// Our car hit <paramref name="peerKey"/>'s (a key of <see cref="Peers"/>): it takes <paramref name="b"/>'s impulse on its owner's
        /// client. The host sends it straight to that guest; a guest sends it to the host, who applies it (to = host) or passes it on.
        /// </summary>
        public void SendBump(string peerKey, Bump b)
        {
            if (Closed || peerKey == null) return;
            b.To = peerKey;
            b.From = null;
            b.AtMs = ToHostClock(now());
            if (IsHost) { if (conns.Contains(peerKey)) { b.From = HostKey; transport.Send(peerKey, b.Encode(), ""); } }
            else if (hostId != null) transport.Send(hostId, b.Encode(), "");
        }

        bool AcceptBump(string from)
        {
            double t = now();
            if (lastBumpIn.TryGetValue(from, out var at) && t - at < Bump.MinIntervalS * 1000) return false;
            lastBumpIn[from] = t;
            return true;
        }

        void ReceiveBump(string from, Bump b)
        {
            if ((IsHost ? !conns.Contains(from) : !Peers.ContainsKey(from)) || !AcceptBump(from)) return;
            b.AtMs = ToOwnClock(b.AtMs);
            BumpReceived?.Invoke(from, b);
        }

        /// <summary>
        /// Host: the room's time and weather to every Unity guest (a JS peer has no ctl channel and no use for it), kept for late
        /// joiners. Call when the TIME or WEATHER choice, the start point or the forecast changes; the scene's clock runs on by itself.
        /// </summary>
        public void SendSky(RoomSky sky)
        {
            if (Closed || !IsHost || sky == null) return;
            Sky = sky;
            var m = sky.Encode();
            foreach (var id in new List<string>(conns)) if (Peers.TryGetValue(id, out var p) && p.HasCtl) SendCtl(id, m);
        }

        /// <summary>Host: everyone's countdown ends at <paramref name="atHostMs"/> on the host clock (guests map it through their ClockSync).</summary>
        public void SendGo(double atHostMs)
        {
            if (!IsHost) return;
            BroadcastCtl(new Dictionary<string, object> { { "t", "go" }, { "atMs", atHostMs } }, null);
            Go?.Invoke(atHostMs);
        }

        /// <summary>My finish: the host adds it to the board and broadcasts; a guest sends it to the host.</summary>
        public void SendResult(double timeMs, double penaltyMs)
        {
            if (IsHost) { AddResult(new StageResult { From = HostKey, Name = Name, TimeMs = timeMs, PenaltyMs = penaltyMs }); BroadcastCtl(BoardMessage(), null); }
            else SendCtl(HostKey, new Dictionary<string, object> { { "t", "result" }, { "name", Name }, { "timeMs", timeMs }, { "penaltyMs", penaltyMs } });
        }

        /// <summary>Our top 10 of a route (<see cref="TopTenCodec.Message"/>) to everyone in the room: the host sends it to all, a guest to the host, who passes it on.</summary>
        public void SendTopTen(Dictionary<string, object> message)
        {
            if (Closed) return;
            if (IsHost) BroadcastCtl(message, null);
            else if (admitted) SendCtl(HostKey, message);   // before the hello the host has not let us in: it goes out then (PeerJoin)
        }

        /// <summary>Our MY ROUTES (<see cref="RouteShare.Message"/>) to everyone in the room, the same way as <see cref="SendTopTen"/>.</summary>
        public void SendRoutes(Dictionary<string, object> message) => SendTopTen(message);

        void AddResult(StageResult r)
        {
            Results.RemoveAll(x => x.From == r.From);   // one row per connection: names are free to change, and would fill the board
            Results.Add(r);
            Results.Sort((a, b) => a.TotalMs.CompareTo(b.TotalMs));
            ResultsChanged?.Invoke();
        }

        Dictionary<string, object> BoardMessage()
        {
            var rows = new List<object>(Results.Count);
            foreach (var r in Results) rows.Add(new Dictionary<string, object> { { "name", r.Name }, { "timeMs", r.TimeMs }, { "penaltyMs", r.PenaltyMs } });
            return new Dictionary<string, object> { { "t", "board" }, { "results", rows } };
        }

        /// <summary>"1. ELG-42 01:23.456 · 2. REV-17 01:30.002" for the status line.</summary>
        public string Leaderboard()
        {
            if (Results.Count == 0) return "";
            var parts = new string[Results.Count];
            for (int i = 0; i < Results.Count; i++)
            {
                var r = Results[i];
                var t = TimeSpan.FromMilliseconds(r.TotalMs);
                parts[i] = $"{i + 1}. {r.Name} {(int)t.TotalMinutes:00}:{t.Seconds:00}.{t.Milliseconds:000}";
            }
            return string.Join(" · ", parts);
        }

        /* ---------------------------------------------------------------- *
         *  Time: heartbeats, retransmits, timeouts, rejoin                   *
         * ---------------------------------------------------------------- */

        /// <summary>Once per frame (PeerBridge.Tick) or from tests: heartbeat every 1 s, resend unacked after 1 s, drop silent peers after 5 s, rejoin on backoff.</summary>
        public void Tick(double nowMs)
        {
            if (Closed) return;
            foreach (var kv in new List<KeyValuePair<string, double>>(closing)) if (nowMs >= kv.Value) { closing.Remove(kv.Key); guards.Remove(kv.Key); transport.Disconnect(kv.Key); }
            TickServer(nowMs);
            foreach (var k in Knocks.FindAll(k => nowMs - k.At > KnockMs)) Refuse(k.Id, "no-answer");
            foreach (var key in new List<string>(Peers.Keys))
            {
                var peer = Peers[key];
                if (!peer.HasCtl) continue;
                string id = WireId(key);
                if (nowMs >= peer.NextHeartbeatAt)
                {
                    peer.NextHeartbeatAt = nowMs + HeartbeatMs;
                    transport.Send(id, new Dictionary<string, object> { { "t", "hb" }, { "ts", nowMs } }, PeerBridge.Ctl);
                }
                foreach (var u in peer.Unacked)
                    if (nowMs - u.SentAt >= ResendMs) { u.SentAt = nowMs; u.Tries++; transport.Send(id, u.Msg, PeerBridge.Ctl); }
                if (nowMs - peer.LastHeard > TimeoutMs)
                {
                    DropPeer(key, "timeout");
                    if (!IsHost && key == HostKey) ScheduleRejoin();
                }
            }
            if (!IsHost && nowMs >= rejoinAt && !rejoining) _ = Rejoin();
        }

        /// <summary>Guest: come back with backoff 1/2/4/8 … 60 s while the game keeps running (the host keeps the slot).</summary>
        void ScheduleRejoin()
        {
            if (Closed || IsHost || (Code == null && !ViaServer)) return;
            if (ViaServer && HostAway) { Status?.Invoke("The host is away, the room waits for up to ten minutes."); return; }   // called again at 'here'
            RejoinBackoffMs = RejoinBackoffMs <= 0 ? 1000 : Math.Min(RejoinBackoffMs * 2, RejoinMaxBackoffMs);
            rejoinAt = now() + RejoinBackoffMs;
            Status?.Invoke($"Reconnecting to {(Code != null ? "room " + Code : "the room")} in {RejoinBackoffMs / 1000:0} s…");
        }

        async Task Rejoin()
        {
            rejoining = true;
            rejoinAt = double.PositiveInfinity;
            try
            {
                if (!ViaServer) await Join(Code);
                else if (line && !HostAway) await ReachHost();   // else at 'here', or once the line is back
                else throw new Exception("no line to the host");
            }
            catch (Exception e)
            {
                RallyLog.Info($"friends: rejoin failed: {e.Message}");
                rejoining = false;
                ScheduleRejoin();
            }
        }

        /// <summary>Guest tests / tooling: pretend the host connection is open under this id (with or without a ctl channel).</summary>
        public void SetHostConnection(string id, bool ctl = false)
        {
            hostId = id;
            HostConnected(id);
            if (ctl) OpenCtl(HostKey);
        }

        public void Close()
        {
            Closed = true;
            LeaveServer();
            if (listening) { PeerBridge.Event -= OnBridgeEvent; PeerBridge.Tick -= Tick; listening = false; }
            foreach (var id in conns) { try { transport.Disconnect(id); } catch { /* already gone */ } }
            foreach (var k in Knocks) transport.Disconnect(k.Id);
            conns.Clear();
            Peers.Clear();
            Knocks.Clear();
            Waiting = false;
            try { transport.Close(); } catch { /* ignore */ }
            Code = null;
        }
    }
}
