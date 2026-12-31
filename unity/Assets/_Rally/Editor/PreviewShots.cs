using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Rally.Core;
using Rally.Gameplay;
using Rally.Presentation;
using Rally.Roads;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// Look-development screenshots without a human at the editor: opens the bootstrap scene, plays it with the fake
    /// sources or the live services, waits for the world and its forest, then moves the game camera to a few poses
    /// and saves PNGs — the chase view, a view across a hillside, an elevated view of the ground classes, one
    /// close-up of each species where the scatter actually put one, and a studio line-up of every species and LOD
    /// far below the world. The game camera itself is moved (the rig is paused) because the vegetation is culled
    /// against it.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewShots.Run [-previewLive] [-previewNoCompute] [-previewBench] [-previewQuery "?drive=59.65,6.35"] -previewOut DIR</c>
    /// (no -quit: the editor exits when the shots are saved; no -nographics: it has to render).
    /// <c>-previewBench</c> first measures frames at 1920×1080 at the chase, hillside, overview and forest-edge poses (3 s
    /// each) and over a 60 s ScriptedDriver drive: frame time avg / p95, batches, SetPass calls, triangles, tree instances
    /// drawn and GC bytes per frame, written to DIR/bench.txt. <c>-previewDrive SECONDS [-previewDriveKmh K]</c> skips the shots
    /// and only drives (a trace line per second, the car's <c>collision:</c> lines in the log); <c>-previewCar ID</c> picks the car (Garage ids:
    /// porsche, carrera, turbo930, volvo240, mv6, ranger, baja, type736, aventadorsvj, renault5, quattros1, testarossa, stratos), and a drive saves its last chase frame; <c>-previewExhaust</c> adds
    /// exhaust shots at idle and under full throttle; <c>-previewMud</c> skips the shots and instead launches the car from rest
    /// off road, on gravel, on asphalt and in shallow water near the start (side and chase frames 0.9 s and 2 m in, wheelspin and mud); <c>-previewRoadDebug</c> also logs the edge fit and water-on-road survey.
    /// <c>-previewTrees</c> adds the nearest birch and mountain birch from 30 m and 100 m, the densest birch stand near the car at eye
    /// height (15_birch_wood*) and a studio pair of both from 12 / 30 / 100 / 350 m at the LOD the renderer picks there (16_studio_birch_*).
    /// <c>-previewDamage</c> only shoots the car with a cooked engine, a leaking radiator and a flat front right tyre (bonnet
    /// smoke and steam, the sunk and leaning wheel): 18_damage_front / _wheel / _chase.
    /// <c>-previewSignalFlash</c> switches every dark traffic-signal plant's red flash on (tunnel shots; SignalCycle.FlashAllDark).
    /// </summary>
    public static partial class PreviewShots
    {
        static int W = 1280, H = 720;   // -previewSize WxH
        static string outDir, query, carId;
        static bool live, noCompute, bench, roadDebug;
        static float driveSecs, driveKmh;
        static bool raceSurvey;
        static double nextTrace, exhaustT0;
        static bool exhaust, mud, treeShots, damageShots; static bool houseShots;
        static string lookSpots, poseSpec, carAtSpec, treeSheetSpec; static bool natureShots, trainShots;
        static string[] blockedMirrors;
        static double blockUntil;
        static readonly Queue<string> mudRuns = new Queue<string>();
        static string mudRun;
        static double mudT0;
        static float2 mudSpot;
        static int step;
        static double waitUntil, started, treesSince; static int waitFrame;
        static readonly Queue<(string name, Action pose)> shots = new Queue<(string, Action)>();
        static RenderTexture rt;
        static string pending;
        static GameController game;
        static TileWorld world;
        static Camera cam;
        static bool oldOptionsEnabled, blurWasActive;
        static UnityEngine.Rendering.Universal.MotionBlur blur;
        static EnterPlayModeOptions oldOptions;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            live = Array.IndexOf(args, "-previewLive") >= 0;
            noCompute = Array.IndexOf(args, "-previewNoCompute") >= 0;
            bench = Array.IndexOf(args, "-previewBench") >= 0;
            roadDebug = Array.IndexOf(args, "-previewRoadDebug") >= 0;
            exhaust = Array.IndexOf(args, "-previewExhaust") >= 0;
            damageShots = Array.IndexOf(args, "-previewDamage") >= 0;
            mud = Array.IndexOf(args, "-previewMud") >= 0;
            treeShots = Array.IndexOf(args, "-previewTrees") >= 0;
            houseShots = Array.IndexOf(args, "-previewHouses") >= 0;
            SignalCycle.FlashAllDark = Array.IndexOf(args, "-previewSignalFlash") >= 0;
            lookSpots = Arg(args, "-previewLook");
            poseSpec = Arg(args, "-previewPoses");
            treeSheetSpec = Arg(args, "-previewTreeSheet");   // PreviewTreeSheet.cs: every tree for the owner's review sheet
            if (Arg(args, "-previewSize") is string size) { var wh = size.Split('x'); W = int.Parse(wh[0]); H = int.Parse(wh[1]); }
            natureShots = Array.IndexOf(args, "-previewViews") >= 0 || Array.IndexOf(args, "-previewSnaps") >= 0;   // Editor/PreviewNature.cs
            trainShots = Array.IndexOf(args, "-previewTrains") >= 0 || Array.IndexOf(args, "-previewTrainSurvey") >= 0;   // PreviewTrains.cs
            worksShots = Array.IndexOf(args, "-previewWorks") >= 0;   // PreviewWorks.cs: the roadworks site of &works=N, surveyed and shot
            timesSpec = Arg(args, "-previewTimes");   // PreviewTime.cs
            roadLookSpec = Arg(args, "-previewRoadLook");   // PreviewRoadLook.cs
            carAtSpec = Arg(args, "-previewCarAt");
            stageSpec = Arg(args, "-previewStage");
            seams = Array.IndexOf(args, "-previewSeams") >= 0;
            glide = Array.IndexOf(args, "-previewGlide") >= 0;
            minorSurvey = Array.IndexOf(args, "-previewMinor") >= 0;
            continuity = Array.IndexOf(args, "-previewContinuity") >= 0;
            tyreSurvey = Array.IndexOf(args, "-previewTyres") >= 0;   // PreviewTyres.cs
            EndSurveyArgs(args);   // PreviewEnds.cs
            asphaltSurvey = Array.IndexOf(args, "-previewAsphalt") >= 0;   // PreviewAsphalt.cs: asphalt continuous (2026-12-16)
            signSurvey = Array.IndexOf(args, "-previewSigns") >= 0;
            if (signSurvey) Rally.Roads.TunnelMesh.Portals = new List<(double e, double n, float y, long way, long cutBy)>();   // PreviewSigns.LayerSurvey: the portals built
            Rally.Roads.Tunnels.NetworkTubes = Array.IndexOf(args, "-previewOldTubes") < 0;   // A/B: every tube way graded alone (before 2026-12-09)
            crossingRadius = Array.IndexOf(args, "-previewCrossings") >= 0 ? (float.TryParse(Arg(args, "-previewCrossings"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var cr) ? cr : 1200f) : 0f;
            signalSurvey = Array.IndexOf(args, "-previewSignals") >= 0; SignalPlacement.ByApproach = Array.IndexOf(args, "-previewSignalsOff") < 0;   // PreviewSignals.cs: one signal head per real one (2026-12-16)
            WindowArgs(args);   // PreviewWindows.cs: window rows ≤ 1 per 3 m of wall, -previewNoDom / -previewOldWindows (2026-12-17)
            fallSurvey = Array.IndexOf(args, "-previewFalls") >= 0; ringSpec = Arg(args, "-previewRings");   // PreviewFalls.cs
            mouthSurvey = Array.IndexOf(args, "-previewMouths") >= 0; int.TryParse(Arg(args, "-previewMouths"), out mouthPictures); mouthRays = Array.IndexOf(args, "-previewMouthRays") >= 0;   // PreviewMouths.cs: the ground beside a portal's walls (2026-12-27)
            floatSurvey = Array.IndexOf(args, "-previewFloat") >= 0; floatAt = Arg(args, "-previewFloatAt");   // PreviewFloat.cs: no house hanging in the air (2026-12-16)
            boatSurvey = Array.IndexOf(args, "-previewBoats") >= 0;   // PreviewBoats.cs: boats off land, roads, ferry lines and each other (2026-12-16)
            FarmArgs(args);   // PreviewFarm.cs: farms by date (2026-12-25)
            BirdArgs(args);   // PreviewBirds.cs: birds where they belong, their cost, close-ups (2026-12-17)
            BridgeArgs(args);   // PreviewBridges.cs: large bridges: feet, towers and cables off every road, rail and house (2026-12-24)
            SportsArgs(args);   // PreviewSports.cs: sports areas drawn, none on a road (2026-12-17)
            scenerySpec = Arg(args, "-previewScenery");   // PreviewForest.cs
            forestSurvey = Array.IndexOf(args, "-previewForest") >= 0;   // PreviewForest.cs: the drawn crowns against the forest map (2026-12-23)
            cemeterySurvey = Array.IndexOf(args, "-previewCemetery") >= 0;   // PreviewCemetery.cs: headstones and trees off roads, paths, houses (2026-12-17)
            pitSurvey = Array.IndexOf(args, "-previewPits") >= 0;   // PreviewPits.cs: no holes in the ground (2026-12-15)
            snowSurvey = Array.IndexOf(args, "-previewSnow") >= 0; snowShots = Array.IndexOf(args, "-previewSnowShots") >= 0; if (snowSurvey) SnowStart(); if (Array.IndexOf(args, "-previewDipped") >= 0) Rally.Vehicle.CarEffects.HighBeamAllowed = false;   // PreviewSnow.cs: car never under drawn snow (2026-12-15)
            contSpotsFile = Arg(args, "-previewContSpots");
            joinSpotsFile = Arg(args, "-previewJoinSpots");
            AllArgs(args);   // PreviewAll.cs: -previewTunnels / -previewSolids / -previewDupes / -previewAll (2026-12-16)
            TramArgs(args);   // PreviewTrams.cs: tracks never block a car (2026-12-17)
            peopleShots = Array.IndexOf(args, "-previewPeople") >= 0;   // PreviewPeople.World.cs: cyclists and walkers by the road, and the survey of their ways (2026-12-25)
            meetShots = Array.IndexOf(args, "-previewMeet") >= 0;   // PreviewMeet.World.cs: a meeting car's lamps at night (2026-12-27)
            parkedShots = Array.IndexOf(args, "-previewParked") >= 0;   // PreviewParked.World.cs: the parked cars and their survey (2026-12-26)
            MammalArgs(args);   // PreviewMammals.cs: the animals beside a real road (2026-12-23)
            BrakeArgs(args);   // PreviewBrake.cs: the brake works on every bridge deck (2026-12-17)
            if (continuity || asphaltSurvey) HookJunctions();
            LoadingArgs(args);
            // -previewBlockOverpass SECONDS: every Overpass mirror is a black hole (connections hang) for the first SECONDS of play.
            if (float.TryParse(Arg(args, "-previewBlockOverpass"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var blockS))
            {
                blockedMirrors = (string[])Rally.Geo.OverpassMirrors.Endpoints.Clone();
                for (int i = 0; i < blockedMirrors.Length; i++) Rally.Geo.OverpassMirrors.Endpoints[i] = "https://10.255.255.1/api/interpreter";
                blockUntil = EditorApplication.timeSinceStartup + blockS;
                Debug.Log($"PreviewShots: Overpass blocked for {blockS} s");
            }
            if (float.TryParse(Arg(args, "-previewBudgetMs"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var budgetMs)) WorkBudget.BaseMs = WorkBudget.FrameMs = budgetMs;   // A/B of the streaming budget (inf: no slicing)
            seamSpotsFile = Arg(args, "-previewSeamSpots");
            driveSecs = float.TryParse(Arg(args, "-previewDrive"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var ds) ? ds : 0f;
            // -previewRace SECONDS: the drive with a race survey at its end (AI opponents, the link's &opp=N): per AI car its metres,
            // metres off the road, stuck seconds, recoveries and handovers, and AI–AI impacts, in bench.txt ("race:" lines).
            if (float.TryParse(Arg(args, "-previewRace"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var rs)) { driveSecs = rs; raceSurvey = true; }
            if (float.TryParse(Arg(args, "-previewDriveDeadline"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dd)) driveDeadline = dd;   // s waiting for the drive to start
            if (float.TryParse(Arg(args, "-previewCpuSlow"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var slow)) cpuSlow = slow;
            driveKmh = float.TryParse(Arg(args, "-previewDriveKmh"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var dk) ? dk : 70f;
            StreamArgs(args);
            HairpinArgs(args);
            ProfileArgs(args);   // PreviewProfile.cs
            PairArgs(args);   // PreviewPairs.cs
            EmbankArgs(args);   // PreviewEmbank.cs
            WindArgs(args);   // PreviewWind.cs
            InsideArgs(args);   // PreviewInside.cs
            GpuCaps.ForceNoCompute = noCompute;   // the WebGL 2 path: CPU scatter, RenderMeshInstanced
            outDir = Arg(args, "-previewOut") ?? Path.GetFullPath("Logs/preview");
            query = Arg(args, "-previewQuery") ?? (live ? "?drive=59.65,6.35" : null);
            Directory.CreateDirectory(outDir);
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            var g = UnityEngine.Object.FindAnyObjectByType<GameController>();
            g.UseFakeSources = !live;
            if (query != null) g.EditorQuery = query;
            // No domain reload on entering play mode, so this class keeps its state and its update hook.
            oldOptionsEnabled = EditorSettings.enterPlayModeOptionsEnabled; oldOptions = EditorSettings.enterPlayModeOptions;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            carId = Arg(args, "-previewCar");
            if (carId != null) Rally.Geo.BrowserDom.LocalSet("rally.car", carId);   // the start-screen choice (Garage ids), kept across play mode (no domain reload)
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            step = 0;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
            Debug.Log($"PreviewShots: playing ({(live ? "live " + query : "fake sources")}), PNGs to {outDir}");
        }

        /// <summary>-previewRace: the AI cars' survey counters (plan §8.2) to bench.txt and the log.</summary>
        static void RaceSurvey()
        {
            var race = game != null ? game.Race : null;
            var sb = new System.Text.StringBuilder();
            if (race == null) sb.AppendLine("race: none (the link has no &opp=N, or no stage)");
            else
            {
                float off = 0f, stuck = 0f; int rec = 0, hand = 0;
                for (int i = 0; i < race.Cars.Length; i++)
                {
                    var c = race.Cars[i];
                    off += c.OffroadMetres; stuck += c.StuckSeconds; rec += c.Recoveries; hand += c.Handovers;
                    sb.AppendLine(System.FormattableString.Invariant($"race: {race.Character(i).Name} at {c.S:0} m, off-road {c.OffroadMetres:0.0} m, stuck {c.StuckSeconds:0.0} s, recoveries {c.Recoveries}, handovers {c.Handovers}{(c.Dnf ? ", DNF" : "")}{(c.Finished ? ", finished" : "")}"));
                }
                sb.AppendLine(System.FormattableString.Invariant($"race: total off-road {off:0.0} m, stuck {stuck:0.0} s, recoveries {rec}, handovers {hand}, AI-AI impacts {race.Contacts}"));
            }
            File.AppendAllText(Path.Combine(outDir, "bench.txt"), sb.ToString());
            Debug.Log("PreviewShots " + sb.ToString().TrimEnd().Replace("\n", " | "));
            if (race != null && race.Cars.Length > 0) DumpRaceLine(race.Cars[0].Path);
        }

        /// <summary>The stage's first 2 km in the EditMode fixture format (OpponentRoads.LoadFixtures: 'p dx dy height surface tunnel', half from the drawn road), every 5 m, for a repro test of a spot the survey flags.</summary>
        static void DumpRaceLine(Rally.Opponents.PathBuffer path)
        {
            var r = path.Route;
            if (r == null || r.Samples.Length < 2) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            var o = r.Samples[0];
            sb.AppendLine($"route survey {r.Name} (stage line from the -previewRace survey; origin {o.E.ToString("0.0", inv)} {o.N.ToString("0.0", inv)})");
            int k = 0;
            for (float s = 0f; s <= math.min(2000f, r.Length); s += 5f)
            {
                while (k < r.Samples.Length - 2 && r.Samples[k + 1].S < s) k++;
                var a = r.Samples[k]; var b = r.Samples[k + 1];
                float t = math.saturate((s - a.S) / math.max(1e-4f, b.S - a.S));
                double e = a.E + (b.E - a.E) * t, n = a.N + (b.N - a.N) * t;
                float y = math.lerp(a.HasRoadY ? a.RoadY : a.Y, b.HasRoadY ? b.RoadY : b.Y, t);
                float h = path.HalfAt != null ? path.HalfAt(FloatingOrigin.ToWorldXZ(new Utm33(e, n))) : 0f;
                var sf = path.SurfaceAt != null ? path.SurfaceAt(FloatingOrigin.ToWorldXZ(new Utm33(e, n))) : Surface.Asphalt;
                sb.AppendLine(string.Format(inv, "p {0:0.00} {1:0.00} {2:0.00} {3} 0 {4:0.00}", e - o.E, n - o.N, y, sf == Surface.Gravel ? "G" : "A", h > 0f ? h : r.RoadWidth));
            }
            File.WriteAllText(Path.Combine(outDir, "race_line.txt"), sb.ToString());
        }

        static string Arg(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        static void Tick()
        {
            double now = EditorApplication.timeSinceStartup;
            if (blockedMirrors != null && now >= blockUntil)
            {
                for (int i = 0; i < blockedMirrors.Length; i++) Rally.Geo.OverpassMirrors.Endpoints[i] = blockedMirrors[i];
                blockedMirrors = null;
                Debug.Log("PreviewShots: Overpass unblocked");
            }
            try
            {
                if (benchName != null && !benchArmed && now >= benchArmAt) BenchArm();
                if (benchArmed) BenchSample();
                if (loadingSurvey) { LoadingTick(now); return; }   // -previewLoading: snapshots while the world loads, nothing else
                if (streamSurvey) { StreamTick(now); return; }   // -previewStream: the drive's streaming survey (PreviewStream.cs)
                switch (step)
                {
                    case 0:   // wait for play mode and the stage
                        if (!EditorApplication.isPlaying) return;
                        if (started == 0) started = now;
                        game = UnityEngine.Object.FindAnyObjectByType<GameController>();
                        if (game == null || game.Phase != Phase.Intro) { if (now - started > 480) Fail("the stage did not load in 480 s"); return; }
                        world = (TileWorld)typeof(GameController).GetField("world", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
                        step = 1; treesSince = 0;
                        return;
                    case 1:   // wait for the forest (live: SR16 and Overpass answers), then a few seconds for the rest
                        if (world.Trees.Count > 0 && treesSince == 0) treesSince = now;
                        bool settled = treesSince > 0 && now - treesSince > (live ? 25 : 4);
                        if (!settled && now - started < (live ? 200 : 40)) return;
                        if (forestSurvey && !ForestReady(now)) return;
                        if (mouthSurvey && !ContinuityReady(now)) return;   // (every tunnel built: on a busy PC 4 of 18 mouths were there after 25 s, none after 90 s)
                        if (pitSurvey && !PitSettled(now)) return;
                        Debug.Log($"PreviewShots: {world.Trees.Count} trees indexed, shooting");
                        if (roadDebug) RoadReport();
                        if (hairpinProbe != null) { HairpinProbe(); Finish(0); return; }   // -previewHairpin: the take-off probe only
                        if (minorSurvey) { MinorRoadReport(); Finish(0); return; }   // -previewMinor: the speed survey only
                        if (allSurvey) { AllStep1(); step = 50; return; }   // -previewAll: every survey, one summary (PreviewAll.cs)
                        if (insideRadius > 0) { step = 90; return; }   // -previewInside: what is drawn inside the tubes, once the overlays are in (PreviewInside.cs)
                        if (tunnelRadius > 0) { TunnelAudit(); if (crossingRadius <= 0 && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewTunnels (PreviewTunnels.cs)
                        else if (solidRadius > 0 || dupeRadius > 0) { ObjectAudits(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewSolids / -previewDupes
                        if (kerbSurvey) { KerbAudit(); if (!edgeSurvey && !floatSurvey && !boatSurvey && !pitSurvey && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewKerbs (PreviewKerbs.cs)
                        if (edgeSurvey) { EdgeAudit(); if (!floatSurvey && !boatSurvey && !pitSurvey && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewEdge (PreviewEdge.cs)
                        if (fallSurvey) { FallAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null && ringSpec == null) { Finish(0); return; } }   // -previewFalls (PreviewFalls.cs)
                        if (mouthSurvey) { MouthAudit(); if (mouthShots.Count == 0 && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewMouths (PreviewMouths.cs)
                        if (floatSurvey) { FloatAudit(); if (!pitSurvey && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewFloat
                        if (windowSurvey) { WindowAudit(); if (!boatSurvey && !pitSurvey && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewWindows
                        if (boatSurvey) { BoatAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewBoats
                        if (windLevels != null) { WindPlan(); step = 80; return; }   // -previewWind: the water and trees in each wind (PreviewWind.cs)
                        if (farmTimes != null) { FarmAudit(); return; }   // -previewFarm (PreviewFarm.cs)
                        if (birdSurvey) { BirdAudit(); return; }   // -previewBirds (PreviewBirds.cs): the survey, then its own shots
                        if (worksShots) { step = 96; return; }   // -previewWorks (PreviewWorks.cs)
                        if (bridgeSet != null || pierSet != null) { step = 95; return; }   // -previewBridgeSet: large bridges anywhere, from the bundle (PreviewBridges.cs)
                        if (powerSurvey) { PowerAudit(); if (!bridgeSurvey && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewPower (PreviewBridges.cs)
                        if (bridgeSurvey) { BridgeAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewBridges (PreviewBridges.cs)
                        if (sportsSurvey) { SportsAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewSports (PreviewSports.cs)
                        if (forestSurvey) { ForestAudit(); if (!bench && scenerySpec == null && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewForest
                        if (cemeterySurvey) { CemeteryAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewCemetery
                        if (pitSurvey) { PitAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewPits
                        if (snowSurvey) { SnowAudit(); if (!snowShots && lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewSnow [-previewSnowShots]
                        if (crossingRadius > 0) { CrossingReport(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // -previewCrossings: the crossing survey (PreviewCrossings.cs)
                        if (BrakeOn) { step = 70; return; }   // -previewBrake: brake runs on the bridge decks once the overlays are in (PreviewBrake.cs)
                        if (driveSecs > 0) { cam = game.MainCamera != null ? game.MainCamera : Camera.main; BenchPlan(); benchPoses.Clear(); step = 10; return; }   // -previewDrive: no shots, just the drive
                        if (mud) { MudPlan(); step = 30; return; }   // -previewMud: launches on each surface, no other shots
                        if (continuity) { step = 50; return; }   // -previewContinuity: the road survey once the overlays are in
                        if (signSurvey || signalSurvey) { step = 50; return; }   // -previewSigns / -previewSignals: the sign post / traffic-signal survey once the overlays are in
                        if (profileSurvey || pairSurvey) { step = 50; return; }   // -previewProfile: the long-section survey once the overlays are in (PreviewProfile.cs)
                        if (tramRadius > 0) { step = 50; return; }   // -previewTrams: the track survey once the overlays are in (PreviewTrams.cs)
                        if (endSurvey) { step = 50; return; }   // -previewEnds (PreviewEnds.cs)
                        if (tyreSurvey || asphaltSurvey) { step = 50; return; }   // -previewTyres: the tyre / drawn road survey once the overlays are in
                        if (embankSurvey) { step = 50; return; }   // -previewEmbank: the road body survey once the overlays are in (PreviewEmbank.cs)
                        Plan();
                        step = stageSpec != null ? 40 : 2;
                        return;
                    case 2:   // pose → render one frame into the target → read back
                        if (mouthHold != null) { if (mouthHold.MoveNext()) return; mouthHold = null; }   // -previewMouths: what a frame costs
                        if (now < waitUntil || pending != null && Time.frameCount < waitFrame) return;   // (a frame longer than the wait: nothing drawn yet, a black shot)
                        if (pending != null)
                        {
                            Save(pending);
                            pending = null;
                        }
                        if (shots.Count == 0) { step = 3; return; }
                        var (name, pose) = shots.Dequeue();
                        pose();
                        cam.targetTexture = rt;
                        pending = name;
                        waitUntil = now + 0.6;   // a few frames: LOD, culling and shadows follow the camera
                        waitFrame = Time.frameCount + 4;
                        return;
                    case 3:   // shots done; the exhaust under throttle (if asked); the bench (if asked) measures from the same start pose
                        if (exhaust && exhaustT0 == 0)
                        {
                            var ec = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                            ec.Driver = new Rally.Vehicle.ScriptedDriver { TargetKmh = 150f };
                            game.StartEngine();
                            exhaustT0 = -1; step = 20;
                            return;
                        }
                        if (tramCrossSpec != null) { TramCrossPlan(); step = 60; return; }   // -previewTramCross (PreviewTrams.cs)
                        if (!bench) { Finish(0); return; }
                        BenchPlan();
                        step = 10;
                        return;
                    case 95:   // -previewBridgeSet (PreviewBridges.cs)
                        if (BridgeSetTick()) Finish(0);
                        return;
                    case 90:   // -previewInside (PreviewInside.cs)
                        InsideTick(now);
                        return;
                    case 96:   // -previewWorks (PreviewWorks.cs)
                        WorksTick(now);
                        return;
                    case 80:   // -previewWind (PreviewWind.cs)
                        WindTick(now);
                        return;
                    case 70:   // -previewBrake (PreviewBrake.cs)
                        BrakeTick(now);
                        return;
                    case 50:   // -previewContinuity: wait for the overlay queue, then the survey and its shots
                        if (tyreSurvey && tyreCalls0 < 0) { tyreCalls0 = TileWorld.HeightCalls; tyreFrame0 = Time.frameCount; }
                        if (!ContinuityReady(now)) return;
                        if (embankSurvey && !EmbankSettled(now)) return;
                        Plan();
                        step = 2;
                        return;
                    case 60:   // -previewTramCross: the crossing drives (PreviewTrams.cs)
                        TramCrossTick(now);
                        return;
                    case 40:   // -previewStage: the engine runs (live race HUD state, the arrow), then the shots
                        if (game.Phase != Phase.Racing) return;
                        step = 2;
                        return;
                    case 20:   // wait for the countdown, then the car floors it from rest
                        if (game.Phase != Phase.Racing) return;
                        exhaustT0 = now; step = 21;
                        return;
                    case 21:   // 0.7 s of full throttle from rest: a side view at the pipes, then one from behind
                    case 22:
                    case 23:
                    {
                        if (step == 21 && now < exhaustT0 + 0.7) return;
                        if (pending != null) { if (now < waitUntil) return; Save(pending); pending = null; }
                        if (step == 23) { step = 3; return; }
                        var et = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
                        float3 ep = et.position; float2 ef = math.normalizesafe(((float3)et.forward).xz), er = new float2(ef.y, -ef.x);
                        if (step == 21) { Look(ep.xz + er * 4.5f - ef * 3.5f, 0.9f, ep.xz - ef * 3.5f, 0.5f); pending = "13_exhaust_throttle_side"; }
                        else { Look(ep.xz - ef * 7f, 1.9f, ep.xz + ef * 2f, 0.6f); pending = "13_exhaust_throttle_chase"; }
                        cam.targetTexture = rt; waitUntil = now + 0.05;
                        step++;
                        return;
                    }
                    case 30:   // -previewMud: wait for the countdown, then place the car for the next run and floor it
                    {
                        if (game.Phase != Phase.Racing) return;
                        if (pending != null) { if (now < waitUntil) return; Save(pending); pending = null; }
                        if (mudRuns.Count == 0) { Finish(0); return; }
                        mudRun = mudRuns.Dequeue();
                        var mc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                        if (!MudSpot(mudRun, mc.State.Pos.xz, out var spot, out float yaw)) { Debug.Log($"PreviewShots mud: no {mudRun} spot near the start"); return; }
                        mc.ResetTo(spot, yaw);
                        mudT0 = now; mudSpot = spot; step = 31;
                        return;
                    }
                    case 31:   // 0.9 s of full throttle from rest: a low side view at the rear wheel, then one from behind
                    case 32:
                    {
                        // 0.9 s, and 2 m driven (a far jump streams tiles and the first frames are long and capped)
                        if (step == 31 && (now < mudT0 + 0.9 || math.distance(UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().State.Pos.xz, mudSpot) < 2f && now < mudT0 + 6)) return;
                        if (pending != null) { if (now < waitUntil) return; Save(pending); pending = null; }
                        var mc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                        ref var ms = ref mc.State;
                        var mt = mc.transform;
                        float3 mp = mt.position; float2 mf = math.normalizesafe(((float3)mt.forward).xz), mr = new float2(mf.y, -mf.x);
                        Debug.Log($"PreviewShots mud {mudRun}: {mc.Kind} {ms.SurfaceKind} onRoad {ms.OnRoad} water {ms.WaterDepth:0.00} {ms.SpeedKmh:0} km/h slip {ms.WheelSlip:0.0} m/s gear {ms.Gear} rpm {ms.Rpm:0}");
                        // Over water the camera keeps above the surface, not above the bed.
                        float2 sideFrom = mp.xz + mr * 5.5f - mf * 4.5f, chaseFrom = mp.xz - mf * 8f;
                        float Above(float2 at) { var w = world.WaterAt(at); return w.Depth > 0f ? w.Depth : 0f; }
                        if (step == 31) { Look(sideFrom, 1.0f + Above(sideFrom), mp.xz - mf * 2.5f, 0.7f, mp.y); pending = $"mud_{mc.Kind}_{mudRun}_side"; step = 32; }
                        else { Look(chaseFrom, 2.2f + Above(chaseFrom), mp.xz + mf * 1f, 0.8f, mp.y); pending = $"mud_{mc.Kind}_{mudRun}_chase"; step = 30; }
                        cam.targetTexture = rt; waitUntil = now + 0.05;
                        return;
                    }
                    case 10:   // bench: next pose, 1 s to settle, 3 s measured; then the drive
                        if (now < waitUntil) return;
                        if (benchName != null) BenchReport(benchName);
                        if (benchPoses.Count > 0)
                        {
                            var (bn, bp) = benchPoses.Dequeue();
                            bp();
                            cam.targetTexture = benchRt;
                            benchName = bn; benchArmAt = now + 1.0; benchArmed = false;
                            waitUntil = now + 4.0;
                            return;
                        }
                        benchName = null;
                        ClearLineup();
                        var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
                        if (rig != null) rig.enabled = true;
                        var carc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                        carc.Driver = new Rally.Vehicle.ScriptedDriver { TargetKmh = driveKmh };
                        if (glide) { glideCar = carc; glideS = -1; glideDir = math.normalizesafe(((float3)carc.transform.forward).xz); HookGlide(true); }
                        // The first-drive welcome card pauses the game (HudController: like HELP) until a key closes it: a scripted drive
                        // in a fresh editor profile never got past the countdown (rural render, 2026-12-17/18). Seen already.
                        Rally.Geo.BrowserDom.LocalSet(WelcomeCard.StorageKey, "1");
                        game.StartEngine();
                        cam.targetTexture = benchRt;
                        driveWaitUntil = now + driveDeadline; Application.logMessageReceived += NoteTerrainWait;
                        step = 11;
                        return;
                    case 11:   // wait for the countdown, then 60 s of driving
                        if (game.Phase != Phase.Racing)
                        {
                            // -previewDriveDeadline (default 600 s): a drive that never starts (an outside elevation service failing, 2026-12-17)
                            // ends with a reason in bench.txt and a non-zero exit instead of hanging until the caller's timeout kills Unity.
                            if (now < driveWaitUntil) return;
                            File.AppendAllText(Path.Combine(outDir, "bench.txt"), $"aborted: the drive never started after {driveDeadline:0} s (phase {game.Phase}; last terrain wait: {lastTerrainWait ?? "none logged"})\n");
                            Debug.Log($"PreviewShots: drive aborted, never started after {driveDeadline:0} s (phase {game.Phase}; {lastTerrainWait})");
                            Application.logMessageReceived -= NoteTerrainWait;
                            Finish(3);
                            return;
                        }
                        Application.logMessageReceived -= NoteTerrainWait;
                        benchName = "drive_60s"; benchArmAt = now; benchArmed = false;
                        waitUntil = now + (driveSecs > 0 ? driveSecs : 60.0);
                        step = 12;
                        return;
                    case 12:
                        if (jumpProbe) JumpProbeTick();
                        if (tyreSurvey) TyreDriveTick();
                        if (now >= nextTrace)
                        {
                            nextTrace = now + 1.0;
                            var tc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                            ref var ts = ref tc.State;
                            var tu = FloatingOrigin.ToUtm(ts.Pos);
                            Debug.Log($"PreviewShots trace: {ts.SpeedKmh:0} km/h gear {ts.Gear} rpm {ts.Rpm:0} E {tu.E:0.0} N {tu.N:0.0} y {ts.Pos.y:0.00} ground {world.HeightAt(ts.Pos.xz):0.00} {ts.SurfaceKind} onRoad {ts.OnRoad} grounded {ts.Grounded} water {ts.WaterDepth:0.00} loaded {world.IsLoaded(ts.Pos.xz)} in T{tc.LastInput.Throttle:0.0} B{tc.LastInput.Brake:0.0} S{tc.LastInput.Steer:0.00} frozen {tc.Frozen} phase {game.Phase}");
                        }
                        if (now < waitUntil) return;
                        if (raceSurvey) RaceSurvey();
                        BenchReport(benchName);
                        benchName = null;
                        if (tyreSurvey) TyreDriveReport();
                        {
                            var dc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                            Debug.Log($"PreviewShots drive: {dc.Kind}, {dc.State.Distance:0} m driven, {dc.Diagnostics.Contacts} contacts, {dc.Diagnostics.SuddenStops} sudden slow-downs, damage {dc.Damage * 100:0} %, solids {dc.Diagnostics.SolidsMs / System.Math.Max(1, dc.Diagnostics.SolidsFrames):0.000} ms/frame avg, {dc.Diagnostics.SolidsMaxMs:0.00} ms max over {dc.Diagnostics.SolidsFrames} frames, {dc.Diagnostics.HousePushes} house pushes, {dc.Diagnostics.Placements} placements; {game.DebugMarkers()}");
                            // The chase view at the end of the drive (one frame of the game camera), named after the car.
                            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                            cam.targetTexture = rt; cam.Render();
                            Save($"drive_{dc.Kind}_{dc.State.SpeedKmh:0}kmh");
                        }
                        Finish(0);
                        return;
                }
            }
            catch (Exception e) { Fail(e.ToString()); }
        }

        /// <summary>-previewMud: the runs, the camera off the rig, motion blur off, and the car on a straight-ahead full-throttle driver.</summary>
        static void MudPlan()
        {
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            if (blur == null && game.Style != null && game.Style.PostProfile != null && game.Style.PostProfile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var mb))
            { blur = mb; blurWasActive = mb.active; mb.active = false; }
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rig != null) rig.enabled = false;
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            foreach (var r in new[] { "offroad", "gravel", "asphalt", "water" }) mudRuns.Enqueue(r);
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            ctl.Driver = new Rally.Vehicle.ScriptedDriver { TargetKmh = 250f, SteerGain = 0f };   // flat out, straight ahead
            game.StartEngine();
        }

        /// <summary>A launch spot within 800 m: the surface wanted under the car and 20 m straight ahead, level, dry (or shallow water); off road no tree colliders just ahead.</summary>
        static bool MudSpot(string run, float2 near, out float2 spot, out float yaw)
        {
            bool Fits(float2 p)
            {
                var w = world.WaterAt(p);
                if (run == "water") return w.Depth > 0.2f && w.Depth < 0.6f;
                if (w.Depth > 0f || !world.IsLoaded(p)) return false;
                var want = run == "offroad" ? Surface.Offroad : run == "gravel" ? Surface.Gravel : Surface.Asphalt;
                return world.SurfaceAt(p) == want;
            }
            int trees = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().TreeLayers.value;
            for (float rad = 10f; rad < 800f; rad += 7f)
                for (float a = 0f; a < 2f * math.PI; a += 7f / rad)
                {
                    var p = near + new float2(math.cos(a), math.sin(a)) * rad;
                    if (!Fits(p)) continue;
                    for (int k = 0; k < 16; k++)
                    {
                        float y = k * math.PI / 8f;
                        var f = new float2(math.sin(y), math.cos(y));
                        bool ok = true;
                        float h0 = world.HeightAt(p);
                        for (float d = 4f; d <= 20f && ok; d += 4f) ok = Fits(p + f * d) && math.abs(world.HeightAt(p + f * d) - h0) < d * 0.05f;
                        // Off road: room for the camera beside and behind (not into a hillside), no trees right ahead.
                        if (ok && run == "offroad") ok = !Physics.CheckSphere(new Vector3(p.x, h0 + 1.5f, p.y) + new Vector3(f.x, 0f, f.y) * 10f, 9f, trees, QueryTriggerInteraction.Ignore);
                        if (ok) { spot = p; yaw = y; return true; }
                    }
                }
            spot = near; yaw = 0f;
            return false;
        }

        static void Plan()
        {
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            // Motion blur smears a camera that just jumped to a new pose; switch it off for the shots (restored in Finish).
            if (blur == null && game.Style != null && game.Style.PostProfile != null && game.Style.PostProfile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var mb))
            { blur = mb; blurWasActive = mb.active; mb.active = false; }
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            shots.Enqueue(("01_chase", () => { }));
            shots.Enqueue(("01_chase_capture", () => { if (rig != null) rig.enabled = false; }));
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            float3 c = car.position;
            float2 fwd = math.normalizesafe(((float3)car.forward).xz);
            float2 hillDir = HillDir(c, fwd);
            if (worksShots) { WorksPlan(rig); return; }   // -previewWorks (PreviewWorks.cs)
            if (stageSpec != null) { StageShots(rig); game.StartEngine(); return; }
            if (timesSpec != null) { TimeShots(rig, c, fwd); return; }
            if (endSurvey) { EndReport(rig); return; }   // PreviewEnds.cs (and -previewRoadLook's pictures after its own)
            if (roadLookSpec != null) { RoadLookShots(rig); return; }
            if (scenerySpec != null) { SceneryShots(rig, c, fwd, hillDir); return; }
            if (damageShots) { DamageShots(); return; }
            if (allSurvey) { AllStep2(); Finish(0); return; }   // -previewAll (PreviewAll.cs)
            if (signalSurvey) { SignalAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { Finish(0); return; } }   // PreviewSignals.cs
            if (pairSurvey) { PairReport(); if (!profileSurvey && poseSpec == null) { Finish(0); return; } }   // PreviewPairs.cs
            if (tramRadius > 0) { TramAudit(); if (lookSpots == null && poseSpec == null && carAtSpec == null) { if (tramCrossSpec == null) Finish(0); return; } }   // PreviewTrams.cs
            if (treeSheetSpec != null) { TreeSheetShots(UnityEngine.Object.FindAnyObjectByType<CameraRig>(), treeSheetSpec); return; }   // PreviewTreeSheet.cs
            if (lookSpots != null || poseSpec != null || carAtSpec != null || ringSpec != null || natureShots || trainShots || mouthShots.Count > 0) { foreach (var m in mouthShots) shots.Enqueue(m); if (lookSpots != null) LookShots(lookSpots); PoseShots(rig); RingShots(rig); NatureShots(rig); TrainShots(rig); return; }
            if (seams) { SeamReport(); return; }
            if (continuity) { ContinuityReport(); return; }
            if (profileSurvey) { ProfileReport(); if (!tyreSurvey && !embankSurvey) return; }
            if (asphaltSurvey) { AsphaltReport(); if (!tyreSurvey) { Finish(0); return; } }   // PreviewAsphalt.cs
            if (tyreSurvey) { TyreReport(); return; }
            if (embankSurvey) { EmbankReport(); return; }
            if (signSurvey) { SignReport(); return; }
            if (houseShots) { HouseShots(c); return; }
            if (peopleShots) { PeopleShots(c, fwd); return; }   // -previewPeople
            if (parkedShots) { ParkedShots(c); return; }   // -previewParked
            if (meetShots) { MeetShots(rig, c, fwd); return; }   // -previewMeet
            if (mammalShots != null) { MammalShots(c, fwd); return; }   // -previewMammals (PreviewMammals.cs)
            shots.Enqueue(("02_hillside", () => Look(c.xz - hillDir * 30, 4, c.xz + hillDir * 600, 0.45f)));
            shots.Enqueue(("03_overview", () => Look(c.xz - hillDir * 250, 120, c.xz + hillDir * 300, 0f)));
            shots.Enqueue(("04_forest_edge", () => Look(c.xz - fwd * 10, 2.5f, c.xz + fwd * 120, 0.15f)));
            RoadShots(c);
            SignShots(c);
            if (exhaust)
            {
                // The exhaust at idle (the engine is cold for its first 30 s): from the side at the pipes, and from behind.
                var ct = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
                float3 cp = ct.position; float2 cf = math.normalizesafe(((float3)ct.forward).xz), cr = new float2(cf.y, -cf.x);
                shots.Enqueue(("12_exhaust_idle_side", () => Look(cp.xz + cr * 4.2f - cf * 2.2f, 0.8f, cp.xz - cf * 2.6f, 0.45f)));
                shots.Enqueue(("12_exhaust_idle_chase", () => Look(cp.xz - cf * 7f, 1.9f, cp.xz + cf * 2f, 0.6f)));
            }
            // One close-up per species, of the nearest real tree.
            var hits = new NativeList<TreeHit>(4096, Allocator.Temp);
            world.Trees.Query(c.xz, 1200, hits);
            var names = new[] { "spruce", "pine", "birch", "mountain_birch", "shrub" };
            for (int s = 0; s < 5; s++)
            {
                TreeHit? nearest = null; double nd = double.MaxValue;
                foreach (var h in hits)
                {
                    if (h.Species != s) continue;
                    var xz = FloatingOrigin.ToWorldXZ(new Utm33(h.Position.x, h.Position.y));
                    double d = math.distance(xz, c.xz);
                    if (d < nd) { nd = d; nearest = h; }
                }
                if (nearest == null) { Debug.Log($"PreviewShots: no {names[s]} within 1200 m"); continue; }
                var t = nearest.Value;
                var p = FloatingOrigin.ToWorldXZ(new Utm33(t.Position.x, t.Position.y));
                float dist = math.max(8, t.Height * 1.3f);
                var from = p + math.normalizesafe(c.xz - p, new float2(1, 0)) * dist;
                shots.Enqueue(($"05_{s}_{names[s]}", () => Look(from, 1.7f, p, t.Height * 0.45f, t.GroundY)));
                if (treeShots && (s == 2 || s == 3))
                    foreach (int far in new[] { 30, 100 })
                    {
                        var ff = p + math.normalizesafe(c.xz - p, new float2(1, 0)) * far;
                        shots.Enqueue(($"05_{s}_{names[s]}_{far}m", () => Look(ff, 1.7f, p, t.Height * 0.45f, t.GroundY)));
                    }
            }
            if (treeShots) BirchWoodShot(c, hits);
            hits.Dispose();
            if (treeShots)
                foreach (int d in new[] { 12, 30, 100, 350 })
                    shots.Enqueue(($"16_studio_birch_{d}m", () => StudioBirch(game.Style.Vegetation, d)));
            // Studio line-up far below the world: every species at LOD 0, 1, 2 and the impostor.
            shots.Enqueue(("06_lineup_lod0", () => Lineup(game.Style.Vegetation, 0)));
            shots.Enqueue(("06_lineup_lod1", () => Lineup(game.Style.Vegetation, 1)));
            shots.Enqueue(("06_lineup_lod2", () => Lineup(game.Style.Vegetation, 2)));
            shots.Enqueue(("06_lineup_impostor", () => Lineup(game.Style.Vegetation, 3)));
        }

        /// <summary>
        /// -previewRoadDebug: every road point within 600 m of the car — the car's ground (IGround.HeightAt), the drawn
        /// ribbon (raycast against temporary MeshColliders of the ribbon meshes) and the carved terrain (CarvedHeightAt,
        /// what the clipmap draws), written to DIR/road.txt; with -previewRoadMagenta the ribbons are tinted magenta for the shots.
        /// </summary>
        static void RoadReport()
        {
            const int layer = 31;
            var ribbons = new List<MeshFilter>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                if (mf.name.StartsWith("Ribbon")) { var mc = mf.gameObject.AddComponent<MeshCollider>(); mc.sharedMesh = mf.sharedMesh; mf.gameObject.layer = layer; ribbons.Add(mf); }
            Physics.SyncTransforms();
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position;
            var pts = new List<Utm33>();
            // RALLY_ROADCHECK_AT="E,N[,R]": the road points around that place instead of the car.
            var at = Environment.GetEnvironmentVariable("RALLY_ROADCHECK_AT");
            if (!string.IsNullOrEmpty(at))
            {
                var f = at.Split(',');
                var u = new Utm33(double.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture));
                world.Roads.PointsNear(u, f.Length > 2 ? double.Parse(f[2], System.Globalization.CultureInfo.InvariantCulture) : 80, pts);
                var w = FloatingOrigin.ToWorldXZ(u); car = new Vector3(w.x, car.y, w.y);
            }
            else world.Roads.PointsNear(FloatingOrigin.ToUtm(car), 600, pts);
            var sb = new System.Text.StringBuilder("# x z  car  ribbon  carved  ribbon-car  carved-ribbon  fine\n");
            int n = 0, miss = 0, off = 0, above = 0; double sum = 0, worst = 0, worstAbove = 0;
            foreach (var u in pts)
            {
                var xz = FloatingOrigin.ToWorldXZ(u);
                // A little off the centre line too: the carriageway edges are where the terrain pokes through first.
                for (int k = -1; k <= 1; k++)
                {
                    var q = xz + new float2(k * 1.7f, k * 1.3f);
                    float carY = world.HeightAt(q), carved = world.CarvedHeightAt(FloatingOrigin.ToUtm(q));
                    if (!Physics.Raycast(new Vector3(q.x, carY + 50, q.y), Vector3.down, out var hit, 200, 1 << layer)) { miss++; continue; }
                    float rib = hit.point.y, d = rib - carY;
                    n++; sum += math.abs(d); worst = math.max(worst, math.abs(d));
                    if (math.abs(d) > 0.05f) off++;
                    if (carved > rib - 0.02f) { above++; worstAbove = math.max(worstAbove, carved - rib); }
                    bool fine = world.Tiles.ContainsKey(TileKey.At(TileKind.Fine, FloatingOrigin.ToUtm(q)));
                    sb.Append($"{q.x:0.0} {q.y:0.0}  {carY:0.00} {rib:0.00} {carved:0.00}  {d:+0.00;-0.00} {carved - rib:+0.00;-0.00}  {(fine ? 1 : 0)}\n");
                }
            }
            if (!string.IsNullOrEmpty(at))
            {
                // The in-game ribbon triangles near the place (as TmpRibbonBench dumps them) and a 0.5 m grid of ribbon vs carved terrain.
                var f = at.Split(',');
                double ce = double.Parse(f[0], System.Globalization.CultureInfo.InvariantCulture), cn = double.Parse(f[1], System.Globalization.CultureInfo.InvariantCulture);
                var md = new System.Text.StringBuilder(); int vbase = 0;
                foreach (var mf in ribbons)
                {
                    var mesh = mf.sharedMesh; var v = mesh.vertices; var o = mf.transform.position;
                    var uv = RoadVertex.UVs(mesh, 0); var uv1 = RoadVertex.UVs(mesh, 1); var uv2 = RoadVertex.UVs(mesh, 2); var uv3 = RoadVertex.UVs(mesh, 3);
                    for (int i = 0; i < v.Length; i++)
                    {
                        var u = FloatingOrigin.ToUtm(new float2(v[i].x + o.x, v[i].z + o.z));
                        md.Append(FormattableString.Invariant($"v {u.E:R} {u.N:R} {v[i].y + o.y:R} {uv[i].x:R} {uv[i].y:R} {uv1[i].x:R} {uv1[i].y:R} {(uv2.Length > i ? uv2[i].x : 0):R} {(uv2.Length > i ? uv2[i].y : 0):R} {(uv3.Length > i ? uv3[i].x : 0):R} {(uv3.Length > i ? uv3[i].y : 0):R}\n"));
                    }
                    for (int sm = 0; sm < mesh.subMeshCount; sm++)
                    {
                        var t = mesh.GetTriangles(sm);
                        for (int i = 0; i < t.Length; i += 3)
                        {
                            var a0 = FloatingOrigin.ToUtm(new float2(v[t[i]].x + o.x, v[t[i]].z + o.z));
                            if (math.abs(a0.E - ce) < 40 && math.abs(a0.N - cn) < 40) md.Append($"t {t[i] + vbase} {t[i + 1] + vbase} {t[i + 2] + vbase} {sm}\n");
                        }
                    }
                    vbase += v.Length;
                }
                File.WriteAllText(Path.Combine(outDir, "road_mesh.txt"), md.ToString());
                var gr = new System.Text.StringBuilder("# E N ribbon carved fine\n");
                for (double e = ce - 25; e <= ce + 25; e += 0.5)
                    for (double nn = cn - 25; nn <= cn + 25; nn += 0.5)
                    {
                        var xz = FloatingOrigin.ToWorldXZ(new Utm33(e, nn));
                        float carved = world.CarvedHeightAt(new Utm33(e, nn));
                        float rib = Physics.Raycast(new Vector3(xz.x, carved + 50, xz.y), Vector3.down, out var h2, 200, 1 << layer) ? h2.point.y : float.NaN;
                        gr.Append(FormattableString.Invariant($"{e:0.0} {nn:0.0} {rib:0.000} {carved:0.000} {(world.Tiles.ContainsKey(TileKey.At(TileKind.Fine, new Utm33(e, nn))) ? 1 : 0)}\n"));
                    }
                File.WriteAllText(Path.Combine(outDir, "road_grid.txt"), gr.ToString());
            }
            string head = $"road points {pts.Count}, samples {n}, ribbon missed {miss}; |ribbon−car| mean {sum / math.max(1, n):0.000} m, max {worst:0.00} m, {off} over 5 cm; carved terrain above the ribbon at {above} ({worstAbove:0.00} m worst)";
            head += "\n# " + EdgeFit(car, pts, layer);
            File.WriteAllText(Path.Combine(outDir, "road.txt"), "# " + head + "\n" + sb);
            Debug.Log("PreviewShots road: " + head);
            var block = new MaterialPropertyBlock();
            block.SetColor("_BaseColor", Color.magenta);
            bool magenta = Array.IndexOf(Environment.GetCommandLineArgs(), "-previewRoadMagenta") >= 0;
            foreach (var mf in ribbons) { UnityEngine.Object.Destroy(mf.GetComponent<MeshCollider>()); mf.gameObject.layer = 0; if (magenta) mf.GetComponent<MeshRenderer>().SetPropertyBlock(block); }
        }

        /// <summary>
        /// Does the terrain meet the ribbon edge? At every road point, on both sides: the ribbon edge (raycast just inside it)
        /// against the drawn terrain just outside it, modelled per clipmap ring by distance from the car (Clipmap.DrawnHeight,
        /// 2 m cells within 64 m, 4 m to 128 m, 8 m to 256 m, 16 m beyond) — floating = a gap over 10 cm under the edge,
        /// buried = terrain over the edge by 5 cm. Also the road points where the car would be in water.
        /// </summary>
        static string EdgeFit(Vector3 car, List<Utm33> pts, int layer)
        {
            int[] total = new int[4], floating = new int[4], buried = new int[4];
            int fill = 0, cut = 0, wet = 0, wetSea = 0, wetOther = 0, roadPts = 0;
            float H(float2 xz) => world.CarvedHeightAt(FloatingOrigin.ToUtm(xz));
            float M(float2 xz) => world.CarveMaskAt(FloatingOrigin.ToUtm(xz));
            foreach (var u in pts)
            {
                if (!world.Roads.Nearest(u, 2, out var q)) continue;
                roadPts++;
                var c = FloatingOrigin.ToWorldXZ(new Utm33(q.Point.x, q.Point.y));
                // Would the car be in water here? (the same test as CarSim.UpdateWater: the water above the wheels' ground)
                var ws = Water.WaterAt(world.WaterBodiesAt(FloatingOrigin.ToUtm(c)), FloatingOrigin.ToUtm(c), world.CarvedHeightAt(FloatingOrigin.ToUtm(c)));
                if (ws.Depth > 0f && world.HeightAt(c) <= ws.SurfaceY + 0.15f) { if (ws.SurfaceY == Water.SeaLevel) wetSea++; else wetOther++; }
                if (world.WaterAt(c).Depth > 0f) wet++;
                float dist = math.distance(c, new float2(car.x, car.z));
                int band = dist < 64 ? 0 : dist < 128 ? 1 : dist < 256 ? 2 : 3;
                float cell = 2f * (1 << band);
                var nrm = new float2(-(float)q.Tangent.y, (float)q.Tangent.x);
                float edge = q.Half + RoadConstants.ShoulderOf(q.Half);
                for (int side = -1; side <= 1; side += 2)
                {
                    var inside = c + nrm * side * (edge - 0.05f);
                    var outside = c + nrm * side * (edge + 0.05f);
                    if (!Physics.Raycast(new Vector3(inside.x, 500, inside.y), Vector3.down, out var hit, 1000, 1 << layer)) continue;
                    float rib = hit.point.y;
                    float terr = Clipmap.DrawnHeight(outside, cell, H, M);
                    float natural = world.BaseHeightAt(FloatingOrigin.ToUtm(c + nrm * side * (edge + 4f)));
                    if (natural < rib - 0.5f) fill++; else if (natural > rib + 0.5f) cut++;
                    total[band]++;
                    if (rib - terr > 0.10f) floating[band]++;
                    if (terr - rib > 0.05f) buried[band]++;
                }
            }
            var sb = new System.Text.StringBuilder($"edge fit: {roadPts} road points ({fill} fill / {cut} cut edge samples), water under the car on the road at {wet} (the old rule: {wetSea} in the sea plane, {wetOther} in a river or lake); floating / buried by ring:");
            string[] names = { "<64 m (2 m)", "64–128 m (4 m)", "128–256 m (8 m)", ">256 m (16 m)" };
            int tf = 0, tt = 0;
            for (int b = 0; b < 4; b++) { sb.Append($"  {names[b]} {floating[b]}/{total[b]} = {100.0 * floating[b] / math.max(1, total[b]):0.0} % / {100.0 * buried[b] / math.max(1, total[b]):0.0} %"); tf += floating[b]; tt += total[b]; }
            sb.Append($"; all rings floating {100.0 * tf / math.max(1, tt):0.0} %");
            return sb.ToString();
        }

        /// <summary>
        /// Chase-height views of the road near the car: a gravel and an asphalt stretch, the sharpest bend and a junction
        /// (a node with three or more links), each seen from 10 m back along the road.
        /// </summary>
        static void RoadShots(float3 car)
        {
            if (!(world.Roads is Rally.Roads.RoadGraph g)) return;
            var pts = new List<Utm33>();
            g.PointsNear(FloatingOrigin.ToUtm(car), 500, pts);
            (float2 at, float2 dir)? gravel = null, asphalt = null, bend = null, junction = null;
            (float2 at, float2 dir, float2 nrm, float edge)? fill = null, cut = null;
            float bestTurn = 0, bestFill = 1.5f, bestCut = 1.5f;
            foreach (var u in pts)
            {
                if (!g.Nearest(u, 2, out var q)) continue;
                var p = FloatingOrigin.ToWorldXZ(new Utm33(q.Point.x, q.Point.y));
                var d = (float2)q.Tangent;
                if (q.Surface == Surface.Gravel && gravel == null && q.Half < 3) gravel = (p, d);
                if (q.Surface == Surface.Asphalt && asphalt == null && q.Half > 3) asphalt = (p, d);
                if (g.Nearest(new Utm33(q.Point.x + q.Tangent.x * 15, q.Point.y + q.Tangent.y * 15), 4, out var a2) && a2.Id == q.Id)
                {
                    float turn = (float)math.abs(math.atan2(q.Tangent.x * a2.Tangent.y - q.Tangent.y * a2.Tangent.x, math.dot(q.Tangent, a2.Tangent)));
                    if (turn > bestTurn) { bestTurn = turn; bend = (p, d); }
                }
                // Embankments and cuttings: the natural ground 4 m past the ribbon edge against the road, either side.
                float edge = q.Half + RoadConstants.ShoulderOf(q.Half);
                var nrm = new float2(-d.y, d.x);
                for (int side = -1; side <= 1; side += 2)
                {
                    float natural = world.BaseHeightAt(FloatingOrigin.ToUtm(p + nrm * side * (edge + 4)));
                    if (q.RoadY - natural > bestFill) { bestFill = q.RoadY - natural; fill = (p, d, nrm * side, edge); }
                    if (natural - q.RoadY > bestCut) { bestCut = natural - q.RoadY; cut = (p, d, nrm * side, edge); }
                }
                if (junction == null)
                {
                    long node = g.NearestNode(u, 3);
                    var links = node != 0 ? g.LinksFrom(node) : null;
                    if (links != null && links.Count >= 3) junction = (p, d);
                }
            }
            void Add(string name, (float2 at, float2 dir)? v)
            {
                if (v == null) { Debug.Log($"PreviewShots: no {name} within 500 m"); return; }
                var (at, dir) = v.Value;
                shots.Enqueue((name, () => Look(at - dir * 10, 2.6f, at + dir * 25, 0.3f)));
            }
            Add("07_road_gravel", gravel); Add("07_road_asphalt", asphalt);
            Add("08_bend", bend); Add("09_junction", junction);
            // Along the edge from the road, and the edge from out on the slope.
            if (fill != null)
            {
                var (at, dir, side, edge) = fill.Value;
                Debug.Log($"PreviewShots: fill {bestFill:0.0} m at {FloatingOrigin.ToUtm(at)}");
                shots.Enqueue(("10_fill_along", () => Look(at - dir * 9 + side * (edge - 1.5f), 2.2f, at + dir * 14 + side * (edge + 0.5f), 0f)));
                shots.Enqueue(("10_fill_side", () => Look(at + side * (edge + 9) - dir * 5, 1.7f, at + side * edge, 0.1f)));
            }
            if (cut != null)
            {
                var (at, dir, side, edge) = cut.Value;
                Debug.Log($"PreviewShots: cut {bestCut:0.0} m at {FloatingOrigin.ToUtm(at)}");
                shots.Enqueue(("11_cut_along", () => Look(at - dir * 9 + side * (edge - 1.5f), 2.2f, at + dir * 14 + side * (edge + 0.5f), 0f)));
            }
        }

        /// <summary>The hillside: the direction in which the ground 300–900 m away rises most.</summary>
        static float2 HillDir(float3 c, float2 fwd)
        {
            float best = float.MinValue; float2 hillDir = fwd;
            for (int k = 0; k < 16; k++)
            {
                float a = k / 16f * math.PI * 2; var d = new float2(math.sin(a), math.cos(a));
                float rise = 0;
                for (float r = 300; r <= 900; r += 150) rise += world.HeightAt(c.xz + d * r) - c.y;
                if (rise > best) { best = rise; hillDir = d; }
            }
            return hillDir;
        }

        // ---- bench ----
        static void BenchPlan()
        {
            ClearLineup();
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rig != null) rig.enabled = true;
            benchRt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            var benchCar = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            float3 bc = benchCar.position; float2 bf = math.normalizesafe(((float3)benchCar.forward).xz);
            float2 hd = HillDir(bc, bf);
            benchPoses.Enqueue(("chase", () => { }));
            benchPoses.Enqueue(("hillside", () => { if (rig != null) rig.enabled = false; Look(bc.xz - hd * 30, 4, bc.xz + hd * 600, 0.45f); }));
            benchPoses.Enqueue(("overview", () => Look(bc.xz - hd * 250, 120, bc.xz + hd * 300, 0f)));
            benchPoses.Enqueue(("forest_edge", () => Look(bc.xz - bf * 10, 2.5f, bc.xz + bf * 120, 0.15f)));
            File.WriteAllText(Path.Combine(outDir, "bench.txt"), $"# {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC  {(live ? "live " + query : "fake")}  {(noCompute ? "WebGL2 path (no compute)" : "compute path")}  {SystemInfo.graphicsDeviceName} {SystemInfo.graphicsDeviceType}\n"
                + "# pose            frames  avg_ms  p95_ms    draws  setpass  tris_k  trees  gc_B/frame\n");
        }

        static RenderTexture benchRt;
        static readonly Queue<(string, Action)> benchPoses = new Queue<(string, Action)>();
        static string benchName;
        static double benchArmAt, benchStartT;
        static bool benchArmed;
        static int benchStartFrame, treeSamples;
        static long treeSum;
        static int lastFrame;
        static long gcStart;
        static double batchSum, setPassSum, trisSum, lastT;
        static readonly List<double> frameMs = new List<double>();

        static void BenchArm()
        {
            benchArmed = true; benchStartFrame = lastFrame = Time.frameCount; benchStartT = lastT = Time.realtimeSinceStartupAsDouble;
            treeSum = 0; treeSamples = 0; batchSum = setPassSum = trisSum = 0; frameMs.Clear();
            FrameProbe.Begin();   // every real frame (GameController calls EndFrame), slow ones with what ran in them
            world?.ResetLead();
            gcStart = GC.GetAllocatedBytesForCurrentThread();   // C# runs on the main thread here
        }

        /// <summary>Once per editor tick: the frames since the last tick share the elapsed time; render stats of the last frame.</summary>
        static void BenchSample()
        {
            int f = Time.frameCount; double t = Time.realtimeSinceStartupAsDouble;
            if (f == lastFrame) return;
            lastFrame = f; lastT = t;
            batchSum += UnityStats.drawCalls; setPassSum += UnityStats.setPassCalls; trisSum += UnityStats.triangles;
            treeSum += world?.Vegetation != null ? math.max(0, world.Vegetation.Drawn) : 0;
            treeSamples++;
        }

        static void BenchReport(string name)
        {
            if (!benchArmed) return;
            benchArmed = false;
            FrameProbe.End();
            int frames = Time.frameCount - benchStartFrame;
            double secs = Time.realtimeSinceStartupAsDouble - benchStartT;
            frameMs.Clear(); frameMs.AddRange(System.Linq.Enumerable.Select(FrameProbe.Frames, x => (double)x));
            frameMs.Sort();
            double p95 = frameMs.Count > 0 ? frameMs[Math.Min(frameMs.Count - 1, (int)Math.Ceiling(0.95 * frameMs.Count) - 1)] : 0;
            int n = math.max(1, treeSamples);
            long gc = (GC.GetAllocatedBytesForCurrentThread() - gcStart) / math.max(1, frames);
            string line = $"{name,-16} {frames,7} {secs * 1000 / math.max(1, frames),7:0.00} {p95,7:0.00} {batchSum / n,8:0} {setPassSum / n,8:0} {trisSum / n / 1000,7:0} {treeSum / n,6} {gc,11}";
            File.AppendAllText(Path.Combine(outDir, "bench.txt"), line + "\n");
            Debug.Log("PreviewShots bench: " + line);
            // Every real frame: the distribution, the slow frames with what ran in them, and the streaming lead.
            var detail = new System.Text.StringBuilder($"#   {name}: {FrameProbe.Summary()}\n#   {name} streaming work per frame: {FrameProbe.Summary(FrameProbe.Work)}\n#   {name}: {world?.LeadReport()}\n");
            var spikes = new List<string>(FrameProbe.Spikes);
            spikes.Sort((a, b) => string.CompareOrdinal(b.PadLeft(8), a.PadLeft(8)));
            for (int i = 0; i < math.min(15, spikes.Count); i++) detail.Append($"#   spike {spikes[i]}\n");
            // The slowest frames by streaming work (not by GPU waits): what the streaming itself costs at worst.
            float WorkOf(string line) { int k = line.LastIndexOf("work ", StringComparison.Ordinal); return k >= 0 && float.TryParse(line.Substring(k + 5), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0f; }
            spikes.Sort((a, b) => WorkOf(b).CompareTo(WorkOf(a)));
            for (int i = 0; i < math.min(15, spikes.Count); i++) if (WorkOf(spikes[i]) > 10f) detail.Append($"#   work-spike {spikes[i]}\n");
            File.AppendAllText(Path.Combine(outDir, "bench_detail.txt"), detail.ToString());
            Debug.Log("PreviewShots bench detail:\n" + detail);
        }

        /// <summary>Camera at <paramref name="from"/> (height above the ground) looking at a target point (height above its ground).</summary>
        /// <summary>
        /// The road signs (World/Signs): the nearest sign faces to the car, each from 6 m in front at eye height and the
        /// nearest two also from 30 m (the distance they are read at speed). Faces are found in the built sign meshes
        /// (vertex colour alpha 1), grouped per post.
        /// </summary>
        static void SignShots(float3 car)
        {
            var groups = new Dictionary<long, (Vector3 sum, Vector3 n, int count)>();
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (!mf.name.StartsWith("Signs") || mf.sharedMesh == null) continue;
                var m = mf.sharedMesh; var v = m.vertices; var n = m.normals; var col = m.colors;
                for (int i = 0; i < v.Length; i++)
                {
                    if (col[i].a < 0.5f) continue;
                    var w = mf.transform.TransformPoint(v[i]);
                    long key = ((long)Mathf.FloorToInt(w.x / 3f) << 32) ^ (uint)Mathf.FloorToInt(w.z / 3f) ^ ((long)Mathf.RoundToInt(Mathf.Atan2(n[i].x, n[i].z) * 2) << 56);
                    groups.TryGetValue(key, out var g);
                    groups[key] = (g.sum + w, n[i], g.count + 1);
                }
            }
            var list = new List<(Vector3 p, Vector3 n, float d)>();
            foreach (var g in groups.Values) { var p = g.sum / g.count; list.Add((p, g.n, math.distance(((float3)p).xz, car.xz))); }
            list.Sort((a, b) => a.d.CompareTo(b.d));
            Debug.Log($"PreviewShots: {list.Count} sign faces in the built sign meshes");
            for (int i = 0; i < math.min(6, list.Count); i++)
            {
                var (p, n, _) = list[i];
                float2 at = ((float3)p).xz, dir = math.normalizesafe(((float3)n).xz);
                float ground = world.HeightAt(at);
                shots.Enqueue(($"14_sign_{i}_near", () => Look(at + dir * 6f, 1.4f, at, p.y - ground)));
                if (i < 2) shots.Enqueue(($"14_sign_{i}_30m", () => Look(at + dir * 30f + new float2(dir.y, -dir.x) * 3f, 1.4f, at, p.y - ground)));
            }
        }

        /// <summary>
        /// <c>-previewLook "LAT,LON;LAT,LON"</c>: instead of the usual set, each spot (a bridge, say) seen across the nearest
        /// road from both sides 45 m out and 5 m up, from low down 25 m to the side, and along the road from 35 m back.
        /// </summary>
        static void LookShots(string spots)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            int i = 0;
            foreach (var spot in spots.Split(';'))
            {
                var ll = spot.Split(',');
                if (ll.Length != 2) continue;
                var utm = Proj.ToUtm(new LatLon(double.Parse(ll[0], inv), double.Parse(ll[1], inv)));
                float2 at = FloatingOrigin.ToWorldXZ(utm), dir = new float2(0, 1);
                if (world.Roads != null && world.Roads.Nearest(utm, 60, out var q)) { at = FloatingOrigin.ToWorldXZ(new Utm33(q.Point.x, q.Point.y)); dir = (float2)q.Tangent; }
                float2 side = new float2(dir.y, -dir.x);
                int k = i++;
                shots.Enqueue(($"17_look{k}_side_a", () => Look(at + side * 45, 5f, at, 0f)));
                shots.Enqueue(($"17_look{k}_side_b", () => Look(at - side * 45, 5f, at, 0f)));
                shots.Enqueue(($"17_look{k}_low", () => Look(at + side * 25 - dir * 10, 1.2f, at + dir * 5, -1f)));
                shots.Enqueue(($"17_look{k}_along", () => Look(at - dir * 35, 2.2f, at + dir * 10, 0.5f)));
            }
        }

        /// <summary>
        /// <c>-previewPoses "NAME|LAT,LON,UP|LAT,LON,UP;…"</c>: a camera UP m over the ground the game reports at the first point
        /// (in a road tunnel: its floor), looking at UP m over the ground at the second — the same places before and after a change
        /// (portals, inside a tunnel). A point <c>c,AHEAD,RIGHT,UP</c> is metres from the car. <c>-previewCarAt "NAME|LAT,LON,YAWDEG;…"</c>: the car is reset there (CarController.ResetTo,
        /// as the game places it) and the chase camera shot after it settled (NAME_settle, then NAME).
        /// </summary>
        static void PoseShots(CameraRig rig)
        {
            var carT = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float2 At(string latLon, out float up)
            {
                var v = latLon.Split(',');
                if (v[0] == "c")   // metres ahead of the car and to its right
                {
                    up = float.Parse(v[3], inv);
                    float2 f = math.normalizesafe(((float3)carT.forward).xz);
                    return ((float3)carT.position).xz + f * float.Parse(v[1], inv) + new float2(f.y, -f.x) * float.Parse(v[2], inv);
                }
                up = v.Length > 2 ? float.Parse(v[2], inv) : 0f;
                return FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv))));
            }
            if (poseSpec != null)
                foreach (var spec in poseSpec.Split(';'))
                {
                    var part = spec.Split('|');
                    if (part.Length < 3) continue;
                    if (part.Length > 3) PoseOptions(rig, part[0], part[3]);
                    float2 from = At(part[1], out float upFrom), to = At(part[2], out float upTo);
                    string pname = part[0];
                    shots.Enqueue(($"18_{part[0]}", () =>
                    {
                        if (rig != null) rig.enabled = false;
                        Look(from, upFrom, to, upTo);
                        // The ground the game reports along the line of sight (portals: does the road meet the tunnel floor?).
                        var sb = new System.Text.StringBuilder($"PreviewShots: pose {pname} ground from→to every 1/20:");
                        // (TunnelAt by reflection, so the tool also runs on a checkout from before tunnels, for before/after shots.)
                        var tunnelAt = typeof(TileWorld).GetMethod("TunnelAt");
                        for (int k = 0; k <= 20; k++)
                        {
                            var q = math.lerp(from, to, k / 20f);
                            bool inTube = tunnelAt != null && (bool)tunnelAt.Invoke(world, new object[] { q, null });
                            sb.Append(FormattableString.Invariant($" {world.HeightAt(q):0.0}{(inTube ? "T" : "")}"));
                        }
                        Debug.Log(sb.ToString());
                    }));
                    var pick = System.Environment.GetEnvironmentVariable("PREVIEW_PICK");
                    if (!string.IsNullOrEmpty(pick)) shots.Enqueue(($"skip_pick_{pname}", () => Pick(pname, pick)));
                }
            if (carAtSpec != null)
                foreach (var spec in carAtSpec.Split(';'))
                {
                    var part = spec.Split('|');
                    if (part.Length != 2) continue;
                    var v = part[1].Split(',');
                    float2 at = At(part[1], out _);
                    float yaw = math.radians(v.Length > 2 ? float.Parse(v[2], inv) : 0f);
                    var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                    shots.Enqueue(($"19_{part[0]}_settle", () => { if (rig != null) rig.enabled = true; car.ResetTo(at, yaw); }));
                    shots.Enqueue(($"19_{part[0]}", () => { }));
                }
        }

        /// <summary>PREVIEW_PICK="x,y;x,y" (0..1 from the left and the top): after each pose the log names the meshes drawn at those pixels, nearest first, with where they are hit.</summary>
        static void Pick(string pose, string at)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; 
            foreach (var one in at.Split(';'))
            {
                var v = one.Split(','); var ray = cam.ViewportPointToRay(new Vector3(float.Parse(v[0], inv), 1 - float.Parse(v[1], inv), 0)); var hits = new List<(float d, string what)>();
                foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                {
                    if (!r.enabled || !r.bounds.IntersectRay(ray)) continue; var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                    var m = mf.sharedMesh; using var data = UnityEditor.MeshUtility.AcquireReadOnlyMeshData(m); var md = data[0]; var ps = new Unity.Collections.NativeArray<Vector3>(md.vertexCount, Unity.Collections.Allocator.Temp); md.GetVertices(ps);
                    var o = r.transform.InverseTransformPoint(ray.origin); var dir = r.transform.InverseTransformVector(ray.direction);
                    for (int s = 0; s < md.subMeshCount; s++)
                    {
                        var sub = md.GetSubMesh(s); if (sub.topology != MeshTopology.Triangles) continue; var ix = new Unity.Collections.NativeArray<int>(sub.indexCount, Unity.Collections.Allocator.Temp); md.GetIndices(ix, s);
                        for (int t = 0; t + 2 < ix.Length; t += 3)
                        {
                            Vector3 a = ps[ix[t]], b = ps[ix[t + 1]] - a, c = ps[ix[t + 2]] - a, n = Vector3.Cross(b, c); float det = -Vector3.Dot(dir, n); if (Mathf.Abs(det) < 1e-9f) continue;
                            Vector3 ao = o - a, dao = Vector3.Cross(ao, dir); float u = Vector3.Dot(c, dao) / det, w = -Vector3.Dot(b, dao) / det, d = Vector3.Dot(ao, n) / det; if (u < 0 || w < 0 || u + w > 1 || d < 0.05f) continue;
                            var h = ray.origin + ray.direction * d; var q = FloatingOrigin.ToUtm(new float2(h.x, h.z)); var nn = r.transform.TransformDirection(n).normalized;
                            hits.Add((d, FormattableString.Invariant($"{d:0.0} m {r.name} / {(s < r.sharedMaterials.Length && r.sharedMaterials[s] != null ? r.sharedMaterials[s].name : "-")} {(det > 0 ? "front" : "back")} E{q.E:0.0} N{q.N:0.0} y {h.y:0.00} normal {nn.x:0.0},{nn.y:0.0},{nn.z:0.0}")));
                        }
                    }
                }
                hits.Sort((p, q) => p.d.CompareTo(q.d)); var c0 = FloatingOrigin.ToUtm(new float2(ray.origin.x, ray.origin.z)); Debug.Log(FormattableString.Invariant($"PICK {pose} {one} camera E{c0.E:0.0} N{c0.N:0.0} y {ray.origin.y:0.00}: ") + string.Join(" | ", hits.ConvertAll(h => h.what).GetRange(0, math.min(5, hits.Count))));
            }
        }

        /// <summary>
        /// A pose's optional fourth part "KEY=VALUE,…", which holds for the poses after it too: <c>t</c> the time (as -previewTimes; the season,
        /// the verges and the snow get 15 s to follow), <c>w</c> the weather, <c>fov</c> the vertical field of view (a photo's), <c>tone</c> the tone curve (1 Neutral, 2 ACES), <c>_Name</c> a shader's global number (A/B).
        /// </summary>
        static void PoseOptions(CameraRig rig, string name, string options)
        {
            foreach (var one in options.Split(','))
            {
                var kv = one.Split('=');
                float v = 0f;
                if (kv.Length != 2 || kv[0] != "t" && kv[0] != "w" && !float.TryParse(kv[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)) { Debug.Log($"PreviewShots: pose {name}, cannot read '{one}'"); continue; }
                shots.Enqueue(($"skip_{name}", () =>
                {
                    if (rig != null) rig.enabled = false;
                    if (kv[0] == "t") { if (TimeChoice.Parse(kv[1]) is TimeChoice t) game.Sky.Choose(t); }
                    else if (kv[0] == "w") game.Sky.WeatherMode = WeatherChoice.Parse(kv[1]) ?? game.Sky.WeatherMode;
                    else if (kv[0] == "fov") cam.fieldOfView = v;
                    else if (kv[0] == "tone") { if (game.Style.PostProfile.TryGet<UnityEngine.Rendering.Universal.Tonemapping>(out var tm)) tm.mode.value = (UnityEngine.Rendering.Universal.TonemappingMode)(int)v; }
                    else Shader.SetGlobalFloat(kv[0], v);
                }));
                if (kv[0] == "t" || kv[0] == "w") for (int i = 0; i < 25; i++) shots.Enqueue(($"skip_{name}_{i}", () => { }));
            }
        }

        /// <summary>
        /// <c>-previewHouses</c>: instead of the usual set, close-ups of the houses near the car (Rally/House): the nearest house of each
        /// kind seen from 14 m (from 3 × its size for big ones) at eye height, three-quarter on, then two street views across
        /// the nearest houses. Each shot's house is logged with its style.
        /// </summary>
        static void HouseShots(float3 car)
        {
            var set = world.BuildingsAt(FloatingOrigin.ToUtm(car.xz));
            if (set == null || set.Count == 0) { Debug.Log("PreviewShots: no houses in the car's tile"); return; }
            var utmCar = FloatingOrigin.ToUtm(car.xz);
            var order = new List<int>();
            for (int k = 0; k < set.Count; k++) order.Add(k);
            float D(int k) => (float)math.distance(set.Boxes[k].Centre, new double2(utmCar.E, utmCar.N));
            order.Sort((a, b) => D(a).CompareTo(D(b)));
            var seen = new HashSet<HouseKind>();
            int n = 0;
            foreach (int k in order)
            {
                var st = set.Styles[k];
                if (!seen.Add(st.Kind) && n >= 4) continue;
                if (n >= 10) break;
                var box = set.Boxes[k];
                float2 at = FloatingOrigin.ToWorldXZ(new Utm33(box.Centre.x, box.Centre.y));
                // The long side's outward normal (Yaw: the long axis's bearing), turned 35° for a three-quarter view.
                float2 axis = new float2(math.sin(box.Yaw), math.cos(box.Yaw)), side = new float2(axis.y, -axis.x);
                float2 view = math.normalize(side * math.cos(0.6f) + axis * math.sin(0.6f));
                if (math.dot(view, car.xz - at) < 0) view = -view;   // from the street side (the car's)
                float dist = math.max(14f, math.max(box.HalfLength, box.HalfWidth) * 3f);
                int idx = n++;
                Debug.Log($"PreviewShots: house {idx} {st.Kind} {st.Era} {st.Region} wall {st.Wall} trim {st.Trim} roof {st.Roof} {st.Shape} {st.PitchDeg}° clad {st.Cladding} win {st.Window} storeys {st.Storeys} at {box.Centre.x:F0},{box.Centre.y:F0}");
                shots.Enqueue(($"20_house_{idx}_{st.Kind}", () => Look(at + view * dist, 1.7f, at, box.Height * 0.45f)));
            }
            if (order.Count > 0)
            {
                var b0 = set.Boxes[order[0]];
                float2 a0 = FloatingOrigin.ToWorldXZ(new Utm33(b0.Centre.x, b0.Centre.y));
                float2 dir = math.normalizesafe(a0 - car.xz, new float2(1, 0));
                shots.Enqueue(("20_street_a", () => Look(car.xz - dir * 10f, 1.7f, a0 + dir * 30f, 2f)));
                shots.Enqueue(("20_street_high", () => Look(car.xz - dir * 60f, 25f, a0, 0f)));
            }
        }

        static void DamageShots()
        {
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            ref var s = ref ctl.State;
            s.Damage.Engine = 0.6f; s.Damage.Radiator = 0.5f; s.Damage.Puncture(1);
            var ct = ctl.transform;
            float3 cp = ct.position; float2 cf = math.normalizesafe(((float3)ct.forward).xz), cr = new float2(cf.y, -cf.x);
            void Front() => Look(cp.xz + cf * 6f + cr * 4f, 1.6f, cp.xz + cf * 0.5f, 0.8f);
            shots.Enqueue(("18_damage_warmup", Front));   // the smoke needs a second or two to build
            shots.Enqueue(("18_damage_warmup2", Front));
            shots.Enqueue(("18_damage_front", Front));
            shots.Enqueue(("18_damage_wheel", () => Look(cp.xz + cf * 5.5f + cr * 1.4f, 0.45f, cp.xz + cf * 1.2f + cr * 0.6f, 0.35f)));   // head-on: the lean and the sag show from the front
            shots.Enqueue(("18_damage_chase", () => Look(cp.xz - cf * 7f, 1.9f, cp.xz + cf * 2f, 0.6f)));
        }

        static void Look(float2 from, float up, float2 at, float atUp, float atGround = float.NaN)
        {
            ClearLineup();
            float y0 = world.HeightAt(from) + up;
            float y1 = (float.IsNaN(atGround) ? world.HeightAt(at) : atGround) + atUp;
            var p = new Vector3(from.x, y0, from.y);
            cam.transform.position = p;
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(at.x, y1, at.y) - p, Vector3.up);
        }

        static readonly List<GameObject> lineup = new List<GameObject>();
        static void ClearLineup()
        {
            foreach (var g in lineup) UnityEngine.Object.Destroy(g);
            lineup.Clear();
        }

        /// <summary>A far tree's picture outside the forest's draw: which species.</summary>
        static void FarKind(MeshRenderer r, int species) { var p = new MaterialPropertyBlock(); p.SetFloat("_FarKind", species); p.SetVector("_LodFade", new Vector4(-1, 1e6f, 0, 0)); r.SetPropertyBlock(p); }

        /// <summary>Species side by side on a grass plane 3 km below the world, so nothing else is in the frame.</summary>
        static void Lineup(VegetationSetSO set, int lod)
        {
            ClearLineup();
            var origin = new Vector3(0, -3000, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.position = origin; ground.transform.localScale = new Vector3(20, 1, 20);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.30f, 0.36f, 0.18f));
            ground.GetComponent<Renderer>().sharedMaterial = gm;
            lineup.Add(ground);
            float x = -26;
            float[] gap = { 12, 12, 11, 8, 4 };
            for (int s = 0; s < set.Prototypes.Length; s++)
            {
                var p = set.Prototypes[s];
                var mesh = lod < 3 ? (p.Lods != null && p.Lods.Length > 0 ? p.Lods[math.min(lod, p.Lods.Length - 1)] : null) : set.FarQuad;
                var mat = lod < 3 ? p.Material : set.FarMaterial;
                var go = new GameObject("lineup " + p.Name);
                go.transform.position = origin + new Vector3(x, 0, 0);
                go.transform.rotation = Quaternion.Euler(0, 30 * s, 0);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                if (lod == 3) FarKind(mr, s);
                lineup.Add(go);
                x += gap[math.min(s, gap.Length - 1)] + (s + 1 < gap.Length ? gap[s + 1] : 0) * 0.5f;   // (more species than gaps: the last gap again)
            }
            cam.transform.position = origin + new Vector3(-4, 9, -48);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0, 6, 0) + origin - cam.transform.position);
        }

        /// <summary>-previewTrees: at chase height inside the densest birch stand near the car (most birches within 15 m).</summary>
        static void BirchWoodShot(float3 c, NativeList<TreeHit> hits)
        {
            var birches = new List<float2>();
            foreach (var h in hits) if (h.Species == 2) birches.Add(FloatingOrigin.ToWorldXZ(new Utm33(h.Position.x, h.Position.y)));
            if (birches.Count > 4000) birches.RemoveRange(4000, birches.Count - 4000);
            int best = -1, bestN = 0;
            for (int i = 0; i < birches.Count; i++)
            {
                int n = 0;
                for (int j = 0; j < birches.Count; j++) if (math.distancesq(birches[i], birches[j]) < 225) n++;
                if (n > bestN) { bestN = n; best = i; }
            }
            if (best < 0) { Debug.Log("PreviewShots: no birch stand near the car"); return; }
            var at = birches[best];
            var dir = math.normalizesafe(at - c.xz, new float2(1, 0));
            Debug.Log($"PreviewShots: birch stand of {bestN} within 15 m at {FloatingOrigin.ToUtm(at)}");
            shots.Enqueue(("15_birch_wood", () => Look(at - dir * 6, 2.2f, at + dir * 40, 3f)));
            shots.Enqueue(("15_birch_wood_edge", () => Look(at - dir * 45, 2.2f, at, 4f)));
        }

        /// <summary>-previewTrees: birch and mountain birch on the studio plane from <paramref name="dist"/> m, each at the LOD the renderer picks there.</summary>
        static void StudioBirch(VegetationSetSO set, float dist)
        {
            ClearLineup();
            var origin = new Vector3(0, -3000, 0);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.position = origin; ground.transform.localScale = new Vector3(100, 1, 100);
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.30f, 0.36f, 0.18f));
            ground.GetComponent<Renderer>().sharedMaterial = gm;
            lineup.Add(ground);
            float spread = Mathf.Max(4f, dist * 0.12f);
            for (int s = 2; s <= 3; s++)
            {
                var p = set.Prototypes[s];
                var lods = set.LodFor(s, 1000);
                int lod = dist < lods.x ? 0 : dist < lods.y ? 1 : dist < lods.z ? 2 : 3;
                var go = new GameObject("studio " + p.Name);
                go.transform.position = origin + new Vector3(s == 2 ? -spread : spread, 0, 0);
                go.AddComponent<MeshFilter>().sharedMesh = lod < 3 ? p.Lods[lod] : set.FarQuad;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterial = lod < 3 ? p.Material : set.FarMaterial;
                if (lod == 3) FarKind(mr, s);
                lineup.Add(go);
            }
            cam.transform.position = origin + new Vector3(0, 1.7f, -dist);
            cam.transform.rotation = Quaternion.LookRotation(new Vector3(0, 6, 0) + origin - cam.transform.position);
        }

        static void Save(string name)
        {
            if (name.StartsWith("skip")) { cam.targetTexture = null; return; }   // -previewStage: frames for the rig to settle
            if (name.EndsWith("_capture")) name = name.Substring(0, name.Length - 8);
            else if (name == "01_chase") { cam.targetTexture = null; return; }   // first frame: let the rig settle into the target
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            if (roadLookSpec != null) RenderBlackAgain(tex);
            RenderTexture.active = prev;
            cam.targetTexture = null;
            string path = Path.Combine(outDir, (live ? "live_" : "fake_") + (noCompute ? "gl2_" : "") + name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            MeetMeasure(name, tex);
            UnityEngine.Object.DestroyImmediate(tex);
            Debug.Log("PreviewShots: saved " + path);
        }

        // ---- -previewGlide: the car moves along the stage line (free drive: along the road under it) at exactly -previewDriveKmh,
        // every frame, whatever the physics does — a drive that never gets stuck, so the streaming is what is measured. ----
        static bool glide;
        static Rally.Vehicle.CarController glideCar;
        static float glideS;
        static float2 glideDir;

        /// <summary>Glide once per player-loop frame, before the scripts' Update (so GameController sees the new pose and velocity).</summary>
        static void HookGlide(bool on)
        {
            var loop = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop();
            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
                var subs = new List<UnityEngine.LowLevel.PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
                subs.RemoveAll(x => x.type == typeof(PreviewShots));
                if (on) subs.Insert(0, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(PreviewShots), updateDelegate = Glide });
                loop.subSystemList[i].subSystemList = subs.ToArray();
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>The glide's speed now (m/s): -previewDriveKmh, but stopped while the game freezes the car (the old LOADING AHEAD
        /// hold) and eased to the stream governor's cap (CarState.Governor, read by reflection so a baseline without it builds).</summary>
        static float GlideSpeed(float dt)
        {
            float want = driveKmh / 3.6f;
            if (glideV < 0f) glideV = want;   // the glide starts at speed, as before
            if (glideCar.Frozen) return glideV = 0f;
            if (governorField?.GetValue(glideCar.State) is float g && g > 0f) want = math.min(want, g);
            glideV = glideV > want ? math.max(want, glideV - 2.5f * dt) : math.min(want, glideV + 3f * dt);
            return glideV;
        }
        static float glideV = -1f;
        /// <summary>Metres the glide has moved (stages, endless and free drive alike).</summary>
        static float glideOdo;
        static readonly FieldInfo governorField = typeof(Rally.Vehicle.CarState).GetField("Governor");

        /// <summary>
        /// -previewCpuSlow K: a K times slower main thread, as a phone (2026-12-19, the road-first survey): every frame sleeps (K − 1) × the
        /// previous frame's own work, so frames, the streaming budget per second and every time-sliced build go K times slower while
        /// the glide's speed stays real. The desktop editor kept up at 360 km/h without it.
        /// </summary>
        static void SlowCpu()
        {
            if (cpuSlow <= 1f) return;
            double now = System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            double sleep = 0;
            if (slowLastAt > 0) sleep = Math.Min(400.0, Math.Max(0.0, now - slowLastAt - slowLastSleep) * (cpuSlow - 1f));
            slowLastAt = now; slowLastSleep = sleep;
            if (sleep >= 1) System.Threading.Thread.Sleep((int)sleep);
        }
        static float cpuSlow = 1f;
        static double slowLastAt, slowLastSleep;

        static void Glide()
        {
            SlowCpu();
            if (glideCar == null || game == null || game.Phase != Phase.Racing) return;
            float dt = Time.deltaTime;
            float v = GlideSpeed(dt);
            var route = (Rally.Track.IRoute)typeof(GameController).GetField("route", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            float2 xz; float yaw;
            if (route != null && !route.Free)
            {
                if (glideS < 0) glideS = route.Nearest(glideCar.State.Pos.xz, 200f).S;
                glideS = math.min(glideS + v * dt, route.Length - 1f);
                var p = route.SampleAtDistance(glideS);
                xz = p.XZ; yaw = p.Yaw;
            }
            else
            {
                var from = glideCar.State.Pos.xz;
                var pos = from + glideDir * v * dt;
                if (world.Roads != null && world.Roads.Nearest(FloatingOrigin.ToUtm(pos), 40, out var q))
                {
                    var t = math.normalizesafe((float2)q.Tangent);
                    if (math.dot(t, glideDir) < 0) t = -t;
                    var on = FloatingOrigin.ToWorldXZ(new Utm33(q.Point.x, q.Point.y));
                    if (math.distance(on, from) < v * dt * 0.3f) t = -t;   // a dead end: turn round
                    glideDir = t; pos = on;
                }
                else glideDir = -glideDir;
                xz = pos; yaw = math.atan2(glideDir.x, glideDir.y);
            }
            glideOdo += v * dt;
            glideCar.ResetTo(xz, yaw);
            glideCar.State.Vel = new float2(math.sin(yaw), math.cos(yaw)) * v;
            // The game reads the speed before the car's own step this frame: ResetTo zeroed it, and with 0 the stream saw a parked car
            // (no LOADING AHEAD hold could ever start in a glide, its lead was the 10 m/s floor). 2026-12-19.
            glideCar.State.Speed = glideCar.State.VF = v;
            glideCar.State.Throttle = 1f;
        }

        static void Fail(string why) { Debug.LogError("PreviewShots: " + why); Finish(1); }

        static double driveWaitUntil;
        static float driveDeadline = 600f;
        static string lastTerrainWait;
        static void NoteTerrainWait(string msg, string stack, LogType type)
        {
            if (msg.Contains("DTM paused") || msg.Contains("waiting for terrain")) lastTerrainWait = msg.Length > 200 ? msg.Substring(0, 200) : msg;
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            HookGlide(false);
            ClearLineup();
            if (cam != null) cam.targetTexture = null;
            if (rt != null) rt.Release();
            if (benchRt != null) benchRt.Release();
            if (blur != null) blur.active = blurWasActive;
            EditorApplication.ExitPlaymode();
            EditorSettings.enterPlayModeOptionsEnabled = oldOptionsEnabled;   // leave the project settings as they were
            EditorSettings.enterPlayModeOptions = oldOptions;
            // Straight away, not on delayCall: a script change made while playing recompiles on the way out and the
            // domain reload drops a pending delayCall, leaving a batchmode editor idling forever.
            EditorApplication.Exit(code);
        }
    }
}
