using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Net
{
    /// <summary>
    /// A room on the room server (Session.Server.cs against the messages of server/PROTOCOL.md): who may connect, the knock, places over a lost
    /// line and a reload, REMOVE and the ends of a room. The WebSocket and WebRTC themselves are room.jslib's, tried in Chrome.
    /// </summary>
    public class ServerRoomTests
    {
        sealed class Wire : IPeerTransport
        {
            public readonly List<(string id, Dictionary<string, object> m)> Out = new List<(string, Dictionary<string, object>)>();
            public readonly List<string> Closed = new List<string>();
            public bool Send(string id, Dictionary<string, object> m, string label) { Out.Add((id, m)); return true; }
            public bool IsOpen(string id, string label) => true;
            public void Disconnect(string id) => Closed.Add(id);
            public void Close() { }
        }

        readonly List<Dictionary<string, object>> sent = new List<Dictionary<string, object>>();
        void Sent(string json) => sent.Add(Json.ParseObject(json));
        [SetUp] public void SetUp() { sent.Clear(); PeerBridge.RoomSent += Sent; }
        [TearDown] public void TearDown() => PeerBridge.RoomSent -= Sent;

        static Dictionary<string, object> M(string json) => Json.ParseObject(json.Replace('\'', '"'));
        static PeerEvent Open(string id, string label = "") => new PeerEvent { Ev = "conn-open", Id = id, Label = label };
        const string HostIn = "{'t':'in','room':'a-r1','you':'H','host':'H','secret':'sss','code':'K7PXQ2','ticket':'a.tick','ticketMs':1000,'members':[{'id':'H','name':'HOST','car':'porsche','slot':0,'away':false}],'stage':'','locked':false,'ask':false,'ice':{'servers':[]}}";
        const string GuestIn = "{'t':'in','room':'a-r1','you':'G','host':'H','secret':'ggg','members':[{'id':'H','name':'HOST','car':'porsche','slot':0,'away':false},{'id':'G','name':'REV-17','car':'mv6','slot':1,'away':false}],'stage':'Rv7','locked':false,'ask':false,'ice':{'servers':[]}}";

        [Test]
        public void TheHostAnswersKnocksOnTheServerAndOnlyMembersCanConnect()
        {
            double now = 0; var wire = new Wire();
            var host = new Session("HOST", "porsche", wire, () => now) { IsHost = true };
            host.OnServer(M(HostIn));
            Assert.AreEqual("K7PXQ2", host.Code); Assert.AreEqual("a.tick", host.Ticket); Assert.IsTrue(host.IsHost && host.ViaServer);
            Assert.AreEqual(RoomState.Host, TeamStatus.StateOf(host));

            int knocks = 0; host.Knocked += _ => knocks++;
            host.OnServer(M("{'t':'knock','knock':'k1','name':'REV-17','car':'mv6','by':'code'}")); host.OnServer(M("{'t':'knock','knock':'k1','name':'REV-17','car':'mv6','by':'code'}"));
            host.OnServer(M("{'t':'knock','knock':'k2','name':'X','car':'mv6','by':'code'}")); host.OnServer(M("{'t':'knock','knock':'k3','name':'Y','car':'mv6','by':'code'}"));
            Assert.AreEqual(3, knocks);
            host.OnServer(M("{'t':'knock-gone','knock':'k3'}")); Assert.AreEqual(2, host.Knocks.Count);
            now = 1e6; host.Tick(now); Assert.AreEqual(2, host.Knocks.Count, "the server keeps the time");
            host.LetIn("k1"); host.Refuse("k2");
            CollectionAssert.AreEqual(new[] { "k1 True", "k2 False" }, sent.Where(m => m.Str("t") == "answer").Select(m => m.Str("knock") + " " + m.Get("yes")));
            Assert.AreEqual(1, host.PlayerCount, "in the room once it is connected");

            host.OnBridgeEvent(Open("stranger"));
            CollectionAssert.Contains(wire.Closed, "stranger"); Assert.AreEqual(1, host.PlayerCount);
            host.OnServer(M("{'t':'came','member':{'id':'G','name':'REV-17','car':'mv6','slot':4,'away':false}}"));
            host.OnBridgeEvent(new PeerEvent { Ev = "conn-open", Id = "G", Label = "", Metadata = M("{'name':'Somebody else'}") });
            Assert.AreEqual("REV-17", host.Peers["G"].Name, "the server's name"); Assert.AreEqual(4, host.Peers["G"].Slot);
            Assert.IsTrue(wire.Out.Any(o => o.id == "G" && o.m.Str("t") == "hello"));

            host.Locked = true; Assert.AreEqual(true, sent.Last().Get("locked"));
            host.Remove("G");
            Assert.AreEqual("G", sent.Last(m => m.Str("t") == "remove").Str("id")); Assert.AreEqual(1, host.PlayerCount);
            host.OnServer(M("{'t':'link','ticket':'a.new','ticketMs':5}")); Assert.AreEqual("a.new", host.Ticket);
            host.OnBridgeEvent(Open("G")); Assert.AreEqual(1, host.PlayerCount, "not back in by calling again");
        }

        [Test]
        public void AMemberThatLeftIsHungUpAndOneThatIsAwayIsNot()
        {
            var wire = new Wire(); var host = new Session("HOST", "porsche", wire, () => 0) { IsHost = true };
            host.OnServer(M(HostIn)); host.OnServer(M("{'t':'came','member':{'id':'G','name':'REV-17','car':'mv6','slot':1}}")); host.OnBridgeEvent(Open("G"));
            host.OnServer(M("{'t':'away','id':'G'}")); Assert.AreEqual(2, host.PlayerCount); Assert.IsEmpty(wire.Closed);
            host.OnServer(M("{'t':'left','id':'G','why':'left'}")); Assert.AreEqual(1, host.PlayerCount); CollectionAssert.Contains(wire.Closed, "G");
        }

        [Test]
        public void AGuestComesInKeepsItsPlaceOverALostLineAndHearsWhyARoomEnds()
        {
            double now = 1000; var wire = new Wire();
            var guest = new Session("NEW-99", "mv6", wire, () => now);   // a reload gave a new random callsign
            guest.OnServer(M("{'t':'waiting','hostAway':false}"));
            Assert.IsTrue(guest.Waiting);
            guest.OnServer(M(GuestIn));
            Assert.AreEqual("REV-17", guest.Name);
            Assert.IsFalse(guest.IsHost); Assert.IsFalse(guest.Waiting); Assert.AreEqual(RoomState.Joining, TeamStatus.StateOf(guest), "until the host's car can be heard");
            StringAssert.Contains("CONNECTING", TeamStatus.Heading(guest));
            guest.OnBridgeEvent(Open("H")); guest.OnBridgeEvent(Open("H", "ctl"));
            Assert.AreEqual(RoomState.Guest, TeamStatus.StateOf(guest)); Assert.IsNull(guest.Code, "came by link: no code to pass on");
            guest.OnServer(M("{'t':'away','id':'H'}")); StringAssert.Contains("HOST IS AWAY", TeamStatus.Heading(guest));
            Assert.IsTrue(guest.Peers.ContainsKey("host"), "driving goes on"); Assert.IsEmpty(wire.Closed);
            guest.OnServer(M("{'t':'here','id':'H'}")); Assert.IsFalse(guest.HostAway);

            // The host reloads: its connection ends, the server says away and here. No knocking at an empty house, and a call as soon as it is back.
            var heardS = new List<string>(); guest.Status += heardS.Add;
            guest.OnServer(M("{'t':'away','id':'H'}")); guest.OnBridgeEvent(new PeerEvent { Ev = "close", Id = "H", Label = "" });
            now += 60000; guest.Tick(now); Assert.IsFalse(heardS.Any(x => x.Contains("Reconnecting")), string.Join(" ", heardS));
            int calls = 0; Action<string> called = _ => calls++; PeerBridge.RoomCalled += called;
            guest.OnServer(M("{'t':'here','id':'H'}")); guest.Tick(now); PeerBridge.RoomCalled -= called;
            Assert.AreEqual(1, calls);
            guest.OnBridgeEvent(Open("H")); Assert.AreEqual(RoomState.Guest, TeamStatus.StateOf(guest));

            // The line drops: we say who we are when it is back. Driving never stopped.
            guest.OnBridgeEvent(new PeerEvent { Ev = "server", Type = "lost", Label = "" });
            sent.Clear(); guest.OnServer(M("{'t':'welcome','v':1}"));
            var back = sent.Single();
            Assert.AreEqual("back a-r1 G ggg", $"{back.Str("t")} {back.Str("room")} {back.Str("id")} {back.Str("secret")}");
            guest.OnServer(M("{'t':'no','to':'back','why':'no-place'}"));
            Assert.IsFalse(guest.Closed, "the server forgot the room: those who are connected drive on"); Assert.IsTrue(guest.Peers.ContainsKey("host"));

            foreach (var why in new[] { "removed", "host-left", "host-gone", "elsewhere" })
            {
                var g = new Session("G", "mv6", new Wire(), () => now); string heard = null; g.Refused += w => heard = w;
                g.OnServer(M(GuestIn)); g.OnServer(M("{'t':'closed','why':'" + why + "'}"));
                Assert.AreEqual(why, heard); Assert.IsTrue(g.Closed); Assert.AreNotEqual("The host closed the connection.", TeamStatus.WhyNot(why));
            }
        }

        [Test]
        public void RemoveAndLockHoldWhenTheServerDidNotHearThem()
        {
            var wire = new Wire(); var host = new Session("HOST", "porsche", wire, () => 0) { IsHost = true };
            string place = null; Action<string> stored = v => place = v; PeerBridge.Stored += stored;
            try
            {
                const string came = "{'t':'came','member':{'id':'G','name':'REV-17','car':'mv6','slot':1}}";
                string back = HostIn.Replace("'secret':'sss',", "").Replace("'members':[", "'members':[{'id':'G','name':'REV-17','car':'mv6','slot':1,'away':false},");
                host.OnServer(M(HostIn)); host.OnServer(M(came)); host.OnBridgeEvent(Open("G"));
                host.OnBridgeEvent(new PeerEvent { Ev = "server", Type = "lost", Label = "" });
                host.Remove("G"); host.Locked = true;   // into the void
                host.OnBridgeEvent(Open("G")); Assert.AreEqual(1, host.PlayerCount, "not back in meanwhile");

                sent.Clear(); wire.Closed.Clear(); host.OnServer(M(back));   // the server still has G in an open room
                Assert.AreEqual("G", sent.Single(m => m.Str("t") == "remove").Str("id")); Assert.AreEqual(true, sent.Single(m => m.Str("t") == "remove").Get("ban"));
                Assert.AreEqual(true, sent.Single(m => m.ContainsKey("locked")).Get("locked")); Assert.IsTrue(host.Locked);
                host.OnBridgeEvent(Open("G")); Assert.AreEqual(1, host.PlayerCount); CollectionAssert.Contains(wire.Closed, "G");

                // The same after a reload of the host's page: the place remembers both.
                StringAssert.Contains("\"gone\":[\"G\"]", place); StringAssert.Contains("\"locked\":true", place); StringAssert.Contains("\"url\":\"ws://test/ws\"", place);
                var again = new Session("HOST", "porsche", new Wire(), () => 0) { IsHost = true };
                Run(again, () => again.Return(place), t => { if (t == "back") PeerBridge.Raise(new PeerEvent { Ev = "server", Type = "msg", Label = "", Msg = M(back) }); });
                Assert.IsTrue(again.Locked); Assert.AreEqual("G", sent.Last(m => m.Str("t") == "remove").Str("id"));
                Assert.AreEqual(true, sent.Last(m => m.ContainsKey("locked")).Get("locked"));

                host.OnServer(M("{'t':'left','id':'G','why':'removed'}")); StringAssert.DoesNotContain("gone", place, "the server knows");
                sent.Clear(); host.OnServer(M(HostIn.Replace("'locked':false", "'locked':true"))); Assert.IsFalse(sent.Any(m => m.Str("t") == "remove" || m.ContainsKey("locked")));
            }
            finally { PeerBridge.Stored -= stored; }

            // A guest takes the lock as the server says it.
            var guest = new Session("G", "mv6", new Wire(), () => 0); guest.OnServer(M(GuestIn)); sent.Clear(); guest.OnServer(M(GuestIn.Replace("'locked':false", "'locked':true"))); Assert.IsTrue(guest.Locked); Assert.IsEmpty(sent);
        }

        /// <summary>
        /// Run something of a session that waits for the page: its events reach the session as in the game, its awaits go on at once, and
        /// <paramref name="server"/> answers each message to the room server. False when it has not ended after the events and <paramref name="seconds"/> of frames.
        /// </summary>
        static bool Run(Session s, Func<System.Threading.Tasks.Task> act, Action<string> server, double seconds = 0, bool welcome = true)
        {
            var context = System.Threading.SynchronizationContext.Current;
            System.Threading.SynchronizationContext.SetSynchronizationContext(null);
            typeof(Session).GetField("listening", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(s, true);
            Action<string> connect = only => { if (welcome) PeerBridge.Raise(new PeerEvent { Ev = "server", Type = "msg", Label = "", Msg = M("{'t':'welcome','v':1}") }); };
            Action<string> hear = json => server(Json.ParseObject(json).Str("t"));
            PeerBridge.Event += s.OnBridgeEvent; PeerBridge.RoomConnected += connect; PeerBridge.RoomSent += hear;
            try
            {
                var task = act();
                for (double t = 0; t < seconds * 1000 && !(task.IsCompleted && later.Count == 0); t += 100) { if (later.Count > 0) later.Dequeue()(); PeerBridge.RaiseTick(t); }
                if (task.IsFaulted) throw task.Exception.InnerException;
                return task.IsCompleted;
            }
            finally { PeerBridge.Event -= s.OnBridgeEvent; PeerBridge.RoomConnected -= connect; PeerBridge.RoomSent -= hear; System.Threading.SynchronizationContext.SetSynchronizationContext(context); }
        }

        static void No(string to, string why) => PeerBridge.Raise(new PeerEvent { Ev = "server", Type = "msg", Label = "", Msg = M("{'t':'no','to':'" + to + "','why':'" + why + "'}") });

        /// <summary>PeerJS that works: every join opens the room.</summary>
        static readonly Queue<Action> later = new Queue<Action>();   // one a frame, as a page reports
        static Action<string> PeerJs(List<string> joins) => code =>
        {
            joins.Add(code);
            later.Enqueue(() => PeerBridge.Raise(new PeerEvent { Ev = "open", Label = "" }));
            later.Enqueue(() => PeerBridge.Raise(new PeerEvent { Ev = "conn-open", Id = "nrr-" + code, Label = "" }));
        };

        [Test]
        public void AGuestOfAPeerJsRoomComesBackToItThoughThePageHasARoomServer()
        {
            double now = 0; var guest = new Session("G", "mv6", new Wire(), () => now);
            var joins = new List<string>(); var peerJs = PeerJs(joins); int asked = 0;
            PeerBridge.Joined += peerJs;
            try
            {
                Assert.IsTrue(Run(guest, async () => await guest.Join("ABCDEF"), t => { if (t == "knock") { asked++; No("knock", "no-room"); } }, 5));
                Assert.AreEqual(1, asked); CollectionAssert.AreEqual(new[] { "ABCDEF" }, joins); Assert.IsFalse(guest.ViaServer);

                Assert.IsTrue(Run(guest, () =>
                {
                    PeerBridge.Raise(new PeerEvent { Ev = "close", Id = "nrr-ABCDEF", Label = "" });
                    now = 1500; guest.Tick(now);
                    return System.Threading.Tasks.Task.CompletedTask;
                }, t => asked++, 5));
                Assert.AreEqual(2, joins.Count, "rejoined"); Assert.AreEqual(1, asked, "without asking the server about a room it does not know");
                Assert.IsTrue(guest.Peers.ContainsKey("host")); Assert.AreEqual(0, guest.RejoinBackoffMs);
            }
            finally { PeerBridge.Joined -= peerJs; }
        }

        [Test]
        public void NoWaitIsWithoutAnEnd()
        {
            var joins = new List<string>(); var peerJs = PeerJs(joins); PeerBridge.Joined += peerJs;
            try
            {
                // No answer at all to the search, then none to the knock.
                var a = new Session("G", "mv6", new Wire(), () => 0);
                Assert.IsTrue(Run(a, async () => await a.Join("ABCDEF"), _ => { }, 20, welcome: false)); Assert.AreEqual(1, joins.Count, "then PeerJS");
                var b = new Session("G", "mv6", new Wire(), () => 0);
                Assert.Throws<Exception>(() => Run(b, async () => await b.Join("ABCDEF"), _ => { }, 20)); Assert.AreEqual(1, joins.Count);

                // The host has been asked: it has its two minutes.
                Action<string> waiting = t => { if (t == "knock") PeerBridge.Raise(new PeerEvent { Ev = "server", Type = "msg", Label = "", Msg = M("{'t':'waiting','hostAway':false}") }); };
                var c = new Session("G", "mv6", new Wire(), () => 0); Assert.IsFalse(Run(c, async () => await c.Join("ABCDEF"), waiting, 100));
                var d = new Session("G", "mv6", new Wire(), () => 0); Assert.Throws<Exception>(() => Run(d, async () => await d.Join("ABCDEF"), waiting, 200));

                // LEAVE ROOM ends a wait too.
                var e = new Session("G", "mv6", new Wire(), () => 0); System.Threading.Tasks.Task left = null;
                Run(e, () => left = e.Join("ABCDEF"), waiting); Assert.IsFalse(left.IsCompleted);
                Run(e, () => { e.Close(); PeerBridge.RaiseTick(1); return System.Threading.Tasks.Task.CompletedTask; }, _ => { }); Assert.IsTrue(left.IsFaulted);
            }
            finally { PeerBridge.Joined -= peerJs; }
        }

        [Test]
        public void ARoomOpensOnPeerJsWhenTheServerDoesNotTakeOurWords()
        {
            var host = new Session("HOST", "porsche", new Wire(), () => 0);
            bool? opened = null;
            Assert.IsTrue(Run(host, async () => opened = await (System.Threading.Tasks.Task<bool>)typeof(Session).GetMethod("HostOnServer", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(host, null),
                t => { if (t == "create") No("create", "bad-message"); }));
            Assert.AreEqual(false, opened, "Host() goes on with PeerJS");
            foreach (var why in new[] { "bad-message", "no-ticket" }) StringAssert.EndsWith(".", TeamStatus.WhyNot(why));
        }

        [Test]
        public void OurPlaceIsOnlyForTheServerItIsOn()
        {
            string place = Json.Stringify(new Dictionary<string, object> { { "url", "wss://rooms.example.org/ws" }, { "room", "r" }, { "you", "Y" }, { "secret", "s" }, { "code", "K7PXQ2" } });
            Assert.AreEqual("K7PXQ2", Session.PlaceCode(place)); Assert.IsNull(Session.PlaceCode("junk"));
            var connected = new List<string>(); Action<string> note = connected.Add; PeerBridge.RoomConnected += note;
            try
            {
                var s = new Session("G", "mv6", new Wire(), () => 0); bool? back = null;
                Run(s, async () => back = await s.Return(place), _ => { }, 20, welcome: false);   // the page finds another server and says none
                CollectionAssert.AreEqual(new[] { "wss://rooms.example.org/ws" }, connected); Assert.AreEqual(false, back); Assert.IsEmpty(sent, "neither the secret nor the ticket");
                s = new Session("G", "mv6", new Wire(), () => 0);
                Run(s, async () => back = await s.Return(place.Replace("url", "old")), _ => { }); Assert.AreEqual(false, back); Assert.AreEqual(1, connected.Count, "a place that does not say where: not used"); Assert.IsEmpty(sent);
            }
            finally { PeerBridge.RoomConnected -= note; }
        }

        [Test]
        public void AStageNameIsAlwaysOneTheServerTakes()
        {
            // server/src/messages.js: stage
            var takes = new System.Text.RegularExpressions.Regex(@"^[^\p{Cc}\p{Cf}\p{Cs}\p{Co}\p{Zl}\p{Zp}]{0,80}$");
            string family = char.ConvertFromUtf32(0x1F468) + "\u200d" + char.ConvertFromUtf32(0x1F469);
            foreach (var name in new[] { "Rv7 Hardangervidda", "A\u200dB", "Tur " + family, "\ud83d", "x\udc00y", new string('a', 59) + char.ConvertFromUtf32(0x1F698), "one\u2028two\nthree", "\u202egnihtemos", "\ue000", "<b>x</b>", null })
            {
                sent.Clear();
                var host = new Session("HOST", "porsche", new Wire(), () => 0) { IsHost = true }; host.OnServer(M(HostIn)); host.SetStageName("before"); host.SetStageName(name);
                string stage = sent.Last(m => m.ContainsKey("stage")).Str("stage");
                for (int i = 0; i < stage.Length; i++) Assert.IsFalse(char.IsSurrogate(stage[i]) && !(char.IsHighSurrogate(stage[i]) ? i + 1 < stage.Length && char.IsLowSurrogate(stage[i + 1]) : i > 0 && char.IsHighSurrogate(stage[i - 1])), "half an emoji");
                StringAssert.IsMatch(takes.ToString(), System.Text.RegularExpressions.Regex.Replace(stage, @"[\ud800-\udbff][\udc00-\udfff]", "e"));
            }
            Assert.AreEqual("Tur " + family.Replace("\u200d", ""), RouteShare.CleanName("Tur " + family), "the emoji themselves stay");
            Assert.AreEqual(new string('a', 59), RouteShare.CleanName(new string('a', 59) + char.ConvertFromUtf32(0x1F698)));
            Assert.AreEqual("Kari", Rally.Core.TopTen.CleanName("Ka\u200bri\u202e"));
        }

        [Test]
        public void WhoHasTheOlderVersionIsToldToReload()
        {
            var s = new Session("G", "mv6", new Wire(), () => 0); var heard = new List<bool>(); s.OtherVersion += heard.Add;
            s.OnServer(M("{'t':'reload','old':'game'}")); s.OnServer(M("{'t':'no','to':'knock','why':'other-version','host':3,'you':1}")); s.OnServer(M("{'t':'no','to':'knock','why':'other-version','host':1,'you':3}"));
            CollectionAssert.AreEqual(new[] { true, true, false }, heard);
        }

        [Test]
        public void TheInviteLinkCarriesTheTicketAfterTheHashAndNothingElse()
        {
            Assert.AreEqual("https://x.org/unity/#invite=a.tick", ShareLinks.InviteLink("https://x.org/unity/", "drive=59,6&car=mv6&at=59,6,1", "a.tick"));
            Assert.AreEqual("http://192.168.1.5:8790/unity/?server=ws://192.168.1.5:8790/ws#invite=a.t", ShareLinks.InviteLink("http://192.168.1.5:8790/unity/", "t=now&server=ws://192.168.1.5:8790/ws&w=rain", "a.t"));
            Assert.IsTrue(Session.PlaceIsHosts("{\"room\":\"r\",\"mine\":true}")); Assert.IsFalse(Session.PlaceIsHosts("{\"room\":\"r\",\"mine\":false}")); Assert.IsFalse(Session.PlaceIsHosts("junk"));
        }
    }
}
