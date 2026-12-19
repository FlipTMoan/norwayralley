using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Profiling;

namespace Rally.Editor
{
    /// <summary>
    /// Memory over repeated stage loads (the WebGL "abort(OOM)" of 2026-11-23): plays the bootstrap scene, loads each query of
    /// <c>-memQueries "q1|q2|…"</c> in turn every <c>-memEvery</c> seconds for <c>-memRounds</c> rounds (MY ROUTES drives do the
    /// same LoadFromQuery), and logs every 5 s the allocated / reserved / managed memory, the live meshes, textures, materials and
    /// GameObjects (count and MB), and at each load the meshes by name. <c>-memLive</c>: the real services (else the fake sources);
    /// <c>-memNoCompute</c>: the WebGL 2 path (CPU scatter), so it runs with <c>-nographics</c>.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.MemoryProbe.Run -memLive -memQueries "?route=…|?route=…" -memOut FILE</c>
    /// </summary>
    public static class MemoryProbe
    {
        static string[] queries;
        static float every;
        static int rounds, index = -1;
        static double started, nextLoad, nextLog;
        static StreamWriter log;
        static GameController game;

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            bool live = Array.IndexOf(args, "-memLive") >= 0;
            GpuCaps.ForceNoCompute = Array.IndexOf(args, "-memNoCompute") >= 0;   // the WebGL 2 path, for -nographics runs
            queries = (Arg(args, "-memQueries") ?? "?drive=59.0320,6.0650|?drive=59.0620,6.0650").Split('|');
            every = float.Parse(Arg(args, "-memEvery") ?? "60", System.Globalization.CultureInfo.InvariantCulture);
            rounds = int.Parse(Arg(args, "-memRounds") ?? "2");
            log = new StreamWriter(Arg(args, "-memOut") ?? "Logs/memory.txt") { AutoFlush = true };
            EditorSceneManager.OpenScene(SceneBuilder.ScenePath);
            var g = UnityEngine.Object.FindAnyObjectByType<GameController>();
            g.UseFakeSources = !live;
            g.EditorQuery = queries[0];
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
            Write($"MemoryProbe: {(live ? "live" : "fake")} {queries.Length} queries × {rounds} rounds, {every:0} s each");
        }

        static string Arg(string[] a, string name) { int i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

        static void Write(string line) { Debug.Log(line); log.WriteLine(line); }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            double now = EditorApplication.timeSinceStartup;
            if (started == 0) { started = now; nextLoad = now + every; nextLog = now; index = 0; }
            if (game == null) game = UnityEngine.Object.FindAnyObjectByType<GameController>();
            if (now >= nextLog) { nextLog = now + 5; Sample(now - started, false); }
            if (now < nextLoad) return;
            Sample(now - started, true);
            index++;
            if (index >= queries.Length * rounds)
            {
                Write("MemoryProbe: done");
                EditorApplication.update -= Tick;
                log.Dispose();
                EditorApplication.Exit(0);
                return;
            }
            nextLoad = now + every;
            Write($"MemoryProbe: load {index} {queries[index % queries.Length]}");
            _ = game.LoadFromQuery(queries[index % queries.Length]);
        }

        static void Sample(double t, bool detail)
        {
            const double MB = 1048576.0;
            GC.Collect();   // what stays, not the garbage of the last answers
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>();
            var textures = Resources.FindObjectsOfTypeAll<Texture>();
            long meshBytes = 0, texBytes = 0;
            var byName = new Dictionary<string, (int n, long bytes)>();
            foreach (var m in meshes)
            {
                long b = Profiler.GetRuntimeMemorySizeLong(m);
                meshBytes += b;
                byName.TryGetValue(m.name, out var e);
                byName[m.name] = (e.n + 1, e.bytes + b);
            }
            foreach (var x in textures) texBytes += Profiler.GetRuntimeMemorySizeLong(x);
            int materials = Resources.FindObjectsOfTypeAll<Material>().Length;
            int gos = UnityEngine.Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include).Length;
            var world = game != null ? (TileWorld)typeof(GameController).GetField("world", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game) : null;
            var st = world != null ? world.GetStats() : default;
            Write($"mem t={t:0} load={index} alloc={Profiler.GetTotalAllocatedMemoryLong() / MB:0} reserved={Profiler.GetTotalReservedMemoryLong() / MB:0} " +
                $"monoUsed={Profiler.GetMonoUsedSizeLong() / MB:0} monoHeap={Profiler.GetMonoHeapSizeLong() / MB:0} meshes={meshes.Length}/{meshBytes / MB:0}MB " +
                $"textures={textures.Length}/{texBytes / MB:0}MB materials={materials} gameObjects={gos} tiles={st.CoarseLoaded}+{st.FineLoaded} heights={st.Bytes / MB:0}MB");
            if (detail)
                foreach (var kv in byName.OrderByDescending(kv => kv.Value.bytes).Take(12))
                    Write($"  mesh {kv.Key}: {kv.Value.n} × = {kv.Value.bytes / MB:0.0} MB");
        }
    }
}
