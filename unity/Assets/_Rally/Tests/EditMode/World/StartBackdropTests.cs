using NUnit.Framework;
using Rally.World;
using UnityEngine;

namespace Rally.Tests.Edit.World
{
    /// <summary>The generated picture behind the start screen while nothing is loaded (owner 2026-12-19): any shape, opaque, a sky over a fjord, the same every time.</summary>
    public class StartBackdropTests
    {
        static float Luma(Color32 c) => 0.2126f * c.r + 0.7152f * c.g + 0.0722f * c.b;

        /// <summary>The mean brightness of a row (from the top) of a picture stored bottom row first.</summary>
        static float Row(Color32[] px, int w, int h, int fromTop)
        {
            float s = 0f; int y = h - 1 - fromTop;
            for (int x = 0; x < w; x++) s += Luma(px[y * w + x]);
            return s / w;
        }

        [TestCase(960, 540)]
        [TestCase(443, 960)]   // a phone in portrait
        [TestCase(37, 21)]
        public void AnyShapeIsFilledOpaque(int w, int h)
        {
            var px = StartBackdrop.Pixels(w, h);
            Assert.AreEqual(w * h, px.Length);
            foreach (var c in px) Assert.AreEqual(255, c.a);
        }

        [Test]
        public void TheSameEveryTime() => CollectionAssert.AreEqual(StartBackdrop.Pixels(200, 120), StartBackdrop.Pixels(200, 120));

        [TestCase(960, 540)]
        [TestCase(443, 960)]
        public void ADarkSkyAboveAWarmHorizonAndAFjordBelow(int w, int h)
        {
            var px = StartBackdrop.Pixels(w, h);
            float top = Row(px, w, h, 2), horizon = Row(px, w, h, (int)(h * 0.30f)), water = Row(px, w, h, (int)(h * 0.9f));
            Assert.Less(top, horizon, "the sky lightens towards the low sun");
            Assert.Less(top, 90f, "the top stays dark: the start screen's white and gold text reads over it");
            Assert.Greater(water, 15f, "the fjord is not black");
            // Not a flat colour: the mountains make columns differ along a row in the land band.
            var y = h - 1 - (int)(h * StartBackdrop.Waterline * 0.85f);
            float min = 255f, max = 0f;
            for (int x = 0; x < w; x++) { float l = Luma(px[y * w + x]); min = Mathf.Min(min, l); max = Mathf.Max(max, l); }
            Assert.Greater(max - min, 30f);
        }
    }
}
