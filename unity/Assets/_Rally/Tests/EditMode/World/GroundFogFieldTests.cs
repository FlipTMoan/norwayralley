using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>Where ground fog lies (World/GroundFogField.Compose, tasks/ground_fog_20261211.md).</summary>
    public class GroundFogFieldTests
    {
        const int N = 128;
        const float Cell = 32f;

        static (float[] h, byte[] c) Grid(System.Func<int, int, float> height, System.Func<int, int, byte> cls)
        {
            var h = new float[N * N]; var c = new byte[N * N];
            for (int j = 0; j < N; j++)
                for (int i = 0; i < N; i++) { h[j * N + i] = height(i, j); c[j * N + i] = cls(i, j); }
            return (h, c);
        }

        [Test]
        public void AValleyFloorPoolsFogWithAFlatTopAndTheRidgeHasNone()
        {
            // A valley running north: the floor at i = 64 (200 m), sides rising 8 m per texel (25 %), bare rock everywhere.
            var (h, c) = Grid((i, j) => 200f + 8f * math.abs(i - 64), (i, j) => LandcoverSplat.Rock);
            var f = GroundFogField.Compose(h, c, N, Cell, out float origin);
            var floor = f[64 * N + 64];
            var side = f[64 * N + 72];   // 64 m up the side
            var ridge = f[64 * N + 10];
            Assert.Greater(floor.x, 0.7f, "valley floor: a land source");
            Assert.AreEqual(200f, floor.z + origin, 3f, "the pool's base is the floor");
            Assert.Less(side.z + origin, 264f - 20f, "up the side the pool's base stays well under the ground (the fog thins out upward)");
            Assert.Greater(floor.w, 18f, "thicker in a deep valley");
            Assert.AreEqual(0f, ridge.x, 0.05f, "no valley-ness up on the side");
            Assert.AreEqual(0f, floor.y, 1e-4, "no water");
        }

        [Test]
        public void ALakeIsAWaterSourceAtItsSurface()
        {
            // Flat 300 m land with a lake (OSM water; its DTM lowered 0.5 m under the surface) in the middle.
            bool Lake(int i, int j) => i >= 40 && i < 88 && j >= 40 && j < 88;
            var (h, c) = Grid((i, j) => Lake(i, j) ? 299.5f : 300f, (i, j) => Lake(i, j) ? LandcoverSplat.Water : LandcoverSplat.Forest);
            var f = GroundFogField.Compose(h, c, N, Cell, out float origin);
            var mid = f[64 * N + 64];
            Assert.AreEqual(1f, mid.y, 1e-3);
            Assert.AreEqual(300f, mid.z + origin, 0.3f, "the base is the lake's surface");
            Assert.AreEqual(5f, mid.w, 0.5f, "a thin layer on flat ground");
            Assert.AreEqual(0f, f[10 * N + 10].y, 1e-4, "dry land far from it");
        }

        [Test]
        public void ABogOnAPlainIsTheStrongestLandSourceAndTheSeaIsWater()
        {
            bool Bog(int i, int j) => i >= 30 && i < 70 && j >= 30 && j < 70;
            var (h, c) = Grid((i, j) => i >= 110 ? 0.2f : 450f, (i, j) => Bog(i, j) ? LandcoverSplat.Wetland : LandcoverSplat.Forest);
            var f = GroundFogField.Compose(h, c, N, Cell, out _);
            Assert.AreEqual(1f, f[50 * N + 50].x, 0.02f, "bog");
            Assert.AreEqual(0.2f, f[100 * N + 50].x, 0.05f, "forest: a little");
            Assert.AreEqual(1f, f[64 * N + 120].y, 1e-3, "sea (ground under 0.8 m)");
        }

        [Test]
        public void UnloadedGroundIsNoSourceAndDoesNotBendTheMean()
        {
            // The east half not loaded; the west half a flat field.
            var (h, c) = Grid((i, j) => i < 64 ? 120f : float.NaN, (i, j) => i < 64 ? LandcoverSplat.Field : GroundFogField.Unknown);
            var f = GroundFogField.Compose(h, c, N, Cell, out float origin);
            Assert.AreEqual(120f, origin, 1e-3);
            Assert.AreEqual(0.7f, f[64 * N + 20].x, 0.02f, "field");
            Assert.AreEqual(5f, f[64 * N + 20].w, 0.5f, "flat: no valley");
            Assert.AreEqual(0f, f[64 * N + 120].x, 1e-4); Assert.AreEqual(0f, f[64 * N + 120].y, 1e-4);
        }

        [Test]
        public void AFrozenLakeHasNoWaterFogWhileFlowingWaterKeepsIt()
        {
            // A still lake and a river area (flowing: never freezes), 400 m squares at 300 m in one loaded coarse tile; the field
            // built, then built again once lakes from 200 m up are frozen (TileWorld.SetLakeIce, as GameController.LakeIce does).
            const float S = TileScheduler.CoarseSize;
            Utm33 At(double x, double y) => new Utm33(100 * S + x, 3000 * S + y);
            Area Square(long id, string water, double x0) => new Area
            {
                Kind = "water", Water = water, Id = id, Level = 300f,
                Rings = new List<List<Utm33>> { new List<Utm33> { At(x0, 300), At(x0 + 400, 300), At(x0 + 400, 700), At(x0, 700) } },
            };
            FloatingOrigin.Set(At(0, 0));
            var world = new TileWorld(null, null);
            var field = new GroundFogField();
            try
            {
                var lake = At(500, 500); var river = At(1500, 500);
                world.Scheduler.Update(lake, double2.zero, null);
                var dtm = new NativeArray<float>(TileScheduler.Samples * TileScheduler.Samples, Allocator.Temp);
                for (int i = 0; i < dtm.Length; i++) dtm[i] = 300f;
                world.OnTileData(TileKey.At(TileKind.Coarse, lake), dtm, null, new Features { Areas = new List<Area> { Square(1, "lake", 300), Square(2, "river", 1300) } }, 61.0);
                dtm.Dispose();
                var car = FloatingOrigin.ToWorld(lake, 300f);
                UnityEngine.Color Texel(Utm33 p) => field.Texture.GetPixel((int)((p.E - field.Min.E) / GroundFogField.CellM), (int)((p.N - field.Min.N) / GroundFogField.CellM));
                void Build(int builds, float now) { for (int k = 0; k < 500 && field.Builds < builds; k++) field.Step(world, car, now); Assert.AreEqual(builds, field.Builds, "built"); }

                Build(1, 0f);
                Assert.AreEqual(1f, Texel(lake).g, 0.02f, "open lake: steam fog / frost smoke");
                Assert.AreEqual(1f, Texel(river).g, 0.02f, "river");

                world.SetLakeIce(200f, float4.zero);
                Build(2, 20f);   // the next 15 s check sees the frozen lakes move
                Assert.AreEqual(0f, Texel(lake).g, 0.02f, "frozen lake: no water fog");
                Assert.Greater(Texel(lake).r, 0.4f, "radiation fog over the snow, like open land");
                Assert.AreEqual(1f, Texel(river).g, 0.02f, "flowing water stays open");
            }
            finally { field.Dispose(); world.Dispose(); }
        }
    }
}
