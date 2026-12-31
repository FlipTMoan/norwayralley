using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Core
{
    /// <summary>Drifting snow (tasks/plan_20261230_drifting_snow.md): only in wind, only loose snow, most on open land.</summary>
    public class SnowDriftTests
    {
        static float At(float wind, float days = 1f, float temp = -6f, float rain = 0f, float open = 1f) => SnowDrift.Strength(wind, days, temp, rain, open);

        [Test]
        public void ItTakesWind()
        {
            Assert.AreEqual(0f, At(WindChoice.Speed(WindMode.Calm))); Assert.AreEqual(0f, At(WindChoice.Speed(WindMode.Breeze)), "a breeze lifts no snow");
            Assert.AreEqual(1f, At(WindChoice.Speed(WindMode.Strong)));
            Assert.Less(SnowDrift.Threshold(0f).x, SnowDrift.Threshold(6f).x, "fresh snow runs sooner than old");
            Assert.Less(SnowDrift.Threshold(6f).x, SnowDrift.Threshold(6f).y);
        }

        [Test]
        public void WetSnowAndRainHoldItDown()
        {
            Assert.AreEqual(0f, At(14f, temp: 2f)); Assert.AreEqual(0f, At(14f, rain: 1f)); Assert.AreEqual(1f, At(14f, temp: float.NaN), "no temperature known: the season decides");
            Assert.That(At(14f, temp: -0.5f), Is.InRange(0.1f, 0.9f));
        }

        [Test]
        public void WoodsAndTownsTakeTheWind()
        {
            Assert.AreEqual(1f, SnowDrift.Open(0f, false)); Assert.Less(SnowDrift.Open(0.8f, false), 0.15f);
            Assert.That(SnowDrift.Open(0f, true), Is.InRange(0.2f, 0.5f)); Assert.Less(SnowDrift.Open(0.8f, true), 0.15f);
        }
    }
}
