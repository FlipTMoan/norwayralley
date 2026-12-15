using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Net;

namespace Rally.Tests.Net
{
    /// <summary>MY ROUTES shared in a room (tasks/plan_20261215_route_sync.md): codec, bounds, dedupe, relay through the host.</summary>
    public class RouteShareTests
    {
        static SharedRoute R(string name, double latA, double lonA, double latB, double lonB, string profile = "driving", double km = 12) =>
            new SharedRoute { Name = name, Profile = profile, A = new LatLon(latA, lonA), B = new LatLon(latB, lonB), LengthM = km * 1000 };

        static readonly SharedRoute Geilo = R("Lillehammer → Geilo", 61.11500, 10.46600, 60.53400, 8.20600, km: 210);
        static readonly SharedRoute Trollstigen = R("Åndalsnes → Valldal", 62.56700, 7.68700, 62.29900, 7.26300, km: 60);

        [Test]
        public void MessageRoundTripsNamesProfileAndEnds()
        {
            var msg = RouteShare.Message("p1", "Kari", new[] { Geilo, Trollstigen });
            Assert.AreEqual("routes", msg.Str("t"));
            var read = RouteShare.Read(Json.ParseObject(Json.Stringify(msg))).Value;
            Assert.AreEqual("p1", read.Id); Assert.AreEqual("Kari", read.From); Assert.AreEqual(0, read.Dropped);
            Assert.AreEqual(2, read.Routes.Count);
            Assert.AreEqual(Geilo.Key, read.Routes[0].Key);
            Assert.AreEqual("Lillehammer → Geilo", read.Routes[0].Name);
            Assert.AreEqual("Kari", read.Routes[0].Friend);
            Assert.AreEqual(210000, read.Routes[0].LengthM, 1);
            CollectionAssert.AreEquivalent(new[] { "t", "id", "from", "routes" }, msg.Keys, "nothing but the sender and the routes");
        }

        [Test]
        public void BadRoutesAreDroppedAndCountsCapped()
        {
            var bad = new List<object>
            {
                new Dictionary<string, object> { { "name", "Paris" }, { "profile", "driving" }, { "a", new List<object> { 48.85, 2.35 } }, { "b", new List<object> { 61.1, 10.4 } } },
                new Dictionary<string, object> { { "name", "Odd" }, { "profile", "rocket" }, { "a", new List<object> { 61.1, 10.4 } }, { "b", new List<object> { 61.2, 10.5 } } },
                new Dictionary<string, object> { { "name", "" }, { "profile", "driving" }, { "a", new List<object> { 61.1, 10.4 } }, { "b", new List<object> { 61.2, 10.5 } } },
                new Dictionary<string, object> { { "name", "Same" }, { "profile", "driving" }, { "a", new List<object> { 61.1, 10.4 } }, { "b", new List<object> { 61.1, 10.4 } } },
                new Dictionary<string, object> { { "name", "Far" }, { "profile", "driving" }, { "a", new List<object> { 61.1, 10.4 } }, { "b", new List<object> { 61.2, 10.5 } }, { "km", 99999.0 } },
                new Dictionary<string, object> { { "name", "Half" }, { "a", new List<object> { 61.1 } }, { "b", new List<object> { 61.2, 10.5 } } },
                "junk",
                new Dictionary<string, object> { { "name", new string('x', 500) + "\n" }, { "profile", "foot" }, { "a", new List<object> { 61.1, 10.4 } }, { "b", new List<object> { 61.2, 10.5 } } },
            };
            var read = RouteShare.Read(new Dictionary<string, object> { { "t", "routes" }, { "id", "p" }, { "from", "  Ola\u0007 the very long name here " }, { "routes", bad } }).Value;
            Assert.AreEqual(1, read.Routes.Count, "only the long-named foot route is good");
            Assert.AreEqual(RouteShare.MaxName, read.Routes[0].Name.Length);
            Assert.AreEqual(7, read.Dropped);
            Assert.LessOrEqual(read.From.Length, TopTen.MaxName);
            Assert.IsNull(RouteShare.Read(new Dictionary<string, object> { { "t", "routes" } }), "no sender id");
            Assert.IsNull(RouteShare.Read(new Dictionary<string, object> { { "id", new string('i', 41) } }));

            var many = Enumerable.Range(0, 80).Select(i => R("R" + i, 60 + i * 0.01, 10, 60.5, 10.5)).ToList();
            Assert.AreEqual(RouteShare.MaxRoutes, ((List<object>)RouteShare.Message("p", "P", many)["routes"]).Count, "sent: at most 50");
            var flood = new Dictionary<string, object> { { "id", "p" }, { "routes", many.Select(r => (object)new Dictionary<string, object>
                { { "name", r.Name }, { "profile", "driving" }, { "a", new List<object> { r.A.Lat, r.A.Lon } }, { "b", new List<object> { r.B.Lat, r.B.Lon } } }).ToList() } };
            var fr = RouteShare.Read(flood).Value;
            Assert.AreEqual(RouteShare.MaxRoutes, fr.Routes.Count, "read: at most 50");
            Assert.AreEqual(30, fr.Dropped);
        }

