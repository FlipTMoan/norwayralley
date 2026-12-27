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
