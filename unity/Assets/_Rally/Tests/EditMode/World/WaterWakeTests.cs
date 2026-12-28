using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>The car's wake on the water: foam where it splashed, nothing (and no work) on dry land.</summary>
    public class WaterWakeTests
    {
        static float Peak(WaterWake w)
        {
            float m = 0;
            foreach (var v in w.Texture.GetPixelData<half>(0)) m = math.max(m, v);   // (half floats: every device can blend those)
            return m;
        }

        [Test]
        public void TheWakeFoamsWhereTheCarSplashes_ThenDecaysToNothingAndIsLeftAlone()
        {
            using var wake = new WaterWake();
            wake.Update(new float2(10, 10), 0.02f);
            Assert.IsFalse(wake.Live, "nothing on the water");
            wake.Add(new float2(12, 10), 0.5f);
            wake.Update(new float2(12, 10), 0.02f);
            Assert.IsTrue(wake.Live);
            Assert.AreEqual(0.5f, Peak(wake), 1e-4f, "the splash is in the texture");
            wake.Update(new float2(14, 10), 1f);
            Assert.AreEqual(0.5f * math.exp(-0.9f), Peak(wake), 1e-4f, "it decays and moves with the window");
            for (int i = 0; i < 30 && wake.Live; i++) wake.Update(new float2(16 + i, 10), 1f);
            Assert.IsFalse(wake.Live, "faded out");
            Assert.AreEqual(0f, Peak(wake), "cleared, not left at a trace");
            wake.Add(new float2(50, 10), 1f);
            wake.Update(new float2(50, 10), 0.02f);
            Assert.AreEqual(1f, Peak(wake), 1e-4f, "a new splash after the quiet");
        }
    }
}
