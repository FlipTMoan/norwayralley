using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Rally.Tests.World
{
    /// <summary>Some phones cannot blend 32-bit float textures: a filtered read of the ground's heights there gave 8 m steps and grass across the roads (Lienvegen, 2026-12-28).</summary>
    public class FloatBlendTests
    {
        [Test]
        public void HeightsAreReadThroughAtlasHeightOnly()
        {
            var filtered = new Regex(@"SAMPLE\w*\(\s*_(Heights|Mask)(Coarse|Fine)\b");
            var bad = Directory.GetFiles("Assets/_Rally", "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".shader") || f.EndsWith(".hlsl"))
                .SelectMany(f => File.ReadLines(f).Where(l => filtered.IsMatch(l)).Select(l => Path.GetFileName(f) + ": " + l.Trim())).ToList();
            Assert.That(bad, Is.Empty, "use AtlasHeight / AtlasMask (TerrainGround.hlsl)");
            var compute = File.ReadLines("Assets/_Rally/Runtime/World/Scatter.compute").Where(l => l.Contains(".SampleLevel(")).ToList();
            Assert.That(compute, Is.Not.Empty.And.All.Contains("_HeightsByHand"));
        }
    }
}
