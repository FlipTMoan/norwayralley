using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using Object = UnityEngine.Object;

namespace Rally.Tests.World
{
    /// <summary>
    /// Owner 2026-12-11: "The road is cut at lat 59.91717, lon 10.73920" (Universitetsgata at Pilestredet, Oslo). The street goes on
    /// in reality, closed to cars (construction=pedestrian, a construction footway crossing, Pilestredet highway=construction): the two
    /// drivable pieces end 21 m apart facing each other, and each end gets a road barrier (930) instead of a ribbon stopping in the verge.
    /// </summary>
    public class RoadEndTests
    {
        static RoadWay Way(long id, string kind, params (double e, double n)[] pts)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind;
            foreach (var p in pts) w.Nodes.Add(new Utm33(p.e, p.n));
            return w;
        }

        static readonly Bounds25833 Oslo = new Bounds25833(260000, 6648000, 264000, 6652000);

        /// <summary>The OSM ways there (norway-latest 2026-12-07, EPSG:25833); the closed pieces are not drivable, so not in the answer.</summary>
        static RoadGraphData Universitetsgata()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(884806335, "residential", (261809.06, 6649779.59), (261809.94, 6649780.99), (261812.15, 6649784.52), (261830.51, 6649811.54),
                (261845.47, 6649833.55), (261847.59, 6649836.69), (261859.91, 6649855.49)));
            d.Ways.Add(Way(221069101, "residential", (261912.49, 6649932.82), (261909.14, 6649928.08), (261908.73, 6649927.48), (261879.19, 6649884.20),
                (261871.64, 6649872.77)));
            d.Ways.Add(Way(655426884, "service", (261879.19, 6649884.20), (261885.00, 6649880.82), (261888.62, 6649878.42)));
            d.Ways.Add(Way(4821255, "residential", (261965.27, 6649868.66), (261971.14, 6649871.97), (261996.01, 6649885.23), (262001.61, 6649887.27),
                (262018.52, 6649892.14), (262023.55, 6649893.17), (262023.27, 6649899.51), (262021.65, 6649946.36), (262021.27, 6649954.40)));
            return d;
        }

        [Test]
        public void UniversitetsgataEndsAtPilestredetAreClosedFacingEachOther()
        {
            var ends = RoadEnds.Find(Universitetsgata(), Oslo);
            Assert.AreEqual(2, ends.Count, "the two pieces' facing ends; the other dead ends (cut by the fixture) face nothing");
            var south = ends.Find(e => e.Way == 884806335); var north = ends.Find(e => e.Way == 221069101);
            Assert.AreEqual(261859.91, south.At.E, 1e-6); Assert.AreEqual(6649855.49, south.At.N, 1e-6);
            Assert.AreEqual(261871.64, north.At.E, 1e-6); Assert.AreEqual(6649872.77, north.At.N, 1e-6);
            Assert.Greater(math.dot(south.Outward, math.normalize(new double2(11.73, 17.28))), 0.95, "the south piece points north-east, across the gap");
            Assert.Greater(math.dot(north.Outward, math.normalize(new double2(-11.73, -17.28))), 0.95, "the north piece points back at it");
            Assert.AreEqual(0, RoadEnds.Find(Universitetsgata(), new Bounds25833(0, 0, 1000, 1000)).Count, "only ends inside the bounds");
        }

        [Test]
        public void DeadEndsThatDoNotFaceAClosedPieceAreLeftAlone()
        {
            var d = new RoadGraphData();
            d.Ways.Add(Way(1, "residential", (261000, 6650000), (261100, 6650000)));                       // a cul-de-sac: nothing faces it
            d.Ways.Add(Way(2, "residential", (261000, 6650200), (261100, 6650200)));                       // ends 0.5 m from 3: a split way
            d.Ways.Add(Way(3, "residential", (261100.5, 6650200), (261200, 6650200)));
            d.Ways.Add(Way(4, "residential", (261000, 6650400), (261100, 6650400)));                       // 3 faces off to the side of 5
            d.Ways.Add(Way(5, "residential", (261120, 6650420), (261220, 6650420)));
            d.Ways.Add(Way(6, "service", (261000, 6650600), (261100, 6650600)));                           // accesses are not judged
            d.Ways.Add(Way(7, "service", (261120, 6650600), (261220, 6650600)));
            d.Ways.Add(Way(8, "residential", (261000, 6650800), (261100, 6650800)));                       // ends on 10's carriageway,
            d.Ways.Add(Way(9, "residential", (261120, 6650800), (261220, 6650800)));                       // no shared node
            d.Ways.Add(Way(10, "primary", (261102, 6650700), (261102, 6650900)));
            d.Ways.Add(Way(11, "residential", (261000, 6651000), (261100, 6651000)));                      // 60 m apart: too far
            d.Ways.Add(Way(12, "residential", (261160, 6651000), (261260, 6651000)));
            var b = Way(13, "residential", (261000, 6651200), (261100, 6651200)); b.Tags["bridge"] = "yes";   // a bridge ending: not judged
            d.Ways.Add(b);
            d.Ways.Add(Way(14, "residential", (261120, 6651200), (261220, 6651200)));
            var found = RoadEnds.Find(d, Oslo);
            Assert.AreEqual(1, found.Count, "only 9's west end: 8's east end is on the primary road");
            Assert.AreEqual(9, found[0].Way);
        }

        /// <summary>A north-east residential street ending at (261859.91, 6649855.49), as Universitetsgata's south piece.</summary>
        static RoadGraph SouthPiece(out RoadGraphData data)
        {
            data = Universitetsgata();
            data.Ways.RemoveAt(3); data.Ways.RemoveAt(2); data.Ways.RemoveAt(1);
            var g = new RoadGraph();
            g.SetTile(new TileKey(TileKind.Coarse, 127, 3246), data, _ => 12f);
            return g;
        }

        [Test]
        public void TheBarrierStandsAcrossTheDrawnEndOnTwoPostsAndStopsTheCar()
        {
            var roads = SouthPiece(out _);
            var end = new Utm33(261859.91, 6649855.49);
            var outward = math.normalize(new double2(12.32, 18.80));
            Assert.IsTrue(roads.Nearest(end, 5, out var hit));
            var post = SignPlacement.ClosedEndBarrier(end, outward, -5, roads);
            Assert.IsNotNull(post);
            Assert.AreEqual(SignPlacement.BarrierInset, math.distance(new double2(end.E, end.N), new double2(post.Position.E, post.Position.N)), 1e-6);
            Assert.Less(math.dot(new double2(post.Position.E - end.E, post.Position.N - end.N), outward), 0, "on the asphalt, before the end");
            var plate = post.Plates[0];
            Assert.AreEqual("930", plate.Design.Key);
            Assert.IsTrue(plate.TwoSided);
            Assert.Greater(math.dot(plate.Face, -outward), 0.999, "faces the traffic coming up the street");
            Assert.AreEqual(math.round(hit.Half * 4) / 2, plate.Design.WidthMm / 1000.0, 1e-4, "as wide as the drawn carriageway");
            Assert.IsNull(SignPlacement.ClosedEndBarrier(new Utm33(250000, 6600000), outward, -6, roads), "no road there: none");

            using var atlas = new SignAtlas(null);
            var face = atlas.Acquire(plate.Design);
            atlas.PaintAll();
            var feet = new List<(float3 foot, float height, float radius)>(); var info = new List<SignMesh.PlateInfo>();
            var origin = new Utm33(261800, 6649800);
            var mesh = SignMesh.Build(new List<SignPost> { post }, origin, _ => 12f, d => face, new List<int>(), feet, info);
            Assert.IsNotNull(mesh);
            Assert.AreEqual(1, info.Count);
            Assert.AreEqual(12f + SignMesh.BarrierBottom + 0.125f, info[0].Centre.y, 1e-3, "the bar's top at 1 m");
            float width = plate.Design.WidthMm / 1000f;
            Assert.GreaterOrEqual(feet.Count, (int)(width / SignMesh.BarrierColliderStep), "posts and capsules along the whole bar");
            var across = new double2(-outward.y, outward.x);
            var at = new double2(post.Position.E - origin.E, post.Position.N - origin.N);
            var spread = new List<double>();
            foreach (var f in feet) spread.Add(math.dot(new double2(f.foot.x, f.foot.z) - at, across));
            spread.Sort();
            Assert.AreEqual(-(width / 2 - 0.25), spread[0], 1e-3); Assert.AreEqual(width / 2 - 0.25, spread[spread.Count - 1], 1e-3);
            for (int i = 1; i < spread.Count; i++) Assert.LessOrEqual(spread[i] - spread[i - 1], SignMesh.BarrierColliderStep + 1e-3, "no gap a car fits through");
            Object.DestroyImmediate(mesh);
        }
    }
}
