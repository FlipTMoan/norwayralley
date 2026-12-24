using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Net
{
    /// <summary>
    /// Safer rooms (plan_20261223_internet_multiplayer, step 2): the checked reader for everything another player sends, names and codes, the knock,
    /// NO, REMOVE, LOCK ROOM, three strikes, and only the host picking the stage.
    /// </summary>
    public class DoorTests
    {
        sealed class Wire : IPeerTransport
        {
            public readonly List<(string id, Dictionary<string, object> m, string label)> Out = new List<(string, Dictionary<string, object>, string)>();
            public readonly List<string> Closed = new List<string>();
            public readonly HashSet<string> NoCtl = new HashSet<string>();
            public bool Send(string id, Dictionary<string, object> m, string label) { Out.Add((id, new Dictionary<string, object>(m), label)); return true; }
            public bool IsOpen(string id, string label) => label == "" || !NoCtl.Contains(id);
            public void Disconnect(string id) => Closed.Add(id);
            public void Close() { }
            public List<string> Types(string id) => Out.Where(o => o.id == id).Select(o => o.m.Str("t")).ToList();
            public Dictionary<string, object> Last(string id, string t) => Out.LastOrDefault(o => o.id == id && o.m.Str("t") == t).m;
        }

        static Dictionary<string, object> M(string json) => Json.ParseObject(json);
        static Dictionary<string, object> State(double x = 1) => new StatePacket { X = x, Y = 2, Z = 3, Speed = 20, Vx = 1, Vz = 2, YawRate = 0.1, Seq = (int)x, SentMs = 5, Health = 80, StageM = 12, Learner = true, Kind = "mv6", Name = "A" }.Encode();

        // ---- the reader ----

        [Test]
        public void WhatOurOwnGameAndTheOldOnesSendComesThroughWhole()
        {
            var sky = new RoomSky { SceneUtc = new DateTime(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc), HostAtMs = 1234.5, Choice = TimeChoice.Now, Weather = WeatherMode.Live,
                Wind = (WindMode)Enum.GetValues(typeof(WindMode)).GetValue(1), ForceAurora = true, Precip = (PrecipKind.Rain, 2f), Mist = 0.5f, GroundFog = 0.25f };   // every optional field set: one the reader does not know would be lost without a word
            Assert.AreNotEqual(WindMode.Auto, sky.Wind);
            var route = new SharedRoute { Name = "Home", Profile = "driving", A = new LatLon(60.1, 10.1), B = new LatLon(60.2, 10.2), LengthM = 12000 };
            var messages = new List<Dictionary<string, object>>
            {
                State(), new Bump { To = "host", Nx = 1, Nz = 0, V = 5, J = 900, M = 1200, AtMs = 77 }.Encode(), sky.Encode(), RouteShare.Message("me", "Kari", new[] { route }),
                M("{\"t\":\"s\",\"x\":1,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5,\"k\":\"porsche\",\"n\":\"A\"}"),   // the JS game
                M("{\"t\":\"hb\",\"ts\":12.5}"), M("{\"t\":\"hbr\",\"ts\":12.5,\"at\":99}"), M("{\"t\":\"ack\",\"seq\":3}"), M("{\"t\":\"go\",\"atMs\":5000,\"seq\":2}"),
                M("{\"t\":\"join\",\"id\":\"9f-a_1\",\"name\":\"ØRN-12\",\"kind\":\"baja\",\"slot\":2}"), M("{\"t\":\"leave\",\"id\":\"9f-a_1\"}"),
                M("{\"t\":\"hello\",\"slot\":1,\"peers\":[{\"id\":\"b\",\"name\":\"B\",\"kind\":\"mv6\",\"slot\":2}],\"host\":{\"name\":\"H\",\"kind\":\"porsche\"},\"pass\":\"abc\",\"hs\":1}"),
                M("{\"t\":\"route\",\"route\":{\"kind\":\"osrm\",\"query\":\"?route=osrm:59.11720,6.14000;60.20000,6.20000;driving\",\"seed\":0}}"),
                M("{\"t\":\"route\",\"route\":{\"kind\":\"endless\",\"query\":\"?seed=9e3779b97f4a7c15;60.10000,10.20000\",\"seed\":11400714819323198485}}"),
                M("{\"t\":\"result\",\"name\":\"A\",\"timeMs\":61000,\"penaltyMs\":5000}"), M("{\"t\":\"board\",\"results\":[{\"name\":\"A\",\"timeMs\":61000,\"penaltyMs\":0}]}"),
                M("{\"t\":\"wait\"}"), M("{\"t\":\"no\",\"why\":\"no-answer\"}"), M("{\"t\":\"rules\",\"hs\":0}"),
            };
            foreach (var m in messages)
            {
                var clean = MessageCheck.Clean(M(Json.Stringify(m)));
                Assert.IsNotNull(clean, Json.Stringify(m));
                foreach (var kv in M(Json.Stringify(m))) Assert.AreEqual(Json.Stringify(kv.Value), Json.Stringify(clean.Get(kv.Key)), $"{m.Str("t")}.{kv.Key}");
            }
            // Something from a newer build: nothing of it gets in, and it is no fault. Fields we do not know are left out of what we do.
            CollectionAssert.AreEquivalent(new[] { "t", "seq" }, MessageCheck.Clean(M("{\"t\":\"future\",\"seq\":4,\"x\":[1,2]}")).Keys);
            var s = State(); s["evil"] = "<img>";
            Assert.IsFalse(MessageCheck.Clean(s).ContainsKey("evil"));
        }

        [Test]
        public void WrongMessagesAreRefused()
        {
            foreach (var json in new[]
            {
                "{}", "{\"t\":5}", "{\"t\":\"aaaaaaaaaaaaaaaaaaaaaaa\"}",
                "{\"t\":\"s\"}", "{\"t\":\"s\",\"x\":1}", "{\"t\":\"s\",\"x\":\"NaN\",\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5}", "{\"t\":\"s\",\"x\":1e300,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5}",
                "{\"t\":\"s\",\"x\":1,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":900}", "{\"t\":\"s\",\"x\":1,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5,\"vx\":1e9}",
                "{\"t\":\"s\",\"x\":1,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5,\"hp\":1e12}", "{\"t\":\"s\",\"x\":1,\"y\":2,\"z\":3,\"h\":0,\"p\":0,\"r\":0,\"v\":5,\"from\":\"a b\"}",
                "{\"t\":\"bump\",\"to\":\"host\",\"nx\":1,\"nz\":0,\"v\":5,\"j\":1e9,\"m\":1200}", "{\"t\":\"hb\"}", "{\"t\":\"hbr\",\"ts\":0,\"at\":1e300}", "{\"t\":\"ack\"}", "{\"t\":\"go\",\"atMs\":\"now\"}",
                "{\"t\":\"join\",\"id\":\"host\",\"name\":\"x\"}", "{\"t\":\"leave\",\"id\":\"host\"}", "{\"t\":\"leave\"}", "{\"t\":\"hello\",\"slot\":-3}", "{\"t\":\"hello\",\"slot\":1,\"peers\":[5]}",
                "{\"t\":\"route\"}", "{\"t\":\"route\",\"route\":\"x\"}", "{\"t\":\"route\",\"route\":{\"query\":\"https://evil.example/?route=osrm:1,2;3,4\"}}", "{\"t\":\"route\",\"route\":{\"query\":\"?drive=59,6#x\"}}",
                "{\"t\":\"route\",\"route\":{\"query\":\"//evil.example\"}}", "{\"t\":\"route\",\"route\":{\"query\":\"?drive=59,6&next=http://evil.example\"}}", "{\"t\":\"route\",\"route\":{\"query\":7}}",
                "{\"t\":\"result\",\"timeMs\":-5}", "{\"t\":\"result\",\"timeMs\":1e30}", "{\"t\":\"result\"}", "{\"t\":\"board\",\"results\":[{\"timeMs\":-1}]}",
                "{\"t\":\"top10\"}", "{\"t\":\"routes\"}", "{\"t\":\"sky\",\"utc\":1e300,\"at\":0}", "{\"t\":\"sky\",\"utc\":0,\"at\":1e300}", "{\"t\":\"sky\",\"utc\":0,\"at\":0,\"fc\":[[0,1e30]]}", "{\"t\":\"rules\"}",
            }) Assert.IsNull(MessageCheck.Clean(M(json)), json);
            Assert.IsNull(MessageCheck.Clean(null));
            Assert.IsNull(MessageCheck.Clean(State(), MessageCheck.MaxBytes + 1), "a state of 4 KB");
            Assert.IsNotNull(MessageCheck.Clean(M("{\"t\":\"top10\",\"key\":\"k\"}"), 60000)); Assert.IsNull(MessageCheck.Clean(M("{\"t\":\"top10\",\"key\":\"k\"}"), MessageCheck.MaxBytesLong + 1));
            var many = new Dictionary<string, object> { { "t", "hello" }, { "slot", 1.0 }, { "peers", Enumerable.Range(0, 50).Select(i => (object)new Dictionary<string, object> { { "id", "p" + i } }).ToList() } };
            Assert.IsNull(MessageCheck.Clean(many));
            Assert.Throws<FormatException>(() => Json.Parse(new string('[', 60000)), "nesting ends in an error, not in the end of the stack");
        }

        [Test]
        public void GarbageNeverStopsTheGame()
        {
            var random = new Random(5);
            string[] types = { "s", "bump", "hello", "join", "leave", "route", "go", "result", "board", "hb", "hbr", "ack", "top10", "routes", "sky", "wait", "rules", "x" };
            string[] keys = { "x", "y", "z", "h", "p", "r", "v", "k", "n", "from", "to", "nx", "nz", "j", "m", "at", "ts", "seq", "slot", "peers", "host", "id", "name", "kind", "route", "query", "atMs", "timeMs", "penaltyMs", "results", "key", "entries", "routes", "utc", "fc", "hs", "q", "w", "vx", "vz" };
            object Value(int depth) => random.Next(depth > 3 ? 7 : 9) switch
            {
                0 => null, 1 => true, 2 => random.NextDouble() * 100, 3 => -1e300 * random.NextDouble(), 4 => "host", 5 => new string('<', random.Next(300)), 6 => double.NaN,
                7 => Enumerable.Range(0, random.Next(4)).Select(_ => Value(depth + 1)).ToList(), _ => Object(depth + 1),
            };
            Dictionary<string, object> Object(int depth)
            {
                var o = new Dictionary<string, object>();
                for (int i = random.Next(12); i > 0; i--) o[keys[random.Next(keys.Length)]] = Value(depth);
                return o;
            }
            double now = 0;
            for (int round = 0; round < 40; round++)
            {
                var host = new Session("H", "porsche", new Wire(), () => now) { IsHost = true };
                var guest = new Session("G", "porsche", new Wire(), () => now);
                guest.SetHostConnection("nrr-ROOM", ctl: true);
                for (int i = 0; i < 400; i++)
                {
                    now += 40;
                    if (!host.Peers.ContainsKey("a")) { host.AcceptGuest("a" , "A", "mv6", ctl: true); }
                    var m = Object(0); m["t"] = types[random.Next(types.Length)];
                    host.OnHostData("a", m); guest.OnGuestData(new Dictionary<string, object>(m));
                    foreach (var s in new[] { host, guest }) { s.Tick(now); foreach (var p in s.Peers.Values) if (p.Track.TrySample(now, out var pose)) Assert.IsTrue(Math.Abs(pose.X) < 1e7 && Math.Abs(pose.Yaw) < 1e7); }
                }
            }
        }

        [Test]
        public void NamesAreLettersDigitsAndDashesAndCodesHaveSixCharacters()
        {
            Assert.AreEqual("Kari-Nordmann", RoomCodes.CleanName("  Kari  Nordmann "));
            Assert.AreEqual("BJØRN-42", RoomCodes.CleanName("BJØRN-42")); Assert.AreEqual("Ольга", RoomCodes.CleanName("Ольга"));
            Assert.AreEqual("size300Hi", RoomCodes.CleanName("<size=300>Hi")); Assert.AreEqual(16, RoomCodes.CleanName(new string('a', 5000)).Length);
            Assert.IsNull(RoomCodes.CleanName("<>\u0007\u202e")); Assert.IsNull(RoomCodes.CleanName(null));
            Assert.IsFalse(TopTen.CleanName("<b>Kari").Contains("<")); Assert.IsFalse(RouteShare.CleanName("<size=999>Home").Contains("<"));
            var s = new Session("Kari Nordmann", "porsche", new Wire(), () => 0);
            Assert.AreEqual("Kari-Nordmann", s.Name);
            s.Name = "<>"; Assert.AreEqual("Kari-Nordmann", s.Name, "nothing left: the old one stays");

            var codes = Enumerable.Range(0, 2000).Select(_ => RoomCodes.MakeRoomCode()).ToList();
            Assert.AreEqual(2000, codes.Distinct().Count());
            Assert.IsTrue(codes.All(c => c.Length == 6 && c == RoomCodes.NormaliseCode(c)));
            foreach (int at in new[] { 0, 5 }) Assert.AreEqual(32, codes.Select(c => c[at]).Distinct().Count(), "every character in every place");
        }

        // ---- the door ----

        static (Session host, Wire wire, Func<double> now, Action<double> to) Room()
        {
            double t = 1000;
            var wire = new Wire();
            var host = new Session("HOST", "porsche", wire, () => t) { IsHost = true };
            return (host, wire, () => t, x => { t = x; host.Tick(t); });
        }

        [Test]
        public void NobodyIsInTheRoomBeforeTheHostSaysYes()
        {
            var (host, wire, _, to) = Room();
            host.AcceptGuest("b", "B", "mv6");   // without a ctl channel: never timed out while the test's clock runs
            host.SendRoute(M("{\"kind\":\"free\",\"query\":\"?drive=59.1,6.1\"}"));
            var asked = new List<string>(); var states = new List<string>(); int joins = 0;
            host.Knocked += k => asked.Add(k.Name); host.State += (id, _) => states.Add(id); host.PeerJoin += (id, _) => joins++;
            host.KnockOn("a", "REV 17", "volvo240", ctl: true, player: "p1");
            CollectionAssert.AreEqual(new[] { "REV-17" }, asked);
            CollectionAssert.AreEqual(new[] { "wait" }, wire.Types("a"), "no names, no stage, no weather");
            Assert.AreEqual(2, host.PlayerCount);

            // What it sends is not read or passed on; its heartbeat is answered, or an older build would give up after 5 s.
            host.OnHostData("a", State()); host.OnHostData("a", M("{\"t\":\"result\",\"timeMs\":1000}")); host.OnHostData("a", M("{\"t\":\"route\",\"route\":{\"kind\":\"free\",\"query\":\"?drive=60,7\"}}"));
            host.OnHostData("a", M("{\"t\":\"hb\",\"ts\":5}"));
            Assert.IsEmpty(states); Assert.IsEmpty(host.Results); Assert.IsFalse(wire.Types("b").Contains("s"));
            Assert.AreEqual(5, wire.Last("a", "hbr").Num("ts"));
            to(20000); Assert.AreEqual(1, host.Knocks.Count);

            host.LetIn("a");
            Assert.IsEmpty(host.Knocks); Assert.AreEqual(1, joins);
            CollectionAssert.IsSubsetOf(new[] { "hello", "route" }, wire.Types("a"));
            Assert.IsTrue(wire.Types("b").Contains("join"));
            host.OnHostData("a", State());
            CollectionAssert.AreEqual(new[] { "a" }, states); Assert.IsTrue(wire.Types("b").Contains("s"));
        }

        [Test]
        public void NoLockedFullAndNoAnswerCloseTheLineAfterTheReason()
        {
            var (host, wire, now, to) = Room();
            void Refused(string id, string why) { Assert.AreEqual(why, wire.Last(id, "no")?.Str("why"), id); Assert.IsFalse(host.Peers.ContainsKey(id)); to(now() + 600); CollectionAssert.Contains(wire.Closed, id); }
            int asked = 0; host.Knocked += _ => asked++;

            host.KnockOn("a", "A", "mv6", true, "p1"); host.Refuse("a"); Refused("a", "refused");
            host.KnockOn("a2", "A", "mv6", true, "p1"); Refused("a2", "refused"); Assert.AreEqual(1, asked, "not asked again at once");
            to(now() + Session.AskAgainMs); host.KnockOn("a3", "A", "mv6", true, "p1"); Assert.AreEqual(2, asked, "a minute later it may ask");
            host.KnockOn("a4", "A", "mv6", true, "p1"); Assert.AreEqual(1, host.Knocks.Count, "one question per browser");
            to(now() + Session.KnockMs + 1); Refused("a4", "no-answer");

            host.Locked = true; host.KnockOn("b", "B", "mv6"); Refused("b", "locked"); host.Locked = false;
            for (int i = 0; i < Session.MaxPlayers - 1; i++) { host.KnockOn("g" + i, "G" + i, "mv6"); host.LetIn("g" + i); }
            Assert.AreEqual(Session.MaxPlayers, host.PlayerCount);
            host.KnockOn("c", "C", "mv6"); Refused("c", "full");
        }

        [Test]
        public void ALostLineComesStraightBackAndARemovedPlayerDoesNot()
        {
            var (host, wire, now, to) = Room();
            host.AcceptGuest("b", "B", "mv6", ctl: true);
            host.KnockOn("a", "A", "mv6", true, "p1"); host.LetIn("a");
            string pass = wire.Last("a", "hello").Str("pass"); int slot = host.Peers["a"].Slot;
            Assert.IsTrue(RoomCodes.IsId(pass)); Assert.GreaterOrEqual(pass.Length, 32);

            host.Locked = true;
            host.KnockOn("a2", "Somebody", "mv6", true, "p1", pass);   // the old line has not even timed out
            Assert.IsFalse(host.Peers.ContainsKey("a")); Assert.AreEqual(slot, host.Peers["a2"].Slot); Assert.AreEqual("A", host.Peers["a2"].Name);
            host.Locked = false;
            host.KnockOn("x", "A", "mv6", true, "p9", "guessed"); Assert.AreEqual(1, host.Knocks.Count, "the name alone does not open the door"); host.Refuse("x");

            host.Remove("a2");
            Assert.IsFalse(host.Peers.ContainsKey("a2")); Assert.AreEqual("removed", wire.Last("a2", "no").Str("why")); Assert.IsTrue(wire.Types("b").Contains("leave"));
            int seen = 0; host.State += (_, __) => seen++;
            host.OnHostData("a2", State()); Assert.AreEqual(0, seen, "deaf at once");
            to(now() + 600); CollectionAssert.Contains(wire.Closed, "a2");
            host.KnockOn("a3", "A", "mv6", true, "p1", pass); host.KnockOn("a4", "Other", "mv6", true, "p1"); host.KnockOn("a5", "A", "mv6");
            foreach (var id in new[] { "a3", "a4", "a5" }) Assert.AreEqual("removed", wire.Last(id, "no")?.Str("why"), id);
            Assert.IsEmpty(host.Knocks);
        }

        [Test]
        public void ThreeWrongMessagesOrAFloodEndTheConnection()
        {
            var (host, wire, now, to) = Room();
            host.AcceptGuest("a", "A", "mv6", ctl: true); host.AcceptGuest("b", "B", "mv6"); host.AcceptGuest("c", "C", "mv6");
            var bad = M("{\"t\":\"s\",\"x\":\"NaN\"}");
            host.OnHostData("a", bad); host.OnHostData("a", null, 70000);
            Assert.IsTrue(host.Peers.ContainsKey("a"), "twice");
            host.OnHostData("a", bad);
            Assert.IsFalse(host.Peers.ContainsKey("a")); Assert.AreEqual("messages", wire.Last("a", "no").Str("why"));

            for (int i = 0; i < 5; i++) { host.OnHostData("b", bad); to(now() + 40000); host.OnHostData("b", M("{\"t\":\"hb\",\"ts\":1}")); host.OnHostData("c", M("{\"t\":\"hb\",\"ts\":1}")); }
            Assert.IsTrue(host.Peers.ContainsKey("b"), "one now and then is forgiven");

            // 20 s of a normal game that arrive at once because the host's page stood still: fine. A thousand a second for five seconds: not.
            for (int i = 1; i <= 20 * 15; i++) host.OnHostData("c", State(i));
            Assert.IsTrue(host.Peers.ContainsKey("c"));
            for (int i = 0; i < 5000 && host.Peers.ContainsKey("c"); i++) { if (i % 10 == 0) to(now() + 10); host.OnHostData("c", State(i)); }
            Assert.IsFalse(host.Peers.ContainsKey("c"));
            Assert.IsTrue(host.Peers.ContainsKey("b"), "the others stay");
        }

        [Test]
        public void OnlyTheHostPicksTheStageWhenItSaysSo()
        {
            var (host, wire, _, _) = Room();
            host.SetHostPicksStage(true);
            host.SendRoute(M("{\"kind\":\"free\",\"query\":\"?drive=59.1,6.1\"}"));
            host.AcceptGuest("a", "A", "mv6", ctl: true);
            Assert.AreEqual(1, wire.Last("a", "hello").Num("hs"));
            int picks = 0; host.Route += (_, __) => picks++;
            var pick = M("{\"t\":\"route\",\"route\":{\"kind\":\"free\",\"query\":\"?drive=70,20\"}}");
            int before = wire.Types("a").Count(t => t == "route");
            host.OnHostData("a", pick);
            Assert.AreEqual(0, picks); Assert.AreEqual(before + 1, wire.Types("a").Count(t => t == "route"), "sent back to the host's stage");
            Assert.AreEqual("?drive=59.1,6.1", wire.Last("a", "route").Obj("route").Str("query"));
            host.SetHostPicksStage(false);
            Assert.AreEqual(0, wire.Last("a", "rules").Num("hs"));
            host.OnHostData("a", pick); Assert.AreEqual(1, picks);
        }

        [Test]
        public void AResultGoesUnderTheSendersOwnName()
        {
            var (host, _, _, _) = Room();
            host.AcceptGuest("a", "A", "mv6"); host.AcceptGuest("b", "B", "mv6");
            foreach (var name in new[] { "B", "HOST" }) { host.OnHostData("a", M("{\"t\":\"result\",\"name\":\"" + name + "\",\"timeMs\":1000}")); CollectionAssert.AreEqual(new[] { "A" }, host.Results.Select(r => r.Name)); }
        }

        [Test]
        public void OneConnectionHasOneRowOnTheBoardWhateverItCallsItself()
        {
            var (host, wire, _, _) = Room();
            host.KnockOn("a", "A", "mv6", true, "p1"); host.LetIn("a"); host.AcceptGuest("b", "B", "mv6");
            void Result(string id, string name, int ms) => host.OnHostData(id, M("{\"t\":\"result\",\"name\":\"" + name + "\",\"timeMs\":" + ms + "}"));
            for (int i = 0; i < 100; i++) Result("a", "N" + i, 1000 + i);
            CollectionAssert.AreEqual(new[] { "N99" }, host.Results.Select(r => r.Name));
            Result("b", "B", 5000); host.SendResult(3000, 0);
            CollectionAssert.AreEqual(new[] { "N99", "HOST", "B" }, host.Results.Select(r => r.Name));

            // Back on a new line with its pass: still the same row. B left; nobody can write over its row by taking its name.
            string pass = wire.Last("a", "hello").Str("pass");
            host.KnockOn("a2", "A", "mv6", true, "p1", pass); host.DropPeer("b");
            Result("a2", "A", 900); Result("a2", "B", 800);
            CollectionAssert.AreEqual(new[] { "A 800", "HOST 3000", "B 5000" }, host.Results.Select(r => r.Name + " " + r.TimeMs));
            host.AcceptGuest("b2", "B", "mv6"); Result("b2", "B", 4000);   // an older build has no pass: let in again under its name, its row is its own
            CollectionAssert.AreEqual(new[] { "A 800", "HOST 3000", "B 4000" }, host.Results.Select(r => r.Name + " " + r.TimeMs));
        }

        [Test]
        public void ReadableOrNotWrongMessagesCountBeforeTheYesToo()
        {
            var (host, wire, now, to) = Room();
            host.KnockOn("a", "A", "mv6", true, "p1");
            for (int i = 0; i < 3; i++) host.OnBridgeEvent(new PeerEvent { Ev = "data", Id = "a", Label = "", Bytes = 9000 });   // what the page could not read comes without the message
            Assert.IsEmpty(host.Knocks); Assert.AreEqual("messages", wire.Last("a", "no")?.Str("why"));
            to(now() + 600); CollectionAssert.Contains(wire.Closed, "a");
        }

        [Test]
        public void WhatAStrangerSentIsNotWrittenToTheLog()
        {
            var go = new UnityEngine.GameObject("test");
            try { go.AddComponent<PeerBridge>().OnPeerEvent("{\"ev\":\"data\",\"msg\":SECRET-TEXT"); }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            StringAssert.DoesNotContain("SECRET", RallyLog.Dump()); StringAssert.Contains("could not be read", RallyLog.Dump());
        }

        [Test]
        public void NobodyCanCallThemselvesTheHost()
        {
            var (host, wire, _, _) = Room();
            host.KnockOn("host", "A", "mv6", true, "p1");
            Assert.IsEmpty(host.Knocks); CollectionAssert.Contains(wire.Closed, "host"); Assert.IsEmpty(wire.Out);
        }

        // ---- the guest ----

        [Test]
        public void AGuestListensToTheHostAndNobodyElse()
        {
            var wire = new Wire(); var guest = new Session("G", "mv6", wire, () => 0);
            guest.SetHostConnection("nrr-ABCDEF", ctl: true);
            string why = null; guest.Refused += w => why = w; int routes = 0; guest.Route += (_, __) => routes++;
            void Data(string id, string json) => guest.OnBridgeEvent(new PeerEvent { Ev = "data", Id = id, Label = "ctl", Msg = M(json) });
            guest.OnBridgeEvent(new PeerEvent { Ev = "conn-open", Id = "other", Label = "" });
            CollectionAssert.Contains(wire.Closed, "other");
            Data("other", "{\"t\":\"hello\",\"slot\":5,\"host\":{\"name\":\"X\"}}"); Data("other", "{\"t\":\"route\",\"route\":{\"kind\":\"free\",\"query\":\"?drive=60,7\"}}"); Data("other", "{\"t\":\"no\",\"why\":\"removed\"}");
            Assert.AreEqual(0, guest.Slot); Assert.AreEqual(0, routes); Assert.IsNull(why); Assert.IsFalse(guest.Closed);
            Data("nrr-ABCDEF", "{\"t\":\"hello\",\"slot\":5}"); Assert.AreEqual(5, guest.Slot);
        }

        [Test]
        public void RoutesAndTopTenGoOutOnlyWhenBothHaveSaidYes()
        {
            var wire = new Wire(); var guest = new Session("G", "mv6", wire, () => 0);
            var mine = RouteShare.Message("me", "G", new[] { new SharedRoute { Name = "Home", Profile = "driving", A = new LatLon(60.1, 10.1), B = new LatLon(60.2, 10.2), LengthM = 12000 } });
            guest.PeerJoin += (_, __) => guest.SendRoutes(mine);
            guest.SetHostConnection("nrr-ABCDEF", ctl: true);
            guest.SendRoutes(mine); guest.OnGuestData(M("{\"t\":\"wait\"}")); guest.SendRoutes(mine); guest.SendTopTen(M("{\"t\":\"top10\",\"key\":\"k\"}"));
            Assert.IsEmpty(wire.Out, "nothing about us while the host has not answered, not even queued");
            guest.OnGuestData(M("{\"t\":\"hello\",\"slot\":1}"));
            Assert.AreEqual(1, wire.Types("nrr-ABCDEF").Count(t => t == "routes"));
            guest.DropPeer("host"); wire.Out.Clear(); guest.SetHostConnection("nrr-ABCDEF", ctl: true); guest.SendRoutes(mine);
            Assert.IsEmpty(wire.Out, "a new line: the host says hello again first");
        }

        [Test]
        public void AGuestWaitsAtTheDoorComesInOrHearsWhyNot()
        {
            double now = 1000;
            Session Guest(Wire w) { var g = new Session("G", "mv6", w, () => now); typeof(Session).GetProperty("Code").SetValue(g, "ABCDEF"); g.SetHostConnection("nrr-ABCDEF", ctl: true); return g; }
            var wire = new Wire(); var guest = Guest(wire);
            Assert.AreEqual(RoomState.Guest, TeamStatus.StateOf(guest), "an older host lets everybody in at once");
            guest.OnGuestData(M("{\"t\":\"wait\"}"));
            Assert.AreEqual(RoomState.Joining, TeamStatus.StateOf(guest)); StringAssert.Contains("WAITING FOR THE HOST", TeamStatus.Heading(guest));
            Assert.IsFalse(guest.SendState(new StatePacket(), 5000), "nothing about us before we are in");
            guest.OnGuestData(M("{\"t\":\"hello\",\"slot\":1,\"host\":{\"name\":\"H\"},\"pass\":\"p\",\"hs\":1}"));
            Assert.AreEqual(RoomState.Guest, TeamStatus.StateOf(guest)); Assert.IsTrue(guest.HostPicksStage);
            wire.Out.Clear(); guest.SendRoute(M("{\"kind\":\"free\"}")); Assert.IsEmpty(wire.Out, "only the host picks");
            guest.OnGuestData(M("{\"t\":\"rules\",\"hs\":0}")); guest.SendRoute(M("{\"kind\":\"free\"}")); Assert.IsNotEmpty(wire.Out);

            string why = null; guest.Refused += w => why = w;
            guest.OnGuestData(M("{\"t\":\"no\",\"why\":\"removed\"}"));
            Assert.AreEqual("removed", why); Assert.IsTrue(guest.Closed); Assert.AreEqual(RoomState.Out, TeamStatus.StateOf(guest));
            guest.Tick(1e7);   // no reconnecting to a room that does not want us
            foreach (var w in new[] { "refused", "no-answer", "locked", "full", "removed", "messages", "whatever" }) StringAssert.EndsWith(".", TeamStatus.WhyNot(w));

            // A start time that cannot be meant starts now, and so does one before the host's clock is known.
            guest = Guest(new Wire()); double at = 0; guest.Go += x => at = x;
            guest.OnGuestData(M("{\"t\":\"go\",\"atMs\":900000000}")); Assert.AreEqual(now, at);
            guest.OnGuestData(M("{\"t\":\"hbr\",\"ts\":1000,\"at\":5000}"));
            guest.OnGuestData(M("{\"t\":\"go\",\"atMs\":8000}")); Assert.AreEqual(4000, at, 1e-6);
            guest.OnGuestData(M("{\"t\":\"go\",\"atMs\":900000000}")); Assert.AreEqual(now, at);
        }

        [Test]
        public void TheMapAndRoomScriptsComeWithThePageAndAnyFromElsewhereNeedsAHash()
        {
            string html = File.ReadAllText("Assets/WebGLTemplates/Rally/index.html");
            var tags = Regex.Matches(html, "<(script|link)[^>]*(src|href)=\"https?://[^>]*>").Cast<Match>().Select(m => m.Value).Where(t => t.StartsWith("<script") || t.Contains("stylesheet")).ToList();
            foreach (var f in new[] { "lib/leaflet.min.css", "lib/leaflet.min.js", "lib/peerjs.min.js" })
            {
                StringAssert.Contains("\"" + f + "\"", html, "a home network without internet has them too");
                Assert.IsTrue(File.Exists("Assets/WebGLTemplates/Rally/" + f), f);
            }
            foreach (var t in tags) StringAssert.IsMatch("integrity=\"sha(384|512)-[A-Za-z0-9+/=]{64,}\"", t);
        }
    }
}
