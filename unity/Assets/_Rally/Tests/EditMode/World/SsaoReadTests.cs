using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Black shadows in the web build (2026-12-11): the URP asset compiles only the SSAO variant (prefiltering SelectOnly, the
    /// renderer has the SSAO feature), so the custom shaders run their SSAO branch even when no SSAO pass ran (QUALITY MEDIUM /
    /// LOW, AUTO step 1, other cameras). Reading _ScreenSpaceOcclusionTexture raw then gave 0 and every shade lost its sky light.
    /// URP's GetScreenSpaceAmbientOcclusion adds 1 − _AmbientOcclusionParam.x, which the renderer zeroes when SSAO did not run.
    /// </summary>
    public class SsaoReadTests
    {
        [Test]
        public void NoShaderReadsTheOcclusionTextureRaw()
        {
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "_Rally"), "*.*", SearchOption.AllDirectories))
            {
                if (!f.EndsWith(".shader") && !f.EndsWith(".hlsl")) continue;
                Assert.IsFalse(Regex.IsMatch(File.ReadAllText(f), @"\bSampleAmbientOcclusion\s*\("),
                    Path.GetFileName(f) + ": use GetScreenSpaceAmbientOcclusion(uv).indirectAmbientOcclusion, not the raw SampleAmbientOcclusion");
            }
        }

        [Test]
        public void SsaoLeavesShadeItsSkyLight()
        {
            var asset = File.ReadAllText(Path.Combine(Application.dataPath, "_Rally/Settings/RallyURP_Renderer.asset"));
            var intensity = Regex.Match(asset, @"\n    Intensity: ([0-9.]+)");
            Assert.IsTrue(intensity.Success, "SSAO Intensity in RallyURP_Renderer.asset");
            Assert.LessOrEqual(float.Parse(intensity.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), 1.5f,
                "URP's default 3 crushed shade under eaves and in narrow streets to black");
        }
    }
}
