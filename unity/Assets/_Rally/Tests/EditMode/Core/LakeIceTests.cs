using System;
using NUnit.Framework;
using Rally.Core;

namespace Rally.Tests.Edit.Core
{
    /// <summary>When lakes carry ice (Core/LakeIce, tasks/plan_20261211_lake_ice.md): by date, latitude, the lake's height and the coast.</summary>
    public class LakeIceTests
    {
        static DateTime D(int m, int d) => new DateTime(2027, m, d);

        [Test]
        public void LowlandLakesInTheSouthEastFreezeInDecemberAndThawInApril()
        {
            // A small lake by Oslo (59.9° N, 150 m, inland).
            Assert.IsFalse(LakeIce.Frozen(new DateTime(2026, 11, 20), 59.9, 150f, false), "late November: not safe yet");
            Assert.IsTrue(LakeIce.Frozen(new DateTime(2026, 12, 8), 59.9, 150f, false), "the first frost month: ice");
            Assert.IsTrue(LakeIce.Frozen(D(2, 15), 59.9, 150f, false), "February: ice");
            Assert.IsTrue(LakeIce.Frozen(D(4, 10), 59.9, 150f, false), "early April: still ice");
            Assert.IsFalse(LakeIce.Frozen(D(5, 1), 59.9, 150f, false), "May: open water");
            Assert.IsFalse(LakeIce.Frozen(D(7, 15), 59.9, 150f, false));
        }

        [Test]
        public void MountainAndNorthernLakesFreezeEarlierAndThawLater()
        {
            Assert.IsTrue(LakeIce.Frozen(new DateTime(2026, 11, 15), 61.5, 1000f, false), "1000 m: ice by mid-November");
            Assert.IsTrue(LakeIce.Frozen(D(5, 20), 61.5, 1000f, false), "1000 m: still ice in late May");
            Assert.IsFalse(LakeIce.Frozen(D(6, 25), 61.5, 1000f, false), "1000 m: open by midsummer");
            Assert.IsTrue(LakeIce.Frozen(D(5, 5), 69.5, 130f, false), "inner Finnmark: ice into May");
            Assert.IsFalse(LakeIce.Frozen(D(5, 5), 59.9, 130f, false), "the same height in the south: open");
            Assert.IsFalse(LakeIce.Frozen(D(7, 15), 61.6, 2400f, false), "no ice anywhere in July");
            Assert.IsFalse(LakeIce.Frozen(new DateTime(2026, 9, 1), 61.6, 2400f, false), "nor on 1 September");
        }

        [Test]
        public void TheOceanicCoastHasAShortIceSeasonAtMost()
        {
            Assert.IsFalse(LakeIce.Frozen(new DateTime(2026, 12, 28), 60.4, 20f, true), "Bergen: no ice after Christmas");
            Assert.IsFalse(LakeIce.Frozen(D(3, 20), 60.4, 20f, true), "nor in late March");
            Assert.IsTrue(LakeIce.Frozen(D(2, 15), 60.4, 20f, true), "a few weeks in February");
            Assert.IsTrue(LakeIce.Frozen(new DateTime(2026, 12, 28), 60.4, 20f, false), "the same lake inland would be frozen");
        }

        [Test]
        public void TheIceIsBareTheFirstMonthAndThenUnderSnow()
        {
            float Share(DateTime date, double lat, float h, bool coast) => LakeIce.SnowShare(LakeIce.AgeFromParams(LakeIce.AgeParams(date, lat, coast), h));
            // By Oslo the ice comes in the first days of December.
            Assert.AreEqual(0f, Share(new DateTime(2026, 12, 8), 59.9, 150f, false), "new ice: bare");
            Assert.AreEqual(0f, Share(new DateTime(2026, 12, 26), 59.9, 150f, false), "three weeks: bare");
            Assert.AreEqual(1f, Share(D(1, 25), 59.9, 150f, false), "late January: the snow lies on it");
            // In the mountains it all comes earlier.
            Assert.AreEqual(0f, Share(new DateTime(2026, 11, 5), 61.5, 1000f, false));
            Assert.AreEqual(1f, Share(new DateTime(2026, 12, 20), 61.5, 1000f, false));
            foreach (bool coast in new[] { false, true })
                for (int day = -100; day <= 100; day += 9)
                {
                    var date = new DateTime(2027, 1, 1).AddDays(day);
                    float age = LakeIce.AgeFromParams(LakeIce.AgeParams(date, 62, coast), 300f);
                    Assert.AreEqual(LakeIce.DaysFromNewYear(date) - LakeIce.FreezeDay(62, 300f, coast), age, 0.01f, "days since FreezeDay");
                }
        }

        [Test]
        public void MinFrozenHeightIsTheRuleForEveryLake()
        {
            // The world and the shader use one height per date, latitude and coast: it must agree with Frozen for every lake.
            foreach (bool coast in new[] { false, true })
                for (int day = 0; day < 365; day += 3)
                {
                    var date = new DateTime(2027, 1, 1).AddDays(day);
                    foreach (double lat in new[] { 58.0, 61.0, 64.5, 70.0 })
                    {
                        float from = LakeIce.MinFrozenHeight(date, lat, coast);
                        for (float h = 0f; h <= 2400f; h += 37f)
                            Assert.AreEqual(LakeIce.Frozen(date, lat, h, coast),
                                LakeIce.FreezeDay(lat, h, coast) <= LakeIce.DaysFromNewYear(date) && LakeIce.DaysFromNewYear(date) <= LakeIce.BreakDay(lat, h, coast),
                                $"{date:yyyy-MM-dd} {lat}° {h} m coast {coast} (from {from})");
                    }
                }
            Assert.IsTrue(float.IsPositiveInfinity(LakeIce.MinFrozenHeight(D(7, 15), 65, false)), "summer: no lake frozen");
        }
    }
}
