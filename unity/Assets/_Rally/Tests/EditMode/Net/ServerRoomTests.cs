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
