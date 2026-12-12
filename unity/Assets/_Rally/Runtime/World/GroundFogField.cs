using System;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// Where ground fog can lie (tasks/ground_fog_20261211.md): one 256 × 256 texture of 32 m texels (8 km) around the car,
    /// built in steps from the loaded coarse tiles — the untouched DTM and the cover class LandcoverSplat wrote (OSM water and
    /// wetland, fields, NIBIO SR16 forest). Channels (RGBA half floats, read by Presentation GroundFog.shader):
    ///   R land source 0..1: bog 1, field and pasture 0.7, open land 0.45, forest and built-up land a little, and valley floors
    ///     (height under the mean within ~640 m: cold air pools there) up to 0.85;
    ///   G water source 0..1: lakes and rivers (OSM water), the sea (ground under 0.8 m); a frozen lake (TileWorld.FrozenLake,
    ///     Core/LakeIce) is snow-covered open land instead: no steam fog / frost smoke on the ice;
    ///   B the pool's base height − <see cref="OriginY"/>: the local floor (lowest ground within ~130 m, smoothed), so the fog
    ///     lies flat in a hollow and thins out up its sides; on water the lake's surface;
    ///   A the layer's thickness scale (m): 5 m over flat land and water, up to 24 m in a deep valley.
    /// The look does not depend on load order beyond what has loaded: unloaded ground is no source.
    /// </summary>
    public sealed class GroundFogField : IDisposable
    {
        public const int N = 256;
        public const float CellM = 32f;
        public const float SizeM = N * CellM;
        /// <summary>The field's corner snaps to this grid; it is rebuilt when the car is this far from its centre.</summary>
        public const double SnapM = 512, MoveM = 1024;
        const int RowsPerStep = 8;
        const float RetileSeconds = 15f;

        public Texture2D Texture { get; private set; }
        /// <summary>UTM corner (south-west) of the built texture.</summary>
        public Utm33 Min { get; private set; }
        /// <summary>Heights in B are relative to this (keeps half floats precise).</summary>
        public float OriginY { get; private set; }
        public bool Ready => Texture != null;
        /// <summary>The last build: total ms on the main thread, its longest step, steps, coarse tiles that took part.</summary>
        public float BuildMs { get; private set; }
        public float StepMaxMs { get; private set; }
        public int BuildSteps { get; private set; }
        public int TilesUsed { get; private set; }
        public int Builds { get; private set; }

        readonly float[] heights = new float[N * N];
        readonly byte[] classes = new byte[N * N];
        readonly ushort[] packed = new ushort[N * N * 4];
        readonly Work work = new Work(N);
        System.Collections.Generic.IEnumerator<bool> compose;
        int row = -1;            // building: the next row to sample (N: composing); -1 idle
        Utm33 buildMin;
        float buildMs, stepMax, lastBuildAt = -100f;
        int buildSteps, tileVersion = -1, builtVersion = -1;
        float buildIce = float.PositiveInfinity, builtIce = float.PositiveInfinity;   // TileWorld.LakeIceFrom at the build
        readonly System.Collections.Generic.HashSet<TileKey> used = new System.Collections.Generic.HashSet<TileKey>();

        /// <summary>A cover class the field has no data for (tile not loaded or its features not in yet).</summary>
        public const byte Unknown = 255;

        /// <summary>
        /// Every frame while fog is wanted: starts a build when there is none, when the car is <see cref="MoveM"/> from the centre,
        /// or when the coarse tiles inside the field have more heights/cover than at the last build or the frozen lakes changed
        /// (lowest frozen level moved 25 m or more; checked every 15 s); samples
        /// 8 rows a frame, then composes in a few steps (one filter a frame) and uploads.
        /// </summary>
        public void Step(TileWorld world, float3 carWorld, float now)
        {
            if (world == null) return;
            if (row < 0)
            {
                var car = FloatingOrigin.ToUtm(carWorld);
                var min = new Utm33(Math.Floor(car.E / SnapM) * SnapM - SizeM / 2, Math.Floor(car.N / SnapM) * SnapM - SizeM / 2);
                bool far = !Ready || Math.Abs(car.E - (Min.E + SizeM / 2)) > MoveM || Math.Abs(car.N - (Min.N + SizeM / 2)) > MoveM;
                if (!far && now - lastBuildAt < RetileSeconds) return;
                if (!far) min = Min;
                int version = TileVersion(world, min);
                lastBuildAt = now;
                if (!far && version == builtVersion && !IceMoved(world.LakeIceFrom, builtIce)) return;
                buildIce = world.LakeIceFrom;
                tileVersion = version;
                buildMin = min; row = 0; buildMs = 0; stepMax = 0; buildSteps = 0; used.Clear();
            }
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (row < N)
            {
                int end = Math.Min(N, row + RowsPerStep);
                for (; row < end; row++) SampleRow(world, row);
                if (row >= N) compose = ComposeSteps(heights, classes, N, CellM, work);
            }
            else if (compose != null)
            {
                if (!compose.MoveNext()) { compose = null; Pack(work.Out, packed); }   // the upload next frame
            }
            else
            {
                if (Texture == null)
                    Texture = new Texture2D(N, N, TextureFormat.RGBAHalf, false, true) { name = "GroundFogField", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                Texture.SetPixelData(packed, 0);
                Texture.Apply(false, false);
                Min = buildMin; OriginY = work.OriginY;
                row = -1; lastBuildAt = now; builtVersion = tileVersion; builtIce = buildIce; Builds++;
                TilesUsed = used.Count;
            }
            float ms = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            buildMs += ms; stepMax = Math.Max(stepMax, ms);
            buildSteps++;
            if (row < 0)
            {
                BuildMs = buildMs; StepMaxMs = stepMax; BuildSteps = buildSteps;
                RallyLog.Info(FormattableString.Invariant($"ground fog: field built around {Min.E + SizeM / 2:0},{Min.N + SizeM / 2:0} from {TilesUsed} coarse tiles, {BuildMs:0.0} ms in {BuildSteps} steps (longest {StepMaxMs:0.0} ms)"));
            }
        }

        /// <summary>The lowest frozen lake level moved by 25 m or more, or between none, some and every lake (±∞).</summary>
        static bool IceMoved(float now, float built) => now != built && !(Math.Abs(now - built) < 25f);

        /// <summary>Coarse tiles inside the field with heights, plus those with their cover too (a change starts a rebuild).</summary>
        static int TileVersion(TileWorld world, Utm33 min)
        {
            int v = 0;
            foreach (var t in world.Tiles.Values)
            {
                if (t.Key.Kind != TileKind.Coarse || !t.HasHeights) continue;
                var o = t.Key.Origin;
                if (o.E + t.Key.SizeM <= min.E || o.N + t.Key.SizeM <= min.N || o.E >= min.E + SizeM || o.N >= min.N + SizeM) continue;
                v += t.Cover.IsCreated ? 1001 : 1;
            }
            return v;
        }

        void SampleRow(TileWorld world, int j)
        {
            TerrainTile tile = null;
            TileKey key = default;
            double n = buildMin.N + (j + 0.5) * CellM;
            for (int i = 0; i < N; i++)
            {
                var p = new Utm33(buildMin.E + (i + 0.5) * CellM, n);
                var k = TileKey.At(TileKind.Coarse, p);
                if (tile == null || !k.Equals(key))
                {
                    key = k;
                    if (!world.Tiles.TryGetValue(k, out tile) || !tile.HasHeights || !tile.Base.IsCreated) tile = null;
                    else used.Add(k);
                }
                int idx = j * N + i;
                if (tile == null) { heights[idx] = float.NaN; classes[idx] = Unknown; continue; }
                heights[idx] = tile.SampleBase(p);
                byte c = Unknown;
                if (tile.Cover.IsCreated)
                {
                    const int res = TileWorld.SplatRes;
                    double cell = key.SizeM / res;
                    int ci = math.clamp((int)((p.E - key.Origin.E) / cell), 0, res - 1), cj = math.clamp((int)((p.N - key.Origin.N) / cell), 0, res - 1);
                    c = (byte)math.round(tile.Cover[cj * res + ci].b / (float)LandcoverSplat.ClassStep);
                    if (c == LandcoverSplat.Water && world.FrozenLake(p, out _)) c = LandcoverSplat.Open;   // ice under snow: land fog, no frost smoke
                }
                classes[idx] = c;
            }
        }

        /// <summary>The land source of a cover class (bog wettest and flattest; rock none).</summary>
        public static float ClassLand(byte cls) => cls switch
        {
            LandcoverSplat.Wetland => 1f,
            LandcoverSplat.Field => 0.7f,
            LandcoverSplat.Pasture => 0.7f,
            LandcoverSplat.Open => 0.45f,
            LandcoverSplat.Scrub => 0.35f,
            LandcoverSplat.Forest => 0.2f,
            LandcoverSplat.Residential => 0.2f,
            LandcoverSplat.Built => 0.1f,
            Unknown => 0.3f,
            _ => 0f,   // rock, water (G)
        };

        /// <summary>Valley-ness 0..1 from how far the ground lies under the mean around it: 5 m → 0, 60 m → 1.</summary>
        public static float Valley(float belowMean) => Smooth(5f, 60f, belowMean);

        /// <summary>Reusable buffers of one build (no garbage per build).</summary>
        public sealed class Work
        {
            public readonly float[] Hw, Water, Land, Valley, Mean, Floor, Tmp, Tmp2;
            public readonly double[] Sum;
            public readonly int[] Count;
            public readonly float4[] Out;
            public float OriginY;
            public Work(int n)
            {
                int c = n * n;
                Hw = new float[c]; Water = new float[c]; Land = new float[c]; Valley = new float[c]; Mean = new float[c]; Floor = new float[c];
                Tmp = new float[c]; Tmp2 = new float[c]; Sum = new double[(n + 1) * (n + 1)]; Count = new int[(n + 1) * (n + 1)]; Out = new float4[c];
            }
        }

        /// <summary>RGBA half floats of the composed field.</summary>
        public static void Pack(float4[] f, ushort[] rgba)
        {
            for (int k = 0; k < f.Length; k++)
            {
                rgba[k * 4] = Mathf.FloatToHalf(f[k].x); rgba[k * 4 + 1] = Mathf.FloatToHalf(f[k].y);
                rgba[k * 4 + 2] = Mathf.FloatToHalf(f[k].z); rgba[k * 4 + 3] = Mathf.FloatToHalf(f[k].w);
            }
        }

        /// <summary>
        /// The field from sampled heights (NaN = not loaded) and cover classes, n × n texels <paramref name="cellM"/> apart,
        /// row-major from the south-west, as floats (land, water, base − originY, thickness). Pure; for tests.
        /// </summary>
        public static float4[] Compose(float[] h, byte[] cls, int n, float cellM, out float originY)
        {
            var w = new Work(n);
            var steps = ComposeSteps(h, cls, n, cellM, w);
            while (steps.MoveNext()) { }
            originY = w.OriginY;
            return w.Out;
        }

        /// <summary>The compose in steps, one filter each (the field builds it over a few frames). Results in <paramref name="w"/>.</summary>
        public static System.Collections.Generic.IEnumerator<bool> ComposeSteps(float[] h, byte[] cls, int n, float cellM, Work w)
        {
            int count = n * n;
            // The origin height: the mean of the loaded ground.
            double sum = 0; int valid = 0;
            for (int k = 0; k < count; k++) if (!float.IsNaN(h[k])) { sum += h[k]; valid++; }
            float originY = w.OriginY = valid > 0 ? (float)(sum / valid) : 0f;
            if (valid == 0) { Array.Clear(w.Out, 0, count); yield break; }
            yield return true;

            // Water: OSM water (its DTM lies 0.5 m under the surface where the lake bed was lowered) and the sea under 0.8 m.
            for (int k = 0; k < count; k++)
            {
                w.Water[k] = 0f; w.Land[k] = 0f; w.Valley[k] = 0f;
                if (float.IsNaN(h[k])) { w.Hw[k] = float.NaN; continue; }
                bool lake = cls[k] == LandcoverSplat.Water;
                bool sea = !lake && h[k] < 0.8f && cls[k] != LandcoverSplat.Built && cls[k] != LandcoverSplat.Residential;
                w.Water[k] = lake || sea ? 1f : 0f;
                w.Hw[k] = lake ? h[k] + Water.BedDepth : h[k];
            }

            yield return true;
            // Valley-ness: the mean of the loaded ground within ~640 m (a summed-area table of sums and counts).
            BoxMean(w.Hw, n, Mathf.Max(1, Mathf.RoundToInt(640f / cellM)), w.Mean, w);
            yield return true;
            for (int k = 0; k < count; k++)
            {
                if (float.IsNaN(w.Hw[k])) continue;
                w.Valley[k] = Valley(w.Mean[k] - w.Hw[k]);
                w.Land[k] = w.Water[k] > 0 ? 0f : Mathf.Max(ClassLand(cls[k]), 0.85f * w.Valley[k]);
            }
            yield return true;

            // The pool's floor: the lowest ground within ~130 m, smoothed over as much again.
            int rf = Mathf.Max(1, Mathf.RoundToInt(128f / cellM));
            MinRows(w.Hw, n, rf, w.Tmp);
            yield return true;
            MinColumns(w.Tmp, n, rf, w.Tmp2);
            yield return true;
            BoxMean(w.Tmp2, n, rf, w.Floor, w);
            yield return true;
            // Soft edges (~64 m): fog spills a little over shores and field edges.
            BoxMean(w.Land, n, 2, w.Tmp, w); Array.Copy(w.Tmp, w.Land, count);
            BoxMean(w.Water, n, 2, w.Tmp, w); Array.Copy(w.Tmp, w.Water, count);
            yield return true;
            BoxMean(w.Valley, n, 2, w.Tmp, w); Array.Copy(w.Tmp, w.Valley, count);
            yield return true;
            for (int k = 0; k < count; k++)
            {
                float fl = float.IsNaN(w.Floor[k]) ? originY : w.Floor[k];
                w.Out[k] = new float4(Mathf.Clamp01(w.Land[k]), Mathf.Clamp01(w.Water[k]), fl - originY, 5f + 19f * Mathf.Clamp01(w.Valley[k]));
            }
        }

        /// <summary>Mean of the non-NaN values within a (2r+1)² box (NaN where none), into <paramref name="o"/>.</summary>
        static void BoxMean(float[] v, int n, int r, float[] o, Work w)
        {
            int m = n + 1;
            var s = w.Sum; var c = w.Count;
            for (int i = 0; i < m; i++) { s[i] = 0; c[i] = 0; s[i * m] = 0; c[i * m] = 0; }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float x = v[j * n + i];
                    bool ok = !float.IsNaN(x);
                    int a = (j + 1) * m + i + 1;
                    s[a] = (ok ? x : 0) + s[a - 1] + s[a - m] - s[a - m - 1];
                    c[a] = (ok ? 1 : 0) + c[a - 1] + c[a - m] - c[a - m - 1];
                }
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int i0 = Math.Max(0, i - r), i1 = Math.Min(n, i + r + 1), j0 = Math.Max(0, j - r), j1 = Math.Min(n, j + r + 1);
                    int cnt = c[j1 * m + i1] - c[j0 * m + i1] - c[j1 * m + i0] + c[j0 * m + i0];
                    o[j * n + i] = cnt > 0 ? (float)((s[j1 * m + i1] - s[j0 * m + i1] - s[j1 * m + i0] + s[j0 * m + i0]) / cnt) : float.NaN;
                }
        }

        /// <summary>Minimum along rows over ±r texels, ignoring NaN (NaN where nothing is loaded).</summary>
        static void MinRows(float[] v, int n, int r, float[] o) => MinPass(v, n, r, o, 1, 0);
        /// <summary>Minimum along columns over ±r texels, ignoring NaN.</summary>
        static void MinColumns(float[] v, int n, int r, float[] o) => MinPass(v, n, r, o, 0, 1);

        static void MinPass(float[] v, int n, int r, float[] o, int di, int dj)
        {
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    float best = float.PositiveInfinity;
                    for (int d = -r; d <= r; d++)
                    {
                        int ii = i + d * di, jj = j + d * dj;
                        if (ii < 0 || jj < 0 || ii >= n || jj >= n) continue;
                        float x = v[jj * n + ii];
                        if (x < best) best = x;   // NaN compares false: skipped
                    }
                    o[j * n + i] = float.IsPositiveInfinity(best) ? float.NaN : best;
                }
        }

        static float Smooth(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3f - 2f * t);
        }

        public void Dispose()
        {
            if (Texture != null) RallyObjects.Destroy(Texture);
            Texture = null;
        }
    }
}
