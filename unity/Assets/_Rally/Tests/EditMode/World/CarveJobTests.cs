using System.Collections.Generic;
using NUnit.Framework;
using Rally.Core;
using Rally.World;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Rally.Tests.World
{
    /// <summary>corridor.test.mjs "carveProfile keeps the carriageway exact", on the Burst job (the compute twin follows the same rule).</summary>
    public class CarveJobTests
    {
        const int N = 81; const float Cell = 2f;
        static float Ground(float x) => 50 + 0.8f * x;   // steep side slope across x

        static (NativeArray<float> heights, NativeArray<byte> mask, NativeArray<float> baseH) Run(params CarveSegment[] segs)
        {
            var baseH = new NativeArray<float>(N * N, Allocator.TempJob);
            for (int j = 0; j < N; j++) for (int i = 0; i < N; i++) baseH[j * N + i] = Ground(i * Cell);
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            var segsN = new NativeArray<CarveSegment>(segs, Allocator.TempJob);
            new CarveJob { N = N, CellM = Cell, Base = baseH, Segments = segsN, SegmentCount = segs.Length, Heights = heights, Mask = mask }.Schedule(N, 8).Complete();
            segsN.Dispose();
            return (heights, mask, baseH);
        }

        static float At(NativeArray<float> h, float x, float z) => h[(int)(z / Cell) * N + (int)(x / Cell)];

        [Test]
        public void StraightRoad_FlatBandExact_BlendMonotone_BeyondUntouched()
        {
            float half = 3.25f, cut = 8f;
            float flat = RoadConstants.FlatHalf(half), shoulder = RoadProfile.ShoulderFor(half, cut);   // 4.75 flat, blend to 8 m
            var seg = new CarveSegment { A = new float2(80, -10), B = new float2(80, 170), Ha = 114, Hb = 114, HalfWidth = flat, Shoulder = shoulder };
            var (h, mask, baseH) = Run(seg);
            try
            {
                Assert.AreEqual(114, At(h, 80, 80), 1e-5, "centre line at road height");
                Assert.AreEqual(114, At(h, 84, 80), 1e-5, "shoulder flat (4 m inside the flat band)");
                // Beyond the flat band every cell follows the shared earthwork rule (RoadProfile.Height): this road sits on a
                // 4–6 m embankment on the low side and in a cutting on the high side, so the earthwork runs out wider than the
                // class's terrace blend (FillRun / CutRun), then meets the ground with no step.
                for (float x = 60; x <= 100; x += 2)
                    Assert.AreEqual(RoadProfile.Height(114, Ground(x), math.abs(x - 80), flat, shoulder), At(h, x, 80), 1e-3, $"earthwork at x={x}");
                Assert.Less(At(h, 74, 80), 114, "the embankment falls away");
                Assert.Greater(At(h, 74, 80), Ground(74), "above the natural ground");
                Assert.AreEqual(Ground(64), At(h, 64, 80), 1e-4, "low side: the embankment toe meets the ground");
                Assert.AreEqual(Ground(96), At(h, 96, 80), 1e-4, "high side: the cutting meets the ground");
                Assert.AreEqual(Ground(160), At(h, 160, 80), 0, "untouched far away");
                // Monotone blend: from the ribbon edge out on the low side the height never rises.
                float prev = At(h, 76, 80);
                for (float x = 74; x >= 66; x -= 2) { float v = At(h, x, 80); Assert.LessOrEqual(v, prev + 1e-5, $"x={x}"); prev = v; }
                Assert.AreEqual(255, mask[(80 / 2) * N + 80 / 2], "flat band mask");
                Assert.AreEqual(128, mask[(80 / 2) * N + 74 / 2], "blend mask");
                Assert.AreEqual(0, mask[(80 / 2) * N + 100 / 2], "untouched mask");
            }
            finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
        }

        [Test]
        public void NearestSegmentWins_AtACrossing()
        {
            var a = new CarveSegment { A = new float2(80, -10), B = new float2(80, 170), Ha = 114, Hb = 114, HalfWidth = 4.75f, Shoulder = 3.25f };
            var b = new CarveSegment { A = new float2(-10, 80), B = new float2(170, 80), Ha = 120, Hb = 120, HalfWidth = 4.75f, Shoulder = 3.25f };
            var (h, mask, baseH) = Run(a, b);
            try
            {
                Assert.AreEqual(120, At(h, 60, 82), 1e-5, "2 m from road B's centre, 20 m from A: B wins");
                Assert.AreEqual(114, At(h, 82, 60), 1e-5, "2 m from A, 20 m from B: A wins");
            }
            finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
        }

        /// <summary>
        /// Where a slip road (4.75 m band at 110 m) has left a wide road or a junction (114 m) and runs 8 m beside it, the higher line was the nearer one on part of its lane and gave it 4 m of ground (Ring 1, 59.90262, 10.75935). The
        /// lower road keeps the ground down over its whole band; the higher one keeps its own ground elsewhere; nothing is dug past the lower road's end.
        /// </summary>
        [TestCase(RoadBody.Body)]
        [TestCase(CarveSegment.Kerb)]
        public void ALowerRoadBesideAHigherLine_KeepsTheGroundDownOverItsBand(uint highFlags)
        {
            var low = new CarveSegment { A = new float2(80, 40), B = new float2(80, 170), Ha = 110, Hb = 110, HalfWidth = 4.75f, Shoulder = 3.25f, Flags = RoadBody.Body };
            var high = new CarveSegment { A = new float2(86, -10), B = new float2(86, 170), Ha = 114, Hb = 114, HalfWidth = 8f, Shoulder = 3.25f, Flags = highFlags };
            foreach (var order in new[] { new[] { low, high }, new[] { high, low } })
            {
                var (h, mask, baseH) = Run(order);
                try
                {
                    Assert.AreEqual(110, At(h, 80, 80), 1e-4, "the lower road's centre line"); Assert.AreEqual(110, At(h, 84, 80), 1e-4, "4 m out, nearer to the higher line: still its own height"); Assert.AreEqual(255, mask[(80 / 2) * N + 84 / 2], "and its flat band");
                    Assert.AreEqual(114, At(h, 88, 80), 1e-4, "the higher road keeps its ground"); Assert.AreEqual(114, At(h, 84, 20), 1e-4, "before the lower road begins nothing is dug");
                }
                finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
            }
        }

        /// <summary>
        /// A coarse tile's 8 m cells: a cell on the higher road's band 7 m from the lower road's line goes down too, else the ground slopes from it over the lower road's edge (Lienvegen, 60.66797, 10.36868: 57 cm of grass on
        /// the gravel). On a hillside without a road, and on 2 m cells, nothing more is dug.
        /// </summary>
        [Test]
        public void OnCoarseCells_AHigherRoadsBandGivesWayFurtherOut()
        {
            float Cell(float x, float cell, float ground, params CarveSegment[] segs)
            {
                var baseH = new NativeArray<float>(33 * 33, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = ground;
                var heights = new NativeArray<float>(33 * 33, Allocator.TempJob); var mask = new NativeArray<byte>(33 * 33, Allocator.TempJob); var segsN = new NativeArray<CarveSegment>(segs, Allocator.TempJob);
                try { new CarveJob { N = 33, CellM = cell, Base = baseH, Segments = segsN, SegmentCount = segs.Length, Heights = heights, Mask = mask }.Schedule(33, 8).Complete(); return heights[(int)(32 / cell) * 33 + (int)(x / cell)]; }
                finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segsN.Dispose(); }
            }
            CarveSegment Road(float x, float y) => new CarveSegment { A = new float2(x, 0), B = new float2(x, 64), Ha = y, Hb = y, HalfWidth = 4.8f, Shoulder = 3.25f, Flags = RoadBody.Body };
            CarveSegment low = Road(17, 110), high = Road(26, 112);
            // As far down as it must be for the drawn ground at the lower road's edge (CarveSegment.WideCap): that lies within the sunk band's 0.3 m.
            float beside = Cell(24, 8, 112, low, high); Assert.That(beside, Is.InRange(110f, 110.4f), "7 m from the lower road, on the higher one's band"); Assert.AreEqual(beside, Cell(24, 8, 112, high, low), 1e-3, "in either order");
            Assert.Less(math.lerp(Cell(16, 8, 112, low, high), beside, (17 + 2.8f - 16) / 8f), 110.3f, "the lower road's edge is clear");
            Assert.AreEqual(112, Cell(24, 2, 112, low, high), 1e-3, "2 m cells: the higher road keeps its ground");
            Assert.AreEqual(beside, Cell(24, 8, 112.4f, low, Road(26, 112.4f)), 1e-3, "any height"); Assert.AreEqual(110.4f, Cell(24, 8, 112, low, Road(26, 110.4f)), 1e-3, "a road only a little higher keeps its ground");
            Assert.AreEqual(Cell(24, 8, 112, low), Cell(24, 8, 112, low, Road(200, 112)), 1e-5, "a hillside without a road: its own cut face, no shelf");
            // The coarse tiles' wider bands (TileWorld.CollectSegments) claim more, they keep no more down: a roundabout 16 m from a road 6 m lower had no ground under it and hung in the sky (Økern, 59.92715, 10.80000; 1 Jan 2027).
            CarveSegment Wide(CarveSegment c) { c.HalfWidth += CarveSegment.CoarseWiden; c.Flags |= CarveSegment.Widened; return c; }
            Assert.AreEqual(116, Cell(32, 8, 112, Wide(low), Wide(Road(33, 116))), 1e-3, "the ground under the higher road"); Assert.AreEqual(110, Cell(16, 8, 112, Wide(low), Wide(Road(33, 116))), 1e-3);
            Assert.AreEqual(beside, Cell(24, 8, 112, Wide(low), Wide(high)), 1e-3, "close beside it goes down as before");
            Assert.AreEqual(beside, Cell(24, 8, 112, Wide(low), Wide(high), Wide(Road(27, 114))), 1e-3, "of two higher roads over each other the lower one gives way too");
            // Outside a sharp corner a cell lies past the ends of both pieces and still goes down (59.83045, 10.42760); straight past a road's end, where a tube or a deck may begin, nothing is dug.
            CarveSegment Piece(float2 a, float2 b) { var c = Road(0, 110); c.A = a; c.B = b; return Wide(c); }
            Assert.Less(Cell(8, 8, 112, Piece(new float2(17, 0), new float2(17, 28)), Piece(new float2(17, 28), new float2(60, 28)), Wide(Road(8, 114))), 112f, "outside the corner");
            Assert.AreEqual(114, Cell(16, 8, 112, Piece(new float2(17, 0), new float2(17, 20)), Wide(Road(16, 114))), 1e-3, "12 m past the end");
        }

        /// <summary>
        /// A railway in a cutting on the coarse grid (1 Jan 2027, 59.94851, 10.91904: houses on walls of 8 m): the ground as it is drawn, straight between the 8 m heights, stays off the bed at any angle, and is back
        /// at its own height 16 m from the track, not 24. On a bank the same way round.
        /// </summary>
        [Test]
        public void ARailwaysCoarseCuttingIsNoWiderThanTheDrawnBedNeeds([Values(7.6f, 3f, -5f)] float ground)
        {
            const int M = 41; const float C = 8f, Half = 2.7f, Bed = 1.7f, Sink = RoadConstants.CarveMargin; var rnd = new Unity.Mathematics.Random(3); float worst = 0, beside = 0, old = 0; int n = 0, rings = 0;
            for (int q = 0; q < 60; q++)
            {
                float turn = rnd.NextFloat(math.PI), shift = rnd.NextFloat(C); var along = new float2(math.cos(turn), math.sin(turn)); var across = new float2(-along.y, along.x); var mid = new float2(160, 160) + across * shift;
                var seg = new CarveSegment { A = mid - along * 300, B = mid + along * 300, Ha = -Sink, Hb = -Sink, HalfWidth = Half, Shoulder = RoadProfile.FilletShoulder, Flags = CarveSegment.Path | CarveSegment.Fit };
                var wide = seg; wide.Flags = CarveSegment.Path; wide.HalfWidth += CarveSegment.CoarseWiden;
                var fit = Coarse(seg, M, C, ground, out var mask); var before = Coarse(wide, M, C, ground, out _);
                for (int k = 0; k < 120; k++)
                {
                    float s = rnd.NextFloat(-90, 90), u = rnd.NextFloat(-Bed, Bed); var on = mid + along * s + across * u; float h = Drawn(fit, M, C, on);
                    worst = math.max(worst, ground > 0 ? h : -Sink - h);
                    // As the landscape's rings draw it (Clipmap.DrawnHeight, TerrainClipmap VertexHeight), near by and some hundred metres off: a texel marked as the band's that stood over the bed showed in the 16 m triangles.
                    if (ground > 0) for (float cell = 4f; cell <= 16f; cell *= 2f) { Assert.Less(Clipmap.DrawnHeight(on, cell, p => Drawn(fit, M, C, p), p => Drawn(mask, M, C, p) / 255f), 0.1f, $"{cell} m triangles, turn {turn:0.00}, shift {shift:0.0}"); rings++; }
                    foreach (int side in new[] { -1, 1 }) { var off = mid + along * s + across * (side * 16f); beside += math.abs(ground - Drawn(fit, M, C, off)); old += math.abs(ground - Drawn(before, M, C, off)); n++; }
                }
            }
            Assert.Less(worst, ground > 0 ? 0.1f : 0.35f, "over the bed's ground, or on a bank under the sunk ground (the bed's skirt covers it)"); Assert.Less(beside / n, 0.16f * math.abs(ground) + 0.1f, "16 m from the track"); Assert.Greater(old, 2f * beside, "the wide band, for comparison"); if (ground > 0) Assert.AreEqual(3 * 60 * 120, rings);
        }

        static float[] Coarse(CarveSegment seg, int n, float cell, float ground, out float[] mask)
        {
            var baseH = new NativeArray<float>(n * n, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = ground;
            var heights = new NativeArray<float>(n * n, Allocator.TempJob); var m = new NativeArray<byte>(n * n, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(new[] { seg }, Allocator.TempJob);
            try
            {
                new CarveJob { N = n, CellM = cell, Base = baseH, Segments = segs, SegmentCount = 1, Heights = heights, Mask = m }.Schedule(n, 8).Complete();
                mask = new float[n * n]; for (int i = 0; i < mask.Length; i++) mask[i] = m[i]; return heights.ToArray();
            }
            finally { baseH.Dispose(); heights.Dispose(); m.Dispose(); segs.Dispose(); }
        }
        static float Drawn(float[] h, int n, float cell, float2 p)
        {
            float2 f = p / cell; int2 i = (int2)math.floor(f); f -= i; int k = i.y * n + i.x;
            return math.lerp(math.lerp(h[k], h[k + 1], f.x), math.lerp(h[k + n], h[k + n + 1], f.x), f.y);
        }

        /// <summary>A house plot beside the track does not bring the ground back onto the bed, and a second, lower track keeps its own.</summary>
        [Test]
        public void TwoTracksAndAHousePlot_TheGroundStaysOffBothBeds()
        {
            const int M = 41; const float C = 8f;
            CarveSegment Track(float x, float y) => new CarveSegment { A = new float2(x, -50), B = new float2(x, 400), Ha = y, Hb = y, HalfWidth = 2.7f, Shoulder = RoadProfile.FilletShoulder, Flags = CarveSegment.Path | CarveSegment.Fit };
            var plot = new CarveSegment { A = new float2(172, 160), B = new float2(180, 160), Ha = 6, Hb = 6, HalfWidth = 5, Shoulder = 6, Flags = CarveSegment.House };
            var baseH = new NativeArray<float>(M * M, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = 6;
            var heights = new NativeArray<float>(M * M, Allocator.TempJob); var mask = new NativeArray<byte>(M * M, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(new[] { Track(156, 0), Track(161, -1), plot }, Allocator.TempJob);
            try
            {
                new CarveJob { N = M, CellM = C, Base = baseH, Segments = segs, SegmentCount = 3, Heights = heights, Mask = mask }.Schedule(M, 8).Complete(); var h = heights.ToArray();
                for (float z = 140; z < 180; z += 0.5f) for (float u = -1.7f; u <= 1.7f; u += 0.85f) { Assert.Less(Drawn(h, M, C, new float2(156 + u, z)), 0.45f); Assert.Less(Drawn(h, M, C, new float2(161 + u, z)), -0.55f); }
                Assert.Greater(Drawn(h, M, C, new float2(180, 160)), 5f, "the plot's far side is not dug");
            }
            finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segs.Dispose(); }
        }

        /// <summary>A house's level ground gives way on a bed's own band only, not up to a cell outside it, where the bed merely limits how high the ground may be.</summary>
        [Test]
        public void AHousePlotBesideATrack_StaysLevelOutsideTheBand()
        {
            const int M = 41; const float C = 8f;
            var track = new CarveSegment { A = new float2(157.8f, -50), B = new float2(157.8f, 400), Ha = 5, Hb = 5, HalfWidth = 2.7f, Shoulder = RoadProfile.FilletShoulder, Flags = CarveSegment.Path | CarveSegment.Fit };
            var plot = new CarveSegment { A = new float2(172, 160), B = new float2(180, 160), Ha = 4, Hb = 4, HalfWidth = 5, Shoulder = 6, Flags = CarveSegment.House };
            var baseH = new NativeArray<float>(M * M, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = 6;
            var heights = new NativeArray<float>(M * M, Allocator.TempJob); var mask = new NativeArray<byte>(M * M, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(new[] { track, plot }, Allocator.TempJob);
            try
            {
                new CarveJob { N = M, CellM = C, Base = baseH, Segments = segs, SegmentCount = 2, Heights = heights, Mask = mask }.Schedule(M, 8).Complete(); float At(int x) => heights[20 * M + x];
                Assert.AreEqual(4, At(21), 1e-4, "168: 7.5 m from the bed's edge, on the plot"); Assert.AreEqual(5, At(20), 0.35f, "160: on the bed");
            }
            finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segs.Dispose(); }
        }

        /// <summary>A railway runs into a tunnel: the hill begins behind the mouth, and none of its slope lies on the bed before it (Hovedbanen, 59.90640, 10.79472; 1 January 2027: both beds covered).</summary>
        [Test]
        public void TheHillOverARailwayTunnelLeavesTheBedBeforeItsMouthFree([Values(157.8f, 160f, 163.1f)] float x, [Values(160f, 163f, 166.5f)] float mouth)
        {
            const int M = 41; const float C = 8f;
            CarveSegment Edge(float2 a, float2 b) => new CarveSegment { A = a, B = b, Ha = 50, Hb = 50, HalfWidth = 2.5f, Shoulder = RoadProfile.FilletShoulder, Flags = CarveSegment.Path | CarveSegment.Fit };   // the bed's drawn edge, 3.4 m wide
            var hill = new CarveSegment { A = new float2(x, mouth), B = new float2(x, mouth + 40), Ha = 50, Hb = 50, HalfWidth = 3.65f, Shoulder = RoadConstants.MaxEarthwork + 12, Flags = CarveSegment.TunnelOnly };
            var baseH = new NativeArray<float>(M * M, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = 62;
            var heights = new NativeArray<float>(M * M, Allocator.TempJob); var mask = new NativeArray<byte>(M * M, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(new[] { Edge(new float2(x - 1.7f, -50), new float2(x - 1.7f, mouth)), Edge(new float2(x - 1.7f, mouth), new float2(x + 1.7f, mouth)), Edge(new float2(x + 1.7f, mouth), new float2(x + 1.7f, -50)), hill }, Allocator.TempJob);
            try
            {
                new CarveJob { N = M, CellM = C, Base = baseH, Segments = segs, SegmentCount = 4, Heights = heights, Mask = mask }.Schedule(M, 8).Complete(); var h = heights.ToArray();
                for (float z = mouth - 30; z <= mouth; z += 0.5f) for (float u = -1.7f; u <= 1.7f; u += 0.85f) Assert.Less(Drawn(h, M, C, new float2(x + u, z)), 50.5f, $"on the bed {mouth - z} m before the mouth");
                Assert.AreEqual(62, Drawn(h, M, C, new float2(x, mouth + 17)), 1e-3, "the hill stands behind it");
            }
            finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segs.Dispose(); }
        }

        /// <summary>An open road in a cutting with another carriageway's tunnel beside it (Ring 3 at Storo, 59.93615, 10.78930; 1 January 2027): the hill over the tunnel stood on the road's edge, 11 m high, where the tunnel's line is the nearer one. The road's own width stays free.</summary>
        [Test]
        public void TheHillOverATunnelBesideAnOpenRoadStaysOffTheRoad([Values(1f, 8f)] float cell, [Values(0u, RoadBody.Rock | RoadBody.Mouth)] uint cut)
        {
            int M = cell < 2 ? 81 : 21; const float road = 40, half = 9.8f; float tube = road - 14, wide = cell > 2.5f ? CarveSegment.CoarseWiden : 0f;
            var open = new CarveSegment { A = new float2(road, -50), B = new float2(road, 250), Ha = 50, Hb = 50, HalfWidth = half + wide, Shoulder = RoadConstants.MaxEarthwork, Flags = RoadBody.Body | cut | (wide > 0 ? CarveSegment.Widened : 0u) };
            var under = new CarveSegment { A = new float2(tube, -50), B = new float2(tube, 250), Ha = 50.5f, Hb = 50.5f, HalfWidth = 6.9f, Shoulder = RoadConstants.MaxEarthwork + wide, Flags = CarveSegment.TunnelOnly };
            var baseH = new NativeArray<float>(M * M, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = 61;
            var heights = new NativeArray<float>(M * M, Allocator.TempJob); var mask = new NativeArray<byte>(M * M, Allocator.TempJob); var segs = new NativeArray<CarveSegment>(new[] { open, under }, Allocator.TempJob);
            try
            {
                new CarveJob { N = M, CellM = cell, Base = baseH, Segments = segs, SegmentCount = 2, Heights = heights, Mask = mask }.Schedule(M, 8).Complete(); var h = heights.ToArray();
                for (float x = road - half + RoadConstants.CarveApron; x <= road + half - RoadConstants.CarveApron; x += 0.5f) Assert.Less(Drawn(h, M, cell, new float2(x, 40)), 50.35f, $"on the road, {x - road} m from its middle");
                Assert.AreEqual(61, Drawn(h, M, cell, new float2(tube - 2, 40)), 1e-3, "the hill stands over the tunnel");
            }
            finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segs.Dispose(); }
        }

        /// <summary>
        /// A small road on a steep slope on the coarse grid (59.97443, 10.64687; 1 Jan 2027): the band 12 m wider dug a shelf of 16 m into the slope above it, 8 m deep, a closed pit where a higher road holds the ground beside it. Above the
        /// road there is its own cut face now, as low as the cell must be for the road's edge, and the natural ground past it; on the side where the ground lies lower nothing changes.
        /// </summary>
        [Test]
        public void OnCoarseCells_ACuttingIsNoWiderThanTheRoadNeeds()
        {
            (float h, byte mask) Cell(float x, float ground, uint more = 0)
            {
                var baseH = new NativeArray<float>(33 * 33, Allocator.TempJob); for (int i = 0; i < baseH.Length; i++) baseH[i] = ground;
                var heights = new NativeArray<float>(33 * 33, Allocator.TempJob); var mask = new NativeArray<byte>(33 * 33, Allocator.TempJob);
                var segs = new NativeArray<CarveSegment>(new[] { new CarveSegment { A = new float2(17, 0), B = new float2(17, 64), Ha = 110, Hb = 110, HalfWidth = 4.8f + CarveSegment.CoarseWiden, Shoulder = 3.25f, Flags = RoadBody.Body | CarveSegment.Widened | more } }, Allocator.TempJob);
                try { new CarveJob { N = 33, CellM = 8, Base = baseH, Segments = segs, SegmentCount = 1, Heights = heights, Mask = mask }.Schedule(33, 8).Complete(); int k = 4 * 33 + (int)(x / 8); return (heights[k], mask[k]); }
                finally { baseH.Dispose(); heights.Dispose(); mask.Dispose(); segs.Dispose(); }
            }
            Assert.AreEqual(110, Cell(16, 118).h, 1e-3, "the road"); Assert.AreEqual(255, Cell(16, 118).mask);
            var beside = Cell(24, 118); Assert.That(beside.h, Is.InRange(110f, 110.4f), "7 m from its line: the drawn ground at the road's edge stays under it");
            Assert.Less(math.lerp(110f, beside.h, (17 + 2.8f - 16) / 8f), 110.3f);
            Assert.That(Cell(8, 118).h, Is.InRange(110.5f, 112f), "9 m"); Assert.AreEqual(118, Cell(32, 118).h, 1e-3, "15 m: the slope as it is"); Assert.AreNotEqual(255, Cell(32, 118).mask, "not the road's band for the far rings");
            Assert.AreEqual(110, Cell(32, 104).h, 1e-3, "the lower side: a bank as before"); Assert.AreEqual(110, Cell(32, 118, RoadBody.Rock).h, 1e-3, "a tunnel's mouth as before");
        }

        // ---- the road body (Core/RoadBody, plan_20261212_embankment): a road segment with RoadBody.Body ----------------------------

        const int NB = 161; const float CellB = 0.25f;   // 40 m at 25 cm

        static float[] RunBody(System.Func<float, float, float> ground, params CarveSegment[] segs)
        {
            var baseH = new NativeArray<float>(NB * NB, Allocator.TempJob);
            for (int j = 0; j < NB; j++) for (int i = 0; i < NB; i++) baseH[j * NB + i] = ground(i * CellB, j * CellB);
            var heights = new NativeArray<float>(NB * NB, Allocator.TempJob);
            var mask = new NativeArray<byte>(NB * NB, Allocator.TempJob);
            var segsN = new NativeArray<CarveSegment>(segs, Allocator.TempJob);
            try
            {
                new CarveJob { N = NB, CellM = CellB, Base = baseH, Segments = segsN, SegmentCount = segs.Length, Heights = heights, Mask = mask }.Schedule(NB, 8).Complete();
                var result = new float[NB * NB * 2];
                for (int k = 0; k < NB * NB; k++) { result[k] = heights[k]; result[NB * NB + k] = mask[k]; }
                return result;
            }
            finally { segsN.Dispose(); baseH.Dispose(); heights.Dispose(); mask.Dispose(); }
        }

        /// <summary>
        /// Where the rock cut by a tunnel's mouth ends and the soil's begins no fin of rock stands between the two (Fløyfjelltunnelen, 60.41472, 5.32285; 1 January 2027); a road beside, higher up, is not dug away by it.
        /// </summary>
        [Test]
        public void TheRockCutByAMouthGoesOverIntoTheSoilsWithoutAFin()
        {
            CarveSegment Piece(int i, uint more) => new CarveSegment { A = new float2(8 + 0.1f * i, 5 * i), B = new float2(8 + 0.1f * (i + 1), 5 * i + 5), Ha = 100, Hb = 100, HalfWidth = 5, Shoulder = 3, Flags = RoadBody.Body | RoadBody.Ditches | more };
            float[] Cut(bool join) { var l = new List<CarveSegment>(); for (int i = -1; i < 9; i++) l.Add(Piece(i, (i < 4 ? RoadBody.Rock : 0u) | (join ? RoadBody.Mouth : 0u))); return RunBody((x, z) => 108 + 0.3f * (x - 13), l.ToArray()); }
            float Fin(float[] h) { float most = 0; for (float x = 15; x < 24; x += 0.5f) for (float z = 8; z < 32; z += 0.5f) for (float o = 0.5f; o <= 3; o += 0.5f) most = math.max(most, AtB(h, x, z) - AtB(h, x + o, z)); return most; }
            Assert.Greater(Fin(Cut(false)), 2, "the fin was there (else this shows nothing)"); Assert.Less(Fin(Cut(true)), 0.3f, "the ground never falls again away from the road");
            // The same road, rock, 9 m beside one that lies 6 m lower: it keeps its own verge.
            var upper = new CarveSegment { A = new float2(20, -5), B = new float2(20, 45), Ha = 106, Hb = 106, HalfWidth = 3, Shoulder = 2, Flags = RoadBody.Body | RoadBody.Rock | RoadBody.Mouth }; var lower = Piece(0, RoadBody.Mouth); lower.A = new float2(6, -5); lower.B = new float2(6, 45);
            var both = RunBody((x, z) => 108, lower, upper); var alone = RunBody((x, z) => 108, new CarveSegment { A = upper.A, B = upper.B, Ha = 106, Hb = 106, HalfWidth = 3, Shoulder = 2, Flags = RoadBody.Body | RoadBody.Mouth });
            Assert.AreEqual(106, AtB(both, 18, 20), 1e-3, "on the upper road"); for (float x = 24; x < 30; x += 0.5f) Assert.GreaterOrEqual(AtB(both, x, 20), AtB(alone, x, 20) - 1e-3, "no lower than its own cut in soil");
        }

        static float AtB(float[] r, float x, float z) => r[(int)math.round(z / CellB) * NB + (int)math.round(x / CellB)];
        static float MaskB(float[] r, float x, float z) => r[NB * NB + (int)math.round(z / CellB) * NB + (int)math.round(x / CellB)];

        /// <summary>A road along x = 10 (band 6 m: shoulder edge + apron), its terrace <paramref name="top"/>.</summary>
        static CarveSegment Road(float top, uint flags) => new CarveSegment
        {
            A = new float2(10, -10), B = new float2(10, 50), Ha = top, Hb = top, HalfWidth = 6f, Shoulder = 2f, Flags = flags,
        };

        [Test]
        public void DitchOnFlatGround_ShallowDitchBesideAMoundedRoad()
        {
            // A rural road on its 0.4 m mound over flat ground at 100 m: the band at 100.4, the 1:3 face down to the ground 1.2 m out, then
            // the shallow ditch cut 0.5 m into the natural ground (owner 2026-12-14): 1:3 in, 0.8 m of bottom at 99.5, 1:2 back up.
            var r = RunBody((x, z) => 100f, Road(100.4f, RoadBody.Body | RoadBody.Ditches));
            float z = 20f, e = 16f;
            Assert.AreEqual(100.4f, AtB(r, e, z), 1e-4f, "the band's edge (x = 16, the right side)");
            Assert.AreEqual(100.4f - 0.5f / 3f, AtB(r, e + 0.5f, z), 1e-4f, "the face 1:3");
            Assert.AreEqual(100f, AtB(r, e + 1.25f, z), 0.02f, "its toe at the ground");
            Assert.AreEqual(99.5f, AtB(r, e + 2.75f, z), 1e-4f, "the ditch bottom 0.5 m under the ground");
            Assert.AreEqual(99.5f, AtB(r, e + 3.5f, z), 1e-4f, "0.8 m of bottom");
            Assert.AreEqual(100f, AtB(r, e + 4.5f, z), 1e-4f, "back at the ground");
            Assert.AreEqual(100f, AtB(r, 30f, z), 0f, "then untouched");
            Assert.AreEqual(99.5f, AtB(r, 4f - 2.75f, z), 1e-4f, "the same ditch on the left");
            Assert.AreEqual(128, MaskB(r, e + 3f, z), "the ditch is the body's (mask 128)");
            Assert.AreEqual(0, MaskB(r, 30f, z), "natural ground beyond");
            // Without the ditch bits: the face down to the ground, nothing below it.
            r = RunBody((x, z2) => 100f, Road(100.4f, RoadBody.Body));
            Assert.AreEqual(100f, AtB(r, e + 3f, z), 1e-4f, "no ditch: the ground");
        }

        [Test]
        public void StreamBesideARoad_TheFaceStaysAtTheNaturalGround()
        {
            // A road 2 m over flat ground (fill face 1:3 then 1:1.5, toe 5.25 m out) and a drawn stream running along it 3 m past the band:
            // over the stream (half 1 m + 1 m bank) the face is held at the natural ground; the band and the face elsewhere are unchanged.
            var road = Road(102f, RoadBody.Body);
            var stream = new CarveSegment { A = new float2(19, -10), B = new float2(19, 50), HalfWidth = 2f, Flags = RoadBody.Stream };
            var r = RunBody((x, z) => 100f, road, stream);
            float z = 20f;
            Assert.AreEqual(100f, AtB(r, 19f, z), 1e-5f, "over the stream: the natural ground");
            Assert.AreEqual(100f, AtB(r, 17.5f, z), 1e-5f, "on its bank too");
            Assert.AreEqual(102f - 0.25f, AtB(r, 16.75f, z), 1e-4f, "the face before the bank unchanged");
            Assert.AreEqual(102f, AtB(r, 16f, z), 1e-5f, "the band unchanged");
            Assert.AreEqual(102f - 1f / 3f, AtB(r, 3f, z), 1e-4f, "the other side unchanged");
            // A stream under the band (a culvert under the road) does not cut the road.
            var under = new CarveSegment { A = new float2(-10, 20), B = new float2(50, 20), HalfWidth = 2f, Flags = RoadBody.Stream };
            r = RunBody((x, z2) => 100f, road, under);
            Assert.AreEqual(102f, AtB(r, 10f, 20f), 1e-5f, "the road over its culvert");
            Assert.AreEqual(100f, AtB(r, 18f, 20f), 1e-5f, "beside it the stream's channel stays open");
        }

        [Test]
        public void EmbankmentIsPlanar_OneInThreeToTheKnee_OneInOneAndAHalfToTheToe()
        {
            // A road 5 m over flat ground (a fill): the face is planar (equal steps), knee at 1.5 m of height (4.5 m out), the toe at
            // 4.5 + 3.5 × 1.5 = 9.75 m. The old smoothstep would curve over the same span.
            var r = RunBody((x, z) => 95f, Road(100f, RoadBody.Body | RoadBody.Ditches));
            float z = 20f, e = 16f;
            float a = AtB(r, e + 1f, z), b = AtB(r, e + 2f, z), c = AtB(r, e + 3f, z);
            Assert.AreEqual(1f / 3f, a - b, 1e-4f, "1:3");
            Assert.AreEqual(a - b, b - c, 1e-4f, "a plane");
            Assert.AreEqual(98.5f, AtB(r, e + 4.5f, z), 1e-4f, "the knee");
            Assert.AreEqual(96f, AtB(r, e + 8.25f, z), 1e-4f, "1:1.5 below the knee");
            Assert.AreEqual(95f, AtB(r, e + 9.75f, z), 1e-4f, "the toe");
            Assert.AreEqual(95f, AtB(r, e + 11f, z), 0f, "beyond the toe: untouched");
            Assert.AreEqual(128, MaskB(r, e + 5f, z));
            // The fill side of a road on a slope: the same planar face, the toe where it meets the sloping ground.
            r = RunBody((x, z2) => 100f - 0.2f * (x - 10f), Road(100f, RoadBody.Body));   // falling 1:5 to the right
            for (float x = e + 0.5f; x < e + 4f; x += 0.5f)
                Assert.AreEqual(100f - (x - e) / 3f, AtB(r, x, z), 1e-4f, $"face at {x}");
        }

        [Test]
        public void NearestWinsAtACrossing_TheLowerInsideBothBands_RoadBodies()
        {
            var a = new CarveSegment { A = new float2(20, -10), B = new float2(20, 50), Ha = 100, Hb = 100, HalfWidth = 6f, Shoulder = 2f, Flags = RoadBody.Body | RoadBody.Ditches };
            var b = new CarveSegment { A = new float2(-10, 20), B = new float2(50, 20), Ha = 101, Hb = 101, HalfWidth = 6f, Shoulder = 2f, Flags = RoadBody.Body | RoadBody.Ditches };
            var r = RunBody((x, z) => 99f, a, b);
            Assert.AreEqual(101f, AtB(r, 5f, 21f), 1e-5f, "1 m from B's centre, 15 m from A: B's band");
            Assert.AreEqual(100f, AtB(r, 21f, 5f), 1e-5f, "1 m from A, 15 m from B: A's band");
            Assert.AreEqual(100f, AtB(r, 24f, 23f), 1e-5f, "inside both bands, nearer B: the lower road keeps its ground (CarveSegment.Keeps, owner 2026-12-27; B won here before)");
            Assert.AreEqual(100f, AtB(r, 23f, 25f), 1e-5f, "inside both bands, nearer A: A wins");
            // In the quadrant between them nothing is higher than either band.
            for (float x = 21f; x < 35f; x += 1f)
                for (float z = 21f; z < 35f; z += 1f)
                    Assert.LessOrEqual(AtB(r, x, z), 101f + 1e-4f, $"({x}, {z})");
        }

        [Test]
        public void AHousesLevelGroundFollowsTheHouse_AndLeavesTheRoadBesideItAlone()
        {
            // A block of 90 x 30 m along z on the steep slope (59.93633, 10.71782: a pit 7 m deep 42 m from its middle).
            var pad = Buildings.PadOf(new float2(60, 80), new float2(0, 1), 90, 30, Ground(60)); var other = Buildings.PadOf(new float2(60, 80), new float2(1, 0), 30, 90, Ground(60));
            Assert.AreEqual(pad.HalfWidth, other.HalfWidth); Assert.AreEqual(30, math.abs(other.A.y - 80), 1e-4, "along the longer side, whichever comes first");
            var (h, mask, baseH) = Run(pad);
            try
            {
                foreach (float z in new[] { 40f, 80f, 120f }) Assert.AreEqual(Ground(60), At(h, 60, z), 1e-4, "level under the house");
                Assert.AreEqual(Ground(72) - CarveSegment.HouseMost, At(h, 72, 80), 1e-4, "by the upper wall no pit"); Assert.AreEqual(Ground(48) + CarveSegment.HouseMost, At(h, 48, 80), 1e-4, "by the lower wall no mound");
                Assert.AreEqual(Ground(100), At(h, 100, 80), 1e-4, "the hill 40 m beside it stays");
            }
            finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
            // A narrow house whose wall stands 3 m from a road's band: the band's edge is nearer to the house's middle than to the road's.
            var road = new CarveSegment { A = new float2(80, -10), B = new float2(80, 170), Ha = Ground(80), Hb = Ground(80), HalfWidth = 8f, Shoulder = 2f, Flags = RoadBody.Body };
            (h, mask, baseH) = Run(road, Buildings.PadOf(new float2(66, 80), new float2(0, 1), 12, 6, Ground(66)));
            try { Assert.AreEqual(Ground(80), At(h, 72, 80), 1e-4, "the road's edge is not levelled to the house"); Assert.AreEqual(Ground(66), At(h, 68, 80), 1e-4, "the ground under the house is"); }
            finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
        }

        [Test]
        public void PadIsAFlatDiscWithASmoothRim()
        {
            var pad = new CarveSegment { A = new float2(80, 80), B = new float2(80, 80), Ha = 100, Hb = 100, HalfWidth = 18, Shoulder = 34 };
            var (h, mask, baseH) = Run(pad);
            try
            {
                Assert.AreEqual(100, At(h, 80, 80), 1e-5);
                Assert.AreEqual(100, At(h, 96, 80), 1e-5, "inside the 18 m radius");
                float d = 30; float t = RoadProfile.Smoothstep((d - 18) / 34);
                Assert.AreEqual(math.lerp(100, Ground(110), t), At(h, 110, 80), 1e-3, "terrain.js flattenPad blend");
                Assert.AreEqual(Ground(140), At(h, 140, 80), 1e-5, "beyond radius + blend");
            }
            finally { h.Dispose(); mask.Dispose(); baseH.Dispose(); }
        }
    }
}