        [Test]
        public void FriendRoutesShowEachRouteOnceAndNeverOurOwn()
        {
            var f = new FriendRoutes();
            var reversed = R("Geilo → Lillehammer", Geilo.B.Lat, Geilo.B.Lon, Geilo.A.Lat, Geilo.A.Lon);
            var bike = R("Lillehammer → Geilo", Geilo.A.Lat, Geilo.A.Lon, Geilo.B.Lat, Geilo.B.Lon, "cycling");
            Assert.IsTrue(f.Set("a", new List<SharedRoute> { Geilo, Trollstigen }));
            Assert.IsTrue(f.Set("b", new List<SharedRoute> { reversed, bike }));
            Assert.IsFalse(f.Set("b", new List<SharedRoute> { reversed, bike }), "the same list again changes nothing");
            var rows = f.Rows(null);
            CollectionAssert.AreEqual(new[] { Geilo.Key, Trollstigen.Key, bike.Key }, rows.Select(r => r.Key).ToArray(), "the same ends either way show once; another profile is another route");
            rows = f.Rows(r => r.Key == Trollstigen.Key);
            CollectionAssert.AreEqual(new[] { Geilo.Key, bike.Key }, rows.Select(r => r.Key).ToArray(), "a route in MY ROUTES is not shown again");
            f.Set("a", new List<SharedRoute> { Trollstigen });
            Assert.AreEqual(reversed.Key, f.Rows(null)[1].Key, "a friend's resend replaces their list (a deleted route goes)");
            for (int i = 0; i < 20; i++) f.Set("x" + i, new List<SharedRoute>());
            Assert.AreEqual(RouteShare.MaxFriends, f.FriendCount);
        }

        [Test]
        public void TwoGuestsSeeEachOthersRoutesThroughTheHost()
        {
            var wire = new List<(string to, Dictionary<string, object> m)>();
            var host = new Session("HOST", "porsche", new Wire(wire), () => 0) { IsHost = true };
            host.AcceptGuest("g", "G", "porsche");
            host.AcceptGuest("h", "H", "porsche");
            var hostSeen = new FriendRoutes();
            host.RoutesReceived += m => { var x = RouteShare.Read(m).Value; hostSeen.Set(x.Id, x.Routes); };
            host.OnHostData("g", Json.ParseObject(Json.Stringify(RouteShare.Message("pg", "G", new[] { Geilo }))));
            var toH = wire.Where(w => w.to == "h" && w.m.Str("t") == "routes").Select(w => w.m).ToList();
            Assert.AreEqual(1, toH.Count, "the host passes a guest's routes on");
            Assert.IsFalse(wire.Any(w => w.to == "g" && w.m.Str("t") == "routes"), "not back to the sender");
            Assert.AreEqual(Geilo.Key, hostSeen.Rows(null).Single().Key, "the host sees them too");

            var guestH = new Session("H", "porsche", new Wire(new List<(string, Dictionary<string, object>)>()), () => 0);
            var hSeen = new FriendRoutes();
            guestH.RoutesReceived += m => { var x = RouteShare.Read(m).Value; hSeen.Set(x.Id, x.Routes); };
            guestH.OnGuestData(Json.ParseObject(Json.Stringify(toH[0])));
            Assert.AreEqual("Lillehammer → Geilo", hSeen.Rows(null).Single().Name);
            Assert.AreEqual("G", hSeen.Rows(null).Single().Friend);

            host.SendRoutes(RouteShare.Message("phost", "HOST", new[] { Trollstigen }));
            Assert.AreEqual(2, wire.Count(w => w.m.Str("t") == "routes" && w.m.Str("id") == "phost"), "the host's own routes go to both guests");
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
