using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Houses hung in the air over central Oslo (2026-12-28): a tile's place in the scene was worked out before its houses were built, over a hundred
    /// frames; the origin moved to the car in between, and they were hung up at the old place, 2 km off.
    /// </summary>
    public class HousePlaceTests
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 2, 0);

        /// <summary>A slope of 1 in 10 with forty houses; the origin moves after <paramref name="moveAt"/> steps of the building (−1: never).</summary>
        static (TileWorld world, WorldStyleSO style, int steps) Make(int moveAt)
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var style = ScriptableObject.CreateInstance<WorldStyleSO>(); var world = new TileWorld(style, null);
            world.Scheduler.Update(Key.Origin + new double2(1000, 1000), double2.zero, null);
            const int n = TileScheduler.Samples; var dtm = new NativeArray<float>(n * n, Allocator.Temp);
            for (int r = 0; r < n; r++) for (int c = 0; c < n; c++) dtm[r * n + c] = 20 + 0.1f * c * Key.CellM;
            world.OnTileData(Key, dtm, null, null, 60); dtm.Dispose();
            var f = new Features();
            for (int k = 0; k < 40; k++)
            {
                double e = Key.Origin.E + 700 + (k % 8) * 60, m = Key.Origin.N + 700 + (k / 8) * 60;
                var b = new Building { Id = 100 + k }; b.Tags["building"] = "house";
                b.Polygon.AddRange(new[] { new Utm33(e, m), new Utm33(e + 12, m), new Utm33(e + 12, m + 9), new Utm33(e, m + 9) });
                f.Buildings.Add(b);
            }
            int step = 0;
            for (var s = world.OnTileFeaturesSteps(Key, null, f); s.MoveNext(); step++) if (step == moveAt) FloatingOrigin.MaybeRebase(new float3(2500, 0, 300));
            return (world, style, step);
        }

        static void Drop(TileWorld world, WorldStyleSO style) { world.Dispose(); Object.DestroyImmediate(style); FloatingOrigin.Set(new Utm33(0, 0)); }

        [Test]
        public void TheHousesStandOnTheirTile_WhereverTheOriginMovesWhileTheyAreBuilt()
        {
            var (w, st, steps) = Make(-1); var c = w.CheckHouses(); Drop(w, st);
            Assert.Greater(c.Houses, 30); Assert.AreEqual(0, c.Hanging, c.ToString()); Assert.AreEqual(0, c.MovedTiles); Assert.Greater(steps, 3);
            for (int at = 0; at < steps; at++)
            {
                (w, st, _) = Make(at); c = w.CheckHouses(); Drop(w, st);
                Assert.AreEqual(0, c.MovedTiles, $"the origin moved after step {at}: {c}"); Assert.AreEqual(0, c.Hanging, $"after step {at}: {c}");
            }
        }

        [Test]
        public void TheCheckFindsHousesInTheWrongPlace()
        {
            var (w, st, _) = Make(-1);
            foreach (var t in w.Root.GetComponentsInChildren<Transform>()) if (t.name == "Buildings") t.position += new Vector3(-500, 0, 0);
            var c = w.CheckHouses(); Drop(w, st);
            Assert.AreEqual(1, c.MovedTiles); Assert.AreEqual(c.Houses, c.Hanging, "500 m down the slope: 50 m over the ground"); Assert.AreEqual(50f, c.WorstM, 5f);
        }
    }
}
