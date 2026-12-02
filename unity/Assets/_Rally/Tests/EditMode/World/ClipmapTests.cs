using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Each clipmap ring's hole is exactly where the finer level is drawn. Ring origins snap to twice their cell, so the
    /// finer level sits 0 or 1 cell off the ring's centre on each axis; the hole used to be centred regardless, leaving a
    /// strip of nothing on one side and a strip drawn twice (z-fighting) on the other, up to 128 m wide in the far rings.
    /// </summary>
    public class ClipmapTests
    {
        [Test]
        public void EachRingsHoleIsWhereTheFinerLevelIs()
        {
            var rng = new Random(7);
            for (int k = 0; k < 2000; k++)
            {
                var cam = rng.NextFloat2(-2100f, 2100f);
                for (int level = 1; level < 7; level++)
                {
                    float cell = 2f * (1 << level);
                    var shift = Clipmap.HoleShift(cam, cell);
                    Assert.IsTrue(math.all(shift >= 0) && math.all(shift <= 1), $"cam {cam} level {level}: shift {shift}");
                    // The hole spans origin + (shift ± Cells/4) cells; the finer level spans its origin ± Cells/2 of its half cells.
                    var holeCentre = Clipmap.LevelOrigin(cam, cell) + (float2)shift * cell;
                    Assert.AreEqual(Clipmap.LevelOrigin(cam, cell * 0.5f), holeCentre, $"cam {cam} level {level}");
                }
            }
        }
    }
}
