using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Freezes the ground palette: the mean linear albedo of the ground texture layers (GroundAlbedo.png, made by Editor/GroundTextures.cs) within
    /// 10 % per channel, and the far-terrain colours as written in the shaders. Brightness from the Sentinel-2 calibration (tasks/report_20261214_sentinel2_calibration.md
    /// §4), hue from its bands converted to sRGB and from ground photos (tasks/report_20261226_natural_colours.md; until 2026-12-26 the raw bands: grey-teal).
    /// Change these only with a new measurement. Contains modified Copernicus Sentinel data 2023–2025.
    /// </summary>
    public class GroundPaletteTests
    {
        const string Dir = "Assets/_Rally/";
        const int Cols = 3, Rows = 3;

        static readonly (int layer, string name, Vector3 target)[] Near =
        {
            (0, "grass", new Vector3(0.0717f, 0.0864f, 0.0259f)),
            (1, "conifer floor", new Vector3(0.0708f, 0.0746f, 0.0224f)),
            (2, "birch floor", new Vector3(0.0800f, 0.0930f, 0.0270f)),
            (3, "field", new Vector3(0.0843f, 0.1139f, 0.0330f)),
            (4, "rock", new Vector3(0.134f, 0.131f, 0.110f)),
            (6, "bog", new Vector3(0.0886f, 0.0757f, 0.0417f)),
        };

        [Test]
        public void GroundLayersHaveTheirMeasuredMeanAlbedo()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(ImageConversion.LoadImage(tex, File.ReadAllBytes(Dir + "Settings/Terrain/GroundAlbedo.png")));
                var px = tex.GetPixels32();
                int w = tex.width, n = w / Cols;
                var lin = new float[256];
                for (int i = 0; i < 256; i++) lin[i] = Mathf.GammaToLinearSpace(i / 255f);
                string report = "";
                foreach (var (layer, name, target) in Near)
                {
                    int x0 = (layer % Cols) * n, y0 = (Rows - 1 - layer / Cols) * n;   // GroundTextures.Build: bottom-up rows
                    double r = 0, g = 0, b = 0;
                    for (int y = y0; y < y0 + n; y++)
                        for (int x = x0; x < x0 + n; x++) { var c = px[y * w + x]; r += lin[c.r]; g += lin[c.g]; b += lin[c.b]; }
                    var mean = new Vector3((float)(r / (n * n)), (float)(g / (n * n)), (float)(b / (n * n)));
                    for (int k = 0; k < 3; k++)
                        if (Mathf.Abs(mean[k] / target[k] - 1) > 0.10f) report += $" {name}[{k}] {mean[k]:F4} vs {target[k]:F4};";
                }
                if (report != "") Assert.Fail("layer means off the measured targets:" + report);
            }
            finally { Object.DestroyImmediate(tex); }
        }

        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 conifer = float3(0.034, 0.044, 0.019), birch = float3(0.060, 0.077, 0.026);")]
        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 heath = lerp(float3(0.100, 0.094, 0.051), float3(0.144, 0.138, 0.093), n2)")]
        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 rock = float3(0.134, 0.130, 0.109)")]
        [TestCase("Runtime/World/Shaders/TerrainClipmap.shader", "float3 birch = lerp(float3(0.060, 0.077, 0.026),")]
        [TestCase("Runtime/World/Shaders/TerrainClipmap.shader", "float3 canopy = lerp(birch, float3(0.034, 0.044, 0.019), conifer)")]
        public void FarColoursAreTheCalibratedOnes(string file, string line)
        {
            StringAssert.Contains(line, File.ReadAllText(Dir + file), file);
        }

        /// <summary>Summer grass and leaves are yellow-green, not blue-green: red 0.7–1.0 and blue 0.2–0.45 of the green, on the ground, in the verge and in Rally/Verge's own table.</summary>
        [Test]
        public void GrassIsYellowGreenOnTheGroundAndInTheVerge()
        {
            foreach (var (layer, name, t) in Near)
                if (layer < 4) { Assert.That(t.x / t.y, Is.InRange(0.7f, 1f), name); Assert.That(t.z / t.y, Is.InRange(0.2f, 0.45f), name); }
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                Assert.IsTrue(ImageConversion.LoadImage(tex, File.ReadAllBytes(Dir + "Runtime/World/Resources/Verge/VergeAtlas.png")));
                int n = tex.width / 8;
                Color sum = default;   // the tall grass, cell 1 (row 0 is the top)
                foreach (var c in tex.GetPixels(n, tex.height - n, n, n)) if (c.a > 0.5f) sum += c.linear;
                Assert.That(sum.r / sum.g, Is.InRange(0.7f, 1f), "tall grass, red"); Assert.That(sum.b / sum.g, Is.InRange(0.2f, 0.45f), "tall grass, blue");
            }
            finally { Object.DestroyImmediate(tex); }
        }

        /// <summary>Rally/Verge takes a plant's hue from these means (GroundTone.hlsl): the same as the textures'.</summary>
        [Test]
        public void TheVergesGroundToneIsTheGroundLayersMean()
        {
            string src = File.ReadAllText(Dir + "Runtime/World/Shaders/GroundTone.hlsl");
            foreach (var (layer, name, t) in Near)
                if (name != "rock") StringAssert.Contains(System.FormattableString.Invariant($"float3({t.x:F4}, {t.y:F4}, {t.z:F4})"), src, name);
        }
    }
}
