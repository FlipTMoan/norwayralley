using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.Presentation;
using Rally.Roads;
using Rally.Track;
using Rally.UI;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Gameplay
{
    /// <summary>
    /// The composition root: what legacy-js/src/main.js did. One MonoBehaviour in the bootstrap scene (see
    /// SCENE.md) that reads the share link, builds the geodata sources, streams the world, makes the route,
    /// spawns the car and wires the camera, HUD, actors, friends session and the endless-stage loop.
    /// Every subsystem stays ignorant of the others: this class is the only place that knows them all, and it
    /// holds no game rules of its own (those live in GameFlow, CarSim, ActorManager, RoadWalk …).
    /// Streaming is never allowed to stall a frame: fetches run as tasks, their results queue up and one is
    /// applied per frame (one carve / upload per frame, the stream.js budget).
    /// </summary>
    public sealed partial class GameController : MonoBehaviour
    {
        #region Inspector

        [Header("Assets")]
        public WorldStyleSO Style;
        [Tooltip("Carve.compute (WebGPU); with none, or without compute support, the Burst CarveJob runs instead.")]
        public ComputeShader CarveShader;
        [Tooltip("Prefab with CarController (+ CarEffects, CarDamageVisual, CarAudio). Its Kind field picks the garage car. Used when CarPrefabs is empty.")]
        public GameObject CarPrefab;
        [Tooltip("The kinds of trees after the first six (editor; the web build fetches them as a file, CarFiles.Trees)")]
        public TreeKindsSO TreeKinds;
        [Tooltip("The cars on the start-screen chooser, in order (each prefab's CarController.Kind says which car it is). The choice is kept in localStorage rally.car.")]
        public GameObject[] CarPrefabs;
        [Tooltip("Road ribbon materials: sub-mesh 0 tarmac, 1 gravel (RibbonMesh).")]
        public Material TarmacMaterial, GravelMaterial;

        [Header("Scene")]
        public Camera MainCamera;
        public CameraRig Rig;
        public SkyAndTime Sky;
        public HudController Hud;
        public GhostCarView Ghosts;

        [Header("Editor run")]
        [Tooltip("Offline FakeSources instead of the live services. The web build always uses the live ones.")]
        public bool UseFakeSources = true;
        [Tooltip("Stands in for the page URL in the editor: ?drive=LAT,LON | ?route=osrm:LAT,LON;LAT,LON;driving | ?seed=HEX;LAT,LON")]
        public string EditorQuery = "?drive=59.0320,6.0650";

        [Header("Stage")]
        [Range(0, 6)] [Tooltip("Animal density, 2 = as a driver meets them in Norway (rare): moose on the wildlife danger stretches (× SpawnRules.ZoneDensity per km of stretch: one per ~20 km at 2, 1-2 per 2-hour drive over Dovrefjell), muskox herds in Dovrefjell (× MuskoxDensity per km: about one E6 crossing in ten), reindeer, bears and wolves in their areas (WildlifeRules: rates per 100 km at 2); 0 = none.")]
        public float ActorDensity = 2f;
        [Tooltip("Metres between the car and a fine tile's edge under which the tile waits (≤ 3 s) before replacing the coarse ground.")]
        public float FineTileHoldDistance = 30f;

        #endregion

        #region State

        /// <summary>
        /// Where free drive starts without a link (owner 2026-12-09): the middle of Karl Johans gate in Oslo, by Stortinget and
        /// Eidsvolls plass (the car is put on the nearest drivable road within 400 m: the gågate part of the street is pedestrian).
        /// </summary>
        static readonly LatLon DefaultStart = new LatLon(59.91410, 10.73780);

        ShareLinks.Link link;
        Utm33 anchor;                        // the room's shared frame origin (stage start), see WireToWorld
        readonly CancellationTokenSource cts = new CancellationTokenSource();

        // Geo
        IGeoCache cache;
        IDemSource dem;
        IRoadSource roadSource;
        /// <summary>OSM roads per road region of 3 × 3 tiles, handed to a tile once its neighbours' are in too (the fake sources make region answers too).</summary>
        RoadRegions roadRegions;
        /// <summary>The Overpass mirrors and their measured health, one set for the session (driving and route downloads share their slots).</summary>
        OverpassMirrors overpassMirrors;
        /// <summary>The map-data bundle (Rally.Geo.BundleSource), made once for the session; null when there is none.</summary>
        BundleSource bundle;
        bool bundleMade;
        IFeatureSource featureSource;
        ILandcoverSource landcoverSource;
        NvdbSource surfaceSource;            // NVDB Vegdekke (gravel / asphalt); null with the fake sources
        ISignSource signSource;              // NVDB Skiltplate + Fartsgrense (the same NvdbSource), FakeSources.Signs offline
        ILightSource lightSource;            // NVDB Belysningspunkt + Lysmast + Belysningsstrekning (the same NvdbSource), FakeSources.Lights offline
        ISignalSource signalSource;          // NVDB Signalanlegg + Signalpunkt + Signalhode (the same NvdbSource), FakeSources.Signals offline
        IRouter router;

        // World
        TileWorld world;
        RoadGraph roads;
        SignLayer signs;
        LightLayer lights;
        SignalLayer trafficSignals;
        readonly RedLightWatch redLights = new RedLightWatch();
        readonly List<TrafficPlant> nearPlants = new List<TrafficPlant>();
        double2 lastCarUtm;
        bool lastCarValid;
        VergeLayer verges;
        readonly Dictionary<TileKey, GameObject> ribbons = new Dictionary<TileKey, GameObject>();
        readonly Dictionary<TileKey, (GameObject go, Mesh draw, Mesh solid)> bridgeObjects = new Dictionary<TileKey, (GameObject, Mesh, Mesh)>();
        readonly Dictionary<TileKey, (GameObject go, Mesh draw, Mesh solid)> tunnelObjects = new Dictionary<TileKey, (GameObject, Mesh, Mesh)>();
        Material tunnelMaterial;
        readonly Queue<TileResult> results = new Queue<TileResult>();
        TileResult activeOverlay;
        /// <summary>Each coarse tile's overlay data as it lands, one lane per type (<see cref="OverlayFetch"/>).</summary>
        readonly Dictionary<TileKey, TileOverlay> overlays = new Dictionary<TileKey, TileOverlay>();
        OverlayFetch fetch;
        /// <summary>One pause per data service (Overpass, NVDB, SR16, DTM): a failing one holds back only its own data.</summary>
        ServiceBreakers breakers;
        FlatGround naturalGround;            // the uncarved DTM as an IGround, for StageRoute.AssignRoadY
        /// <summary>The raw coarse DTM the region road networks are fitted on (RoadNetwork): not the world's tiles, so no load order shows.</summary>
        RoadGround roadGround;
        readonly NeighbourTubes neighbourTubes = new NeighbourTubes();

        // Track
        IRoute route;
        StageRoute stage;
        List<Turn> turns;
        /// <summary>The route finished and driven on as free drive (<see cref="ContinueFree"/>), for R (ResetToStart) to restore; else null.</summary>
        (StageRoute stage, IRoute route, List<Turn> turns)? finishedStage;
        RoadWalk walk;
        int firstSample;              // the endless stage enters its first link here (RoadGraphEdges.StartNear)
        /// <summary>An endless stage starts on a road at most this far from the pin, else free drive.</summary>
        const double EndlessStartRadius = 1000;
        RoadGraphEdges edges;
        /// <summary>The clock stops (and the finish gate stands) this far before the end of a stage line.</summary>
        public const float FinishBefore = 6f;
        RoadArrow arrow;                     // the direction arrow on the road ahead (RoadArrow)
        FinishGate gate;                     // the checkered banner over the finish (an endless stage: over the end of the car's sector)
        float gateTimer;
        readonly List<Utm33> stagePoints = new List<Utm33>();
        readonly List<float> sectorEnds = new List<float>();
        readonly List<Utm33> prefetchPath = new List<Utm33>();
        int lastSector;

        // Vehicle, flow, actors, net
        CarController car;
        TunnelShade tunnelShade;   // the car's ambient and sky reflection in a road tunnel
        CarAudio audio;
        readonly GameFlow flow = new GameFlow();
        /// <summary>The stage phase (Loading → Intro → Countdown → Racing → Finished), for tests and tools.</summary>
        public Phase Phase => flow.Phase;
        /// <summary>True when the loaded link drives the road network without a stage line (no pace notes, no finish).</summary>
        public bool FreeDrive => flow.FreeDrive;
        /// <summary>Pace notes of the current stage line; −1 in free drive (for tests and tools).</summary>
        public int PaceNoteCount => turns?.Count ?? -1;
        /// <summary>The road arrow and the finish gate (null until first shown), for tests and tools.</summary>
        public RoadArrow Arrow => arrow;
        public FinishGate Gate => gate;
        ActorManager actors;
        readonly Dictionary<CrossingActor, AnimalView> actorViews = new Dictionary<CrossingActor, AnimalView>();
        Session session;
        string kindName = "porsche";

        // HUD
        HudFrame hud;
        string status = "", transient = "";
        float transientUntil;

        /// <summary>One fetched tile waiting for its frame. Apply returns false to try again next frame (a fine tile under the car).</summary>
        sealed class TileResult
        {
            public TileKey Key;
            public Func<bool> Apply;
            public float Since;
            /// <summary>An overlay between its steps (not one waiting to start): it continues before anything else.</summary>
            public bool Stepping;
            /// <summary>A coarse tile's overlay (<see cref="QueueOverlay"/>): only one steps at a time.</summary>
            public bool Overlay;
            /// <summary>The overlay's tile data (what is pending decides its place: roads before houses).</summary>
            public TileOverlay Data;
            /// <summary>The overlay's last step only waited for data (a road region's answer, its ground): nothing more to do this frame.</summary>
            public bool Waiting;
        }

        /// <summary>
        /// Yielded by <see cref="OverlaySteps"/> while it waits for data, not work: the overlay is not stepped again in the same
        /// frame. It was, while the budget lasted — up to hundreds of empty steps a frame in the Lillehammer survey (2026-11-30).
        /// </summary>
        static readonly object WaitingForData = new object();

        #endregion

        #region Boot

        async void Start()
        {
            carFiles = CarFiles.FromBuild();   // before the settings menu, which asks for the chosen car
            if (carFiles != null && Ghosts != null) Ghosts.Fetch = GhostPrefab;
            if (Hud != null)
            {
                Hud.StartClicked += StartEngine;
                Hud.HostClicked += HostRoom;
                Hud.JoinClicked += JoinRoom;
                WireSettings();   // GameController.Settings.cs: the SETTINGS menu (gearbox, sliding, time, tyres ...)
                Hud.MapClicked += OpenMap;
                Hud.DebugTapped += () => Hud.DebugVisible = !Hud.DebugVisible;
                Hud.DebugCopyClicked += CopyDebug;
                Hud.ShareClicked += Share;   // GameController.Share.cs
                Hud.MenuClicked += BackToMenu;
                Hud.RepairClicked += k => TryRepair((RepairKind)k);
                Hud.ViewClicked += StartView;   // GameController.View.cs
                WireAssist();     // GameController.Assist.cs: RECOVER, the welcome card
                logWindow = Hud.GetComponent<Rally.UI.LogWindow>();
                WireTimeMenu();   // GameController.Time.cs
                WireQuickSky();   // GameController.QuickSky.cs: the HUD's TIME and WEATHER buttons
                WireGps();        // GameController.Gps.cs: FOLLOW MY GPS
                WireTeam();       // GameController.Team.cs: the TEAM popup, its key and the overlay while driving
                EnsureDebugStatics();
                Hud.SetBuildStamp("build " + debugBuild);   // the start screen's last line (index.html's window.rallyBuild)
            }
            LoadSettings();
            ShowCar();
            InitRoutes();
            var mapGo = new GameObject("Map");                     // the name the template's SendMessage targets
            mapGo.AddComponent<MapEvents>().Handler = OnMapEvent;
            flow.PhaseChanged += p => Hud?.ShowStartScreen(p == Phase.Intro || p == Phase.Loading);
            ArriveInRoom();   // GameController.Team.cs: our place after a reload, or an invite link
            try { await Boot(); }
            catch (OperationCanceledException) { }
            catch (Exception e) { RallyLog.Error("boot failed: " + e); status = "LOAD FAILED: " + e.Message; }
        }

        void OnDestroy()
        {
            cts.Cancel();
            RestoreQuality();   // GameController.Quality.cs
            FloatingOrigin.Rebased -= OnRebased;
            session?.Close();
            DisposeRoadworks();   // GameController.Roadworks.cs
            signs?.Dispose();
            signs = null;
            lights?.Dispose();
            lights = null;
            DisposeSpeedCameras(final: true);   // GameController.SpeedCameras.cs
            trafficSignals?.Dispose();
            trafficSignals = null;
            verges?.Dispose();
            verges = null;
            DisposeScenery();   // GameController.Scenery.cs
            roadside?.Dispose();
            roadside = null;
            world?.Dispose();
            world = null;
            roadGround?.Dispose();
            roadGround = null;
        }

        /// <summary>main.js boot: the share link (or the editor query) becomes the first stage; see LoadFromQuery.</summary>
        async Task Boot()
        {
            string query = BrowserDom.UrlParams();
            query ??= "";
#if UNITY_EDITOR
            if (query.Length == 0) query = EditorQuery;   // editor/batch runs only; a link-less web visit starts at DefaultStart (Karl Johans gate)
#endif
            Rally.World.Clipmap.Asked = Rally.World.Clipmap.AskedBy(query);   // comparing: how the landscape's rings meet
            bench = query.Contains("bench");
            benchToFinish = query.Contains("benchfinish");
            GcPace.Begin(query);
            loseSquares = query.Contains("losesquares");   // GameController.LostRoads.cs
            memLog = query.Contains("memlog");   // GameController.MemLog.cs
            // &noareas / &nopaths: car parks and squares, paths and railway beds left out (A/B of their cost, tasks/road_types_20261211.md).
            noAreas = query.Contains("noareas"); noPaths = query.Contains("nopaths");
            qsweep = query.Contains("qsweep");   // GameController.Quality.cs: the frame time of every QUALITY step, standing at the start
            FlagDays.Override = FlagDays.FromQuery(query); Flagpoles.Off = query.Contains("poles=0"); NatureLook.Off = query.Contains("naturelook=0");   // Core/FlagDays: &flag=1 flags up whatever the date and hour, &flag=0 bare poles; &poles=0 none (A/B)
            ChristmasSeason.Override = ChristmasSeason.FromQuery(query);   // Core/ChristmasSeason: &xmas=1 window candles and lit garden spruces whatever the date, &xmas=0 none
            QualityFromLink(query);              // GameController.Quality.cs: &quality=auto|high|medium|low for this visit; &bench pins HIGH
            WildlifeFromLink(query);             // GameController.Wildlife.cs: &moose / &muskox / &reindeer / &bear / &wolf put animals standing in the road near the start, &rudolph red noses
            if (query.Contains("probe")) { FrameProbe.Begin(); ProbeLoop.EveryStep = true; }   // ?probe: every frame over 33 ms with its sections, in the log ("probe:")
            if (!query.Contains("types=1")) WebHeap.ForgetTypes();
            StartTimings();                      // GameController.Timings.cs: what takes time on this device, in the LOG
            ChoosePhoneBudget(query);            // GameController.PhoneBudget.cs: iOS, a start that died, &budget=
            query = ResumeQuery(query);          // GameController.Resume.cs: a drive the phone dropped, carried on
            // GameController.StartChoice.cs: nothing loads before START ENGINE (owner 2026-12-19), but for a resumed drive, ?bench, &qsweep and the editor.
            if (!StartChoice.LoadsAtOnce(resumed != null, bench, qsweep, Application.isEditor)) { WaitForStart(query); return; }
            await LoadFromQuery(query);
            ApplyResume();
        }

        /// <summary>Real services on the web (IndexedDB cache shared with the JS game); FakeSources or the file cache in the editor.</summary>
        void CreateSources()
        {
            // One cache for the session (not one per stage): saved-route downloads share its in-flight loads with driving.
#if UNITY_WEBGL && !UNITY_EDITOR
            bool fake = false;
            if (cache == null)
            {
                cache = new GeoCache(new IdbBackend());
                _ = ((GeoCache)cache).RefreshBudget();          // write limit: 32 GB at most, 10 % of the disk / quota kept free; nothing is evicted
                IdbBackend.RequestPersistence(false, OnPersistence);   // GameController.Cache.cs: silent browsers now, Firefox at the first SAVE ROUTE
            }
#else
            bool fake = UseFakeSources;
            if (cache == null)
            {
                cache = new GeoCache(FileBackend.Default());
                _ = ((GeoCache)cache).RefreshBudget();
            }
#endif
            fakeSources = fake;
            if (fake)
            {
                var osm = new FakeSources.Osm();
                dem = new FakeSources.Dem { BumpAt = anchor + new double2(300, 200) };
                roadSource = osm; featureSource = osm;
                // Region answers as live (RoadNetwork builds each region's roads from its whole answer): every tile's fake road.
                roadRegions = new RoadRegions((b, ct) => osm.FetchRegion(b, TileScheduler.CoarseSize, ct));
                landcoverSource = new FakeSources.Landcover();
                router = new FakeSources.Router();
                surfaceSource = null;
                signSource = new FakeSources.Signs { Road = osm };
                lightSource = new FakeSources.Lights { Road = osm };
                signalSource = new FakeSources.Signals { Road = osm };
                CreateFetch(null);
                return;
            }
            if (!bundleMade) { bundleMade = true; bundle = BundleSource.ForGame(cache); }
            var overpass = new OverpassSource(cache, overpassMirrors ??= new OverpassMirrors()) { Bundle = bundle };
            dem = new BundleDem(bundle, new PausedDem(new KartverketDem(cache), () => breakers?.Dtm.RemainingMs ?? 0));   // coarse tiles from the bundle's terrain, 1 m tiles from its fine ground where baked, the rest (and abroad) from the WCS
            roadSource = overpass; featureSource = overpass;
            roadRegions = new RoadRegions(Timed<RoadGraphData>(StreamRates.Kind.Roads, overpass.FetchRoads))   // timed: GameController.Streaming.cs
            {
                OldTile = async k => (await overpass.OldTile(k.Bounds))?.Roads,
                HasOldTile = k => overpass.HasOldTile(k.Bounds),
            };
            landcoverSource = new Sr16Source(cache) { Bundle = bundle };   // the forest from the bundle, NIBIO only where it has none; + the bundle's measured canopy (BundleSource.CanopyInto)
            router = new OsrmRouter(cache);
            surfaceSource = new NvdbSource(cache) { Bundle = bundle };
            signSource = surfaceSource;
            lightSource = surfaceSource;
            signalSource = surfaceSource;
            CreateFetch(overpass.Mirrors.Breaker);
        }

        /// <summary>The per-type lanes over the sources (<see cref="OverlayFetch"/>), Overpass keeping its own mirror breaker.</summary>
        void CreateFetch(CircuitBreaker overpassBreaker)
        {
            breakers = new ServiceBreakers(overpassBreaker);
            roadGround?.Dispose();
            var demFor = dem;
            roadGround = new RoadGround((b, cell, ct) => demFor.Fetch(b, cell, ct)) { Paused = () => breakers.Dtm.IsOpen };
            fetch = new OverlayFetch
            {
                Breakers = breakers,
                // Every lane timed into the session's streaming rates (GameController.Streaming.cs); the roads' region answers are timed in RoadRegions' fetch.
                Roads = roadRegions != null ? roadRegions.ForBounds : Timed<RoadGraphData>(StreamRates.Kind.Roads, roadSource.FetchRoads),
                Features = Timed<Features>(StreamRates.Kind.Overlay, featureSource.FetchFeatures), Cover = Timed<CoverRaster>(StreamRates.Kind.Overlay, landcoverSource.FetchCover),
                BakedCover = landcoverSource is Sr16Source sr16 ? sr16.Baked : (Func<Bounds25833, Task<CoverRaster>>)null,
                Surfaces = surfaceSource != null ? Timed<List<RoadSurfaceLine>>(StreamRates.Kind.Overlay, surfaceSource.FetchSurfaces) : null,
                Signs = signSource != null ? Timed<SignSet>(StreamRates.Kind.Overlay, signSource.FetchSigns) : null,
                Lights = lightSource != null ? Timed<LightSet>(StreamRates.Kind.Overlay, lightSource.FetchLights) : null,
                Signals = signalSource != null ? Timed<SignalSet>(StreamRates.Kind.Overlay, signalSource.FetchSignals) : null,
                SurfaceBounds = RoadGraph.SurfaceQueryBounds, LightBounds = LightQueryBounds, SignalBounds = SignalQueryBounds,
            };
        }

        /// <summary>TileWorld + RoadGraph + clipmap + forest + colliders, styled by the WorldStyle asset.</summary>
        void CreateWorld()
        {
            long tc = FrameProbe.Start();
            world = nearDetail ? new TileWorld(CarveShader, Style, NearCoarseSlices, NearFineSlices) : new TileWorld(CarveShader, Style);
            WireFineGround();   // GameController.FineGround.cs
            FrameProbe.Next(".cw.tileworld", ref tc);
            roads = new RoadGraph { Shown = k => roadsShown.Contains(k) };
            world.Roads = roads;
            world.TubeDrawn = k => tunnelObjects.TryGetValue(k, out var tube) && tube.go.activeSelf;
            world.PathsOf = PathLinesOf;
            CreateTrains();   // GameController.Trains.cs: before any tile's roads are drawn
            if (Style != null)
            {
                if (Style.TerrainMaterial != null) world.Clipmap = new Clipmap(Style.TerrainMaterial, Style.ClipmapLevels);
                if (bundle != null && world.Clipmap != null && !FarView.OffByQuery(BrowserDom.UrlParams()))   // the mountains past 4 km (bundle far/)
                    world.Far = new FarTerrain(bundle.FarHeights, bundle.FarIce, bundle.HasFar(), world.Clipmap, Style.TerrainMaterial, Style.TreeLineOffset) { used = GtdmCell.Give };
                if (Style.Vegetation != null) world.Vegetation = new VegetationRenderer(Forest(), Style.ScatterShader, world.CoarseAtlas, world.Trees, nearDetail);
            }
            FrameProbe.Next(".cw.clipveg", ref tc);
            world.TreeColliders = new TreeColliderPool(world.Trees);
            world.PropColliders = new PropColliderPool();
            signs = new SignLayer(world.Root, world.PropColliders, (p, level) => world.HeightAtLevel(FloatingOrigin.ToWorldXZ(p), level));   // the ground the car drives on, at the post's road's level
            world.GroundChanged += signs.GroundChanged;   // the posts are checked where the ground changed
            world.GroundChanged += WorksGroundChanged;    // and what stands at roadworks
            world.GroundChanged += b => crossings?.GroundChanged(b);   // and the barriers of level crossings
            CreateBorder();   // GameController.Border.cs: the booms where a road leaves Norway
            world.GroundChanged += b => sights?.GroundChanged(b);   // where a waterfall begins and ends
            lights = new LightLayer(world.Root, world.PropColliders, PropHeight, TunnelMaterial());
            world.Lights = lights;
            CreateSpeedCameras();   // GameController.SpeedCameras.cs
            trafficSignals = new SignalLayer(world.Root, world.PropColliders, PropHeight, TunnelMaterial()) { Clock = SignalClock };
            world.Signals = trafficSignals;
            verges = new VergeLayer(world.Root, new TileVergeWorld(world, signs, lights));
            world.Trees.TileAdded += key => verges?.Invalidate(key.Bounds);   // the plants keep clear of the new trunks
            world.Trees.NearChanged += b => verges?.Invalidate(b);
            CreateScenery();   // GameController.Scenery.cs
            FrameProbe.Next(".cw.layers", ref tc);
            world.Wake = new WaterWake();
            Style?.Apply(world);
            FrameProbe.Stop(".cw.style", tc);
            naturalGround = new FlatGround { Height = xz => world.BaseHeightAt(FloatingOrigin.ToUtm(xz)) };
            world.TileNeeded += OnTileNeeded;
            world.TileDisposing += OnTileDisposing;
        }

        async Task WaitUntil(Func<bool> condition, float timeoutSeconds = float.PositiveInfinity)
        {
            float until = Time.realtimeSinceStartup + timeoutSeconds;
            while (!condition())
            {
                cts.Token.ThrowIfCancellationRequested();
                if (Time.realtimeSinceStartup > until) return;
                await Task.Yield();
            }
        }

        #endregion

        #region Streaming

        /// <summary>
        /// The scheduler wants a tile: fetch its DTM, queue the upload, and for coarse tiles fetch the roads,
        /// features and land cover afterwards (they refresh the tile when they land; the ground never waits for
        /// Overpass). One task per tile; failures go back to the scheduler like stream.js (retried last).
        /// </summary>
        async void OnTileNeeded(TileKey key)
        {
            var ct = cts.Token;
            var tileWatch = System.Diagnostics.Stopwatch.StartNew();
            RallyLog.Info($"tile: {key} requested ({key.CellM:0.#} m cells)");
            // The road regions around the tile are asked for at once, before its DTM: in the Overpass queue they go before
            // every feature query, so the roads of the whole neighbourhood are in when the ground is.
            if (key.Kind == TileKind.Coarse) roadRegions?.Prefetch(key, ct);
            try
            {
                // The DTM's own pause: a failing elevation service is not asked for every tile the scheduler retries. A coarse tile comes
                // from the bundle and does not wait here (2026-12-22: Kartverket answered HTTP 500 and the start hung with every coarse
                // tile's data in); one that needs Kartverket after all (abroad) waits in PausedDem.
                // Nor does a 1 m tile of the bundle's fine ground.
                while (key.Kind == TileKind.Fine && breakers.Dtm.IsOpen && !(dem is BundleDem own && await own.HasFine(key.Bounds))) await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(1000, breakers.Dtm.RemainingMs)), ct);
                HeightGrid grid;
                var demKind = key.Kind == TileKind.Coarse ? StreamRates.Kind.Coarse : StreamRates.Kind.Fine;
                double demAsked = Time.realtimeSinceStartupAsDouble;
                rates.Asked(demKind, demAsked);
                try { grid = await dem.Fetch(key.Bounds, key.CellM, ct); }
                catch (Exception e) when (!(e is OperationCanceledException))
                {
                    if (!breakers.Dtm.IsOpen) { breakers.Dtm.Trip(); RallyLog.Warn($"tile: DTM paused {CircuitBreaker.OpenMs / 1000:0} s ({e.Message}); other data keeps loading"); }
                    throw;
                }
                finally { double now = Time.realtimeSinceStartupAsDouble; rates.Answered(demKind, now, now - demAsked); }
                if (grid == null || grid.N != TileScheduler.Samples)
                {
                    grid?.Dispose();
                    throw new Exception($"DEM {key}: {(grid == null ? "no data" : grid.N + " samples")}");
                }
                double latitude = Proj.ToLatLon(key.Origin).Lat;
                long demMs = tileWatch.ElapsedMilliseconds;
                results.Enqueue(new TileResult
                {
                    Key = key,
                    Apply = () =>
                    {
                        if (world == null) { grid.Dispose(); return true; }
                        if (key.Kind == TileKind.Fine && HoldFineTile(key)) return false;
                        world.OnTileData(key, grid.Heights, null, null, latitude);
                        grid.Dispose();
                        var st = world.GetStats();
                        RallyLog.Info($"tile: {key} ground ready, DEM in {demMs} ms, shown {tileWatch.ElapsedMilliseconds} ms after the request (loaded {st.CoarseLoaded} coarse + {st.FineLoaded} fine, {st.Pending} pending)");
                        return true;
                    },
                });
                if (key.Kind == TileKind.Coarse && await OverlayTurn(key, ct)) await FetchFeatures(key, ct);   // GameController.PhoneBudget.cs
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                RallyLog.Warn($"tile {key} failed: {e.Message}");
                results.Enqueue(new TileResult { Key = key, Apply = () => { world?.FetchFailed(key); return true; } });
            }
        }

        /// <summary>
        /// A 1 m tile landing under the car replaces the 8 m ground it is driving on; the two DTMs differ by
        /// decimetres and the suspension absorbs that, but not while the car is on the tile's edge. So a fine
        /// tile waits while the car is within FineTileHoldDistance of it, at most 3 s (then it snaps anyway).
        /// </summary>
        bool HoldFineTile(TileKey key)
        {
            if (car == null) return false;
            return key.RectDistance(FloatingOrigin.ToUtm(car.State.Pos)) < FineTileHoldDistance;
        }

        /// <summary>
        /// The overlay data of a coarse tile, each type on its own (<see cref="OverlayFetch"/>): OSM roads + features, SR16 forest,
        /// NVDB surfaces, signs and lights. Whatever lands is applied at once, from when the tile's roads are in (<see cref="QueueOverlay"/>); a type without an answer
        /// is asked again after its own service's pause, without holding back or asking again for the others. (It used to await
        /// all six in turn and, when the roads were missing, ask every type again after 45 s.)
        /// </summary>
        async Task FetchFeatures(TileKey key, CancellationToken ct)
        {
            var d = new TileOverlay { AskedAt = Time.realtimeSinceStartup };
            overlays[key] = d;
            bool Live() => world != null && world.Tiles.ContainsKey(key) && overlays.TryGetValue(key, out var cur) && cur == d;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            RallyLog.Info($"overlay: {key} asking OSM roads (road regions {string.Join(" ", RoadRegions.Around(key))}) and map features, SR16 forest and NVDB surfaces, signs, lights and traffic signals");
            await fetch.Fetch(key, d, Live, what =>
            {
                if ((what & OverlayData.Roads) != 0) RallyLog.Info($"overlay: {key} roads {d.Roads.Ways.Count} ways (its own and the 8 neighbours' road regions in) after {watch.ElapsedMilliseconds} ms");
                if ((what & OverlayData.Features) != 0)
                {
                    if (d.Features != null) RallyLog.Info($"overlay: {key} map features: {d.Features.Buildings.Count} buildings, {d.Features.Areas.Count} land-use areas, {d.Features.Waterways.Count} waterways, {d.Features.PowerLines.Count} power lines after {watch.ElapsedMilliseconds} ms");
                    else RallyLog.Info($"overlay: {key} map features: none after {watch.ElapsedMilliseconds} ms");
                }
                if ((what & OverlayData.Cover) != 0) RallyLog.Info($"overlay: {key} SR16 forest raster {d.Cover.Width}×{d.Cover.Height} cells (16 m) after {watch.ElapsedMilliseconds} ms");
                if ((what & OverlayData.Signs) != 0) RallyLog.Info($"overlay: {key} NVDB signs: {d.Signs.Plates.Count} plates, {d.Signs.SpeedLimits.Count} speed limits after {watch.ElapsedMilliseconds} ms");
                if ((what & OverlayData.Lights) != 0) RallyLog.Info($"overlay: {key} NVDB street lights: {d.Lights.Points.Count} points, {d.Lights.Stretches.Count} lit stretches after {watch.ElapsedMilliseconds} ms");
                if ((what & OverlayData.Signals) != 0) RallyLog.Info($"overlay: {key} NVDB traffic signals: {d.Signals.Plants.Count} plants, {d.Signals.Points.Count} points after {watch.ElapsedMilliseconds} ms");
                if ((what & OverlayData.Surfaces) != 0) RallyLog.Info($"overlay: {key} NVDB road surfaces and widths: {d.Surfaces.Count} lines after {watch.ElapsedMilliseconds} ms");
                QueueOverlay(key, d);
            }, ct);
        }

        /// <summary>NVDB's first surface answer may take its full timeout; the roads wait for it (once) at most this long.</summary>
        const float SurfaceWait = NvdbSource.TimeoutMs / 1000f + 1f;
        /// <summary>A tile's other overlay data waits at most this long for its roads (<see cref="QueueOverlay"/>), then is applied without them.</summary>
        const float RoadsWait = 30f;

        /// <summary>
        /// Apply what has landed for the tile (<see cref="TileOverlay.Pending"/>) in steps (<see cref="OverlaySteps"/>); data
        /// that lands meanwhile joins the overlay that is queued or stepping.
        /// </summary>
        void QueueOverlay(TileKey key, TileOverlay d)
        {
            if (d.Queued || d.Pending == OverlayData.None) return;
            d.Queued = true;
            float waitSince = -1f;
            System.Collections.IEnumerator steps = null;
            var overlay = new TileResult { Key = key, Overlay = true, Data = d };
            overlay.Apply = () =>
            {
                if (world == null || !world.Tiles.ContainsKey(key) || !overlays.TryGetValue(key, out var cur) || cur != d) { d.Queued = false; return true; }
                if (!world.Scheduler.IsReady(key)) return false;    // the DTM result is still ahead in the queue
                if (waitSince < 0f) waitSince = Time.realtimeSinceStartup;
                if (steps == null)
                {
                    // Nothing of a tile is applied before its roads have landed (at most RoadsWait, not while Overpass is paused):
                    // land cover and trees applied first were planted again when the roads came, and signs, lights and surfaces
                    // waited for the roads anyway; 120–190 applies per start instead of ~40 (tasks/road_types_20261211.md, 2026-12-11).
                    if (d.Roads == null && Time.realtimeSinceStartup - waitSince < RoadsWait && !(breakers?.Overpass.IsOpen ?? false)) return false;
                    // The roads wait once for NVDB's first surface answer (a later one sets them again). Not for the neighbours'
                    // DTMs any more: the region networks are fitted on their own ground (RoadGround).
                    if ((d.Pending & OverlayData.Roads) != 0 && d.Roads != null)
                    {
                        float waited = Time.realtimeSinceStartup - waitSince;
                        if (waited < SurfaceWait && !d.SurfacesTried) return false;
                    }
                    steps = OverlaySteps(key, d);
                    overlay.Stepping = true;
                }
                // One step per call (roads, ribbon, bridges, signs, splat, water, houses, their collider, carve): the queue
                // runs more of them in the same frame while the streaming budget lasts, else next frame.
                bool more;
                try { more = steps.MoveNext(); if (loseSquares && d.Failed == 0) throw new Exception("lost on purpose (&losesquares)"); }
                catch (Exception e) { OverlayFailed(key, d, e); return true; }   // it ended the steps for good, and the square stayed without roads (GameController.LostRoads.cs)
                if (more) { overlay.Waiting = steps.Current == WaitingForData; return false; }
                d.Queued = false;
                QueueOverlay(key, d);   // the houses and fields it left for after the other tiles' roads
                return true;
            };
            results.Enqueue(overlay);
        }

        /// <summary>The lights are asked for a little beyond the tile: a registered point just across the edge keeps a made-up post away.</summary>
        static Bounds25833 LightQueryBounds(TileKey key)
        {
            var b = key.Bounds;
            return new Bounds25833(b.MinE - LightPlacement.DefaultSpacing, b.MinN - LightPlacement.DefaultSpacing, b.MaxE + LightPlacement.DefaultSpacing, b.MaxN + LightPlacement.DefaultSpacing);
        }

        /// <summary>
        /// The signals are asked for <see cref="SignalMargin"/> m beyond the tile: a plant whose centre is in the tile keeps its
        /// poles across the edge.
        /// </summary>
        static Bounds25833 SignalQueryBounds(TileKey key)
        {
            var b = key.Bounds;
            return new Bounds25833(b.MinE - SignalMargin, b.MinN - SignalMargin, b.MaxE + SignalMargin, b.MaxN + SignalMargin);
        }
        const double SignalMargin = 60;

        /// <summary>
        /// A coarse tile's overlay in steps, so no frame does all of it (it was grading, re-carving up to nine tiles, ribbon,
        /// bridges and their collider, signs, splat, water, houses and their collider, all in one frame): the re-carves go to
        /// TileWorld's queue, everything else is one step per MoveNext. Applies what is pending, until nothing is: roads (again
        /// when NVDB surfaces land after them), then signs and lights against them, then land cover, water and houses.
        /// </summary>
        System.Collections.IEnumerator OverlaySteps(TileKey key, TileOverlay d)
        {
            var overlayWatch = System.Diagnostics.Stopwatch.StartNew();
            while (d.Pending != OverlayData.None)
            {
                var now = d.Pending;
                d.Pending = OverlayData.None;
                // Drivable road first (2026-12-19): an overlay with nothing but scenery to apply (land cover, water, houses, signs,
                // lights, signals that landed or were asked again after its roads) waits while another tile's roads are waiting to be
                // drawn; it goes back in the queue behind them (NearestOverlaysFirst sorts road work first). It used to step on to
                // its end once started, and a town tile's houses held the next tile's roads back.
                // The car's own tile and those within SceneryNearM never wait (owner 2026-12-19: central Oslo's houses came ~3 min
                // after START, behind every road tile of the town).
                var behindRoads = DeferredForRoads(now, SceneryMustWait(key));
                if (behindRoads != OverlayData.None)
                {
                    d.Pending |= behindRoads; now &= ~behindRoads;
                    if (now == OverlayData.None) { deferredForRoads++; break; }
                }
                // Roads before houses: while other tiles' roads wait to be drawn, this tile's land cover, water and houses wait
                // (they go back in the queue, behind those roads). Houses built with each tile's roads held the roads of the
                // tiles after it back by seconds each.
                bool roadsFirst = (now & (OverlayData.Roads | OverlayData.Surfaces)) != 0 && d.Roads != null && SceneryMustWait(key);
                if (roadsFirst) { d.Pending = now & (OverlayData.Features | OverlayData.Cover); now &= ~(OverlayData.Features | OverlayData.Cover); }
                if ((now & (OverlayData.Roads | OverlayData.Surfaces)) != 0 && d.Roads != null)
                {
                    long t0 = FrameProbe.Start();
                    roads.Focus = car != null ? CarAhead() : startArea;
                    roads.HoldRegions(key);   // none of them trimmed by other tiles' builds before this tile is set
                    // The networks of the regions the tile touches (RoadNetwork): built once per region from the region's whole answer,
                    // fitted on the raw coarse DTM, water for the bridge rule from that DTM's sea (the same whichever tile asks first).
                    foreach (var r in RoadGraph.RegionsFor(key))
                    {
                        if (roads.HasNetwork(r)) continue;
                        bool strip = roads.StripFor(key, r);   // phones: a neighbour only as far as this tile looks into it
                        if (strip && roads.HasStrip(key, r)) continue;
                        RoadGraphData regionData = null;
                        if (roadRegions != null)
                        {
                            var task = roadRegions.Region(new RoadRegions.Key(r.I, r.J), cts.Token);
                            while (!task.IsCompleted)
                            {
                                FrameProbe.Stop(".ov.roads", t0);
                                yield return WaitingForData;
                                if (!world.Tiles.ContainsKey(key)) yield break;
                                t0 = FrameProbe.Start();
                            }
                            if (task.Status == System.Threading.Tasks.TaskStatus.RanToCompletion) regionData = task.Result;
                        }
                        // No region answer (the fake sources, an area cached before road regions): the tile's own ways.
                        regionData ??= d.Roads;
                        // Tubes that go on into other regions: those regions' tubes too, the roads at their nodes and what their bridges say (NeighbourTubes),
                        // so a tube split into ways is one tube with the same floor whichever region works it out (Tunnels.NetworkProfiles).
                        List<RoadWay> tubeContext = null; SharedTubes sharedTubes = null;
                        if (roadRegions != null && regionData != null)
                            for (var around = neighbourTubes.Steps(r, regionData, roadRegions, roadGround, WaitingForData, (c, s) => { tubeContext = c; sharedTubes = s; }); ;)
                            {
                                bool more = around.MoveNext();
                                FrameProbe.Stop(".ov.roads", t0);
                                if (!more) break;
                                yield return around.Current;
                                if (!world.Tiles.ContainsKey(key)) yield break;
                                t0 = FrameProbe.Start();
                            }
                        var groundTiles = RoadGraph.GroundTilesFor(r, regionData, tubeContext);
                        var netWatch = System.Diagnostics.Stopwatch.StartNew();
                        while (!roadGround.Ready(groundTiles, cts.Token))
                        {
                            FrameProbe.Stop(".ov.roads", t0);
                            yield return WaitingForData;
                            if (!world.Tiles.ContainsKey(key)) yield break;
                            t0 = FrameProbe.Start();
                        }
                        long groundMs = netWatch.ElapsedMilliseconds;
                        roadGround.Hold(groundTiles);   // not freed by another region's build halfway through this one (RoadGround.Hold)
                        try
                        {
                            var sea = new WaterProbe(null, roadGround.HeightAt);
                            for (var build = strip ? roads.EnsureStripSteps(key, r, () => regionData, roadGround.HeightAt, sea.Wet, tubeContext, sharedTubes)
                                                   : roads.EnsureNetworkSteps(r, () => regionData, roadGround.HeightAt, sea.Wet, tubeContext, sharedTubes); ;)
                            {
                                bool more = build.MoveNext();
                                FrameProbe.Stop(".ov.network", t0);
                                if (!more) break;
                                yield return null;
                                if (!world.Tiles.ContainsKey(key)) yield break;
                                t0 = FrameProbe.Start();
                            }
                        }
                        finally { roadGround.Release(groundTiles); }
                        var net = strip ? roads.StripOf(key, r) : roads.NetworkOf(r);
                        if (net != null)
                            RallyLog.Info(FormattableString.Invariant($"roads: {r} {(strip ? "strip for " + key : "network")} {net.Pieces.Count} pieces, {net.Samples} samples, {net.Separators} separators, fit {net.FitMs:0} ms ({net.Iterations} CG iterations, residual {net.Residual:0.0e0}), work {net.WorkMs:0} ms in {net.Steps} steps (largest {net.WorstStepMs:0.0} ms; without a GC in it p95 {net.StepP95Ms:0.0}, largest {net.WorstStepNoGcMs:0.0} ms; {net.GcSteps} with a GC), ground {groundTiles.Count} tiles in {groundMs} ms, {netWatch.ElapsedMilliseconds} ms after asking"));
                        t0 = FrameProbe.Start();
                    }
                    var lines = new List<RoadPolyline>();
                    // The tile's ways read the ground under them: all of it in and held while they are graded (a tile of a region built long
                    // ago graded on freed tiles, read as 0: pits under Dovrebanen at Tretten, 2026-12-15).
                    var tileGround = RoadGround.TilesFor(key, d.Roads);
                    roadGround.Hold(tileGround);
                    try
                    {
                        while (!roadGround.Ready(tileGround, cts.Token))
                        {
                            FrameProbe.Stop(".ov.roads", t0);
                            yield return WaitingForData;
                            if (!world.Tiles.ContainsKey(key)) yield break;
                            t0 = FrameProbe.Start();
                        }
                        var grade = roads.SetTileSteps(lines, key, d.Roads, roadGround.HeightAt, d.Surfaces);
                        for (;;)
                        {
                            bool more = grade.MoveNext();
                            FrameProbe.Stop(".ov.roads", t0);
                            if (!more) break;
                            yield return null;
                            if (!world.Tiles.ContainsKey(key)) yield break;
                            t0 = FrameProbe.Start();
                        }
                    }
                    finally { roadGround.Release(tileGround); }
                    t0 = FrameProbe.Start();
                    RallyLog.Info($"overlay: {key} {roads.SurfaceStatsFor(key)}");
                    if (roadGround.MissingReads > 0) { RallyLog.Info($"roads: ground read {roadGround.MissingReads} times where no tile was in (answered 0)"); roadGround.MissingReads = 0; }
                    var b = key.Bounds;
                    if (roadsShown.Contains(key))   // a tile not shown yet is carved when it is (ShowRoads)
                        world.QueueRecarveWithin(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad));
                    FrameProbe.Stop(".ov.roads", t0);
                    yield return null;
                    if (!world.Tiles.ContainsKey(key)) yield break;
                    // The ribbon in two steps, a frame apart (planning, then the mesh): a town tile's was one 70 ms frame.
                    d.FarRuns = FarRoads(key) ? lines : null;   // GameController.PhoneBudget.cs
                    for (var rb = d.FarRuns != null ? BuildFarRoads(key, lines) : BuildRibbon(key, lines); ;)
                    {
                        t0 = FrameProbe.Start();
                        bool more = rb.MoveNext();
                        FrameProbe.Stop(".ov.ribbon", t0);
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                        if (!more) break;
                    }
                    Mesh tubes = null, tubeWalls = null;
                    for (var tb = TunnelMesh.BuildSteps(lines, key.Origin, p => world.BaseHeightAt(p), key.Bounds, (drawn, solid) => { tubes = drawn; tubeWalls = solid; }); ;)
                    {
                        t0 = FrameProbe.Start();
                        bool more = tb.MoveNext();
                        FrameProbe.Stop(".ov.tunnels", t0);
                        if (!more) break;
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                    }
                    // Tunnels, central barriers and bridges a frame apart (one frame of 3.4 s for an Oslo tile, 2026-12-24).
                    for (int part = 0; part < 3; part++)
                    {
                        t0 = FrameProbe.Start();
                        if (part == 0) ShowTunnels(key, lines, tubes, tubeWalls); else if (part == 1) BuildMedians(key, lines); else BuildBridges(key, lines);
                        FrameProbe.Stop(part == 0 ? ".ov.tunnels" : part == 1 ? ".ov.medians" : ".ov.bridges", t0);
                        if (part == 2) break;
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                    }
                    // Both landed and both drawn: the lines are read no more (0.4 MB for an Oslo tile; the editor's surveys still read them).
                    if (!Application.isEditor && d.Surfaces != null && (d.Pending & (OverlayData.Roads | OverlayData.Surfaces)) == 0) { d.Surfaces = TileOverlay.Used; roads.ForgetSurfaces(key); }
                    if (!d.RoadsIn) rates.TileDone();   // one more tile with its roads drawn: the work per tile (StreamRates, GameController.Streaming.cs)
                    d.RoadsIn = true;
                    // Rivers built before these roads are cut under them (implied culverts, Water.CutUnderRoads).
                    for (var ws = world.RoadsDrawnSteps(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad)); ws.MoveNext();)
                    {
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                    }
                    ShowRoads();
                    PlaceDroppedSignsAgain(key);
                    // Signs and lights stand against the roads: (again) now that these are in — after the other tiles' roads
                    // while those wait (AfterOtherRoads).
                    var against = (d.Signs != null ? OverlayData.Signs : OverlayData.None) | (d.Lights != null ? OverlayData.Lights : OverlayData.None)
                        | (d.Signals != null ? OverlayData.Signals : OverlayData.None);
                    if (roadsFirst || SceneryMustWait(key))
                    {
                        var later = AfterOtherRoads(now, against);
                        d.Pending |= later; now &= ~later;
                        roadsFirst = true;
                    }
                    else now |= against;
                    yield return null;
                    if (!world.Tiles.ContainsKey(key)) yield break;
                }
                else if ((now & OverlayData.Surface) != 0 && d.FarRuns != null)
                {
                    // The car comes near: the surface in full, on the roads as they were graded. The strips stay until it is made.
                    for (var rb = BuildRibbon(key, d.FarRuns); ;)
                    {
                        long t0 = FrameProbe.Start();
                        bool more = rb.MoveNext();
                        FrameProbe.Stop(".ov.ribbon", t0);
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                        if (!more) break;
                    }
                    d.FarRuns = null;
                }
                if ((now & OverlayData.Signs) != 0 && d.RoadsIn && d.Signs != null)
                {
                    for (var placing = PlaceSigns(key, d.Signs); ;)
                    {
                        long t0 = FrameProbe.Start();
                        bool more = placing.MoveNext();
                        FrameProbe.Stop(".ov.signs", t0);
                        yield return null;
                        if (!world.Tiles.ContainsKey(key)) yield break;
                        if (!more) break;
                    }
                }
                if ((now & OverlayData.Lights) != 0 && d.RoadsIn && d.Lights != null)
                {
                    long t0 = FrameProbe.Start();
                    PlaceLights(key, d.Lights);
                    FrameProbe.Stop(".ov.lights", t0);
                    yield return null;
                    if (!world.Tiles.ContainsKey(key)) yield break;
                }
                if ((now & OverlayData.Signals) != 0 && d.RoadsIn && d.Signals != null)
                {
                    long t0 = FrameProbe.Start();
                    PlaceSignals(key, d.Signals);
                    FrameProbe.Stop(".ov.signals", t0);
                    yield return null;
                    if (!world.Tiles.ContainsKey(key)) yield break;
                }
                if (roadsFirst) break;
                // Land cover, water and houses: whichever of the forest and the map features is in (both again when the other lands).
                if ((now & (OverlayData.Features | OverlayData.Cover)) != 0)
                {
                    var fs = world.OnTileFeaturesSteps(key, d.Cover, d.Features);
                    while (fs.MoveNext()) yield return null;
                }
                // The verge cells here (and the neighbours' along the border: their roads reach in) plant again on the new roads,
                // land cover, houses, signs and lights.
                var vb = key.Bounds;
                verges?.Invalidate(new Bounds25833(vb.MinE - RoadGraph.TilePad, vb.MinN - RoadGraph.TilePad, vb.MaxE + RoadGraph.TilePad, vb.MaxN + RoadGraph.TilePad));
                scenery?.Invalidate(new Bounds25833(vb.MinE - RoadGraph.TilePad, vb.MinN - RoadGraph.TilePad, vb.MaxE + RoadGraph.TilePad, vb.MaxN + RoadGraph.TilePad));
                parked?.Invalidate(new Bounds25833(vb.MinE - RoadGraph.TilePad, vb.MinN - RoadGraph.TilePad, vb.MaxE + RoadGraph.TilePad, vb.MaxN + RoadGraph.TilePad));
                RallyLog.Info($"overlay: {key} applied {now}: roads {(d.RoadsIn ? "carved + ribbon" : "not in yet")}, forest {(d.Cover != null ? "tinted + trees" : "not in yet")}, houses and water {(d.Features != null ? "built" : "not in yet")}, after {overlayWatch.ElapsedMilliseconds} ms");
            }
        }

        /// <summary>
        /// What of an overlay's pending data waits while another tile's roads wait to be drawn: all of its scenery (land cover, water,
        /// houses, signs, lights, signals) when it has no roads of its own to draw now; nothing when it does (its roads go first, and
        /// <see cref="AfterOtherRoads"/> holds its scenery back after them).
        /// </summary>
        public static OverlayData DeferredForRoads(OverlayData now, bool otherRoadsWaiting)
            => otherRoadsWaiting && (now & (OverlayData.Roads | OverlayData.Surfaces)) == 0
                ? now & (OverlayData.Features | OverlayData.Cover | OverlayData.Signs | OverlayData.Lights | OverlayData.Signals) : OverlayData.None;

        /// <summary>Scenery (houses, land cover, signs, lights) of a tile this close to the car (m, rectangle distance) never waits for other tiles' roads.</summary>
        public const double SceneryNearM = 300;

        /// <summary>A tile's scenery waits behind other tiles' roads only when it is farther than <see cref="SceneryNearM"/> from the car.</summary>
        public static bool SceneryWaits(bool otherRoadsWaiting, double distanceToCar) => otherRoadsWaiting && distanceToCar > SceneryNearM;

        /// <summary>The car (or, before it stands, the start point) in EPSG:25833.</summary>
        Utm33 CarOrStart => car != null ? FloatingOrigin.ToUtm(car.State.Pos) : startArea;

        bool SceneryMustWait(TileKey key) => SceneryWaits(OtherRoadsWaiting(key), key.RectDistance(CarOrStart));

        /// <summary>Scenery-only overlay runs put back behind waiting roads (<see cref="DeferredForRoads"/>), for the stream survey.</summary>
        int deferredForRoads;

        /// <summary>
        /// What of a tile's overlay waits, once its roads are drawn, while other tiles' roads are still to be drawn: its houses,
        /// fields and forest, and its signs, lights and traffic signals (<paramref name="against"/>: those that have landed). None of it is needed
        /// to show the roads, and placing a town tile's signs took 0.1–0.7 s of the start area's critical path (2026-11-22).
        /// </summary>
        public static OverlayData AfterOtherRoads(OverlayData now, OverlayData against)
            => (now & (OverlayData.Features | OverlayData.Cover | OverlayData.Signs | OverlayData.Lights | OverlayData.Signals)) | (against & (OverlayData.Signs | OverlayData.Lights | OverlayData.Signals));

        /// <summary>
        /// The tile's NVDB plates (and made-up 362s where the limit changes without one) onto the shoulders of its roads, in steps
        /// (the made-up plates, then SignPlacement.PlatesPerStep plates a step).
        /// </summary>
        System.Collections.IEnumerator PlaceSigns(TileKey key, SignSet set)
        {
            var plates = new List<SignPlate>(set.Plates);
            var made = SignPlacement.SpeedChangePlates(set.SpeedLimits, set.Plates, key.Bounds);
            plates.AddRange(made);
            if (overlays.TryGetValue(key, out var lines) && lines.Roads?.TaggedFrom != null) set.SpeedLimits = TubeLimits.Mark(set.SpeedLimits, lines.Roads.TaggedFrom);
            plates.AddRange(TubeObjects.At(key.I, key.J));
            var tubes = new List<TubeStretch>(); roads.TubesIn(key, tubes);
            if (tubes.Count > 0) plates.AddRange(TubeEquipment.Plates(tubes, plates, (p, way) => SpeedLimitRule.KmhAt(set.SpeedLimits, new Utm33(p.x, p.y), way, tube: true)));
            yield return null;
            // The zone speed only for the zone plates (366 / 368) that use it: asked for every plate it scanned every speed-limit point of the
            // tile per plate, 0.4–0.7 s in one frame for a town tile (2026-11-28 stream survey).
            var result = new SignPlacement.Placed();
            var steps = SignPlacement.PlaceSteps(plates, roads, p => SignCatalog.For(p, SignPlacement.IsZonePlate(p) ? SignPlacement.ZoneKmhAt(set.SpeedLimits, p.Position) : 0), key.Bounds, result);
            while (steps.MoveNext()) yield return null;
            var posts = result.Posts;
            // A tunnel's speed plates name the limit the game holds there (TubeSpeedPlates).
            var disagree = new List<string>();
            TubeSpeedPlates.Agree(posts, set.SpeedLimits, post => roads.Nearest(post.Position, SignPlacement.SearchRadius, RoadLayer.Tunnel, out var tube) ? tube.Distance : 0, disagree);
            if (disagree.Count > 0) RallyLog.Info($"signs: {key} {disagree.Count} speed plates in tunnels name another limit than the road has: {string.Join("; ", disagree.GetRange(0, Math.Min(3, disagree.Count)))}");
            // A barrier across each street end closed to cars (the street goes on past it for walkers): not a cut into the verge.
            int barriers = 0;
            if (overlays.TryGetValue(key, out var rd) && rd.Roads != null)
                foreach (var e in RoadEnds.Find(rd.Roads, key.Bounds))
                {
                    var b = SignPlacement.ClosedEndBarrier(e.At, e.Outward, -1 - (long)(Math.Abs(e.At.E * 31 + e.At.N) % 1e9), roads);
                    if (b != null) { posts.Add(b); barriers++; }
                }
            int placed = 0; foreach (var post in posts) placed += post.Plates.Count;
            signs.SetTile(key, posts);
            if (sights != null && posts.Exists(p => p.Plates.Exists(pl => pl.Plate?.Number == "512")))
                sights.Invalidate(key.Bounds);   // a bus stop with an NVDB 512 sign here leaves its own sign out (SightLayer.BusStops)
            if (overlays.TryGetValue(key, out var od)) { od.SignsDone = true; od.SignsPlaced = placed; od.SignsOffRoad = result.OffRoad; }
            RallyLog.Info($"overlay: {key} signs: {placed} plates on {posts.Count} posts ({made.Count} speed-limit changes without a plate, {barriers} barriers at streets closed to cars), {result.Skipped} without a design, {result.OffRoad} away from the roads");
        }

        /// <summary>
        /// A tile's roads are drawn: the neighbours that dropped plates for want of a road place their signs again, since a plate
        /// within SignPlacement.SearchRadius of this tile's roads may stand by one of them (2026-12-02: before, those plates near a
        /// tile border were lost for good when the neighbour's roads came later). Their traffic signals are placed again too: a junction
        /// by the border gets its incoming streets from both tiles (2026-12-18: approaches without a light when a neighbour came later).
        /// </summary>
        void PlaceDroppedSignsAgain(TileKey key)
        {
            foreach (var kv in overlays)
            {
                var k = kv.Key; var n = kv.Value;
                if (k.Equals(key) || k.Kind != key.Kind || Math.Abs(k.I - key.I) > 1 || Math.Abs(k.J - key.J) > 1) continue;
                // a junction by the border may have incoming streets in this tile: its signals by approach again (2026-12-18)
                bool signals = n.SignalsDone && n.Signals != null && n.Signals.Plants.Count > 0 && n.RoadsIn;
                bool signs = n.SignsDone && n.SignsOffRoad != 0 && n.Signs != null && n.RoadsIn;
                if (!signs && !signals) continue;
                if (signs) n.Pending |= OverlayData.Signs;
                if (signals) n.Pending |= OverlayData.Signals;
                QueueOverlay(k, n);
            }
        }

        /// <summary>
        /// A roadside prop's foot (street light, signal pole, speed camera) inside a road tunnel (TileWorld.TunnelAt): not where a street runs
        /// over a shallow tube and the foot is the street's (TubeCover, owner 2026-12-20 Tåsentunnelen) and stands on the street's ground. Near a
        /// portal the ground over the tube is cut open down to its road: a street light kept there stood on Tåsentunnelen's exit ramp.
        /// </summary>
        bool PropInTunnel(Utm33 p)
        {
            var xz = FloatingOrigin.ToWorldXZ(p);
            if (!world.TunnelAt(xz, out _)) return false;
            float level = TubeCover.PropLevel(roads, p);
            return float.IsNaN(level) || math.abs(world.HeightAtLevel(xz, level) - level) > TubeCover.StreetGround;
        }

        /// <summary>A roadside prop's ground: the street's over a shallow tube (TubeCover), else TileWorld.HeightAt.</summary>
        float PropHeight(Utm33 p) => world.HeightAtLevel(FloatingOrigin.ToWorldXZ(p), TubeCover.PropLevel(roads, p));

        /// <summary>The tile's NVDB street lights (and posts along lit stretches without registered points) beside its roads, never in a tunnel.</summary>
        void PlaceLights(TileKey key, LightSet set)
        {
            var posts = LightPlacement.Place(set, roads, key.Bounds, PropInTunnel, out var st);
            lights.SetTile(key, posts);
            roadside?.LightsChanged(key);   // no snow poles in lit streets
            RallyLog.Info($"overlay: {key} street lights: {st.Real} registered + {st.Filled} along lit stretches; skipped {st.NotOnMast} not on a mast, {st.OffRoad} away from the roads, {st.DeckOrTunnel} on a bridge or in a tunnel, {st.OnRoad} on a road");
        }

        /// <summary>The tile's NVDB traffic signals (plants whose centre is in the tile) beside its roads, never in a tunnel.</summary>
        void PlaceSignals(TileKey key, SignalSet set)
        {
            var plants = SignalPlacement.Place(set, roads, key.Bounds, PropInTunnel, out var st);
            crossings?.SetTile(key, roads, plants);   // GameController.Trains.cs: the level crossings' lamps
            trafficSignals.SetTile(key, plants);
            if (overlays.TryGetValue(key, out var od)) od.SignalsDone = true;
            WorksTileReady(key);   // GameController.Roadworks.cs
            RallyLog.Info($"overlay: {key} traffic signals: {st.Plants} plants ({st.Dark} dark), {st.Poles} poles ({st.Synthesized} made up for plants without points); skipped {st.LaneOnly} lane-signal points/plants, {st.NoRoad} away from the roads, {st.InTunnel} in a tunnel, {st.OnRoad} on a road, {st.Skipped} plants with nothing drawn, {st.Stacked} points stacked at one placeholder spot");
        }

        /// <summary>
        /// Tile results oldest first while the frame's streaming budget lasts (<see cref="WorkBudget"/>), at least one; a
        /// result that is not done (a fine tile held near the car, an overlay between its steps) goes to the back.
        /// </summary>
        void ApplyTileResults()
        {
            // An overlay that has started stepping goes on first, to the end: it went to the back of the queue after every
            // step before, and the start tile's 389 ways took minutes to grade (half-carved terrain and no ribbon meanwhile).
            while (activeOverlay != null)
            {
                long t0 = FrameProbe.Start(), tw = System.Diagnostics.Stopwatch.GetTimestamp();
                bool road = activeOverlay.Data == null || !activeOverlay.Data.RoadsIn;
                double carve0 = world.CarveMs;
                bool done = activeOverlay.Apply();
                if (road && world != null) rates.RoadWork(MsSince(tw) - (world.CarveMs - carve0));   // the carves are counted on their own
                FrameProbe.Stop("apply.coarse", t0);
                if (done) activeOverlay = null;
                else if (activeOverlay.Waiting) break;   // its data is not in yet: the ground results go on meanwhile
                if (!WorkBudget.Left) return;
            }
            if (results.Count > 1) NearestOverlaysFirst();
            if (Time.realtimeSinceStartup >= nextShowRoads) { nextShowRoads = Time.realtimeSinceStartup + 0.25f; ShowRoads(); }   // carves done, RoadsHoldSeconds run out
            for (int n = results.Count; n > 0 && results.Count > 0; n--)
            {
                ApplyOneTileResult();
                if (!WorkBudget.Left) return;
            }
        }

        float nextShowRoads, nextCountsLog;
        bool waded;   // the car stood in water in the last frame

        /// <summary>
        /// The overlays waiting to start, those with roads to draw first, then the car's tile and its neighbours, the route's corridor
        /// by distance along the route, the rest nearest the car (the start pin while loading) first (<see cref="Urgency"/>), behind the ground results: the
        /// roads around the car are drawn first, so its part of the network is complete and shown first (<see cref="ShowRoads"/>).
        /// They used to go in the order their data landed, and the start tile was drawn among the last.
        /// </summary>
        /// <summary>Another tile has roads landed and not drawn yet.</summary>
        bool OtherRoadsWaiting(TileKey key)
        {
            foreach (var kv in overlays)
                if (!kv.Key.Equals(key) && kv.Value.Roads != null && (kv.Value.Pending & (OverlayData.Roads | OverlayData.Surfaces)) != 0 && world.Scheduler.IsReady(kv.Key)) return true;
            return false;
        }

        void NearestOverlaysFirst()
        {
            var at = CarOrStart;
            sortGround.Clear(); sortWaiting.Clear();
            foreach (var r in results) (r.Overlay && !r.Stepping ? sortWaiting : sortGround).Add(r);
            if (sortWaiting.Count < 2) return;
            sortAt = at;
            sortAhead = CarAhead();
            sortWaiting.Sort(byDistance ??= ByDistance);
            results.Clear();
            foreach (var r in sortGround) results.Enqueue(r);
            foreach (var r in sortWaiting) results.Enqueue(r);
        }

        readonly List<TileResult> sortGround = new List<TileResult>(), sortWaiting = new List<TileResult>();
        Utm33 sortAt, sortAhead;
        Comparison<TileResult> byDistance;
        int ByDistance(TileResult a, TileResult b)
        {
            // Road work first, and the scenery of the tiles round the car with it (SceneryNearM), then by urgency.
            int ra = RoadsPending(a) || a.Key.RectDistance(sortAt) <= SceneryNearM ? 0 : 1, rb = RoadsPending(b) || b.Key.RectDistance(sortAt) <= SceneryNearM ? 0 : 1;
            return ra != rb ? ra.CompareTo(rb) : Urgency(a.Key, sortAt, sortAhead).CompareTo(Urgency(b.Key, sortAt, sortAhead));   // around the car, the route, the rest
        }

        static bool RoadsPending(TileResult r) => r.Data != null && r.Data.Roads != null && (r.Data.Pending & (OverlayData.Roads | OverlayData.Surfaces | OverlayData.Surface)) != 0;

        void ApplyOneTileResult()
        {
            if (results.Count == 0) return;
            var r = results.Dequeue();
            // One overlay steps at a time: a second one started in the same frame used to step on from the queue alongside the
            // active one, and its roads could be set again (Rebuild) by the other halfway through its own grading.
            if (r.Overlay && !r.Stepping && activeOverlay != null) { results.Enqueue(r); return; }
            if (r.Overlay && !r.Stepping && StartTileFirst(r.Key)) { results.Enqueue(r); return; }
            if (r.Since == 0f) r.Since = Time.time;
            long t0 = FrameProbe.Start(), tw = System.Diagnostics.Stopwatch.GetTimestamp();
            bool road = !r.Overlay || r.Data == null || !r.Data.RoadsIn;   // ground, or an overlay before its roads are drawn
            double carve0 = world.CarveMs;
            bool done = r.Apply();
            if (road && world != null) rates.RoadWork(MsSince(tw) - (world.CarveMs - carve0));   // the carves are counted on their own
            FrameProbe.Stop(r.Key.Kind == TileKind.Fine ? "apply.fine" : "apply.coarse", t0);
            if (!done && r.Key.Kind == TileKind.Fine && Time.time - r.Since > 3f)
            {
                // Held only because the car is close: 3 s are up, let the fine tile snap in.
                float keep = FineTileHoldDistance;
                FineTileHoldDistance = -1f;
                done = r.Apply();
                FineTileHoldDistance = keep;
            }
            if (done) return;
            if (r.Stepping && activeOverlay == null) activeOverlay = r;
            else results.Enqueue(r);
        }

        /// <summary>The start waits at most this long (s) for the data of its own tile's roads before other tiles are built.</summary>
        const float StartTileDataWait = 30f;

        /// <summary>
        /// While the world loads, no other tile's roads are begun before the start's own (2026-12-27): a neighbour whose data landed a second earlier was built
        /// whole first, 17 s in central Oslo, with the road under the car waiting; on a slow machine the start's patience ran out and the car stood on grass.
        /// </summary>
        bool StartTileFirst(TileKey key)
        {
            if (car != null) return false;
            var home = TileKey.At(TileKind.Coarse, startArea);
            return !key.Equals(home) && overlays.TryGetValue(home, out var d) && !d.RoadsIn && (d.Roads != null || Time.realtimeSinceStartup - d.AskedAt < StartTileDataWait);
        }

        /// <summary>The road under the start is drawn, or its data did not come.</summary>
        bool StartTileDrawn()
            => !overlays.TryGetValue(TileKey.At(TileKind.Coarse, startArea), out var d) || d.RoadsIn || d.Roads == null && Time.realtimeSinceStartup - d.AskedAt > StartTileDataWait;

        /// <summary>Tiles whose ribbon has been shown: it stays shown (no flicker when a new tile's ground lands next to it).</summary>
        readonly HashSet<TileKey> roadsShown = new HashSet<TileKey>();
        /// <summary>When each coarse tile's roads were drawn (hidden until <see cref="ShowRoads"/> shows them).</summary>
        readonly Dictionary<TileKey, float> roadsInSince = new Dictionary<TileKey, float>();
        /// <summary>A tile's drawn roads wait at most this long for a neighbour (its DTM or its road regions failing), then show.</summary>
        const float RoadsHoldSeconds = 45f;

        /// <summary>
        /// A tile's ribbon appears when its roads are drawn and so are those of every neighbour the world wants (the tiles
        /// grade and draw their roads one after another, nearest the car first: <see cref="NearestOverlaysFirst"/>). A shown
        /// ribbon stays shown. Waiting for the neighbours' neighbours too (one network or nothing) held every road back until
        /// the whole 38-tile area was graded (49 s at Lillehammer, measured): grading is the slow part now, not the data. The
        /// carve (<see cref="RoadGraph.Shown"/>), the bridges and the tunnels appear with the ribbon: a graded road no longer shows
        /// as a bare carved patch.
        /// </summary>
        void ShowRoads()
        {
            if (world == null) return;
            // Nothing to decide while every drawn tile is shown and carved (the usual state while driving): no work, no garbage.
            bool pending = false;
            foreach (var kv in overlays) if (kv.Value.RoadsIn && !roadsCarved.Contains(kv.Key)) { pending = true; break; }
            if (!pending) return;
            var can = new HashSet<TileKey>();
            foreach (var kv in overlays)
                if (kv.Value.RoadsIn) { can.Add(kv.Key); if (!roadsInSince.ContainsKey(kv.Key)) roadsInSince[kv.Key] = Time.realtimeSinceStartup; }
            float now = Time.realtimeSinceStartup;
            var under = TileKey.At(TileKind.Coarse, CarOrStart);   // the car's own tile does not wait for its neighbours once the car stands there
            can = RoadRegions.Showable(can, roadsShown, n => world.Scheduler.TryGetState(n, out _), k => now - roadsInSince[k] > RoadsHoldSeconds || car != null && k.Equals(under));
            foreach (var k in can)
            {
                if (!roadsShown.Add(k)) continue;
                // Newly shown: its roads are carved now (RoadGraph.Shown), into the neighbours as far as they reach.
                var b = k.Bounds;
                world.QueueRecarveWithin(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad));
                verges?.Invalidate(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad));
                scenery?.Invalidate(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad));
                parked?.Invalidate(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad));
            }
            // The surface appears once its carve is done (the carve of a newly shown tile runs from the queue over the next
            // frames; drawn before it, the ribbon floated over the uncut ground on every embankment).
            foreach (var k in roadsShown)
                if (!roadsCarved.Contains(k))
                {
                    var b = k.Bounds;
                    if (!world.RecarvePendingWithin(new Bounds25833(b.MinE - RoadGraph.TilePad, b.MinN - RoadGraph.TilePad, b.MaxE + RoadGraph.TilePad, b.MaxN + RoadGraph.TilePad))) roadsCarved.Add(k);
                }
            foreach (var kv in ribbons) SetShown(kv.Value, roadsCarved.Contains(kv.Key));
            foreach (var kv in bridgeObjects) SetShown(kv.Value.go, roadsCarved.Contains(kv.Key));
            bool tubes = false;
            foreach (var kv in tunnelObjects) { bool show = roadsCarved.Contains(kv.Key); tubes |= kv.Value.go.activeSelf != show; SetShown(kv.Value.go, show); }
            if (tubes) world.TubesChanged();
            foreach (var kv in medianObjects) SetShown(kv.Value.go, roadsCarved.Contains(kv.Key));
        }

        /// <summary>Shown tiles whose carve is done: their ribbon, bridges and tunnels are drawn.</summary>
        readonly HashSet<TileKey> roadsCarved = new HashSet<TileKey>();

        static void SetShown(GameObject go, bool show)
        {
            if (go != null && go.activeSelf != show) go.SetActive(show);
        }

        /// <summary>A tile's paths and railway beds as they are drawn (<see cref="BuildRibbon"/>), for the trees to keep clear of.</summary>
        List<PathMask.Line> PathLinesOf(TileKey key)
        {
            if (noPaths || !overlays.TryGetValue(key, out var od) || od.Roads == null) return null;
            var list = new List<PathMask.Line>();
            foreach (var l in RibbonMesh.LineAreasOf(od.Roads))
            {
                var pts = new List<float2>(l.Points.Count);
                foreach (var p in l.Points) pts.Add((float2)(p - new double2(key.Origin.E, key.Origin.N)));
                list.Add(new PathMask.Line { Points = pts, Width = l.Width });
            }
            return list;
        }

        /// <summary>The road surface of a tile: RibbonMesh over the carved ground, materials tarmac / gravel (its bridges: <see cref="BuildBridges"/>).</summary>
        /// <summary>In two steps (<see cref="RibbonMesh.BuildSteps"/>): the old ribbon stays until the new one is made.</summary>
        System.Collections.IEnumerator BuildRibbon(TileKey key, List<RoadPolyline> lines)
        {
            // The markings follow the speed limit: OSM maxspeed on the run, else NVDB's zone where the tile's signs are in already.
            var limits = overlays.TryGetValue(key, out var od) ? od.Signs?.SpeedLimits : null;
            Mesh mesh = null;
            // Car parks and pedestrian squares are written with the ribbon (RibbonMesh.Areas: the car's ground and carved like junction pieces).
            var areas = noAreas ? null : od?.Roads?.Areas;
            // Dense tiles: the car parks and squares that matter from the road, within the budget (RibbonMesh.AreaBudgetPerTile): those
            // touching a street (not only their own service aisle or a driveway) always.
            HashSet<long> aisles = null;
            areas = RibbonMesh.BudgetAreas(areas, key.Bounds, a =>
            {
                if (aisles == null)
                {
                    aisles = new HashSet<long>();
                    foreach (var w in od.Roads.Ways) if (w.Kind == "service" || w.Kind == "track") aisles.Add(w.Id);
                }
                foreach (var p in a.Outer)
                    if (roads.Nearest(p, 15, RoadLayer.Ground, out var h) && h.Distance <= h.Half + 2 && !aisles.Contains(h.Id)) return true;
                return false;
            }, out int areasDropped);
            var lineAreas = od?.Roads != null && !noPaths ? RibbonMesh.LineAreasOf(od.Roads) : null;   // paths and railway beds, each tile its own part
            double lineMetres = lineAreas != null ? RibbonMesh.LineMetresIn(lineAreas, key.Bounds) : 0;
            if (lineMetres > RibbonMesh.MaxLineMetresPerTile) { lineAreas.RemoveAll(l => !l.Trains); if (lineAreas.Count == 0) lineAreas = null; }   // a city centre: left out (RibbonMesh.MaxLineMetresPerTile), but for the tracks of the trains
            var steps = RibbonMesh.BuildSteps(lines, key.Origin, key.Bounds, limits != null ? p => SignPlacement.KmhAt(limits, new Utm33(p.x, p.y)) : (Func<double2, int>)null, m => mesh = m,
                areas, roadGround != null ? (Func<Utm33, float>)roadGround.HeightOrNaN : null, lineAreas);
            // Stop and give-way lines from NVDB's signs where they are in already (204 Stopp, 202 Vikeplikt up a side road).
            var control = ArmControl(od?.Signs);
            for (;;)
            {
                RibbonMesh.NodeControl = control;
                bool more;
                try { more = steps.MoveNext(); } finally { RibbonMesh.NodeControl = null; }
                if (!more) break;
                yield return null;
            }
            if (world == null || !world.Tiles.ContainsKey(key)) { if (mesh != null) Destroy(mesh); yield break; }
            long tp = FrameProbe.Start();
            // Its junction polygons are the car's ground and are carved (their kerbs): again now if the tile's carve is out already.
            roads.SetJunctionSurfaces(key, RibbonMesh.LastJunctionSurfaces);
            if (lineAreas != null && lineAreas.Count > 0 || areas != null && areas.Count > 0) verges?.Invalidate(key.Bounds);   // no plants on a cycle path or a car park
            if (RibbonMesh.LastJunctionSurfaces.Exists(j => !j.Road) && roadsShown.Contains(key))
            {
                var kb = key.Bounds;
                world.QueueRecarveWithin(new Bounds25833(kb.MinE - 20, kb.MinN - 20, kb.MaxE + 20, kb.MaxN + 20));
            }
            FrameProbe.Stop(".rb.junctions", tp);
            if (areas != null && areas.Count > 0 || lineAreas != null && lineAreas.Count > 0)
                RallyLog.Info($"overlay: {key} areas: {RibbonMesh.LastAreas} car parks and squares drawn, {RibbonMesh.LastAreasSkipped} left out (too big or reaching past the tile's roads), {areasDropped} over the dense-tile budget; {RibbonMesh.LastLineParts} path / railway-bed polygons from {lineAreas?.Count ?? 0} lines ({lineMetres / 1000:0.0} km{(lineAreas == null && lineMetres > 0 ? ", too many: left out" : "")}); "
                    + FormattableString.Invariant($"areas {RibbonMesh.LastAreaMs:0} ms (longest {RibbonMesh.LastAreaMaxMs:0.0}), paths and beds {RibbonMesh.LastLineMs:0} ms (longest {RibbonMesh.LastLineMaxMs:0.0}); stations {RibbonMesh.LastStationsKept} of {RibbonMesh.LastStations}, vertices runs {RibbonMesh.LastRunVerts} junctions {RibbonMesh.LastJunctionVerts} merged {RibbonMesh.LastUnionVerts}; vertices {RibbonMesh.LastAreaVerts} + {RibbonMesh.LastLineVerts}"));
            // The rails and the kerbs before the swap, in steps: the old ribbon stays until everything of the new one is made.
            Mesh kerbs = null; var rails = new List<Mesh>();
            if (mesh != null)
            {
                yield return null;
                tp = FrameProbe.Start();
                for (var rs = RailSteps(key, od?.Roads?.Rails, rails); rs.MoveNext();)
                {
                    FrameProbe.Stop(".rb.rails", tp);
                    yield return null;
                    if (world == null || !world.Tiles.ContainsKey(key)) { Destroy(mesh); foreach (var m in rails) Destroy(m); yield break; }
                    tp = FrameProbe.Start();
                }
                FrameProbe.Stop(".rb.rails", tp);
                for (var ks = KerbMesh.BuildSteps(lines, key.Origin, key.Bounds, (p, way) => KerbMesh.OpenAt(roads, roads, p, way), (m, metres) => { kerbs = m; KerbsMade(key, m, metres); }); ;)
                {
                    tp = FrameProbe.Start();
                    bool more = ks.MoveNext();
                    FrameProbe.Stop(".rb.kerbs", tp);
                    if (!more) break;
                    yield return null;
                    if (world != null && world.Tiles.ContainsKey(key)) continue;
                    foreach (var m in new[] { mesh, kerbs }) if (m != null) Destroy(m);
                    foreach (var m in rails) Destroy(m);
                    yield break;
                }
            }
            DropRibbon(key, true);
            if (mesh == null) yield break;
            var go = new GameObject("Ribbon " + key);
            go.transform.SetParent(world.Root, false);
            go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { TarmacMaterial, GravelMaterial };
            ribbons[key] = go;
            foreach (var m in rails) AddToRibbon(go, "Tracks", m, RailMaterial);
            AddToRibbon(go, "Kerbs", kerbs);
            tp = FrameProbe.Start();
            SetRoadside(key, go, lines, limits != null ? p => SignPlacement.KmhAt(limits, new Utm33(p.x, p.y)) : (Func<double2, int>)null);   // GameController.RoadsideWinter.cs: snow poles and banks
            FrameProbe.Stop(".rb.roadside", tp);
            go.SetActive(roadsCarved.Contains(key));   // a regraded tile stays shown; a new one waits for ShowRoads
            trains?.Changed();   // GameController.Trains.cs: the tracks' heights again
        }

        /// <summary>A far tile's roads on phones: strips (<see cref="FarRoadMesh"/>) in the ribbon's place.</summary>
        System.Collections.IEnumerator BuildFarRoads(TileKey key, List<RoadPolyline> lines)
        {
            Mesh mesh = null;
            for (var steps = FarRoadMesh.BuildSteps(lines, key.Origin, key.Bounds, m => mesh = m); steps.MoveNext();) yield return null;
            if (world == null || !world.Tiles.ContainsKey(key)) { if (mesh != null) Destroy(mesh); yield break; }
            DropRibbon(key);
            if (mesh == null) yield break;
            var go = new GameObject("Ribbon " + key);
            go.transform.SetParent(world.Root, false);
            go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = new[] { TarmacMaterial, GravelMaterial };
            ribbons[key] = go;
            go.SetActive(roadsCarved.Contains(key));
            trains?.Changed();
            RallyLog.Info($"overlay: {key} roads as strips, {mesh.vertexCount} vertices");
        }

        /// <summary>The tile's tracks (RailMesh: rails in the streets, on their beds, across level crossings, on the trains' bridges), a kilometre or so of them a frame.</summary>
        System.Collections.IEnumerator RailSteps(TileKey key, List<RoadWay> rails, List<Mesh> into)
        {
            if (rails == null || rails.Count == 0 || roads == null) yield break;
            const double PerStep = 1200; var step = new List<RoadWay>(); double inStep = 0, all = 0; float metres = 0; bool first = true; int vertices = 0;
            foreach (var w in rails) if (RailMesh.Drawn(w)) all += RailMesh.MetresIn(w, key.Bounds);
            for (int i = 0; i <= rails.Count; i++)
            {
                if (i < rails.Count) { double m = RailMesh.MetresIn(rails[i], key.Bounds); if (m > 0) { step.Add(rails[i]); inStep += m; } if (inStep < PerStep && i + 1 < rails.Count) continue; if (i + 1 < rails.Count) { Make(); yield return null; } }
                else Make();
            }
            RallyLog.Info(FormattableString.Invariant($"overlay: {key} tracks: {metres:0} m ({rails.Count} track ways), {vertices} vertices"));

            void Make()
            {
                if (step.Count == 0 && !first) return;
                if (step.Count == 0) step.Add(rails[0]);   // (a tunnel's mouth may stand where none of its track is drawn)
                var mesh = RailMesh.Build(step, key.Origin, key.Bounds, (double2 p, out bool street) => RailMesh.SurfaceY(roads, p, out street), out float done,
                    p => world.BaseHeightAt(new Utm33(p.x, p.y)), p => !roads.Nearest(new Utm33(p.x, p.y), 16, RoadLayer.Ground, out var q) || q.Distance > q.Half + 2.5, all, first, RailCurve.Of(rails));
                if (mesh != null) { into.Add(mesh); vertices += mesh.vertexCount; }
                metres += done; first = false; step.Clear(); inStep = 0;
            }
        }

        /// <summary>The tile's kerbs along town streets are made (KerbMesh, owner 2026-12-17).</summary>
        static void KerbsMade(TileKey key, Mesh mesh, float metres)
        {
            if (mesh == null) return;
            RallyLog.Info(FormattableString.Invariant($"overlay: {key} kerbs: {metres:0} m of town street, {mesh.vertexCount} vertices"));
        }

        /// <summary>
        /// The kerbs' own: vertex colour in the game's lamp light (Rally/Boats). In Unity's particle material the headlights fall off with the square of the distance: a kerb a few metres ahead was a white bar across the
        /// picture, many times brighter than the road beside it (28 Dec 2026).
        /// </summary>
        Material KerbMaterial { get { if (kerbMaterial == null) { var m = Resources.Load<Material>("Boats/Boats"); if (m != null && m.shader.isSupported) kerbMaterial = new Material(m) { name = "Kerbs" }; } return kerbMaterial; } }
        Material kerbMaterial;

        /// <summary>A mesh in the house material as a child of the tile's ribbon: shown, hidden and dropped with it.</summary>
        void AddToRibbon(GameObject ribbon, string name, Mesh mesh, Material second = null)
        {
            if (mesh == null) return;
            if (!Application.isEditor) mesh.UploadMeshData(true);   // only drawn: no copy kept in the heap
            var go = new GameObject(name);
            go.transform.SetParent(ribbon.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = second == null && KerbMaterial != null ? KerbMaterial : world.Style != null ? world.Style.BuildingMaterial : null;
            if (second != null) mr.sharedMaterials = new[] { mr.sharedMaterial, second };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = true;
        }

        Material railMaterial;
        /// <summary>The rails' own (Rally/Rail): over the road at any distance.</summary>
        Material RailMaterial { get { if (railMaterial == null) { var sh = Resources.Load<Shader>("Rail/Rail"); if (sh != null) railMaterial = new Material(sh) { name = "Rail" }; } return railMaterial; } }

        /// <summary>A side arm's control from the stop (204) and give-way (202) plates standing up it (2–40 m from the node, within 12 m of its
        /// line); null when no plate says.</summary>
        static Func<long, JunctionArm, JunctionControl> ArmControl(SignSet signs)
        {
            if (signs == null) return null;
            var plates = new List<(double2 p, bool stop)>();
            foreach (var pl in signs.Plates)
                if (pl.Number == "204" || pl.Number == "202") plates.Add((new double2(pl.Position.E, pl.Position.N), pl.Number == "204"));
            if (plates.Count == 0) return null;
            return (key, arm) =>
            {
                var ctl = JunctionControl.Auto;
                foreach (var (p, stop) in plates)
                {
                    var v = p - arm.At;
                    double along = math.dot(v, arm.Dir), side = math.abs(v.x * arm.Dir.y - v.y * arm.Dir.x);
                    if (along < 2 || along > 40 || side > 12) continue;
                    if (stop) return JunctionControl.Stop;
                    ctl = JunctionControl.GiveWay;
                }
                return ctl;
            };
        }

        /// <summary>The tile's ribbon object and its mesh: a Mesh made in code outlives its GameObject until destroyed itself (no
        /// UnloadUnusedAssets runs in the game), and every regrade and unloaded tile leaked a town tile's megabytes (WebGL OOM, 2026-11-23).</summary>
        /// <param name="keepSurfaces">its junction polygons are the new ribbon's already</param>
        void DropRibbon(TileKey key, bool keepSurfaces = false)
        {
            roadside?.RemoveTile(key);   // its poles and banks are children of the ribbon
            if (!keepSurfaces) roads?.SetJunctionSurfaces(key, null);
            if (!ribbons.TryGetValue(key, out var go)) return;
            if (go != null) foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true)) Destroy(mf.sharedMesh);   // the ribbon and its tram rails
            Destroy(go);
            ribbons.Remove(key);
        }

        /// <summary>The ground a bridge's pier reaches: the natural one, by a train's track down to its bed (the cutting for it is deeper than the coarse ground knows).</summary>
        float PierGround(Utm33 p)
        {
            float g = world.BaseHeightAt(p), bed = RailTracks.BedTop(new double2(p.E, p.N), 14, out byte kind);
            return !float.IsNaN(bed) && kind == RailLines.Ground ? math.min(g, bed - 1f) : g;
        }

        /// <summary>Deck, rails and piers of the tile's bridge spans: house material (vertex colours, shadows), rails and piers solid on layer Buildings.</summary>
        void BuildBridges(TileKey key, List<RoadPolyline> lines)
        {
            DropBridge(key);
            bridgeShapes?.SetDeck(key, lines);   // GameController.BridgeShapes.cs: the large bridges' structures stand on these decks
            var draw = BridgeMesh.Build(lines, key.Origin, PierGround, out var solid, key.Bounds);
            if (draw == null) return;
            if (!Application.isEditor) draw.UploadMeshData(true);   // only drawn (the solids are their own mesh): no copy kept in the heap
            var go = new GameObject("Bridges " + key) { layer = RallyLayers.Buildings, isStatic = true };
            go.transform.SetParent(world.Root, false);
            go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            if (solid != null) go.AddComponent<MeshCollider>().sharedMesh = solid;   // before the filter: beside one it would first cook the drawn mesh
            go.AddComponent<MeshFilter>().sharedMesh = draw;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = world.Style != null ? world.Style.BuildingMaterial : null;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true;
            bridgeObjects[key] = (go, draw, solid);
            go.SetActive(roadsCarved.Contains(key));
            var spans = new System.Text.StringBuilder();
            int count = 0;
            foreach (var line in lines)
                foreach (var sp in BridgeMesh.Spans(line.Samples))
                {
                    var mid = line.Samples[(sp.I0 + sp.I1) / 2].P;
                    var ll = Proj.ToLatLon(new Utm33(mid.x, mid.y));
                    if (count++ < 12) spans.Append(FormattableString.Invariant($" way {line.Id} {line.Samples[sp.I1].S - line.Samples[sp.I0].S:0} m at {ll.Lat:0.00000},{ll.Lon:0.00000};"));
                }
            RallyLog.Info($"overlay: {key} bridges: {count} spans{spans}");
        }

        /// <summary>Tubes, portals, lamps and avalanche galleries of the tile's runs (TunnelMesh, Rally/Tunnel shader); walls and portal faces solid on layer Buildings.</summary>
        void ShowTunnels(TileKey key, List<RoadPolyline> lines, Mesh draw, Mesh solid)
        {
            DropTunnels(key);
            if (draw == null) return;
            if (!Application.isEditor) draw.UploadMeshData(true);
            var go = new GameObject("Tunnels " + key) { layer = RallyLayers.Buildings, isStatic = true };
            go.transform.SetParent(world.Root, false);
            go.transform.position = FloatingOrigin.ToWorld(key.Origin, 0);
            if (solid != null) go.AddComponent<MeshCollider>().sharedMesh = solid;   // before the filter: beside one it would first cook the drawn mesh
            go.AddComponent<MeshFilter>().sharedMesh = draw;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = draw.subMeshCount > 1 ? new[] { TubeMaterial(), TunnelMaterial() } : new[] { TubeMaterial() };   // tubes, galleries
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; mr.receiveShadows = true;
            tunnelObjects[key] = (go, draw, solid);
            go.SetActive(roadsCarved.Contains(key));
            if (go.activeSelf) world.TubesChanged();
            int portals = 0, tube = 0, gallery = 0;
            foreach (var line in lines)
                for (int i = 0; i < line.Samples.Count; i++)
                {
                    var q = line.Samples[i];
                    if (q.Portal && q.Tunnel && RibbonMesh.Owns(key.Bounds, q.P)) portals++;
                    if (i + 1 < line.Samples.Count && RibbonMesh.Owns(key.Bounds, (q.P + line.Samples[i + 1].P) * 0.5))
                    {
                        if (q.Tunnel && line.Samples[i + 1].Tunnel) tube++;
                        else if (q.Gallery && line.Samples[i + 1].Gallery) gallery++;
                    }
                }
            RallyLog.Info($"overlay: {key} tunnels: {tube * 5} m of tube, {portals} portals, {gallery * 5} m of avalanche gallery");
        }

        /// <summary>Rally/Tunnel: vertex-coloured, lit like the world outside and by the lamps inside (tunnels, the finish gate).</summary>
        Material TunnelMaterial()
        {
            if (tunnelMaterial == null)
            {
                var shader = Resources.Load<Shader>("Tunnel/Tunnel");
                tunnelMaterial = shader != null ? new Material(shader) { name = "Tunnel" } : world.Style?.BuildingMaterial;
            }
            return tunnelMaterial;
        }

        /// <summary>Rally/Tunnel for the tubes and portals: hidden above the natural ground while the camera is outside every tube (_GroundClip).</summary>
        Material TubeMaterial()
        {
            if (tubeMaterial == null)
            {
                tubeMaterial = new Material(TunnelMaterial()) { name = "Tunnel tubes" };
                tubeMaterial.SetFloat("_GroundClip", 1f);
            }
            return tubeMaterial;
        }
        Material tubeMaterial;

        void DropBridges(TileKey key)
        {
            DropMedians(key);
            DropTunnels(key);
            DropBridge(key);
        }

        void DropTunnels(TileKey key)
        {
            if (!tunnelObjects.TryGetValue(key, out var tn)) return;
            Destroy(tn.go); Destroy(tn.draw); if (tn.solid != null) Destroy(tn.solid);
            tunnelObjects.Remove(key);
            world?.TubesChanged();
        }

        void DropBridge(TileKey key)
        {
            bridgeShapes?.SetDeck(key, null);
            if (!bridgeObjects.TryGetValue(key, out var b)) return;
            Destroy(b.go); Destroy(b.draw); if (b.solid != null) Destroy(b.solid);
            bridgeObjects.Remove(key);
        }

        void OnTileDisposing(TerrainTile tile)
        {
            DropRibbon(tile.Key);
            DropBridges(tile.Key);
            if (tile.Key.Kind == TileKind.Coarse)
            {
                roads.RemoveTile(tile.Key); signs?.RemoveTile(tile.Key); lights?.RemoveTile(tile.Key); trafficSignals?.RemoveTile(tile.Key); overlays.Remove(tile.Key);
                WorksTileGone(tile.Key);   // GameController.Roadworks.cs
                crossings?.RemoveTile(tile.Key);   // GameController.Trains.cs
                roadsShown.Remove(tile.Key); roadsInSince.Remove(tile.Key); roadsCarved.Remove(tile.Key);
                ShowRoads();   // a tile that waited for this tile's roads need not any more
            }
        }

        #endregion

        #region Route

        /// <summary>
        /// The stage from the link: an OSRM route (or the fake router's straight line for "demo", whose A* has no
        /// port), the endless random walk from the seed, or the road network itself for free drive.
        /// </summary>
        async Task CreateRoute()
        {
            int gen = loadGeneration;
            await LoadWildlifeAreas();   // the official wildlife areas before any sector is planned (GameController.Wildlife.cs)
            switch (link.Kind)
            {
                case ShareLinks.Kind.Osrm:
                case ShareLinks.Kind.Demo:
                {
                    status = "ROUTING";
                    List<LatLon> line;
                    try { line = await StageLine(); }
                    catch (RouteException e) when (e.NoWay)
                    {
                        // No way between the points (both on roads the route service does not know: private and forest roads), and trying again gives the same: the player stood
                        // before START ENGINE for good (owner's phone, 26 Dec 2026, Fjerdingby). The game's own roads are there: free drive from the start.
                        if (gen != loadGeneration) return;
                        RallyLog.Info($"route: {e.Message} Free drive from the start instead");
                        Say("NO ROUTE BETWEEN THESE POINTS — FREE DRIVE FROM THE START", 8f);
                        link = ShareLinks.Parse(ShareLinks.Drive(link.A)).Value;
                        goto default;
                    }
                    if (gen != loadGeneration) return;
                    stagePoints.Clear();
                    foreach (var c in line) stagePoints.Add(Proj.ToUtm(c));
                    BuildStage(link.Kind == ShareLinks.Kind.Osrm ? "OSRM stage" : "Demo stage", "osrm");
                    AddSectorPlans(0, 0f, stage.Length);
                    break;
                }
                case ShareLinks.Kind.Endless:
                {
                    // Start on the road beside the pin (the nearest link, not the nearest junction: junctions of a
                    // rural road can be far apart), so the car spawns on it facing along it.
                    edges = new RoadGraphEdges(roads);
                    if (!edges.StartNear(anchor, EndlessStartRadius, out var first, out firstSample))
                    {
                        RallyLog.Warn($"endless: no drivable road within {EndlessStartRadius:0} m of the start ({roads.SegmentCount} road segments loaded); free drive instead");
                        Say("NO ROAD NEAR HERE FOR A STAGE — FREE DRIVE", 6f);
                        goto default;
                    }
                    walk = new RoadWalk(edges, StageSeed(ref first), first);   // a race: no dead ends (GameController.Opponents.cs)
                    stagePoints.Clear();
                    walk.ExtendSector();          // never false: the first link is already in it
                    AppendSector();
                    RallyLog.Info($"endless: stage starts on way {edges.Link(first)?.Id} {math.length(stagePoints[0].Minus(anchor)):0} m from the pin, first sector {walk.Length / 1000f:0.0} km");
                    BuildStage($"Endless {link.Seed:x}", "endless");
                    sectorEnds.Add(stage.Length);
                    AddSectorPlans(0, 0f, stage.Length);
                    if (walk.ExtendSector()) ExtendStage();
                    break;
                }
                default:
                {
                    // The nearest road a car may use, in its right-hand lane (GameController.StartHere.cs, owner 2026-12-14); none within
                    // 4 km: the pin. Houses, posts and rails on the spot: CarController.Place.
                    var snapped = await SnapFreeStart(gen);
                    if (gen != loadGeneration) return;
                    route = new RoadNetworkRoute(roads, snapped ?? new RoutePose { XZ = float2.zero, Y = world.HeightAt(float2.zero), Yaw = 0f });
                    flow.FreeDrive = true;
                    if (snapped != null) SettleHere();   // a located start: the link holds the road spot from now on
                    break;
                }
            }
        }

        /// <summary>stage.js makeRoute + assignRoadY on the natural ground; pace notes from the line.</summary>
        void BuildStage(string name, string source)
        {
            stage = StageRoute.Make(stagePoints, world, name: name, source: source, roadWidth: StageRoute.DefaultHalf, surface: Surface.Gravel);
            stage.AssignRoadY(naturalGround);
            turns = PaceNotes.FindTurns(stage.Samples);
            route = stage;
            if (car != null) car.Route = stage;   // never SetRoute here: that would put the car back on the start line
        }

        /// <summary>The line is prefetched at least this far ahead of the car; further when the start buffer or the lead asks for more (up to <see cref="MaxBuffer"/>).</summary>
        const float StagePrefetch = 2500f;
        float prefetchAt = float.NegativeInfinity;

        /// <summary>
        /// Every stage line (OSRM, demo, endless): the line from the car to <see cref="StagePrefetch"/> ahead (more when the start
        /// buffer or the minimum lead is longer) into the scheduler's prefetch path, renewed every 200 m — the coarse tiles under it
        /// and their neighbours load by distance along the route, ahead of the ring farther out, so a road that turns away from the
        /// straight-ahead lead point is ready too.
        /// </summary>
        void PrefetchStage(float carS)
        {
            if (stage == null || math.abs(carS - prefetchAt) < 200f) return;
            prefetchAt = carS;
            prefetchPath.Clear();
            float ahead = estimated ? math.clamp((float)math.max(estimate.Buffer, estimate.MinLead) + LeadMargin, StagePrefetch, MaxBuffer) : StagePrefetch;
            if (nearDetail) ahead = math.min(ahead, NearAhead(UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong()));   // GameController.PhoneBudget.cs
            for (float s = carS; s <= math.min(stage.Length, carS + ahead); s += 40f) prefetchPath.Add(FloatingOrigin.ToUtm(stage.SampleAtDistance(s).XZ));
            world.Scheduler.SetPrefetchPath(prefetchPath);
        }

        /// <summary>The walk's newest sector: its links' graded points onto the stage line (the prefetch path follows from the car: PrefetchStage).</summary>
        void AppendSector()
        {
            prefetchPath.Clear();
            edges.AppendPoints(walk.LastSector, stagePoints, firstSample, prefetchPath);   // every 40 m is plenty for 256 m tiles
            prefetchAt = float.NegativeInfinity;   // the line is longer now: PrefetchStage renews the path on the next frame
        }

        /// <summary>Endless mode: one more sector on the line (the car keeps its place: the old samples are a prefix of the new ones).</summary>
        void ExtendStage()
        {
            float before = stage.Length;
            AppendSector();
            BuildStage(stage.Name, stage.Source);
            sectorEnds.Add(stage.Length);
            AddSectorPlans(sectorEnds.Count - 1, before, stage.Length);
        }

        void AddSectorPlans(int sector, float s0, float s1)
        {
            if (actors == null) actors = new ActorManager(RoadAt);
            PlanSector(link.Seed, sector, s0, s1, route.SampleAtDistance, actors.AddPlans, null);
            AddDebugAnimals(sector, s0, s1);     // GameController.Wildlife.cs: &moose / &muskox / &reindeer / &bear / &wolf
        }

        /// <summary>
        /// The animals of one sector of road, a stage's or a free-drive sector's (GameController.FreeDrive.cs): <paramref name="at"/>
        /// is the road <c>s</c> metres along it, <paramref name="add"/> takes the plans; <paramref name="wanted"/> (free drive) says
        /// whether the sector is still planned when the moose stretches come back.
        /// </summary>
        void PlanSector(ulong seed, int sector, float s0, float s1, Func<float, RoutePose> at, Action<List<SpawnPlan>> add, Func<bool> wanted)
        {
            // Muskox: only in the Dovrefjell range, from the route alone (no data needed).
            var herds = SpawnRules.PlanMuskox(seed, sector, s0, s1, s => InMuskoxArea(at(s)), ActorDensity);
            if (herds.Count > 0) { add(herds); RallyLog.Info($"actors: {herds.Count} muskox planned in sector {sector} (Dovrefjell)"); }
            PlanWildlife(seed, sector, s0, s1, at, add);   // GameController.Wildlife.cs: reindeer, bears, wolves in their areas
            if (surfaceSource == null) return;   // no wildlife stretches without NVDB: no moose
            PlanWithWildlife(actors, seed, sector, s0, s1, at, add, wanted);
        }

        static bool InMuskoxArea(RoutePose p)
        {
            var u = FloatingOrigin.ToUtm(p.XZ);
            return SpawnRules.InMuskoxArea(u.E, u.N);
        }

        /// <summary>Metres from the route within which a wildlife danger stretch (NVDB 291) counts as the road's own.</summary>
        const float WildlifeReach = 40f;

        /// <summary>
        /// A sector's moose: only on the wildlife danger stretches along it (NVDB 291 Viltfare, from the bundle or NVDB, any
        /// species), at random gaps (SpawnRules.Plan). Planned when the stretches are in, which is well before the car gets
        /// there (moose appear 350 m ahead); without them (offline, NVDB down) or without a stretch the sector has none.
        /// </summary>
        async void PlanWithWildlife(ActorManager owner, ulong seed, int sector, float s0, float s1, Func<float, RoutePose> at, Action<List<SpawnPlan>> add, Func<bool> wanted)
        {
            Func<float, bool> inZone = null;
            try
            {
                double minE = double.MaxValue, minN = double.MaxValue, maxE = double.MinValue, maxN = double.MinValue;
                var samples = new List<(float s, Utm33 p)>();
                for (float s = s0; s <= s1; s += SpawnRules.SampleStep)
                {
                    var p = FloatingOrigin.ToUtm(at(s).XZ);
                    samples.Add((s, p));
                    minE = math.min(minE, p.E); maxE = math.max(maxE, p.E); minN = math.min(minN, p.N); maxN = math.max(maxN, p.N);
                }
                if (samples.Count > 0)
                {
                    var b = new Bounds25833(minE - WildlifeReach, minN - WildlifeReach, maxE + WildlifeReach, maxN + WildlifeReach);
                    using var cts = new CancellationTokenSource(NvdbSource.TimeoutMs);
                    var stretches = await surfaceSource.FetchWildlife(b, cts.Token);
                    if (stretches.Count > 0) inZone = WildlifeAlong(samples, stretches);
                }
            }
            catch (Exception e) { RallyLog.Info($"actors: wildlife stretches unavailable ({e.Message}); no moose in sector {sector}"); }
            if (owner != actors || inZone == null) return;   // a new stage or a restart since (its own plans are in), or no stretch
            if (wanted != null && !wanted()) return;         // free drive: the sector was given up meanwhile
            var plans = SpawnRules.Plan(seed, sector, s0, s1, inZone, ActorDensity);
            RallyLog.Info($"actors: {plans.Count} moose planned in sector {sector}");
            add(plans);
        }

        /// <summary>Route s → true where a wildlife stretch (any species) lies within <see cref="WildlifeReach"/> of the route (samples every 25 m).</summary>
        static Func<float, bool> WildlifeAlong(List<(float s, Utm33 p)> samples, List<NvdbSource.WildlifeStretch> stretches)
        {
            var zone = new bool[samples.Count];
            int hits = 0;
            for (int i = 0; i < samples.Count; i++)
            {
                var p = samples[i].p;
                foreach (var w in stretches)
                {
                    for (int k = 0; k + 1 < w.Points.Count && !zone[i]; k++)
                        zone[i] = DistanceToSegment(p, w.Points[k], w.Points[k + 1]) < WildlifeReach;
                    if (zone[i]) { hits++; break; }
                }
            }
            if (hits == 0) return null;
            float s0 = samples[0].s;
            RallyLog.Info($"actors: {hits * SpawnRules.SampleStep / 1000f:0.0} km of wildlife danger stretches along the sector");
            return s => { int i = (int)math.round((s - s0) / SpawnRules.SampleStep); return i >= 0 && i < zone.Length && zone[i]; };
        }

        static double DistanceToSegment(Utm33 p, Utm33 a, Utm33 b)
        {
            double dx = b.E - a.E, dy = b.N - a.N, len2 = dx * dx + dy * dy;
            double t = len2 > 0 ? math.clamp(((p.E - a.E) * dx + (p.N - a.N) * dy) / len2, 0, 1) : 0;
            double ex = a.E + t * dx - p.E, ey = a.N + t * dy - p.N;
            return math.sqrt(ex * ex + ey * ey);
        }

        /// <summary>ActorManager's view of the route: a point s metres along it with the road's heading and half width.</summary>
        RoadPoint RoadAt(float s)
        {
            var p = route.SampleAtDistance(s);
            return new RoadPoint(p.XZ, p.Yaw, route.RoadWidth);
        }

        #endregion

        #region Car and systems

        /// <summary>The car prefab on the start line, driving on the world's ground, colliding with the world's layers.</summary>
        void SpawnCar()
        {
            car = Instantiate(PrefabOf(carIndex)).GetComponent<CarController>();
            if (car == null) throw new Exception("CarPrefab has no CarController");
            audio = car.GetComponent<CarAudio>();
            kindName = Garage.Info(car.Kind).Id;
            int carLayer = LayerMask.NameToLayer("Car");
            if (carLayer >= 0) car.gameObject.layer = carLayer;
            car.SolidLayers = RallyLayers.SolidMask;
            car.TreeLayers = 1 << RallyLayers.Trees;
            car.ActorLayers = 1 << RallyLayers.Actors;
            car.Ground = world;
            car.Frozen = true;
            car.AutoShift = autoShift;
            car.JumpOn = jumpOn;
            car.GripMode = (SlideMode)sliding;
            car.Tyres = tyres;
            car.Winter = winter;
            car.GearboxChanged += auto => { autoShift = auto; Hud?.SetGearbox(auto); Say("GEARBOX: MANUAL — Q/E to shift, G for automatic", 3f); };
            GuideCar();   // GameController.Learner.cs
            car.GritAt = GritAt;   // GameController.RoadGrit.cs
            car.EdgeAt = RoadEdgeAt;   // the dust and snow of a wheel on the road's side (GameController.Learner.cs)
            car.SetRoute(route);
            car.MayStand = world.CarMayDrive;
            car.LevelAt = xz => StartSnap.Level(roads, FloatingOrigin.ToUtm(xz));   // a street over a tube: the street (GameController.StartHere.cs)   // Place: a car started on a car road is never moved off one (GameController.StartHere.cs)
            tunnelShade = new TunnelShade(car.gameObject);
            FitCarLamps();   // GameController.CarLamps.cs
        }

        // One steering wheel for every car the player picks; what it learnt is kept in localStorage (shared with the JS game).
        readonly WheelInput wheel = new WheelInput(BrowserDom.LocalGet, BrowserDom.LocalSet);
        string wheelPrompt = "";
        float wheelPromptAt;

        /// <summary>The wheel's requests while it learns the pedals go to the status line, repeated while they stand.</summary>
        void ShowWheelPrompt()
        {
            if (car == null) return;
            string p = car.WheelPrompt;
            if (p.Length > 0 && (p != wheelPrompt || Time.time - wheelPromptAt > 3f)) { Say(p, 3.5f); wheelPromptAt = Time.time; }
            wheelPrompt = p;
        }

        void WireCamera()
        {
            if (car != null) car.Wheel = wheel;
            if (Rig == null) return;
            Rig.Target = car.transform;
            Rig.GroundHeight = world.HeightAt;
            Rig.Tunnel = world.TunnelAt;
            Rig.ClearView = world.ClearView;
            Rig.Level = y => { float was = world.ReferenceY; world.ReferenceY = y; return was; };
            if (Hud != null) Rig.OverUi = Hud.IsOverUi;
            Rig.SeatEye = (Vector3)car.Spec.Eye;
            // Behind a tall car (the Ford Ranger, 2.06 m) the chase camera at 2.4 m looked along its roof and saw no road
            // for ~40 m: the camera rides at least 1 m over the car's roof, so the road arrow 15 m ahead shows.
            if (baseChaseUp < 0f) baseChaseUp = Rig.ChaseUp;
            Rig.ChaseUp = math.max(baseChaseUp, CarHeight() + 1f);
        }

        void WireSystems()
        {
            WireCamera();
            if (Sky != null && Sky.Sun != null) RenderSettings.sun = Sky.Sun;
            if (Ghosts != null) { Ghosts.ToWorld = WireToWorld; Ghosts.Placed = FriendCarLamps; }   // GameController.CarLamps.cs
            if (actors == null) actors = new ActorManager(RoadAt);
            actors.Spawned += OnActorSpawned;
            actors.Retired += OnActorRetired;
            actors.Hit += OnActorHit;
            actors.NearMiss += _ => flow.OnNearMiss();
            actors.Bump += OnCarcassBump;        // GameController.Wildlife.cs: driving into a dead animal
            flow.PhaseChanged += OnPhase;
            // Rebase order: TileWorld (subscribed in its constructor) and CarController (OnEnable) already run before this.
            FloatingOrigin.Rebased += OnRebased;
        }

        void OnPhase(Phase p)
        {
            car.Frozen = p != Phase.Racing;
            OnPhaseAssist(p);
            if (p == Phase.Countdown) autoQuality.NewStage();   // GameController.Quality.cs
            if (p == Phase.Countdown) lastViewRule.Reset();   // GameController.LastView.cs
            if (p == Phase.Finished) KeepLastView("finish");
            if (p == Phase.Finished) status = flow.Retired ? "RETIRED" : $"FINISHED {HudController.Clock(flow.TotalTime)}" + (flow.RedLights > 0 ? $" · {flow.RedLights} RED LIGHT{(flow.RedLights > 1 ? "S" : "")} RUN" : "") + (flow.PeopleHit > 0 ? $" · {flow.PeopleHit} {(flow.PeopleHit > 1 ? "PEOPLE" : "PERSON")} HIT" : "")
                    + (flow.OffroadMetres >= 50f ? FormattableString.Invariant($" · {flow.OffroadMetres / 1000f:0.0} KM OFF ROAD{(learner ? "" : $" +{flow.OffroadMetres * GameFlow.OffroadSecondsPerKm / 1000f:0} S")}") : "");
        }

        void OnRebased(double2 delta)
        {
            Rig?.Shift(new Vector3((float)delta.x, 0, (float)delta.y));
            actors?.Shift((float2)delta);
            otherDust?.Clear();
            roadAhead.Clear(); nextBendLook = 0f;   // world positions: read again (GameController.Learner.cs)
            // Ghosts are placed from UTM every frame (WireToWorld), the stage line is UTM, the ribbons sit under world.Root.
        }

        /// <summary>UI / Enter: start the engine on the intro screen (also the first user gesture that unlocks web audio).</summary>
        public void StartEngine()
        {
            if (gpsOn && gpsLoading || gpsOn && world == null) return;   // on its way to where the device is (GameController.Gps.cs)
            if (gpsAsked && !gpsOn)   // &track=gps, once: refused (a friends' room) START loads as usual
            {
                gpsAsked = false;
                if (FollowGps()) return;
                ShowRaceChoice();
            }
            if (pendingQuery != null) { LoadChosenStart(); return; }   // nothing loaded yet: START loads the choice (GameController.StartChoice.cs)
            if (audio != null) audio.Started = true;
            if (flow.Phase == Phase.Loading && !flow.StartWanted) RallyLog.Info("start: START ENGINE while loading, the countdown starts once this stage is ready (no reload)");
            flow.StartEngine();
        }

        /// <summary>Back to the start line with the clock reset (free drive: just the pose).</summary>
        public void Restart()
        {
            if (car == null) return;
            ResetToStart();
            flow.Restart();
        }

        /// <summary>
        /// Right after the finish (every listener has had it: status, top 10, the room's result): free drive on from where the car
        /// stands (owner 2026-12-20). The route's line and pace notes are put aside; R brings them back (<see cref="ResetToStart"/>).
        /// </summary>
        void ContinueFree()
        {
            if (flow.Phase != Phase.Finished || flow.Retired || stage == null) return;
            var s = car.State;
            finishedStage = (stage, route, turns);
            finishedTime = flow.StageTime + flow.PenaltyTime;   // for the race's result table (GameController.Opponents.cs)
            stage = null; turns = null;
            route = new RoadNetworkRoute(roads, new RoutePose { XZ = s.Pos.xz, Y = s.Pos.y, Yaw = s.Yaw });
            car.Route = route;   // not SetRoute: that puts the car down standing still, and it rolls on to its smooth stop (GameController.FinishCard.cs)
            ResetFreeWildlife();
            flow.ContinueFree();
            Say(status + " · FREE DRIVE ON · R RESTARTS THE ROUTE", 10f);
            RallyLog.Info("finish: free drive on from the finish; R restarts the route");
        }

        /// <summary>The car repaired on the start line and the stage's animals planned again (Restart, ToMenu).</summary>
        void ResetToStart()
        {
            if (finishedStage is { } f) { stage = f.stage; route = f.route; turns = f.turns; finishedStage = null; flow.BackToStage(); }   // after ContinueFree: the route again
            car.Repair();
            car.SetRoute(route);
            PlaceAtResume();   // a link's at= is this visit's start line (GameController.Share.cs)
            PlaceInLane();     // a route driven alone: the right-hand lane (GameController.Assist.cs)
            PlaceOnGrid();     // in a room: our grid slot behind that line (GameController.CarContact.cs)
            actors.Clear();
            if (blood != null) blood.Clear();
            if (stage != null) for (int i = 0; i < math.max(1, sectorEnds.Count); i++) AddSectorPlans(i, i == 0 ? 0f : sectorEnds[i - 1], sectorEnds.Count > i ? sectorEnds[i] : stage.Length);
            ResetFreeWildlife();   // GameController.FreeDrive.cs: free drive plans the road around the car afresh
        }

        void OnActorSpawned(CrossingActor a)
        {
            actorViews[a] = AnimalView.Create(a, world.Root, world.HeightAt, RallyLayers.Actors);
            if (flow.FreeDrive && a.Plan.Member == 0 && car != null)   // free drive: where each encounter comes out (GameController.FreeDrive.cs)
                RallyLog.Info(FormattableString.Invariant($"actors: a {a.Spec.Kind.ToString().ToLowerInvariant()} comes out {math.distance(a.Road.Xz, car.State.Pos.xz):0} m from the car ({a.Plan.Move})"));
        }

        void OnActorRetired(CrossingActor a)
        {
            if (actorViews.TryGetValue(a, out var view)) { Destroy(view.gameObject); actorViews.Remove(a); }
        }

        /// <summary>A hit: the clock penalty in the flow, front damage and a speed loss by the animal's mass in the car, blood and sound (GameController.Wildlife.cs).</summary>
        void OnActorHit(ActorHit hit)
        {
            flow.OnHit(hit);
            car.HitAnimal(hit.CarSpeed, hit.Mass, hit.Fatal);   // front damage (never a wreck) and the speed the animal takes off
            Say($"HIT {hit.Kind.ToString().ToUpperInvariant()}" + (flow.FreeDrive || learner ? "" : $"  +{hit.PenaltySeconds:0}s"), 3f);   // free drive has no clock, learner mode no penalties
            OnAnimalStruck(hit);
        }

        void Say(string text, float seconds) { transient = text; transientUntil = Time.time + seconds; }

        /// <summary>The clock of every traffic light (s): the host's in a friends room, so all see the same phase; else the game's own.</summary>
        double SignalClock() => session == null || session.Closed ? Time.timeAsDouble : RoomSeconds(session.IsHost, session.Clock, PeerBridge.NowMs);

        /// <summary>The host's clock (s) as this player reads it at <paramref name="nowMs"/> on his own; his own until the first heartbeat is answered. Pure, for tests.</summary>
        public static double RoomSeconds(bool host, in ClockSync clock, double nowMs) => (host || clock.Samples == 0 ? nowMs : clock.ToHost(nowMs)) / 1000;

        /// <summary>
        /// The red-light rule while racing (stage and free drive): the car's step since the last frame against the stop lines of
        /// the plants within 80 m (<see cref="RedLightWatch"/>); a violation adds <see cref="GameFlow.RedLightPenaltySeconds"/>.
        /// </summary>
        void CheckRedLights(float2 carXZ, float speed)
        {
            var u = FloatingOrigin.ToUtm(carXZ);
            var now = new double2(u.E, u.N);
            if (flow.Phase == Phase.Racing && lastCarValid && trafficSignals != null)
            {
                nearPlants.Clear();
                trafficSignals.PlantsNear(now, 80, nearPlants);
                var plant = nearPlants.Count > 0 ? redLights.Check(nearPlants, lastCarUtm, now, speed, trafficSignals.Clock()) : null;
                if (plant != null)
                {
                    flow.OnRedLight();
                    Hud?.FlashRed();
                    Say(learner ? "RAN A RED LIGHT" : $"RAN A RED LIGHT  +{GameFlow.RedLightPenaltySeconds:0}s", 3f);
                    RallyLog.Info($"signals: red light run at plant {plant.Id} ({plant.Use ?? "no use"}) at {speed * 3.6f:0} km/h, {flow.RedLights} this stage");
                }
            }
            lastCarUtm = now; lastCarValid = true;
        }

        /// <summary>
        /// Before the car is placed (loading, behind the start screen) the camera looks over the start pin from above its ground.
        /// It used to stay where the scene put it, 6 m over sea level: under the ground of any start above the sea, where the
        /// terrain seen from below is not drawn, and the verges and ribbons along the roads graded meanwhile hung in the sky over
        /// the start screen (2026-11-22). Before the pin's ground is in it waits high over it (nothing near is drawn yet).
        /// </summary>
        void ParkCamera()
        {
            if (MainCamera == null || Rig != null && Rig.Target != null) return;
            var from = LoadingViewFrom;
            float ground = world.IsLoaded(float2.zero) ? math.max(world.HeightAt(float2.zero), world.IsLoaded(from.xz) ? world.HeightAt(from.xz) : 0f) : float.NaN;
            var (pos, rot) = LoadingView(ground);
            MainCamera.transform.SetPositionAndRotation(pos, rot);
        }

        /// <summary>The loading view: from <see cref="LoadingViewFrom"/> (metres from the pin; its height over the higher ground of the two), down at the pin.</summary>
        public static readonly float3 LoadingViewFrom = new float3(0f, 45f, -110f);

        /// <summary>The camera pose while loading for the ground height at the pin (NaN: not in yet, 3 km up).</summary>
        public static (Vector3 pos, Quaternion rot) LoadingView(float ground)
        {
            float y = float.IsNaN(ground) ? 3000f : ground + LoadingViewFrom.y;
            var pos = new Vector3(LoadingViewFrom.x, y, LoadingViewFrom.z);
            var at = new Vector3(0f, float.IsNaN(ground) ? 0f : ground, 40f);
            return (pos, Quaternion.LookRotation(float.IsNaN(ground) ? Vector3.forward : at - pos, Vector3.up));
        }

        #endregion

        #region Frame

        void Update()
        {
            FrameProbe.EndFrame(Time.unscaledDeltaTime);
            // Before anything asks where things are. The car moved the origin at the end of its own step, after this method: that frame was drawn with the ground looked up 2 km off
            // (no ground by the road, the road ahead on end; one frame every 2,048 m, 2026-12-28).
            if (car != null) FloatingOrigin.MaybeRebase(car.State.Pos);
            TimingsTick();           // GameController.Timings.cs
            if (FrameProbe.Enabled) { for (; probeLogged < FrameProbe.Spikes.Count; probeLogged++) RallyLog.Info("probe: " + FrameProbe.Spikes[probeLogged]); }
            long tUi = FrameProbe.Start();
            ShowWheelPrompt();
            UpdateTerrainMapLink();
            WorkBudget.BeginFrame();
            WorkBudget.Scale(flow.Phase == Phase.Loading || flow.Phase == Phase.Intro || flow.Phase == Phase.Countdown, frames.AvgMs, flow.Phase == Phase.Loading, behind || capOn);
            if (Time.realtimeSinceStartup >= nextCountsLog)
            {
                // Per data type: answers from the cache vs the network (a cached area should show 0 fetched).
                nextCountsLog = Time.realtimeSinceStartup + 10f;
                var counts = (cache as GeoCache)?.CountsIfChanged();
                if (counts != null) RallyLog.Info($"cache: {counts}");
            }
            HandleKeys();
            bool typing = Hud != null && Hud.IsTyping;   // the quick TIME bar's box: the keys are text
            if (car != null) car.KeysOff = typing;
            if (Rig != null) Rig.KeysOff = typing;
            UpdateLastView(Time.deltaTime);   // GameController.LastView.cs: a picture of the drive for the next start screen
            if (car != null) car.Headroom = world != null && world.CameraInTube ? 1.2f : 50f;   // a crash in a tunnel throws no car through its roof (CarTumble)
            if (audio != null) audio.InTunnel = world != null && world.CameraInTube;   // CarAudio: deeper and louder in tunnels (owner 2026-12-19)
            UpdateFireworks();       // GameController.Fireworks.cs: houses, device budget and rumble for the New Year fireworks
            UpdateMiniMap();
            UpdateSightStamps();     // GameController.SightStamps.cs: SIGHTS, a stamp for one within sight
            UpdateEspa();            // GameController.Espa.cs: a bun at Espa Bolleland
            UpdateMapCars();         // GameController.MapCars.cs: the car icons on CHOOSE ROUTE while it is open
            if (flow.Phase == Phase.Intro || flow.Phase == Phase.Loading) { UpdateTimeMenu(); UpdateStartTitle(); }
            UpdateRoomSky();         // GameController.RoomSky.cs: one time and weather for everyone in a room
            UpdateWinter();          // GameController.Settings.cs: the winter road at the car for the scene's date
            UpdateSettingsMenu();
            UpdateGps();             // GameController.Gps.cs: FOLLOW MY GPS, the device's positions
            UpdateTilt();            // GameController.Tilt.cs: STEERING: TILT, the phone's roll into the car's steer
            UpdateWheelForce();      // GameController.WheelForce.cs: the steering wheel's force feedback and recentring
            UpdateAddress();         // GameController.Share.cs: the address bar to the stage and settings, once a second
            ResumeTick();            // GameController.Resume.cs: the drive saved for a reload after the phone dropped the tab
            PhoneRingTick();         // GameController.PhoneBudget.cs
            FarRoadsTick();
            LostRoadsTick();         // GameController.LostRoads.cs: no square stays without its roads
            MemLogTick();            // GameController.MemLog.cs: &memlog, the heap and live objects every 10 s
            HouseCheckTick();
            WebHeap.Tell();
            UpdateTeam();            // GameController.Team.cs: the TEAM button's count, the popup and overlay rows
            frames.Record(Time.unscaledDeltaTime);
            if (bench) Bench();
            UpdateQuality();         // GameController.Quality.cs: QUALITY AUTO
            if (Time.unscaledTime >= nextProgress) { nextProgress = Time.unscaledTime + 0.25f; ShowProgress(); }
            if (Hud != null && Hud.DebugVisible && Time.unscaledTime >= nextDebug) { nextDebug = Time.unscaledTime + 0.25f; UpdateDebug(); }   // GameController.Debug.cs
            fps = math.lerp(fps, 1f / math.max(1e-4f, Time.unscaledDeltaTime), 0.05f);
            FrameProbe.Stop("ui", tUi);
            if (world == null)
            {
                // Nothing loaded yet (GameController.StartChoice.cs): the start screen's line (what START loads, asking where you are) and
                // Enter as START ENGINE; ShowHud waits for a world.
                Hud?.SetStartInfo(Time.time < transientUntil ? transient : status);
                if (pendingQuery != null && Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame && (Hud == null || (!Hud.IsTyping && !Hud.SettingsVisible && !Hud.TimeVisible && !Hud.TeamVisible && !Hud.BirdsVisible))) StartEngine();
                return;
            }
            float dt = Time.deltaTime;
            long tStream = System.Diagnostics.Stopwatch.GetTimestamp();
            ApplyTileResults();
            // The scheduler is fed the car's position and velocity every frame: its led point (LEAD 2800 m) keeps
            // the loaded ring ahead of a fast car, exactly stream.js. Before the car exists the start is the focus.
            float3 carPos = car != null ? (float3)car.transform.position : float3.zero;
            double2 velocity = car != null ? (double2)car.State.Vel : double2.zero;
            // While the far terrain draws past the near clipmap, tiles beyond the clipmap's corners are not seen: the view ring stays there.
            if (MainCamera != null) world.Scheduler.SetHorizon(TileScheduler.HorizonFor(RenderSettings.fog ? RenderSettings.fogDensity : 0f,
                world.Far != null && world.Far.Active ? math.min(MainCamera.farClipPlane, world.Far.NearReach) : MainCamera.farClipPlane));
            long tWorld = FrameProbe.Start();
            world.Update(StreamFocus(carPos), velocity, MainCamera, dt);
            FrameProbe.Stop("world.update", tWorld);
            if (car != null) tunnelShade?.Update(world, carPos);
            UpdateCarLamps(dt);   // GameController.CarLamps.cs: head, tail, brake and reversing lamps of the player's and the opponents' cars
            UpdateRoadworks(MainCamera != null ? (float3)MainCamera.transform.position : carPos, dt);   // GameController.Roadworks.cs
            UpdateTrains(MainCamera != null ? (float3)MainCamera.transform.position : carPos, carPos, dt);   // GameController.Trains.cs: before the signals, which show the crossings' lamps
            UpdateBorder(MainCamera != null ? (float3)MainCamera.transform.position : carPos, dt);   // GameController.Border.cs
            long tSigns = FrameProbe.Start();
            signs?.Update(FloatingOrigin.ToUtm(carPos), carPos);
            long tLights = FrameProbe.Start();
            lights?.Update(FloatingOrigin.ToUtm(carPos), carPos);
            ChristmasDecor.Sync(Sky != null && ChristmasSeason.Amount(OsloTime.ToLocal(Sky.Utc)) > 0f);   // the garden spruces stand in the Christmas season
            Flagpoles.Sync(Sky != null && FlagDays.FlagUp(OsloTime.ToLocal(Sky.Utc), Sky.LatitudeDeg, Sky.LongitudeDeg));   // World/Flagpoles: the flag on flag days, in flag hours
            UpdateRoadside(carPos);   // GameController.RoadsideWinter.cs: snow poles, banks, the road's winter and wet globals
            FrameProbe.Next(".lights", ref tLights);
            trafficSignals?.Update(FloatingOrigin.ToUtm(carPos), carPos);
            FrameProbe.Stop(".tsignals", tLights);
            FrameProbe.Stop("signs.update", tSigns);
            UpdateSpeedCameras(carPos, dt);   // GameController.SpeedCameras.cs
            long tVerges = FrameProbe.Start();
            verges?.Update(FloatingOrigin.ToUtm(MainCamera != null ? (float3)MainCamera.transform.position : carPos));   // what the camera sees
            FrameProbe.Next("verges.update", ref tVerges);
            scenery?.Update(FloatingOrigin.ToUtm(MainCamera != null ? (float3)MainCamera.transform.position : carPos));   // GameController.Scenery.cs
            FrameProbe.Stop("scenery.update", tVerges);
            UpdateSights(MainCamera != null ? (float3)MainCamera.transform.position : carPos, carPos);   // GameController.Sights.cs
            // This frame's streaming work for the rates (tile results, the world's queues, signs, verges): GameController.Streaming.cs.
            rates.Frame(Time.unscaledDeltaTime * 1000.0, MsSince(tStream));
            rates.RoadWork(world.CarveMs - carveMsSeen); carveMsSeen = world.CarveMs;
            DrawBehindPicture();     // GameController.StartChoice.cs
            if (car == null) { long tPre = FrameProbe.Start(); UpdateStreamBeforeCar(); ParkCamera(); ShowHud(RouteQuery.None(float2.zero)); FrameProbe.Stop("precar", tPre); return; }

            if (flow.Phase == Phase.Intro && Keyboard.current != null && Keyboard.current.enterKey.wasPressedThisFrame && (Hud == null || (!Hud.IsTyping && !Hud.SettingsVisible && !Hud.TimeVisible && !Hud.TeamVisible && !Hud.BirdsVisible))) StartEngine();
            ref var s = ref car.State;
            flow.Update(dt * UpdateGovernor(ref s, dt));   // the road ahead loading: a soft top speed, the slower stretch costs no time (GameController.Streaming.cs)
            var q = route.Nearest(s.Pos.xz, 120f);
            float carS = q.S;
            PrefetchStage(carS);
            UpdateStream(carS, FloatingOrigin.ToUtm(s.Pos), s.Yaw);
            UpdateRepair(ref s, dt);
            if (!s.OnRoad && !(capOn && governor.RoadAhead <= 0f)) flow.AddOffroad(s.Speed * dt);   // rolling over road not drawn yet is not off the road   // penalty seconds per km off the road (GameFlow)

            if (!gpsOn) UpdateFreeWildlife(s.Pos, s.Yaw);   // GameController.FreeDrive.cs: the road sectors around a free-driving car (none while it follows the GPS: it stops for no animal)
            LimitAnimals();      // GameController.Wildlife.cs: by the device and QUALITY
            actors.Update(dt, carS, s.Pos.xz, s.Speed, CarSim.CarRadius, s.Vel, CarSim.Forward(s.Yaw));
            UpdateAnimalNames();   // GameController.AnimalNames.cs: a click on an animal shows its name
            UpdatePeople(dt);      // GameController.People.cs: the odd cyclist and pedestrian along the smaller roads
            if (!gpsOn) CheckRedLights(s.Pos.xz, s.Speed);
            CheckEntries(s.Pos);   // GameController.Wildlife.cs: the place's, district's and protected area's name on entry
            bool wading = s.WaterDepth > 0.05f;
            if (wading && (!waded || s.Speed > 2f)) world.Wake?.Add(s.Pos.xz, waded ? 0.3f : 1f);   // a full ring as it drives in
            waded = wading;
            if (car.Wrecked) flow.Retire();
            RecordRun(walk != null && race != null ? playerS : carS, dt);   // GameController.FinishCard.cs: the splits
            if (stage != null && walk == null && flow.Phase == Phase.Racing && carS >= stage.Length - FinishBefore) { flow.Finish(); ContinueFree(); }
            if (walk != null && race != null && stage != null && flow.Phase == Phase.Racing && playerS >= race.FinishAt) { flow.Finish(); ContinueFree(); }   // a race on the endless stage: its length (GameController.Opponents.cs)
            if (walk != null && stage != null) Endless(carS);   // stage null: free drive on after a race's finish
            if (session != null && !session.Closed && !gpsOn) session.SendState(Packet(ref s, carS));
            UpdateFinishStop(dt);   // GameController.FinishCard.cs: the smooth stop and the time card
            UpdateOpponents(dt);   // GameController.Opponents.cs: the RACE field on the stage (MODE, &opp=N)
            UpdateOtherDust(dt);   // GameController.RoadGrit.cs: a frame behind the traffic below
            UpdateOutsideSound(dt);   // GameController.OutsideSound.cs: what passes is heard with the engine off
            UpdateTraffic(dt);   // GameController.Traffic.cs: road traffic round the player (&traffic=low|normal; off by default for now)
            ParkedContacts();   // GameController.ParkedCars.cs: a parked car is as solid as one that drives
            UpdateCarContact();   // GameController.CarContact.cs: friends' cars are solid, contacts push and damage
            if (!gpsOn) UpdateTrainContact();   // GameController.Trains.cs
            if (Rig != null) Rig.Shake = CameraShake(s.Grounded, s.OnRoad, s.SurfaceKind, s.Speed);
            ShowHud(q);
            UpdateAssist(ref s, q, dt);   // GameController.Assist.cs: speed sign, stuck hint
            UpdateMarkers(carS, dt);
            LogLearner();   // GameController.Learner.cs: &learnerlog
            UpdateView();   // GameController.View.cs: a lookout's VIEW
        }

        /// <summary>
        /// The road arrow every frame while the car is on the stage (countdown and racing; never after the finish), and the
        /// finish gate placed again twice a second (a road graded again under it, the drawn road's width arriving, rebases).
        /// </summary>
        void UpdateMarkers(float carS, float dt)
        {
            ref var s = ref car.State;
            float end = stage != null && walk == null ? stage.Length - FinishBefore : float.PositiveInfinity;
            long t0 = FrameProbe.Start(), w0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (arrow == null) arrow = new RoadArrow { Round = RoundWorks };   // round a closed lane (GameController.Roadworks.cs)
            // behind a tall car the chase camera sees the road only further out
            float seen = Rig != null && Rig.CurrentMode == CameraRig.Mode.Chase ? RoadArrow.SeenOver(CarHeight(), Rig.ChaseBack, Rig.ChaseUp) : 0f;
            if (!gpsOn && (flow.Phase == Phase.Countdown || flow.Phase == Phase.Racing)) arrow.Update(route, world, s.Pos, s.Yaw, s.Speed, carS, end, dt, seen);
            else arrow.Hide();
            long tGate = FrameProbe.Start();
            gateTimer -= dt;
            if (gateTimer <= 0f) { gateTimer = 0.5f; PlaceGate(carS); }
            FrameProbe.Stop(".m.gate", tGate);
            FrameProbe.Stop("markers", t0);
            double ms = (System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            markersMs += ms; markersFrames++; markersMax = math.max(markersMax, (float)ms);
        }

        double markersMs; int markersFrames; float markersMax;   // the arrow and gate's own cost (DebugMarkers, the bench)

        float carHeight = -1f, baseChaseUp = -1f;
        CarController heightOf;

        /// <summary>The car's height over its pivot (its body's renderers), measured once per car.</summary>
        float CarHeight()
        {
            if (heightOf == car && carHeight >= 0f) return carHeight;
            heightOf = car; carHeight = 1.4f;
            bool any = false; var b = new Bounds();
            foreach (var r in car.GetComponentsInChildren<MeshRenderer>()) { if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true; }
            foreach (var r in car.GetComponentsInChildren<SkinnedMeshRenderer>()) { if (!any) b = r.bounds; else b.Encapsulate(r.bounds); any = true; }
            if (any) carHeight = b.max.y - car.transform.position.y;
            return carHeight;
        }

        /// <summary>Where the gate stands: the finish line of a stage; on an endless stage the end of the sector the car is in; none in free drive.</summary>
        float GateS(float carS)
        {
            if (stage == null) return float.NaN;
            if (walk == null) return stage.Length - FinishBefore;
            foreach (var e in sectorEnds) if (e > carS + 1f) return e;
            return float.NaN;
        }

        void PlaceGate(float carS)
        {
            float gs = GateS(carS);
            if (float.IsNaN(gs)) { gate?.Hide(); return; }
            if (gate == null) gate = new FinishGate(TunnelMaterial(), world.Root);
            var p = stage.SampleAtDistance(gs);
            // the drawn carriageway's half width (the road graph's lanes), the stage's until the road is in
            float half = roads.Nearest(FloatingOrigin.ToUtm(p.XZ), 12, out var h) ? h.Half : stage.RoadWidth;
            gate.Refresh(p.XZ, p.Yaw, half, world);
        }

        /// <summary>One line on the arrow and the gate (PreviewShots).</summary>
        public string DebugMarkers()
        {
            var sb = new System.Text.StringBuilder(FormattableString.Invariant($"markers {markersMs / math.max(1, markersFrames):0.000} ms/frame avg, {markersMax:0.00} max over {markersFrames} frames; "));
            if (arrow != null) sb.Append(FormattableString.Invariant($"car height {carHeight:0.00} arrow {(arrow.Visible ? "on" : "off")} tail ({arrow.Tail.x:0.0},{arrow.Tail.y:0.00},{arrow.Tail.z:0.0}) tip ({arrow.Tip.x:0.0},{arrow.Tip.y:0.00},{arrow.Tip.z:0.0}) fade {arrow.Fade:0.00}"));
            if (gate != null && gate.Root.activeSelf)
            {
                var g = gate.Current;
                sb.Append(FormattableString.Invariant($" gate at ({g.Centre.x:0.0},{g.RoadY:0.00},{g.Centre.y:0.0}) posts ±{g.PostOffset:0.00} m (ground {g.LeftGround:0.00} / {g.RightGround:0.00}) road half {g.RoadHalf:0.00} banner {g.BannerBottom - g.RoadY:0.00} m up{(g.InTunnel ? " in a tunnel" : "")}"));
            }
            return sb.ToString();
        }

        /// <summary>Camera shake (CameraRig.Shake) from what the tyres run on: asphalt barely, gravel some, rough ground most, scaled by speed; none in the air.</summary>
        public static float CameraShake(bool grounded, bool onRoad, Surface surface, float speed)
        {
            if (!grounded) return 0f;
            float rough = CarSim.IsLakeIce(surface) ? 0.12f : !onRoad ? 1f : surface == Surface.Asphalt ? 0.12f : 0.5f;   // lake ice: smooth as asphalt
            return rough * math.saturate(speed / 30f);
        }

        /// <summary>
        /// The endless loop: extend the line when the car is within one sector of its end (the next sector's
        /// tiles are already prefetching, see AppendSector), forget plans far behind, and stop for a service
        /// park every third sector (RoadWalk.ServiceEvery): the car is repaired on the spot, as the JS had no
        /// service park and a wreck must not end an endless stage.
        /// </summary>
        void Endless(float carS)
        {
            if (stage.Length - carS < RoadWalk.SectorLength && walk.ExtendSector()) ExtendStage();
            actors.ForgetBefore(carS - ActorManager.DespawnBehind);
            int sector = 0;
            while (sector < sectorEnds.Count && carS > sectorEnds[sector]) sector++;
            if (sector != lastSector)
            {
                lastSector = sector;
                flow.Sector();
                if (walk.IsService(sector)) { car.Repair(); Say("SERVICE PARK — repaired", 4f); }
            }
        }

        /// <summary>The kind of the last limit logged (the text before " - "), so the log names each change once.</summary>
        string slowKind = "";

        /// <summary>The car's badly hurt systems for the health panel: "ENGINE · RADIATOR", "" when none is at 35 % or more.</summary>
        static string DamagedParts(in CarDamage d)
        {
            const float bad = 0.35f;
            var parts = new List<string>(4);
            if (d.Engine >= bad) parts.Add("ENGINE");
            if (d.Radiator >= 0.05f) parts.Add("RADIATOR LEAK"); // any leak slowly cooks the engine
            if (d.Flats != 0) parts.Add(d.FlatCount == 1 ? "FLAT TYRE" : $"{d.FlatCount} FLAT TYRES");
            if (d.Steering >= bad) parts.Add("STEERING");
            if (d.SuspensionAverage >= bad) parts.Add("SUSPENSION");
            if (d.Body >= bad) parts.Add("BODY");
            return string.Join(" · ", parts);
        }

        void ShowHud(in RouteQuery q)
        {
            if (Hud == null) return;
            if (car != null)
            {
                ref var s = ref car.State;
                hud.SpeedKmh = s.SpeedKmh; hud.HoldKmh = car.Hold.Kmh; HoldHint(s); UpdateEngineSwitch(); hud.Rpm = car.EngineOff ? 0f : s.Rpm; hud.Redline = car.Spec.Redline; hud.TopSpeed = car.Spec.TopSpeed; hud.Gear = s.Gear; hud.Manual = !car.Automatic;
                // On the limiter in manual for a while: say how to get out of it (Q/E had switched the box to manual unnoticed).
                limiterTime = s.Limiter && !car.Automatic && flow.Phase == Phase.Racing ? limiterTime + Time.deltaTime : 0f;
                if (limiterTime > 1.5f) { limiterTime = -6f; Say("MANUAL GEARBOX ON THE LIMITER — E (RB) shifts up, G automatic", 4f); }
                hud.Damage = car.Damage;
                hud.Parts = DamagedParts(s.Damage);
                bool charged = flow.Phase == Phase.Racing && !flow.FreeDrive && !learner;
                hud.Surface = SurfaceName(s, true)   // GameController.LakeIce.cs
                    + (!s.OnRoad && charged ? FormattableString.Invariant($" +{GameFlow.OffroadSecondsPerKm:0} s/km") : "");
                // Why the car is held back (rough ground, engine damage, overheating, gravel, water, the road ahead still loading): on the HUD, and
                // a log line whenever the kind of limit changes ("sometimes the car goes very slowly", 2026-12-02).
                string why = gpsOn ? "" : GovernorReason() ?? (learner && car.Guide.Out ? LearnerGuide.OutReason : CarSim.SlowReason(s, car.Spec));   // the road ahead loading: a passing fault (GameController.Streaming.cs)
                hud.SlowReason = why;
                hud.Road = RoadHint();
                TrackBraking(s, car.LastInput);
                string kind = why.Split(new[] { " - " }, StringSplitOptions.None)[0];
                if (kind != slowKind)
                {
                    if (kind.Length > 0) RallyLog.Info(FormattableString.Invariant($"limit: {why} (at {s.SpeedKmh:0} km/h, damage {car.Damage * 100f:0}%: engine {s.Damage.Engine * 100f:0}%, radiator {s.Damage.Radiator * 100f:0}%, suspension {s.Damage.SuspensionAverage * 100f:0}%, flats {s.Damage.FlatCount})"));
                    else RallyLog.Info("limit: none");
                    slowKind = kind;
                }
                hud.DistanceLeft = stage != null && walk == null ? math.max(0f, stage.Length - q.S) : 0f;
                int next = turns != null ? PaceNotes.NextTurn(turns, q.S) : -1;
                if (next >= 0)
                {
                    var t = turns[next];
                    hud.NoteKind = NoteText(t);
                    hud.NoteDistance = PaceNotes.RoundedDistance(t, q.S);
                    // The arrow (owner 2026-12-20): the turn's, or straight on while the next turn is more than StraightBeforeM away.
                    hud.NoteArrow = hud.NoteDistance > StraightBeforeM ? 0f : Rally.UI.TurnArrow.For((int)t.Severity, t.Angle > 0f);
                }
                else hud.NoteKind = "";
                if (WorksAhead(q.S, out float toWorks, out bool ourLane) && (next < 0 || toWorks < math.max(0f, turns[next].Entry - q.S)))
                {
                    // Roadworks before the next turn: the lights' distance, and over to the left where our lane is the closed one.
                    hud.NoteKind = "ROADWORKS";
                    hud.NoteDistance = (int)math.floor(toWorks / 50f + 0.5f) * 50;
                    hud.NoteArrow = ourLane && toWorks < 50f ? Rally.UI.TurnArrow.For(0, true) : 0f;
                }
            }
            hud.StageTime = flow.StageTime; hud.PenaltyTime = flow.PenaltyTime;
            hud.Status = StatusLine();
            Hud.Show(hud);
        }

        /// <summary>The pace-note arrow points straight on until the next turn is this close (metres).</summary>
        const int StraightBeforeM = 400;

        static readonly string[] NoteTexts =
        {
            "EASY LEFT", "MEDIUM LEFT", "HAIRPIN LEFT",
            "EASY RIGHT", "MEDIUM RIGHT", "HAIRPIN RIGHT",
        };

        static string NoteText(in Turn t) => NoteTexts[(int)t.Severity + (t.Angle > 0f ? 0 : 3)];

        /// <summary>The status line: phase first, a transient message next, else empty.</summary>
        string StatusLine()
        {
            if ((flow.Phase == Phase.Loading || Time.time >= transientUntil) && GpsLine() is string gpsSays) return gpsSays;   // GameController.Gps.cs
            switch (flow.Phase)
            {
                case Phase.Loading: return flow.StartWanted ? (status.Length > 0 ? "ENGINE STARTS WHEN READY · " + status : "ENGINE STARTS WHEN READY") : status;   // the tile numbers are on the LOG bar
                case Phase.Intro: return Time.time < transientUntil ? transient : flow.Paused ? "PAUSED · ENTER or START ENGINE carries on where you were · R restarts the stage" : "ENTER or START ENGINE to drive";
                case Phase.Countdown: return Mathf.CeilToInt(flow.Countdown).ToString();
                case Phase.Finished: return status;
            }
            if (car != null && car.State.WrongWay) return "WRONG WAY";
            if (Time.time < transientUntil) return transient;
            return "";   // driving: nothing (the tile numbers stand in the debug window, F10; owner 2026-12-23)
        }

        // ---- the LOG bar's world-loading progress (LogWindow.SetProgress) ----

        Rally.UI.LogWindow logWindow;
        float lastProgressAt;
        float nextProgress;

        /// <summary>What the stream has done: terrain tiles (coarse + fine) ready of wanted, coarse tiles with their roads graded, fetches in flight.</summary>
        public struct StreamCounts { public int TerrainReady, TerrainWanted, RoadsReady, RoadsWanted, Fetching; }

        /// <summary>
        /// Count the scheduler's tiles. With <paramref name="startRadius"/> &gt; 0 only the start area counts: the coarse tiles
        /// within that distance of <paramref name="centre"/>, ground and roads — what <see cref="LoadFromQuery"/> waits for —
        /// so the bar is full when the stage can start; otherwise every wanted tile (streaming while driving).
        /// </summary>
        public static StreamCounts CountStreaming(TileScheduler scheduler, Func<TileKey, bool> roadsDone, Utm33 centre, double startRadius)
        {
            var c = new StreamCounts();
            foreach (var key in scheduler.Keys)
            {
                if (startRadius > 0 && (key.Kind != TileKind.Coarse || key.RectDistance(centre) > startRadius)) continue;
                scheduler.TryGetState(key, out var state);
                c.TerrainWanted++;
                if (state == TileState.Ready) c.TerrainReady++;
                else if (state == TileState.Loading) c.Fetching++;
                if (key.Kind != TileKind.Coarse) continue;
                c.RoadsWanted++;
                if (roadsDone(key)) c.RoadsReady++;
            }
            return c;
        }

        /// <summary>One 0..1 value for the bar: terrain and roads counted alike; nothing wanted counts as done.</summary>
        public static float StreamFraction(in StreamCounts c)
        {
            int wanted = c.TerrainWanted + c.RoadsWanted;
            return wanted == 0 ? 1f : (float)(c.TerrainReady + c.RoadsReady) / wanted;
        }

        /// <summary>
        /// The LOG bar while a stage loads, one bar from 0 to 1 that never falls back: the start area (ground and roads around the
        /// start pin) fills the first half, the start buffer along the route the second. Two bars one after the other (START AREA
        /// 100 %, then START 1.8 km ahead · 0 %) looked like the terrain loading again (owner 2026-12-10).
        /// </summary>
        public static float LoadingFraction(float startArea, bool buffering, float buffer)
            => buffering ? 0.5f + 0.5f * Mathf.Clamp01(buffer) : 0.5f * Mathf.Clamp01(startArea);

        void ShowProgress()
        {
            if (world == null || roads == null || fetch == null)
            {
                logWindow?.SetProgress(0f, status);
                if (pendingQuery != null) logWindow?.SetWaitingForStart();   // GameController.StartChoice.cs: nothing loads before START
                else logWindow?.SetDriving(false, false, 0f);                // START pressed: loading, the bar is back
                return;
            }
            bool start = flow.Phase == Phase.Loading;
            var c = CountStreaming(world.Scheduler, roads.HasTile, startArea, start ? EndlessStartRadius : 0);
            float f = start ? LoadingFraction(StreamFraction(c), waitingForBuffer, BufferFraction()) : StreamFraction(c);
            int queued = results.Count + (activeOverlay != null ? 1 : 0);
            // What it waits for, per data type (counted over every wanted tile, the start area while loading), the paused ones
            // with their time left; on a narrow screen the first two.
            var waiting = fetch.Outstanding(c.TerrainWanted - c.TerrainReady, OverlaysWanted(start));
            if (!start) AddSpeedCameraWaiting(waiting);   // GameController.SpeedCameras.cs
            bool narrow = Screen.width < 900;
            string waits = OverlayFetch.WaitingText(waiting, narrow ? 2 : int.MaxValue);
            // Waiting for the start buffer: how far along the route it reaches and how much of it is ready (GameController.Streaming.cs);
            // before the route exists the start area the route is chosen in; while driving the world and the ready road ahead.
            string head = (start ? FormattableString.Invariant($"LOADING {Mathf.FloorToInt(f * 100f)}% · ") + (waitingForBuffer ? FormattableString.Invariant($"road {startBuffer / 1000:0.0} km ahead") : "start area")
                    : $"WORLD {Mathf.FloorToInt(f * 100f)}%")
                + (!start && estimated && flow.Phase == Phase.Racing ? (float.IsPositiveInfinity(readyAhead) ? " · line ready" : FormattableString.Invariant($" · {readyAhead / 1000:0.0} km ready")) + (capOn ? " · road ahead loading" : behind ? " · catching up" : "") : "");
            string text = head
                + (waits.Length > 0 ? " · " + waits : $" · terrain {c.TerrainReady}/{c.TerrainWanted} · roads {c.RoadsReady}/{c.RoadsWanted}")
                + (!narrow && queued > 0 ? $" · {queued} queued" : "");
            logWindow?.SetProgress(f, text);
            LogLoadProgress(c, waiting, queued);
            // The start buffer may go once nothing more is coming (StartBuffer.Met): every wanted tile ready, no results queued,
            // no requests open, no data type waiting.
            bool idle = (waitingForBuffer || earlyOn) && queued == 0 && Http.Open == 0 && waiting.Count == 0 && world.Scheduler.AllReady;
            if (!idle) streamIdleSince = 0f; else if (streamIdleSince == 0f) streamIdleSince = Time.realtimeSinceStartup;
            float now = Time.unscaledTime, dt = lastProgressAt > 0f ? now - lastProgressAt : 0f;
            lastProgressAt = now;
            logWindow?.SetDriving(flow.Phase == Phase.Racing, LogBarRule.Lagging(f, behind, capOn), dt);
            LogWaiting(waiting);
            UpdateLoadCheck(start);
            RetryPartialRoutes(false);
            if (start && waiting.Count > 0)
            {
                // The start loader names what it waits for: the roads of the start area once the ground is in.
                var w = waiting[0];
                string line = w.PausedMs > 0 ? $"Waiting for {w.Name} ({w.Service} busy, retry in {Math.Ceiling(w.PausedMs / 1000)} s)…" : $"Waiting for {w.Name}…";
                if (line != loaderLine) { loaderLine = line; BrowserDom.LoaderText(line); }
            }
        }

        string loaderLine;
        readonly HashSet<string> waitedFor = new HashSet<string>();
        /// <summary>The wait of the stage load now (LoadFromQuery), null when it does not wait; the next load line (realtime).</summary>
        string loadWait { get => stepName; set => StartStep(value); }   // GameController.Timings.cs: a line per step of the start
        float nextLoadLog;

        /// <summary>
        /// While a stage load waits, every 5 s one line (kept with the start diagnostics' steps, index.html): how long, which wait, the start
        /// area's tiles in vs wanted, what each data type still waits for, and the open requests (owner 2026-12-19: "slow at loading").
        /// </summary>
        void LogLoadProgress(StreamCounts c, List<OverlayFetch.Waiting> waiting, int queued)
        {
            if (loadWait == null) { nextLoadLog = 0f; return; }
            float now = Time.realtimeSinceStartup;
            if (nextLoadLog == 0f) nextLoadLog = now + 5f;
            if (now < nextLoadLog) return;
            nextLoadLog = now + 5f;
            string waits = OverlayFetch.WaitingText(waiting, int.MaxValue);
            RallyLog.Info(FormattableString.Invariant($"load: {now - loadStarted:0} s, waiting for {loadWait}; terrain {c.TerrainReady}/{c.TerrainWanted}, roads {c.RoadsReady}/{c.RoadsWanted}{(waits.Length > 0 ? ", " + waits : "")}; {queued} queued; requests open {Http.Open}, done {Http.Done} ({Http.Bytes / 1048576.0:0.0} MB)"));
        }

        // Load check (L; shown once when the start area has loaded): what did not load, with RETRY (LoadCheck, 2026-12-02).
        bool loadCheckAuto;          // the automatic showing is done for this stage
        float loadCheckSince = -1f, loadCheckHideAt = -1f, nextLoadCheck;
        bool loadCheckWired;
        bool loadCheckByKey;         // opened with L or by a click on the small line: full size, stays until closed
        float loadCheckDriving = -1f; // when the car began to move with the small line up
        /// <summary>The small line goes after this long on the move, whatever is still missing (owner 2026-12-22); L shows it again.</summary>
        public const float LoadCheckDrivingS = 5f;
        public const float LoadCheckSettleS = 30f;

        List<LoadCheck.Row> LoadRows()
        {
            var c = CountStreaming(world.Scheduler, roads.HasTile, anchor, 0);
            return LoadCheck.Rows(c.TerrainReady, c.TerrainWanted, OverlaysWanted(false), fetch);
        }

        /// <summary>
        /// The load check, from ShowProgress: after <see cref="LoadCheckSettleS"/> s with something still missing one small line says so (owner
        /// 2026-12-22: not maximised), refreshed while it is up; a click opens the whole list. The line goes as soon as everything is in, or after
        /// <see cref="LoadCheckDrivingS"/> s of driving. When all loads in time it never shows: an ALL LOADED
        /// window over the road while driving was only in the way (owner, 2026-12-08). L opens it at any time (stays until closed).
        /// </summary>
        void UpdateLoadCheck(bool loading)
        {
            if (Hud == null) return;
            if (!loadCheckWired) { loadCheckWired = true; Hud.LoadCheckRetry += RetryLoad; Hud.LoadCheckClosed += () => loadCheckHideAt = -1f; Hud.LoadCheckOpened += () => { loadCheckByKey = true; ShowLoadCheck(LoadRows()); }; }
            if (loading) { loadCheckSince = -1f; return; }
            float now = Time.unscaledTime;
            if (!loadCheckAuto)
            {
                if (loadCheckSince < 0f) loadCheckSince = now;
                var rows = LoadRows();
                bool missing = LoadCheck.AnyMissing(rows);
                if (!missing || now - loadCheckSince >= LoadCheckSettleS)
                {
                    loadCheckAuto = true;
                    RallyLog.Info("load check: " + LoadCheck.Text(rows));
                    if (missing) { loadCheckByKey = false; loadCheckDriving = -1f; ShowLoadCheck(rows); }
                    loadCheckHideAt = -1f;
                }
                return;
            }
            if (!Hud.LoadCheckVisible) return;
            if (loadCheckHideAt > 0f && now >= loadCheckHideAt) { Hud.HideLoadCheck(); loadCheckHideAt = -1f; return; }
            if (!loadCheckByKey && flow.Phase == Phase.Racing && car != null && car.State.Speed > 2f)
            {
                if (loadCheckDriving < 0f) loadCheckDriving = now;
                if (now - loadCheckDriving >= LoadCheckDrivingS) { Hud.HideLoadCheck(); return; }
            }
            if (now >= nextLoadCheck)
            {
                nextLoadCheck = now + 0.5f;
                if (ShowLoadCheck(LoadRows()) && !loadCheckByKey) Hud.HideLoadCheck();   // everything in now: out of the way
            }
        }

        /// <summary>Shows (or refreshes) the load check; true when everything is loaded (ALL LOADED, nothing to retry).</summary>
        bool ShowLoadCheck(List<LoadCheck.Row> rows)
        {
            // Not in yet is MISSING only when it is stuck: a data type whose service is paused, or signs not placed with nothing
            // left in the build queue. Otherwise it is still on its way (IN PROGRESS): the lane is asking, or the tile waits its turn.
            bool building = results.Count > 0 || activeOverlay != null;
            var lines = new List<(string, int)>(rows.Count);
            bool stuck = false, loading = false;
            foreach (var r in rows)
            {
                bool placing = r.Name == "Signs placed";
                int state = r.Complete ? (placing && r.Note.Contains("no drawn road") ? 1 : 0)
                    : (placing ? (building ? 3 : 2) : (r.Note != null ? 2 : 3));
                if (state == 2) stuck = true; else if (state == 3) loading = true;
                lines.Add(($"{r.Name} {r.Done}/{r.Total}{(r.Note != null ? " - " + r.Note : "")}", state));
            }
            bool dropped = false; foreach (var d in overlays.Values) if (d.SignsOffRoad > 0) { dropped = true; break; }
            Hud.ShowLoadCheck(stuck ? "LOAD CHECK - SOME DATA MISSING" : loading ? "LOAD CHECK - STILL LOADING" : "LOAD CHECK - ALL LOADED", lines, stuck || loading || dropped, !loadCheckByKey);
            return !(stuck || loading);   // plates without a road near are a note, nothing to wait for
        }

        /// <summary>L: the load check on / off.</summary>
        void ToggleLoadCheck()
        {
            if (Hud == null || world == null || fetch == null) return;
            if (Hud.LoadCheckVisible) { Hud.HideLoadCheck(); return; }
            loadCheckHideAt = -1f;
            loadCheckByKey = true;
            ShowLoadCheck(LoadRows());
        }

        /// <summary>
        /// RETRY: every service asked again now (OverlayFetch.RetryNow), and the tiles that dropped plates for want of a road place
        /// their signs again on the roads drawn by now.
        /// </summary>
        void RetryLoad()
        {
            fetch?.RetryNow(); bundle?.Asks.AskNow();
            RetryPartialRoutes(true);
            int again = 0;
            foreach (var kv in overlays)
            {
                var d = kv.Value;
                if (!d.SignsDone || d.SignsOffRoad == 0 || d.Signs == null || !d.RoadsIn) continue;
                d.Pending |= OverlayData.Signs; QueueOverlay(kv.Key, d); again++;
            }
            RallyLog.Info($"load check: RETRY - every service asked again now, {again} tiles place their signs again");
            Say("RETRYING WHAT IS MISSING", 2f);
            nextLoadCheck = 0f;
        }

        /// <summary>The tiles whose overlay data count: every live one, or while loading the start area's.</summary>
        IEnumerable<TileOverlay> OverlaysWanted(bool start)
        {
            foreach (var kv in overlays)
                if (!start || kv.Key.RectDistance(startArea) <= EndlessStartRadius) yield return kv.Value;
        }

        /// <summary>One log line when a data type starts or stops being waited for (not one per tile).</summary>
        void LogWaiting(List<OverlayFetch.Waiting> waiting)
        {
            foreach (var w in waiting)
                if (waitedFor.Add(w.Name)) RallyLog.Info($"stream: waiting for {w.Name}: {w.Tiles} tiles{(w.PausedMs > 0 ? $", {w.Service} paused {Math.Ceiling(w.PausedMs / 1000)} s" : "")}");
            waitedFor.RemoveWhere(n =>
            {
                foreach (var w in waiting) if (w.Name == n) return false;
                RallyLog.Info($"stream: {n} all in");
                return true;
            });
        }

        #endregion

        #region Controls (main.js:1467 keys, start-screen options, route screen, debug window)

        // Saved per browser like the JS (localStorage): gearbox, sliding level, mute. Only G / the GEARBOX button saves the
        // gearbox: a Q/E press switches to manual for this visit only, so nobody comes back to a box stuck in 1st.
        bool autoShift = true, muted, mapOpen;
        float limiterTime;
        int sliding;
        float fps = 60f, nextDebug;
        readonly FrameStats frames = new FrameStats();

        // ?bench: start the engine, let the ScriptedDriver drive 60 s and log the frame times every 10 s (frame-rate checks in the browser).
        bool bench, benchToFinish, noAreas, noPaths;   // &benchfinish: drives on until the stage's finish
        int probeLogged, benchProbeFrom;
        float benchNext, benchEnd;
        readonly FrameStats benchFrames = new FrameStats();

        void Bench()
        {
            if (car == null) return;
            if (flow.Phase == Phase.Intro) { car.Driver = new ScriptedDriver { TargetKmh = 70f }; StartEngine(); return; }
            if (flow.Phase != Phase.Racing) return;
            float now = Time.unscaledTime;
            if (benchEnd == 0f) { benchEnd = now + 60f; benchNext = now + 10f; benchFrames.Clear(); benchProbeFrom = FrameProbe.Frames.Count; FrameProbe.Totals.Clear(); RallyLog.Info("bench: driving 60 s"); }
            benchFrames.Record(Time.unscaledDeltaTime);
            if (now < benchNext) return;
            benchNext = now + 10f;
            var st = world.GetStats();
            RallyLog.Info($"bench: avg {benchFrames.AvgMs:0.0} ms  p95 {benchFrames.PercentileMs(0.95f):0.0} ms  fps {1000f / math.max(0.01f, benchFrames.AvgMs):0}  "
                + $"trees {world.Vegetation?.Drawn ?? 0}  tiles {st.CoarseLoaded}+{st.FineLoaded}  {car.State.SpeedKmh:0} km/h");
            benchFrames.Clear();
            if (now >= benchEnd && (!benchToFinish || flow.FreeDrive))
            {
                bench = false; car.Driver = null;
                // With ?probe: the whole 60 s (avg, p95, p99, worst) and where the time went (FrameProbe.Totals over the drive).
                if (FrameProbe.Enabled)
                {
                    RallyLog.Info("bench: 60 s " + FrameProbe.Summary(FrameProbe.Frames.GetRange(benchProbeFrom, FrameProbe.Frames.Count - benchProbeFrom)));
                    var tot = new List<KeyValuePair<string, (double ms, int calls)>>(FrameProbe.Totals);
                    tot.Sort((a, b) => b.Value.ms.CompareTo(a.Value.ms));
                    var sb = new System.Text.StringBuilder("bench: section totals over the drive (ms):");
                    for (int i = 0; i < Math.Min(30, tot.Count); i++) sb.Append($" {tot[i].Key} {tot[i].Value.ms:0}");
                    RallyLog.Info(sb.ToString());
                }
                RallyLog.Info("bench: done");
            }
        }

        void LoadSettings()
        {
            autoShift = BrowserDom.LocalGet("rally.gearbox") != "manual";
            int.TryParse(BrowserDom.LocalGet("rally.sliding") ?? "0", out sliding);
            sliding = math.clamp(sliding, 0, GripMode.SlideLevels.Length - 1);
            muted = BrowserDom.LocalGet("rally.muted") == "1";
            birding = BrowserDom.LocalGet("rally.birding") != "0";   // SETTINGS > BIRDWATCHING: on by default
            jumpOn = BrowserDom.LocalGet("rally.jump") == "1";   // SETTINGS > JUMP: off by default
            tyres = WinterRoads.ParseTyres(BrowserDom.LocalGet("rally.tyres")) ?? Tyres.Summer;
            LoadWeatherSetting();
            LoadQualitySetting();   // GameController.Quality.cs
            carIndex = Math.Max(0, Array.IndexOf(ChooserKinds(), Garage.Parse(BrowserDom.LocalGet("rally.car"))));
            AudioListener.volume = muted ? 0f : 1f;
            Hud?.SetGearbox(autoShift);
            Hud?.SetSliding(sliding, GripMode.SlideLevels[sliding]);
        }

        // ---- the car (chosen in SETTINGS > CAR, shown on the start screen) ----

        int carIndex;

        /// <summary>The web build's cars, fetched when they are driven; null in the editor, where the scene has the prefabs.</summary>
        CarFiles carFiles;

        /// <summary>The scene's prefabs: CarPrefabs, or the single CarPrefab of an older scene.</summary>
        GameObject[] ScenePrefabs => CarPrefabs != null && CarPrefabs.Length > 0 ? CarPrefabs : new[] { CarPrefab };
        CarKind[] ChooserKinds() => carFiles != null ? carFiles.Kinds
            : Array.ConvertAll(ScenePrefabs, p => p != null && p.TryGetComponent<CarController>(out var c) ? c.Kind : CarKind.Porsche);

        /// <summary>Car <paramref name="i"/> of the chooser, null while its file is not here.</summary>
        GameObject PrefabOf(int i) => carFiles != null ? carFiles.Ready(ChooserKinds()[i]) : ScenePrefabs[i];

        /// <summary>The chosen car's file is here, also when the choice changes meanwhile.</summary>
        async Task ChosenCarFile()
        {
            while (PrefabOf(carIndex) == null) await carFiles.Get(ChosenCar);
        }

        /// <summary>A friend's car: its prefab once the file is here (GhostCarView asks every frame), the 911 for an unknown kind.</summary>
        GameObject GhostPrefab(string wire)
        {
            var kind = Garage.Parse(wire);
            if (kind == CarKind.Buggy) kind = CarKind.Baja;   // the JS game's buggy has no model of its own
            return WantCar(kind) ? carFiles.Ready(kind) : null;
        }

        readonly Dictionary<CarKind, float> carAsked = new Dictionary<CarKind, float>();
        const float CarAgainS = 20f;

        /// <summary>True when the car's file is here; else it is asked for, again 20 s after a download that failed.</summary>
        bool WantCar(CarKind kind)
        {
            if (carFiles == null || carFiles.Ready(kind) != null) return true;
            if (!carAsked.TryGetValue(kind, out float at) || Time.unscaledTime - at > CarAgainS) { carAsked[kind] = Time.unscaledTime; _ = FetchCar(kind); }
            return false;
        }

        async Task FetchCar(CarKind kind)
        {
            try { await carFiles.Get(kind); }
            catch (Exception e) { RallyLog.Warn($"car file: {kind}: {e.Message}"); }
        }

        /// <summary>The car the player has chosen (for tests and tools).</summary>
        public CarKind ChosenCar => ChooserKinds()[math.clamp(carIndex, 0, ChooserKinds().Length - 1)];

        /// <summary>The chosen car on the start screen's panel and beside SETTINGS > CAR: picture, name, stats.</summary>
        void ShowCar()
        {
            var k = ChosenCar;
            Hud?.SetCarShown(Garage.Info(k).Name, Garage.Stats(CarSpec.For(k)), Resources.Load<Texture2D>("UI/Cars/" + k));
        }

        /// <summary>
        /// SETTINGS > CAR (LEFT / RIGHT, a click) or a link: pick car <paramref name="index"/> of the chooser (wraps). Remembered in localStorage rally.car; on the
        /// start screen the car on the line is replaced at once and the room hears the new kind. Ignored once the stage runs.
        /// </summary>
        public void ChooseCar(int index)
        {
            if (flow.Phase != Phase.Loading && flow.Phase != Phase.Intro) { Say("ESC or MENU: back to the start screen to change the car", 2.5f); return; }
            int n = ChooserKinds().Length;
            carIndex = ((index % n) + n) % n;
            var kind = ChosenCar;
            BrowserDom.LocalSet("rally.car", Garage.Info(kind).Id);
            SettingChosen("car");   // GameController.StartChoice.cs
            ShowCar();
            if (car != null && car.Kind == kind) return;
            if (car != null && world != null) _ = SwapCar(kind);
            RallyLog.Info($"car: {Garage.Info(kind).Name}");
        }

        /// <summary>The chosen car takes the place of the one on the line: at once, or when its file is here.</summary>
        async Task SwapCar(CarKind kind)
        {
            if (PrefabOf(carIndex) == null)
            {
                Say($"{Garage.Info(kind).Name}: LOADING", 3f);
                await FetchCar(kind);
                if (this == null || kind != ChosenCar || car == null || car.Kind == kind || world == null) return;
                if (PrefabOf(carIndex) == null) { Say($"{Garage.Info(kind).Name} DID NOT LOAD · TRY AGAIN", 5f); return; }
                if (flow.Phase != Phase.Loading && flow.Phase != Phase.Intro) return;   // driving already: the next start has it
            }
            var old = car;
            float2 keepXz = old.State.Pos.xz; float keepYaw = old.State.Yaw, keepY = old.State.Pos.y;
            old.gameObject.SetActive(false);
            Destroy(old.gameObject);
            SpawnCar();
            if (flow.Paused) car.ResetTo(keepXz, keepYaw, keepY);   // paused mid-drive: the new car takes the old one's place
            WireCamera();
            if (session != null) { session.Kind = kindName; if (mySlot >= 0) OnSlot(mySlot); }
        }

        /// <summary>
        /// The keys of the JS game that are not driving (CarController reads those): G gearbox, R restart, N new stage,
        /// M mute, Esc map/menu, F10/F3 debug window. Ignored while the room-code field has the keyboard.
        /// </summary>
        void HandleKeys()
        {
            if (ViewKeys()) return;   // a lookout's VIEW has every key while it is up (GameController.View.cs)
            if (FinishCardKeys()) return;   // the time card at the finish (GameController.FinishCard.cs)
            if (WelcomeKeys()) return;   // the welcome card has the keys while it is up (GameController.Assist.cs)
            var gp = Gamepad.current;
            if (Hud != null && Hud.TimeVisible)
            {
                // The TIME picker has the keys (UI/TimePickerView.Navigate); Esc or gamepad Start close it, unless its date field has them.
                var tk = Keyboard.current;
                if ((tk != null && !Hud.IsTyping && tk.escapeKey.wasPressedThisFrame) || (gp != null && gp.startButton.wasPressedThisFrame)) Hud.TimeView.Close();
                return;
            }
            if (Hud != null && Hud.AskVisible)
            {
                if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame || gp != null && gp.buttonEast.wasPressedThisFrame) Hud.AnswerAsk(false);
                return;
            }
            if (Hud != null && Hud.BirdsVisible)
            {
                // MY BIRDS (GameController.BirdBook.cs): Esc or gamepad B go from a species to the list and from the list to the game, unless a text field has the keys.
                var tk = Keyboard.current;
                if ((tk != null && !Hud.IsTyping && tk.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame))
                { if (Hud.Birds.SpeciesOpen) Hud.Birds.ShowList(); else Hud.BirdsVisible = false; }
                return;
            }
            if (Hud != null && Hud.TopTenVisible)
            {
                // The top 10 panel (the finish screen, SETTINGS > TOP 10 LISTS): Esc or gamepad B close it (GameController.TopTen.cs).
                var tk = Keyboard.current;
                if ((tk != null && tk.escapeKey.wasPressedThisFrame) || (gp != null && gp.buttonEast.wasPressedThisFrame)) { Hud.TopTenVisible = false; return; }
            }
            if (Hud != null && Hud.TeamVisible)
            {
                // The TEAM popup (GameController.Team.cs): Esc, Y, gamepad B or d-pad up close it, unless the room-code field has the keys.
                var tk = Keyboard.current;
                if ((tk != null && !Hud.IsTyping && (tk.escapeKey.wasPressedThisFrame || tk.yKey.wasPressedThisFrame))
                    || (gp != null && (gp.buttonEast.wasPressedThisFrame || gp.dpad.up.wasPressedThisFrame))) Hud.TeamVisible = false;
                return;
            }
            if (gp != null && Hud != null && gp.startButton.wasPressedThisFrame) { Hud.HelpVisible = false; Hud.SettingsVisible = !Hud.SettingsVisible; }
            if (Hud != null && Hud.SettingsVisible)
            {
                // The settings menu has the keys (HudController.NavigateSettings); O or Esc close it, unless the date field has them.
                var k = Keyboard.current;
                if (k != null && !Hud.IsTyping && (k.oKey.wasPressedThisFrame || k.escapeKey.wasPressedThisFrame)) Hud.SettingsVisible = false;
                return;
            }
            if (gp != null && car != null && (Hud == null || !Hud.HelpVisible))
            {
                if (gp.buttonWest.wasPressedThisFrame) TryRepair(RepairKind.Wheel);      // X: the spare wheel
                if (gp.buttonNorth.wasPressedThisFrame) TryRepair(RepairKind.Radiator);  // Y: the radiator patch
                if (gp.selectButton.wasPressedThisFrame) TryRecover();                   // View / Back: TO ROAD
            }
            if (gp != null && (Hud == null || !Hud.HelpVisible) && gp.dpad.up.wasPressedThisFrame) ToggleTeam();   // d-pad up: TEAM
            var kb = Keyboard.current;
            if (kb == null || (Hud != null && Hud.IsTyping)) return;
            if (Hud != null)
            {
                Hud.KeepRunningUnderHelp = session != null && !session.Closed;
                if (kb.hKey.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame) Hud.HelpVisible = !Hud.HelpVisible;
                if (Hud.HelpVisible) { if (kb.escapeKey.wasPressedThisFrame) Hud.HelpVisible = false; return; }   // keys stay with the help screen
            }
            if (kb.oKey.wasPressedThisFrame && Hud != null) Hud.SettingsVisible = true;
            if (QuickSkyKeys(kb)) return;   // U time, V weather, Esc closes their bar (GameController.QuickSky.cs)
            if (kb.yKey.wasPressedThisFrame) ToggleTeam();   // TEAM: the popup on the start screen, the overlay while driving (GameController.Team.cs)
            if (kb.gKey.wasPressedThisFrame) ToggleGearbox();
            if (kb.mKey.wasPressedThisFrame) ToggleMute();
            if (kb.kKey.wasPressedThisFrame && !kb.shiftKey.isPressed) ToggleMiniMap();   // Shift+K: the 3D terrain map (GameController.TerrainMap)
            if (kb.lKey.wasPressedThisFrame) ToggleLoadCheck();
            if (kb.bKey.wasPressedThisFrame)   // B: the automatic high beam (langlys) on / off
            {
                Rally.Vehicle.CarEffects.HighBeamAllowed = !Rally.Vehicle.CarEffects.HighBeamAllowed;
                Say(Rally.Vehicle.CarEffects.HighBeamAllowed ? "HIGH BEAM AUTO" : "HIGH BEAM OFF", 1.5f);
                RallyLog.Info($"lights: high beam {(Rally.Vehicle.CarEffects.HighBeamAllowed ? "auto" : "off")}");
            }
            if (kb.f10Key.wasPressedThisFrame || kb.f3Key.wasPressedThisFrame) { if (Hud != null) Hud.DebugVisible = !Hud.DebugVisible; }
            if (kb.f9Key.wasPressedThisFrame) CopyDebug();   // the debug snapshot to the clipboard (GameController.Debug.cs)
            if (kb.escapeKey.wasPressedThisFrame) BackToMenu();
            // Enter while the stage loads (Update returns before its own Enter check until the car exists): kept, GameFlow.StartWanted.
            if (kb.enterKey.wasPressedThisFrame && flow.Phase == Phase.Loading) StartEngine();
            if (car == null || flow.Phase == Phase.Loading) return;
            if (kb.backspaceKey.wasPressedThisFrame) TryRecover();   // TO ROAD: back onto the road (GameController.Assist.cs)
            if (kb.tKey.wasPressedThisFrame) TryRepair(RepairKind.Wheel);       // roadside repair: T the spare wheel, F the radiator patch
            if (kb.fKey.wasPressedThisFrame) TryRepair(RepairKind.Radiator);
            // Testing aid, only while the debug window (F10) is open: F8 bursts the front-left tyre and holes the radiator, to try
            // the roadside repair without a crash (it only ever hurts the car).
            if (kb.f8Key.wasPressedThisFrame && Hud != null && Hud.DebugVisible) { car.State.Damage.Puncture(0); car.State.Damage.Radiator = math.max(car.State.Damage.Radiator, 0.3f); RallyLog.Info("dev: F8 flat tyre + radiator leak"); }
            if (kb.rKey.wasPressedThisFrame) Recover();   // as the RECOVER button (GameController.Assist.cs)
            if (kb.nKey.wasPressedThisFrame && flow.Phase != Phase.Intro) ScoutNewStage();
        }

        /// <summary>T / F, gamepad X / Y, the HUD's repair buttons: start a roadside repair if it is offered (RoadsideRepair).</summary>
        void TryRepair(RepairKind k)
        {
            if (car == null) return;
            ref var s = ref car.State;
            if (!flow.Repair.Begin(k, flow.Phase, s.Speed, s.Grounded, s.Damage)) return;
            car.Frozen = true;
            RallyLog.Info(FormattableString.Invariant($"repair: {(k == RepairKind.Wheel ? $"changing a wheel ({s.Damage.FlatCount} flat)" : $"patching the radiator (leak {s.Damage.Radiator * 100f:0}%)")}, car held {RoadsideRepair.HoldSeconds(k):0} s, +{RoadsideRepair.PenaltySeconds(k):0} s on the clock"));
        }

        static readonly string[] WheelNames = { "front-left", "front-right", "rear-left", "rear-right" };

        /// <summary>
        /// Every frame on a stage: the repair under way counts down and the car stays held while it lasts; a finished one is logged and said. The HUD's repair panel is filled here too.
        /// </summary>
        void UpdateRepair(ref CarState s, float dt)
        {
            var r = flow.Repair;
            int flatsBefore = s.Damage.Flats;
            var done = r.Update(dt, ref s.Damage, flow);
            if (flow.Phase == Phase.Racing) car.Frozen = r.Holding;
            if (done == RepairKind.Wheel)
            {
                int fixedWheel = math.tzcnt(flatsBefore & ~s.Damage.Flats);
                RallyLog.Info(FormattableString.Invariant($"repair: spare wheel fitted ({WheelNames[math.clamp(fixedWheel, 0, 3)]}), flats left {s.Damage.FlatCount}, +{RoadsideRepair.WheelPenaltySeconds:0} s"));
                Say(learner ? "SPARE WHEEL FITTED" : FormattableString.Invariant($"SPARE WHEEL FITTED +{RoadsideRepair.WheelPenaltySeconds:0} S"), 3f);
            }
            else if (done == RepairKind.Radiator)
            {
                RallyLog.Info(FormattableString.Invariant($"repair: radiator patched, engine damage stays at {s.Damage.Engine * 100f:0}%, +{RoadsideRepair.RadiatorPenaltySeconds:0} s"));
                Say(learner ? "RADIATOR PATCHED" : FormattableString.Invariant($"RADIATOR PATCHED +{RoadsideRepair.RadiatorPenaltySeconds:0} S"), 3f);
            }
            hud.RepairWheel = (int)r.Option(RepairKind.Wheel, flow.Phase, s.Speed, s.Grounded, s.Damage);
            hud.RepairRadiator = (int)r.Option(RepairKind.Radiator, flow.Phase, s.Speed, s.Grounded, s.Damage);
            hud.RepairInfo = RoadsideRepair.WorkText(r.Active, !learner);
            hud.RepairProgress = r.Progress;
        }

        void ToggleGearbox()
        {
            autoShift = !autoShift;
            if (car != null) car.AutoShift = autoShift;
            BrowserDom.LocalSet("rally.gearbox", autoShift ? "auto" : "manual");   // only the setting changed: a link's others stay unsaved
            SettingChosen("gear");
            Hud?.SetGearbox(autoShift);
            Say((autoShift ? "GEARBOX: AUTOMATIC" : "GEARBOX: MANUAL — Q/E to shift") + (learner && !autoShift ? " (AFTER LEARNER)" : ""), 2.5f);
        }

        void CycleSliding(int dir = 1)
        {
            int n = GripMode.SlideLevels.Length;
            sliding = ((sliding + dir) % n + n) % n;
            if (car != null) car.GripMode = (SlideMode)sliding;
            BrowserDom.LocalSet("rally.sliding", sliding.ToString());
            SettingChosen("slide");
            Hud?.SetSliding(sliding, GripMode.SlideLevels[sliding]);
        }

        void ToggleMute()
        {
            muted = !muted;
            AudioListener.volume = muted ? 0f : 1f;
            BrowserDom.LocalSet("rally.muted", muted ? "1" : "0");
            BrowserDom.UrlReplace(ShareLinks.Without(BrowserDom.UrlParams(), "sound"));   // a link's sound= no longer holds
            SettingChosen("sound");
            Say(muted ? "SOUND OFF (M)" : "SOUND ON", 1.5f);
        }

        /// <summary>
        /// Esc / MENU: while driving, a pause on the start screen (the car stays where it stands, the clock where it was; START
        /// ENGINE carries on, GameFlow.Paused); after the finish or before the start, main.js returnToMenu: the car back on the
        /// start line, the clock reset.
        /// </summary>
        public void ToMenu()
        {
            if (car == null) return;
            if (flow.Phase == Phase.Racing) { flow.ToMenu(); RallyLog.Info("menu: paused where the car is; START ENGINE carries on, R restarts the stage"); return; }
            ResetToStart();
            flow.ToMenu();
        }

        /// <summary>
        /// Esc and the HUD's MENU button: closes the route map if it is open, else goes back to the start screen from every
        /// phase of a stage (countdown, racing, finished; route, endless or free drive). There the car, gearbox, sliding,
        /// route and room can be changed, and START ENGINE restarts the stage. While loading the start screen is already up.
        /// </summary>
        public void BackToMenu()
        {
            if (mapOpen) { CloseMap(); return; }
            if (Hud != null && Hud.HelpVisible) Hud.HelpVisible = false;
            if (flow.Phase != Phase.Loading && flow.Phase != Phase.Intro) ToMenu();
        }

        /// <summary>main.js scoutNewStage: a fresh endless stage from where the car is, with a new seed.</summary>
        void ScoutNewStage()
        {
            if (gpsOn) { Say("STOP FOLLOWING YOUR GPS FIRST", 4f); return; }   // its link would hold where the player is
            var here = Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos));
            ulong seed = (ulong)DateTime.UtcNow.Ticks * 0x9E3779B97F4A7C15UL;
            Say("SCOUTING A NEW STAGE…", 3f);
            _ = LoadStage(ShareLinks.Endless(seed, here));
        }

        /// <summary>Load a stage the player picked here (map, scout): address bar updated so the link can be shared, the room follows.</summary>
        async Task LoadStage(string query)
        {
            if (HostsStageOnly()) return;   // GameController.Team.cs
            if (ChooseForStart(query)) return;   // nothing loaded yet: START ENGINE loads it (GameController.StartChoice.cs)
            try
            {
                await LoadFromQuery(query);   // the address bar follows within a second (UpdateAddress, GameController.Share.cs)
                if (session != null && !session.Closed) session.SendRoute(RoomRoute());
            }
            catch (Exception e) { RallyLog.Error("stage load failed: " + e); Say("Could not load that stage: " + e.Message, 6f); }
        }

        /// <summary>
        /// CHOOSE ROUTE (web template): the Leaflet map with the place search, MY ROUTES and the national tourist routes on one
        /// screen; opens on the current start/finish with the stage line drawn.
        /// </summary>
        void OpenMap() => OpenMap(null, null);

        /// <param name="bird">MY BIRDS' SHOW ON MAP: the place a bird was seen, marked and in the middle; null: none</param>
        void OpenMap(LatLon? bird, string birdName)
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer) { Say("CHOOSE ROUTE needs the web build", 3f); RallyLog.Info("map: the route screen (Leaflet map, MY ROUTES, tourist routes) only exists in the web build"); return; }
            mapOpen = true;
            // No START / FINISH pins from the car or the stage (owner 2026-12-09): S is the player's choice, kept between visits,
            // and FREE DRIVE asks for it when none is set. Only where the map should look.
            var o = new Dictionary<string, object>();
            var here = car != null ? Proj.ToLatLon(FloatingOrigin.ToUtm(car.State.Pos)) : link.A;
            if (router == null) CreateSources();   // nothing loaded yet (GameController.StartChoice.cs): the pins snap through the router
            o["center"] = new Dictionary<string, object> { { "lat", here.Lat }, { "lon", here.Lon } };
            o["cars"] = MapCars();   // GameController.MapCars.cs: the car icon (and friends') while driving; the map centres on it
            if (bird is LatLon b) o["bird"] = o["center"] = new Dictionary<string, object> { { "lat", b.Lat }, { "lon", b.Lon }, { "name", birdName } };
            BrowserDom.MapOpen(Json.Stringify(o));
            ShowRoutes();
            if (stage != null) BrowserDom.MapSetRoute(StageLineJson());
        }

        /// <summary>The stage line as [[lat, lon], …] JSON, every 8th sample, for the Leaflet maps.</summary>
        string StageLineJson()
        {
            var pts = new List<object>();
            for (int i = 0; i < stage.Samples.Length; i += 8)
            {
                var ll = Proj.ToLatLon(new Utm33(stage.Samples[i].E, stage.Samples[i].N));
                pts.Add(new List<object> { Math.Round(ll.Lat, 5), Math.Round(ll.Lon, 5) });
            }
            return Json.Stringify(pts);
        }

        bool miniOpen;
        float nextMini;
        object miniStage;
        int miniStageSamples;

        /// <summary>K: the position map, a small OSM window (web template, Leaflet) that follows the car.</summary>
        void ToggleMiniMap()
        {
            if (Application.platform != RuntimePlatform.WebGLPlayer) { Say("The map needs the web build", 3f); RallyLog.Info("map: the OSM position map only exists in the web build"); return; }
            miniOpen = !miniOpen;
            if (miniOpen) { miniStage = null; nextMini = 0f; UpdateMiniMap(); BrowserDom.MiniOpen(); }
            else BrowserDom.MiniClose();
        }

        /// <summary>While the position map is open: the car's position and heading 5 times a second, the stage line when it changes.</summary>
        void UpdateMiniMap()
        {
            if (!miniOpen || car == null || Time.unscaledTime < nextMini) return;
            nextMini = Time.unscaledTime + 0.2f;
            if (stage != null && (!ReferenceEquals(stage, miniStage) || stage.Samples.Length != miniStageSamples))
            {
                miniStage = stage; miniStageSamples = stage.Samples.Length;
                BrowserDom.MiniSetRoute(StageLineJson());
            }
            ref var s = ref car.State;
            var f = CarSim.Forward(s.Yaw);
            var here = Proj.ToLatLon(FloatingOrigin.ToUtm(s.Pos));
            var ahead = Proj.ToLatLon(FloatingOrigin.ToUtm(s.Pos + new float3(f.x, 0f, f.y) * 20f));
            // Heading from two WGS84 points, so it is true north (not UTM grid north) on the OSM map.
            double heading = Math.Atan2((ahead.Lon - here.Lon) * Math.Cos(here.Lat * Math.PI / 180.0), ahead.Lat - here.Lat) * 180.0 / Math.PI;
            BrowserDom.MiniUpdate(here.Lat, here.Lon, heading);
        }

        void CloseMap() { mapOpen = false; BrowserDom.MapClose(); }

        /// <summary>Route map events: pins snap to the profile's nearest road within 1 km (stage.js snapToRoad), GENERATE and FREE DRIVE load the stage.</summary>
        async void OnMapEvent(string json)
        {
            var e = Json.ParseObject(json);
            if (e == null) return;
            string profileName = e.Str("profile") ?? "driving";
            try
            {
                switch (e.Str("ev"))
                {
                    case "pick":
                    {
                        int which = (int)e.Num("which", 0);
                        var p = new LatLon(e.Num("lat"), e.Num("lon"));
                        string label = which == 0 ? "Start" : "Finish";
                        if (profileName == "offroad") { BrowserDom.MapStatus($"{label} set where you picked."); break; }
                        var snap = await router.Nearest(p, Profile(profileName), 1000, cts.Token);
                        if (snap == null) { BrowserDom.MapStatus($"{label}: no {profileName} road within 1 km. Move the pin nearer a mapped road or trail."); break; }
                        var sp = snap.Value;
                        pinRoads[which == 0 ? 0 : 1] = sp.Name;
                        BrowserDom.MapSetPin(which, sp.Point.Lat, sp.Point.Lon);
                        string road = string.IsNullOrEmpty(sp.Name) ? "the road" : sp.Name;
                        BrowserDom.MapStatus($"{label} snapped {sp.DistanceM:0} m onto {road}." + (which == 0 ? " Now click the FINISH, or FREE DRIVE HERE." : " GENERATE ROUTE when ready."));
                        RallyLog.Info($"map: {label} snapped {sp.DistanceM:0} m onto {road}");
                        break;
                    }
                    case "generate":
                    {
                        var a = e.Obj("start"); var b = e.Obj("finish");
                        if (a == null || b == null) break;
                        if (profileName == "offroad") { BrowserDom.MapStatus("Off-road routing is not in the Unity build yet: pick driving, cycling or foot."); break; }
                        saveAsName = TypedName(e.Str("name")) ?? NamedRoute(e.Arr("names"));     // a typed name, or made from START / FINISH names: kept in MY ROUTES once routed
                        pickedName = saveAsName; pickedAt = new LatLon(a.Num("lat"), a.Num("lon"));   // the start screen's route button
                        CloseMap();
                        await LoadStage(ShareLinks.Osrm(new LatLon(a.Num("lat"), a.Num("lon")), new LatLon(b.Num("lat"), b.Num("lon")), profileName));
                        break;
                    }
                    case "free":
                    {
                        var a = e.Obj("start");
                        if (a == null) break;
                        pickedName = TypedName(e.Str("name")); pickedAt = new LatLon(a.Num("lat"), a.Num("lon"));
                        CloseMap();
                        await LoadStage(ShareLinks.Drive(new LatLon(a.Num("lat"), a.Num("lon"))));
                        break;
                    }
                    case "save":
                    {
                        var a = e.Obj("start"); var b = e.Obj("finish");
                        if (a == null || b == null) break;
                        if (profileName == "offroad") { BrowserDom.MapStatus("Off-road routes cannot be saved yet: pick driving, cycling or foot."); break; }
                        await SaveRouteFromMap(new LatLon(a.Num("lat"), a.Num("lon")), new LatLon(b.Num("lat"), b.Num("lon")), profileName, e.Arr("names"), TypedName(e.Str("name")));
                        break;
                    }
                    case "route":
                    {
                        string id = e.Str("id");
                        switch (e.Str("action"))
                        {
                            case "drive": CloseMap(); DriveSavedRoute(id, e.Get("reverse") is true); break;
                            case "rename": RenameSavedRoute(id, e.Str("name")); break;
                            case "delete": DeleteSavedRoute(id); break;
                            case "line": ShowSavedLine(id); break;   // a click on the row: its saved line on the map
                        }
                        break;
                    }
                    case "tourist": CloseMap(); DriveTouristRoute(e.Str("id"), e.Get("reverse") is true); break;
                    case "sight":   // DRIVE THERE on one of the sights: a spot (drive= and at=) on the road to it
                    {
                        string query = e.Str("query");
                        if (ShareLinks.ParseState(query).At is not ShareLinks.Spot at) break;
                        pickedName = "to " + e.Str("name"); pickedAt = at.Pos;
                        CloseMap();
                        await LoadStage(query);
                        break;
                    }
                    case "friend": await FriendRouteAction(e.Str("action"), e.Str("id"), e.Get("reverse") is true); break;   // GameController.RouteShare.cs
                    case "swap": (pinRoads[0], pinRoads[1]) = (pinRoads[1], pinRoads[0]); break;   // ⇄ swapped START and FINISH
                    case "close": mapOpen = false; break;
                    case "hide": SaveResume(); break;   // GameController.Resume.cs: the page is hidden, the phone may drop it
                    case "miniClose": miniOpen = false; break;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { BrowserDom.MapStatus("Routing failed: " + ex.Message); RallyLog.Warn("map: " + ex.Message); }
        }

        static RouteProfile Profile(string name) => name == "cycling" ? RouteProfile.Cycling : name == "foot" ? RouteProfile.Foot : RouteProfile.Driving;

        async Task RefreshCacheInfo()
        {
            if (cache == null || Hud == null) return;
            try
            {
                lastCacheStats = await cache.Stats();
                ShowCacheLine();   // GameController.Cache.cs
            }
            catch (Exception e) { cacheLine = e.Message; ShowCacheButtons(); }   // GameController.Cache.cs: the SETTINGS > LOCAL CACHE note
        }

        /// <summary>main.js debug window: where the car is, what it stands on, frame rate and streaming.</summary>
        // DebugText, COPY / F9 and the panel's place: GameController.Debug.cs.

        #endregion

        #region Friends (Rally.Net)

        bool roomHooked;

        /// <summary>Friends panel: open a room; the code is shown in the status line.</summary>
        public async void HostRoom()
        {
            if (RoomRefusedByGps()) return;
            Session s = null;
            try
            {
                NewSession(true);
                s = session;
                ShowRoom("");
                string code = await s.Host();
                Say($"ROOM {code}", 10f);
            }
            catch (Exception e) { RoomFailed(s, e.Message); }
        }

        /// <summary>Friends panel: join a room by its code; the grid slot moves the car back on the start line.</summary>
        public async void JoinRoom(string code)
        {
            if (RoomRefusedByGps()) return;
            Session s = null;
            try
            {
                NewSession(false);
                s = session;
                ShowRoom("");
                await s.Join(code);
            }
            catch (Exception e) { RoomFailed(s, e.Message); }
        }

        /// <summary>
        /// HOST or JOIN failed: the reason on the status line and in the TEAM popup, and a session that never got a room is closed
        /// (no TEAM 1, no code for a room that does not exist; 2026-12-18). Nothing when the player left or started another meanwhile.
        /// </summary>
        void RoomFailed(Session s, string why)
        {
            if (s != null && (s != session || s.Closed)) return;
            if (s != null && (s.IsHost ? string.IsNullOrEmpty(s.Code) : TeamStatus.StateOf(s) == RoomState.Joining)) s.Close();
            ShowRoom(why);
            Say(why, 6f);
        }

        void NewSession(bool host)
        {
            StopGps("IN A ROOM: STOPPED FOLLOWING YOUR GPS");   // an invite answered late or a way back into a room: HOST and JOIN refuse before this (GameController.Gps.cs)
            LeaveRoomSky();   // GameController.RoomSky.cs
            session?.Close();
            mySlot = -1;
            session = new Session(playerName, kindName) { IsHost = host };   // before SendRoute below: a room hosted from a loaded stage keeps it for its guests
            session.Status += m => { Say(m, 5f); ShowRoom(m); RallyLog.Info("friends: " + m); };
            session.Error += m => Say(m, 6f);
            session.SlotAssigned += OnSlot;
            session.Route += OnRoomRoute;
            session.Go += ScheduleGo;
            session.ResultsChanged += () => { if (session.Results.Count > 0) ShowRoom(session.Leaderboard()); };
            session.PathChanged += (id, kind) => ShowRoom($"{(session.Peers.TryGetValue(id, out var p) ? p.Name : id)}: {Session.PathLabel(kind)}");
            session.TopTenReceived += OnTopTenReceived;   // GameController.TopTen.cs
            session.PeerJoin += (id, name) => SendTopTen();
            session.RoutesReceived += OnRoutesReceived;   // GameController.RouteShare.cs
            session.BumpReceived += OnBump;               // GameController.CarContact.cs
            session.SkyReceived += OnRoomSky;             // GameController.RoomSky.cs: a guest takes the host's time and weather
            WireDoor(host);                               // GameController.Team.cs: knock, LET IN / NO, REMOVE
            carContacts.Clear();
            session.PeerJoin += (id, name) => SendMyRoutes();
            friendRoutes.Clear(); ShowFriendRoutes();
            session.PeerLeave += (id, reason) => { if (reason == "timeout") Say("A player dropped (no answer for 5 s)", 4f); };
            if (!roomHooked) { roomHooked = true; flow.PhaseChanged += OnRoomPhase; }
            if (Ghosts != null) Ghosts.Session = session;
            if (host && world != null && !(hereFix && !hereSettled)) session.SendRoute(RoomRoute());   // a located start: once its road spot is set (LoadHere sends it)
        }

        void ShowRoom(string text) => Hud?.ShowRoomStatus(text);

        /// <summary>The share-link query of the stage we are on: what a guest needs to rebuild the identical stage.</summary>
        string CurrentQuery() => QueryOf(link);

        static string QueryOf(in ShareLinks.Link link) => link.Kind switch
        {
            ShareLinks.Kind.Osrm => ShareLinks.Osrm(link.A, link.B, link.Profile),
            ShareLinks.Kind.Demo => ShareLinks.Demo(link.A, link.B),
            ShareLinks.Kind.Endless => ShareLinks.Endless(link.Seed, link.A),
            _ => ShareLinks.Drive(link.A),
        };

        Dictionary<string, object> RoomRoute()
        {
            session?.SetStageName(link.Kind == ShareLinks.Kind.Osrm ? RouteNameNow() : link.Kind == ShareLinks.Kind.Endless ? "An endless stage" : "Free drive");   // for the invite card
            return new Dictionary<string, object> { { "kind", link.Kind.ToString().ToLowerInvariant() }, { "query", CurrentQuery() }, { "seed", (double)link.Seed } };
        }

        /// <summary>A stage arrived over the room: load it; the host also relays a guest's pick to everyone else and starts the countdown together.</summary>
        async void OnRoomRoute(Dictionary<string, object> r, string from)
        {
            // Only the stage is taken from what came: read as a share link and written anew, so no setting, room or address comes with it.
            string query = ShareLinks.Parse(r.Str("query")) is ShareLinks.Link asked ? QueryOf(asked) : null;
            if (query == null) { Say("The other player's game sent a stage this build cannot load", 6f); return; }
            try
            {
                await LoadFromQuery(query);
                if (session != null && session.IsHost) { session.SendRoute(RoomRoute(), from); flow.Restart(); }
                SendTopTen();   // the new route's list to the room (GameController.TopTen.cs)
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Say(e.Message, 6f); }
        }

        /// <summary>Host: a countdown that starts here starts everywhere; a finish goes on the board.</summary>
        void OnRoomPhase(Phase p)
        {
            if (session == null || session.Closed) return;
            if (p == Phase.Countdown && session.IsHost) session.SendGo(PeerBridge.NowMs + flow.Countdown * 1000);
            if (p == Phase.Finished && !flow.Retired && !flow.FreeDrive) session.SendResult(flow.StageTime * 1000, flow.PenaltyTime * 1000);
        }

        /// <summary>Guest: the countdown ends at <paramref name="localAtMs"/>, so it starts 3 s before (the host's own countdown is already running).</summary>
        async void ScheduleGo(double localAtMs)
        {
            if (session == null || session.IsHost) return;
            double delay = localAtMs - GameFlow.CountdownSeconds * 1000 - PeerBridge.NowMs;
            if (delay > 0) await Task.Delay(TimeSpan.FromMilliseconds(delay));
            if (session == null || session.Closed || car == null) return;
            Restart();
        }

        /// <summary>
        /// Rebuild the world from a share-link query (the boot path, and a stage handed over in a room):
        /// link → sources → world around the start → route → car → systems. Tears the previous stage down first.
        /// </summary>
        int loadGeneration;
        float loadStarted;

        /// <param name="go">START ENGINE was pressed for this load (GameController.StartChoice.cs): the countdown starts once it is ready</param>
        public async Task LoadFromQuery(string query, bool here = false, bool go = false)
        {
            int gen = loadGeneration + 1;   // LoadWorld's
            try { await LoadWorld(query, here, go); }
            catch (Exception e) when (gen == loadGeneration && !(e is OperationCanceledException))
            {
                LoadFailed(here ? StartChoice.WithoutSpot(query) : query, e);   // GameController.StartChoice.cs
                throw;
            }
        }

        async Task LoadWorld(string query, bool here, bool go)
        {
            string named = here ? "free drive where you are" : query;   // a located start never puts its coordinates in the LOG
            RallyLog.Info($"stage: loading {named}");
            loadStarted = Time.realtimeSinceStartup; startSteps.Clear();
            loadWait = "making the world";
            int gen = ++loadGeneration;
            if (!here) StopGps(null);              // another stage was picked (GameController.Gps.cs)
            pendingQuery = null;
            flow.Reload();
            finishedStage = null;
            if (go) flow.StartEngine();
            Teardown();
            // The old world's atlases, meshes and objects are destroyed at the end of this frame (Destroy): build the new one
            // after that, or both worlds' texture arrays (~140 MB of CPU copies in WebGL) were alive at once and every stage
            // load grew the wasm heap (WebGL OOM, 2026-11-23).
            await Task.Yield();
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            await TreeKindsHere(gen);              // GameController.TreeKinds.cs: a PC's ten kinds of trees more
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            link = ShareLinks.Parse(query) ?? new ShareLinks.Link(ShareLinks.Kind.Free, DefaultStart, default, "driving", 0);
            anchor = Proj.ToUtm(link.A);
            startHere = here || ShareLinks.StartsHere(query); hereFix = here; hereSettled = false;   // GameController.StartHere.cs
            ApplyLinkState(query);                 // GameController.Share.cs: car, gearbox, sliding, camera, sound and at= from the link (this visit only)
            WantCar(ChosenCar);                    // the car's file on its way while the world loads
            FloatingOrigin.Set(startArea);         // the start pin (or the link's at=) is the scene origin until the car has driven 2 km
            PlaceSun(query);                       // the real sun at the start point for the TIME choice (GameController.Time.cs)
            var linkTyres = WinterRoads.FromQuery(query);   // a link's tyres win over the saved choice (like its time)
            if (linkTyres != null) tyres = linkTyres.Value;
            nextWinter = 0f;                       // the winter road of the new start at once (GameController.Settings.cs)
            long tLoad = FrameProbe.Start();
            CreateSources();
            FrameProbe.Next("load.sources", ref tLoad);
            PlaceWeather(query);                   // the WEATHER choice (a link's w= wins) and the forecast there, through the cache (GameController.Weather.cs)
            FrameProbe.Next("load.weather", ref tLoad);
            CreateWorld();
            ApplyPhoneBudget();                    // GameController.PhoneBudget.cs
            world.Scheduler.FineHold = StartFineRadius;   // 1 m terrain only round the start pin until the car is placed (the rest fades in after)
            FrameProbe.Stop("load.world", tLoad);
            BrowserDom.LoaderText("Fetching terrain…");
            status = "LOADING TERRAIN";
            // A newer load (a route picked on the map, a room stage) may start while this one waits: only the newest goes
            // on, else both placed a car at the start (two cars drawn, 2026-11-22). loadWait names the wait for the load lines (LogLoadProgress).
            roadsideWaits = true;                  // GameController.RoadsideWinter.cs
            loadWait = "the ground at the start";
            await WaitUntil(() => gen != loadGeneration || world.IsLoaded(float2.zero));   // the car waits only here (CONVENTIONS / stream.js)
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            loadWait = "the roads of the start tiles";
            await WaitUntil(() => gen != loadGeneration || StartRoadsArrived(), 20f);       // roads of the start tiles (Overpass may be slow or down)
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            loadWait = "the start tile's roads drawn";
            await WaitUntil(() => gen != loadGeneration || StartRoadsShown(), 15f);         // and drawn: shown once the neighbours' are (ShowRoads)
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            loadWait = "the route";
            await CreateRoute();
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            PlanResume();                          // GameController.Share.cs: the car's pose at the link's at=
            // The start buffer (GameController.Streaming.cs): the route's first metres the measured rates ask for, and the tiles
            // around the start, ground and roads drawn; the stream builds the rest while driving. The car is placed after it.
            waitingForBuffer = true;
            status = "BUILDING THE ROAD AHEAD";
            loadWait = "the start buffer";
            await WaitUntil(() => gen != loadGeneration || StartBufferMet(), StartBufferTimeout);
            if (gen == loadGeneration && !StartTileDrawn())
            {
                loadWait = "the road under the car";   // never on bare ground, however slow the machine
                await WaitUntil(() => gen != loadGeneration || StartTileDrawn(), 240f);
            }
            waitingForBuffer = false;
            loadWait = "the last things before the car";
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            RallyLog.Info(StartBufferMet() ? (readyAhead >= startBuffer ? $"stream: start buffer met after {Time.realtimeSinceStartup - loadStarted:0.0} s: {StreamReport()}"
                    : FormattableString.Invariant($"stream: starting after {Time.realtimeSinceStartup - loadStarted:0.0} s with {readyAhead:0} m of the {startBuffer:0} m buffer ready: nothing more was loading for {StreamIdleSeconds:0} s (the soft top speed keeps the car in the ready road): {StreamReport()}")): $"stream: start buffer not met in {StartBufferTimeout:0} s, starting anyway: {StreamReport()}");
            world.Scheduler.FineHold = float.PositiveInfinity;   // the 1 m tiles of the route now, fading in (StartFineRadius)
            roadsideWaits = false;
            loadWait = "the car";
            await ChosenCarFile();
            float carsAsked = Time.realtimeSinceStartup;
            await WaitUntil(() => gen != loadGeneration || OpponentCarsHere() || Time.realtimeSinceStartup - carsAsked > OpponentCarsWaitS);
            loadWait = "the snow banks at the start";
            await WaitUntil(() => gen != loadGeneration || roadside == null || !roadside.Lacks(startArea, 50), 5f);
            loadWait = "the car put on the road";
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            SpawnCar();
            PlaceAtResume();
            PlaceInLane();     // a route driven alone: the right-hand lane (GameController.Assist.cs)
            BeginEarlyCap();                       // GameController.Streaming.cs: a short start (NEAR) holds the car to the ready road
            PlaceOnGrid();                         // in a room: our grid slot (GameController.CarContact.cs)
            LogStartSpot();                        // GameController.StartHere.cs: on a car road, clear of houses and solids
            WireSystems();
            await DrawnWithTheCar();               // GameController.StartChoice.cs
            if (gen != loadGeneration) { RallyLog.Info($"stage: {named} superseded by a newer stage"); return; }
            StartDone();
            BrowserDom.LoaderHide();
            DropBackdrop();   // GameController.StartChoice.cs
            status = "";
            if (flow.StartWanted) { if (audio != null) audio.Started = true; RallyLog.Info("start: the engine starts (START ENGINE was pressed while loading)"); RallyLog.Info("start: texture formats " + TexturesText()); }
            flow.WorldReady();
            _ = RefreshCacheInfo();
            StartCacheSweep();   // GameController.Cache.cs: old versions' entries, once a session, in the background
            ResumeDownloads();
            if (session != null) car.Frozen = flow.Phase != Phase.Racing;   // a reload mid-room: the phase did not change, so OnPhase did not run
        }

        /// <summary>
        /// The route may be chosen once the road answer of every coarse tile within <see cref="EndlessStartRadius"/>
        /// of the start has been applied. Waiting for "any roads" let a neighbour tile that answered first decide
        /// the start, and the endless walk then found no road near the pin and fell back to free drive off the road.
        /// </summary>
        bool StartRoadsArrived(double r = EndlessStartRadius)   // a wider r: the free start's search for a road (GameController.StartHere.cs)
        {
            var lo = TileKey.At(TileKind.Coarse, startArea + new double2(-r, -r));
            var hi = TileKey.At(TileKind.Coarse, startArea + new double2(r, r));
            for (int j = lo.J; j <= hi.J; j++)
                for (int i = lo.I; i <= hi.I; i++)
                {
                    var key = new TileKey(TileKind.Coarse, i, j);
                    if (key.RectDistance(startArea) <= r && !roads.HasTile(key)) return false;
                }
            return true;
        }

        /// <summary>The start tile's ribbon is shown (or it has none): the start screen opens on drawn roads.</summary>
        bool StartRoadsShown()
        {
            var key = TileKey.At(TileKind.Coarse, startArea);
            if (!overlays.TryGetValue(key, out var d) || !d.RoadsIn) return false;
            ShowRoads();   // also notices the carve being done
            return !ribbons.TryGetValue(key, out var go) || go == null || go.activeSelf;
        }

        void Teardown()
        {
            if (world == null) return;
            FloatingOrigin.Rebased -= OnRebased;
            flow.PhaseChanged -= OnPhase;
            foreach (var key in new List<TileKey>(ribbons.Keys)) DropRibbon(key);
            roadsShown.Clear(); roadsInSince.Clear(); roadsCarved.Clear();
            foreach (var key in new List<TileKey>(bridgeObjects.Keys)) DropBridges(key);
            foreach (var key in new List<TileKey>(medianObjects.Keys)) DropMedians(key);
            foreach (var key in new List<TileKey>(tunnelObjects.Keys)) DropBridges(key);
            results.Clear(); activeOverlay = null; overlays.Clear(); waitedFor.Clear(); loaderLine = null; loadCheckAuto = false; loadCheckSince = -1f; Hud?.HideLoadCheck();
            foreach (var v in actorViews.Values) Destroy(v.gameObject);
            actorViews.Clear();
            actors = null;
            ClearPeople(); peopleRoads = null;   // GameController.People.cs
            DisposeOpponents();   // GameController.Opponents.cs
            DisposeOtherDust();   // GameController.RoadGrit.cs
            DisposeTraffic();   // GameController.Traffic.cs
            trafficAsked = false;
            DisposeRoadworks();   // GameController.Roadworks.cs: before the layers its signs and lights stand in
            if (car != null) Destroy(car.gameObject);
            car = null; audio = null; tunnelShade = null; carLamps = null; carEffects = null;
            signs?.Dispose(); signs = null;
            lights?.Dispose(); lights = null;
            DisposeSpeedCameras();   // GameController.SpeedCameras.cs
            DisposeTrains();   // GameController.Trains.cs
            DisposeBorder();   // GameController.Border.cs
            trafficSignals?.Dispose(); trafficSignals = null;
            verges?.Dispose(); verges = null;
            DisposeScenery();
            roadside?.Dispose(); roadside = null;
            arrow?.Dispose(); arrow = null;
            gate?.Dispose(); gate = null; gateTimer = 0f;   // its root is under the world's: before the world goes
            world.Dispose();
            world = null; roads = null; stage = null; route = null; walk = null; edges = null; turns = null;
            stagePoints.Clear(); sectorEnds.Clear(); prefetchPath.Clear(); lastSector = 0; prefetchAt = float.NegativeInfinity;
            estimated = behind = waitingForBuffer = false; carveMsSeen = 0;
            governor.Reset(); EndCap(); earlyOn = false; earlyCap = float.PositiveInfinity; capEpisodes = loadStops = 0; capSeconds = 0f; lowestCap = float.PositiveInfinity; stoppedForLoad = false;   // the rates stay: the next stage starts from them
        }

        /// <summary>Our grid slot from the host (join order): the car to it behind the start line (Net/StartGrid, GameController.CarContact.cs).</summary>
        int mySlot = -1;

        void OnSlot(int slot)
        {
            mySlot = slot;
            if (car == null) return;
            var p = StartHere();
            car.ResetTo(p.XZ, p.Yaw);
            PlaceOnGrid();
        }

        /// <summary>
        /// The wire frame is the JS local projection: metres from the stage anchor, x east, y up, z south,
        /// yaw 0 = south and π/2 = east. UTM is x east / N north, Unity yaw 0 = north, so z and yaw flip.
        /// </summary>
        StatePacket Packet(ref CarState s, float carS)
        {
            var d = FloatingOrigin.ToUtm(s.VisualPos).Minus(anchor);
            myPacket = new StatePacket
            {
                X = d.x, Y = s.VisualPos.y, Z = -d.y, Yaw = math.PI - s.Yaw, Pitch = s.Pitch, Roll = s.Roll, Speed = s.Speed, Kind = kindName, Name = session.Name,
                Vx = s.Vel.x, Vz = -s.Vel.y, YawRate = -s.YawVel,   // for the others' guess of where we are by the time it arrives (GhostTrack)
                // TEAM (GameController.Team.cs): health, metres along a stage with a finish, learner mode
                Health = Mathf.RoundToInt((1f - Mathf.Clamp01(car.Damage)) * 100f),
                StageM = stage != null && walk == null ? (int)math.max(0f, carS) : (int?)null,
                Learner = learner,
            };
            myPacketSet = true;
            return myPacket;
        }

        (Vector3 position, Quaternion rotation) WireToWorld(GhostPose p)
        {
            var w = FloatingOrigin.ToWorld(anchor + new double2(p.X, -p.Z), (float)p.Y);
            if (p.Predicted && world != null)
            {
                float2 from = FloatingOrigin.ToWorldXZ(anchor + new double2(p.FromX, -p.FromZ));
                if (world.IsLoaded(w.xz) && world.IsLoaded(from))
                    w.y = (float)GhostTrack.OnGround(p.Y, world.HeightAtLevel(w.xz, (float)p.Y - 1f), p.FromY, world.HeightAtLevel(from, (float)p.FromY - 1f));   // the layer (deck, tube) the car itself would read
            }
            return ((Vector3)w, Quaternion.Euler((float)(p.Pitch * Mathf.Rad2Deg), (float)((math.PI - p.Yaw) * Mathf.Rad2Deg), (float)(p.Roll * Mathf.Rad2Deg)));
        }

        #endregion
    }
}
