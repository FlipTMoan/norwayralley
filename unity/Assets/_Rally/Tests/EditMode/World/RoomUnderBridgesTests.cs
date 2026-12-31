using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Room for a car under a bridge (<see cref="DeckShadows.AsBefore"/>; owner's release of 2026-12-27). Fixtures (Fixtures/RoomUnder, from the map data rel11 of 2026-12-26, nothing downloaded): the roads within 350 m of a crossing and the
    /// ground the game has there every 20 m, made by unity/Tools/roadscan/Fix.cs.
    /// </summary>
    public class RoomUnderBridgesTests
    {
        static string Folder([System.Runtime.CompilerServices.CallerFilePath] string here = "") => Path.Combine(Path.GetDirectoryName(here), "Fixtures/RoomUnder/");

        static List<RoadLaws.Fault> Faults(string name)
        {
            var o = (Dictionary<string, object>)Json.Parse(File.ReadAllText(Folder() + name + ".json")); var data = new RoadGraphData();
            foreach (var x in o.Arr("ways"))
            {
                var d = (Dictionary<string, object>)x; var w = new RoadWay { Id = d.Long("id") }; foreach (var kv in d.Obj("tags")) w.Tags[kv.Key] = (string)kv.Value;
                foreach (var p in d.Arr("nodes")) { var xy = (List<object>)p; w.Nodes.Add(new Utm33((double)xy[0], (double)xy[1])); } data.Ways.Add(w);
            }
            double e0 = (double)o["e0"], n0 = (double)o["n0"], step = (double)o["step"]; int side = (int)(double)o["side"]; var h = o.Arr("dm").Select(v => (float)((double)v / 10)).ToArray();
            float Ground(Utm33 p)
            {
                double x = math.clamp((p.E - e0) / step, 0, side - 1.001), y = math.clamp((p.N - n0) / step, 0, side - 1.001); int i = (int)x, j = (int)y; float u = (float)(x - i), v = (float)(y - j);
                return math.lerp(math.lerp(h[j * side + i], h[j * side + i + 1], u), math.lerp(h[(j + 1) * side + i], h[(j + 1) * side + i + 1], u), v);
            }
            RoadNetwork net = null; var mid = new double2(e0 + side * step / 2, n0 + side * step / 2);
            for (var steps = RoadNetwork.BuildSteps(RegionKey.Of(mid), data, Ground, new WaterProbe(null, Ground).Wet, n => net = n, 1e9); steps.MoveNext();) { }
            return RoadLaws.Check(net.Pieces, p => Ground(new Utm33(p.x, p.y)));
        }

        /// <summary>The least room (m) under a bridge way over a road way; 4.7 where the law finds nothing wrong.</summary>
        static double Room(List<RoadLaws.Fault> faults, long deck, long under) => faults.Where(f => f.Law == RoadLaws.Law.Clearance && f.Way == deck && f.Other == under).Select(f => f.Value).DefaultIfEmpty(4.7).Min();

        [TestCase("hannevik", 75361241, 172413660, 3.5, TestName = "Vesterveien over Hannevik platå (58.13707, 7.96177)")]
        [TestCase("bendiksklev", 254465339, 652137490, 4.3, TestName = "Kastellveien over Bendiksklev (58.46272, 8.76825)")]
        [TestCase("sinsen", 102200835, 108652780, 1.3, TestName = "Trondheimsveien over the slip road at Sinsenkrysset (59.93777, 10.78514)")]
        public void ACarHasTheRoomItHadBefore(string place, long deck, long under, double least)
            => Assert.GreaterOrEqual(Room(Faults(place), deck, under), least, "m under the slab: the lower road has to go down (RoadNetwork.DigUnder)");

        /// <summary>The trunk road over Hannevik platå runs on without the drop at the bridge's end that it had until then: 2.8 m in one 5 m piece, 58 %. It is 10 % steep on the bridge from the terrain; surveyed it is level.</summary>
        [Test]
        public void Vesterveien_HasNoDropAtTheBridgesEnd()
        {
            var faults = Faults("hannevik").Where(f => f.Way == 75361241 || f.Way == 75361243).ToList();
            Assert.IsEmpty(faults.Where(f => f.Law == RoadLaws.Law.Break || f.Law == RoadLaws.Law.Step).Select(f => f.Law + " " + f.Value.ToString("0.00")));
            Assert.Less(faults.Where(f => f.Law == RoadLaws.Law.Slope).Select(f => f.Value).DefaultIfEmpty(0).Max(), 0.12);
        }

        /// <summary>
        /// Ring 3 at Sognsveien (59.94733, 10.72237; 31 December 2026): the last 3 m of the bridge are a way of their own whose far end was put on the ground, 3 m lower, and the road that goes on took that slope over: it swung down to 33 m under
        /// the ground, the other carriageway half way after it. The short piece falls no more than the law allows, and a road takes no slope over that is steeper.
        /// </summary>
        [Test]
        public void ARoadBeyondAShortSteepDeckStaysByTheGround([Values(true, false)] bool raised)
        {
            RoadWay Way(long id, string kind, bool bridge, params double[] xy)
            {
                var w = new RoadWay { Id = id }; w.Tags["highway"] = kind; if (bridge) { w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; }
                for (int i = 0; i < xy.Length; i += 2) w.Nodes.Add(new Utm33(xy[i], xy[i + 1])); return w;
            }
            // The road runs east; its bridge over a road at the ground splits in the main road and a slip road 3 m before its end.
            var data = new RoadGraphData();
            data.Ways.Add(Way(1, "trunk", false, 1000, 500, 1100, 500, 1200, 500)); data.Ways.Add(Way(2, "trunk", true, 1200, 500, 1240, 500)); data.Ways.Add(Way(3, "trunk", true, 1240, 500, 1243, 500)); data.Ways.Add(Way(4, "trunk", false, 1243, 500, 1350, 500, 1500, 500));
            data.Ways.Add(Way(5, "trunk_link", true, 1240, 500, 1242.7, 498.7)); data.Ways.Add(Way(6, "trunk_link", false, 1242.7, 498.7, 1300, 470, 1400, 430)); data.Ways.Add(Way(7, "secondary", false, 1220, 400, 1220, 500.5, 1220, 600));
            float Ground(Utm33 p) => 100f; bool r0 = RoadNetwork.SteepEndsRaised; RoadNetwork.SteepEndsRaised = raised;
            try
            {
                RoadNetwork net = null; for (var steps = RoadNetwork.BuildSteps(RegionKey.Of(new double2(1240, 500)), data, Ground, _ => false, x => net = x, 1e9); steps.MoveNext();) { }
                double Lowest(long way) => net.Pieces.Where(p => p.Way == way).Min(p => p.Heights.Min());
                Assert.Greater(net.Pieces.First(p => p.Way == 2).Heights.Max(), 104, "the bridge stands over the road below (else this shows nothing)");
                Assert.Greater(Lowest(4), 97, "the main road beyond"); Assert.Greater(Lowest(6), 97, "the slip road");
                if (!raised) return; var end = net.Pieces.First(p => p.Way == 3); Assert.Less(math.abs(end.Heights[end.Heights.Length - 1] - end.Heights[0]) / 3, 0.11, "the short piece itself");
            }
            finally { RoadNetwork.SteepEndsRaised = r0; }
        }

        /// <summary>Schweigaards gate (59.91196, 10.75609; 31 December 2026): a ramp of 34 m from a bridge at 8.35 m over ground at 4.4 ended at 6.6, and the crossing beyond lay 1.7 m too high (NVDB 3.56 m, was 5.26).</summary>
        [Test]
        public void ALongSteepDeckComesDownItself()
        {
            Assert.Less(RoadNetwork.DeckEndY(8.35, 4.4, 34, 0.10), 5.4); Assert.Greater(RoadNetwork.DeckEndY(8.35, 4.4, 34, 0.10), 8.35 - 3.4);
            Assert.AreEqual(8.35 - 0.05 * 5, RoadNetwork.DeckEndY(8.35, 4.4, 5, 0.10), 1e-6, "a short one half the law: the road beyond comes down");
            Assert.IsNaN(RoadNetwork.DeckEndY(8.35, 5.5, 34, 0.10), "within the law: on the ground");
        }

        /// <summary>Sauda (59.61305, 6.77246; 31 December 2026): the ground at a bridge's end lies in the gorge, 14 m lower than the other end (here 19 m); the bridge fell to it at 20 % and the road beyond climbed out at 13 %. It ends as high as the road beyond needs.</summary>
        [Test]
        public void ABridgesEndInTheGorgeLiesAsHighAsTheRoadBeyondNeeds()
        {
            RoadWay Way(long id, bool bridge, double a, double b) { var w = new RoadWay { Id = id }; w.Tags["highway"] = "primary"; if (bridge) { w.Tags["bridge"] = "yes"; w.Tags["layer"] = "1"; } for (double e = a; e < b - 1; e += 10) w.Nodes.Add(new Utm33(e, 500)); w.Nodes.Add(new Utm33(b, 500)); return w; }
            var data = new RoadGraphData(); data.Ways.Add(Way(1, false, 1000, 1200)); data.Ways.Add(Way(2, true, 1200, 1270)); data.Ways.Add(Way(3, false, 1270, 1500));
            float Ground(Utm33 p) => (float)(p.E <= 1200 ? 113 : p.E < 1262 ? 60 : p.E < 1275 ? 94 : math.min(108, 94 + (p.E - 1275) * 0.2));
            (double end, double kink) Of(bool on)
            {
                bool was = RoadNetwork.SagsRaised; RoadNetwork.SagsRaised = on;
                try
                {
                    RoadNetwork net = null; for (var steps = RoadNetwork.BuildSteps(RegionKey.Of(new double2(1270, 500)), data, Ground, _ => false, x => net = x, 1e9); steps.MoveNext();) { }
                    var deck = net.Pieces.First(p => p.Way == 2); var road = net.Pieces.First(p => p.Way == 3); int n = deck.Heights.Length;
                    double At(double e) { int i = 0; while (i + 2 < road.Points.Count && road.Points[i + 1].x < e) i++; return math.lerp(road.Heights[i], road.Heights[i + 1], (e - road.Points[i].x) / (road.Points[i + 1].x - road.Points[i].x)); }
                    return (deck.Heights[n - 1], (At(1290) - At(1270)) / 20 - (deck.Heights[n - 1] - deck.Heights[0]) / 70);
                }
                finally { RoadNetwork.SagsRaised = was; }
            }
            var before = Of(false); var now = Of(true); Assert.Greater(before.kink, 0.15, "the kink was there (else this shows nothing)"); Assert.Greater(now.end, before.end + 2); Assert.Less(now.kink, 0.11);
        }

        /// <summary>The listed bridges with where they are (EPSG:25833): a map bake that gives one another way id, or takes its bridge tag away, must be seen.</summary>
        static readonly (long id, double e, double n)[] Listed =
        {
            (8367461, 255574, 6649398),
            (40486889, 263221, 6631301),
            (150888055, 255555, 6649399)
        };

        [Test]
        public void TheListAndItsPlaces_AreTheSame() => CollectionAssert.AreEquivalent(DeckShadows.AsBefore, Listed.Select(l => l.id));

        [Test]
        public void EveryListedBridge_IsStillInTheMapData_AndABridge()
        {
            var dir = Environment.GetEnvironmentVariable(BundleSource.EnvVar); if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) Assert.Ignore("no map data (" + BundleSource.EnvVar + ")");
            var osm = new OverpassSource(null, null) { Bundle = BundleSource.InDirectory(dir) }; var gone = new List<string>();
            foreach (var (id, e, n) in Listed)
            {
                var t = osm.FetchRoads(new Bounds25833(e - 60, n - 60, e + 60, n + 60), default); while (!t.IsCompleted) { WorkBudget.Reset(); System.Threading.Thread.Sleep(1); }
                var w = t.Result?.Ways.Find(x => x.Id == id); if (w == null || !Bridges.IsBridgeTag(w.Tags)) gone.Add(FormattableString.Invariant($"{id} at {e}, {n}: {(w == null ? "not there" : "no bridge")}"));
            }
            Assert.IsEmpty(gone, "DeckShadows.AsBefore: these no longer match a bridge of the map data; look the place up and correct the list");
        }
    }
}
