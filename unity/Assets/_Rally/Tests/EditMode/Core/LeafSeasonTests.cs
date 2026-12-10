using System;
using NUnit.Framework;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Tests.Edit.Core
{
    /// <summary>The birch's leaf season by date and place (tasks/trees_verge_realism_20261210.md, phase 1).</summary>
    public class LeafSeasonTests
    {
        static DateTime D(int m, int d) => new DateTime(2026, m, d);
        const double Oslo = 59.91, Lil = 61.115, Ber = 60.39, Tro = 69.65, Kristiansand = 58.15;

        [Test]
        public void LillehammerGoesFromFreshGreenToSummerToYellowToBare()
        {
            float h = 200f;
            Assert.AreEqual(1f, LeafSeason.Bare(D(4, 15), Lil, h, false), 1e-3f, "mid-April: no leaves yet");
            Assert.Greater(LeafSeason.Fresh(D(6, 5), Lil, h, false), 0.5f, "early June: fresh light green");
            Assert.Less(LeafSeason.Bare(D(6, 5), Lil, h, false), 0.05f);
            Assert.AreEqual(0f, LeafSeason.Fresh(D(7, 15), Lil, h, false), 1e-4f, "July: summer leaves");
            Assert.AreEqual(0f, LeafSeason.Autumn(D(7, 15), Lil, h, false), 1e-4f);
            Assert.AreEqual(0f, LeafSeason.Bare(D(7, 15), Lil, h, false), 1e-4f);
            Assert.AreEqual(0f, LeafSeason.Autumn(D(8, 20), Lil, h, false), 1e-4f, "late August still green");
            Assert.Greater(LeafSeason.Autumn(D(10, 1), Lil, h, false), 0.5f, "early October: yellow");
            Assert.Less(LeafSeason.Bare(D(10, 1), Lil, h, false), 0.2f, "… and still in leaf");
            Assert.AreEqual(1f, LeafSeason.Bare(D(11, 10), Lil, h, false), 1e-3f, "November: bare");
        }

        [Test]
        public void TheNorthAndHighGroundTurnFirstInAutumnAndLeafOutLastInSpring()
        {
            Assert.Less(LeafSeason.AutumnDay(Tro, 20f, true), LeafSeason.AutumnDay(Lil, 200f, false));
            Assert.Less(LeafSeason.AutumnDay(Lil, 200f, false), LeafSeason.AutumnDay(Oslo, 50f, false));
            Assert.Less(LeafSeason.AutumnDay(Oslo, 50f, false), LeafSeason.AutumnDay(Kristiansand, 20f, true));
            Assert.Less(LeafSeason.AutumnDay(Lil, 900f, false), LeafSeason.AutumnDay(Lil, 200f, false));
            Assert.Greater(LeafSeason.LeafOutDay(Tro, 20f, true), LeafSeason.LeafOutDay(Lil, 200f, false));
            Assert.Greater(LeafSeason.LeafOutDay(Lil, 200f, false), LeafSeason.LeafOutDay(Ber, 20f, true));
            // Real dates, roughly: Tromsø yellow mid-September, the south coast mid-October; Tromsø in leaf mid-June.
            Assert.AreEqual(new DateTime(2026, 9, 15).DayOfYear, LeafSeason.AutumnDay(Tro, 20f, true), 7f);
            Assert.AreEqual(new DateTime(2026, 10, 15).DayOfYear, LeafSeason.AutumnDay(Kristiansand, 20f, true), 7f);
            Assert.AreEqual(new DateTime(2026, 6, 12).DayOfYear, LeafSeason.LeafOutDay(Tro, 20f, true), 7f);
        }

        [Test]
        public void ShaderParamsGiveTheSameAnswerAtEveryHeightAndAreOffWhenUnset()
        {
            foreach (var date in new[] { D(5, 20), D(6, 10), D(9, 20), D(10, 10), D(10, 30) })
                foreach (float h in new[] { 0f, 150f, 600f, 1100f })
                {
                    var p = LeafSeason.ShaderParams(date, Lil, false);
                    bool autumn = date.DayOfYear >= LeafSeason.AutumnFromDay;
                    float s = autumn ? (date.DayOfYear - LeafSeason.AutumnDay(Lil, h, false)) / LeafSeason.Ramp
                                     : (LeafSeason.LeafOutDay(Lil, h, false) - date.DayOfYear) / LeafSeason.Ramp;
                    Assert.AreEqual(s, p.x + p.y * h, 1e-4f, $"{date:d} {h} m");
                    Assert.AreEqual(autumn ? 1f : 0f, p.z);
                }
            Assert.AreEqual(0f, LeafSeason.ColourFromParams(float4.zero, 300f));
            Assert.AreEqual(0f, LeafSeason.BareFromParams(float4.zero, 300f));
        }
    }
}
