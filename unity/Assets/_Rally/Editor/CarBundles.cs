using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Rally.Gameplay;
using Rally.Net;
using Rally.Vehicle;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rally.Editor
{
    /// <summary>
    /// The web build's cars as files of their own (<see cref="CarFiles"/>): one asset bundle per garage prefab and "shared" with
    /// what two or more of them use (the Lit shader, the smoke and mud materials). <see cref="Make"/> runs before the player is
    /// built and writes the list the game reads, <see cref="OnProcessScene"/> takes the prefabs out of the built scene,
    /// <see cref="CopyTo"/> puts the files beside the build. The editor and the play mode tests keep the scene's prefabs.
    /// </summary>
    public sealed class CarBundles : IProcessSceneWithReport
    {
        const string Dir = "Build/Cars", ListPath = "Assets/_Rally/Runtime/Gameplay/Resources/CarFiles.txt";
        public const string Manifest = Dir + "/Cars.manifest";
        static readonly List<(string from, string to)> made = new List<(string, string)>();
        static bool building;

        public static void Make()
        {
            var cars = Garage.Choosable.Select(k => (id: Garage.Info(k).Id, path: CarGarageBuilder.PrefabPath(k))).Where(c => File.Exists(c.path)).ToArray();
            var common = cars.SelectMany(c => AssetDatabase.GetDependencies(c.path, true)).GroupBy(p => p).Where(g => g.Count() > 1).Select(g => g.Key)
                .Where(p => !p.EndsWith(".cs") && !p.EndsWith(".hlsl")).ToArray();
            var builds = cars.Select(c => new AssetBundleBuild { assetBundleName = c.id, assetNames = new[] { c.path } })
                .Append(new AssetBundleBuild { assetBundleName = "shared", assetNames = common })
                .Append(new AssetBundleBuild { assetBundleName = CarFiles.TreesId, assetNames = new[] { TreeBuilder.KindsPath } }).ToArray();   // the tree kinds phones do not draw (TreeKindsSO)
            Directory.CreateDirectory(Dir);
            if (BuildPipeline.BuildAssetBundles(Dir, builds, BuildAssetBundleOptions.StrictMode, BuildTarget.WebGL) == null) throw new Exception("the car files were not built");
            made.Clear();
            var list = new StringBuilder();
            foreach (var b in builds)
            {
                string from = $"{Dir}/{b.assetBundleName}";
                using var md5 = MD5.Create();
                string to = $"{b.assetBundleName}-{BitConverter.ToString(md5.ComputeHash(File.ReadAllBytes(from))).Replace("-", "").Substring(0, 16).ToLowerInvariant()}.bundle";
                made.Add((from, to));
                list.Append(b.assetBundleName).Append(' ').Append(to).Append('\n');
                Debug.Log($"CarBundles: {to} {new FileInfo(from).Length / 1024} KB");
            }
            Directory.CreateDirectory(Path.GetDirectoryName(ListPath));
            File.WriteAllText(ListPath, list.ToString());
            AssetDatabase.ImportAsset(ListPath);
            building = true;
        }

        /// <summary>The files beside the build, and their names in cars/files.txt (publish-web.sh keeps the previous build's for one more publish).</summary>
        public static void CopyTo(string outputDir)
        {
            string dir = Path.Combine(outputDir, "cars");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            foreach (var (from, to) in made) File.Copy(from, Path.Combine(dir, to));
            File.WriteAllLines(Path.Combine(dir, "files.txt"), made.Select(m => m.to));
        }

        public static void Done() { building = false; AssetDatabase.DeleteAsset(ListPath); }

        public int callbackOrder => 0;

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (!building || report == null) return;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var g in root.GetComponentsInChildren<GameController>(true)) { g.CarPrefab = null; g.CarPrefabs = new GameObject[0]; g.TreeKinds = null; }
                foreach (var v in root.GetComponentsInChildren<GhostCarView>(true)) v.Prefabs = new GhostCarView.KindPrefab[0];
            }
        }
    }
}
