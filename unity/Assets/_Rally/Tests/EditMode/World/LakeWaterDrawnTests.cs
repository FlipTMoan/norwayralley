using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Lakes drawn without water (Nigardsbrevatnet, Bondhusvatnet, 2026-12-12, tasks/plan_20261212_glacier_lakes.md): the lake was
    /// there for the car (0.5 m of water, level at the shore) but its surface drew nothing once QUALITY turned SSAO off. The renderer
    /// copied the depth texture after the transparents, so the water shader (a transparent that fades by the scene depth) read an
    /// empty one whenever no SSAO depth prepass filled it: every lake, river and the sea vanished (Mjøsa too). The real lake from the
    /// bundle (Fixtures/Bundle/data_nigard, make_fixtures.py nigard_bundle) keeps its level at the shore in every tile load order.
    /// </summary>
    public class LakeWaterDrawnTests
    {
        [Test]
        public void TheRendererCopiesTheDepthForTheWaterAfterTheOpaques()
        {
            var asset = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Settings/RallyURP_Renderer.asset"));
            var mode = Regex.Match(asset, @"\n  m_CopyDepthMode: (\d)");
            Assert.IsTrue(mode.Success, "m_CopyDepthMode in RallyURP_Renderer.asset");
            Assert.AreEqual("0", mode.Groups[1].Value,
                "AfterOpaques (0): with AfterTransparents (1) Water.shader reads no scene depth unless SSAO's prepass ran, and the water vanishes");
            var water = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Runtime/World/Shaders/Water.shader"));
            StringAssert.Contains("SampleSceneDepth", water, "the water fades by the scene depth (why the copy must come before it)");
        }

        [Test]
        public void TheScreensDepthHasNoStencilAndNoShaderOfTheGameAsksForOne()
        {
            var asset = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Settings/RallyURP_Renderer.asset"));
            StringAssert.Contains("m_DepthAttachmentFormat: 93", asset, "D32_SFloat: 4 bytes a dot, the default's stencil makes it 5 to 8 (2026-12-28)");
            StringAssert.Contains("m_DepthTextureFormat: 93", asset);
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "_Rally"), "*.shader", SearchOption.AllDirectories))
                Assert.IsFalse(Regex.IsMatch(File.ReadAllText(f), @"\bStencil\s*\{"), f + " draws with a stencil: the camera's depth has none");
        }

        static readonly string Fixture = Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Bundle/data_nigard");
        // Nigardsbrevatnet's centroid (UTM 33) and its coarse tile; the bundle's terrain has the lake's surface at 284 m.
        static readonly Utm33 Centre = new Utm33(89290, 6862220);
        static readonly TileKey Home = new TileKey(TileKind.Coarse, 43, 3350);
        const float DtmSurface = 284f;

        static List<TileKey> Keys()
        {
            var keys = new List<TileKey>();   // the tiles of the fixture's one cell (10_837) around the lake
            for (int j = 3349; j <= 3351; j++) for (int i = 42; i <= 43; i++) keys.Add(new TileKey(TileKind.Coarse, i, j));
            return keys;
        }

        static (Dictionary<TileKey, Features> features, Dictionary<TileKey, float[]> ground) Load()
        {
            var bundle = BundleSource.InDirectory(Fixture);
            var dem = new BundleDem(bundle, null);
            var features = new Dictionary<TileKey, Features>();
            var ground = new Dictionary<TileKey, float[]>();
            foreach (var k in Keys())
            {
                var (elements, _) = bundle.OverpassFeatures(LatLonBounds.Of(k.Bounds)).Sync();
                features[k] = OverpassSource.Parse(elements).Features;
                using (var g = dem.Fetch(k.Bounds, TileScheduler.CoarseCell, default).Sync()) ground[k] = g.Heights.ToArray();
            }
            return (features, ground);
        }

        [Test]
        public void TheRealLakeIsWaterAtItsShoreLevel()
        {
            var (features, ground) = Load();
            var lake = features[Home].Areas.Single(a => a.IsWater);
            Assert.AreEqual("Nigardsbrevatnet", lake.Name);
            Assert.AreEqual(1, lake.Rings.Count, "the outer ring only (the three islands are inner members)");
            var grid = new HeightGrid(TileScheduler.Samples, TileScheduler.CoarseCell, Home.Origin, Allocator.Temp);
            try
            {
                grid.Heights.CopyFrom(ground[Home]);
                var bodies = Water.Build(features[Home], Home, p => grid.Sample(p));
                Assert.AreEqual(1, bodies.Lakes.Count, "built whole by the tile that holds its centroid");
                float level = bodies.Lakes[0].Level;
                Assert.That(level - Water.LakeLift, Is.InRange(DtmSurface, DtmSurface + 1f), "the 20th percentile of the shore and the inside: the surface, not the hills");
                Assert.Greater(Water.WaterAt(bodies, Centre, grid.Sample(Centre)).Depth, 0.5f);
                Water.BuildMeshes(bodies, p => grid.Sample(p), out var mesh, out var rivers);
                Assert.IsNotNull(mesh);
                Assert.AreEqual(lake.Rings[0].Count - 1 - 2, mesh.triangles.Length / 3, "the whole outline triangulated (n − 2 triangles, the closing point dropped)");
                Assert.AreEqual(level, mesh.bounds.center.y, 1e-3f, "flat at the level");
                Object.DestroyImmediate(mesh);
                if (rivers != null) Object.DestroyImmediate(rivers);
            }
            finally { grid.Dispose(); }
        }

        [TestCase("centre first")]
        [TestCase("centre last")]
        [TestCase("all ground, then the features backwards")]
        public void TheRealLakeIsTheSameInEveryTileLoadOrder(string order)
        {
            var (features, ground) = Load();
            var keys = Keys();
            keys.Remove(Home);
            if (order == "centre first") keys.Insert(0, Home); else keys.Add(Home);
            FloatingOrigin.Set(Centre);
            var world = new TileWorld(null, null);   // no compute shader: CPU carve path, no scene materials
            try
            {
                world.Scheduler.Update(Centre, double2.zero, null);
                foreach (var k in keys) Assert.IsTrue(world.Tiles.ContainsKey(k), $"{k} scheduled");
                bool late = order.StartsWith("all ground");
                foreach (var k in keys)
                {
                    var dtm = new NativeArray<float>(ground[k], Allocator.Temp);
                    world.OnTileData(k, dtm, null, late ? null : features[k], 61.7);
                    dtm.Dispose();
                }
                if (late) for (int i = keys.Count - 1; i >= 0; i--) world.OnTileFeatures(keys[i], null, features[keys[i]]);

                var xz = FloatingOrigin.ToWorldXZ(Centre);
                var w = world.WaterAt(xz);
                Assert.Greater(w.Depth, 0.3f, "water at the lake's centre");
                Assert.That(w.SurfaceY - Water.LakeLift, Is.InRange(DtmSurface, DtmSurface + 1f), "at the shore level");
                Assert.Less(world.HeightAt(xz), w.SurfaceY - 0.3f, "the bed under the water");
                var mine = world.WaterBodiesAt(Centre);
                Assert.AreEqual(1, mine.Lakes.Count);
                // The same level whatever came first (the ground is lowered under the lake once its tile has built it).
                var grid = new HeightGrid(TileScheduler.Samples, TileScheduler.CoarseCell, Home.Origin, Allocator.Temp);
                grid.Heights.CopyFrom(ground[Home]);
                float alone = Water.Build(features[Home], Home, p => grid.Sample(p)).Lakes[0].Level;
                grid.Dispose();
                Assert.AreEqual(alone, mine.Lakes[0].Level, 0.05f, "the level of the lake built alone on its own tile's ground");
            }
            finally { world.Dispose(); }
        }
    }
}
