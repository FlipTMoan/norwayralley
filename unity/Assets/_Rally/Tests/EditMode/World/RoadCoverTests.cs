using System.Collections.Generic;
using System.IO;
using System.Threading;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Nothing above the asphalt (owner 2026-12-08: "make sure the terrain does not cover the roads"): roads on a steep hillside
    /// over a coarse tile from the bundle (BundleDem: the 20.48 m cells and the generated detail, the fixture of BundleDemTests),
    /// graded on that ground as the game grades them (RoadGround reads the same tiles), carved into it, and at every point of
    /// the ribbon across its paved width and shoulder the drawn terrain (Clipmap.DrawnHeight, the vertex shader's CPU twin) of
    /// the clipmap rings stays under the ribbon surface. A ring coarser than 2 m gave a vertex beside the band the mean of its
    /// neighbours on the band: that mixed in the other road's band one cell away (the hillside drawn 12 m over the road at the
    /// 32 m ring) and, on a grade, band points a cell further up the road (a track in a 3 m cutting on a 1 m tile under the 4,
    /// 8 and 16 m rings' triangles: 0.2 / 0.6 / 3.6 m over it). Now the lowest band height around it, half-way points included.
    /// The test roads are steep (grades to ~20 %): what remains is grade × cell at the far rings, under 0.5 m. From 64 m cells
    /// (beyond 1 km) two roads at very different heights within one cell still share triangles (reported, not asserted).
    /// </summary>
    public class RoadCoverTests : NoSyncContext
    {
        static string Data => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Dem/data");
        static readonly TileKey Coarse = new TileKey(TileKind.Coarse, 44, 3361);   // in the fixture's cells, on the 400 m slope at E 90500
        static readonly float[] Cells = { 2, 4, 8, 16, 32, 64, 128 };
        /// <summary>Terrain may reach this close under the ribbon surface (the carve leaves it EdgeTuck under the edge).</summary>
        const float Tolerance = 0.02f;

        sealed class NoDem : IDemSource
        {
            public System.Threading.Tasks.Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
                => throw new System.InvalidOperationException("the fixture answers the coarse tile");
        }

        [SetUp] public void NoFrame() => WorkBudget.Reset();

        /// <summary>A two-lane road and a track winding along the hillside (cross slope up to 0.8: full generated detail).</summary>
        static RoadGraphData Hillside()
        {
            var d = new RoadGraphData();
            double n0 = Coarse.Origin.N + 250, n1 = Coarse.Origin.N + 1800;
            var a = new RoadWay { Id = 1 }; a.Tags["highway"] = "tertiary";
            for (double n = n0; n <= n1 + 1e-6; n += 20) a.Nodes.Add(new Utm33(90480 + 40 * math.sin((n - n0) / 150), n));
            d.Ways.Add(TestWidths.Legacy(a));
            var b = new RoadWay { Id = 2 }; b.Tags["highway"] = "track";
            for (double n = n0; n <= n1 + 1e-6; n += 20) b.Nodes.Add(new Utm33(90620 + 60 * math.sin((n - n0) / 230 + 1), n));
            d.Ways.Add(TestWidths.Legacy(b));
            return d;
        }

        /// <summary>
        /// The world over the fixture's coarse tile with the hillside roads graded on it; with <paramref name="fineAbove"/> also the
        /// 1 m tiles along the roads, their ground that much above the coarse one (the roads then run in cuttings).
        /// </summary>
        static (TileWorld world, List<RoadPolyline> lines) Build(HeightGrid grid, float? fineAbove)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null);
            var roads = new RoadGraph();
            var lines = roads.SetTile(Coarse, Hillside(), p => grid.Sample(p));
            world.Roads = roads;
            var pts = new List<Utm33>();
            if (fineAbove != null) foreach (var l in lines) foreach (var s in l.Samples) pts.Add(new Utm33(s.P.x, s.P.y));
            world.Scheduler.Update(Coarse.Origin + new double2(1024, 1024), double2.zero, pts);
            world.OnTileData(Coarse, grid.Heights, null, null, 62.0);
            if (fineAbove != null)
                foreach (var key in new List<TileKey>(world.Tiles.Keys))
                {
                    if (key.Kind != TileKind.Fine) continue;
                    int n = TileScheduler.Samples;
                    var dtm = new NativeArray<float>(n * n, Allocator.Temp);
                    for (int r = 0; r < n; r++)
                        for (int c = 0; c < n; c++) dtm[r * n + c] = grid.Sample(new Utm33(key.Origin.E + c * key.CellM, key.Origin.N + r * key.CellM)) + fineAbove.Value;
                    world.OnTileData(key, dtm, null, null, 62.0);
                    dtm.Dispose();
                }
            return (world, lines);
        }

        /// <summary>The highest drawn terrain over the ribbon surface per ring (metres, ≤ 0 is under it) and the points over the tolerance.</summary>
        static (float[] worst, int[] over, int points) Survey(TileWorld world, List<RoadPolyline> lines, float[] cells)
        {
            float H(float2 xz) => world.CarvedHeightAt(new Utm33(xz.x, xz.y));
            float M(float2 xz) => world.CarveMaskAt(new Utm33(xz.x, xz.y));
            var worst = new float[cells.Length]; var over = new int[cells.Length]; int points = 0;
            for (int c = 0; c < cells.Length; c++) worst[c] = float.NegativeInfinity;
            foreach (var line in lines)
            {
                var s = line.Samples;
                float half = line.Lanes.Half, edge = half + RoadConstants.ShoulderOf(half);
                for (int i = 2; i + 2 < s.Count; i++)
                {
                    var t = math.normalize(s[i + 1].P - s[i - 1].P);
                    var nrm = new double2(-t.y, t.x);
                    for (float u = -edge; u <= edge + 1e-3f; u += 0.5f)
                    {
                        var p = (float2)(s[i].P + nrm * u);
                        float rib = s[i].RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(math.abs(u), half) + RoadConstants.BankHeight(s[i].Bank, u, edge);   // banked bends
                        points++;
                        for (int c = 0; c < cells.Length; c++)
                        {
                            float g = Clipmap.DrawnHeight(p, cells[c], H, M) - rib;
                            worst[c] = math.max(worst[c], g);
                            if (g > Tolerance) over[c]++;
                        }
                    }
                }
            }
            return (worst, over, points);
        }

        static string Report(float[] cells, (float[] worst, int[] over, int points) r)
        {
            var sb = new System.Text.StringBuilder($"{r.points} ribbon points;");
            for (int c = 0; c < cells.Length; c++) sb.Append($" {cells[c]} m ring: highest {r.worst[c]:+0.00;-0.00} m, {r.over[c]} over;");
            return sb.ToString();
        }

        [Test]
        public void CoarseTerrainFromTheBundleStaysUnderTheRibbon()
        {
            var dem = new BundleDem(BundleSource.InDirectory(Data), new NoDem());
            using var grid = dem.Fetch(Coarse.Bounds, Coarse.CellM, CancellationToken.None).Sync();
            var (world, lines) = Build(grid, null);
            try
            {
                Assert.AreEqual(2, lines.Count);
                var r = Survey(world, lines, Cells);
                string report = Report(Cells, r);
                Debug.Log("RoadCover coarse: " + report);
                // Within 512 m of the car (2–16 m cells): nothing over the ribbon. 512–1024 m (32 m cells): grade × cell, under 0.5 m
                // (it was 12.4 m). Beyond (64 and 128 m cells): reported only, see the summary.
                for (int c = 0; c < 4; c++) Assert.AreEqual(0, r.over[c], $"{Cells[c]} m ring: terrain over the ribbon: " + report);
                Assert.Less(r.worst[4], 0.5f, "32 m ring: at most grade × cell over the ribbon: " + report);
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void FineGroundAboveTheGradedRoadStaysUnderTheRibbon()
        {
            var dem = new BundleDem(BundleSource.InDirectory(Data), new NoDem());
            using var grid = dem.Fetch(Coarse.Bounds, Coarse.CellM, CancellationToken.None).Sync();
            var (world, lines) = Build(grid, 3f);
            try
            {
                float[] cells = { 2, 4, 8, 16 };   // the rings that draw the 1 m tiles (within 512 m)
                var r = Survey(world, lines, cells);
                string report = Report(cells, r);
                Debug.Log("RoadCover fine: " + report);
                // 2 and 4 m cells (within 128 m): nothing over the ribbon; 8 and 16 m cells: at most the grade × cell of a 20 % track.
                for (int c = 0; c < 2; c++) Assert.AreEqual(0, r.over[c], $"{cells[c]} m ring: terrain over the ribbon: " + report);
                Assert.Less(r.worst[2], 0.5f, "8 m ring: " + report);
                Assert.Less(r.worst[3], 0.3f, "16 m ring: " + report);
            }
            finally { world.Dispose(); }
        }
    }
}
