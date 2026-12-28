using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Core;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The mountains past the streamed world (tasks/plan_20261211_far_horizon.md): the near clipmap ends at 4 km, so from
    /// Venabygdsfjellet Rondane (34 km) was never drawn. The bundle's far tiles (bake_terrain.py --far: 64 km, 401² heights 163.84 m
    /// apart, <see cref="Rally.Geo.BundleSource.FarHeights"/>) fill a <see cref="Dim"/>² half-float heightmap around the car, addressed
    /// toroidally (sample g at texel g mod Dim, texture wrap = repeat), so moving the window rewrites only the tiles that came into
    /// it. It moves when the car is <see cref="MoveM"/> from its centre, so <see cref="Reach"/> is always inside it. Drawn by a
    /// second <see cref="Clipmap"/> (3 levels × 160 cells from 256 m) with <c>Rally/TerrainFar</c>: height minus the earth's curvature,
    /// colour from height, slope and latitude, sun, sky, URP fog and the terrain's height fog; no shadows. The texture's G is the
    /// glacier cover (<see cref="Rally.Geo.BundleSource.FarIce"/>, bake_farice.py; 0 where none), white all year as on the near terrain. Its pixels are discarded
    /// where the near clipmap draws (inside its square, where a tile is loaded), so it also fills the near ring's unloaded holes.
    /// </summary>
    public sealed class FarTerrain : IDisposable
    {
        /// <summary>Sample spacing of the far tiles (8 cell samples of 20.48 m).</summary>
        public const float Spacing = 163.84f;
        /// <summary>Samples from one far tile's origin to the next (401 per tile, edges shared).</summary>
        public const int TileSpan = 400;
        /// <summary>Heightmap side in samples: 125.8 km.</summary>
        public const int Dim = 768;
        /// <summary>The window moves (re-centres on the car) when the car is this many metres from its centre along E or N.</summary>
        public const float MoveM = 6000f;
        /// <summary>Distance from the car that is always inside the window: 56.9 km.</summary>
        public const float Reach = Dim / 2 * Spacing - MoveM;
        /// <summary>The camera's far clip while the far terrain draws (was 12 km).</summary>
        public const float FarClip = 64000f;
        /// <summary>Metres over which the loaded ground, roads and solids blend into the far terrain next to a coarse tile not loaded
        /// (TerrainGround.hlsl EdgeBlend; the NEAR edge, 2026-12-17).</summary>
        public const float EdgeBand = 100f;
        /// <summary>Decoded tiles kept (643 kB each: height and glacier cover as half floats): a window touches at most 3 × 3.</summary>
        public const int MaxTiles = 12;
        /// <summary>Height of a sample with no data (abroad, a failed tile, not loaded yet); the shader clips below −1000 m.</summary>
        public const float MissingHeight = -10000f;
        /// <summary>Earth radius and the refraction coefficient for the curvature drop d² (1 − k) / 2R (k 0.13, standard air).</summary>
        public const float EarthRadius = 6371000f, Refraction = 0.13f;

        static readonly ushort Missing = Mathf.FloatToHalf(MissingHeight);
        readonly Vector4[] heathNodes = new Vector4[16];   // HeathLine.Window
        static readonly int HeightsId = Shader.PropertyToID("_FarHeights"), MapId = Shader.PropertyToID("_FarMap"),
            BoundsId = Shader.PropertyToID("_FarBounds"), NearId = Shader.PropertyToID("_FarNear"), LinesId = Shader.PropertyToID("_FarLines"), HeathNodesId = Shader.PropertyToID("_HeathNodes"), HeathMapId = Shader.PropertyToID("_HeathMap"),
            EdgeBandId = Shader.PropertyToID("_RallyEdgeBand"), HeightFogId = Shader.PropertyToID("_HeightFog"), HeightFogBaseId = Shader.PropertyToID("_HeightFogBase");

        readonly Func<long, long, Task<float[]>> source, ice;
        /// <summary>Takes back a source's array once it is packed (Geo.GtdmCell.Give); null: the source keeps its own.</summary>
        public Action<float[]> used;
        readonly Task<bool> available;
        readonly Clipmap mesh, near;
        readonly Material material, terrain;
        readonly float treeLineOffset;
        readonly Texture2D heights;
        NativeArray<ushort> texels;
        readonly List<int2> queue = new List<int2>();
        readonly Dictionary<int2, ushort[]> decoded = new Dictionary<int2, ushort[]>();
        readonly LinkedList<int2> lru = new LinkedList<int2>();
        readonly HashSet<int2> loading = new HashSet<int2>(), failed = new HashSet<int2>();
        bool ready, started, moving, winValid, dirty, disposed;
        int2 win, pending;          // global sample index of the window's south-west sample: valid / being filled
        float latitude = 61f, moveStarted;
        int written;
        Camera clipCamera; float clipBefore;

        /// <param name="source">Far tile heights (BundleSource.FarHeights), NaN = no data, null = none.</param>
        /// <param name="available">Whether the bundle has far tiles (BundleSource.HasFar); nothing is drawn until it says yes.</param>
        /// <param name="near">The near clipmap: the far terrain gives way inside its square.</param>
        /// <param name="ice">Far tile glacier cover 0..1 (BundleSource.FarIce), null = none there; null = no glaciers.</param>
        /// <param name="terrain">The near terrain's material: the height fog is read from it, so both agree (the snow line is the
        /// global <c>_SnowLineM</c>, SnowSeason.hlsl).</param>
        public FarTerrain(Func<long, long, Task<float[]>> source, Func<long, long, Task<float[]>> ice, Task<bool> available, Clipmap near, Material terrain, float treeLineOffset)
        {
            this.source = source; this.ice = ice; this.available = available; this.near = near; this.terrain = terrain; this.treeLineOffset = treeLineOffset;
            var shader = Resources.Load<Shader>("Far/TerrainFar");
            material = new Material(shader) { name = "TerrainFar" };
            mesh = new Clipmap(material, 3, 160, 256f);
            heights = new Texture2D(Dim, Dim, TextureFormat.RGHalf, false, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat, name = "FarHeights" };
            texels = new NativeArray<ushort>(2 * Dim * Dim, Allocator.Persistent);   // (height, glacier cover) per sample
            for (int k = 0; k < texels.Length; k += 2) { texels[k] = Missing; texels[k + 1] = 0; }
            dirty = true;
            material.SetTexture(HeightsId, heights);
        }

        /// <summary>True once the bundle has said it has far tiles: the far terrain draws and the clear air is thin (FarView).</summary>
        public bool Active => ready;

        /// <summary>How far the near clipmap reaches at its corners (5.8 km): tiles past it are not seen while the far terrain draws.</summary>
        public float NearReach => near != null ? near.HalfSize * 1.41421356f : 0f;

        // ---- window maths (pure, tested) -------------------------------------------------------------------------------------

        /// <summary>The global sample index nearest to a UTM coordinate (E or N): sample g is at g × <see cref="Spacing"/>.</summary>
        public static int SampleOf(double utm) => (int)math.floor(utm / Spacing + 0.5);

        /// <summary>Texel of global sample g in the toroidal heightmap.</summary>
        public static int Texel(int g) => ((g % Dim) + Dim) % Dim;

        /// <summary>The south-west sample of the window centred on sample <paramref name="car"/>.</summary>
        public static int2 WindowAt(int2 car) => car - Dim / 2;

        /// <summary>Whether the car (a sample index) is far enough from the window's centre for the window to move.</summary>
        public static bool NeedsMove(int2 window, int2 car) => math.any((float2)math.abs(car - (window + Dim / 2)) * Spacing > MoveM);

        /// <summary>Far tiles (I, J) whose samples overlap the window [w, w + Dim − 1], skipping those whose part of it lies inside
        /// <paramref name="have"/> (already written), nearest to <paramref name="car"/> first.</summary>
        public static List<int2> TilesFor(int2 w, int2 car, int2? have)
        {
            var list = new List<int2>();
            int2 lo = FloorDiv(w, TileSpan), hi = FloorDiv(w + (Dim - 1), TileSpan);
            for (int j = lo.y; j <= hi.y; j++)
                for (int i = lo.x; i <= hi.x; i++)
                {
                    var t = new int2(i, j);
                    int2 a = math.max(t * TileSpan, w), b = math.min(t * TileSpan + TileSpan, w + (Dim - 1));
                    if (math.any(a > b)) continue;
                    if (have.HasValue && math.all(a >= have.Value) && math.all(b <= have.Value + (Dim - 1))) continue;
                    list.Add(t);
                }
            var c = (float2)car;
            list.Sort((p, q) => math.distancesq((float2)(p * TileSpan + TileSpan / 2), c).CompareTo(math.distancesq((float2)(q * TileSpan + TileSpan / 2), c)));
            return list;
        }

        static int2 FloorDiv(int2 a, int b) => new int2(FloorDiv(a.x, b), FloorDiv(a.y, b));
        static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

        /// <summary>
        /// A far tile's texels: (height, glacier cover) per sample as half floats, interleaved for the RGHalf texture. NaN heights
        /// are <see cref="MissingHeight"/>; <paramref name="ice"/> null = no glacier.
        /// </summary>
        public static ushort[] Pack(float[] h, float[] ice)
        {
            var d = new ushort[2 * h.Length];
            for (int k = 0; k < h.Length; k++)
            {
                d[2 * k] = float.IsNaN(h[k]) ? Missing : Mathf.FloatToHalf(h[k]);
                d[2 * k + 1] = ice != null && ice.Length == h.Length ? Mathf.FloatToHalf(ice[k]) : (ushort)0;
            }
            return d;
        }

        /// <summary>The far height at (E, N) as the shader draws it before the curvature drop (bilinear over the decoded tile); NaN where the tile
        /// is not decoded or has no data. For surveys (the NEAR edge, PreviewEdge.cs).</summary>
        public float HeightAt(double e, double n)
        {
            double gx = e / Spacing, gy = n / Spacing;
            long x0 = (long)Math.Floor(gx), y0 = (long)Math.Floor(gy);
            float fx = (float)(gx - x0), fy = (float)(gy - y0);
            float S(long x, long y)
            {
                var t = new int2((int)Math.Floor(x / (double)TileSpan), (int)Math.Floor(y / (double)TileSpan));
                if (!decoded.TryGetValue(t, out var d)) return float.NaN;
                int c = (int)(x - (long)t.x * TileSpan), r = (int)(y - (long)t.y * TileSpan);
                float h = Mathf.HalfToFloat(d[2 * (r * (TileSpan + 1) + c)]);
                return h < -1000f ? float.NaN : h;
            }
            return math.lerp(math.lerp(S(x0, y0), S(x0 + 1, y0), fx), math.lerp(S(x0, y0 + 1), S(x0 + 1, y0 + 1), fx), fy);
        }

        /// <summary>Metres the earth's surface (with refraction) falls below the tangent plane at <paramref name="d"/> metres.</summary>
        public static float CurvatureDrop(float d) => d * d * (1f - Refraction) / (2f * EarthRadius);

        // ---- per frame --------------------------------------------------------------------------------------------------------

        /// <summary>Once per frame with the car's position: move the window when needed and write the tiles that arrived.</summary>
        public void Update(Utm33 car)
        {
            if (!ready)
            {
                if (available == null || !available.IsCompleted || available.IsFaulted || !available.Result) return;
                ready = true; FarView.Active = true;
                RallyLog.Info($"far terrain: on ({Dim}² samples {Spacing} m apart, {Dim * Spacing / 1000f:0.#} km window, drawn to {Reach / 1000f:0.#} km)");
            }
            latitude = (float)Proj.ToLatLon(car).Lat;
            var cg = new int2(SampleOf(car.E), SampleOf(car.N));
            if (!started) { started = true; Begin(WindowAt(cg), cg); }
            else if (!moving && NeedsMove(win, cg)) Begin(WindowAt(cg), cg);
            if (moving) Step();
            if (dirty)
            {
                heights.SetPixelData(texels, 0);
                heights.Apply(false, false);
                dirty = false;
            }
        }

        void Begin(int2 w, int2 car)
        {
            pending = w; moving = true; written = 0; moveStarted = Time.realtimeSinceStartup;
            failed.Clear();   // asked again on a move (a dropped connection)
            queue.Clear();
            queue.AddRange(TilesFor(w, car, winValid ? win : (int2?)null));
        }

        void Step()
        {
            int writes = 0;
            for (int k = 0; k < queue.Count && writes < 2;)
            {
                var t = queue[k];
                if (decoded.TryGetValue(t, out var d)) { Write(t, d); Touch(t); queue.RemoveAt(k); writes++; written++; continue; }
                if (failed.Contains(t)) { queue.RemoveAt(k); continue; }
                if (!loading.Contains(t)) Load(t);
                k++;
            }
            if (queue.Count > 0) return;
            bool first = !winValid;
            win = pending; winValid = true; moving = false;
            RallyLog.Info($"far terrain: {(first ? "window filled" : "window moved")}, {written} tiles in {Time.realtimeSinceStartup - moveStarted:0.0} s, centre {(win.x + Dim / 2) * Spacing:0},{(win.y + Dim / 2) * Spacing:0}");
        }

        async void Load(int2 t)
        {
            loading.Add(t);
            try
            {
                var iceTask = ice?.Invoke(t.x, t.y);
                var h = await source(t.x, t.y);
                float[] cover = null;
                if (iceTask != null) { try { cover = await iceTask; } catch (Exception) { cover = null; } }   // no glaciers is no reason to lose the tile
                if (disposed) return;
                if (h == null) { failed.Add(t); return; }
                decoded[t] = Pack(h, cover); used?.Invoke(h); used?.Invoke(cover);
                Touch(t);
            }
            catch (Exception e)
            {
                if (!disposed) { failed.Add(t); RallyLog.Info($"far terrain: tile {t.x}_{t.y} failed ({e.Message})"); }
            }
            finally { loading.Remove(t); }
        }

        void Touch(int2 t)
        {
            lru.Remove(t); lru.AddFirst(t);
            while (lru.Count > MaxTiles) { decoded.Remove(lru.Last.Value); lru.RemoveLast(); }
        }

        /// <summary>The tile's samples inside the pending window and not already in the valid one, at their toroidal texels.</summary>
        void Write(int2 t, ushort[] d)
        {
            int2 o = t * TileSpan, a = math.max(o, pending), b = math.min(o + TileSpan, pending + (Dim - 1));
            const int n = TileSpan + 1;
            for (int gy = a.y; gy <= b.y; gy++)
            {
                int row = (gy - o.y) * n, ty = Texel(gy) * Dim;
                bool rowIn = winValid && gy >= win.y && gy <= win.y + Dim - 1;
                for (int gx = a.x; gx <= b.x; gx++)
                {
                    if (rowIn && gx >= win.x && gx <= win.x + Dim - 1) continue;
                    int to = 2 * (ty + Texel(gx)), from = 2 * (row + gx - o.x);
                    texels[to] = d[from]; texels[to + 1] = d[from + 1];
                }
            }
            dirty = true;
        }

        /// <summary>Draw (after <see cref="Update"/>): the camera's far clip, the shader's window, the near square and lines.</summary>
        public void Render(Camera camera)
        {
            if (!ready || !started || camera == null) return;
            if (camera.farClipPlane < FarClip)
            {
                if (clipCamera == null) { clipCamera = camera; clipBefore = camera.farClipPlane; }
                camera.farClipPlane = FarClip;
            }
            // Valid samples: the window being filled the first time, the overlap of old and new while it moves, else the window.
            int2 b0 = !winValid ? pending : moving ? math.max(win, pending) : win;
            int2 b1 = !winValid ? pending + (Dim - 1) : moving ? math.min(win, pending) + (Dim - 1) : win + (Dim - 1);
            var w0 = FloatingOrigin.ToWorldXZ(new Utm33(b0.x * (double)Spacing, b0.y * (double)Spacing));
            var w1 = FloatingOrigin.ToWorldXZ(new Utm33(b1.x * (double)Spacing, b1.y * (double)Spacing));
            material.SetVector(MapId, new Vector4(w0.x, w0.y, Texel(b0.x), Texel(b0.y)));
            material.SetVector(BoundsId, new Vector4(w0.x, w0.y, w1.x, w1.y));
            float3 cam = camera.transform.position;
            if (near != null)
            {
                var o = Clipmap.LevelOrigin(cam.xz, near.OuterCell);
                float h = near.HalfSize - 16f;   // a strip in common: the two meet in the same surface there, but their vertices do not, and single pixels of sky showed
                material.SetVector(NearId, new Vector4(o.x - h, o.y - h, o.x + h, o.y + h));
            }
            else material.SetVector(NearId, new Vector4(1, 1, -1, -1));
            material.SetVector(LinesId, new Vector4(LandcoverSplat.TreeLine(latitude) + treeLineOffset, 0f, (1f - Refraction) / (2f * EarthRadius), Spacing));
            // The near ground's edge blend (TerrainGround.hlsl EdgeBlend, RallyEdgeShift) reads the far heights as globals.
            Shader.SetGlobalTexture(HeightsId, heights);
            Shader.SetGlobalVector(MapId, new Vector4(w0.x, w0.y, Texel(b0.x), Texel(b0.y)));
            Shader.SetGlobalVector(BoundsId, new Vector4(w0.x, w0.y, w1.x, w1.y));
            Shader.SetGlobalVector(LinesId, new Vector4(LandcoverSplat.TreeLine(latitude) + treeLineOffset, 0f,   // the near ground's mountain tone reads the tree line too (LeafSeason.hlsl RallyAlpine)
                (1f - Refraction) / (2f * EarthRadius), Spacing));
            Shader.SetGlobalFloat(EdgeBandId, EdgeBand);
            bool heath = HeathLine.Window(FloatingOrigin.ToUtm(cam.xz), heathNodes, out int col, out int row);
            var first = FloatingOrigin.ToWorldXZ(new Utm33(HeathLine.X0 + col * HeathLine.Node, HeathLine.Y0 + row * HeathLine.Node));
            Shader.SetGlobalVectorArray(HeathNodesId, heathNodes);
            Shader.SetGlobalVector(HeathMapId, new Vector4(first.x, first.y, (float)(1 / HeathLine.Node), heath ? 1f : 0f));
            if (terrain != null)
            {
                if (terrain.HasProperty(HeightFogId)) material.SetColor(HeightFogId, terrain.GetColor(HeightFogId));
                if (terrain.HasProperty(HeightFogBaseId)) material.SetFloat(HeightFogBaseId, terrain.GetFloat(HeightFogBaseId));
            }
            mesh.Render(cam, 0, false);
        }

        public void Dispose()
        {
            disposed = true; FarView.Active = false;
            Shader.SetGlobalFloat(EdgeBandId, 0f);   // no edge blend without far heights
            if (clipCamera != null) clipCamera.farClipPlane = clipBefore;
            mesh.Dispose();
            if (texels.IsCreated) texels.Dispose();
            RallyObjects.Destroy(heights);
            RallyObjects.Destroy(material);
        }
    }
}
