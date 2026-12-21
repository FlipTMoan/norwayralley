using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Traffic
{
    /// <summary>
    /// The road-graph fields traffic drives on (tasks/plan_20261212_traffic.md P0): one-way per link copy, roundabout rings, the speed limit,
    /// the drawn half width, the lane count and who may drive a link. Barred (the stage walk's rule) is unchanged.
    /// </summary>
    public class RoadLinkTrafficTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 0, 0);
        static float Flat(Utm33 p) => 100f;

        static RoadWay Way(long id, string kind, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static Dictionary<string, string> T(params string[] kv) { var d = new Dictionary<string, string>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[kv[i]] = kv[i + 1]; return d; }

        static RoadGraph Graph(params RoadWay[] ways)
        {
            var d = new RoadGraphData();
            d.Ways.AddRange(ways);
            var g = new RoadGraph();
            g.SetTile(Key, d, Flat);
            return g;
        }

        static RoadLink From(RoadGraph g, double e, double n, long id)
        {
            var links = g.LinksFrom(RoadGraph.NodeKey(new Utm33(e, n)));
            Assert.IsNotNull(links, $"node {e},{n}");
            foreach (var l in links) if (l.Id == id) return l;
            Assert.Fail($"no link of way {id} from {e},{n}");
            return null;
        }

        [Test]
        public void OneWayIsMarkedOnBothLinkCopies()
        {
            var one = Way(1, "residential", 300, 500, 500, 500, 700, 500); one.Tags["oneway"] = "yes";
            var rev = Way(2, "residential", 300, 300, 500, 300, 700, 300); rev.Tags["oneway"] = "-1";
            var two = Way(3, "residential", 300, 700, 500, 700, 700, 700);
            var g = Graph(one, rev, two);
            Assert.AreEqual(1, From(g, 300, 500, 1).Oneway, "along oneway=yes");
            Assert.AreEqual(-1, From(g, 700, 500, 1).Oneway, "against oneway=yes");
            Assert.AreEqual(-1, From(g, 300, 300, 2).Oneway, "along the way of oneway=-1 runs against it");
            Assert.AreEqual(1, From(g, 700, 300, 2).Oneway, "against the way of oneway=-1 is the allowed way");
            Assert.AreEqual(0, From(g, 300, 700, 3).Oneway);
            Assert.AreEqual(0, From(g, 700, 700, 3).Oneway);
            Assert.IsFalse(From(g, 300, 500, 1).Barred, "the walk's rule is unchanged");
        }

        [Test]
        public void MotorwayIsOneWayAndMotorwayAccessNotClosed()
        {
            var e6 = Way(6, "motorway", 300, 500, 500, 500, 700, 500); e6.Tags["ref"] = "E 6"; e6.Tags["maxspeed"] = "110"; e6.Tags["lanes"] = "2";
            var g = Graph(e6);
            var fwd = From(g, 300, 500, 6);
            Assert.AreEqual(RoadAccess.Motorway, fwd.Access);
            Assert.AreEqual(1, fwd.Oneway, "a motorway carriageway is one-way without the tag");
            Assert.AreEqual(-1, From(g, 700, 500, 6).Oneway);
            Assert.AreEqual(110, fwd.Kmh);
            Assert.AreEqual(2, fwd.Lanes);
            Assert.IsTrue(fwd.Barred, "still off stages");
            var twoWay = Way(7, "motorway", 300, 500, 700, 500); twoWay.Tags["oneway"] = "no";
            Assert.AreEqual(0, RoadGraph.TrafficOnewayOf(twoWay, false));
        }

        [Test]
        public void AccessSortsBuswaysPrivateAndClosedRoads()
        {
            Assert.AreEqual(RoadAccess.Public, RoadGraph.AccessOf(T("highway", "residential")));
            Assert.AreEqual(RoadAccess.Public, RoadGraph.AccessOf(T("highway", "residential", "motor_vehicle", "destination")));
            Assert.AreEqual(RoadAccess.PsvOnly, RoadGraph.AccessOf(T("highway", "busway")));
            Assert.AreEqual(RoadAccess.PsvOnly, RoadGraph.AccessOf(T("highway", "residential", "motor_vehicle", "no", "bus", "yes")), "a bus street");
            Assert.AreEqual(RoadAccess.PsvOnly, RoadGraph.AccessOf(T("highway", "unclassified", "vehicle", "no", "psv", "designated")));
            Assert.AreEqual(RoadAccess.Private, RoadGraph.AccessOf(T("highway", "service", "access", "private")));
            Assert.AreEqual(RoadAccess.Private, RoadGraph.AccessOf(T("highway", "service", "motorcar", "private")));
            Assert.AreEqual(RoadAccess.Closed, RoadGraph.AccessOf(T("highway", "pedestrian")));
            Assert.AreEqual(RoadAccess.Closed, RoadGraph.AccessOf(T("highway", "residential", "motor_vehicle", "no")));
            Assert.AreEqual(RoadAccess.Closed, RoadGraph.AccessOf(T("highway", "raceway")));
            Assert.AreEqual(RoadAccess.Motorway, RoadGraph.AccessOf(T("highway", "trunk")));
            Assert.AreEqual(RoadAccess.Motorway, RoadGraph.AccessOf(T("highway", "motorway_link")));
            Assert.AreEqual(RoadAccess.Motorway, RoadGraph.AccessOf(T("highway", "primary", "motorroad", "yes")));
            var g = Graph(Way(8, "busway", 300, 500, 500, 500, 700, 500));
            Assert.AreEqual(RoadAccess.PsvOnly, From(g, 300, 500, 8).Access);
        }

        [Test]
        public void SpeedLaneCountAndHalfWidthComeFromTheWay()
        {
            var w = Way(9, "secondary", 300, 500, 500, 500, 700, 500); w.Tags["maxspeed"] = "60"; w.Tags["width"] = "7"; w.Tags["lanes"] = "2";
            var g = Graph(w, Way(10, "secondary", 300, 300, 700, 300));
            var l = From(g, 300, 500, 9);
            Assert.AreEqual(60, l.Kmh); Assert.AreEqual(2, l.Lanes);
            Assert.AreEqual(3.5f, l.Half, 0.01f, "half of the tagged 7 m");
            Assert.AreEqual(l.Half, From(g, 700, 500, 9).Half, 1e-6f, "both copies");
            var u = From(g, 300, 300, 10);
            Assert.AreEqual(0, u.Kmh, "untagged"); Assert.AreEqual(0, u.Lanes);
            Assert.Greater(u.Half, 2f, "the norm width");
        }

        [Test]
        public void RoundaboutRingLinksAreOneWayAlongTheRing()
        {
            // A closed ring of radius 20 m round (500, 500), counter-clockwise as drawn in right-hand traffic, with two arms on it.
            var ring = new RoadWay { Id = 20 }; ring.Tags["highway"] = "tertiary"; ring.Tags["junction"] = "roundabout";
            for (int i = 0; i <= 12; i++) { double a = 2 * math.PI_DBL * (i % 12) / 12; ring.Nodes.Add(new Utm33(500 + 20 * math.cos(a), 500 + 20 * math.sin(a))); }
            var west = Way(21, "tertiary", 380, 500, 480, 500);
            var east = Way(22, "tertiary", 620, 500, 520, 500);
            var g = Graph(ring, west, east);
            int ringLinks = 0, along = 0;
            var dump = new System.Text.StringBuilder();
            foreach (var nk in g.LinkNodes) foreach (var l in g.LinksFrom(nk)) dump.Append($"[{l.Id} {l.From}->{l.To} n{l.Points.Count} {l.Points[0]}..{l.Points[l.Points.Count - 1]} ow{l.Oneway} r{l.Roundabout}] ");
            foreach (var node in new[] { new Utm33(480, 500), new Utm33(520, 500) })
            {
                var links = g.LinksFrom(RoadGraph.NodeKey(node));
                Assert.IsNotNull(links);
                foreach (var l in links)
                {
                    if (l.Id != 20) { Assert.IsFalse(l.Roundabout); continue; }
                    ringLinks++;
                    Assert.IsTrue(l.Roundabout);
                    Assert.AreNotEqual(0, l.Oneway);
                    // The +1 copy turns left (counter-clockwise, the way's own order).
                    var p = l.Points; var u = p[1] - p[0]; var v = p[p.Count - 1] - p[0];
                    bool ccw = u.x * v.y - u.y * v.x > 0;
                    Assert.AreEqual(l.Oneway > 0, ccw, "the allowed copy runs counter-clockwise");
                    if (l.Oneway > 0) along++;
                }
            }
            Assert.AreEqual(4, ringLinks, "two ring links leave each arm node (one each way) " + dump);
            Assert.AreEqual(2, along);
        }
    }
}
