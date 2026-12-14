using System.IO;
using NUnit.Framework;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Freezes the ground palette calibrated against Sentinel-2 (tasks/report_20261214_sentinel2_calibration.md §4, approved
    /// 2026-12-14): the mean linear albedo of the calibrated ground texture layers (GroundAlbedo.png, made by
    /// Editor/GroundTextures.cs) within 10 % per channel, and the far-terrain colours as written in the shaders. Change these
    /// only with a new calibration (bake/s2cal). Contains modified Copernicus Sentinel data 2023–2025.
    /// </summary>
    public class GroundPaletteTests
    {
        const string Dir = "Assets/_Rally/";
        const int Cols = 3, Rows = 3;

        static readonly (int layer, string name, Vector3 target)[] Near =
        {
            (0, "grass", new Vector3(0.058f, 0.089f, 0.040f)),
            (3, "field", new Vector3(0.079f, 0.113f, 0.059f)),
            (4, "rock", new Vector3(0.134f, 0.131f, 0.110f)),
            (6, "bog", new Vector3(0.077f, 0.078f, 0.053f)),
        };

        [Test]
        public void GroundLayersHaveTheirSentinel2MeanAlbedo()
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
                if (report != "") Assert.Fail("layer means off the Sentinel-2 targets:" + report);
            }
            finally { Object.DestroyImmediate(tex); }
        }

        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 conifer = float3(0.026, 0.046, 0.025), birch = float3(0.043, 0.080, 0.045);")]
        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 heath = lerp(float3(0.096, 0.096, 0.059), float3(0.140, 0.141, 0.119), n2)")]
        [TestCase("Runtime/World/Resources/Far/TerrainFar.shader", "float3 rock = float3(0.134, 0.130, 0.109)")]
        [TestCase("Runtime/World/Shaders/TerrainClipmap.shader", "float3 birch = lerp(float3(0.043, 0.080, 0.045),")]
        [TestCase("Runtime/World/Shaders/TerrainClipmap.shader", "float3 canopy = lerp(birch, float3(0.026, 0.046, 0.025), conifer)")]
        public void FarColoursAreTheCalibratedOnes(string file, string line)
        {
            StringAssert.Contains(line, File.ReadAllText(Dir + file), file);
        }
    }
}
