using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>
    /// Lakes per tile (Water.Build): a lake up to a tile wide is built whole by the tile holding its centroid, as before; a wider one
    /// (or one with a baked level, Area.Level) is clipped into every tile it covers at one level, so it is water wherever the car is
    /// (Jonsvatnet, 52 km of shore, was grass, 2026-12-08).
    /// </summary>
    public class WaterTests
    {
        const float S = TileScheduler.CoarseSize;

        static TileKey Tile(int i, int j) => new TileKey(TileKind.Coarse, i, j);

        static Area Lake(long id, float level, params double2[] pts)
        {
            var ring = new List<Utm33>();
            foreach (var p in pts) ring.Add(new Utm33(p.x, p.y));
            return new Area { Kind = "water", Id = id, Level = level, Rings = new List<List<Utm33>> { ring } };
        }

        /// <summary>6 km × 3 km, over tiles (100..103, 3000..3001), with a bay cut into its south shore.</summary>
        static Area BigLake(float level = float.NaN) => Lake(42, level,
            new double2(100 * S + 500, 3000 * S + 500), new double2(100 * S + 3000, 3000 * S + 500), new double2(100 * S + 3000, 3000 * S + 1500),
            new double2(100 * S + 3200, 3000 * S + 1500), new double2(100 * S + 3200, 3000 * S + 500), new double2(100 * S + 6500, 3000 * S + 500),
            new double2(100 * S + 6500, 3000 * S + 3500), new double2(100 * S + 500, 3000 * S + 3500));

        static Features With(params Area[] areas) => new Features { Areas = new List<Area>(areas) };

        static double Area(WaterBodies b)
        {
            double a = 0;
            foreach (var l in b.Lakes) a += math.abs(Geometry2D.SignedArea2(l.Ring)) / 2;
            return a;
        }

        [Test]
        public void AWideLakeIsInEveryTileItCoversAtOneLevel()
        {
            var levels = new Dictionary<long, float>();
            var f = With(BigLake());
            double total = 0;
            float? level = null;
            for (int j = 3000; j <= 3001; j++)
                for (int i = 100; i <= 103; i++)
                {
                    float h = 100 + i - 100 + 10 * (j - 3000);   // each tile's ground differs: only the first one's level counts
                    var b = Water.Build(f, Tile(i, j), _ => h, levels);
                    Assert.Greater(b.Lakes.Count, 0, $"tile {i},{j} has its part of the lake");
                    foreach (var l in b.Lakes)
                    {
                        level ??= l.Level;
                        Assert.AreEqual(level.Value, l.Level, 1e-5f, "one level in every tile");
                        foreach (var p in l.Ring) Assert.IsTrue(p.x >= -1e-3f && p.y >= -1e-3f && p.x <= S + 1e-3f && p.y <= S + 1e-3f, "clipped to the tile");
                    }
                    total += Area(b);
                }
            Assert.AreEqual(100 + Water.LakeLift, level.Value, 1e-4f, "the first tile's ground");
            Assert.AreEqual(6000.0 * 3000 - 200 * 1000, total, 1.0, "the parts add up to the lake, the bay left out");
            Assert.IsEmpty(Water.Build(f, Tile(104, 3000), _ => 0, levels).Lakes, "a tile beside the lake has none");
        }

        [Test]
        public void ABakedLevelWinsOverTheGround()
        {
            var b = Water.Build(With(BigLake(150f)), Tile(102, 3001), _ => 3f);
            Assert.Greater(b.Lakes.Count, 0);
            foreach (var l in b.Lakes) Assert.AreEqual(150f + Water.LakeLift, l.Level, 1e-4f);
        }

        [Test]
        public void TheWaterIsThereInATileWithoutTheCentroid()
        {
            // The centroid lies in tile (101, 3000); (103, 3001) only holds the north-east corner.
            var f = With(BigLake(150f));
            var b = Water.Build(f, Tile(103, 3001), _ => 140f);
            var inside = new Utm33(103 * S + 100, 3001 * S + 100);
            var w = Water.WaterAt(b, inside, 140f);
            Assert.AreEqual(150f + Water.LakeLift - 140f, w.Depth, 1e-3f);
            Assert.AreEqual(150f + Water.LakeLift, w.SurfaceY, 1e-3f);
            Assert.IsTrue(Water.InLakeOrRiver(b, inside));
            var c = Water.Build(f, Tile(101, 3000), _ => 140f);
            Assert.IsFalse(Water.InLakeOrRiver(c, new Utm33(100 * S + 3100, 3000 * S + 600)), "not in the bay");
            Assert.IsTrue(Water.InLakeOrRiver(c, new Utm33(100 * S + 2900, 3000 * S + 600)), "beside it");
            Water.BuildMeshes(b, _ => 140f, out var lakes, out _);
            Assert.IsNotNull(lakes, "drawn there");
            UnityEngine.Object.DestroyImmediate(lakes);
        }

        [Test]
        public void ASmallLakeIsBuiltWholeByItsCentroidTileAsBefore()
        {
            // 400 m across the border between tiles (100, 3000) and (101, 3000), centroid in the first.
            var o = new double2(100 * S, 3000 * S);
            var small = Lake(7, float.NaN, o + new double2(1800, 1000), o + new double2(2200, 1000), o + new double2(2200, 1300), o + new double2(1800, 1300));
            var a = Water.Build(With(small), Tile(100, 3000), p => 50f);
            Assert.AreEqual(1, a.Lakes.Count);
            CollectionAssert.AreEqual(new[] { new float2(1800, 1000), new float2(2200, 1000), new float2(2200, 1300), new float2(1800, 1300) }, a.Lakes[0].Ring, "the whole outline, not clipped");
            Assert.AreEqual(50f + Water.LakeLift, a.Lakes[0].Level, 1e-5f);
            var b = Water.Build(With(small), Tile(101, 3000), p => 60f);
            Assert.IsEmpty(b.Lakes, "the neighbour does not build it again");
            // Its part in the neighbour is water when the neighbours' bodies are asked too (TileWorld.WaterNear).
            var p2 = new Utm33(o.x + 2100, o.y + 1100);
            Assert.AreEqual(0f, Water.WaterAt(b, p2, 49f).Depth);
            Assert.AreEqual(1.25f, Water.WaterAt(new List<WaterBodies> { b, a }, p2, 49f).Depth, 1e-4f);
            Assert.IsTrue(Water.InLakeOrRiver(new List<WaterBodies> { b, a }, p2));
        }
    
        [Test]
        public void AFlowingWaterAreaDownAValleyIsDrawnFullWidthDownTheSlope()
        {
            // Istra on Trollstigen (r14304499, water=river, 88-696 m) was a slab in the air at its 20th percentile (2026-12-09); then it
            // was dropped for its 9 m centre line, and Gudbrandsdalslågen at Øyer (r9493849, 150 m wide) was a thin stream (2026-12-15).
            var o = new double2(100 * S, 3000 * S);
            Area River(string water) => new Area
            {
                Kind = "water", Water = water, Id = 5,
                Rings = new List<List<Utm33>> { new List<Utm33> { new Utm33(o.x + 200, o.y + 900), new Utm33(o.x + 1700, o.y + 900), new Utm33(o.x + 1700, o.y + 1000), new Utm33(o.x + 200, o.y + 1000) } },
            };
            System.Func<Utm33, float> valley = p => 300f + (float)(p.E - o.x) * 0.2f;   // 300 m of drop over the 1.5 km
            var sloped = Water.Build(With(River("river")), Tile(100, 3000), valley);
            Assert.AreEqual(1, sloped.Lakes.Count, "a river down a valley is drawn at its full width");
            var lake = sloped.Lakes[0];
            Assert.IsNotNull(lake.Surface, "with a sloped surface");
            Assert.IsTrue(lake.Flowing);
            for (float x = 210; x < 1700; x += 37)
            {
                float level = lake.LevelAt(new float2(x, 950)), g = valley(new Utm33(o.x + x, o.y + 950));
                Assert.LessOrEqual(level, g + Water.LakeLift + 0.01f, $"never above its banks at x {x}");
                Assert.Greater(level, g - 5f, $"follows the valley at x {x}");
            }
            var deep = Water.WaterAt(sloped, new Utm33(o.x + 900, o.y + 950), lake.LevelAt(new float2(900, 950)) - Water.BedDepth);   // on the lowered bed
            Assert.Greater(deep.Depth, 0f, "the car wades in it");
            Assert.AreEqual(1, Water.Build(With(River("river")), Tile(100, 3000), _ => 300f).Lakes.Count, "a flat river pool is drawn as before");
            Assert.IsNull(Water.Build(With(River("river")), Tile(100, 3000), _ => 300f).Lakes[0].Surface, "flat");
            Assert.AreEqual(1, Water.Build(With(River(null)), Tile(100, 3000), valley).Lakes.Count, "a lake is always drawn as before");
            var baked = BigLake(); baked.Sloped = true;
            Assert.IsNotNull(Water.Build(With(baked), Tile(101, 3000), _ => 0f).Lakes[0].Surface, "rally:sloped from the bundle: sloped surface");

            var el = new Dictionary<string, object>
            {
                { "type", "relation" }, { "id", 14304499.0 },
                { "tags", new Dictionary<string, object> { { "natural", "water" }, { "water", "river" }, { "rally:sloped", "yes" } } },
                { "members", new List<object> { new Dictionary<string, object> { { "type", "way" }, { "role", "outer" }, { "geometry", new List<object> {
                    new Dictionary<string, object> { { "lat", 62.45 }, { "lon", 7.66 } }, new Dictionary<string, object> { { "lat", 62.46 }, { "lon", 7.66 } },
                    new Dictionary<string, object> { { "lat", 62.46 }, { "lon", 7.67 } }, new Dictionary<string, object> { { "lat", 62.45 }, { "lon", 7.66 } } } } } } },
            };
            var area = OverpassSource.Parse(new List<object> { el }).Features.Areas[0];
            Assert.IsTrue(area.Sloped);
            Assert.IsTrue(float.IsNaN(area.Level));
        }

        [Test]
        public void ARiverAreaMeetsItsNeighbourTileAndHidesItsCentreLine()
        {
            var o = new double2(100 * S, 3000 * S);
            var area = new Area
            {
                Kind = "water", Water = "river", Id = 9493849, Sloped = true,
                Rings = new List<List<Utm33>> { new List<Utm33> { new Utm33(o.x + 1000, o.y + 900), new Utm33(o.x + 3000, o.y + 900), new Utm33(o.x + 3000, o.y + 1100), new Utm33(o.x + 1000, o.y + 1100) } },
            };
            var line = new Waterway { Kind = "river", Points = new List<Utm33> { new Utm33(o.x + 400, o.y + 1000), new Utm33(o.x + 3600, o.y + 1000) } };
            var f = new Features { Areas = new List<Area> { area }, Waterways = new List<Waterway> { line } };
            var levels = new Dictionary<long, float>();
            System.Func<Utm33, float> west = p => 200f - (float)(p.E - o.x) * 0.01f, east = p => west(p) + 0.7f;   // the neighbour's ground reads a little off
            var a = Water.Build(f, Tile(100, 3000), west, levels);
            var b = Water.Build(f, Tile(101, 3000), east, levels);
            Assert.AreEqual(1, a.Lakes.Count); Assert.AreEqual(1, b.Lakes.Count);
            for (float y = 905; y < 1100; y += 10)
                Assert.AreEqual(a.Lakes[0].LevelAt(new float2(S, y)), b.Lakes[0].LevelAt(new float2(0, y)), 1e-4f, "one surface at the tile edge");
            // One water: the 9 m centre line only outside the area (400..1000 m in the west tile, 3000..3600 m in the east one).
            foreach (var bodies in new[] { a, b })
                foreach (var r in bodies.Rivers)
                    foreach (var q in r.Points)
                        Assert.IsFalse(bodies.Lakes[0].Contains(q), "no ribbon inside the river area");
            Assert.AreEqual(1, a.Rivers.Count); Assert.AreEqual(1, b.Rivers.Count);
            // The bed under it follows the slope (LowerBeds): 0.5 m under the surface, not under its lowest point.
            const int n = 5;
            var heights = new NativeArray<float>(n * n, Allocator.Temp);
            for (int k = 0; k < heights.Length; k++) heights[k] = 300f;
            Assert.AreEqual(n * n, Water.LowerBeds(new List<WaterBodies> { a }, heights, n, 20f, new Utm33(o.x + 1500, o.y + 960)));
            Assert.AreEqual(a.Lakes[0].LevelAt(new float2(1500, 960)) - Water.BedDepth, heights[0], 1e-3f);
            Assert.AreEqual(a.Lakes[0].LevelAt(new float2(1580, 960)) - Water.BedDepth, heights[4], 1e-3f);
            heights.Dispose();
        }

        [Test]
        public void ALakeNeverStandsOverARoadBesideOrThroughIt()
        {
            // Fv258 Gamle Strynefjellsvegen (owner 2026-12-16): "a lake overflows the road". A pond whose DTM reads higher than the road
            // graded through its edge: drawn at most RoadFreeboard under the road's surface; a pond away from the road keeps its level.
            var o = new double2(100 * S, 3000 * S);
            System.Func<Utm33, float> ground = p => math.distance(new double2(p.E, p.N), o + new double2(1000, 1000)) < 60 ? 101f : 100f;   // the pond's DTM a metre up
            var road = new RoadWay { Id = 7 }; road.Tags["highway"] = "tertiary";
            for (int k = 0; k <= 40; k++) road.Nodes.Add(new Utm33(o.x + 500 + k * 25, o.y + 1020));
            var data = new RoadGraphData(); data.Ways.Add(road);
            var key = Tile(100, 3000);
            var graph = new RoadGraph(); graph.SetTile(key, data, ground);
            Area Pond(long id, double cx, double cy) => Lake(id, float.NaN, o + new double2(cx - 30, cy - 30), o + new double2(cx + 30, cy - 30), o + new double2(cx + 30, cy + 30), o + new double2(cx - 30, cy + 30));
            var bodies = Water.Build(With(Pond(1, 1000, 1000), Pond(2, 1500, 1500)), key, ground, null, graph);
            Assert.AreEqual(2, bodies.Lakes.Count);
            var near = bodies.Lakes.Find(l => l.Min.x < 1000);
            var far = bodies.Lakes.Find(l => l.Min.x > 1400);
            Assert.IsTrue(graph.Nearest(new Utm33(o.x + 1000, o.y + 1020), 2, RoadLayer.Ground, out var hit));
            float surface = hit.RoadY + RoadConstants.RoadLift;
            Assert.LessOrEqual(near.Level, surface - Water.RoadFreeboard + 1e-3f, $"the pond under the road: level {near.Level:0.00}, road {surface:0.00}");
            Assert.AreEqual(100f + Water.LakeLift, far.Level, 1e-3f, "a pond away from the road keeps its level");
            Assert.AreEqual(0f, Water.WaterAt(bodies, new Utm33(o.x + 1000, o.y + 1020), surface).Depth, "no water over the road surface");
            var without = Water.Build(With(Pond(1, 1000, 1000)), key, ground);
            Assert.Greater(without.Lakes[0].Level, surface - Water.RoadFreeboard, "the test's pond would stand over the road without the rule");
        }

        [Test]
        public void AWideLakeIsCutAroundARoadUnderItsLevelNotLowered()
        {
            // Breiddalsvatnet by Fv258 (baked level 900.18; the road 1.3 m under it next to a bridge, 2026-12-16): one level in every tile,
            // so the road's band is cut out of the lake's piece instead.
            var o = new double2(100 * S, 3000 * S);
            var road = new RoadWay { Id = 8 }; road.Tags["highway"] = "primary";
            for (int k = 0; k <= 30; k++) road.Nodes.Add(new Utm33(o.x + 1000 + k * 20, o.y + 520));   // 20 m inside the lake's south shore
            var data = new RoadGraphData(); data.Ways.Add(road);
            var key = Tile(100, 3000);
            System.Func<Utm33, float> ground = _ => 99f;
            var graph = new RoadGraph(); graph.SetTile(key, data, ground);
            var bodies = Water.Build(With(BigLake(100f)), key, ground, null, graph);
            var onRoad = new Utm33(o.x + 1300, o.y + 520);
            Assert.IsTrue(graph.Nearest(onRoad, 2, RoadLayer.Ground, out var hit));
            Assert.AreEqual(0f, Water.WaterAt(bodies, onRoad, hit.RoadY + RoadConstants.RoadLift).Depth, "no lake over the road");
            foreach (var l in bodies.Lakes) Assert.AreEqual(100f + Water.LakeLift, l.Level, 1e-4f, "the level stays the lake's one level");
            Assert.Greater(Water.WaterAt(bodies, new Utm33(o.x + 1300, o.y + 900), 99f).Depth, 0f, "the lake is still there off the road");
        }

        [Test]
        public void ALakeKeepsItsLevelWhenItsTileIsBuiltAgainOnLoweredGround()
        {
            var o = new double2(100 * S, 3000 * S);
            var small = Lake(7, float.NaN, o + new double2(800, 1000), o + new double2(1200, 1000), o + new double2(1200, 1300), o + new double2(800, 1300));
            var levels = new Dictionary<long, float>();
            float first = Water.Build(With(small), Tile(100, 3000), _ => 50f, levels).Lakes[0].Level;
            float again = Water.Build(With(small), Tile(100, 3000), _ => 50f + Water.LakeLift - Water.BedDepth, levels).Lakes[0].Level;
            Assert.AreEqual(50f + Water.LakeLift, first, 1e-5f);
            Assert.AreEqual(first, again, "LowerBeds put the ground under the water: the level stays");
            Assert.AreEqual(49f + Water.LakeLift, Water.Build(With(small), Tile(100, 3000), _ => 49f).Lakes[0].Level, 1e-5f, "without levels: as before");
        }

        [Test]
        public void LowerBedsPutsTheGroundInsideALakeUnderItsWater()
        {
            // A 9 × 9 grid 10 m apart at 101 m; a lake (level 100.25) built by the tile to the west reaches 40 m into it.
            const int n = 9;
            var origin = new Utm33(100 * S, 3000 * S);
            var heights = new NativeArray<float>(n * n, Allocator.Temp);
            for (int k = 0; k < heights.Length; k++) heights[k] = 101f;
            heights[4 * n + 1] = 99f;   // already deeper: stays
            var west = new WaterBodies { Origin = new Utm33(99 * S, 3000 * S) };
            west.Lakes.Add(new WaterBodies.Lake
            {
                Ring = new List<float2> { new float2(S - 100, 15), new float2(S + 45, 15), new float2(S + 45, 65), new float2(S - 100, 65) },
                Level = 100.25f, Min = new float2(S - 100, 15), Max = new float2(S + 45, 65),
            });
            int lowered = Water.LowerBeds(new List<WaterBodies> { new WaterBodies { Origin = origin }, west }, heights, n, 10f, origin);
            Assert.AreEqual(5 * 5 - 1, lowered, "columns 0-4, rows 2-6, but the deeper sample");
            Assert.AreEqual(100.25f - Water.BedDepth, heights[2 * n + 0], 1e-5f);
            Assert.AreEqual(100.25f - Water.BedDepth, heights[6 * n + 4], 1e-5f);
            Assert.AreEqual(99f, heights[4 * n + 1], "deeper ground stays");
            Assert.AreEqual(101f, heights[1 * n + 0], "south of the outline: unchanged");
            Assert.AreEqual(101f, heights[4 * n + 5], "east of the outline: unchanged");
            heights.Dispose();
        }

        /// <summary>Where the white water of a tile's river areas is drawn (UV.x over 2): the middles of its triangles, tile-local.</summary>
        static List<float2> WhiteWater(WaterBodies b, System.Func<Utm33, float> ground)
        {
            Water.BuildMeshes(b, ground, out _, out var rivers);
            var o = new List<float2>();
            if (rivers == null) return o;
            var v = rivers.vertices; var uv = rivers.uv; var t = rivers.triangles;
            for (int k = 0; k < t.Length; k += 3) if (uv[t[k]].x > 2f) { var m = (v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f; o.Add(new float2(m.x, m.z)); }
            return o;
        }

        [Test]
        public void SteepWaterComesFromAbove_AnOutlineUpTheRockIsTheBank()
        {
            // A river runs north through a gorge, over a 60 m fall at y 1000–1060; its outline (x 600–660) laps 40 m up the wall on the east side at y 500–600.
            var key = Tile(100, 3000); double e = 100 * S, n = 3000 * S;
            float Ground(Utm33 p)
            {
                float x = (float)(p.E - e), y = (float)(p.N - n);
                return 300f - 60f * math.saturate((y - 1000f) / 60f) + math.max(0f, x - 670f) * 2f;
            }
            var river = Lake(7, float.NaN, new double2(e + 600, n + 100), new double2(e + 660, n + 100), new double2(e + 660, n + 500), new double2(e + 720, n + 500), new double2(e + 720, n + 600),
                new double2(e + 660, n + 600), new double2(e + 660, n + 1900), new double2(e + 600, n + 1900));
            river.Water = "river";
            var b = Water.Build(With(river), key, Ground);
            var white = WhiteWater(b, Ground);
            Assert.IsTrue(white.Exists(p => p.y > 1000 && p.y < 1060), "the fall is white water");
            Assert.IsFalse(white.Exists(p => p.y < 700), "the wall beside the river is not");
            // The same with a named fall whose bed is narrower than the outline: all of it is that fall's to draw.
            b.Falls.Add((new float2(610, 1000), new float2(610, 1060), 5f));
            Assert.AreEqual(0, WhiteWater(b, Ground).Count, "the named fall draws its water alone");
        }

        [Test]
        public void NoFlatSquareOfRiverOverANamedFall_ThePoolStays()
        {
            // 5 m of drop in 16 m at y 1000–1032: calm by the map's river, but in a named fall's bed.
            var key = Tile(100, 3000); double e = 100 * S, n = 3000 * S;
            float Ground(Utm33 p) => 300f - 20f * math.saturate(((float)(p.N - n) - 1000f) / 64f);
            var river = Lake(8, float.NaN, new double2(e + 600, n + 100), new double2(e + 640, n + 100), new double2(e + 640, n + 1900), new double2(e + 600, n + 1900));
            river.Water = "river";
            var b = Water.Build(With(river), key, Ground);
            bool Calm(float y)
            {
                Water.BuildMeshes(b, Ground, out var lakes, out _);
                var v = lakes.vertices; var t = lakes.triangles;
                for (int k = 0; k < t.Length; k += 3) { var m = (v[t[k]] + v[t[k + 1]] + v[t[k + 2]]) / 3f; if (math.abs(m.z - y) < 8f) return true; }
                return false;
            }
            Assert.IsTrue(Calm(1032), "without a named fall the river is drawn there");
            b.Falls.Add((new float2(620, 990), new float2(620, 1100), 12f));
            Assert.IsFalse(Calm(1032), "the fall draws its own water");
            Assert.IsTrue(Calm(1090), "the pool at its foot stays");
            Assert.IsTrue(Calm(900), "and the river above");
        }

        /// <summary>A road along N = 3000 tiles + 1 200 m, 5 m up, with a point each 20 m.</summary>
        sealed class Road : IRoadQuery
        {
            const double N = 3000 * S + 1200;
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double d = math.abs(p.N - N);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, N), Tangent = new double2(1, 0), Half = 3f, RoadY = 5f };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => math.abs(p.N - N) <= limit;
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { for (double e = p.E - radius; e <= p.E + radius; e += 20) if (math.abs(p.N - N) <= radius) output.Add(new Utm33(e, N)); }
            public double CellSize => 48;
        }

        [Test]
        public void TheWaterBuiltInStepsIsTheSameAsInOne()
        {
            // 75-80 ms in one frame on a phone (Rv 27, 2027-01-01): in steps, the same water.
            var key = Tile(100, 3000); var o = key.Origin;
            Features F()
            {
                var f = With(BigLake());
                for (int k = 0; k < 8; k++) f.Areas.Add(Lake(50 + k, float.NaN, new double2(o.E + 30 + k * 50, o.N + 1180), new double2(o.E + 60 + k * 50, o.N + 1180), new double2(o.E + 60 + k * 50, o.N + 1230), new double2(o.E + 30 + k * 50, o.N + 1230)));
                for (int k = 0; k < 8; k++) f.Waterways.Add(new Waterway { Kind = k % 2 == 0 ? "stream" : "river", Points = { o + new double2(25 + k * 50, 100), o + new double2(25 + k * 50, 1900) } });
                return f;
            }
            float Ground(Utm33 p) => 8f + (float)((p.N - o.N) * 0.001);
            var whole = Water.Build(F(), key, Ground, new Dictionary<long, float>(), new Road());
            WaterBodies parts = null; int steps = 0;
            for (var s = Water.BuildSteps(F(), key, Ground, new Dictionary<long, float>(), new Road(), w => parts = w, -1); s.MoveNext(); steps++) Assert.IsNull(parts, "handed over at the end only");
            Assert.Greater(steps, 40, "a step for each lake and river, and again for the roads by them");
            Assert.Greater(whole.Lakes.Count, 8); Assert.Greater(whole.Rivers.Count, 8);
            Assert.IsTrue(whole.Lakes.Exists(l => l.Level < 8f), "the road lowers the ponds beside it, or this tests nothing of it");
            Assert.IsTrue(Water.SameLakes(whole, parts)); Assert.IsTrue(Water.SameRivers(whole, parts));
            for (int i = 0; i < whole.Lakes.Count; i++) CollectionAssert.AreEqual(whole.Lakes[i].Ring, parts.Lakes[i].Ring);
        }

        [Test]
        public void TheBedOfARaggedLakeIsWhatLiesInsideItsOutline()
        {
            // Each edge looks only at the grid rows it passes (2027-01-01): the same ground as asking every point.
            const int n = 65; var origin = new Utm33(100 * S, 3000 * S); var lake = new WaterBodies { Origin = new Utm33(99 * S, 3000 * S) };
            var rng = new Unity.Mathematics.Random(7); var ring = new List<float2>(); float2 lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 900; k++) { float a = k * 2f * math.PI / 900f, d = rng.NextFloat(90f, 260f); ring.Add(new float2(S + 300f + d * math.cos(a), 320f + d * math.sin(a))); lo = math.min(lo, ring[k]); hi = math.max(hi, ring[k]); }
            ring.Add(new float2(S + 560f, 320f)); ring.Add(new float2(S + 560f, 330f)); hi = math.max(hi, ring[ring.Count - 1]);   // points and an edge on the grid's own lines
            lake.Lakes.Add(new WaterBodies.Lake { Ring = ring, Level = 50f, Min = lo, Max = hi });
            var heights = new NativeArray<float>(n * n, Allocator.Temp); for (int i = 0; i < heights.Length; i++) heights[i] = 60f;
            int changed = Water.LowerBeds(new List<WaterBodies> { lake }, heights, n, 10f, origin), inside = 0, wrong = 0;
            for (int r = 0; r < n; r++)
                for (int c = 0; c < n; c++)
                {
                    bool wet = Geometry2D.PointInRing(new float2(S + c * 10f, r * 10f), ring); if (wet) inside++;
                    if (wet != (heights[r * n + c] < 55f)) wrong++;
                }
            heights.Dispose();
            Assert.Greater(inside, 500); Assert.LessOrEqual(wrong, 2, "but for a point on the outline itself"); Assert.LessOrEqual(math.abs(changed - inside), 2);
        }
    }
}
