using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Core
{
    /// <summary>The route top 10 (tasks/plan_20261213_route_top10.md): key, best per driver, merge, learner rule, save and room message.</summary>
    public class TopTenTests
    {
        static TopTenEntry E(string id, double ms, double date = 1, string name = null, bool learner = false) =>
            new TopTenEntry { Name = name ?? id.ToUpperInvariant(), Player = id, TimeMs = ms, Date = date, Car = "Volvo 240 Turbo", Tyres = "summer", Version = "t", Learner = learner };

        [Test]
        public void AFriendsListWithADateThatIsNoneOrTagsInItCannotBreakThePanel()
        {
            string Entry(string date, string car) => "{\"name\":\"Kari\",\"id\":\"p\",\"ms\":60000,\"car\":\"" + car + "\",\"date\":" + date + "}";
            foreach (var date in new[] { "\"NaN\"", "1e300", "-9e15", "\"Infinity\"" })
            {
                var e = Rally.Net.TopTenCodec.Read(Rally.Geo.Json.ParseObject("{\"t\":\"top10\",\"key\":\"k\",\"entries\":[" + Entry(date, "porsche") + "]}")).Value.Entries;
                Assert.IsFalse(e.Exists(x => TopTen.Valid(x)), date);
            }
            var ok = Rally.Net.TopTenCodec.Read(Rally.Geo.Json.ParseObject("{\"t\":\"top10\",\"key\":\"k\",\"name\":\"<b>Rv7\",\"entries\":[" + Entry("1766500000000", "<size=900>" + new string('x', 500)) + "]}")).Value;
            Assert.IsTrue(TopTen.Valid(ok.Entries[0])); Assert.LessOrEqual(ok.Entries[0].Car.Length, 40); StringAssert.DoesNotContain("<", ok.Entries[0].Car + ok.Name);
        }

        [Test]
        public void RouteKeyIsStableAndTheWayDrivenCounts()
        {
            string k = TopTen.RouteKey("driving", 61.115, 10.466, 60.795, 10.691);
            StringAssert.StartsWith("r1:", k);
            Assert.AreEqual(k, TopTen.RouteKey("driving", 61.1150000004, 10.466, 60.795, 10.691), "the same route from a link, CHOOSE ROUTE or MY ROUTES (5 decimals)");
            Assert.AreNotEqual(k, TopTen.RouteKey("driving", 60.795, 10.691, 61.115, 10.466), "reversed is another route");
            Assert.AreNotEqual(k, TopTen.RouteKey("demo", 61.115, 10.466, 60.795, 10.691));
        }

        [Test]
        public void OneBestRunPerDriverTenDriversAtMost()
        {
            var r = new TopTenRoute();
            Assert.AreEqual(0, TopTen.Add(r, E("a", 90000)));
            Assert.AreEqual(-1, TopTen.Add(r, E("a", 95000, 2)), "a slower run changes nothing");
            Assert.AreEqual(0, TopTen.Add(r, E("a", 80000, 3, "RENAMED")), "a better run replaces the entry, a renamed player keeps one");
            Assert.AreEqual(1, r.Entries.Count); Assert.AreEqual("RENAMED", r.Entries[0].Name);
            Assert.AreEqual(1, TopTen.Add(r, E("b", 85000, 4, "RENAMED")), "two players with one name stay two");
            for (int i = 0; i < 9; i++) TopTen.Add(r, E("p" + i, 100000 + i * 1000, 5));
            Assert.AreEqual(10, r.Entries.Count);
            Assert.AreEqual("p7", r.Entries[9].Player, "the eleventh driver falls off");
            Assert.AreEqual(-1, TopTen.Add(r, E("slow", 200000)));
            Assert.AreEqual(2, TopTen.Add(r, E("tie", 100000, 0)), "a tie goes to the earlier run");
        }

        [Test]
        public void MergeIsCommutativeIdempotentAndDropsBadEntries()
        {
            var a = new List<TopTenEntry> { E("a", 90000), E("b", 70000), E("c", 95000, 1) };
            var b = new List<TopTenEntry> { E("a", 85000), E("d", 60000), E("c", 95000, 1), E("x", -5), E("y", 1000, 1, "bad\nname"), E("z", 30000, 1, "SEVENTEEN-LETTERS") };
            var ab = TopTen.Merge(a, b, routeM: 5000);
            var ba = TopTen.Merge(b, a, routeM: 5000);
            CollectionAssert.AreEqual(ab.Select(e => e.Player + e.TimeMs), ba.Select(e => e.Player + e.TimeMs));
            CollectionAssert.AreEqual(new[] { "d", "b", "a", "c" }, ab.Select(e => e.Player).ToArray());
            Assert.AreEqual(85000, ab[2].TimeMs, "each player's best");
            CollectionAssert.AreEqual(ab.Select(e => e.Player + e.TimeMs), TopTen.Merge(ab, ab, 5000).Select(e => e.Player + e.TimeMs), "idempotent");
            Assert.IsFalse(TopTen.Valid(E("fast", 40000), 5000), "faster than 400 km/h over 5 km");
            var many = Enumerable.Range(0, 15).Select(i => E("m" + i, 100000 + i)).ToList();
            Assert.AreEqual(10, TopTen.Merge(many, null).Count);
        }

        [Test]
        public void LearnerRunIsOwnBestOnlyAndNeverReplacesTheNormalBest()
        {
            var r = new TopTenRoute();
            Assert.AreEqual(0, TopTen.Add(r, E("me", 70000, 1, learner: true)));
            Assert.AreEqual(-1, TopTen.Add(r, E("me", 75000, 2, learner: true)), "only the best learner run is kept");
            Assert.AreEqual(0, r.Entries.Count, "a learner run takes none of the ten places");
            var rows = TopTen.Rows(r, "me");
            Assert.AreEqual(1, rows.Count); Assert.IsTrue(rows[0].Entry.Learner); Assert.AreEqual(0, rows[0].Place);

            TopTen.Add(r, E("other", 72000));
            TopTen.Add(r, E("me", 80000, 3));
            Assert.AreEqual(80000, r.Entries.Single(e => e.Player == "me").TimeMs, "the normal best stays");
            rows = TopTen.Rows(r, "me");
            CollectionAssert.AreEqual(new[] { "L70000", "172000", "280000" }, rows.Select(x => (x.Place == 0 ? "L" : x.Place.ToString()) + x.Entry.TimeMs).ToArray(), "L shown by time while it beats the normal run");

            TopTen.Add(r, E("me", 65000, 4));
            rows = TopTen.Rows(r, "me");
            Assert.IsFalse(rows.Any(x => x.Entry.Learner), "hidden once the normal run is faster");
            Assert.IsFalse(TopTen.Rows(new TopTenRoute { Learner = E("me", 1000, learner: true) }, "someone else").Any(), "only the player's own L");
            Assert.IsFalse(TopTen.Merge(new[] { E("me", 50000, learner: true) }, null).Any(), "merge takes no learner runs");
        }

        [Test]
        public void SaveRoundTripVersionAndRoomMessageCarryNoLearnerRuns()
        {
            var store = new TopTenStore();
            var r = store.Get("r1:abc", "Lillehammer → Gjøvik");
            TopTen.Add(r, E("a", 90000)); TopTen.Add(r, E("me", 60000, learner: true));
            var back = TopTenCodec.Load(TopTenCodec.Save(store));
            Assert.AreEqual("Lillehammer → Gjøvik", back.Routes["r1:abc"].Name);
            Assert.AreEqual(90000, back.Routes["r1:abc"].Entries[0].TimeMs);
            Assert.AreEqual(60000, back.Routes["r1:abc"].Learner.Value.TimeMs);
            Assert.IsTrue(back.Routes["r1:abc"].Learner.Value.Learner);

            var future = TopTenCodec.Load("{\"v\":2,\"routes\":{}}");
            Assert.IsTrue(future.ReadOnly, "a newer save is kept untouched");
            Assert.AreEqual(0, TopTenCodec.Load("not json").Routes.Count);

            var msg = Json.ParseObject(Json.Stringify(TopTenCodec.Message("r1:abc", r)));
            Assert.AreEqual("top10", msg.Str("t"));
            StringAssert.DoesNotContain("60000", Json.Stringify(msg), "learner runs stay on this device");
            var read = TopTenCodec.Read(msg).Value;
            Assert.AreEqual("r1:abc", read.Key); Assert.AreEqual(1, read.Entries.Count); Assert.IsFalse(read.Entries[0].Learner);
            msg["entries"] = Enumerable.Range(0, 30).Select(i => (object)new Dictionary<string, object> { { "name", "N" }, { "id", "i" + i }, { "ms", 1000.0 + i } }).ToList();
            msg["learner"] = true;
            Assert.AreEqual(10, TopTenCodec.Read(msg).Value.Entries.Count, "at most ten per message");
        }

        [Test]
        public void TwoFriendsInARoomEndWithTheSameMergedList()
        {
            var hostWire = new List<(string to, Dictionary<string, object> m)>();
            var host = new Session("HOST", "porsche", new Wire(hostWire), () => 0) { IsHost = true };
            host.AcceptGuest("g", "G", "porsche");
            host.AcceptGuest("h", "H", "porsche");
            var hostList = new TopTenRoute { Name = "R" }; TopTen.Add(hostList, E("host", 90000));
            var guestList = new TopTenRoute { Name = "R" }; TopTen.Add(guestList, E("guest", 80000));
            host.TopTenReceived += m => { var x = TopTenCodec.Read(m).Value; var mg = TopTen.Merge(hostList.Entries, x.Entries); hostList.Entries.Clear(); hostList.Entries.AddRange(mg); };
            host.OnHostData("g", TopTenCodec.Message("r1:k", guestList));
            Assert.IsTrue(hostWire.Any(w => w.to == "h" && w.m.Str("t") == "top10"), "the host passes a guest's list on");
            Assert.IsFalse(hostWire.Any(w => w.to == "g" && w.m.Str("t") == "top10"), "not back to the sender");
            host.SendTopTen(TopTenCodec.Message("r1:k", hostList));
            var toGuest = hostWire.Last(w => w.to == "g" && w.m.Str("t") == "top10").m;
            var g = TopTen.Merge(guestList.Entries, TopTenCodec.Read(toGuest).Value.Entries);
            CollectionAssert.AreEqual(hostList.Entries.Select(e => e.Player), g.Select(e => e.Player));
            CollectionAssert.AreEqual(new[] { "guest", "host" }, g.Select(e => e.Player).ToArray());
        }

        sealed class Wire : IPeerTransport
        {
            readonly List<(string, Dictionary<string, object>)> log;
            public Wire(List<(string, Dictionary<string, object>)> l) { log = l; }
            public bool Send(string id, Dictionary<string, object> msg, string label) { log.Add((id, new Dictionary<string, object>(msg))); return true; }
            public bool IsOpen(string id, string label) => true;
            public void Disconnect(string id) { }
            public void Close() { }
        }
    }
}
