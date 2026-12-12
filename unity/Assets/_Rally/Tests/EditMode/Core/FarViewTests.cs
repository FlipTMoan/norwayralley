using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Core
{
    /// <summary>
    /// The air once the far terrain draws (tasks/plan_20261211_far_horizon.md): clear weather leaves Rondane visible from
    /// Venabygdsfjellet (34 km), the old style fog did not; fog weather keeps the style's density; without far terrain nothing changes.
    /// </summary>
    public class FarViewTests
    {
        const float Style = 0.00035f;   // WorldStyle.asset FogDensity

        [Test]
        public void ClearAirShowsMountainsAt34KmWhereTheStyleFogHidThem()
        {
            Assert.Greater(FarView.Fogged(Style, 34000f), 0.999f, "the style's fog: nothing left of Rondane");
            float clear = FarView.FogDensity(Style, 1f, true);
            Assert.AreEqual(FarView.ClearAirDensity, clear, 1e-9f);
            Assert.That(FarView.Fogged(clear, 34000f), Is.InRange(0.4f, 0.65f), "Rondane hazy but there");
            Assert.Less(FarView.Fogged(clear, 10000f), 0.1f, "10 km almost clear");
            Assert.Greater(FarView.Fogged(clear, 60000f), 0.8f, "60 km mostly haze: the far reach does not end on a hard line");
        }

        [Test]
        public void WeatherFogKeepsTheStyleDensityAndLowCloudHidesTheFarPeaks()
        {
            Assert.AreEqual(Style * 3f, FarView.FogDensity(Style, 3f, true), Style * 0.01f, "full fog (SceneLook scale 3) as before");
            Assert.Greater(FarView.Fogged(FarView.FogDensity(Style, 1.25f, true), 34000f), 0.95f, "overcast low cloud: Rondane gone");
            float few = FarView.FogDensity(Style, 1.075f, true);
            Assert.Less(FarView.Fogged(few, 34000f), 0.7f, "a few low clouds: still there");
            float last = 0f;
            for (float s = 1f; s <= 3f; s += 0.05f)
            {
                float d = FarView.FogDensity(Style, s, true);
                Assert.GreaterOrEqual(d, last, $"denser with more weather (scale {s})");
                last = d;
            }
        }

        [Test]
        public void WithoutFarTerrainTheFogIsAsBefore()
        {
            foreach (var s in new[] { 1f, 1.25f, 2f, 3f })
                Assert.AreEqual(Style * s, FarView.FogDensity(Style, s, false), 1e-9f);
        }

        [Test]
        public void TheLinkSwitchTurnsItOff()
        {
            Assert.IsTrue(FarView.OffByQuery("?drive=61.637,10.0921&farview=0"));
            Assert.IsTrue(FarView.OffByQuery("farview=off&w=clear"));
            Assert.IsFalse(FarView.OffByQuery("?drive=61.637,10.0921&farview=1"));
            Assert.IsFalse(FarView.OffByQuery(""));
            Assert.IsFalse(FarView.OffByQuery(null));
        }
    }
}
