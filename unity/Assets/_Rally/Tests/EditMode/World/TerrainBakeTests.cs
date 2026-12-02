using System;
using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Baked tracks phase 1 (plan_20261130_baked_tracks): a tile captured from the live path and restored into another world
    /// answers the same ground; a restored tile is frozen against recarves; and what a tile's carve depends on outside itself
    /// (the plan's open question about the bake set's outer edge). CPU carve path, no scene.
    /// </summary>
    public class TerrainBakeTests
    {
        const int N = TileScheduler.Samples;
        // Coarse tile (3, 5): E 6144–8192, N 10240–12288. A road runs diagonally through it.
        static readonly TileKey Coarse = new TileKey(TileKind.Coarse, 3, 5);
        static readonly double2 RoadA = new double2(6200, 10300), RoadB = new double2(8100, 12200);

        static float Ground(double e, double n) => (float)(300 + 40 * math.sin(e / 700) + 25 * math.cos(n / 900) + 0.02 * e - 0.01 * n);

        /// <summary>Straight roads (each a list of 20 m carve segments 1 m above the ground); <see cref="Extra"/> adds one later.</summary>
        sealed class LineRoads : IRoadQuery
        {
            public readonly List<(double2 a, double2 b)> Lines = new List<(double2, double2)>();
            public int Version { get; set; }
            public bool Nearest(Utm33 p, double limit, out RoadHit hit) { hit = default; return false; }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) { hit = default; return false; }
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
            public bool AnyNear(Utm33 p, double limit) => false;
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output)
            {
                foreach (var (a, z) in Lines)
                {
                    int steps = (int)math.ceil(math.distance(a, z) / 20);
                    for (int k = 0; k < steps; k++)
                    {
                        double2 p = math.lerp(a, z, (double)k / steps), q = math.lerp(a, z, (double)(k + 1) / steps);
                        var seg = new CarveSegment { HalfWidth = 5, Shoulder = 6, Ha = Ground(p.x, p.y) + 1, Hb = Ground(q.x, q.y) + 1 };
                        if (math.max(p.x, q.x) + seg.Reach < b.MinE || math.min(p.x, q.x) - seg.Reach > b.MaxE || math.max(p.y, q.y) + seg.Reach < b.MinN || math.min(p.y, q.y) - seg.Reach > b.MaxN) continue;
                        seg.A = (float2)(p - new double2(origin.E, origin.N)); seg.B = (float2)(q - new double2(origin.E, origin.N));
                        output.Add(seg);
                    }
                }
            }
        }

        static void Load(TileWorld world, TileKey key, CoverRaster cover = null, Features features = null)
        {
            var dtm = new NativeArray<float>(N * N, Allocator.Temp);
            for (int r = 0; r < N; r++) for (int c = 0; c < N; c++) dtm[r * N + c] = Ground(key.Origin.E + c * key.CellM, key.Origin.N + r * key.CellM);
            world.OnTileData(key, dtm, cover, features, 60.0);
            dtm.Dispose();
        }

        static CoverRaster Cover(TileKey key)
        {
            var c = new CoverRaster(128, 128, key.Bounds);
            for (int i = 0; i < c.Trees.Length; i++) { c.Trees[i] = (byte)(i % 128 < 64 ? Species.Spruce : Species.Pine); c.Crown[i] = (byte)(i % 251); }
            return c;
        }

        static Features House(double e, double n)
        {
            var f = new Features();
            var b = new Building { Id = 1 };
            foreach (var d in new[] { new double2(-6, -4), new double2(6, -4), new double2(6, 4), new double2(-6, 4) }) b.Polygon.Add(new Utm33(e + d.x, n + d.y));
            f.Buildings.Add(b);
            return f;
        }

        /// <summary>A live world: the coarse tile with roads, cover and a house, and one fine tile on the road.</summary>
        static TileWorld LiveWorld(LineRoads roads, out TileKey fine)
        {
            var world = new TileWorld(null, null) { Roads = roads, KeepBakeData = true };
            var onRoad = new Utm33(7150, 11250);
            fine = TileKey.At(TileKind.Fine, onRoad);
            world.Scheduler.Update(onRoad, double2.zero, new List<Utm33> { onRoad });
            Load(world, Coarse, Cover(Coarse), House(7000, 10800));
            Load(world, fine);
            return world;
        }

        static BakeRecord Record(TileWorld world, TileKey key)
        {
            var chunks = world.CaptureTile(key, out var why);
            Assert.IsNotNull(chunks, $"{key} not captured: {why}");
            var rec = BakeRecord.Parse(BakeFormat.Write(new BakeHeader { Generator = 1, Kind = (byte)key.Kind, I = key.I, J = key.J }, chunks), out var error);
            Assert.IsNotNull(rec, error);
            return rec;
        }

        static float[] Heights(TerrainTile t) => t.Grid.Heights.ToArray();

        [Test]
        public void RestoredTiles_AnswerTheLiveGround_OnA64x64Grid_AndCaptureToTheSameBytes()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var roads = new LineRoads();
            roads.Lines.Add((RoadA, RoadB));
            var live = LiveWorld(roads, out var fine);
            var baked = new TileWorld(null, null) { Roads = roads, KeepBakeData = true };
            try
            {
                var coarseRec = Record(live, Coarse);
                var fineRec = Record(live, fine);
                Assert.IsTrue(coarseRec.Has(TileWorld.ChunkSplat) && coarseRec.Has(TileWorld.ChunkCover), "a coarse tile with its features carries SPLT and COVR");
                Assert.IsFalse(fineRec.Has(TileWorld.ChunkSplat), "a fine tile carries heights and mask only");

                var onRoad = new Utm33(7150, 11250);
                baked.Scheduler.Update(onRoad, double2.zero, new List<Utm33> { onRoad });
                Assert.IsTrue(baked.OnTileBaked(Coarse, coarseRec, 60.0));
                Assert.IsTrue(baked.OnTileBaked(fine, fineRec, 60.0));
                Assert.IsFalse(baked.OnTileBaked(fine, fineRec, 60.0), "a tile with ground is not restored twice");
                Assert.IsFalse(baked.OnTileBaked(new TileKey(TileKind.Coarse, 3, 6), coarseRec, 60.0), "another tile's record is refused");
                Assert.IsTrue(baked.Tiles[Coarse].Frozen && baked.Tiles[fine].Frozen);
                Assert.AreEqual(0, baked.RecarvePending);

                // The carve did something here, so the comparison is not of two plain DTMs.
                int carvedSamples = 0;
                var lt = live.Tiles[Coarse];
                for (int i = 0; i < N * N; i++) if (math.abs(lt.Grid.Heights[i] - lt.Base[i]) > 0.05f) carvedSamples++;
                Assert.Greater(carvedSamples, 500, "the road and the house pad carved the live tile");

                double worstH = 0, worstMask = 0;
                int masked = 0;
                var b = Coarse.Bounds;
                for (int j = 0; j < 64; j++)
                    for (int i = 0; i < 64; i++)
                    {
                        var p = new Utm33(b.MinE + (i + 0.5) * 32, b.MinN + (j + 0.5) * 32);
                        worstH = math.max(worstH, math.abs(live.BaseHeightAt(p) - baked.BaseHeightAt(p)));
                        worstH = math.max(worstH, math.abs(live.CarvedHeightAt(p) - baked.CarvedHeightAt(p)));
                        var xz = FloatingOrigin.ToWorld(p, 0);
                        worstH = math.max(worstH, math.abs(live.HeightAt(new float2(xz.x, xz.z)) - baked.HeightAt(new float2(xz.x, xz.z))));
                        float m = live.CarveMaskAt(p);
                        if (m > 0) masked++;
                        worstMask = math.max(worstMask, math.abs(m - baked.CarveMaskAt(p)));
                        Assert.AreEqual(live.CoverAt(p).SpeciesAt(p), baked.CoverAt(p).SpeciesAt(p));
                        Assert.AreEqual(live.CoverAt(p).DensityAt(p), baked.CoverAt(p).DensityAt(p));
                    }
                Assert.LessOrEqual(worstH, 0.0006, $"heights within the millimetre rounding (worst {worstH * 1000:0.000} mm)");
                Assert.AreEqual(0, worstMask, 1e-6, "mask restored exactly");
                Assert.Greater(masked, 20, "the grid crosses the carve");
                CollectionAssert.AreEqual(live.Tiles[Coarse].Cover.ToArray(), baked.Tiles[Coarse].Cover.ToArray(), "cover slice incl. the rerun tree budget");

                // Capture of the restored tiles gives the live records' chunks byte for byte (one format, no drift on a reload).
                foreach (var key in new[] { Coarse, fine })
                {
                    var a = live.CaptureTile(key, out _); var z = baked.CaptureTile(key, out var why);
                    Assert.IsNotNull(z, why);
                    Assert.AreEqual(a.Count, z.Count);
                    for (int k = 0; k < a.Count; k++)
                    {
                        Assert.AreEqual(a[k].FourCC, z[k].FourCC);
                        CollectionAssert.AreEqual(a[k].Data, z[k].Data, $"{key} {BakeChunk.Name(a[k].FourCC)}");
                    }
                }
            }
            finally { live.Dispose(); baked.Dispose(); }
        }

        [Test]
        public void CaptureTile_RefusesWhatItCannotTakeAsItStands()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var roads = new LineRoads();
            var world = new TileWorld(null, null) { Roads = roads };   // KeepBakeData off
            try
            {
                world.Scheduler.Update(new Utm33(7150, 11250), double2.zero, null);
                Assert.IsNull(world.CaptureTile(Coarse, out var why));
                Assert.AreEqual("not loaded", why);
                Load(world, Coarse, Cover(Coarse), null);
                Assert.IsNull(world.CaptureTile(Coarse, out why), "splat built without KeepBakeData");
                StringAssert.Contains("KeepBakeData", why);
            }
            finally { world.Dispose(); }
        }

        [Test]
        public void FrozenTile_IgnoresRecarves_ALiveOneCarvesTheNewRoad()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var roads = new LineRoads();
            roads.Lines.Add((RoadA, RoadB));
            var live = LiveWorld(roads, out var fine);
            var baked = new TileWorld(null, null) { Roads = roads };
            try
            {
                var onRoad = new Utm33(7150, 11250);
                baked.Scheduler.Update(onRoad, double2.zero, new List<Utm33> { onRoad });
                Assert.IsTrue(baked.OnTileBaked(Coarse, Record(live, Coarse), 60.0));
                Assert.IsTrue(baked.OnTileBaked(fine, Record(live, fine), 60.0));
                var before = Heights(baked.Tiles[Coarse]); var beforeFine = Heights(baked.Tiles[fine]);
                var liveBefore = Heights(live.Tiles[Coarse]);

                // A new road through both tiles arrives (a neighbour's roads landing).
                roads.Lines.Add((new double2(6200, 12200), new double2(8100, 10300)));
                roads.Version++;
                foreach (var w in new[] { live, baked })
                {
                    w.QueueRecarveWithin(Coarse.Bounds);
                    w.RecarveWithin(Coarse.Bounds);
                    w.Carve(w.Tiles[Coarse]);
                }
                Assert.AreEqual(0, baked.RecarvePending, "nothing queued for a frozen tile");
                Assert.IsFalse(baked.RecarvePendingWithin(Coarse.Bounds));
                CollectionAssert.AreEqual(before, Heights(baked.Tiles[Coarse]), "frozen coarse tile unchanged");
                CollectionAssert.AreEqual(beforeFine, Heights(baked.Tiles[fine]), "frozen fine tile unchanged");
                CollectionAssert.AreNotEqual(liveBefore, Heights(live.Tiles[Coarse]), "the live tile carved the new road (control)");
            }
            finally { live.Dispose(); baked.Dispose(); }
        }

        /// <summary>
        /// Open question of the plan (§6): is the carve complete at the bake set's outer edge without the outer ring? A tile's carve
        /// reads the roads through IRoadQuery over its box widened by 12 m (whatever the road graph holds, whichever tile they came
        /// from) and the house pads of its 8 coarse neighbours, which exist only once a neighbour's DTM and features are in this
        /// world. So a tile whose neighbour has a house by the shared edge carves differently before and after that neighbour loads:
        /// an outer-ring tile of the bake set is complete only when the ring outside it has its features in.
        /// </summary>
        [Test]
        public void CarveAtTheEdge_DependsOnTheNeighboursHousePads()
        {
            FloatingOrigin.Set(new Utm33(0, 0));
            var world = new TileWorld(null, null) { Roads = new LineRoads() };
            try
            {
                var east = new TileKey(TileKind.Coarse, 4, 5);
                world.Scheduler.Update(new Utm33(8192, 11264), double2.zero, null);
                Assert.IsTrue(world.Tiles.ContainsKey(Coarse) && world.Tiles.ContainsKey(east));
                Load(world, Coarse);
                var alone = Heights(world.Tiles[Coarse]);
                Load(world, east, null, House(8192 + 5, 11264));   // a house 5 m inside the east tile: its pad reaches 12 m west of the edge
                var inside = new Bounds25833(Coarse.Bounds.MinE, Coarse.Bounds.MinN, Coarse.Bounds.MaxE - 1, Coarse.Bounds.MaxN);
                Assert.IsTrue(world.RecarvePendingWithin(inside), "the neighbour's pad queued the tile for a recarve");
                world.RecarveWithin(Coarse.Bounds);
                var after = Heights(world.Tiles[Coarse]);
                int changed = 0, changedInside = 0;
                for (int r = 0; r < N; r++)
                    for (int c = 0; c < N; c++)
                    {
                        if (math.abs(after[r * N + c] - alone[r * N + c]) <= 1e-4f) continue;
                        changed++;
                        if (c < N - 4) changedInside++;
                    }
                Assert.Greater(changed, 0, "the east tile's pad changed this tile's carve at the shared edge");
                Assert.AreEqual(0, changedInside, "only within the pad's reach (≤ 24 m) of the edge");
            }
            finally { world.Dispose(); }
        }
    }
}
