using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The streamed world as one object: owns the scheduler, the atlases, every <see cref="TerrainTile"/>,
    /// the clipmap, the forest, the water and the houses, and answers <see cref="IGround"/> for the car.
    /// Data arrives from outside (the Geo layer fetches; the driver calls <see cref="OnTileData"/>), roads
    /// come through <see cref="Roads"/> (Rally.Roads sets it; World cannot reference Roads).
    /// A tile can also be restored from a baked record instead of built (TileWorld.Bake.cs).
    /// Height lookup order is stream.js: the 1 m tiles along the roads first, then the 8 m tiles, then the
    /// road profile and ribbon lift on top, exactly as car.js groundAt does it.
    /// </summary>
    public sealed partial class TileWorld : IGround, ILayeredGround, ISolidGround, ISnowGround, IDisposable
    {
        public const int CoarseSlices = 96, FineSlices = 32, SplatRes = 128;
        /// <summary>
        /// Every tile's DTM is its own WCS request, resampled from its own lat/lon raster, so two neighbours disagree on the
        /// samples of their common edge (seam survey 2026-11-20: coarse edges 0.75 m apart on average, up to 33 m at cliffs;
        /// fine edges 5 cm, up to 1.4 m). A new tile takes the edge of each neighbour of its kind that is already in, exactly,
        /// and the difference fades out over this many samples inside (32 m coarse, 16 m fine).
        /// </summary>
        public const int StitchCoarse = 4, StitchFine = 16;
        /// <summary>
        /// Width (m) of the band inside a fine tile's outline over which the 1 m ground blends into the 8 m ground where no
        /// fine neighbour continues it (heights, carve mask, verge tone: TerrainGround.hlsl FineWeight). The two DTMs differ by
        /// decimetres to metres and the coarse carve is widened and sunk, which was a hard step and a lit line.
        /// </summary>
        public const float FineBlendM = 16f;
        /// <summary>A fine tile fades in over this long instead of popping (only where a clipmap draws it; tests see it at once).</summary>
        public const float FineFadeSeconds = 0.5f;   // 96: view ring to just past the horizon + drop hysteresis (TileScheduler.DropRadius); ~0.7 MB GPU per slice
        public readonly TileScheduler Scheduler = new TileScheduler();
        public readonly Dictionary<TileKey, TerrainTile> Tiles = new Dictionary<TileKey, TerrainTile>();
        public readonly TileAtlas CoarseAtlas, FineAtlas;
        public readonly TerrainBinding Binding;
        public readonly TreeIndex Trees = new TreeIndex();
        public readonly Transform Root;
        public IRoadQuery Roads;
        /// <summary>ILayeredGround: the height of whoever asks (the car sets it around its step); NaN = the top surface (a bridge deck).</summary>
        public float ReferenceY { get; set; } = float.NaN;
        public Clipmap Clipmap;
        /// <summary>The mountains past the streamed world (the bundle's far tiles); null without them or with <c>&amp;farview=0</c>.</summary>
        public FarTerrain Far;
        public VegetationRenderer Vegetation;
        public TreeColliderPool TreeColliders;
        public PropColliderPool PropColliders;
        /// <summary>The street lights (owned by the game): <see cref="RefreshColliders"/> moves their mast colliders to a placement too.</summary>
        public LightLayer Lights;
        /// <summary>The traffic signals (owned by the game): their pole colliders move to a placement too.</summary>
        public SignalLayer Signals;
        public WaterWake Wake;
        public WorldStyleSO Style;
        /// <summary>The scheduler wants this tile fetched: the driver asks Rally.Geo and calls <see cref="OnTileData"/> (or <see cref="FetchFailed"/>).</summary>
        public event Action<TileKey> TileNeeded;
        public event Action<TerrainTile> TileReady, TileDisposing;
        /// <summary>
        /// The ground <see cref="HeightAt"/> answers changed inside this box: a tile's heights set or carved (again), a fine tile
        /// fully faded in or dropped. What stands on the ground (sign posts) checks itself only then, not every frame.
        /// </summary>
        public event Action<Bounds25833> GroundChanged;

        /// <summary>The tile's ground changed (<see cref="GroundChanged"/>): its box, out by the fine blend that reaches across its edges.</summary>
        void GroundSet(TerrainTile tile)
        {
            if (GroundChanged == null) return;
            var b = tile.Key.Bounds;
            GroundChanged(new Bounds25833(b.MinE - FineBlendM, b.MinN - FineBlendM, b.MaxE + FineBlendM, b.MaxN + FineBlendM));
        }

        readonly ICarver carver;
        // segs at its full size from the start (3 MB; a dense Oslo tile has over 32 000): doubling up to it in one frame of the drive left holes and cost the web heap a step of 37 to 47 MB (2026-12-27).
        // One for the whole visit (every world works on it in turn): a new one with every new place had to be found in one piece again, and the web heap grew by 48 to 80 MB each time (2026-12-28).
        static readonly List<CarveSegment> segs = new List<CarveSegment>(65536);
        readonly List<CarveSegment> layerScratch = new List<CarveSegment>(256), streamScratch = new List<CarveSegment>(256);
        /// <summary>A drawn stream keeps road faces off this far past its half width (its banks).</summary>
        public const float StreamBank = 1f;
        /// <summary>A/B switch (PreviewShots -previewNoStreams): drawn streams in the carve (always on in the game).</summary>
        public static bool CarveStreams = true;
        /// <summary>Each drawn stream's box (local to its tile's water origin, grown by its half width and bank), for CollectSegments.</summary>
        sealed class StreamBox { public float4 Box; }
        readonly System.Runtime.CompilerServices.ConditionalWeakTable<WaterBodies.River, StreamBox> streamBoxes = new System.Runtime.CompilerServices.ConditionalWeakTable<WaterBodies.River, StreamBox>();
        NativeArray<CarveSegment> segsNative;
        /// <summary>
        /// Coarse tiles whose forest must be scattered again after a carve, one per frame (<see cref="ScatterNext"/>).
        /// A tile is carved again whenever a neighbour's roads land (RecarveWithin covers the padded box: up to nine
        /// tiles per answer, each tile 6–9 times while the ring fills), and scattering on every carve put several
        /// full-tile scatters into one frame. Queued, the repeats collapse into one and the work is spread out.
        /// </summary>
        readonly List<TerrainTile> scatterQueue = new List<TerrainTile>();
        /// <summary>The drawn footpaths, cycle paths and railway beds of a coarse tile, tile-local (GameController): no trees there.</summary>
        public Func<TileKey, List<PathMask.Line>> PathsOf;
        public int ScatterPending => scatterQueue.Count;
        /// <summary>
        /// Tiles to carve again because new roads or pads reach them (<see cref="QueueRecarveWithin"/>): a coarse overlay used
        /// to re-carve up to nine coarse tiles and every fine tile around in its own frame. Now the nearest to the car go first,
        /// one at a time while the frame's streaming budget lasts (<see cref="WorkBudget"/>).
        /// </summary>
        readonly List<TerrainTile> recarveQueue = new List<TerrainTile>();
        public int RecarvePending => recarveQueue.Count;

        /// <summary>A tile overlapping the box waits for its carve (a road shown before its carve floated over the uncut ground).</summary>
        public bool RecarvePendingWithin(Bounds25833 box)
        {
            // (a tile being carved in bands stays in the queue until its new heights are in: CarveBands)
            foreach (var t in recarveQueue)
            {
                var b = t.Key.Bounds;
                if (!(b.MaxE < box.MinE || b.MinE > box.MaxE || b.MaxN < box.MinN || b.MinN > box.MaxN)) return true;
            }
            return false;
        }
        NativeArray<Color32> splatScratch, splat2Scratch, coverScratch;
        readonly float[] fineFade = new float[FineSlices];
        bool fadesDirty = true;
        static readonly int FineFadeId = Shader.PropertyToID("_FineFade");
        readonly List<Utm33> roadPoints = new List<Utm33>(2048);
        /// <summary>Bumped when <see cref="roadPoints"/> changes (the scheduler then works out its fine tiles again).</summary>
        int roadPointsStamp;
        long roadPointsCell = long.MinValue;
        int roadPointsVersion = -1;
        IRoadQuery roadPointsOf;
        /// <summary>Radius of the road points the fine tiles follow (fine.js).</summary>
        public const double RoadPointsRadius = 550;

        /// <summary>
        /// The road points within <see cref="RoadPointsRadius"/> of the led point, gathered again only when it enters another cell of
        /// the road index or the roads change (the same answer otherwise, IRoadQuery.PointsNear): a town has 5 000+ of them.
        /// </summary>
        void GatherRoadPoints(Utm33 led)
        {
            if (Roads == null)
            {
                if (roadPoints.Count > 0 || roadPointsOf != null) { roadPoints.Clear(); roadPointsOf = null; roadPointsStamp++; }
                return;
            }
            double size = Roads.CellSize;
            long cell = ((long)(int)math.floor(led.E / size) << 32) ^ (uint)(int)math.floor(led.N / size);
            if (Roads == roadPointsOf && cell == roadPointsCell && Roads.Version == roadPointsVersion) return;
            roadPointsOf = Roads; roadPointsCell = cell; roadPointsVersion = Roads.Version;
            roadPoints.Clear();
            Roads.PointsNear(led, RoadPointsRadius, roadPoints);
            roadPointsStamp++;
        }
        GameObject sea;
        Utm33 lastTableFocus;
        TileKey carFine, carCoarse;

        /// <summary>
        /// Streaming lead, for the bench: fine tiles on the car's way (wanted by the scheduler) that were ready when the car
        /// entered them, how long before (s), and those it entered before they were ready; coarse tiles entered before ready.
        /// </summary>
        public int FineEntered, FineLate, CoarseLate;
        public float FineLeadMin = float.PositiveInfinity;
        public double FineLeadSum;
        public void ResetLead() { FineEntered = FineLate = CoarseLate = 0; FineLeadMin = float.PositiveInfinity; FineLeadSum = 0; }
        public string LeadReport() => FineEntered + FineLate == 0 ? "no fine tile entered"
            : FormattableString.Invariant($"fine tiles entered {FineEntered + FineLate}: {FineLate} before ready; ready ones {FineLeadSum / math.max(1, FineEntered):0.0} s ahead on average, {(FineEntered > 0 ? FineLeadMin : 0):0.0} s at least; coarse tiles entered before ready {CoarseLate}");
        bool tablesDirty = true;

        /// <summary>Per-tile scene state kept in TerrainTile.UserData.</summary>
        sealed class TileView
        {
            public GameObject Root;
            public WaterBodies Water;
            public BuildingSet Buildings;
            /// <summary>The houses being built (null: none): a tile dropped half-way takes the meshes made so far with it (they stayed for the whole visit until 2026-12-28).</summary>
            public BuildingSet Making;
            public Features Features;
            public CoverRaster Cover;
            public bool FeaturesIn;   // splat / water / houses built: the scatter may read the cover slice
            /// <summary>The water and house objects built from the features (built again when the forest or the map lands later).</summary>
            public GameObject WaterObject, BuildingsObject;
            /// <summary>The houses' MeshColliders by collider square, added only near the car (<see cref="UpdateHouseColliders"/>).</summary>
            public MeshCollider[] HouseColliders;
            public GameObject HouseSolid;
            /// <summary>CPU copies of the splat layers for <see cref="CaptureTile"/>, kept only while <see cref="KeepBakeData"/> is on.</summary>
            public Color32[] Splat, Splat2;
        }

        /// <summary>streamStats() of the JS for the HUD status line.</summary>
        public struct Stats
        {
            public int CoarseLoaded, FineLoaded, Pending;
            /// <summary>CPU height copies (base + carved grid) of every live tile, bytes.</summary>
            public long Bytes;
        }

        public Stats GetStats()
        {
            Scheduler.CountTiles(out int c, out int f, out int p);
            long n = TileScheduler.Samples * (long)TileScheduler.Samples * sizeof(float) * 2;
            return new Stats { CoarseLoaded = c, FineLoaded = f, Pending = p, Bytes = n * Tiles.Count };
        }

        /// <param name="coarseSlices">coarse tiles the texture arrays have room for (0.8 MB of GPU memory each), <paramref name="fineSlices"/> likewise: fewer on phones
        /// (GameController.PhoneBudget.cs)</param>
        public TileWorld(ComputeShader carveShader, WorldStyleSO style, int coarseSlices = CoarseSlices, int fineSlices = FineSlices)
        {
            Style = style;
            bool compute = GpuCaps.Compute && carveShader != null;
            CoarseAtlas = new TileAtlas(TileScheduler.Samples, coarseSlices, SplatRes, compute);
            FineAtlas = new TileAtlas(TileScheduler.Samples, fineSlices, 0, compute);
            carver = Carvers.Create(carveShader);
            Binding = new TerrainBinding(CoarseAtlas, FineAtlas);
            Binding.Bind();
            RallyLog.Info($"graphics: 32-bit float textures blended by the device: {GpuCaps.BlendText}");
            segsNative = new NativeArray<CarveSegment>(4096, Allocator.Persistent);
            splatScratch = new NativeArray<Color32>(SplatRes * SplatRes, Allocator.Persistent);
            splat2Scratch = new NativeArray<Color32>(SplatRes * SplatRes, Allocator.Persistent);
            coverScratch = new NativeArray<Color32>(SplatRes * SplatRes, Allocator.Persistent);
            Root = new GameObject("World").transform;
            Scheduler.Created += OnCreated;
            Scheduler.Disposed += OnDisposed;
            FloatingOrigin.Rebased += OnRebased;
            WaterRipples.Bind();
            if (style != null && style.SeaMaterial != null)
            {
                sea = new GameObject("Sea") { layer = RallyLayers.Water };
                sea.transform.SetParent(Root, false);
                sea.AddComponent<MeshFilter>().sharedMesh = Water.SeaPlane(12000);
                sea.AddComponent<MeshRenderer>().sharedMaterial = style.SeaMaterial;
            }
        }

        // ---- streaming -------------------------------------------------------------------------------

        /// <summary>A tile's objects and the meshes made for them: a Mesh made in code is not freed with its GameObject (the game
        /// never calls UnloadUnusedAssets), so every unloaded tile leaked its lakes and rivers (WebGL OOM, 2026-11-23).</summary>
        static void DestroyView(TileView view)
        {
            DestroyWater(view);
            view.Making?.DestroyMeshes(); view.Making = null;
            view.Buildings?.DestroyMeshes();
            if (view.Root != null) RallyObjects.Destroy(view.Root);
        }

        static void DestroyWater(TileView view)
        {
            if (view.WaterObject == null) return;
            foreach (var mf in view.WaterObject.GetComponentsInChildren<MeshFilter>(true)) RallyObjects.Destroy(mf.sharedMesh);
            RallyObjects.Destroy(view.WaterObject);
            view.WaterObject = null;
        }

        /// <summary>The water objects of a tile's <see cref="TileView.Water"/> (the old ones destroyed: the forest and the map features land on their own).</summary>
        void ShowWater(TerrainTile tile, TileView view)
        {
            DestroyWater(view);
            if (view.Water.Count > 0 && Style != null)
            {
                Water.BuildMeshes(view.Water, p => tile.SampleBase(p), out var lakes, out var rivers);
                view.WaterObject = Water.CreateTileObject(lakes, rivers, Style.LakeMaterial, Style.RiverMaterial, view.Root.transform, FloatingOrigin.ToWorld(tile.Key.Origin, 0));
            }
        }

        /// <summary>
        /// Roads were drawn within <paramref name="bounds"/>: the rivers of the coarse tiles there whose water was built before are
        /// cut again under those roads (Water.CutUnderRoads; the features of a tile can land before its or a neighbour's roads).
        /// Only a tile whose rivers or lakes come out different is rebuilt: lakes keep their kept levels, lowered under the new roads
        /// beside them (Water.KeepUnderRoads), and the bed under a lowered lake is lowered with it.
        /// </summary>
        public void RoadsDrawnWithin(Bounds25833 bounds)
        {
            for (var steps = RoadsDrawnSteps(bounds); steps.MoveNext();) { }
        }

        /// <summary><see cref="RoadsDrawnWithin"/> in steps: up to nine squares' water in one frame took 65 ms and more (2027-01-01).</summary>
        public System.Collections.IEnumerator RoadsDrawnSteps(Bounds25833 bounds)
        {
            foreach (var tile in new List<TerrainTile>(Tiles.Values))   // tiles come and go between the steps
            {
                var key = tile.Key;
                if (key.Kind != TileKind.Coarse || !(tile.UserData is TileView view) || !view.FeaturesIn || view.Water == null) continue;
                if (view.Features == null || view.Features.Waterways.Count == 0 && view.Water.Lakes.Count == 0) continue;   // lakes: kept under the new roads (Water.KeepUnderRoads)
                var b = key.Bounds;
                if (b.MinE >= bounds.MaxE || b.MaxE <= bounds.MinE || b.MinN >= bounds.MaxN || b.MaxN <= bounds.MinN) continue;
                if (!Loaded(tile)) continue;
                WaterBodies water = null;
                for (var steps = WaterSteps(tile, view.Features, w => water = w); steps.MoveNext();) yield return null;
                if (!Loaded(tile)) continue;
                if (Water.SameRivers(water, view.Water) && Water.SameLakes(water, view.Water)) continue;
                bool lakesMoved = !Water.SameLakes(water, view.Water);
                view.Water = water;
                long t0 = FrameProbe.Start();
                ShowWater(tile, view);
                FrameProbe.Stop(".ov.water", t0);
                yield return null;
                if (!lakesMoved) continue;
                for (var beds = BedSteps(tile); beds.MoveNext();) yield return null;   // the bed under a lowered lake goes down with it
                if (Loaded(tile)) CarveSoon(tile);
            }
        }

        bool Loaded(TerrainTile tile) => Tiles.TryGetValue(tile.Key, out var there) && there == tile;

        /// <summary>A tile's lakes and rivers worked out in steps (<see cref="Water.BuildSteps"/>); stops when the tile is left behind.</summary>
        System.Collections.IEnumerator WaterSteps(TerrainTile tile, Features features, Action<WaterBodies> done)
        {
            var steps = Water.BuildSteps(features, tile.Key, p => tile.SampleBase(p), lakeLevels, Roads, done);
            while (Loaded(tile))
            {
                long t0 = FrameProbe.Start();
                bool more = steps.MoveNext();
                FrameProbe.Stop(".ov.water", t0);
                if (!more) yield break;
                yield return null;
            }
        }

        void OnCreated(TileKey key)
        {
            var tile = new TerrainTile(key, key.Kind == TileKind.Coarse ? CoarseAtlas : FineAtlas);
            tile.UserData = new TileView();
            Tiles.Add(key, tile);
        }

        void OnDisposed(TileKey key)
        {
            if (!Tiles.TryGetValue(key, out var tile)) return;
            TileDisposing?.Invoke(tile);
            bool hadGround = tile.HasHeights;
            DestroyView((TileView)tile.UserData);
            Vegetation?.ClearTile(tile);
            scatterQueue.Remove(tile);
            recarveQueue.Remove(tile);
            if (banded == tile) banded = null;   // its carve in bands is dropped with it
            Tiles.Remove(key);
            if (hadGround && key.Kind == TileKind.Fine) GroundSet(tile);   // the coarse ground answers there again
            tile.Dispose();
            tablesDirty = true;
        }

        /// <summary>
        /// Once per frame: the ring logic, one fetch request, the tile tables, the forest and the camera-side
        /// resources. <paramref name="carWorld"/> is the car's Unity position, <paramref name="velocity"/> its planar velocity.
        /// </summary>
        /// <summary>House collider squares within this of the car (m) get their MeshCollider; past 1.5 × they lose it.</summary>
        public const float HouseColliderRadius = 300f;
        float nextHouseColliders;
        float2 lastColliderCar = new float2(1e9f, 1e9f);

        /// <summary>
        /// The houses' MeshColliders near the car only (at most 2 added a call, every 0.25 s): the car, the camera and placements
        /// only ever touch houses near the car, and a town tile's colliders were ~2 M vertices of cooked PhysX data.
        /// </summary>
        public void UpdateHouseColliders(float3 carWorld, bool now = false)
        {
            // A jump (RECOVER, a resume, a teleport): the colliders at the new spot at once, before the next physics step.
            if (math.distance(carWorld.xz, lastColliderCar) > 100f) now = true;
            lastColliderCar = carWorld.xz;
            if (!now && Time.realtimeSinceStartup < nextHouseColliders) return;
            nextHouseColliders = Time.realtimeSinceStartup + 0.25f;
            int added = 0;
            foreach (var tile in Tiles.Values)
            {
                if (!(tile.UserData is TileView v) || v.HouseColliders == null || v.BuildingsObject == null || v.Buildings == null) continue;
                var meshes = v.Buildings.ColliderMeshes;
                var origin = v.BuildingsObject.transform.position;
                for (int i = 0; i < v.HouseColliders.Length && i < meshes.Count; i++)
                {
                    var b = meshes[i].bounds;
                    var c = origin + b.center;
                    float d = math.distance(new float2(c.x, c.z), carWorld.xz) - math.length(new float2(b.extents.x, b.extents.z));
                    var mc = v.HouseColliders[i];
                    if (mc != null && d > HouseColliderRadius * 1.5f) { RallyObjects.Destroy(mc); v.HouseColliders[i] = null; }
                    else if (mc == null && d <= HouseColliderRadius && (now || added < 2))
                    {
                        if (v.HouseSolid == null)
                        {
                            v.HouseSolid = new GameObject("BuildingsSolid") { layer = v.BuildingsObject.layer, isStatic = true };
                            v.HouseSolid.transform.SetParent(v.BuildingsObject.transform, false);
                        }
                        v.HouseColliders[i] = v.HouseSolid.AddComponent<MeshCollider>();
                        v.HouseColliders[i].sharedMesh = meshes[i];
                        added++;
                    }
                }
            }
        }

        public void Update(float3 carWorld, double2 velocity, Camera camera, float dt)
        {
            var focus = FloatingOrigin.ToUtm(carWorld);
            UpdateHouseColliders(carWorld);
            long tp = FrameProbe.Start();
            GatherRoadPoints(TileScheduler.LedPoint(focus, velocity));
            FrameProbe.Next(".w.points", ref tp);
            Scheduler.Update(focus, velocity, roadPoints, roadPointsStamp);
            FrameProbe.Next(".w.sched", ref tp);
            if (Scheduler.TryDequeue(out var key)) TileNeeded?.Invoke(key);
            FrameProbe.Next(".w.dequeue", ref tp);
            CountLead(focus);
            var c = TileKey.At(TileKind.Coarse, focus);
            if (tablesDirty || !TileKey.At(TileKind.Fine, lastTableFocus).Equals(TileKey.At(TileKind.Fine, focus)) || !TileKey.At(TileKind.Coarse, lastTableFocus).Equals(c))
            {
                Binding.RebuildTables(focus, Tiles);
                lastTableFocus = focus; tablesDirty = false;
            }
            FrameProbe.Next(".w.tables", ref tp);
            if (sea != null) sea.transform.position = new Vector3(carWorld.x, Water.SeaLevel, carWorld.z);
            tp = FrameProbe.Start();
            Far?.Update(focus);
            FrameProbe.Next(".w.far", ref tp);
            Wake?.Update(carWorld.xz, dt);
            FrameProbe.Next(".w.wake", ref tp);
            TreeColliders?.Update(carWorld);
            FrameProbe.Stop(".w.treecol", tp);
            long t0 = FrameProbe.Start();
            RecarveQueued(focus);
            FrameProbe.Next(".recarve", ref t0);
            ScatterNext(focus);
            FrameProbe.Next(".scatter", ref t0);
            Vegetation?.PlantNear(focus, keepClear ??= KeepClear);
            FrameProbe.Stop(".nearwood", t0);
            tp = FrameProbe.Start();
            AdvanceFades(dt);
            FrameProbe.Stop(".w.fades", tp);
            if (camera != null)
            {
                tp = FrameProbe.Start();
                UpdateTunnelHoles((float3)camera.transform.position);
                FrameProbe.Next(".w.tunnel", ref tp);
                Clipmap?.ShareView((float3)camera.transform.position);
                Clipmap?.Render((float3)camera.transform.position);
                Wings.Render();
                Far?.Render(camera);
                FrameProbe.Stop(".w.clipmap", tp);
                t0 = FrameProbe.Start();
                Vegetation?.Render(camera);
                FrameProbe.Stop(".veg.render", t0);
            }
        }

        public void FetchFailed(TileKey key) => Scheduler.Fail(key);

        // ---- tunnel holes in the terrain ---------------------------------------------------------------

        /// <summary>Tunnel pieces the terrain shader cuts its holes for (TerrainClipmap.shader TunnelClip: MAX_TUNNEL_HOLES).</summary>
        public const int MaxTunnelHoles = 48;
        /// <summary>Radius around the camera in which tunnel pieces are looked at for <see cref="UpdateTunnelHoles"/>.</summary>
        public const double TunnelHoleRadius = 1500;
        /// <summary>A hole reaches this far past each end of its piece, so the terrain's wall at a portal is cut on both sides of the portal plane.</summary>
        public const float TunnelHoleOverlap = 2.5f;
        /// <summary>How far out of a portal the terrain is cut over the road (inside width only, where the approach's carve is flat).</summary>
        public const float PortalHoleOut = 8f;
        /// <summary>
        /// While the camera is outside every tube, the terrain is cut only this far into a tube from each portal (the mouth): over a
        /// shallow tube the ground stays whole and the tube under it is not drawn above it (Rally/Tunnel _GroundClip, 2026-12-06).
        /// </summary>
        public const float PortalHoleIn = 12f;
        /// <summary>
        /// Rock over a tube's crown thinner than this (m) is cut open for it while the camera is in the tube (the drawn terrain is
        /// bilinear over up to 8 m cells, so it dips into the tube there); no house stands on it (World.Buildings.InTunnel).
        /// </summary>
        public const float ThinRock = 1f + RoadConstants.TunnelWall * 2;
        /// <summary>In a tube the terrain is cut from this far (m) under the level it is cut from outside a portal (TunnelClip: 0.25 m over the road).</summary>
        const float UnderFloor = 0.6f;
        static readonly int TunnelCamInsideId = Shader.PropertyToID("_TunnelCamInside");
        bool camInTube;
        /// <summary>Is the camera inside a tube now (in its plan, between its floor and a metre over its crown)?</summary>
        public bool CameraInTube => camInTube;
        static readonly int TunnelCountId = Shader.PropertyToID("_TunnelCount"), TunnelAId = Shader.PropertyToID("_TunnelA"), TunnelBId = Shader.PropertyToID("_TunnelB"), TunnelBoxId = Shader.PropertyToID("_TunnelBox");
        readonly Vector4[] tunnelA = new Vector4[MaxTunnelHoles], tunnelB = new Vector4[MaxTunnelHoles];
        readonly List<TunnelPiece> tunnelPieces = new List<TunnelPiece>(256);
        readonly List<double2> tunnelPortals = new List<double2>(16);
        readonly List<PortalWings.Mouth> mouths = new List<PortalWings.Mouth>(16);
        /// <summary>The cuts in front of the portals near the camera (surveys, tests).</summary>
        public IReadOnlyList<PortalWings.Mouth> Mouths => mouths;
        /// <summary>The walls beside the cuts in front of the portals near the camera, renewed with the holes.</summary>
        public readonly PortalWings Wings = new PortalWings();
        readonly List<(float d, Vector4 a, Vector4 b)> tunnelHoles = new List<(float, Vector4, Vector4)>(64);
        float3 tunnelHoleCam = new float3(float.MaxValue);
        float tunnelHoleTime = -1f;
        int tunnelHoleCount = -1, tunnelHoleSegs = -1;
        /// <summary>The tubes the drawn water is left out of (<see cref="DryTubes"/>), renewed with the holes.</summary>
        public readonly DryTubes Dry = new DryTubes();
        /// <summary>The terrain shader's own question (TunnelClip): is the ground at this point cut away now?</summary>
        public bool GroundCut(float3 p)
        {
            for (int k = 0; k < tunnelHoleCount; k++)
            {
                Vector4 a = tunnelA[k], b = tunnelB[k]; float2 ab = new float2(a.z - a.x, a.w - a.y), rel = p.xz - new float2(a.x, a.y); float len = math.max(math.length(ab), 1e-3f); ab /= len;
                float t = math.dot(rel, ab), lat = math.abs(math.dot(rel, new float2(-ab.y, ab.x))); if (t < -TunnelHoleOverlap || t > len + TunnelHoleOverlap || lat > b.z) continue;
                float floor = math.lerp(b.x, b.y, math.saturate(t / len)), top = math.abs(b.w); if (p.y <= floor + 0.25f || p.y >= floor + top) continue;
                float x = lat / b.z, u = (p.y - floor) / top; if (b.w >= 0 || x * x * x + u * u * u < 1) return true;
            }
            return false;
        }
        /// <summary>Are the tubes shown whole now (from inside, or LooksIn)?</summary>
        public bool TubesWhole => wholeTubes;
        /// <summary>A tunnel came on screen or went: its cut in the same frame, for the camera of the last one. A tube on screen without its cut has grass across the road.</summary>
        public void TubesChanged() { tunnelHoleSegs = -1; if (tunnelHoleCam.x < float.MaxValue) UpdateTunnelHoles(tunnelHoleCam); }
        /// <summary>Work the holes out again at the next frame (A/B).</summary>
        public void HolesAgain() => tunnelHoleSegs = -1;
        /// <summary>The holes cut now (bench / tests).</summary>
        public int TunnelHoleCount => math.max(0, tunnelHoleCount);

        /// <summary>
        /// How high a wall from <paramref name="foot"/> to <paramref name="top"/> may be at <paramref name="at"/> for the roads and paths there (in their width and shoulder): up to just under the surface of
        /// one that runs higher, whose ground it holds up; NaN where it would stand on one, or less than 4.5 m over it, unless the ground itself stands there.
        /// </summary>
        public float OnRoad(float2 at, float foot, float top)
        {
            var p = FloatingOrigin.ToUtm(at);
            void Road(float y) { if (float.IsNaN(top) || foot >= y + 4.5f || top <= y) return; top = y > foot + 1f ? math.min(top, y) : top - y > 1f ? top : float.NaN; }   // (a bank over a metre high stands on that surface already: the wall only holds it)
            if (Roads != null && Roads.Nearest(p, 12, RoadLayer.Ground, out var r) && r.Distance < RoadConstants.FlatHalf(r.Half)) Road(r.RoadY + RoadConstants.RoadLift);
            if (Roads is IJunctionSurfaces js && js.JunctionSurfaceAt(p, out float jy, out _)) Road(jy - 0.05f);
            return top;
        }

        /// <summary>
        /// Is the tunnel of a coarse tile on screen (null: all)? No ground is cut for one that is not: a tile's roads and tubes come after its ground, on a phone the far ones not at all, and until
        /// 2026-12-27 the holes for them were there from the first moment: blue patches of sky in the Ekeberg hillside, 200 to 400 m from the road (owner's phone, Ring 1).
        /// </summary>
        public Func<TileKey, bool> TubeDrawn;
        /// <summary>The tile that draws a piece holds its middle (Roads.RibbonMesh.Owns).</summary>
        bool NotDrawn(TunnelPiece p) { var m = (p.A + p.B) / 2; return !TubeDrawn(TileKey.At(TileKind.Coarse, new Utm33(m.x, m.y))); }

        /// <summary>From this far (m) before a portal a driver looks into the tube.</summary>
        const float LooksInFrom = 250f;
        /// <summary>The steepest road down to a portal (fall over run): who comes down it is over the mouth's top and sees in under it all the same.</summary>
        const float LooksInFall = 0.12f;
        bool wholeTubes;
        /// <summary>A/B (PreviewShots -previewMouths): false as before 2026-12-27, a hole for every 5 m piece and only the mouths for who stands outside.</summary>
        public static bool WholeTubes = true;
        readonly List<TunnelPiece> holePieces = new List<TunnelPiece>(256), boxPieces = new List<TunnelPiece>(64);
        readonly List<DryTubes.Run> holeRuns = new List<DryTubes.Run>(64);
        readonly HashSet<double4> holeSeen = new HashSet<double4>();

        /// <summary>
        /// Does the camera look into a tube from the road before it: in front of a portal and lower than its face's top, so that the ground and the tubes behind the face are out of sight? Then
        /// the tubes are drawn and cut as from inside. Until 2026-12-27 they were not, 12 m in from the mouth: a tube under too little ground had holes in its ceiling and grass across it (59.31435, 10.37010).
        /// Until 1 Jan 2027 the top counted as level, and down a road falling to its mouth the grass stood across the lanes until 45 m before it (Økerntunnelen from the east, 59.92898, 10.80638).
        /// </summary>
        public static bool LooksIn(float3 camera, List<TunnelPiece> pieces)
        {
            foreach (var p in pieces)
                for (int end = 0; end < 2; end++)
                {
                    if (!(end == 0 ? p.PortalA : p.PortalB)) continue;
                    double2 at = end == 0 ? p.A : p.B, o = math.normalizesafe(at - (end == 0 ? p.B : p.A)); float2 c = camera.xz - FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y));
                    float t = math.dot(c, (float2)o), lat = math.abs(math.dot(c, new float2((float)-o.y, (float)o.x))), y = end == 0 ? p.Ya : p.Yb;
                    if (t > -1f && t < LooksInFrom && lat < RoadConstants.TunnelHalf(p.Half, p.Tube) + 0.5f * t && camera.y > y - 10f && camera.y < y + RoadConstants.TunnelCrown(p.Half, p.Tube) + LooksInFall * math.max(0f, t)) return true;
                }
            return false;
        }

        /// <summary>
        /// The clipmap is one height per point, so where a road enters a mountain its surface runs down the portal and across the
        /// tube, and where the rock over a tube is thin it cuts through the tube. The terrain shader discards its pixels inside a
        /// tube's plan (to the outside of the walls) between the tunnel floor and a metre above the crown; that only matters where
        /// the natural ground is lower than that, so only those pieces near the camera are sent (nearest first). Refreshed when
        /// the camera has moved 20 m, twice a second, or when tunnels were added or dropped.
        /// </summary>
        public void UpdateTunnelHoles(float3 camera)
        {
            int segCount = Roads?.TunnelSegmentCount ?? 0;
            float now = Time.realtimeSinceStartup;
            bool inTube = segCount > 0 && Roads.Nearest(FloatingOrigin.ToUtm(camera.xz), 16, RoadLayer.Tunnel, out var th)
                && th.Distance <= th.TubeHalf + RoadConstants.TunnelWallThick
                && camera.y > th.RoadY - 1f && camera.y < th.RoadY + RoadConstants.TunnelCrown(th.Half, th.Tube) + 1f;
            if (inTube != camInTube) { camInTube = inTube; tunnelHoleSegs = -1; }
            if (segCount == tunnelHoleSegs && math.distancesq(camera, tunnelHoleCam) < 400f && now - tunnelHoleTime < 0.5f) return;
            tunnelHoleSegs = segCount; tunnelHoleCam = camera; tunnelHoleTime = now;
            Dry.Update(Roads, camera, BaseHeightAt, TubeDrawn != null && WholeTubes ? NotDrawn : (Predicate<TunnelPiece>)null);   // no water in the tubes (Rally/Water)
            tunnelHoles.Clear(); mouths.Clear();
            if (segCount > 0)
            {
                tunnelPieces.Clear();
                var cam = FloatingOrigin.ToUtm(camera);
                Roads.TunnelSegmentsNear(cam, TunnelHoleRadius, tunnelPieces);
                if (TubeDrawn != null && WholeTubes) tunnelPieces.RemoveAll(NotDrawn);
                tunnelPortals.Clear();
                foreach (var piece in tunnelPieces) { if (piece.PortalA) tunnelPortals.Add(piece.A); if (piece.PortalB) tunnelPortals.Add(piece.B); }
                bool looksIn = camInTube || WholeTubes && LooksIn(camera, tunnelPieces);
                if (looksIn != wholeTubes) { wholeTubes = looksIn; Shader.SetGlobalFloat(TunnelCamInsideId, looksIn ? 1f : 0f); }
                holePieces.Clear(); boxPieces.Clear(); holeSeen.Clear();
                bool NearPortal(double2 q) { foreach (var p in tunnelPortals) if (math.distancesq(p, q) < PortalHoleIn * PortalHoleIn) return true; return false; }
                foreach (var piece in tunnelPieces)
                {
                    float inside = RoadConstants.TunnelHalf(piece.Half, piece.Tube), crown = RoadConstants.TunnelCrown(piece.Half, piece.Tube), half = inside + RoadConstants.TunnelWallThick;
                    // Up to a metre over an arch, between whose shoulders the terrain would show; a box's slab closes the hole itself, and the ground stays on it.
                    // From under the road: it goes from wall to wall there, and the ground a hand's breadth over it showed as grass on it (2026-12-24).
                    float cut = (piece.Tube.Box ? crown + RoadConstants.TunnelRoofThick(piece.Tube) : crown + 1f) + UnderFloor;
                    double2 dir = math.normalizesafe(piece.B - piece.A), nrm = new double2(-dir.y, dir.x), mid = (piece.A + piece.B) / 2;
                    float top = math.max(piece.Ya, piece.Yb) + crown;
                    float G(double2 q) => BaseHeightAt(new Utm33(q.x, q.y));
                    float low = math.min(math.min(G(piece.A), G(mid)), math.min(G(piece.B), math.min(G(mid + nrm * half), G(mid - nrm * half))));
                    // Deep under the rock nothing of the terrain is inside the tube. The drawn terrain is the carved one, bilinear over
                    // up to 8 m cells: near a portal it slopes from the road's carve up to the rock through the tube even where the
                    // natural ground at the piece is above the crown, so a piece is cut until the rock is a cell's height over it.
                    var a = FloatingOrigin.ToWorldXZ(new Utm33(piece.A.x, piece.A.y));
                    var b = FloatingOrigin.ToWorldXZ(new Utm33(piece.B.x, piece.B.y));
                    float d = math.distance(camera.xz, (a + b) / 2);
                    // From outside only the mouths, but the whole tube for who looks into one (LooksIn).
                    if (low < top + ThinRock && (looksIn || NearPortal(piece.A) || NearPortal(piece.B)) && holeSeen.Add(new double4(piece.A, piece.B))) (piece.Tube.Box ? boxPieces : holePieces).Add(piece);
                    // Out of a portal the terrain's step from the approach's carve to the rock is up to an 8 m cell wide on the coarse
                    // grid: cut it over the road out to PortalHoleOut, no wider than up to another road beside it, and close the cut's sides with wing walls (PortalWings).
                    for (int end = 0; end < 2; end++)
                    {
                        if (!(end == 0 ? piece.PortalA : piece.PortalB)) continue;
                        float2 p = end == 0 ? a : b, outward = math.normalizesafe(end == 0 ? a - b : b - a);
                        float y = end == 0 ? piece.Ya : piece.Yb;
                        var m = PortalWings.MouthAt(d < PortalWings.Near ? Roads : null, p, outward, y, inside, RoadConstants.FlatHalf(piece.Half, piece.Tube), cut - UnderFloor);
                        if (mouths.Exists(o => math.distancesq(o.At, m.At) < 0.25f && math.dot(o.Dir, m.Dir) > 0.9f)) continue;   // (a portal on a border comes from both regions)
                        tunnelHoles.Add((d, m.MouthHole.a, m.MouthHole.b)); tunnelHoles.Add((d, m.RoadHole.a, m.RoadHole.b));
                        if (d < PortalWings.Near && WholeTubes) tunnelHoles.Add((d, m.UnderRoad.a, m.UnderRoad.b));
                        if (d < PortalWings.Near) mouths.Add(m);
                    }
                }
                // The pieces joined to straight runs (as DryTubes): a hole for every 5 m gave out 120 m into a twin tunnel, and the ground stood across it from there on (Tåsentunnelen, 2026-12-27).
                for (int kind = 0; kind < 2; kind++)
                {
                    DryTubes.Join(kind == 0 ? holePieces : boxPieces, holeRuns, WholeTubes, 0.15f);   // (straighter than for the water: beside a bend's shell one would look into the hill)
                    foreach (var run in holeRuns)
                    {
                        float2 a = FloatingOrigin.ToWorldXZ(new Utm33(run.A.x, run.A.y)), b = FloatingOrigin.ToWorldXZ(new Utm33(run.B.x, run.B.y));
                        float lift = RoadConstants.RoadLift - UnderFloor, half = run.Half - DryTubes.Rock + RoadConstants.TunnelWallThick, up = run.Top - DryTubes.Rock + (kind != 0 ? RoadConstants.TunnelRoofThick(new TubeShape(1f, 5f)) : WholeTubes ? RoadConstants.TunnelWallThick : 1f) + UnderFloor;
                        // (An arch is cut to its shell's outside and no higher, 2026-12-28: up to a metre over the crown one looked in between the roof and the grass from the hill.)
                        tunnelHoles.Add((math.sqrt(Geometry2D.PolylineDist2(camera.xz, new List<float2> { a, b })), new Vector4(a.x, a.y, b.x, b.y), new Vector4(run.Ya + lift, run.Yb + lift, half, WholeTubes && kind == 0 ? -up : up)));   // (an arch is cut as an arch, the shader's negative top: over the shoulders of a box one looked into the hill)
                    }
                }
                tunnelHoles.Sort((x, y) => x.d.CompareTo(y.d));
            }
            Wings.Update(mouths, q => CarvedHeightAt(FloatingOrigin.ToUtm(q)), q => CarveMaskAt(FloatingOrigin.ToUtm(q)), OnRoad);
            Torghatten.AddHoles(camera, tunnelHoles);   // the hole through Torghatten (an arch profile), first
            int n = math.min(MaxTunnelHoles, tunnelHoles.Count);
            for (int i = 0; i < n; i++) { tunnelA[i] = tunnelHoles[i].a; tunnelB[i] = tunnelHoles[i].b; }
            if (n == 0 && tunnelHoleCount == 0) return;
            tunnelHoleCount = n;
            Shader.SetGlobalVectorArray(TunnelAId, tunnelA);
            Shader.SetGlobalVectorArray(TunnelBId, tunnelB);
            Shader.SetGlobalFloat(TunnelCountId, n);
            var box = new Vector4(float.MaxValue, float.MaxValue, float.MinValue, float.MinValue);
            for (int i = 0; i < n; i++)
            {
                float r = tunnelB[i].z + TunnelHoleOverlap;
                box.x = math.min(box.x, math.min(tunnelA[i].x, tunnelA[i].z) - r); box.y = math.min(box.y, math.min(tunnelA[i].y, tunnelA[i].w) - r);
                box.z = math.max(box.z, math.max(tunnelA[i].x, tunnelA[i].z) + r); box.w = math.max(box.w, math.max(tunnelA[i].y, tunnelA[i].w) + r);
            }
            Shader.SetGlobalVector(TunnelBoxId, box);
        }

        /// <summary>
        /// Bend a new tile's DTM edges onto the neighbours of its kind that are already in (see <see cref="StitchCoarse"/>):
        /// a correction that equals the difference on each such edge and fades out inside by a cosine. Where two stitched edges
        /// meet at a corner the Coons term keeps both exact. A tile that touches one only at a corner (the diagonal neighbour,
        /// no edge neighbour on either side of that corner) takes its corner sample too, so every two loaded tiles agree on every
        /// point they share and two edge neighbours never disagree at a corner (the mean is a fallback that cannot happen).
        /// </summary>
        void Stitch(TileKey key, NativeArray<float> h)
        {
            int n = TileScheduler.Samples, f = key.Kind == TileKind.Coarse ? StitchCoarse : StitchFine;
            float[] Edge(int di, int dj)
            {
                if (!Tiles.TryGetValue(new TileKey(key.Kind, key.I + di, key.J + dj), out var nb) || !nb.HasHeights) return null;
                var d = new float[n];
                for (int k = 0; k < n; k++)
                {
                    // Own edge sample k and the neighbour's sample on the same point (row-major, row = north).
                    int own = di < 0 ? k * n : di > 0 ? k * n + n - 1 : dj < 0 ? k : (n - 1) * n + k;
                    int other = di < 0 ? k * n + n - 1 : di > 0 ? k * n : dj < 0 ? (n - 1) * n + k : k;
                    d[k] = nb.Base[other] - h[own];
                }
                return d;
            }
            float[] w = Edge(-1, 0), e = Edge(1, 0), s = Edge(0, -1), no = Edge(0, 1);
            // Diagonal neighbours: the difference at the shared corner (NaN when an edge neighbour already fixes that corner).
            float Diag(int di, int dj, bool edgeFixed)
            {
                if (edgeFixed || !Tiles.TryGetValue(new TileKey(key.Kind, key.I + di, key.J + dj), out var nb) || !nb.HasHeights) return float.NaN;
                int own = (dj < 0 ? 0 : n - 1) * n + (di < 0 ? 0 : n - 1), other = (dj < 0 ? n - 1 : 0) * n + (di < 0 ? n - 1 : 0);
                return nb.Base[other] - h[own];
            }
            float dsw = Diag(-1, -1, w != null || s != null), dse = Diag(1, -1, e != null || s != null), dnw = Diag(-1, 1, w != null || no != null), dne = Diag(1, 1, e != null || no != null);
            if (w == null && e == null && s == null && no == null && float.IsNaN(dsw) && float.IsNaN(dse) && float.IsNaN(dnw) && float.IsNaN(dne)) return;
            var fall = new float[f];
            for (int i = 0; i < f; i++) fall[i] = 0.5f * (1 + math.cos(math.PI * i / f));
            float F(int i) => i < f ? fall[i] : 0f;
            float Corner(float[] a, int ka, float[] b, int kb) => a != null && b != null ? 0.5f * (a[ka] + b[kb]) : 0f;
            float sw = Corner(w, 0, s, 0), se = Corner(e, 0, s, n - 1), nw = Corner(w, n - 1, no, 0), ne = Corner(e, n - 1, no, n - 1);
            for (int r = 0; r < n; r++)
            {
                float fs = F(r), fn = F(n - 1 - r);
                bool band = fs > 0 || fn > 0;
                for (int c = 0; c < n; c++)
                {
                    if (!band && c == f) c = n - f;   // away from the south / north band only the west / east bands change
                    float fw = F(c), fe = F(n - 1 - c);
                    if (fw == 0 && fe == 0 && !band) continue;
                    float corr = 0;
                    if (w != null) corr += fw * w[r];
                    if (e != null) corr += fe * e[r];
                    if (s != null) corr += fs * s[c];
                    if (no != null) corr += fn * no[c];
                    if (w != null && s != null) corr -= fw * fs * sw;
                    if (e != null && s != null) corr -= fe * fs * se;
                    if (w != null && no != null) corr -= fw * fn * nw;
                    if (e != null && no != null) corr -= fe * fn * ne;
                    if (!float.IsNaN(dsw)) corr += F(math.max(c, r)) * dsw;
                    if (!float.IsNaN(dse)) corr += F(math.max(n - 1 - c, r)) * dse;
                    if (!float.IsNaN(dnw)) corr += F(math.max(c, n - 1 - r)) * dnw;
                    if (!float.IsNaN(dne)) corr += F(math.max(n - 1 - c, n - 1 - r)) * dne;
                    h[r * n + c] += corr;
                }
            }
        }

        /// <summary>Fine tiles fading in: advance, and hand the shader each slice's fade (TerrainGround.hlsl _FineFade).</summary>
        void AdvanceFades(float dt)
        {
            foreach (var t in Tiles.Values)
            {
                if (t.Key.Kind != TileKind.Fine || !t.HasHeights || t.Fade >= 1f) continue;
                t.Fade = math.min(1f, t.Fade + dt / FineFadeSeconds);
                fineFade[t.Slice] = t.Fade;
                fadesDirty = true;
                if (t.Fade >= 1f) GroundSet(t);
            }
            if (fadesDirty) { Shader.SetGlobalFloatArray(FineFadeId, fineFade); fadesDirty = false; }
        }

        /// <summary>The fade of the ready fine tile at (i, j), 0 where there is none.</summary>
        float FineFadeAt(int i, int j) => Tiles.TryGetValue(new TileKey(TileKind.Fine, i, j), out var t) && t.HasHeights ? t.Fade : 0f;

        static float Open(float fadeNeighbour, float d) => 1f - (1f - fadeNeighbour) * (1f - math.smoothstep(0f, FineBlendM, d));

        /// <summary>
        /// How much of the fine tile's ground shows at a point inside it (CPU twin of TerrainGround.hlsl FineWeight): its fade,
        /// times, for each side and corner within <see cref="FineBlendM"/>, 1 where a fully faded-in neighbour continues it and
        /// down to 0 at an outline with none. The product is the same seen from either tile of a shared edge.
        /// </summary>
        public float FineWeight(TerrainTile fine, Utm33 p)
        {
            float w = fine.Fade, s = TileScheduler.FineSize;
            float lx = (float)(p.E - fine.Key.Origin.E), ly = (float)(p.N - fine.Key.Origin.N), hx = s - lx, hy = s - ly;
            if (math.min(math.min(lx, ly), math.min(hx, hy)) >= FineBlendM) return w;
            int sx = lx < FineBlendM ? -1 : hx < FineBlendM ? 1 : 0, sy = ly < FineBlendM ? -1 : hy < FineBlendM ? 1 : 0;
            float dx = sx < 0 ? lx : hx, dy = sy < 0 ? ly : hy;
            int i = fine.Key.I, j = fine.Key.J;
            if (sx != 0) w *= Open(FineFadeAt(i + sx, j), dx);
            if (sy != 0) w *= Open(FineFadeAt(i, j + sy), dy);
            if (sx != 0 && sy != 0) w *= Open(FineFadeAt(i + sx, j + sy), math.sqrt(dx * dx + dy * dy));
            return w;
        }

        void CountLead(Utm33 focus)
        {
            var fk = TileKey.At(TileKind.Fine, focus);
            if (!fk.Equals(carFine))
            {
                carFine = fk;
                if (Tiles.TryGetValue(fk, out var ft) && ft.HasHeights)
                {
                    float lead = Time.realtimeSinceStartup - ft.ReadyAt;
                    FineEntered++; FineLeadSum += lead; FineLeadMin = math.min(FineLeadMin, lead);
                }
                else if (Scheduler.Contains(fk)) { FineLate++; RallyLog.Info($"stream: the car entered {fk} before its 1 m ground was ready"); }
            }
            var ck = TileKey.At(TileKind.Coarse, focus);
            if (!ck.Equals(carCoarse))
            {
                carCoarse = ck;
                if (!(Tiles.TryGetValue(ck, out var ct) && ct.HasHeights)) { CoarseLate++; RallyLog.Info($"stream: the car entered {ck} before its ground was ready"); }
            }
        }

        /// <summary>
        /// A tile's DTM arrived: upload the heights, carve the roads and show it — the clipmap draws the tile
        /// from this frame on. Coarse tiles may bring land cover and features at the same time (the tests do);
        /// the driver normally passes null here and calls <see cref="OnTileFeatures"/> when the slower
        /// Overpass / SR16 answers land, so a DEM is never held back by the OSM fetch (stream.js order).
        /// </summary>
        public void OnTileData(TileKey key, NativeArray<float> dtm, CoverRaster cover, Features features, double latitude)
        {
            if (!Tiles.TryGetValue(key, out var tile)) return;   // dropped while loading
            var view = (TileView)tile.UserData;
            SetClimate(tile, latitude);
            long t0 = FrameProbe.Start();
            tile.SetBase(dtm, b =>
            {
                if (key.Kind == TileKind.Coarse) Torghatten.OverrideGround(key.Origin, TileScheduler.CoarseCell, TileScheduler.Samples, b);   // the 1 m DTM's cliffs round the hole
                if (key.Kind == TileKind.Coarse) NatureGround.Override(key.Origin, TileScheduler.CoarseCell, TileScheduler.Samples, b);   // the sharp cliffs' ground (World/Nature)
                Stitch(key, b);
            });
            LowerLakeBedsIn(tile);   // lakes the tiles around already built; carved below or with the features
            if (key.Kind == TileKind.Fine) { tile.Fade = Clipmap != null ? 0f : 1f; fineFade[tile.Slice] = tile.Fade; fadesDirty = true; }
            GroundSet(tile);
            FrameProbe.Stop(".tile.upload", t0);
            var worldOrigin = FloatingOrigin.ToWorld(key.Origin, 0);
            view.Root = new GameObject(key.ToString());
            view.Root.transform.SetParent(Root, false);
            view.Root.transform.position = worldOrigin;
            if (key.Kind == TileKind.Coarse && (cover != null || features != null)) BuildFeaturesNow(tile, view, cover, features);
            else CarveSoon(tile);
            Shown(tile);
        }

        /// <summary>HeathLine at a tile's corners (SW, SE, NW, NE): neighbours share theirs, so the ground has no step between tiles.</summary>
        static float4 HeathCorners(TileKey key)
        {
            var o = key.Origin; double m = key.SizeM;
            return new float4(HeathLine.Share(o), HeathLine.Share(o + new double2(m, 0)), HeathLine.Share(o + new double2(0, m)), HeathLine.Share(o + new double2(m, m)));
        }

        void SetClimate(TerrainTile tile, double latitude)
        {
            tile.Latitude = latitude;
            tile.TreeLine = LandcoverSplat.TreeLine(latitude) + (Style != null ? Style.TreeLineOffset : 0);
            tile.SnowLine = LandcoverSplat.SnowLine(latitude) + (Style != null ? Style.SnowLineOffset : 0);
            var centre = tile.Key.Origin + new double2(tile.Key.SizeM / 2, tile.Key.SizeM / 2);
            Bioclimate.At(centre, out var zone, out var section);
            tile.PlantLine = HeathLine.Line(tile.TreeLine, HeathLine.Share(centre));
            tile.Kinds = TreeKinds.Shared(zone, section, latitude, centre.E, tile.PlantLine);
        }

        /// <summary>The tile's ground is in (built or restored): ready for the scheduler, in the clipmap tables from this frame on.</summary>
        void Shown(TerrainTile tile)
        {
            var key = tile.Key;
            Scheduler.MarkReady(key);
            tile.ReadyAt = Time.realtimeSinceStartup;
            if (key.Kind == TileKind.Coarse) tile.HoleMask = Scheduler.HoleMask(key.I, key.J);
            tablesDirty = true;
            TileReady?.Invoke(tile);
        }

        /// <summary>
        /// A coarse tile's land cover and OSM features arrived after its DTM: build the splat, the water and the
        /// houses, carve again (now with the house pads) and scatter the forest. Ignored for a dropped tile.
        /// </summary>
        public void OnTileFeatures(TileKey key, CoverRaster cover, Features features)
        {
            var steps = OnTileFeaturesSteps(key, cover, features);
            while (steps.MoveNext()) { }
        }

        /// <summary>
        /// <see cref="OnTileFeatures"/> one step per MoveNext (splat, water, houses, their collider, carve), so the driver can
        /// spread a tile's overlay over frames. Stops by itself when the tile is dropped in between.
        /// </summary>
        public System.Collections.IEnumerator OnTileFeaturesSteps(TileKey key, CoverRaster cover, Features features)
        {
            if (key.Kind != TileKind.Coarse || !Tiles.TryGetValue(key, out var tile) || !tile.HasHeights) yield break;
            var steps = BuildFeatures(tile, (TileView)tile.UserData, cover, features);
            while (steps.MoveNext())
            {
                yield return null;
                if (!Tiles.TryGetValue(key, out var live) || live != tile) yield break;
            }
        }

        void BuildFeaturesNow(TerrainTile tile, TileView view, CoverRaster cover, Features features)
        {
            var steps = BuildFeatures(tile, view, cover, features);
            while (steps.MoveNext()) { }
        }

        System.Collections.IEnumerator BuildFeatures(TerrainTile tile, TileView view, CoverRaster cover, Features features)
        {
            var key = tile.Key;
            view.Features = features; view.Cover = cover;
            long t0 = FrameProbe.Start();
            LandcoverSplat.Build(cover, features, tile.Grid, tile.Latitude, SplatRes, splatScratch, splat2Scratch, coverScratch, HeathCorners(key));
            if (KeepBakeData) { view.Splat = splatScratch.ToArray(); view.Splat2 = splat2Scratch.ToArray(); }
            FrameProbe.Stop(".ov.splat", t0);
            yield return null;   // the splat and the tree budget in two steps (one 170–280 ms step in the 2026-11-28 surveys)
            if (!Tiles.TryGetValue(key, out var still) || still != tile) yield break;
            t0 = FrameProbe.Start();
            UploadSplat(tile);
            FrameProbe.Stop(".ov.splat", t0);
            yield return null;
            // In steps too (the outlines and road cuts, the meshes, the beds): all of it in one frame was 75–80 ms on a phone (Rv 27, 2027-01-01). The old water stays until the new one is made.
            WaterBodies water = null;
            for (var steps = WaterSteps(tile, features, w => water = w); steps.MoveNext();) yield return null;
            yield return null;
            t0 = FrameProbe.Start();
            view.Water = water;
            ShowWater(tile, view);
            FrameProbe.Stop(".ov.water", t0);
            yield return null;
            if (view.Water.Lakes.Count > 0) for (var beds = BedSteps(tile); beds.MoveNext();) yield return null;   // this tile is carved at the end of its features
            t0 = FrameProbe.Start();
            // In steps (Buildings.BuildSteps): a town tile's 3 000 houses took ~100 ms in one frame. The old set stays until the new one is made.
            BuildingSet built = null;
            var houseSteps = Buildings.BuildSteps(features, key, p => tile.SampleBase(p), p => tile.Slope(p), Roads, s => built = s, begun: s => { view.Making?.DestroyMeshes(); view.Making = s; });
            double buildMs = 0; int buildSteps = 0;
            for (;;)
            {
                long th0 = System.Diagnostics.Stopwatch.GetTimestamp();
                bool more = houseSteps.MoveNext();
                buildMs += (System.Diagnostics.Stopwatch.GetTimestamp() - th0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency; buildSteps++;
                FrameProbe.Stop(".ov.buildings", t0);
                if (!more) break;
                yield return null;
                t0 = FrameProbe.Start();
            }
            view.Buildings?.DestroyMeshes();
            view.Buildings = built; view.Making = null;
            yield return null;
            t0 = FrameProbe.Start();
            long th = System.Diagnostics.Stopwatch.GetTimestamp();
            RallyObjects.Destroy(view.BuildingsObject);
            // The place now, not from the first step: the origin moves with the car while they are built, and whole blocks hung over another district (2026-12-28).
            view.BuildingsObject = Style != null ? Buildings.CreateTileObject(view.Buildings, HouseMaterial, view.Root.transform, FloatingOrigin.ToWorld(key.Origin, 0), colliders: false) : null;
            FrameProbe.Stop(".ov.collider", t0);
            // The MeshColliders bake as they are added, a few squares a frame (one town tile's collider was 50–80 ms in one frame).
            double colliderMs = (System.Diagnostics.Stopwatch.GetTimestamp() - th) * 1000.0 / System.Diagnostics.Stopwatch.Frequency, worstMs = colliderMs;
            int colliderSteps = 1;
            // The MeshColliders go in near the car only (UpdateHouseColliders): PhysX keeps a cooked copy of each (iPhone, 2026-12-16).
            view.HouseSolid = null;
            view.HouseColliders = view.BuildingsObject != null ? new MeshCollider[view.Buildings.ColliderMeshes.Count] : null;
            nextHouseColliders = 0;
            var hs = view.Buildings;
            if (hs.Count > 0)
            {
                int solidVerts = 0; foreach (var m in hs.ColliderMeshes) solidVerts += m.vertexCount;
                RallyLog.Info(FormattableString.Invariant($"overlay: {key} houses {hs.Count} of {features?.Buildings.Count ?? 0} footprints, {hs.Mesh?.vertexCount ?? 0} vertices ({solidVerts} in {hs.ColliderMeshes.Count} colliders), build {buildMs:F1} ms in {buildSteps} steps, colliders {colliderMs:F1} ms in {colliderSteps} steps (longest {worstMs:F1} ms)"));
                if (hs.Spruces.Count > 0) RallyLog.Info($"overlay: {key} {ChristmasDecor.Describe(hs.Spruces, key)}");
                if (hs.PolesWanted > 0) RallyLog.Info($"overlay: {key} {Flagpoles.Describe(hs.Poles, hs.PolesWanted, key)}");
            }
            yield return null;
            view.FeaturesIn = true;
            CarveSoon(tile);
            // The new pads also reach the fine tiles inside this tile and, near its border, the neighbours: carve those again.
            if (view.Water != null && view.Water.Rivers.Count > 0)   // its streams too (CollectSegments: RoadBody.Stream)
                foreach (var t in Tiles.Values)
                    if (t != tile && t.HasHeights && t.Key.Kind == TileKind.Fine && t.Key.RectDistance(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2)) <= key.SizeM) Requeue(t);
            if (view.Buildings != null && view.Buildings.Pads.Count > 0)
                foreach (var t in Tiles.Values)
                {
                    if (t == tile || !t.HasHeights || t.Key.RectDistance(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2)) > key.SizeM) continue;
                    var off = (float2)key.Origin.Minus(t.Key.Origin);
                    foreach (var pad in view.Buildings.Pads)
                    {
                        var p = pad; p.A += off; p.B += off;
                        if (PadReaches(p, t.Key.SizeM)) { Requeue(t); break; }
                    }
                }
        }

        Material houseMaterial;
        /// <summary>
        /// Rally/House (Resources/House: facade detail drawn in the shader, plan_20261202_norwegian_houses §2.1), made once; the
        /// style's vertex-colour material where the shader is missing or unsupported.
        /// </summary>
        Material HouseMaterial
        {
            get
            {
                if (houseMaterial != null) return houseMaterial;
                var shader = Resources.Load<Shader>("House/House");
                houseMaterial = shader != null && shader.isSupported ? new Material(shader) { name = "House" } : Style.BuildingMaterial;
                return houseMaterial;
            }
        }

        /// <summary>
        /// The splat layers and the cover in the scratch buffers go up to the tile's slices: the tree budget first (it depends on
        /// the roads loaded and the density setting, so a restored tile runs it again), then the CPU copy of the cover.
        /// </summary>
        void UploadSplat(TerrainTile tile)
        {
            var key = tile.Key;
            float budget = TreeBudget(tile, coverScratch);
            if (budget < 1f) RallyLog.Info($"overlay: {key} forest thinned to {budget:P0} of the land-cover density, from the road outward (tree budget {Vegetation?.Budget ?? 0} per tile)");
            CoarseAtlas.UploadSlice(CoarseAtlas.Splat, splatScratch, tile.Slice);
            CoarseAtlas.UploadSlice(CoarseAtlas.Splat2, splat2Scratch, tile.Slice);
            CoarseAtlas.UploadSlice(CoarseAtlas.Cover, coverScratch, tile.Slice);
            // CPU copy of the cover: the CPU scatter (no compute) and the verge plants (both paths) read it.
            if (tile.Cover.IsCreated) tile.Cover.Dispose();
            tile.Cover = new NativeArray<Color32>(coverScratch, Allocator.Persistent);
        }

        /// <summary>
        /// The tile's trees into the cover's alpha (LandcoverSplat.Budget): what the forest map asks for, full along the roads and as far
        /// behind them as the tile's budget goes. Returns the share that fits.
        /// </summary>
        float TreeBudget(TerrainTile tile, NativeArray<Color32> cover)
        {
            var key = tile.Key;
            var road = LandcoverSplat.RoadDistance((i, j) => Roads != null && Roads.AnyNear(key.Origin + new double2((i + 0.5) * 64, (j + 0.5) * 64), 48));
            float cell = tile.Key.SizeM / SplatRes;
            if (!tile.FullWood.IsCreated) tile.FullWood = new NativeArray<byte>(SplatRes * SplatRes, Allocator.Persistent);
            float scale = LandcoverSplat.Budget(cover, SplatRes, road, k => tile.PlantLine - tile.Grid.SampleCells((k % SplatRes + 0.5f) * cell / tile.Grid.CellM, (k / SplatRes + 0.5f) * cell / tile.Grid.CellM),
                Vegetation?.Budget ?? VegetationQuality.ForestBudget(VegetationQuality.Current, false), Vegetation != null ? Vegetation.Density : 1f,
                Vegetation?.Capacity ?? VegetationQuality.Room(false), ShrubBeltCells(tile), out float beltScale, tile.Kinds, tile.FullWood);
            tile.BeltScale = beltScale;
            if (beltScale < 1f) RallyLog.Info($"overlay: {key} shrub belt thinned to {beltScale:P0} (the room the forest leaves in the store)");
            return scale;
        }

        /// <summary>
        /// The mountain shrub belt's expected plants per cover cell (<see cref="ShrubBelt"/>, from the height at the cell's centre) at
        /// the current VEGETATION level, for the tree budget; null when the level has no belt.
        /// </summary>
        static System.Func<int, float> ShrubBeltCells(TerrainTile tile)
        {
            float share = ShrubBelt.Share(VegetationQuality.Current);
            if (share <= 0f || !tile.HasHeights) return null;
            float cell = tile.Key.SizeM / SplatRes, perCell = ShrubBelt.PerCell(cell) * share;
            return k => perCell * ShrubBelt.Weight(tile.Grid.SampleCells((k % SplatRes + 0.5f) * cell / tile.Grid.CellM, (k / SplatRes + 0.5f) * cell / tile.Grid.CellM),
                                                   tile.PlantLine, tile.SnowLine);
        }

        /// <summary>
        /// VEGETATION changed: every loaded coarse tile gets its tree budget again (the wall, the budget target) and its trees
        /// scattered again (the scatter queue, a few a frame like a new tile's).
        /// </summary>
        public void RefreshForest()
        {
            foreach (var t in Tiles.Values)
            {
                if (t.Key.Kind != TileKind.Coarse || !t.Cover.IsCreated || !t.HasHeights || t.UserData == null) continue;
                TreeBudget(t, t.Cover);
                CoarseAtlas.UploadSlice(CoarseAtlas.Cover, t.Cover, t.Slice);
                if (Vegetation != null && ((TileView)t.UserData).FeaturesIn && !scatterQueue.Contains(t)) scatterQueue.Add(t);
            }
        }

        /// <summary>A pad (segment in a tile's local metres) reaches into a tile of this size.</summary>
        static bool PadReaches(in CarveSegment p, float size)
            => math.max(p.A.x, p.B.x) + p.Reach >= 0 && math.max(p.A.y, p.B.y) + p.Reach >= 0 && math.min(p.A.x, p.B.x) - p.Reach <= size && math.min(p.A.y, p.B.y) - p.Reach <= size;

        /// <summary>Carve roads and building pads into a tile (from its base), then refresh the CPU copy and the forest.</summary>
        /// <summary>Milliseconds spent carving since the world was made (the stream's rates count it as road work).</summary>
        public double CarveMs { get; private set; }

        public void Carve(TerrainTile tile)
        {
            if (tile.Frozen) return;   // restored from a bake: its carve came with it (TileWorld.Bake.cs)
            long t0 = FrameProbe.Start(), tc = System.Diagnostics.Stopwatch.GetTimestamp();
            recarveQueue.Remove(tile);   // carved now with everything there is
            if (banded == tile) banded = null;
            int count = CollectSegments(tile, ref segsNative);
            tile.Carve(carver, segsNative, count);
            if (!carver.CpuSynchronous) tile.SyncCpu(GroundSet);   // the CPU heights follow the GPU carve when its readback lands
            else GroundSet(tile);
            FrameProbe.Stop(tile.Key.Kind == TileKind.Coarse ? ".carve.coarse" : ".carve.fine", t0);
            CarveMs += (System.Diagnostics.Stopwatch.GetTimestamp() - tc) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            AfterCarve(tile);
        }

        void AfterCarve(TerrainTile tile)
        {
            if (Vegetation != null && tile.Key.Kind == TileKind.Coarse && ((TileView)tile.UserData).FeaturesIn && !scatterQueue.Contains(tile)) scatterQueue.Add(tile);
        }

        /// <summary>A/B (PreviewShots -previewWideBeds turns it off): paths and railways dig the coarse ground no wider than they must (<see cref="CarveSegment.Fit"/>).</summary>
        public static bool FitPaths = true;

        /// <summary>Every road segment and house pad that reaches the tile, layer segments last, into <paramref name="into"/> (grown as needed).</summary>
        int CollectSegments(TerrainTile tile, ref NativeArray<CarveSegment> into)
        {
            segs.Clear();
            // A coarse tile widens its road segments by CoarseWiden (below): collect them by the widened reach too, or a road
            // 15–27 m outside the tile carved its neighbour but not it — a step at the shared edge (seam survey 2026-11-20).
            var b = tile.Key.Bounds;
            float widen = tile.Key.Kind == TileKind.Coarse ? tile.Key.CellM * 1.5f : 0f;
            Roads?.CollectCarveSegments(new Bounds25833(b.MinE - widen, b.MinN - widen, b.MaxE + widen, b.MaxN + widen), tile.Key.Origin, segs);
            int roadSegs = segs.Count;
            // Pads come from the coarse tiles that own the houses: the tile's own (a fine tile's parent) and the neighbours,
            // whose pads can reach across the border (each tile must carve the same pads on a shared edge).
            var coarseKey = tile.Key.Kind == TileKind.Coarse ? tile.Key : TileKey.At(TileKind.Coarse, tile.Key.Origin);
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var ck = new TileKey(TileKind.Coarse, coarseKey.I + di, coarseKey.J + dj);
                    if (!Tiles.TryGetValue(ck, out var coarse) || ((TileView)coarse.UserData).Buildings == null) continue;
                    var off = (float2)ck.Origin.Minus(tile.Key.Origin);
                    foreach (var pad in ((TileView)coarse.UserData).Buildings.Pads)
                    {
                        var p = pad; p.A += off; p.B += off;
                        if (!PadReaches(p, tile.Key.SizeM)) continue;
                        segs.Add(p);
                    }
                }
            // Drawn streams of the coarse tile and its neighbours (RoadBody.Stream): after every ground claimant, before the layers. Fine
            // tiles only: they follow the roads, so every stream beside a road is in one, and on the 8 m grid a 2–4 m stream is under a texel
            // (in the coarse carve they cost +10 % carve time in Lillehammer, 2026-12-14).
            bool streams = CarveStreams && tile.Key.Kind == TileKind.Fine;
            for (int dj = -1; dj <= 1 && streams; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var ck = new TileKey(TileKind.Coarse, coarseKey.I + di, coarseKey.J + dj);
                    if (!Tiles.TryGetValue(ck, out var coarse) || !(((TileView)coarse.UserData).Water is WaterBodies wb) || wb.Rivers.Count == 0) continue;
                    var off = (float2)wb.Origin.Minus(tile.Key.Origin);
                    foreach (var river in wb.Rivers)
                    {
                        // Its box first (kept per river): a town's coarse tiles hold thousands of stream points, and every carve of every
                        // tile around them went through all of them (+25 % carve time in Lillehammer, 2026-12-14).
                        if (river.Points.Count < 2) continue;
                        if (!streamBoxes.TryGetValue(river, out var sbox))
                        {
                            float2 lo = river.Points[0], hi = lo;
                            foreach (var q in river.Points) { lo = math.min(lo, q); hi = math.max(hi, q); }
                            sbox = new StreamBox { Box = new float4(lo - river.Half - StreamBank, hi + river.Half + StreamBank) };
                            streamBoxes.Add(river, sbox);
                        }
                        var box = sbox.Box;
                        if (box.z + off.x < 0 || box.w + off.y < 0 || box.x + off.x > tile.Key.SizeM || box.y + off.y > tile.Key.SizeM) continue;
                        for (int i = 0; i + 1 < river.Points.Count; i++)
                        {
                            var s = new CarveSegment { A = river.Points[i] + off, B = river.Points[i + 1] + off, HalfWidth = river.Half + StreamBank, Flags = RoadBody.Stream };
                            if (PadReaches(s, tile.Key.SizeM)) streamScratch.Add(s);
                        }
                    }
                }
            // The 8 m coarse grid is drawn with bilinear weights: a texel up to one diagonal cell (11.3 m) from a point on
            // the ribbon pulls the terrain there. Widen the coarse flat band by that much and sink it by CarveMargin, so a
            // coarse-only stretch of road (no 1 m tile yet) does not poke through the ribbon either (on steep side roads near
            // a junction the bilinear excess reaches ~0.25 m; the gap it leaves is only seen far away, where only coarse tiles are).
            if (tile.Key.Kind == TileKind.Coarse)
                for (int i = 0; i < roadSegs; i++)
                {
                    var c = segs[i];
                    // A tunnel's claim reaches as far as the widened road's, though its footprint stays: past the portal, further from the tube than its own reach, the road's end dug a pit of 10 m beside it (59.93602, 10.78960; 31 Dec 2026).
                    if ((c.Flags & CarveSegment.TunnelOnly) != 0) { c.Shoulder += tile.Key.CellM * 1.5f; segs[i] = c; }
                    if ((c.Flags & CarveSegment.Layer) != 0) continue;   // a bridge span's / tunnel's claim is its own, no more
                    if (FitPaths && (c.Flags & CarveSegment.Path) != 0) c.Flags |= CarveSegment.Fit; else { c.HalfWidth += CarveSegment.CoarseWiden; c.Flags |= CarveSegment.Widened; }
                    c.Ha -= RoadConstants.CarveMargin; c.Hb -= RoadConstants.CarveMargin;
                    segs[i] = c;
                }
            // Layer segments (bridge spans, tunnels) last: the compute carve runs in batches and decides a layer segment against
            // the ground roads found so far (Carve.compute), so those must all be in first.
            segs.AddRange(streamScratch); streamScratch.Clear();
            layerScratch.Clear();
            for (int i = 0; i < segs.Count; i++) if ((segs[i].Flags & CarveSegment.Layer) != 0) layerScratch.Add(segs[i]);
            if (layerScratch.Count > 0) { segs.RemoveAll(c => (c.Flags & CarveSegment.Layer) != 0); segs.AddRange(layerScratch); }
            if (!into.IsCreated || segs.Count > into.Length) { if (into.IsCreated) into.Dispose(); into = new NativeArray<CarveSegment>(math.ceilpow2(math.max(segs.Count, 1)), Allocator.Persistent); }
            for (int i = 0; i < segs.Count; i++) into[i] = segs[i];
            return segs.Count;
        }

        // ---- The CPU carve of a coarse tile in bands of rows (WebGL 2 has no compute): a town tile's carve was one 120–420 ms
        // step in the 2026-11-28 drive surveys. The bands write a scratch copy, so the car and the drawn ground keep the old
        // carve until the new one is complete; the tile stays in the re-carve queue meanwhile (its roads are not shown before).

        TerrainTile banded;            // the coarse tile being carved in bands, null when none
        int bandedRow, bandedCount;
        bool bandedAgain;              // new roads or pads reached it meanwhile: carve it once more when done
        NativeArray<CarveSegment> bandedSegs;
        NativeArray<float> bandedHeights;
        NativeArray<byte> bandedMask;

        bool Banded(TerrainTile t) => carver is CpuCarver && t.Key.Kind == TileKind.Coarse;

        /// <summary>Into the re-carve queue (or "once more" for the tile being carved in bands).</summary>
        void Requeue(TerrainTile t)
        {
            if (t.Frozen) return;
            if (t == banded) bandedAgain = true;
            else if (!recarveQueue.Contains(t)) recarveQueue.Add(t);
        }

        /// <summary>
        /// Carve now, or for a coarse tile on the CPU path in bands from now on while the frame's budget lasts (all at once
        /// when nothing limits it: tests, tools). The fine tiles, the compute path and the explicit <see cref="RecarveWithin"/> carve at once.
        /// </summary>
        void CarveSoon(TerrainTile tile)
        {
            if (tile.Frozen) return;
            if (!Banded(tile)) { Carve(tile); return; }
            Requeue(tile);
            if (banded == null || banded == tile) { if (banded == null) StartBands(tile); while (banded == tile && CarveBand() && WorkBudget.Left) { } }
        }

        void StartBands(TerrainTile tile)
        {
            banded = tile; bandedRow = 0; bandedAgain = false;
            bandedCount = CollectSegments(tile, ref bandedSegs);
            int n = tile.Grid.N * tile.Grid.N;
            if (!bandedHeights.IsCreated || bandedHeights.Length != n)
            {
                if (bandedHeights.IsCreated) { bandedHeights.Dispose(); bandedMask.Dispose(); }
                bandedHeights = new NativeArray<float>(n, Allocator.Persistent); bandedMask = new NativeArray<byte>(n, Allocator.Persistent);
            }
        }

        /// <summary>One band of the tile being carved; at the last one its heights and mask go in and up. False when it is done.</summary>
        bool CarveBand()
        {
            var tile = banded;
            long t0 = FrameProbe.Start(), tc = System.Diagnostics.Stopwatch.GetTimestamp();
            int n = tile.Grid.N;
            int rows = math.min(CpuCarver.BandRows, n - bandedRow);
            CpuCarver.CarveRows(tile, bandedSegs, bandedCount, bandedRow, rows, bandedHeights, bandedMask);
            bandedRow += rows;
            bool done = bandedRow >= n;
            if (done)
            {
                bandedHeights.CopyTo(tile.Grid.Heights); bandedMask.CopyTo(tile.Mask);
                tile.Grid.Version++;
                tile.UploadHeights();
                tile.CpuInSync = true;
                banded = null;
                if (!bandedAgain) recarveQueue.Remove(tile);
                AfterCarve(tile);
                GroundSet(tile);
            }
            FrameProbe.Stop(".carve.coarse", t0);
            CarveMs += (System.Diagnostics.Stopwatch.GetTimestamp() - tc) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            return !done;
        }

        /// <summary>
        /// Scatter the forest of the nearest queued tile within <see cref="VegetationRenderer.Reach"/> (see <see cref="scatterQueue"/>).
        /// Tiles further off wait in the queue (no tree is drawn there); when the store is full the farthest tile gives its place up and
        /// waits again (2026-12-23: 40 tiles of trees were held for the 4 to 9 within the draw distance). A tile just planted waits
        /// <see cref="VegetationRenderer.Settle"/>, so the carves that follow each other while its neighbours load collapse into one.
        /// </summary>
        public void ScatterNext(Utm33 focus)
        {
            int best = -1; double near = VegetationRenderer.Reach;
            for (int i = 0; i < scatterQueue.Count; i++)
            {
                double d = scatterQueue[i].Key.RectDistance(focus);
                if (d < near && (Vegetation == null || Vegetation.Settled(scatterQueue[i]))) { near = d; best = i; }
            }
            if (best < 0) return;
            var tile = scatterQueue[best];
            scatterQueue.RemoveAt(best);
            var given = Vegetation?.MakeRoom(tile, focus);
            if (given != null) scatterQueue.Add(given);
            if (Tiles.TryGetValue(tile.Key, out var live) && live == tile) Vegetation?.ScatterTile(tile, CemeteryTrees(tile), KeepClear(tile));   // + the cemetery trees (TileWorld.Cemeteries.cs)
        }

        readonly List<CarveSegment> clearScratch = new List<CarveSegment>();
        System.Func<TerrainTile, List<PathMask.Line>> keepClear;

        /// <summary>What no tree may grow through besides the carve mask: the tile's paths (<see cref="PathsOf"/>), the clearings under its power lines, the open ground of the landmarks and its bridge decks.</summary>
        List<PathMask.Line> KeepClear(TerrainTile tile)
        {
            var lines = PathsOf?.Invoke(tile.Key) ?? new List<PathMask.Line>();
            if ((tile.UserData as TileView)?.Features is Features map) PathMask.AddPowerLines(map.PowerLines, tile.Key.Origin, lines);
            Landmarks.AddClearings(new double2(tile.Key.Origin.E, tile.Key.Origin.N), tile.Key.SizeM, lines);
            if (Roads == null || Roads.BridgeSegmentCount == 0) return lines;
            var b = tile.Key.Bounds; const float r = 12f;
            // In strips (2026-12-27): all segments of a dense Oslo tile at once were 6 MB of doubling arrays in one frame, only to find the few on bridges, and the web heap never gives such a step back.
            const int Strips = 8; float strip = tile.Key.SizeM / (float)Strips;
            for (int k = 0; k < Strips; k++)
            {
                float lo = k == 0 ? -r : k * strip, hi = k == Strips - 1 ? tile.Key.SizeM + r : (k + 1) * strip;
                clearScratch.Clear();
                Roads.CollectCarveSegments(new Bounds25833(b.MinE - r, b.MinN + lo, b.MaxE + r, b.MinN + hi), tile.Key.Origin, clearScratch);
                PathMask.AddDecks(clearScratch, lines, k == 0 ? float.NegativeInfinity : lo, k == Strips - 1 ? float.PositiveInfinity : hi);
            }
            return lines;
        }

        /// <summary>Queue every ready tile overlapping the box for a carve (<see cref="recarveQueue"/>).</summary>
        public void QueueRecarveWithin(Bounds25833 box)
        {
            foreach (var t in Tiles.Values)
            {
                if (!t.HasHeights) continue;
                var b = t.Key.Bounds;
                if (b.MaxE < box.MinE || b.MinE > box.MaxE || b.MaxN < box.MinN || b.MinN > box.MaxN) continue;
                Requeue(t);
            }
        }

        /// <summary>Carve queued tiles, nearest to the car first: at least one per frame, more while the streaming budget lasts.</summary>
        void RecarveQueued(Utm33 focus)
        {
            // The carves get at least a quarter of the frame's budget even when the tile results spent it all: with one band per
            // frame a loading start area (40 tiles queued behind the overlays) took 17 s to carve, a whole carve per frame 4 s.
            long since = System.Diagnostics.Stopwatch.GetTimestamp();
            double floorMs = 0.25 * WorkBudget.FrameMs;
            bool Spent() => !WorkBudget.Left && (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency >= floorMs;
            while (recarveQueue.Count > 0)
            {
                // A coarse tile carving in bands goes on first, to its end (a band per step, at least one per frame).
                if (banded != null) { CarveBand(); if (Spent()) return; continue; }
                int best = 0; double bestD = double.MaxValue;
                for (int i = 0; i < recarveQueue.Count; i++) { double d = recarveQueue[i].Key.RectDistance(focus); if (d < bestD) { bestD = d; best = i; } }
                var t = recarveQueue[best];
                if (Banded(t)) StartBands(t);
                else Carve(t);
                if (Spent()) return;
            }
        }

        /// <summary>fine.js recarveWithin: new roads arrived for a tile → every ready tile overlapping the box carves again, now.</summary>
        public void RecarveWithin(Bounds25833 box)
        {
            foreach (var kv in Tiles)
            {
                var t = kv.Value;
                if (!t.HasHeights) continue;
                var b = t.Key.Bounds;
                if (b.MaxE < box.MinE || b.MinE > box.MaxE || b.MaxN < box.MinN || b.MinN > box.MaxN) continue;
                Carve(t);
            }
        }

        void OnRebased(double2 delta)
        {
            // World = UTM − origin: moving the origin by delta moves everything by −delta.
            Root.position -= new Vector3((float)delta.x, 0, (float)delta.y);
            PropColliders?.Shift(new float3(-(float)delta.x, 0, -(float)delta.y));
            tablesDirty = true;
            tunnelHoleSegs = -1;   // the holes are in world coordinates: send them again
        }

        // ---- IGround -----------------------------------------------------------------------------------

        TerrainTile fineCache, coarseCache;

        TerrainTile TileFor(TileKind kind, Utm33 p)
        {
            ref var cache = ref (kind == TileKind.Fine ? ref fineCache : ref coarseCache);
            if (cache != null && cache.HasHeights && cache.Grid.Bounds.Contains(p) && Tiles.ContainsKey(cache.Key)) return cache;
            if (Tiles.TryGetValue(TileKey.At(kind, p), out var t) && t.HasHeights) { cache = t; return t; }
            return null;
        }

        /// <summary>How much of the ground drawn at a point is the fine (1 m) terrain, 0..1.</summary>
        public float FineCover(Utm33 p) => TileFor(TileKind.Fine, p) is { } f ? FineWeight(f, p) : 0f;

        /// <summary>
        /// The fine tile's value blended into the coarse one by <see cref="FineWeight"/> (TerrainGround.hlsl does the same), the
        /// coarse value alone outside fine tiles, the fine value alone where the coarse tile is not in, else 0 (the sea).
        /// </summary>
        float Blended(Utm33 p, Func<TerrainTile, Utm33, float> value, float coarseScale = 1f)
        {
            var f = TileFor(TileKind.Fine, p);
            float w = f != null ? FineWeight(f, p) : 0f;
            if (w >= 1f) return value(f, p);
            var c = TileFor(TileKind.Coarse, p);
            if (c == null) return f != null ? value(f, p) : 0f;
            float vc = value(c, p) * coarseScale;
            return f != null ? math.lerp(vc, value(f, p), w) : vc;
        }

        static readonly Func<TerrainTile, Utm33, float> CarvedOf = (t, p) => t.Grid.Sample(p), MaskOf = (t, p) => t.SampleMask(p), BaseOf = (t, p) => t.SampleBase(p);

        /// <summary>Carved ground without the road ribbon (stream.js sample): fine tile blended into coarse (<see cref="Blended"/>), else 0 (the sea).</summary>
        public float CarvedHeightAt(Utm33 p) => Blended(p, CarvedOf);

        /// <summary>The carve mask the clipmap reads (1 on a road's flat band), fine blended into coarse; CPU path only.</summary>
        public float CarveMaskAt(Utm33 p) => Blended(p, MaskOf);

        /// <summary>
        /// The verge tone the terrain shader paints (TerrainGround.hlsl GroundCover's mask): the fine tile's carve mask, else a
        /// faint 0.35 × the coarse one (its flat band is widened, see <see cref="Carve"/>). CPU path only (the seam survey, tests).
        /// </summary>
        public float VergeMaskAt(Utm33 p) => Blended(p, MaskOf, 0.35f);

        /// <summary>Natural ground (stream.js sampleBase): the untouched DTM, fine blended into coarse like the drawn ground.</summary>
        public float BaseHeightAt(Utm33 p) => Blended(p, BaseOf);

        /// <summary>
        /// The bridge deck under a point (within its rails): of several over each other the highest one the asker can be on, not more than DeckCatch over <see cref="ReferenceY"/>, whichever centre line
        /// is nearer. On the upper of two decks the lower one answered, and the car fell 7 m through the bridge (Kværner, 59.90342, 10.78315; 31 Dec 2026). Decks up to <see cref="OverlapMost"/> apart lie
        /// beside or partly on one another: the nearest of them, and <see cref="Drawn"/> finds what is drawn on top. An asker without a height (scenery, a start before its level is known) gets the nearest
        /// deck of all, as before. Under every deck the ground below answers.
        /// </summary>
        bool OnDeck(Utm33 p, out RoadHit b)
        {
            b = default;
            if (Roads == null || Roads.BridgeSegmentCount == 0) return false;
            if (!float.IsNaN(ReferenceY) && Roads is IDeckLevels dl)
                return dl.HighestDeck(p, 16, ReferenceY + RoadConstants.DeckCatch - RoadConstants.DeckTop(0f), OverlapMost, out b) && b.Distance <= RoadConstants.DeckHalf(b.Half);
            if (!Roads.Nearest(p, 16, RoadLayer.Deck, out b) || b.Distance > RoadConstants.DeckHalf(b.Half)) return false;
            return float.IsNaN(ReferenceY) || ReferenceY >= RoadConstants.DeckTop(b.RoadY) - RoadConstants.DeckCatch;
        }

        /// <summary>
        /// The nearest road on the ground, unless a bridge deck or a tunnel at about its height is nearer (and within its carve
        /// reach): the carve gives such a cell to the bridge / tunnel and leaves it natural (CarveJob), so the approach road's end
        /// cap does not reach under the deck or into the mountain over a portal. A deck or tunnel more than PassOver above or
        /// below the road passes over / under it and takes nothing from it (the carve's rule too).
        /// </summary>
        bool GroundRoad(Utm33 p, double limit, out RoadHit q)
        {
            if (!RoadOutside(p, limit, out q)) return false;
            if (Roads.BridgeSegmentCount > 0 && Roads.Nearest(p, q.Distance, RoadLayer.Deck, out var b) && b.Distance < q.Distance
                && b.Distance <= RoadConstants.DeckHalf(b.Half) + RoadConstants.MaxEarthwork && math.abs(b.RoadY - q.RoadY) < RoadConstants.PassOver) return false;
            // The tube InTunnel has there: asked for within the road's distance it was another one where tubes fork at the mouth (Kristiansand 58.15395, 7.99543: neither had the point; 27 Dec 2026).
            return Roads.TunnelSegmentCount == 0 || !Roads.Nearest(p, 16, RoadLayer.Tunnel, out var t) || (t = TubeAtLevel(p, t)).Distance >= q.Distance
                || t.Distance > t.TubeHalf + RoadConstants.TunnelWallThick + RoadConstants.MaxEarthwork || math.abs(t.RoadY - q.RoadY) >= RoadConstants.PassOver;
        }

        /// <summary>A car this near (m) a road's level is on it; a road more than <see cref="BesideStep"/> off it is another one.</summary>
        const float OwnLevel = 0.7f, BesideStep = 1f;

        /// <summary>The road on the ground at a point, whatever deck or tube is there too: <see cref="GroundRoad"/> and <see cref="InTunnel"/> ask for the same one, so that one of them has every point at a mouth.</summary>
        bool RoadOutside(Utm33 p, double limit, out RoadHit q)
        {
            if (Roads == null || !Roads.Nearest(p, limit, RoadLayer.Ground, out q)) { q = default; return false; }
            // A car road wins on its own carriageway (owner 2026-12-17, Solli plass): a busway with tram rails or a pedestrian street whose band
            // overlaps it was the nearest there, closed to cars (learner mode held the car) and graded up to 0.5 m higher (the car climbed it).
            if (CarRoadWins && Roads is IDrivableRoads dr && !dr.CarWay(q.Id) && Roads is ICarRoads cr && cr.NearestCarRoad(p, limit, RoadLayer.Ground, out var c)
                && c.Distance <= c.Half && math.abs(c.RoadY - q.RoadY) < RoadConstants.PassOver) q = c;
            // Where a road runs over a tunnel's mouth it ranked first, 9 m up, and the road into the mouth had nothing to say: mountain across the lane (60.42679, 5.59230; 27 Dec 2026). A car on the flat of a road at its own height is on that one.
            if (!float.IsNaN(ReferenceY) && math.abs(q.RoadY - ReferenceY) > RoadConstants.PassOver && Roads is ITubeLevels l && l.NearestAtLevel(p, limit, RoadLayer.Ground, ReferenceY, out var own) && own.Distance <= RoadConstants.FlatHalf(own.Half)) q = own;
            // The other road only a little higher (or lower): a car in its own lane at its own level stays on it. A slip road 3.1 m up beside the E18 had the lane for 3 m where the car was 2.4 m under it (59.89961, 10.75749;
            // 31 Dec 2026, Tools/drivescan). Asked for at a level turned away from the other road, so that it is not the answer again.
            else if (!float.IsNaN(ReferenceY) && math.abs(q.RoadY - ReferenceY) > BesideStep && Roads is ITubeLevels m && m.NearestAtLevel(p, limit, RoadLayer.Ground, ReferenceY + math.sign(ReferenceY - q.RoadY) * (RoadConstants.PassOver - BesideStep), out var lane)
                && lane.Distance <= lane.Half && math.abs(ReferenceY - (lane.RoadY + RoadConstants.RoadLift)) < OwnLevel) q = lane;
            return true;
        }

        /// <summary>
        /// The road tunnel the asker is in at a point: within the tube's plan out to the outside of its walls (a car rubbing the
        /// wall keeps the floor under its wheels), below its wall's top (<see cref="ReferenceY"/>, the car's base; NaN — the car being placed, the
        /// camera, a sign post — counts as inside), and not past a portal (where the road outside at the same height is nearer:
        /// the bisector, as for bridge decks). The mountain over a tunnel is the ground for an asker above the roof.
        /// </summary>
        /// <summary>How far past a tube wall's outside a car still reads the tube's floor (<see cref="InTunnel"/>).</summary>
        public const float TunnelRockReach = 1f;

        bool InTunnel(Utm33 p, out RoadHit t)
        {
            t = default;
            if (Roads == null || Roads.TunnelSegmentCount == 0) return false;
            // A car (ReferenceY set) is in it a metre further, into the rock: a wheel that crossed the 0.6 m wall in one step (100 km/h
            // sideways at 20 fps moves 1.4 m) must still read the floor, or the car is lifted onto the mountain over the wall and the
            // wall's sweep (at the car's height) misses it. Since the tubes follow the road's width (2026-11-25) the walls stand closer.
            if (!Roads.Nearest(p, 16, RoadLayer.Tunnel, out t)) return false;
            t = TubeAtLevel(p, t);
            if (t.Distance > t.TubeHalf + RoadConstants.TunnelWallThick + (float.IsNaN(ReferenceY) ? 0 : TunnelRockReach)) return false;
            // Above the wall's top: no car stands that high in a tube (its base rides the floor), so it is on the ground over it. The crown + 1 m
            // it was let a car on the thin cover over a portal's first metres (owner 2026-12-20, Tåsentunnelen: the ramp's loop 6 m over a street
            // tube's floor, under its crown + 1) read the tube's floor and drop through the ground into it.
            if (!float.IsNaN(ReferenceY) && ReferenceY > t.RoadY + (TubeRules ? RoadConstants.TunnelWall : RoadConstants.TunnelCrown(t.Half, t.Tube) + 1f)) return false;
            // On a road on the ground (its flat band) a pass-over above the tube's road, at a level nearer the asker's than the tube's floor: on
            // that road, beside or over the tube under the roof height the tube is drawn with (owner 2026-12-20, Tåsentunnelen: the exit ramp
            // climbs past a street tube's portal and loops over its first metres 4.5 m over its floor; the car's wheels read the tube, it dropped
            // into it, and the learner guide held it).
            if (TubeRules && !float.IsNaN(ReferenceY) && Roads.Nearest(p, 16, RoadLayer.Ground, out var beside) && beside.Distance <= RoadConstants.FlatHalf(beside.Half)
                && beside.RoadY - t.RoadY > RoadConstants.PassOver && math.abs(ReferenceY - beside.RoadY) < math.abs(ReferenceY - t.RoadY)) return false;
            // The road outside is the one GroundRoad has there, or neither would answer: a side road ending at the portal's node was nearer than the tube, the main road ranked first and was farther, and the
            // mountain stood 2.7 m up across the right lane (E18 59.31435, 10.37010: the car thrown up and out at 200 km/h; 27 Dec 2026, Tools/drivescan).
            return !(RoadOutside(p, 16, out var g) && g.Distance < t.Distance && math.abs(g.RoadY - t.RoadY) < RoadConstants.PassOver);
        }

        /// <summary>
        /// The layered-ground rule (owner 2026-12-20: bridges, tunnels and bumps as general rules): an asker with a level (a car: <see cref="ReferenceY"/>)
        /// stands on the surface under it whose road is nearest its own level - of the tubes whose plan covers the point (<see cref="TubeAtLevel"/>) and
        /// a road on the ground whose flat band covers it (a pass-over, <see cref="InTunnel"/>) - and never in a tube above that tube's wall top.
        /// Which surface it is cannot be decided once when the network is built: the same plan point has two floors (a ramp over its main tube, a
        /// street over a portal), and only the asker's height tells them apart. What is built once is the data it reads: each segment's graded
        /// level and layer (RoadGraph: ground, deck, tube), the tubes' pieces and rooms (TunnelMesh), and the props placed against them.
        /// A/B switch (tests, previews): false gives the rule before 2026-12-20 (the nearest tube by the distance past its flat band, inside it up
        /// to crown + 1 m whatever road runs over it).
        /// </summary>
        public static bool TubeRules = true;
        /// <summary>Metres of centre-line distance one metre of level gap weighs (<see cref="TubeAtLevel"/>): a car stays on its own floor under the
        /// other tube's line unless it is clearly on that one, so it never jumps up a step it drove beside.</summary>
        public const float LevelWeight = 2f;

        /// <summary>
        /// At a split inside the mountain (owner 2026-12-20, Tåsentunnelen: the exit ramp to Bergrådveien climbs out of Ring 3's westbound tube,
        /// its centre line 1–2 m from the main tube's while 1–5 m higher), the main tube ranked first by the distance past its wider flat band:
        /// a car on the ramp read the main tube's floor, dropped onto it and ran into its north wall where the ramp leaves it, and stuck there.
        /// For an asker with a level (<see cref="ReferenceY"/>) the other tube under the point wins when its centre-line distance plus the gap
        /// between its road and the asker's height (× <see cref="LevelWeight"/>) is less than <paramref name="best"/>'s: the tube the car is on and in. NaN (a sign post, the
        /// camera, a car being placed): <paramref name="best"/>, as before.
        /// </summary>
        public RoadHit TubeAtLevel(Utm33 p, in RoadHit best)
        {
            var t = BestOfTwo(p, best);
            // Three tubes over a point (an exit's loop under the fork it left, Kristiansand 58.15327, 7.99323: two ways of it 9 m below ranked first and second, and the car in the upper tube stood on
            // the mountain, 34 m up; 27 Dec 2026, Tools/drivescan): with neither at the asker's level, the nearest that is.
            if (!TubeRules || float.IsNaN(ReferenceY) || Roads.TunnelSegmentCount < 3 || math.abs(ReferenceY - t.RoadY) <= RoadConstants.TunnelWall || !(Roads is ITubeLevels tl)) return t;
            return tl.NearestAtLevel(p, 16, RoadLayer.Tunnel, ReferenceY, out var own) && own.Distance <= own.TubeHalf ? own : t;
        }

        RoadHit BestOfTwo(Utm33 p, in RoadHit best)
        {
            if (!TubeRules || float.IsNaN(ReferenceY) || !(Roads is ITubeLevels tl) || Roads.TunnelSegmentCount < 2) return best;
            if (!tl.NearestTubeExcept(p, 16, best.Id, out var other) || other.Distance > other.TubeHalf) return best;
            // In its own lane, at its own level, a car is on that road, however near the other's centre line is (Vålerenga, 59.90134, 10.78073: 47 cm up and down again).
            if (best.Distance <= best.Half && other.Distance > other.Half && math.abs(ReferenceY - (best.RoadY + RoadConstants.RoadLift)) < OwnLevel) return best;
            float Score(in RoadHit h) => (float)h.Distance + LevelWeight * math.abs(ReferenceY - (h.RoadY + RoadConstants.RoadLift));
            return Score(other) < Score(best) ? other : best;
        }

        /// <summary>The tunnel floor at a lateral distance: the ribbon on the carriageway and shoulder, the carved terrace height out to the wall.</summary>
        static float TunnelFloor(in RoadHit t) => t.RoadY + RoadConstants.RoadLift + math.max(RoadConstants.TubeLift((float)t.Distance, t.Half, t.Depth), RoadConstants.CarveLift);

        /// <summary>The OSM way of the road tunnel at a point (<see cref="InTunnel"/>).</summary>
        public bool TunnelWayAt(float2 xz, out long way)
        {
            bool inside = InTunnel(FloatingOrigin.ToUtm(xz), out var t);
            way = inside ? t.Id : 0;
            return inside;
        }

        /// <summary>ILayeredGround.TunnelAt: see <see cref="InTunnel"/>; heights and the centre point in world space.</summary>
        public bool TunnelAt(float2 xz, out TunnelSpot spot)
        {
            spot = default; spot.Daylight = 1f;
            if (!InTunnel(FloatingOrigin.ToUtm(xz), out var t)) return false;
            float d = (float)t.Distance;
            spot.Floor = TunnelFloor(t);
            spot.Roof = t.RoadY + RoadConstants.TunnelRoofAt(d, t.Half, t.Tube);
            spot.Crown = t.RoadY + RoadConstants.TunnelCrown(t.Half, t.Tube);
            spot.Centre = FloatingOrigin.ToWorldXZ(new Utm33(t.Point.x, t.Point.y));
            spot.Tangent = (float2)t.Tangent;
            spot.Lateral = d * t.Side;
            spot.Half = t.TubeHalf;
            spot.Daylight = RoadConstants.TunnelDaylight(t.Depth);
            return true;
        }

        /// <summary>
        /// car.js groundAt: inside a road corridor the engineered profile from the natural ground plus the
        /// ribbon lift (so the tyres ride the ribbon, not the carve under it); elsewhere the carved ground.
        /// On a bridge the deck: the ribbon on the carriageway, the slab's top out to the rails.
        /// </summary>
        public float HeightAt(float2 xz)
        {
#if UNITY_EDITOR
            HeightCalls++;
#endif
            var p = FloatingOrigin.ToUtm(xz);
            if (InTunnel(p, out var tn)) return TunnelFloor(tn);
            if (OnDeck(p, out var b))
            {
                float bd = (float)b.Distance;
                // Two decks beside each other may lie partly on one another (the halves of a bridge at two heights, Nygårdstangen in Bergen 60.3858, 5.3366): the car stands on the one drawn on top, as on the ground.
                if (bd <= b.Half + RoadConstants.ShoulderOf(b.Half)) return Drawn(p, b.RoadY + RoadConstants.RoadLift + RoadConstants.SurfaceLift(bd, b.Half));
                // Past the deck's carriageway (its slab edge, the round end past its last sample) a ground road's carriageway at the deck's height
                // wins: the street crossing at a bridge end (Oslo, Schweigaards gate 59.9083,10.7558, 2026-12-17: the slab top stood 0.39 m over it).
                if (CarRoadWins && Roads.Nearest(p, 24, RoadLayer.Ground, out var g) && g.Distance <= g.Half && math.abs(g.RoadY - b.RoadY) < RoadConstants.PassOver)
                    return CarriagewayTop(g, g.RoadY + RoadConstants.RoadLift);
                return Drawn(p, RoadConstants.DeckTop(b.RoadY) + math.max(0f, RoadConstants.SurfaceLift(bd, b.Half) - RoadConstants.CarveLift));
            }
            // A junction's fillets and mouth: the drawn polygon (RibbonMesh), so the car drives on the drawn corner, not on the carve under it.
            // Where a road's carriageway is drawn over the polygon (a car park's or a piece's shoulder ring lying on it), that carriageway.
            var js = Roads as IJunctionSurfaces;
            if (js != null && js.JunctionSurfaceAt(p, Over, out float jy, out _, out bool area, out _))
                return Drawn(p, TopSurface && (area || TopOverPieces) && GroundRoad(p, 24, out var jq) && OnCarriageway(jq, p) ? math.max(jy, CarriagewayTop(jq, jy)) : jy, OverPolygonMost);
            if (GroundRoad(p, 24, out var q) && q.Distance <= RoadConstants.CorridorReach(q.Half, q.Cut))
            {
                float ground = BaseHeightAt(p);
                float d = (float)q.Distance;
                // On the ribbon: its surface. Past it: the carve (raised by CarveLift, so the terrain meets the ribbon edge) and
                // the last EdgeTuck of the ribbon lift fading out (a 4 cm kerb, not a drop).
                // Banked bend: the cross section tilts by RoadConstants.BankHeight, as the ribbon and the carve; the ribbon's tilt ends at its
                // edge, the carve's plane runs on through the apron (CarveSegment.CrossHalf).
                float edge = RoadConstants.FlatHalf(q.Half), u = (float)d * q.Side;
                float roadY = q.RoadY + RoadConstants.RoadLift;
                if (d <= edge) return Drawn(p, roadY + RoadConstants.BankHeight(q.Bank, u, edge) + RoadConstants.SurfaceLift(d, q.Half));
                // Past the apron: the road body the carve made for this road (Core/RoadBody: its faces and ditch), or the old blend for a road
                // without one (test fakes).
                float band = edge + RoadConstants.CarveApron, top = roadY + RoadConstants.CarveLift + RoadConstants.BankHeight(q.Bank, u, band);
                float carved = (q.Body & RoadBody.Body) != 0 ? RoadBody.Height(top, ground, d - band, q.Body, u, RoadConstants.MaxEarthwork)
                    : RoadProfile.Height(top, ground, d, band, RoadProfile.ShoulderFor(q.Half, q.Cut));
                if ((q.Body & RoadBody.Rock) != 0 && Roads is ILowerRoads cutters) carved = RoadBody.Joined(carved, cutters.MouthCut(p, ground), RoadBody.Height(top, ground, d - band, q.Body & ~RoadBody.Rock, u, RoadConstants.MaxEarthwork));
                // A junction kerb nearer than the road's line is what the carve flattened here (nearest wins, as in CarveJob).
                if (js != null && js.NearestJunctionKerb(p, d, out double kd, out float ky, out float kf)) carved = RoadProfile.Height(ky, ground, (float)kd, kf, RoadProfile.FilletShoulder);
                // A lower road beside it keeps the ground down over its own band, whichever line is nearer (CarveSegment.Keeps).
                if (Roads is ILowerRoads lr) carved = CarveSegment.Lowered(carved, lr.LowestBand(p));
                return carved + math.max(0f, RoadConstants.SurfaceLift(d, q.Half) - RoadConstants.CarveLift);
            }
            float carvedHere = CarvedHeightAt(p);
            return FrozenLake(p, out float level) ? math.max(carvedHere, level - Water.IceDrop) : carvedHere;
        }

        /// <summary>
        /// <see cref="HeightAt"/> for an asker at a road's level (<paramref name="level"/>: its graded height, no lift; NaN: as HeightAt with
        /// <see cref="ReferenceY"/> unset): a sign post of a street running over a shallow tube stands on the street's ground, not on the
        /// tube's floor under it, and one by a road under a bridge on that road, not on the deck (owner 2026-12-20, Tåsentunnelen, Ring 3,
        /// Oslo: Bergrådveien's and Kaj Munks vei's posts stood in the tube and the car stuck on them). A tube's own post stays in it.
        /// </summary>
        public float HeightAtLevel(float2 xz, float level)
        {
            if (float.IsNaN(level)) return HeightAt(xz);
            float was = ReferenceY;
            ReferenceY = level + 1f;
            try { return HeightAt(xz); }
            finally { ReferenceY = was; }
        }

        /// <summary>
        /// A/B switch (PreviewShots -previewTyres, TyreGroundTests): inside a car park, square or path polygon a road's carriageway drawn higher
        /// over it (the polygon's shoulder ring lying on it) is the car's ground (owner 2026-12-12: "the tyres go through the asphalt"). False: the
        /// polygon everywhere inside it, as before. Always true in the game. (The same rule for two overlapping roads was tried and left out: the
        /// other road's carriageway is not always drawn where the road graph has it — cut for a cluster, at a tunnel mouth — and it lifted the
        /// car off the drawn road there: TunnelPortalTests.Vallavik.)
        /// </summary>
        public static bool TopSurface = true;
        /// <summary>A/B (PreviewShots -previewTramsOff): false lets the nearest way answer on a car road's carriageway whatever it is, as before 2026-12-17.</summary>
        public static bool CarRoadWins = true;
        /// <summary>A/B (PreviewShots -previewTyres): the carriageway rule over junction pieces too, not only over car parks, squares and paths. Off: a
        /// piece is drawn from its arms' surfaces, and an arm's own carriageway inside it (not drawn there) lifted the car up to ~0.6 m over the
        /// piece (Oslo 2026-12-12: 0.5 M points more than 2 cm over the drawn road against 91 k for car parks and paths only).</summary>
        public static bool TopOverPieces = false;
#if UNITY_EDITOR
        /// <summary>Editor only: <see cref="HeightAt"/> calls so far (PreviewShots -previewTyres counts them per frame).</summary>
        public static long HeightCalls;
#endif

        /// <summary>The drawn carriageway of <paramref name="r"/> at its point (a point within its half width), or <paramref name="below"/> when it is
        /// not the same level (more than <see cref="RoadConstants.PassOver"/> off: a road passing over or under, not lying on it). <see cref="OnCarriageway"/>:
        /// the point within its half width, square across its centre line (past a way's end its ribbon has ended).</summary>
        static bool OnCarriageway(in RoadHit r, Utm33 p)
            => r.Distance <= r.Half && math.abs(math.dot(new double2(p.E, p.N) - r.Point, r.Tangent)) < 0.05;   // square across a way's centre line, not round its end

        /// <summary>A/B (PreviewShots -previewTyres): false leaves out the drawn roads lying over the car's (<see cref="IRoadOverlaps"/>), as before 2026-12-27.</summary>
        public static bool OverlapsCount = true;
        /// <summary>Another road's surface lies at most this far over the car's for it to be the one the car stands on (m); higher it passes over.</summary>
        const float OverlapMost = 1f;

        /// <summary>... over a junction's polygon, which reaches under the edge of a street more than a metre higher (Strandkaien, Bergen).</summary>
        const float OverPolygonMost = 1.5f;

        float Drawn(Utm33 p, float y, float most = OverlapMost) => OverlapsCount && Roads is IRoadOverlaps o && o.OverlapTop(p, y + most, out float top) && top > y ? top : y;

        static float CarriagewayTop(in RoadHit r, float below)
        {
            float d = (float)r.Distance;
            float y = r.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(r.Bank, d * r.Side, RoadConstants.FlatHalf(r.Half)) + RoadConstants.SurfaceLift(d, r.Half);
            return math.abs(y - below) < RoadConstants.PassOver ? y : below;
        }

        /// <summary>
        /// Junction and area polygons higher than this (<see cref="OverHead"/> m over it) pass over the asker (<see cref="ReferenceY"/>; none without a level). One up on a bridge was the ground of the road under it too: the car on the main road at
        /// 59.92262, 10.80753 (Oslo) was lifted 7.3 m in one frame, onto the bridge (27 Dec 2026, Tools/drivescan).
        /// </summary>
        const float OverHead = 1.2f;   // (2 m left nine places in the country where a junction 2 to 2.3 m up still lifted the car; 28 Dec 2026)
        float Over => float.IsNaN(ReferenceY) ? float.PositiveInfinity : ReferenceY + OverHead;

        float lakeIceFrom = float.PositiveInfinity;
        float4 lakeSnow;

        /// <summary>
        /// Which lakes are frozen (GameController.Snow, once a second): those at or above <paramref name="minFrozenHeight"/> m
        /// (Core/LakeIce.MinFrozenHeight; +∞ none), and the season's snow window (SnowCover.ShaderParams) that says whether the
        /// ice lies under snow, with the ice's age (LakeIce.AgeParams; the first month it is bare). A frozen lake is solid at its level (less <see cref="Water.IceDrop"/>), dry, and Ice or SnowyIce.
        /// </summary>
        public void SetLakeIce(float minFrozenHeight, float4 snowParams, float2? age = null) { lakeIceFrom = minFrozenHeight; lakeSnow = snowParams; lakeAge = age ?? new float2(1000f, 1000f); }
        float2 lakeAge = new float2(1000f, 1000f);
        /// <summary>The lowest frozen lake level set by <see cref="SetLakeIce"/> (+∞: none); GroundFogField rebuilds when it moves.</summary>
        public float LakeIceFrom => lakeIceFrom;

        float snowLineM = float.PositiveInfinity;

        /// <summary>The season's snow line in metres (GameController.Snow, Core/SnowLine; the shaders' <c>_SnowLineM</c>).</summary>
        public void SetSnowLine(float metres) => snowLineM = metres > 0f ? metres : float.PositiveInfinity;

        /// <summary>
        /// Snow lying whatever the season (<see cref="ISnowGround"/>): 1 on a glacier (the coarse tile's cover class, LandcoverSplat.Glacier),
        /// else the ground's height over the snow line (the terrain shader's ramp without its noise); 0 where nothing is loaded.
        /// </summary>
        public float SnowAt(float2 xz)
        {
            var p = FloatingOrigin.ToUtm(xz);
            var t = TileFor(TileKind.Coarse, p);
            if (t == null) return 0f;
            if (t.Cover.IsCreated)
            {
                float cell = t.Key.SizeM / SplatRes;
                int i = math.clamp((int)((p.E - t.Key.Origin.E) / cell), 0, SplatRes - 1), j = math.clamp((int)((p.N - t.Key.Origin.N) / cell), 0, SplatRes - 1);
                if (LandcoverSplat.Decode(t.Cover[j * SplatRes + i]).cls == LandcoverSplat.Glacier) return 1f;
            }
            return math.saturate((CarvedHeightAt(p) - snowLineM) / 60f);
        }

        /// <summary>A frozen lake under the point (<see cref="SetLakeIce"/>, Water.FrozenLakeAt): the car's ice, and no frost smoke in GroundFogField.</summary>
        public bool FrozenLake(Utm33 p, out float level)
        {
            level = 0f;
            return !float.IsPositiveInfinity(lakeIceFrom) && Water.FrozenLakeAt(WaterNear(p), p, lakeIceFrom, out level);
        }

        public Surface SurfaceAt(float2 xz)
        {
            var p = FloatingOrigin.ToUtm(xz);
            if (InTunnel(p, out var tn)) return tn.Distance <= tn.Flat ? tn.Surface : Surface.Offroad;
            if (OnDeck(p, out var b)) return b.Surface;
            if (Roads is IJunctionSurfaces js && js.JunctionSurfaceAt(p, Over, out _, out var js0, out _, out _)) return js0;
            if (GroundRoad(p, 24, out var q) && q.Distance <= q.Flat) return q.Surface;
            if (FrozenLake(p, out float level)) return SnowCover.CoverFromParams(lakeSnow, level) * LakeIce.SnowShare(LakeIce.AgeFromParams(lakeAge, level)) >= 0.5f ? Surface.SnowyIce : Surface.Ice;
            return WaterAt(xz).Depth > 0.3f ? Surface.Water : Surface.Offroad;
        }

        /// <summary>
        /// Learner mode (Core/LearnerGuide): whether a car may drive at a world XZ, in <see cref="SurfaceAt"/>'s order and reach (the
        /// tunnel or bridge deck at the asker's <see cref="ReferenceY"/>, else a road on the ground out to its shoulder, else a junction
        /// or area polygon), and only on what cars may use (<see cref="IDrivableRoads"/>): not a pedestrian street or busway, a path, a
        /// railway bed or a pedestrian square. Fields, forest, water and lake ice are not. Whether the roads there are loaded yet is
        /// the caller's question (GameController.Learner).
        /// </summary>
        public bool CarMayDrive(float2 xz)
        {
            var p = FloatingOrigin.ToUtm(xz);
            var dr = Roads as IDrivableRoads;
            if (InTunnel(p, out var tn)) return tn.Distance <= tn.Flat && (dr == null || dr.CarWay(tn.Id));
            if (OnDeck(p, out var b)) return dr == null || dr.CarWay(b.Id);
            if (GroundRoad(p, 24, out var q) && q.Distance <= q.Flat && (dr == null || dr.CarWay(q.Id))) return true;
            // On a car road's shoulder a bus / tram street's band reaches over (CarRoadWins covers its carriageway): still the car road's.
            if (CarRoadWins && Roads is ICarRoads cr && cr.NearestCarRoad(p, 24, RoadLayer.Ground, out var c) && c.Distance <= c.Half + RoadConstants.ShoulderOf(c.Half)) return true;
            return Roads is IJunctionSurfaces js ? js.JunctionSurfaceAt(p, Over, out _, out _, out _, out bool closed) && !closed : dr != null && dr.PatchAt(p, out closed) && !closed;
        }

        /// <summary>
        /// The road the asker is on at its own level (<see cref="ReferenceY"/>): the tube it drives in, the bridge deck it is up on (as
        /// <see cref="HeightAt"/> decides), else the nearest road on the ground within <paramref name="limit"/> m. A deck or a tube has no road
        /// on the ground under it, so a question about "the road here" asked of the ground layer alone answered nothing on every bridge
        /// and in every tunnel (the winter road, GameController.WinterClassOf: owner 2026-12-17, Knarrlagsundet bru).
        /// </summary>
        public bool RoadUnder(float2 xz, double limit, out RoadHit hit)
        {
            var p = FloatingOrigin.ToUtm(xz);
            if (InTunnel(p, out hit) || OnDeck(p, out hit)) return true;
            return Roads != null && Roads.Nearest(p, limit, RoadLayer.Ground, out hit);
        }

        public WaterSample WaterAt(float2 xz)
        {
            var p = FloatingOrigin.ToUtm(xz);
            // A road is built above the water: on a carriageway or its shoulder the car is dry. Water used to be measured
            // against the carved road like any ground: every OSM waterway crossing a road (culverts included) added its
            // 0.2–0.7 m there, and every road graded near sea level (quays, shore roads, roads over DTM sea cells) sat
            // under the 0.45 m sea plane — water drag that grows with depth × speed², up to 16 m/s², and no splash to show
            // for it: the "car suddenly brakes" of 2026-11-19.
            // On a bridge deck the car is dry; under it, in the river, it is not.
            if (OnDeck(p, out _) || InTunnel(p, out _)) return WaterSample.Dry;
            if (GroundRoad(p, 12, out var q) && q.Distance <= q.Half + RoadConstants.ShoulderOf(q.Half)) return WaterSample.Dry;
            if (FrozenLake(p, out _)) return WaterSample.Dry;   // the car drives on the ice (SetLakeIce)
            // The sea does not stand in a road's cutting on dry ground, as it is not drawn there (DryTubes.Cuttings): a trough down to a tunnel lies under its level (Bjørvika, 59.90597, 10.74419).
            float ground = CarvedHeightAt(p);
            if (ground < Water.SeaLevel && DryCuttings && (BaseHeightAt(p) >= Water.SeaLevel || q.Distance <= 12 && q.Id != 0 && q.RoadY < Water.SeaLevel)) ground = Water.SeaLevel;
            return Water.WaterAt(WaterNear(p), p, ground);
        }
        /// <summary>A/B: false lets the sea into road cuttings that lie lower than it.</summary>
        public static bool DryCuttings = true;

        public void RefreshColliders(float3 world) { TreeColliders?.Update(world); Lights?.RefreshColliders(world); Signals?.RefreshColliders(world); Physics.SyncTransforms(); }

        readonly List<TerrainTile> footprintTiles = new List<TerrainTile>(4);

        /// <summary>
        /// The asker (<see cref="ReferenceY"/>; NaN: no) is in a road tube or up on a deck: the houses there stand on the hill over it or on the ground under it, and what is
        /// known of them in plan view (their footprints) is not in its way. Until 2026-12-24 a house on the hill pushed the car in the tunnel under it to a stop and
        /// pulled its camera into the car (Vålerenga, 59.90122, 10.78373). The walls themselves are colliders, where they stand.
        /// </summary>
        bool OffTheGround(Utm33 p) => !float.IsNaN(ReferenceY) && (InTunnel(p, out _) || OnDeck(p, out _));

        /// <summary>
        /// <see cref="ISolidGround.FootprintPush"/> over the houses of the coarse tiles within 50 m of the car (a house belongs to
        /// the tile holding its centroid and is at most 90 m long): each house the car is deeper in than
        /// <paramref name="minDepth"/> pushes it out of its outline box (<see cref="Footprints"/>); a few passes, since one push
        /// can move the car into a neighbour.
        /// </summary>
        public bool FootprintPush(float2 centre, float yaw, float halfLength, float halfWidth, float minDepth, out float2 push)
        {
            push = 0f;
            var u = FloatingOrigin.ToUtm(centre);
            if (OffTheGround(u)) return false;
            footprintTiles.Clear();
            for (int i = 0; i < 4; i++)
            {
                var p = new Utm33(u.E + ((i & 1) == 0 ? -50 : 50), u.N + ((i & 2) == 0 ? -50 : 50));
                if (Tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) && !footprintTiles.Contains(t)) footprintTiles.Add(t);
            }
            var forward = new float2(math.sin(yaw), math.cos(yaw));
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                foreach (var t in footprintTiles)
                    moved |= Footprints.PushOutOfSet(((TileView)t.UserData).Buildings, new double2(u.E, u.N), forward, halfLength, halfWidth, minDepth, ref push);
                if (!moved) break;
            }
            return math.any(push != 0f);
        }

        /// <summary>
        /// The eye position on the line from <paramref name="pivot"/> (at the car) to <paramref name="eye"/> (world space) moved
        /// in front of the first house in the way (<see cref="Footprints.ClearFraction"/>), so the chase camera never sits inside
        /// a wall. <paramref name="eye"/> itself when the line is clear.
        /// </summary>
        Func<double2, float> groundAtUtm;
        public Vector3 ClearView(Vector3 pivot, Vector3 eye)
        {
            var a = FloatingOrigin.ToUtm(new float2(pivot.x, pivot.z));
            var b = FloatingOrigin.ToUtm(new float2(eye.x, eye.z));
            if (OffTheGround(a)) return eye;
            footprintTiles.Clear();
            for (int i = 0; i < 2; i++)
            {
                var p = i == 0 ? a : b;
                if (Tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) && !footprintTiles.Contains(t)) footprintTiles.Add(t);
            }
            float clear = 1f;
            groundAtUtm ??= u => HeightAt(FloatingOrigin.ToWorldXZ(new Utm33(u.x, u.y)));   // made once: ClearView runs every frame
            foreach (var t in footprintTiles)
                clear = math.min(clear, Footprints.ClearFraction(((TileView)t.UserData).Buildings, new double2(a.E, a.N), new double2(b.E, b.N), pivot.y, eye.y, groundAtUtm));
            return clear >= 1f ? eye : Vector3.Lerp(pivot, eye, clear);
        }

        /// <summary>The 1 m ground is in at a point (its heights then differ from the coarse tile's).</summary>
        public bool FineIn(Utm33 p) => TileFor(TileKind.Fine, p) != null;
        public bool IsLoaded(float2 xz) => TileFor(TileKind.Coarse, FloatingOrigin.ToUtm(xz)) != null;

        /// <summary>Trees within a radius of a world XZ, for the car's collision code (see also TreeColliderPool).</summary>
        public void NearbyTrees(float2 xz, float radius, NativeList<TreeHit> result) => Trees.Query(xz, radius, result);

        public WaterBodies WaterBodiesAt(Utm33 p) { var t = TileFor(TileKind.Coarse, p); return t != null ? ((TileView)t.UserData).Water : null; }
        /// <summary>Inside a lake or river another loaded tile has already built (the bridge detection's look past its own tile).</summary>
        public bool InMappedWater(Utm33 p) => Water.InLakeOrRiver(WaterNear(p), p);

        /// <summary>
        /// A coarse tile's lakes are in: the ground under them (this tile, its 8 neighbours and the 1 m tiles in them) goes
        /// <see cref="Water.BedDepth"/> under the water and is carved again, so no coarse ground (20 m cells, 1 m steps) shows
        /// inside a lake outline (the lake-bed strip along Jonsvatnet, 2026-12-09).
        /// </summary>
        System.Collections.IEnumerator BedSteps(TerrainTile built)
        {
            var coarse = built.Key;
            var block = new Bounds25833((coarse.I - 1) * (double)coarse.SizeM, (coarse.J - 1) * (double)coarse.SizeM, (coarse.I + 2) * (double)coarse.SizeM, (coarse.J + 2) * (double)coarse.SizeM);
            var near = new List<TerrainTile>();
            foreach (var t in Tiles.Values)
            {
                var b = t.Key.Bounds;
                if (b.MinE < block.MaxE && b.MaxE > block.MinE && b.MinN < block.MaxN && b.MaxN > block.MinN) near.Add(t);
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            foreach (var t in near)
            {
                if (watch.Elapsed.TotalMilliseconds > Buildings.StepMs) { yield return null; watch.Restart(); }
                if (!Loaded(t)) continue;
                long t0 = FrameProbe.Start();
                if (LowerLakeBedsIn(t) && t != built) CarveSoon(t);
                FrameProbe.Stop(".ov.water", t0);
            }
        }

        /// <summary><see cref="Water.LowerBeds"/> on a tile's base heights with the lakes of the 3 × 3 coarse tiles around its middle; true (and the base slice uploaded again) when any sample went down. The caller carves.</summary>
        bool LowerLakeBedsIn(TerrainTile t)
        {
            if (!t.HasHeights || t.Frozen) return false;
            var key = t.Key;
            var near = WaterNear(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2));
            if (near.Count == 0 || Water.LowerBeds(near, t.Base, t.Grid.N, t.Grid.CellM, key.Origin) == 0) return false;
            t.UploadBase();
            return true;
        }

        /// <summary>Levels of the lakes without a baked level, by lake (<see cref="Water.Build"/>): one level for all the tiles of a wide lake, and a lake's level kept once the ground under it is lowered.</summary>
        readonly Dictionary<long, float> lakeLevels = new Dictionary<long, float>(LongKeys.Comparer);
        readonly List<WaterBodies> waterNear = new List<WaterBodies>(9);

        /// <summary>
        /// The water of the coarse tile under a point and of its 8 neighbours: a lake up to a tile wide is built whole by the tile
        /// that holds its centroid, so it may reach into this one (wider lakes are clipped into every tile). Reused list.
        /// </summary>
        List<WaterBodies> WaterNear(Utm33 p)
        {
            waterNear.Clear();
            var k = TileKey.At(TileKind.Coarse, p);
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                    if (Tiles.TryGetValue(new TileKey(TileKind.Coarse, k.I + di, k.J + dj), out var t) && t.HasHeights && t.UserData is TileView v && v.Water != null) waterNear.Add(v.Water);
            return waterNear;
        }
        public BuildingSet BuildingsAt(Utm33 p) { var t = TileFor(TileKind.Coarse, p); return t != null ? ((TileView)t.UserData).Buildings : null; }
        /// <summary>The SR16 raster of the coarse tile under a point (null until loaded); the actors' spawn rules read the crown cover.</summary>
        public CoverRaster CoverAt(Utm33 p) { var t = TileFor(TileKind.Coarse, p); return t != null ? ((TileView)t.UserData).Cover : null; }
        public float TreeLineAt(Utm33 p) { var t = TileFor(TileKind.Coarse, p); return t != null ? t.TreeLine : float.PositiveInfinity; }
        /// <summary>The coarse tile under a point has its land cover, water and houses (its overlay's features step ran).</summary>
        public bool FeaturesIn(Utm33 p) { var t = TileFor(TileKind.Coarse, p); return t != null && ((TileView)t.UserData).FeaturesIn; }

        public void Dispose()
        {
            FloatingOrigin.Rebased -= OnRebased;
            foreach (var t in Tiles.Values) { DestroyView((TileView)t.UserData); t.Dispose(); }
            Tiles.Clear();
            Vegetation?.Dispose(); TreeColliders?.Dispose(); PropColliders?.Dispose(); Wake?.Dispose(); Clipmap?.Dispose(); Wings.Dispose(); Far?.Dispose();
            Trees.Dispose(); Binding.Dispose(); carver.Dispose(); CoarseAtlas.Dispose(); FineAtlas.Dispose();
            segsNative.Dispose(); if (bandedSegs.IsCreated) bandedSegs.Dispose(); if (bandedHeights.IsCreated) { bandedHeights.Dispose(); bandedMask.Dispose(); }
            splatScratch.Dispose(); splat2Scratch.Dispose(); coverScratch.Dispose();
            if (sea != null && sea.TryGetComponent<MeshFilter>(out var seaMesh)) RallyObjects.Destroy(seaMesh.sharedMesh);
            if (houseMaterial != null && (Style == null || houseMaterial != Style.BuildingMaterial)) RallyObjects.Destroy(houseMaterial);
            if (Root != null) RallyObjects.Destroy(Root.gameObject);
        }
    }
}
