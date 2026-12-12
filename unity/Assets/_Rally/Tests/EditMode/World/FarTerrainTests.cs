using NUnit.Framework;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// The far terrain's toroidal window (World/FarTerrain): samples land on fixed texels, the window moves only when the car is
    /// MoveM from its centre so Reach stays inside it, a move asks only for the tiles that came into it, and the earth's curvature.
    /// </summary>
    public class FarTerrainTests
    {
        [Test]
        public void SamplesSitOnTheFarTileGridAndWrapIntoTheTexture()
        {
            Assert.AreEqual(400, FarTerrain.SampleOf(65536.0), "a 64 km tile is 400 samples");
            Assert.AreEqual(0, FarTerrain.SampleOf(81.0));
            Assert.AreEqual(1, FarTerrain.SampleOf(82.0));
            Assert.AreEqual(-1, FarTerrain.SampleOf(-100.0), "west of the UTM zone's origin (western Norway)");
            Assert.AreEqual(FarTerrain.Dim - 1, FarTerrain.Texel(-1));
            Assert.AreEqual(0, FarTerrain.Texel(FarTerrain.Dim * 9));
            for (int g = -3000; g < 3000; g += 37) Assert.AreEqual(FarTerrain.Texel(g), FarTerrain.Texel(g + FarTerrain.Dim), "toroidal");
        }

        [Test]
        public void TheWindowMovesOnlyWhenTheCarIsFarFromItsCentreAndAlwaysHoldsTheReach()
        {
            var car = new int2(FarTerrain.SampleOf(240059), FarTerrain.SampleOf(6843548));   // Venabygdsfjellet
            var w = FarTerrain.WindowAt(car);
            Assert.IsFalse(FarTerrain.NeedsMove(w, car));
            int step = (int)(FarTerrain.MoveM / FarTerrain.Spacing);
            Assert.IsFalse(FarTerrain.NeedsMove(w, car + new int2(step, -step)), "inside the move square");
            Assert.IsTrue(FarTerrain.NeedsMove(w, car + new int2(step + 1, 0)));
            Assert.IsTrue(FarTerrain.NeedsMove(w, car - new int2(0, step + 1)));
            // The farthest the car gets from the centre before a move still has Reach inside the window on every side.
            var far = car + new int2(step, step);
            Assert.GreaterOrEqual((w.x + FarTerrain.Dim - 1 - far.x) * FarTerrain.Spacing, FarTerrain.Reach - FarTerrain.Spacing);
            Assert.GreaterOrEqual((far.x - w.x) * FarTerrain.Spacing, FarTerrain.Reach);
            Assert.Greater(FarTerrain.Reach, 50000f, "Rondane (34 km) and Jotunheimen's skyline fit");
        }

        [Test]
        public void AMoveAsksOnlyForTheTilesThatCameIntoTheWindowNearestFirst()
        {
            var car = new int2(FarTerrain.SampleOf(240059), FarTerrain.SampleOf(6843548));
            var w = FarTerrain.WindowAt(car);
            var all = FarTerrain.TilesFor(w, car, null);
            Assert.That(all.Count, Is.InRange(4, 9), "768 samples span 2–3 tiles of 400 per axis");
            var carTile = new int2((int)math.floor(car.x / 400f), (int)math.floor(car.y / 400f));
            Assert.AreEqual(carTile, all[0], "the car's own tile first");
            foreach (var t in all)
            {
                int2 a = math.max(t * 400, w), b = math.min(t * 400 + 400, w + (FarTerrain.Dim - 1));
                Assert.IsTrue(math.all(a <= b), $"tile {t} overlaps the window");
            }
            Assert.AreEqual(0, FarTerrain.TilesFor(w, car, w).Count, "nothing new without a move");
            var moved = car + new int2(40, 0);   // 6.6 km east
            var w2 = FarTerrain.WindowAt(moved);
            var fresh = FarTerrain.TilesFor(w2, moved, w);
            Assert.Less(fresh.Count, FarTerrain.TilesFor(w2, moved, null).Count, "tiles wholly inside the old window are skipped");
            foreach (var t in fresh) Assert.Greater(t.x * 400 + 400, w.x + FarTerrain.Dim - 1, $"tile {t} reaches the new east strip");
        }

        [Test]
        public void TheEarthFallsAwayWithDistance()
        {
            Assert.AreEqual(79.0f, FarTerrain.CurvatureDrop(34000f), 1f, "Rondane from Venabygdsfjellet: 79 m lower with refraction");
            Assert.Less(FarTerrain.CurvatureDrop(4000f), 1.2f, "nothing to see at the near clipmap's edge");
        }
    }
}
