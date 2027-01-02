using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// SETTINGS > DETAIL RANGE: NEAR (1 KM) / FULL (owner 2026-12-17, tasks/plan_20261216_phone_memory.md). The full world keeps
    /// every coarse tile out to 7 km with its roads, houses, signs, lights and scenery: at the Oslo start the wasm heap passed
    /// 1.3–3.5 GB and iOS killed the tab. NEAR keeps the streamed tiles (and with them every road, house, sign, light, pole,
    /// barrier, boat and scenery object) to ~0.65 km round the car and the view ring to ~1.05 km, ~0.4 km further ahead at speed (TileScheduler.Budget
    /// = <see cref="NearScale"/>); past them the far terrain (FarTerrain: heights, colour by height, slope and latitude, fog) and the
    /// sea plane go on to the full view distance. NEAR also keeps fewer road regions and map cells, no idle road network, sign
    /// meshes only within 250 m. FULL is the desktop world. Default: NEAR on iPhone / iPad / Android and after a start that died (the
    /// template's <c>rally.safeStart</c>), FULL elsewhere; a choice in SETTINGS is kept (<c>rally.detail</c>), a link's
    /// <c>&amp;detail=near|full</c> wins for that visit (<c>&amp;budget=phone|full</c>, the older name, too). A start that died
    /// is NEAR whatever was chosen. Switching applies at once: the rings shrink (far tiles dropped) or grow (loaded).
    /// </summary>
    public sealed partial class GameController
    {
        public const float NearScale = 0.15f;
        /// <summary>NEAR in a heavy town (<see cref="PhoneRingTick"/>): streamed tiles to ~0.44 km round the car and the view ring to ~0.7 km. There the houses hide what lies
        /// further off, and a dense Oslo tile holds some 25 MB in the game's heap and as much on the graphics side (2026-12-27: an older phone's page has 1 GB in all).</summary>
        public const float NearTight = 0.10f;
        /// <summary>Managed MB in use from which NEAR is tight, and under which it opens again.</summary>
        const int TightFrom = 220, OpenUnder = 165;
        bool ringTight; float nextRing;
        /// <summary>A world made in NEAR has texture arrays for this many coarse and fine tiles (TileWorld: 96 and 32; 0.8 MB of GPU memory a coarse one).
        /// At most 8 coarse tiles are alive in NEAR on a winding stage at 180 km/h, 17 at <see cref="SmallWorldScale"/> (PhoneBudgetTests; 48 until 2026-12-27).</summary>
        public const int NearCoarseSlices = 24, NearFineSlices = 16;
        /// <summary>FULL chosen in SETTINGS in a world made in NEAR: the rings its arrays hold; the whole range at the next start.</summary>
        public const float SmallWorldScale = 0.4f;
        /// <summary>NEAR: coarse tiles per road region side (RoadNetwork.RegionTiles).</summary>
        public const int NearRegionTiles = 1;
        /// <summary>NEAR: road networks kept (a tile is built from nine). Fewer, and a winding road builds some of them twice (counted on simulated drives of 30 km:
        /// 0 again with 16, 8 with 14, 27 with 12; held by the live tiles, as until 2026-12-27, 2).</summary>
        public const int NearNetworks = 16;
        /// <summary>NEAR: managed MB the streaming may allocate per frame (WorkBudget.FrameAllocBytes).</summary>
        public const long NearFrameAllocMB = 6;
        /// <summary>Signs drawn out to 400 m instead of 1 km (a town tile holds 3 000–7 000 plates, ~40 k vertices per 128).</summary>
        const double SignScale = 0.4;
        /// <summary>NEAR: only sign chunks (up to 128 posts) centred within this of the car get a mesh (SignLayer.ChunkRadius).</summary>
        const double SignChunkRadius = 250;
        const string DetailKey = "rally.detail";
        bool nearDetail, safeStart, safeSaid;

        /// <summary>NEAR or not for this visit and why: pure, for tests. <paramref name="stored"/>: the SETTINGS choice ("near" / "full" / null).</summary>
        public static (bool near, string why) DetailFor(string query, string userAgent, bool touch, bool safe, string stored)
        {
            query ??= ""; userAgent ??= "";
            if (query.Contains("detail=full") || query.Contains("budget=full")) return (false, "link");
            if (query.Contains("detail=near") || query.Contains("budget=phone")) return (true, "link");
            if (safe) return (true, "the last start stopped");
            if (stored == "near") return (true, "settings");
            if (stored == "full") return (false, "settings");
            // Android phones and tablets too (2026-12-19: a Samsung phone in FULL on an 85 km stage held 48 coarse tiles and a
            // 2959 MB wasm heap; tasks/plan_20261219_android_heap.md).
            return PhoneOf(userAgent, touch) is string os ? (true, os) : (false, "default");
        }

        /// <summary>"iOS" or "Android" for a phone or tablet, else null (iPadOS says it is a Mac, but has touch).</summary>
        public static string PhoneOf(string userAgent, bool touch)
        {
            userAgent ??= "";
            if (userAgent.Contains("iPhone") || userAgent.Contains("iPad") || userAgent.Contains("iPod") || (userAgent.Contains("Macintosh") && touch)) return "iOS";
            return userAgent.Contains("Android") ? "Android" : null;
        }

        static string UserAgent() => BrowserDom.PageInfo().Split('\t') is var p && p.Length > 2 ? p[2] : "";

        void ChoosePhoneBudget(string query)
        {
            safeStart = BrowserDom.LocalGet("rally.safeStart") == "1";
            var (near, why) = DetailFor(query, UserAgent(), BrowserDom.TouchUi(), safeStart, BrowserDom.LocalGet(DetailKey));
            nearDetail = near;
            farRoads = query.Contains("farroads=1");
            Clipmap.FarBands = QueryValue(query, "farbands") != "0";   // 0: to compare the frame time
            VegetationRenderer.NearAsked = VegetationRenderer.ParseReach(QueryValue(query, "nearwood")?.Replace("%2C", ","));   // to compare: the reach of the dense wood near the car, 0 none
            VegetationRenderer.Canopy = !query.Contains("canopy=0");   // to compare: closed wood in the tone of its crowns only from 450 m on
            if (query.Contains("gcint=0")) WebHeap.StartsOnly();
            if (int.TryParse(QueryValue(query, "gcroom"), out int room) && room <= 600) RallyLog.Info($"heap: {room} MB in one piece: {(WebHeap.Room(room) ? "yes" : "refused")}");
            if (near) WebHeap.SmallSteps();
            RibbonMesh.LetGo = !query.Contains("mem=0");
            Unpacker.Wanted = !near;   // the worker's memory
            // The car's skins of 2048 at 1024 (Editor/CarSkinTextures puts them in the group): the top step is left out when the car file is read, not made and dropped.
            var topStep = new TextureMipmapLimitSettings { limitBiasMode = TextureMipmapLimitBiasMode.OffsetGlobalLimit, limitBias = near ? 1 : 0 };
            QualitySettings.SetTextureMipmapLimitSettings("CarSkins", topStep);
            QualitySettings.SetTextureMipmapLimitSettings("Trees", topStep);   // bark and leaves (TreeBuilder): 256 dots across instead of 512, the same to the eye from the car
            SignAtlas.Small = near; SignAtlas.Density = near ? SignAtlas.PhoneDensity : 1f;   // like the road regions: a switch in SETTINGS takes it at the next start
            // NEAR: road regions of 1 coarse tile (≈ 2 km) instead of 3 (≈ 6 km): the start decodes and builds ~1/4 of the roads
            // (the wasm heap keeps that peak). Set once here, before any region; a switch in SETTINGS takes it at the next start.
            RoadNetwork.RegionTiles = near ? NearRegionTiles : 3;
            RoadGraph.Strips = near && !query.Contains("strips=0");
            RallyLog.Info($"detail range: {(near ? "NEAR" : "FULL")} ({why}), road regions {RoadNetwork.RegionTiles} tiles");
            if (Hud != null) ShowRaceChoice();   // OPPONENTS: at most 3 on this budget (GameController.Opponents.cs)
        }

        void ApplyPhoneBudget()
        {
            Clipmap.Rings = Clipmap.RingsFor(nearDetail, QualityLadder.Current);
            NatureLook.Phone = nearDetail; NatureLook.Apply(); QualityLadder.Phone = nearDetail; Style?.ApplyShadows(); Style?.ApplyAntialiasing(MainCamera);
            if (world != null) world.Scheduler.Budget = nearDetail ? ringTight ? NearTight : NearScale : world.CoarseAtlas.Slices < TileWorld.CoarseSlices ? SmallWorldScale : 1f;
            if (roads != null) { roads.KeepIdle = nearDetail ? NearNetworks : RoadGraph.KeepNetworks; roads.HoldBuilt = !nearDetail; }
            if (signs != null) { signs.RadiusScale = nearDetail ? SignScale : 1; signs.ChunkRadius = nearDetail ? SignChunkRadius : 0; }
            if (scenery != null) scenery.PhoneBudget = nearDetail;   // fewer headstones (Cemeteries.DrawBudget)
            RibbonMesh.KeepScratch = nearDetail ? 1 : 2;   // NEAR: one scratch reused by one build at a time (not a new one grown per tile)
            RibbonMesh.MaxActiveBuilds = nearDetail ? 1 : 0;
            // NEAR: at most this much managed garbage per frame from the streaming (WorkBudget.FrameAllocBytes; the start's heap peak).
            WorkBudget.HeapUsed = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong;
            WorkBudget.FrameAllocBytes = nearDetail ? NearFrameAllocMB << 20 : 0;
            ChunkRoom.Kept = nearDetail ? 48 : 256;
            // 8, though a tile where four cells of 8 km meet asks for 16 files and reads them from the store again and again (59 MB over 12 km). With 16 kept (18 MB) the page was no smaller, the browser cleared up
            // less often, and the game's heap held 18 MB more (two pairs, 2026-12-31).
            BundleSource.CellsKept = nearDetail ? 8 : BundleSource.MaxCells;
            if (roadGround != null) roadGround.KeepTiles = nearDetail ? RoadGround.NearKeep : RoadGround.Keep;
            if (roadRegions != null) roadRegions.KeepRegions = nearDetail ? (RoadRegions.Tiles == 1 ? 16 : 6) : RoadRegions.Keep;
            if (safeStart && !safeSaid) { safeSaid = true; Say("SAFE START: THE LAST START STOPPED, SO DETAIL RANGE IS NEAR", 10f); }
        }

        /// <summary>NEAR: beyond this from the car (m), and from where it is within half a minute at its speed, a tile's roads are strips (<see cref="FarRoadMesh"/>); on the route they are in full this far ahead.</summary>
        const double FarRoadsFrom = 400, FullOnRoute = 1500;
        /// <summary><c>&amp;farroads=1</c> in a link, a trial until it has been looked at (2026-12-28).</summary>
        bool farRoads;
        float nextFarRoads;

        bool FarRoads(TileKey key)
        {
            if (!nearDetail || !farRoads) return false;
            var at = CarOrStart;
            if (key.RectDistance(at) < FarRoadsFrom || world.Scheduler.RouteDistance(key) < FullOnRoute) return false;   // no route: NaN
            if (car == null) return true;
            var ahead = StreamGovernor.AheadPoint(at, car.State.Yaw, car.State.Speed).Minus(at);
            for (double t = 0.5; t <= 2; t += 0.5) if (key.RectDistance(at + ahead * t) < FarRoadsFrom) return false;
            return true;
        }

        /// <summary>Twice a second: tiles the car comes near get their road surface in full.</summary>
        void FarRoadsTick()
        {
            if (!farRoads || world == null || Time.unscaledTime < nextFarRoads) return;
            nextFarRoads = Time.unscaledTime + 0.5f;
            foreach (var kv in overlays)
                if (kv.Value.FarRuns != null && kv.Value.RoadsIn && (kv.Value.Pending & OverlayData.Surface) == 0 && !FarRoads(kv.Key)) { kv.Value.Pending |= OverlayData.Surface; QueueOverlay(kv.Key, kv.Value); }
        }

        /// <summary>Every second: NEAR's rings by the managed heap in use, with a wide gap between closing and opening (no tile comes and goes).</summary>
        void PhoneRingTick()
        {
            if (!nearDetail || world == null || car == null || Time.unscaledTime < nextRing) return;
            nextRing = Time.unscaledTime + 1f;
            long mb = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 20;
            bool tight = ringTight ? mb >= OpenUnder : mb > TightFrom;
            if (tight == ringTight) return;
            ringTight = tight;
            world.Scheduler.Budget = tight ? NearTight : NearScale;
            RallyLog.Info($"detail range: NEAR {(tight ? "drawn in, a heavy town" : "opened again")} ({mb} MB in use)");
        }

        /// <summary>NEAR: how far ahead (m) the route's tiles are held, by the managed heap in use: all of it up to 180 MB (country roads), less where the tiles are
        /// heavy, 1.5 km from 240 MB on (central Oslo held 8 tiles of 2 km, 3 or 4 of them only for the road up to 6 km ahead; 2026-12-27). At 50 km/h
        /// that is 108 s, about two tiles' work on a slow phone.</summary>
        public static float NearAhead(long usedBytes)
        {
            float t = math.saturate((usedBytes / 1048576f - 180f) / 60f);
            return math.lerp(MaxBuffer, 1500f, math.sqrt(t));
        }

        /// <summary>NEAR: tiles whose map data (houses, roads, signs …) may be in memory unbuilt at once. All of the tiles ahead had theirs decoded together and
        /// waiting: up to nine in central Oslo, 200 MB for half a minute, and the web heap keeps such a peak (2026-12-27).</summary>
        public const int NearOverlaysOpen = 3;
        /// <summary>A tile that has not got its data within this (s; a service that does not answer) holds nobody up.</summary>
        const float OverlayTurnWait = 45f;
        readonly List<TileKey> overlayTurns = new List<TileKey>();

        /// <summary>NEAR: waits until few enough tiles have unbuilt map data and no more urgent tile waits. False: the tile was dropped meanwhile.</summary>
        async Task<bool> OverlayTurn(TileKey key, CancellationToken ct)
        {
            if (!nearDetail) return true;
            overlayTurns.Add(key);
            try
            {
                while (world != null && nearDetail && !MyOverlayTurn(key))
                {
                    await Task.Yield();
                    ct.ThrowIfCancellationRequested();
                    if (world == null || !world.Tiles.ContainsKey(key)) return false;
                }
                return world != null;
            }
            finally { overlayTurns.Remove(key); }
        }

        bool MyOverlayTurn(TileKey key)
        {
            if (car != null && key.Equals(TileKey.At(TileKind.Coarse, CarOrStart))) return true;   // the road under the car waits for nobody
            int open = 0;
            foreach (var d in overlays.Values) if (d.Open && Time.realtimeSinceStartup - d.AskedAt < OverlayTurnWait && ++open >= NearOverlaysOpen) return false;
            var at = CarOrStart; var ahead = CarAhead();
            double mine = Urgency(key, at, ahead);
            foreach (var other in overlayTurns) if (!other.Equals(key) && Urgency(other, at, ahead) < mine) return false;
            return true;
        }

        /// <summary>SETTINGS > DETAIL RANGE: kept in localStorage, applied at once (signs built again in the new mode).</summary>
        void StepDetail()
        {
            nearDetail = !nearDetail;
            BrowserDom.LocalSet(DetailKey, nearDetail ? "near" : "full");
            signs?.DropAll();
            ApplyPhoneBudget();
            RallyLog.Info($"detail range: {(nearDetail ? "NEAR" : "FULL")} (settings)");
            Say(nearDetail ? "DETAIL RANGE: NEAR - ROADS, HOUSES AND SIGNS WITHIN ABOUT 1 KM" : world != null && world.CoarseAtlas.Slices < TileWorld.CoarseSlices
                ? "DETAIL RANGE: FULL - HALF NOW, THE REST AT THE NEXT START" : "DETAIL RANGE: FULL - LOADING THE WORLD OUT TO THE HORIZON", 4f);
        }

        string DetailNote() => nearDetail
            ? "roads, houses, signs and scenery within ~1 km (further ahead at speed); terrain and sea to the horizon. Less memory: phones"
            : "everything out to the horizon (up to 7 km). Needs much more memory";
    }
}
