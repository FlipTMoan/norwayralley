using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    public class WindowLightsTests
    {
        [Test]
        public void NoWindowIsLitByDay()
        {
            Assert.AreEqual(0f, WindowLights.Share(new DateTime(2026, 1, 15, 21, 0, 0), 13f));
            Assert.AreEqual(0f, WindowLights.Share(new DateTime(2026, 1, 15, 21, 0, 0), float.NaN));
        }

        [Test]
        public void EveningIsBusiestAndTheSmallHoursQuiet()
        {
            float evening = WindowLights.Share(new DateTime(2026, 1, 15, 20, 0, 0), 5f);
            float night = WindowLights.Share(new DateTime(2026, 1, 15, 3, 0, 0), 5f);
            float morning = WindowLights.Share(new DateTime(2026, 1, 15, 6, 30, 0), 5f);
            Assert.That(evening, Is.InRange(0.5f, 0.7f));
            Assert.Less(night, 0.1f);
            Assert.Greater(morning, night * 3f);
        }

        [Test]
        public void DuskFadesIn()
        {
            var t = new DateTime(2026, 1, 15, 17, 0, 0);
            float a = WindowLights.Share(t, 10f), b = WindowLights.Share(t, 9f), c = WindowLights.Share(t, 7f);
            Assert.Less(a, b); Assert.Less(b, c);
            Assert.AreEqual(WindowLights.ByHour(17f), c, 1e-5f);
        }

        [Test]
        public void TheDayWrapsAtMidnight()
        {
            Assert.AreEqual(WindowLights.ByHour(0f), WindowLights.ByHour(24f), 1e-5f);
            Assert.AreEqual(WindowLights.ByHour(1f), WindowLights.ByHour(25f), 1e-5f);
        }
    }
}
