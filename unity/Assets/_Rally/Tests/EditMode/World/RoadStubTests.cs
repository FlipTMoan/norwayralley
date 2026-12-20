using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;

namespace Rally.Tests.World
{
    /// <summary>
    /// Owner 2026-12-06: "many small side roads do not lead to anything ... such small stubs of a road may be better removed".
    /// Short dead-end service roads and tracks leave the region's answer; joined, long or public roads stay.
    /// </summary>
    public class RoadStubTests
    {
        static RoadWay Way(long id, string kind, params (double e, double n)[] pts)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            foreach (var p in pts) w.Nodes.Add(new Utm33(p.e, p.n));
            return w;
        }

        static readonly Bounds25833 Region = new Bounds25833(0, 0, 6000, 6000);

        [Test]
        public void ShortDeadEndAccessesAreLeftOut()
        {
            var data = new RoadGraphData();
            data.Ways.Add(Way(1, "residential", (100, 100), (200, 100), (250, 100), (260, 100), (300, 100), (400, 100)));   // shares its nodes with the side roads
            data.Ways.Add(Way(2, "service", (200, 100), (200, 140)));             // 40 m driveway off the street: out
            data.Ways.Add(Way(3, "track", (300, 100), (300, 180)));               // 80 m track: stays
            data.Ways.Add(Way(4, "service", (250, 100), (250, 130), (260, 130))); // joined at both ends (with 5): stays
            data.Ways.Add(Way(5, "service", (260, 130), (260, 100)));
            data.Ways.Add(Way(6, "residential", (400, 100), (400, 130)));         // a short dead-end street: stays (not an access)
            data.Ways.Add(Way(7, "service", (500, 500), (520, 500)));             // alone: out
            data.Ways.Add(Way(8, "service", (5990, 100), (6030, 100)));           // crosses the region's edge: not judged
            data.Ways.Add(Way(9, "service", (100, 100), (125, 100), (130, 125)));  // 50 m aisle off the street, a dead end, but 10 starts from its middle: stays
            data.Ways.Add(Way(10, "service", (125, 100), (125, 300)));             // the 200 m car-park road it leads to: stays
            var kept = new List<long>();
            foreach (var w in RoadStubs.Prune(data, Region).Ways) kept.Add(w.Id);
            CollectionAssert.AreEqual(new long[] { 1, 3, 4, 5, 6, 8, 9, 10 }, kept);
        }

        [Test]
        public void NothingToPruneReturnsTheSameAnswer()
        {
            var data = new RoadGraphData();
            data.Ways.Add(Way(1, "residential", (100, 100), (400, 100)));
            Assert.AreSame(data, RoadStubs.Prune(data, Region));
            Assert.IsNull(RoadStubs.Prune(null, Region));
        }
    }
}
