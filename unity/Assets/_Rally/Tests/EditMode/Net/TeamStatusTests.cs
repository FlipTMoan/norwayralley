using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Net
{
    /// <summary>
    /// TEAM (owner 2026-12-17): health, stage metres and learner on the state packets (optional keys, so JS and older builds still
    /// read them), the ping the host measures and passes on, the rows the popup lists, the key's toggle, and the popup in Hud.uxml.
    /// </summary>
    public class TeamStatusTests
    {
        sealed class FakeTransport : IPeerTransport
        {
            public readonly Dictionary<string, List<Dictionary<string, object>>> Sent = new Dictionary<string, List<Dictionary<string, object>>>();
            public List<Dictionary<string, object>> To(string id) => Sent.TryGetValue(id, out var l) ? l : (Sent[id] = new List<Dictionary<string, object>>());
            public bool Send(string id, Dictionary<string, object> msg, string label) { To(id).Add(new Dictionary<string, object>(msg)); return true; }
            public bool IsOpen(string id, string label) => true;
            public void Disconnect(string id) { }
            public void Close() { }
        }

        [Test]
        public void HealthStageAndLearnerRideOnTheStatePacketAsOptionalKeys()
        {
            var s = new StatePacket { X = 1, Kind = "volvo240", Name = "ELG-42", Health = 63, StageM = 1234, Learner = true };
            var json = Json.Stringify(s.Encode());
            StringAssert.EndsWith(",\"hp\":63,\"sd\":1234,\"ln\":1}", json);
            Assert.Less(json.Length, 140, "still a small packet every 80 ms");
            var back = StatePacket.Decode(Json.ParseObject(json));
            Assert.AreEqual(63, back.Health); Assert.AreEqual(1234, back.StageM); Assert.IsTrue(back.Learner); Assert.IsNull(back.PingMs);

            // An older Unity build or the JS game sends none of them: unknown, not "0 % health".
            var old = StatePacket.Decode(Json.ParseObject("{\"t\":\"s\",\"x\":1,\"y\":0,\"z\":0,\"h\":0,\"p\":0,\"r\":0,\"v\":0,\"k\":\"porsche\",\"n\":\"JS\"}"));
            Assert.IsNull(old.Health); Assert.IsNull(old.StageM); Assert.IsFalse(old.Learner);
            // And a packet without them encodes exactly as before (byte-compatible with multiplayer.js encodeState).
            var plain = Json.Stringify(new StatePacket { Kind = "porsche", Name = "N" }.Encode());
            Assert.IsFalse(plain.Contains("hp") || plain.Contains("sd") || plain.Contains("ln") || plain.Contains("pg"), plain);
        }

        [Test]
        public void TheHostMeasuresPingAndPassesHealthAndPingOnToTheOthers()
        {
            double now = 1000;
            var wire = new FakeTransport();
            var host = new Session("HOST", "porsche", wire, () => now) { IsHost = true };
            host.AcceptGuest("a", "A", "porsche", ctl: true); host.OpenCtl("a");
            host.AcceptGuest("b", "B", "volvo240", ctl: true); host.OpenCtl("b");
            now = 1040;
            host.OnHostData("a", new Dictionary<string, object> { { "t", "hbr" }, { "ts", 1000.0 }, { "at", 1020.0 } });
            Assert.AreEqual(40, host.Peers["a"].PingMs, 1e-9, "a heartbeat's round trip");

            var packet = new StatePacket { X = 5, Kind = "porsche", Name = "A", Health = 71, StageM = 800, PingMs = 1 }.Encode();
            host.OnHostData("a", packet);
            Assert.AreEqual(71, host.Peers["a"].Health); Assert.AreEqual(800, host.Peers["a"].StageM);
            Assert.AreEqual(40, host.Peers["a"].PingMs, 1e-9, "a guest's own pg is ignored");
            var relayed = wire.To("b").Last(m => m.Str("t") == "s");
            Assert.AreEqual("a", relayed.Str("from")); Assert.AreEqual(71, relayed.Num("hp")); Assert.AreEqual(40, relayed.Num("pg"), "b learns a's ping to the host");

            // On guest b: a's health and ping arrive with the relayed state; the host's own ping is b's measurement.
            var guest = new Session("B", "volvo240", new FakeTransport(), () => now);
            guest.SetHostConnection("nrr-ROOM", ctl: true);
            guest.OnGuestData(relayed);
            Assert.AreEqual(71, guest.Peers["a"].Health); Assert.AreEqual(40, guest.Peers["a"].PingMs, 1e-9);
            guest.OnGuestData(new Dictionary<string, object> { { "t", "hbr" }, { "ts", 1000.0 }, { "at", 1020.0 } });
            guest.OnGuestData(new StatePacket { Kind = "porsche", Name = "HOST", Health = 100, From = "host" }.Encode());
            Assert.AreEqual(40, guest.Peers["host"].PingMs, 1e-9);
            Assert.AreEqual(100, guest.Peers["host"].Health);
        }

        [Test]
        public void RowsListFinishersFirstThenTheFurthestAlongWithConnectionAndGap()
        {
            double now = 1000;
            var host = new Session("HOST", "porsche", new FakeTransport(), () => now) { IsHost = true };
            typeof(Session).GetProperty("Code").SetValue(host, "ABCD");
            host.AcceptGuest("a", "A", "volvo240", ctl: true); host.OpenCtl("a");
            host.AcceptGuest("b", "B", "baja", ctl: true); host.OpenCtl("b");
            host.AcceptGuest("c", "C", "ranger");
            Assert.AreEqual("TEAM 4", TeamStatus.ButtonText(host));
            Assert.AreEqual("TEAM", TeamStatus.ButtonText(null));

            host.OnHostData("a", new StatePacket { X = 0, Kind = "volvo240", Name = "A", Health = 40, StageM = 2500, Learner = true }.Encode());
            host.OnHostData("b", new StatePacket { X = 0, Kind = "baja", Name = "B", Health = 90, StageM = 900 }.Encode());
            host.OnHostData("c", new Dictionary<string, object> { { "t", "result" }, { "name", "C" }, { "timeMs", 60000.0 }, { "penaltyMs", 5000.0 } });
            now = 1040;
            host.OnHostData("a", new Dictionary<string, object> { { "t", "hbr" }, { "ts", 1000.0 } });
            now = 1500;

            var me = new TeamRow { Name = "HOST", Kind = "porsche", Health = 100, StageM = 1500 };
            var rows = TeamStatus.Build(host, me, now);
            CollectionAssert.AreEqual(new[] { "C", "A", "HOST", "B" }, rows.Select(r => r.Name).ToArray(), "finished, then the furthest along");
            Assert.AreEqual("1:05.00", TeamStatus.Time(rows[0].FinishMs), "the board's time with penalties");
            Assert.AreEqual("P1 · FINISHED", TeamStatus.Place(rows, 0));
            Assert.AreEqual("P2 · 2.50 km", TeamStatus.Place(rows, 1));
            var a = rows[1]; var self = rows[2]; var b = rows[3];
            Assert.IsTrue(self.Me && self.Host); Assert.AreEqual("", TeamStatus.Connection(self), "the name already says YOU");
            Assert.IsTrue(a.Learner); Assert.AreEqual(40, a.Health); Assert.AreEqual(RoomCodes.PaintForSlot(1), a.Paint);
            Assert.AreEqual("+1.0 km", TeamStatus.Gap(a, self)); Assert.AreEqual("-600 m", TeamStatus.Gap(b, self));
            Assert.AreEqual("40 ms", TeamStatus.Connection(a), "the ping while the link kind is not known yet");
            host.Peers["a"].Path = PathKind.Lan;
            Assert.AreEqual("LAN direct · 40 ms", TeamStatus.Connection(TeamStatus.Build(host, me, now).First(r => r.Name == "A")));
            Assert.AreEqual(-1, rows[0].Health, "the JS player sent no health: unknown");

            now = 1000 + TeamStatus.SlowMs + 600;
            StringAssert.StartsWith("SLOW", TeamStatus.Connection(TeamStatus.Build(host, me, now).First(r => r.Name == "B")));
            now = 1000 + Session.TimeoutMs + 600;
            Assert.AreEqual("NO SIGNAL", TeamStatus.Connection(TeamStatus.Build(host, me, now).First(r => r.Name == "B")));
            Assert.AreEqual("JOINING", TeamStatus.Connection(new TeamRow { SilentMs = double.PositiveInfinity }));

            // Free drive: no stage metres, the straight distance instead.
            Assert.AreEqual("2.4 km away", TeamStatus.Gap(new TeamRow { StageM = -1, X = 2400, HasPos = true }, new TeamRow { StageM = -1, HasPos = true }));
            Assert.AreEqual("", TeamStatus.Gap(new TeamRow { StageM = -1 }, new TeamRow { StageM = -1 }));
        }

        [Test]
        public void TheTeamKeyOpensThePopupOnTheStartScreenAndTheOverlayWhileDriving()
        {
            Assert.AreEqual((true, false), TeamStatus.Toggle(startScreen: true, popup: false, overlay: false));
            Assert.AreEqual((false, false), TeamStatus.Toggle(startScreen: true, popup: true, overlay: false));
            Assert.AreEqual((false, true), TeamStatus.Toggle(startScreen: false, popup: false, overlay: false), "driving: the overlay, no popup");
            Assert.AreEqual((false, false), TeamStatus.Toggle(startScreen: false, popup: false, overlay: true));
            Assert.AreEqual((false, true), TeamStatus.Toggle(startScreen: false, popup: true, overlay: false), "never a popup over the drive");
        }

        static Session WithCode(Session s, string code) { typeof(Session).GetProperty("Code").SetValue(s, code); return s; }

        [Test]
        public void ThePopupShowsOneStateOutJoiningHostOrGuest()
        {
            double now = 1000;
            // Not in a room: no session, a closed one, or a guest whose code was not even valid.
            Assert.AreEqual(RoomState.Out, TeamStatus.StateOf(null));
            Assert.AreEqual(RoomState.Out, TeamStatus.StateOf(new Session("G", "porsche", new FakeTransport(), () => now)));
            var closed = WithCode(new Session("G", "porsche", new FakeTransport(), () => now) { IsHost = true }, "ABCD");
            closed.Close();
            Assert.AreEqual(RoomState.Out, TeamStatus.StateOf(closed));
            Assert.AreEqual((true, false, false, false, true), TeamStatus.Sections(RoomState.Out), "HOST / JOIN and the status line (a failed JOIN says why)");
            Assert.AreEqual("", TeamStatus.Heading(null));

            // A guest with a code but no answer from the host yet: connecting, not "in a room of 1" (the bug before 2026-12-18).
            var guest = WithCode(new Session("G", "volvo240", new FakeTransport(), () => now), "KQ7M");
            Assert.AreEqual(RoomState.Joining, TeamStatus.StateOf(guest));
            Assert.AreEqual("CONNECTING TO ROOM KQ7M…", TeamStatus.Heading(guest));
            Assert.AreEqual("TEAM", TeamStatus.ButtonText(guest), "no TEAM 1 while connecting");
            Assert.AreEqual((false, false, false, true, true), TeamStatus.Sections(RoomState.Joining), "no join card and no QR for a room not reached yet; LEAVE cancels");

            guest.SetHostConnection("nrr-KQ7M", ctl: true);
            Assert.AreEqual(RoomState.Guest, TeamStatus.StateOf(guest));
            Assert.AreEqual("PLAYERS · 2 · GUEST", TeamStatus.Heading(guest));
            Assert.AreEqual("TEAM 2", TeamStatus.ButtonText(guest));
            Assert.AreEqual((false, true, true, true, false), TeamStatus.Sections(RoomState.Guest), "a guest shows the join card (QR) too");

            var host = WithCode(new Session("H", "porsche", new FakeTransport(), () => now) { IsHost = true }, "KQ7M");
            Assert.AreEqual(RoomState.Host, TeamStatus.StateOf(host));
            host.AcceptGuest("a", "A", "baja", ctl: true);
            Assert.AreEqual("PLAYERS · 2 · YOU HOST", TeamStatus.Heading(host));
            Assert.AreEqual((false, true, true, true, false), TeamStatus.Sections(RoomState.Host));
            host.Close();
            Assert.AreEqual(RoomState.Out, TeamStatus.StateOf(host), "LEAVE ROOM");
        }

        [Test]
        public void TheJoinLinkIsThePageAndTheRoomCodeAndNothingElse()
        {
            string link = Rally.Gameplay.ShareLinks.RoomLink("https://example.github.io/norwayralley/unity/", " kq7m");
            Assert.AreEqual("https://example.github.io/norwayralley/unity/?room=KQ7M", link);
            var q = link.Substring(link.IndexOf('?'));
            Assert.AreEqual("KQ7M", Rally.Gameplay.ShareLinks.ParseState(q).Room, "a game opening it joins the room");
            Assert.IsNull(Rally.Gameplay.ShareLinks.Parse(q), "no stage: the room sends the host's");
            Assert.IsTrue(Rally.Gameplay.ShareLinks.StartsHere(q));
            foreach (var key in new[] { "at=", "drive=", "route=", "seed=", "car=", "tyres=", "t=", "w=", "&" })
                Assert.IsFalse(q.Contains(key), key + ": never a position, a stage or the sharer's settings in the join link or its QR code");
        }

        static XElement doc;
        static XElement Doc => doc ??= XDocument.Load("Assets/_Rally/Runtime/UI/Hud.uxml").Root;
        static XElement Named(string name) => Doc.Descendants().First(e => (string)e.Attribute("name") == name);
        static IEnumerable<string> NamesUnder(string name) => Named(name).Descendants().Select(e => (string)e.Attribute("name")).Where(n => n != null);

        [Test]
        public void TeamSitsBetweenSettingsAndShareAndItsPopupHasTheRoomControlsAndARedX()
        {
            var options = Named("settingsBtn").Parent.Elements().Select(e => (string)e.Attribute("name")).ToList();
            Assert.AreEqual(options.IndexOf("settingsBtn") + 1, options.IndexOf("teamBtn"), "TEAM right after SETTINGS");
            Assert.AreEqual(options.IndexOf("teamBtn") + 1, options.IndexOf("shareBtn"), "and before SHARE");
            Assert.IsFalse(Doc.Descendants().Any(e => (string)e.Attribute("name") == "friends"), "the always-visible DRIVE WITH FRIENDS panel is gone");

            var team = NamesUnder("teamOverlay").ToList();
            foreach (var n in new[] { "hostButton", "roomCode", "joinButton", "roomStatus", "teamCode", "teamCopyCode", "teamCopyLink", "teamRole", "teamRows", "teamLeave", "teamKnocks", "teamLock", "teamHostStage" })
                CollectionAssert.Contains(team, n);
            // The join card (2026-12-18): the QR code beside the code, the link text and the two COPY buttons; out of a room HOST / JOIN.
            var card = NamesUnder("teamCard").ToList();
            foreach (var n in new[] { "teamQr", "teamCode", "teamLink", "teamCopyCode", "teamCopyLink" }) CollectionAssert.Contains(card, n);
            CollectionAssert.IsSubsetOf(new[] { "hostButton", "roomCode", "joinButton" }, NamesUnder("teamOut").ToList());
            // One button look in the popup: teamAction (filled .primary for HOST / JOIN, red-edged for LEAVE), the X apart.
            foreach (var b in Named("teamOverlay").Descendants().Where(e => e.Name.LocalName == "Button" && (string)e.Attribute("name") != "teamClose"))
                StringAssert.Contains("teamAction", (string)b.Attribute("class"), (string)b.Attribute("name"));
            StringAssert.Contains("primary", (string)Named("hostButton").Attribute("class"));
            StringAssert.Contains("primary", (string)Named("joinButton").Attribute("class"));
            StringAssert.Contains("teamLeave", (string)Named("teamLeave").Attribute("class"));
            var close = Named("teamClose");
            StringAssert.Contains("closeX", (string)close.Attribute("class"), "the red X");
            var bar = close.Parent.Elements().ToList();
            Assert.AreEqual(close, bar.Last(), "in the upper right corner of the title bar");
            Assert.IsTrue(bar.Any(e => ((string)e.Attribute("class") ?? "").Contains("logSpacer")), "pushed right by the spacer");

            // The overlay while driving never takes the pointer from the drive.
            var mini = Named("teamMini");
            Assert.IsTrue(mini.DescendantsAndSelf().All(e => (string)e.Attribute("picking-mode") == "Ignore"));
            CollectionAssert.Contains(NamesUnder("hudButtons").ToList(), "teamButton", "the TEAM chip: the touch way to the overlay");

            // The card about a knock (2026-12-23): LET IN, NO, and a red X that is not a no.
            var card2 = NamesUnder("knockCard").ToList();
            foreach (var n in new[] { "knockWho", "knockYes", "knockNo", "knockClose" }) CollectionAssert.Contains(card2, n);
            StringAssert.Contains("closeX", (string)Named("knockClose").Attribute("class"));

            // The key is in the help and on the help line.
            Assert.IsTrue(Doc.Descendants().Any(e => (string)e.Attribute("text") == "Y" && ((string)e.Attribute("class") ?? "").Contains("helpCell")));
            StringAssert.Contains("Y team", (string)Named("helpLine").Attribute("text"));
        }
    }
}
