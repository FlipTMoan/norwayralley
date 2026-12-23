using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Cemeteries (owner 2026-12-17, Vestre gravlund "has no trees and looks strange"; tasks/plan_20261217_cemeteries.md): the layout of
    /// trees and headstones from the outline, the stones in the scenery cells off roads, paths and houses, the placed trees in the tree
    /// store, the headstone mesh and churchyards (<c>amenity=grave_yard</c>) read as cemeteries.
    /// </summary>
    public class CemeteryTests
    {
        static readonly Utm33 Origin = new Utm33(262144, 6649088);   // a multiple of 128 (and of 2048 in E)

        /// <summary>A rectangle <paramref name="w"/> × <paramref name="h"/> m turned by <paramref name="deg"/>, its corner at <paramref name="at"/>.</summary>
        static Area Rect(long id, double2 at, double w, double h, double deg)
        {
            double a = math.radians(deg);
            var u = new double2(math.cos(a), math.sin(a)); var v = new double2(-u.y, u.x);
            var ring = new List<Utm33>();
            foreach (var c in new[] { new double2(0, 0), new double2(w, 0), new double2(w, h), new double2(0, h), new double2(0, 0) })
            {
                var p = at + u * c.x + v * c.y;
                ring.Add(new Utm33(p.x, p.y));
            }
            return new Area { Id = id, Kind = "cemetery", Rings = new List<List<Utm33>> { ring } };
        }

        [Test]
        public void WeakerMachinesDrawFewerStones()
        {
            Assert.AreEqual(Cemeteries.MaxDrawn, Cemeteries.DrawBudget(false, 0));
            Assert.AreEqual(3000, Cemeteries.DrawBudget(true, 0), "phone budget");
            Assert.AreEqual(3000, Cemeteries.DrawBudget(false, QualityLadder.Steps), "QUALITY low");
            Assert.AreEqual(1500, Cemeteries.DrawBudget(true, QualityLadder.Steps));
        }

        [Test]
        public void StonesStandInRowsInTheFieldsInsideTheOutlineAndClearOfTheTrees()
        {
            var plot = Cemeteries.Prepare(Rect(7, new double2(Origin.E + 10, Origin.N + 20), 220, 140, 30));
            Assert.AreEqual(math.cos(math.radians(30.0)), plot.Frame.U.x, 1e-6, "rows run along the longest edge");
            var stones = new List<Cemeteries.Stone>();
            var trees = new List<Cemeteries.Tree>();
            int n = Cemeteries.Stones(plot, plot.Min - 1, plot.Max + 1, null, stones, 100000, trees);
            Assert.AreEqual(n, stones.Count);
            // 220 × 140 m: about 0.11 stones per m² of the inner area.
            Assert.Greater(n, 1500); Assert.Less(n, 4000);
            var all = new List<Cemeteries.Tree>();
            Cemeteries.Trees(plot, plot.Min, plot.Max, null, all);
            Assert.Greater(all.Count, 60, "avenues, a boundary row, field trees");
            int deciduous = 0;
            foreach (var t in all) { Assert.IsTrue(Cemeteries.Inside(plot, t.Pos)); if (t.Species != VegetationSetSO.Spruce) deciduous++; }
            Assert.Greater(deciduous, all.Count * 0.8, "mostly lime, maple and birch");
            foreach (var s in stones)
            {
                Assert.IsTrue(Cemeteries.InsideBy(plot, s.Pos, Cemeteries.StoneInsetM - 1e-6), "inside the outline by the inset");
                var f = plot.Frame.ToFrame(s.Pos);
                double fu = f.x - math.floor(f.x / Cemeteries.BlockU) * Cemeteries.BlockU, fv = f.y - math.floor(f.y / Cemeteries.BlockV) * Cemeteries.BlockV;
                Assert.Less(fu, Cemeteries.FieldU, "never on a cross walk"); Assert.Less(fv, Cemeteries.FieldV, "never on a long walk");
                foreach (var t in all) Assert.GreaterOrEqual(math.distance(t.Pos, s.Pos), Cemeteries.StoneTreeClearM - 1e-4, "clear of the trunks");
                Assert.AreEqual(plot.Frame.Yaw, s.Yaw, 0.031f, "faces along the rows");
            }
        }

        [Test]
        public void AStripOfStonesIsTheSameWhicheverCellBuildsIt()
        {
            var plot = Cemeteries.Prepare(Rect(9, new double2(Origin.E + 3, Origin.N + 5), 180, 120, 12));
            var whole = new List<Cemeteries.Stone>(); var parts = new List<Cemeteries.Stone>(); var scratch = new List<Cemeteries.Tree>();
            Cemeteries.Stones(plot, new double2(Origin.E, Origin.N), new double2(Origin.E + 256, Origin.N + 256), null, whole, 100000, scratch);
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    var lo = new double2(Origin.E + i * 128, Origin.N + j * 128);
                    for (double y = 0; y < 128; y += 16)
                        Cemeteries.Stones(plot, lo + new double2(0, y), lo + new double2(128, y + 16), null, parts, 100000, scratch);
                }
            Assert.AreEqual(whole.Count, parts.Count, "no stone twice or lost at a cell or strip edge");
            var set = new HashSet<(long, long)>();
            foreach (var s in parts) Assert.IsTrue(set.Add(((long)math.round(s.Pos.x * 100), (long)math.round(s.Pos.y * 100))));
        }

        [Test]
        public void TheCallersCheckKeepsStonesAndTreesOffARoadAndAPath()
        {
            var plot = Cemeteries.Prepare(Rect(11, new double2(Origin.E, Origin.N), 160, 160, 0));
            var path = new List<Cemeteries.PathSeg> { new Cemeteries.PathSeg { A = new double2(Origin.E + 10, Origin.N + 77), B = new double2(Origin.E + 150, Origin.N + 91), Half = 1.25f } };
            bool Blocked(double2 q, float clear) => Cemeteries.PathEdge(path, q) < clear || math.abs(q.x - (Origin.E + 60)) < 3.5 + clear;   // and a 7 m road at x = 60
            var stones = new List<Cemeteries.Stone>(); var trees = new List<Cemeteries.Tree>();
            Cemeteries.Stones(plot, plot.Min, plot.Max, q => Blocked(q, Cemeteries.StonePathClearM), stones, 100000, new List<Cemeteries.Tree>());
            Cemeteries.Trees(plot, plot.Min, plot.Max, q => Blocked(q, Cemeteries.TreePathClearM), trees);
            Assert.Greater(stones.Count, 500); Assert.Greater(trees.Count, 20);
            foreach (var s in stones) Assert.IsFalse(Blocked(s.Pos, 0), "no stone on the path or the road");
            foreach (var t in trees) Assert.IsFalse(Blocked(t.Pos, 0), "no tree on the path or the road");
        }

        // ---- the scenery cell on a fake world ------------------------------------------------------------------------

        sealed class FakeWorld : ISceneryWorld, IPathWorld
        {
            public readonly List<(double2 a, double2 b, float half)> Roads = new List<(double2, double2, float)>();
            public readonly List<FootprintBox> Boxes = new List<FootprintBox>();
            public readonly List<RoadWay> Paths = new List<RoadWay>();
            public Features Features = new Features();
            public bool Ready(Utm33 p) => true;
            public void Segments(Bounds25833 b, Utm33 o, List<CarveSegment> output)
            {
                foreach (var (a, bb, half) in Roads)
                    output.Add(new CarveSegment { A = (float2)(a - new double2(o.E, o.N)), B = (float2)(bb - new double2(o.E, o.N)), Ha = 101, Hb = 101, HalfWidth = RoadConstants.FlatHalf(half) + RoadConstants.CarveApron, Shoulder = 2f });
            }
            public float Ground(Utm33 p) => 100f;
            public Color32 Cover(Utm33 p) => new Color32(0, 0, (byte)(LandcoverSplat.Pasture * LandcoverSplat.ClassStep), 255);
            public float TreeLine(Utm33 p) => 1000f;
            public float SnowLine(Utm33 p) => 2000f;
            public void Obstacles(Bounds25833 b, List<double3> output) { }
            public void Houses(Bounds25833 b, List<FootprintBox> output) => output.AddRange(Boxes);
            public Features FeaturesAt(Utm33 p) => Features;
            public void Shores(Bounds25833 b, Utm33 anchor, List<ShoreEdge> output) { }
            public List<RoadWay> PathsAt(Utm33 p) => Paths;
        }

        [Test]
        public void SceneryCellsCarryStonesOffTheRoadThePathAndTheChapelAndNoBouldersInTheCemetery()
        {
            var w = new FakeWorld();
            w.Features.Areas.Add(Rect(21, new double2(Origin.E - 40, Origin.N - 30), 300, 200, 8));
            w.Roads.Add((new double2(Origin.E - 100, Origin.N + 60), new double2(Origin.E + 300, Origin.N + 75), 3f));   // a street through it
            var way = new RoadWay { Id = 5, Tags = new Dictionary<string, string> { { "highway", "footway" }, { "surface", "gravel" } } };
            way.Nodes.Add(new Utm33(Origin.E + 20, Origin.N - 20)); way.Nodes.Add(new Utm33(Origin.E + 90, Origin.N + 140));
            w.Paths.Add(way);
            var chapel = new FootprintBox { Centre = new double2(Origin.E + 100, Origin.N + 30), Yaw = 0.3f, HalfLength = 12, HalfWidth = 7, Height = 9 };
            w.Boxes.Add(chapel);
            var plot = Cemeteries.Prepare(w.Features.Areas[0]);
            var paths = new List<Cemeteries.PathSeg>();
            Cemeteries.PathSegs(w.Paths, plot.Min - 10, plot.Max + 10, paths);
            int stones = 0;
            for (int j = 0; j < 2; j++)
                for (int i = 0; i < 2; i++)
                {
                    var o = new SceneryCellData();
                    var origin = new Utm33(Origin.E + i * SceneryLayer.CellM, Origin.N + j * SceneryLayer.CellM);
                    SceneryBuilder.Build(w, origin, SceneryLayer.CellM, o, new SceneryBuilder.Scratch());
                    Assert.LessOrEqual(o.Stones.Count, Cemeteries.MaxStonesPerCell);
                    stones += o.Stones.Count;
                    foreach (var s in o.Stones)
                    {
                        Assert.IsTrue(s.Pos.x >= origin.E && s.Pos.x < origin.E + SceneryLayer.CellM && s.Pos.y >= origin.N && s.Pos.y < origin.N + SceneryLayer.CellM, "in its own cell");
                        var (a, b, half) = w.Roads[0];
                        var ab = b - a; double t = math.saturate(math.dot(s.Pos - a, ab) / math.lengthsq(ab));
                        Assert.Greater(math.distance(s.Pos, a + ab * t) - RoadConstants.FlatHalf(half), Cemeteries.StoneRoadClearM - 1e-3, "off the road and its shoulder");
                        Assert.Greater(Cemeteries.PathEdge(paths, s.Pos), Cemeteries.StonePathClearM - 1e-3, "off the path");
                        Assert.Greater(Cemeteries.HouseEdge(w.Boxes, s.Pos), Cemeteries.StoneHouseClearM - 1e-3, "out of the chapel");
                    }
                    foreach (var bo in o.Boulders)
                        Assert.IsFalse(Cemeteries.Inside(plot, new double2(origin.E + bo.Pos.x, origin.N + bo.Pos.y)), "a mown lawn: no boulders");
                }
            Assert.Greater(stones, 1000, "rows of stones in the four cells");
        }

        [Test]
        public void PlacedTreesAreAppendedToTheTileScatterOnTheGroundAndOffTheMask()
        {
            const int N = 9, Res = 8;
            var cover = new NativeArray<Color32>(Res * Res, Allocator.TempJob);   // no crown: no scattered tree
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            for (int k = 0; k < heights.Length; k++) heights[k] = 50f;
            mask[4 * N + 4] = 255;   // a road over the middle grid point (64 m cells: 256 m tile)
            var extra = new NativeArray<float4>(4, Allocator.TempJob);
            extra[0] = new float4(20, 30, 1.1f, VegetationSetSO.Broadleaf);
            extra[1] = new float4(256, 256, 1.2f, VegetationSetSO.Birch);   // on the road
            extra[2] = new float4(200, 40, 1.0f, VegetationSetSO.Spruce);
            var outp = new NativeArray<Rally.World.TreeInstance>(16, Allocator.TempJob);
            var count = new NativeArray<int>(1, Allocator.TempJob);
            new ScatterJob
            {
                Res = Res, N = N, Capacity = 16, CellM = 64, CoverCell = 64, Density = 1, TreeLine = 1000, SnowLine = 2000, Scale = 1, Seed = 1,
                Cover = cover, Heights = heights, Mask = mask, Out = outp, Count = count, Extra = extra, ExtraCount = 3,
            }.Run();
            Assert.AreEqual(2, count[0], "the two off the road");
            Assert.AreEqual(new float3(20, 50, 30), outp[0].Pos);
            Assert.AreEqual((uint)VegetationSetSO.Broadleaf, outp[0].Species);
            Assert.AreEqual(1.1f, outp[0].Scale, 1e-5f);
            Assert.AreEqual((uint)VegetationSetSO.Spruce, outp[1].Species);
            cover.Dispose(); heights.Dispose(); mask.Dispose(); extra.Dispose(); outp.Dispose(); count.Dispose();
        }

        [Test]
        public void TheHeadstoneIsOneSmallSlabWithOutwardFaces()
        {
            var m = SceneryLayer.HeadstoneMesh();
            Assert.AreEqual(32, m.vertexCount);
            var t = m.triangles; var v = m.vertices; var n = m.normals;
            Assert.AreEqual(18 * 3, t.Length);
            for (int i = 0; i < t.Length; i += 3)
            {
                var face = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                Assert.Greater(Vector3.Dot(face, n[t[i]]), 0f, "front faces outward");
            }
            Object.DestroyImmediate(m);
        }

        [Test]
        public void AChurchyardIsReadAsACemetery()
        {
            string P(double lat, double lon) => "{\"lat\":" + lat.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"lon\":" + lon.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
            string json = "{\"elements\":[{\"type\":\"way\",\"id\":557417252,\"tags\":{\"amenity\":\"grave_yard\"},\"geometry\":["
                + P(61.072, 10.429) + "," + P(61.072, 10.431) + "," + P(61.073, 10.431) + "," + P(61.073, 10.429) + "," + P(61.072, 10.429) + "]}]}";
            var areas = OverpassSource.Parse(Json.ParseObject(json).Arr("elements")).Features.Areas;
            Assert.AreEqual(1, areas.Count);
            Assert.AreEqual("cemetery", areas[0].Kind);
            Assert.IsTrue(Cemeteries.IsCemetery(areas[0]));
        }
    }
}
