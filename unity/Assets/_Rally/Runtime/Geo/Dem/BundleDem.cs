using System;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// The coarse ground from the bundle's terrain cells (<see cref="BundleSource.DemCell"/>, bake/bake_terrain.py: Kartverket DTM 10
    /// averaged to 20.48 m, 0.5 m steps) instead of Kartverket's WCS, which took 18–44 s per coarse tile (2026-12-08). The 20.48 m
    /// surface is read bilinearly at the asked grid and given a generated detail (<see cref="Detail"/>): realistic, not real, and
    /// a fraction of the size of a finer model (owner, 2026-12-08: "the 1 m only along the route"). The 1 m tiles (asks finer than
    /// <see cref="FinestCellM"/>) come from the bundle's fine ground where it is baked (<see cref="FineBlock"/>, bake/bake_fine.py, 2026-12-22);
    /// the other 1 m tiles, and coarse tiles the bundle cannot answer (no bundle, no terrain baked, a cell abroad,
    /// a cell that failed) go to <c>inner</c> (KartverketDem) as before. A cell the bundle covers without a terrain file is
    /// open sea: 0, as Kartverket's nodata.
    /// Everything is a function of the world position only (the cells, the slope over a fixed reach, the noise), so a sample on
    /// a tile edge is the same in both tiles, and the road ground (RoadGround) reads the same heights as the world.
    /// </summary>
    public sealed class BundleDem : IDemSource
    {
        /// <summary>Asks with cells finer than this want the real 1 m model, not a 20 m one: the bundle's fine ground, else the inner source.</summary>
        public const float FinestCellM = 4f;
        /// <summary>A tile needing more cells than this (with its slope margin) goes to the inner source (no tile of the game does).</summary>
        public const int MaxCellsPerTile = 16;

        // ---- generated detail (tunables) -----------------------------------------------------------------------------------
        /// <summary>
        /// Noise octaves, metres: 40, 24 and 16 m, each half the weight of the one before. Finer than 16 m cannot show on the
        /// coarse tiles' 8 m samples (it would alias into per-sample grit); the 1 m tiles along the route carry the real detail.
        /// </summary>
        static readonly float[] Wavelengths = { 40f, 24f, 16f };
        /// <summary>Scales the octave sum (std ≈ 0.2) to ≈ ±1 at the 99th percentile.</summary>
        const float NoiseGain = 2f;
        /// <summary>Largest detail amplitude, metres, reached on slopes of <see cref="SlopeFull"/> and steeper.</summary>
        public const float MaxAmplitudeM = 1.2f;
        /// <summary>Slope (rise / run) of the 20.48 m surface below which the ground stays as it is (bog, lakes, fields: ~3°).</summary>
        public const float SlopeFlat = 0.05f;
        /// <summary>Slope from which the detail has its full amplitude (~35°).</summary>
        public const float SlopeFull = 0.7f;
        /// <summary>On very steep ground (31° → 50°) the noise turns ridged (1 − 2|n|): sharp crests, rounded hollows, like scree and rock.</summary>
        public const float RidgeFrom = 0.6f, RidgeFull = 1.2f;
        /// <summary>The ridged noise's mean (E|n| ≈ 0.325 after the gain), taken off so steep ground is not lifted on average.</summary>
        const float RidgeMean = 0.35f;
        /// <summary>No detail at or below this height (the sea at 0, so coasts stay flat), full detail <see cref="ShoreRampM"/> above it.</summary>
        public const float SeaLevelM = 0.5f, ShoreRampM = 2f;
        /// <summary>The slope is the central difference over ± this many metres (whole samples of the asked grid, at least one).</summary>
        public const float SlopeReachM = 16f;
        const int BandRows = 32;

        readonly BundleSource bundle;
        readonly IDemSource inner;

        public BundleDem(BundleSource bundle, IDemSource inner) { this.bundle = bundle; this.inner = inner; }

        public async Task<HeightGrid> Fetch(Bounds25833 bounds, float cellM, CancellationToken ct, ProgressCallback progress = null)
        {
            if (bundle == null) return await inner.Fetch(bounds, cellM, ct, progress);
            if (cellM < FinestCellM) return await Fine(bounds, cellM, ct) ?? await inner.Fetch(bounds, cellM, ct, progress);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            int n = (int)Math.Round(bounds.Width / cellM) + 1;
            int m = Math.Max(1, (int)Math.Round(SlopeReachM / cellM));
            const double C = BundleSource.CellSize;
            // The cells under the samples (core) and those the slope margin reaches into (a neighbour that cannot answer is
            // replaced by the nearest core cell: only the slope near that edge differs, and that edge then borders Kartverket's tiles).
            double e0 = bounds.MinE, n0 = bounds.MinN, e1 = e0 + (n - 1) * (double)cellM, n1 = n0 + (n - 1) * (double)cellM;
            // A sample on a cell edge is in both cells (shared edges), so a tile ending on one needs only the cell west / south of
            // it: floor() there sent the 7 edge tiles of a baked cell to the WCS whenever its east or north neighbour was not baked.
            long ci0 = (long)Math.Floor(e0 / C), ci1 = Math.Max(ci0, (long)Math.Ceiling(e1 / C) - 1);
            long cj0 = (long)Math.Floor(n0 / C), cj1 = Math.Max(cj0, (long)Math.Ceiling(n1 / C) - 1);
            long oi0 = (long)Math.Floor((e0 - m * cellM) / C), oi1 = (long)Math.Floor((e1 + m * cellM) / C);
            long oj0 = (long)Math.Floor((n0 - m * cellM) / C), oj1 = (long)Math.Floor((n1 + m * cellM) / C);
            int w = (int)(oi1 - oi0 + 1), h = (int)(oj1 - oj0 + 1);
            if (w * h > MaxCellsPerTile) return await inner.Fetch(bounds, cellM, ct, progress);
            var asks = new Task<GtdmCell>[w * h];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++) asks[j * w + i] = bundle.DemCell(oi0 + i, oj0 + j);
            var patch = new Patch { I0 = oi0, J0 = oj0, W = w, H = h, CoreI0 = ci0, CoreI1 = ci1, CoreJ0 = cj0, CoreJ1 = cj1, Cells = new GtdmCell[w * h] };
            for (int k = 0; k < asks.Length; k++) patch.Cells[k] = await asks[k];
            for (long j = cj0; j <= cj1; j++)
                for (long i = ci0; i <= ci1; i++)
                    if (patch.Cells[(j - oj0) * w + (i - oi0)] == null) return await inner.Fetch(bounds, cellM, ct, progress);   // abroad, or a cell failed
            ct.ThrowIfCancellationRequested();

            var grid = new HeightGrid(n, cellM, bounds.Min);
            if (Unpacker.On)
            {
                bool done;
                try { done = await Unpacker.Coarse(grid, n, cellM, e0, n0, m, oi0, oj0, w, h, ci0, ci1, cj0, cj1, patch.Cells); ct.ThrowIfCancellationRequested(); }
                catch { grid.Dispose(); throw; }
                if (done)
                {
                    grid.Version++;
                    RallyLog.Info($"tile: DEM {n}×{n} from the bundle's terrain ({w * h} cells) in {watch.ElapsedMilliseconds} ms (worker){Sum(grid, e0, n0)}");
                    return grid;
                }
            }
            try { foreach (var c in patch.Cells) if (c != null) { c.Decode(); await WorkBudget.Slice(); } }
            catch (System.IO.InvalidDataException e)
            {
                grid.Dispose();
                RallyLog.Info($"tile: damaged terrain cell ({e.Message}); asking Kartverket");
                return await inner.Fetch(bounds, cellM, ct, progress);
            }
            catch { grid.Dispose(); throw; }

            // The 20.48 m surface on the grid plus the slope margin, then the grid with its detail, in row bands within the frame's
            // streaming budget (WorkBudget; the web build runs this on the main thread).
            int ne = n + 2 * m;
            var ext = new float[ne * ne];
            try
            {
                for (int r0 = 0; r0 < ne; r0 += BandRows)
                {
                    await WorkBudget.Slice();
                    ct.ThrowIfCancellationRequested();
                    long t0 = FrameProbe.Start();
                    for (int r = r0; r < Math.Min(ne, r0 + BandRows); r++)
                    {
                        double north = n0 + (r - m) * (double)cellM;
                        for (int c = 0; c < ne; c++) ext[r * ne + c] = patch.At(e0 + (c - m) * (double)cellM, north);
                    }
                    FrameProbe.Stop("dem.bundle", t0);
                }
                float slopeScale = 1f / (2 * m * cellM);
                for (int r0 = 0; r0 < n; r0 += BandRows)
                {
                    await WorkBudget.Slice();
                    ct.ThrowIfCancellationRequested();
                    long t0 = FrameProbe.Start();
                    for (int r = r0; r < Math.Min(n, r0 + BandRows); r++)
                    {
                        double north = n0 + r * (double)cellM;
                        int er = (r + m) * ne + m;
                        for (int c = 0; c < n; c++)
                        {
                            int k = er + c;
                            float gx = (ext[k + m] - ext[k - m]) * slopeScale, gy = (ext[k + m * ne] - ext[k - m * ne]) * slopeScale;
                            float slope = (float)Math.Sqrt(gx * gx + gy * gy);
                            grid[c, r] = ext[k] + Detail(e0 + c * (double)cellM, north, ext[k], slope);
                        }
                    }
                    FrameProbe.Stop("dem.detail", t0);
                }
            }
            catch { grid.Dispose(); throw; }
            grid.Version++;
            RallyLog.Info($"tile: DEM {n}×{n} from the bundle's terrain ({w * h} cells) in {watch.ElapsedMilliseconds} ms{Sum(grid, e0, n0)}");
            return grid;
        }

        /// <summary>With <c>&amp;probe</c>: the tile and a checksum of its heights' bits, so a drive with the worker and one without (<c>&amp;worker=0</c>) can be held against each other in the browser.</summary>
        static string Sum(HeightGrid g, double e, double n)
        {
            if (!FrameProbe.Enabled) return "";
            uint h = 2166136261u;
            for (int k = 0; k < g.Heights.Length; k++) h = unchecked((h ^ (uint)BitConverter.SingleToInt32Bits(g.Heights[k])) * 16777619u);
            return FormattableString.Invariant($" · sum {e:0}_{n:0} {h:x8}");
        }

        /// <summary>Can the bundle answer this 1 m tile without Kartverket (an outage there does not matter then)?</summary>
        public async Task<bool> HasFine(Bounds25833 bounds) => bundle != null && (await bundle.FineTile(bounds)).block != null;

        /// <summary>A 1 m tile from the bundle's fine ground; null where it is not baked.</summary>
        async Task<HeightGrid> Fine(Bounds25833 bounds, float cellM, CancellationToken ct)
        {
            if (cellM != 1f) return null;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var (block, col, row) = await bundle.FineTile(bounds);
            if (block == null) return null;
            if (Unpacker.On)
            {
                var made = new HeightGrid(2 * FineBlock.TileSamples - 1, cellM, bounds.Min);
                bool done;
                try { done = await Unpacker.Fine(made, block, col, row); ct.ThrowIfCancellationRequested(); }
                catch { made.Dispose(); throw; }
                if (done)
                {
                    made.Version++;
                    RallyLog.Info($"tile: DEM {made.N}×{made.N} from the bundle's fine ground in {watch.ElapsedMilliseconds} ms (worker){Sum(made, bounds.MinE, bounds.MinN)}");
                    return made;
                }
                made.Dispose();
            }
            await WorkBudget.Slice();
            ct.ThrowIfCancellationRequested();
            long t0 = FrameProbe.Start();
            var mm = block.Tile(col, row);
            FrameProbe.Stop("dem.fine", t0);
            var grid = new HeightGrid(2 * FineBlock.TileSamples - 1, cellM, bounds.Min);
            try { await FineBlock.Fill(mm, grid, ct); }
            catch { grid.Dispose(); throw; }
            RallyLog.Info($"tile: DEM {grid.N}×{grid.N} from the bundle's fine ground in {watch.ElapsedMilliseconds} ms{Sum(grid, bounds.MinE, bounds.MinN)}");
            return grid;
        }

        /// <summary>The cells a tile reads, (I0, J0) the south-west one; null where the bundle cannot answer (outside the core only).</summary>
        sealed class Patch
        {
            public long I0, J0, CoreI0, CoreI1, CoreJ0, CoreJ1;
            public int W, H;
            public GtdmCell[] Cells;

            /// <summary>The 20.48 m surface at a world point: from the cell that holds it (cells share their edges).</summary>
            public float At(double e, double n)
            {
                const double C = BundleSource.CellSize;
                long i = (long)Math.Floor(e / C), j = (long)Math.Floor(n / C);
                var cell = Get(i, j);
                if (cell == null)
                {
                    i = Math.Max(CoreI0, Math.Min(CoreI1, i)); j = Math.Max(CoreJ0, Math.Min(CoreJ1, j));
                    cell = Get(i, j);
                }
                double perM = (cell.N - 1) / C;
                return cell.Bilinear((e - i * C) * perM, (n - j * C) * perM);
            }

            GtdmCell Get(long i, long j)
            {
                long a = i - I0, b = j - J0;
                return a < 0 || b < 0 || a >= W || b >= H ? null : Cells[b * W + a];
            }
        }

        /// <summary>
        /// The generated detail at a world point, metres, for the 20.48 m surface's height <paramref name="h"/> and slope there:
        /// <see cref="Wavelengths"/> octaves of gradient noise in world coordinates (the same on every visit and in every tile),
        /// scaled from 0 on flat ground (<see cref="SlopeFlat"/>) to <see cref="MaxAmplitudeM"/> on steep ground (<see cref="SlopeFull"/>),
        /// ridged on very steep ground, none at sea level.
        /// </summary>
        public static float Detail(double e, double n, float h, float slope)
        {
            if (h <= SeaLevelM || slope <= SlopeFlat) return 0f;
            float amp = MaxAmplitudeM * SmoothStep(SlopeFlat, SlopeFull, slope) * Math.Min(1f, (h - SeaLevelM) / ShoreRampM);
            float sum = 0f, weight = 1f, total = 0f;
            for (int o = 0; o < Wavelengths.Length; o++)
            {
                double inv = 1.0 / Wavelengths[o];
                sum += weight * Gradient(e * inv, n * inv, (uint)o + 1);
                total += weight;
                weight *= 0.5f;
            }
            float v = sum / total * NoiseGain;
            float ridged = SmoothStep(RidgeFrom, RidgeFull, slope);
            if (ridged > 0f) v += (1f - 2f * Math.Abs(v) - RidgeMean - v) * ridged;
            return amp * v;
        }

        static float SmoothStep(float a, float b, float x)
        {
            float t = Math.Max(0f, Math.Min(1f, (x - a) / (b - a)));
            return t * t * (3f - 2f * t);
        }

        /// <summary>2D gradient (Perlin) noise, about −1…1, on the integer lattice: hashed in integers, so exact at any world coordinate.</summary>
        static float Gradient(double x, double y, uint seed)
        {
            double fx = Math.Floor(x), fy = Math.Floor(y);
            long ix = (long)fx, iy = (long)fy;
            float tx = (float)(x - fx), ty = (float)(y - fy);
            float g00 = Dot(Hash(ix, iy, seed), tx, ty), g10 = Dot(Hash(ix + 1, iy, seed), tx - 1, ty);
            float g01 = Dot(Hash(ix, iy + 1, seed), tx, ty - 1), g11 = Dot(Hash(ix + 1, iy + 1, seed), tx - 1, ty - 1);
            float u = tx * tx * tx * (tx * (tx * 6 - 15) + 10), v = ty * ty * ty * (ty * (ty * 6 - 15) + 10);
            float a = g00 + (g10 - g00) * u, b = g01 + (g11 - g01) * u;
            return (a + (b - a) * v) * 1.4142f;
        }

        static float Dot(uint hash, float x, float y)
        {
            const float D = 0.70710678f;
            switch (hash & 7)
            {
                case 0: return x;
                case 1: return -x;
                case 2: return y;
                case 3: return -y;
                case 4: return (x + y) * D;
                case 5: return (-x + y) * D;
                case 6: return (x - y) * D;
                default: return (-x - y) * D;
            }
        }

        static uint Hash(long x, long y, uint seed)
        {
            uint h = unchecked((uint)x * 0x8da6b343u ^ (uint)y * 0xd8163841u ^ seed * 0xcb1ab31fu);
            h ^= h >> 16; h = unchecked(h * 0x7feb352du);
            h ^= h >> 15; h = unchecked(h * 0x846ca68bu);
            h ^= h >> 16;
            return h;
        }
    }
}
