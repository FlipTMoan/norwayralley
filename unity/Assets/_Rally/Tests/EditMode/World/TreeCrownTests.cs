using System.IO;
using NUnit.Framework;
using Rally.World;
using UnityEditor;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Birch and mountain birch crowns are full (Editor/TreeBuilder, 2026-11-20): enough twig-spray cards in the near
    /// mesh, a leaf atlas that is a leaf mass rather than a line of leaves, and baked impostors whose crown is mostly
    /// covered, so distant birch stands do not thin out. Thresholds sit between the old (thin) and the new assets.
    /// </summary>
    public class TreeCrownTests
    {
        const string Dir = "Assets/_Rally/Settings/Trees";

        static VegetationSetSO Set()
        {
            var set = AssetDatabase.LoadAssetAtPath<VegetationSetSO>("Assets/_Rally/Settings/VegetationSet.asset");
            Assert.IsNotNull(set, "VegetationSet.asset");
            return set;
        }

        /// <summary>Foliage triangles (vertex colour b = 1) of a mesh.</summary>
        static int FoliageTriangles(Mesh m)
        {
            var col = m.colors; var tri = m.triangles; int n = 0;
            for (int i = 0; i < tri.Length; i += 3) if (col[tri[i]].b > 0.5f) n++;
            return n;
        }

        /// <summary>Alpha (≥ 0.4, the cutoff) cover of a PNG read from disk (the imported texture is compressed and not readable).</summary>
        static Texture2D Png(string file)
        {
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            Assert.IsTrue(t.LoadImage(File.ReadAllBytes(Path.Combine(Dir, file))), file);
            return t;
        }

        [TestCase(2, 1500, 600, 120)]    // birch: was 876 / 166 / 40 foliage triangles
        [TestCase(3, 480, 200, 32)]      // mountain birch: was 168 / 84 / 16
        [TestCase(5, 1000, 400, 80)]     // broadleaf (2026-12-12): a full round crown
        public void NearMeshesCarryEnoughTwigSprays(int species, int lod0, int lod1, int lod2)
        {
            var p = Set().Prototypes[species];
            int[] min = { lod0, lod1, lod2 };
            for (int l = 0; l < 3; l++)
            {
                int n = FoliageTriangles(p.Lods[l]);
                TestContext.WriteLine($"{p.Name} LOD{l}: {n} foliage triangles, {p.Lods[l].triangles.Length / 3} in all");
                Assert.GreaterOrEqual(n, min[l], $"{p.Name} LOD{l} foliage triangles");
            }
            Assert.LessOrEqual(p.Lods[0].triangles.Length / 3, 3000, "LOD 0 budget");
        }

        [Test]
        public void BirchLeafAtlasIsALeafMass()
        {
            var t = Png("birch_foliage.png");
            var px = t.GetPixels32(); int n = 0;
            foreach (var c in px) if (c.a >= 102) n++;
            float cover = n / (float)px.Length;
            TestContext.WriteLine($"birch leaf atlas cover {cover:0.000} (was 0.125)");
            Assert.Greater(cover, 0.28f);
            Object.DestroyImmediate(t);
        }

        /// <summary>Per frame of a species' 4 × 4 pictures in the far trees' atlas (TreeBuilder.Far: four species a row from the top, 64 × 128 a frame): alpha cover of the upper 60 % of the tree's bounding box (the crown).</summary>
        [TestCase("far_six.png", VegetationSetSO.Birch, 0.5f)]
        [TestCase("far_six.png", VegetationSetSO.MountainBirch, 0.4f)]
        [TestCase("far_six.png", VegetationSetSO.Broadleaf, 0.33f)]
        [TestCase("far_sixteen.png", VegetationSetSO.SilverBirch, 0.5f)]
        [TestCase("far_sixteen.png", VegetationSetSO.Oak, 0.5f)]
        public void TheFarCrownIsCovered(string file, int species, float minCover)
        {
            var t = Png(file);
            const int cols = 4, rows = 4, fw = 64, fh = 128;
            int W = t.width, left = species % 4 * cols * fw, top = t.height - species / 4 * rows * fh;
            var px = t.GetPixels32();
            for (int k = 0; k < cols * rows; k++)
            {
                int x0 = left + k % cols * fw, y0 = top - (k / cols + 1) * fh;
                int xmin = int.MaxValue, xmax = -1, ymin = int.MaxValue, ymax = -1;
                for (int y = 0; y < fh; y++)
                    for (int x = 0; x < fw; x++)
                        if (px[(y0 + y) * W + x0 + x].a >= 102) { xmin = Mathf.Min(xmin, x); xmax = Mathf.Max(xmax, x); ymin = Mathf.Min(ymin, y); ymax = Mathf.Max(ymax, y); }
                Assert.GreaterOrEqual(ymax, 0, $"{file} species {species} frame {k} is empty");
                int yc = ymin + (int)(0.4f * (ymax - ymin)), n = 0, all = 0;
                for (int y = yc; y <= ymax; y++)
                    for (int x = xmin; x <= xmax; x++) { all++; if (px[(y0 + y) * W + x0 + x].a >= 102) n++; }
                float cover = n / (float)all;
                TestContext.WriteLine($"{file} species {species} frame {k}: crown cover {cover:0.000}");
                Assert.Greater(cover, minCover, $"{file} species {species} frame {k}");
            }
            Object.DestroyImmediate(t);
        }

        /// <summary>A tree does not swell on the way out (2026-12-27): the lower levels' leaf cards reach no farther out than the near tree's by more than their clear edges.</summary>
        [TestCase(VegetationSetSO.Birch)]
        [TestCase(VegetationSetSO.MountainBirch)]
        [TestCase(VegetationSetSO.Broadleaf)]
        public void TheLevelsAreOfOneSize(int species)
        {
            var p = Set().Prototypes[species]; float near = Reach(p.Lods[0]);
            for (int l = 1; l < 3; l++) Assert.LessOrEqual(Reach(p.Lods[l]), near * 1.25f, $"{p.Name} LOD{l}");   // was 1.65, 1.55 and 1.49 at LOD 2
        }

        /// <summary>… nor does it turn lighter (the spruce's third level had a shade of 0.58 against the near tree's 0.47).</summary>
        [Test]
        public void TheLevelsAreOfOneShade()
        {
            foreach (var p in Set().Prototypes)
                if (p?.Lods != null) for (int l = 1; l < p.Lods.Length; l++) Assert.AreEqual(Shade(p.Lods[0]), Shade(p.Lods[l]), 0.02f, $"{p.Name} LOD{l}");
        }

        static float Shade(Mesh m)
        {
            var v = m.vertices; var c = m.colors; var t = m.triangles; float all = 0, sum = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                if (c[t[i]].b <= 0.5f) continue;
                float area = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]).magnitude; all += area; sum += area * (c[t[i]].r + c[t[i + 1]].r + c[t[i + 2]].r) / 3f;
            }
            return sum / all;
        }

        static float Reach(Mesh m)
        {
            var r = new System.Collections.Generic.List<float>(); var v = m.vertices; var c = m.colors;
            for (int i = 0; i < v.Length; i++) if (c[i].b > 0.5f) r.Add(new Vector2(v[i].x, v[i].z).magnitude);
            r.Sort(); return r[(int)(r.Count * 0.98f)];
        }

        /// <summary>A tree vertex takes 32 bytes, not 64 (TreeBuilder.Pack): the web build packs these files badly, and phones carry the six.</summary>
        [Test]
        public void TreeVerticesArePacked()
        {
            foreach (var p in Set().Prototypes)
                if (p?.Lods != null) foreach (var m in p.Lods) Assert.AreEqual(32, m.GetVertexBufferStride(0), m.name);
            foreach (var k in AssetDatabase.LoadAssetAtPath<TreeKindsSO>("Assets/_Rally/Settings/TreeKinds.asset").Kinds) foreach (var m in k.Lods) Assert.AreEqual(32, m.GetVertexBufferStride(0), m.name);
        }
    }
}
