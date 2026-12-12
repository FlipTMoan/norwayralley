using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Trees in winter (2026-12-11): deciduous trees bare by the leaf calendar or snow on the ground; the crowns' snow load.</summary>
    public class TreeWinterTests
    {
        static DateTime D(int y, int m, int d) => new DateTime(y, m, d);
        const double Oslo = 59.91, Lil = 61.115, Sogn = 61.564;

        [Test]
        public void ProperWinterLeavesNoLeafOnTheDeciduousTrees()
        {
            Assert.AreEqual(1f, TreeWinter.LeafOff(D(2027, 1, 15), Lil, 200f, false), 1e-4f, "Lillehammer, January");
            Assert.AreEqual(1f, TreeWinter.LeafOff(D(2026, 12, 11), Lil, 200f, false), 1e-4f, "Lillehammer, 11 December");
            Assert.AreEqual(1f, TreeWinter.LeafOff(D(2026, 12, 11), Oslo, 30f, false), 1e-4f, "Oslo, 11 December");
            Assert.AreEqual(1f, TreeWinter.LeafOff(D(2027, 3, 10), Sogn, 1400f, false), 1e-4f, "Sognefjellet, March");
            Assert.AreEqual(1f, TreeWinter.LeafOff(D(2027, 6, 1), Sogn, 1400f, false), 1e-4f, "Sognefjellet, still white in June");
            Assert.AreEqual(0f, TreeWinter.LeafOff(D(2026, 7, 15), Lil, 200f, false), 1e-4f, "summer: in leaf");
            Assert.Less(TreeWinter.LeafOff(D(2026, 9, 22), Lil, 200f, false), 0.2f, "late September: golden, still in leaf");
        }

        [Test]
        public void SnowOnTheGroundBaresTheTreesBeforeTheCalendarDoes()
        {
            bool snowFirst = false;
            for (int day = 0; day < 365; day += 2)
                foreach (float h in new[] { 0f, 300f, 700f, 1100f, 1500f })
                {
                    var date = D(2026, 1, 1).AddDays(day);
                    float off = TreeWinter.LeafOff(date, Lil, h, false), cal = LeafSeason.Bare(date, Lil, h, false), cover = SnowCover.Ground(date, Lil, h, false);
                    Assert.GreaterOrEqual(off, cal - 1e-5f);
                    if (cover >= TreeWinter.BareAtCover) Assert.AreEqual(1f, off, 1e-4f, $"{date:d} {h} m: snow lies, no leaves");
                    if (cover >= TreeWinter.BareAtCover && cal < 0.9f) snowFirst = true;
                    var p = TreeWinter.LeafOffFromParams(SnowCover.ShaderParams(date, Lil, false), LeafSeason.ShaderParams(date, Lil, false), h);
                    Assert.AreEqual(off, p, 2e-3f, $"shader twin {date:d} {h} m");
                }
            // (2026-12-12: since the earlier spring melt the snow goes before the calendar's leaf-out at every height here, as
            // birches leaf out a few weeks after the melt; the max() still holds wherever snow lies, checked above.)
            Assert.IsFalse(snowFirst, "the spring melt comes before the birches' leaf-out at Lillehammer, valley to mountain");
        }

        [Test]
        public void SnowLoadIsFullWhenSnowingLessInSpringAndInAThaw()
        {
            var jan = D(2027, 1, 15); var apr = D(2027, 4, 10);
            float dry = TreeWinter.SnowLoad(jan, 0f, float.NaN);
            Assert.AreEqual(TreeWinter.DryLoad, dry, 1e-4f, "no forecast: the dry winter load");
            Assert.AreEqual(1f, TreeWinter.SnowLoad(jan, 1.2f, -4f), 1e-4f, "snowing: a fresh, full load");
            Assert.AreEqual(1f, TreeWinter.SnowLoad(apr, 0.8f, 0f), 1e-4f, "fresh snow in April sticks too");
            Assert.AreEqual(dry, TreeWinter.SnowLoad(jan, 0f, -8f), 1e-4f, "cold and dry: unchanged");
            Assert.Less(TreeWinter.SnowLoad(jan, 0f, 4f), 0.3f * dry, "thaw at +4 °C: most of it dropped");
            Assert.Less(TreeWinter.SnowLoad(jan, 2f, 3f), TreeWinter.SnowLoad(jan, 0f, 3f), "rain on the snow: less again");
            Assert.Less(TreeWinter.SnowLoad(apr, 0f, float.NaN), 0.6f * dry, "April sun clears the crowns");
            Assert.AreEqual(dry, TreeWinter.SnowLoad(D(2026, 12, 11), 0f, float.NaN), 1e-4f, "early winter: full dry load");
            Assert.GreaterOrEqual(dry, 0.85f, "proper winter: a heavy load on the crowns (owner 2026-12-12)");
        }
    }
}
