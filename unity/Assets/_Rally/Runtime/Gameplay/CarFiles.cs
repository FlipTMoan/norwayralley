using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.Vehicle;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The garage of the web build: every car is a file of its own beside the build (<c>cars/volvo240-1a2b….bundle</c>, made by
    /// Editor/CarBundles), fetched when somebody drives it: the player, an AI opponent or a friend. Before 2026-12-23 all eight
    /// came with the game's data file. The names stand in Resources/CarFiles.txt, one "id file" a line, "shared" for what the
    /// cars have in common; without that file (the editor) the scene's prefabs are used and nothing here runs.
    /// </summary>
    public sealed class CarFiles
    {
        const string SharedId = "shared";
        /// <summary>The ten kinds of trees after the first six (TreeKindsSO) lie beside the cars, a file phones never ask for.</summary>
        public const string TreesId = "trees";
        const int TimeoutMs = 60000, Tries = 3;

        readonly Dictionary<string, string> files;
        readonly Func<string, Task<byte[]>> fetch;
        readonly Dictionary<CarKind, Task<GameObject>> cars = new Dictionary<CarKind, Task<GameObject>>();
        Task<AssetBundle> shared;

        public CarFiles(Dictionary<string, string> files, Func<string, Task<byte[]>> fetch) { this.files = files; this.fetch = fetch; Kinds = Array.FindAll(Garage.Choosable, k => files.ContainsKey(Garage.Info(k).Id)); }

        /// <summary>The build's list, or null where the cars are in the scene.</summary>
        public static CarFiles FromBuild()
        {
            var list = Resources.Load<TextAsset>("CarFiles");
            if (list == null) return null;
            var page = new Uri(Application.absoluteURL);
            return new CarFiles(Parse(list.text), f => Http.GetBytes(new Uri(page, "cars/" + f).AbsoluteUri, TimeoutMs, CancellationToken.None));
        }

        public static Dictionary<string, string> Parse(string text)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var line in text.Split('\n'))
            {
                var p = line.Trim().Split(' ');
                if (p.Length == 2) d[p[0]] = p[1];
            }
            return d;
        }

        /// <summary>The cars of the build in chooser order.</summary>
        public readonly CarKind[] Kinds;

        /// <summary>The car's prefab when it is here, else null.</summary>
        public GameObject Ready(CarKind kind) => cars.TryGetValue(kind, out var t) && t.Status == TaskStatus.RanToCompletion ? t.Result : null;

        /// <summary>Fetches the car once; a download that failed for good is asked again by the next call.</summary>
        public Task<GameObject> Get(CarKind kind)
        {
            if (cars.TryGetValue(kind, out var t) && !t.IsFaulted && !t.IsCanceled) return t;
            return cars[kind] = Load(kind);
        }

        Task<Rally.World.TreeKindsSO> trees;
        /// <summary>The tree kinds' file, fetched once; null in a build without it. Asked again after a failure.</summary>
        public Task<Rally.World.TreeKindsSO> Trees() => trees != null && !trees.IsFaulted && !trees.IsCanceled ? trees : trees = LoadTrees();

        async Task<Rally.World.TreeKindsSO> LoadTrees()
        {
            if (!files.ContainsKey(TreesId)) return null;
            float t0 = Time.realtimeSinceStartup;
            var bundle = await Open(TreesId);
            var req = bundle.LoadAllAssetsAsync<Rally.World.TreeKindsSO>();
            while (!req.isDone) await Task.Yield();
            RallyLog.Info(FormattableString.Invariant($"tree kinds: ready after {Time.realtimeSinceStartup - t0:0.0} s"));
            return (Rally.World.TreeKindsSO)req.asset;
        }

        async Task<GameObject> Load(CarKind kind)
        {
            float t0 = Time.realtimeSinceStartup;
            if (shared == null || shared.IsFaulted) shared = Open(SharedId);
            var common = shared;
            var own = Open(Garage.Info(kind).Id);
            await common;
            var bundle = await own;
            var req = bundle.LoadAllAssetsAsync<GameObject>();
            while (!req.isDone) await Task.Yield();
            var prefab = (GameObject)req.asset;
            if (prefab == null) throw new Exception($"no car in {files[Garage.Info(kind).Id]}");
            RallyLog.Info(FormattableString.Invariant($"car file: {Garage.Info(kind).Name} ready after {Time.realtimeSinceStartup - t0:0.0} s"));
            return prefab;
        }

        async Task<AssetBundle> Open(string id)
        {
            byte[] bytes = null;
            for (int i = 1; bytes == null; i++)
                try { bytes = await fetch(files[id]); }
                catch (Exception e) when (i < Tries) { RallyLog.Warn($"car file: {files[id]} try {i}: {e.Message}"); }
            var req = AssetBundle.LoadFromMemoryAsync(bytes);
            while (!req.isDone) await Task.Yield();
            return req.assetBundle != null ? req.assetBundle : throw new Exception($"{files[id]} is not a car file ({bytes.Length} bytes)");
        }
    }
}
