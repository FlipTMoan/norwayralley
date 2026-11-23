using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Rally.Tests.Play
{
    /// <summary>
    /// "abort(OOM)" in the browser after a while of driving (2026-11-23): meshes and materials made in code are not freed with
    /// their GameObjects, and the game never calls UnloadUnusedAssets, so a tile's ribbon rebuilt after a regrade, an unloaded
    /// tile's ribbon and water, and every stage's car copies stayed in the wasm heap for good. Stage reloads and tiles streaming
    /// out and in must give their meshes back: the meshes and materials nothing draws (by name) must not grow.
    /// </summary>
    public class MemoryTests
    {
        [UnityTest]
        public IEnumerator StageReloadsAndTileTurnover_DoNotLeakMeshesOrMaterials()
        {
            using var watch = new LogWatch();
            SceneManager.LoadScene("Assets/_Rally/Scenes/Rally.unity");
            yield return null;
            var game = Object.FindAnyObjectByType<GameController>();
            float until = Time.realtimeSinceStartup + 20f;
            while (game.Phase != Phase.Intro && Time.realtimeSinceStartup < until) yield return null;
            Assert.AreEqual(Phase.Intro, game.Phase, "the world did not load");
            var here = Proj.ToLatLon(FloatingOrigin.ToUtm(Object.FindAnyObjectByType<CarController>().transform.position));

            Dictionary<string, int> baseline = null, baseMaterials = null;
            for (int load = 0; load < 5; load++)
            {
                var task = game.LoadFromQuery(ShareLinks.Drive(new LatLon(here.Lat + (load % 2) * 0.03, here.Lon)));
                until = Time.realtimeSinceStartup + 30f;
                while (!task.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
                Assert.IsTrue(task.IsCompleted && !task.IsFaulted, $"load {load}: " + task.Exception);
                // Let the world settle (roads graded again as neighbours land, water and houses built), then step the car
                // out of its tiles and back so tiles unload and load again within the stage.
                yield return Wait(4f);
                if (load >= 2)
                {
                    var car = Object.FindAnyObjectByType<CarController>();
                    var start = ((float3)car.transform.position).xz;
                    car.ResetTo(start + new float2(6000f, 0f), 0f);
                    yield return Wait(4f);
                    car.ResetTo(start, 0f);
                    yield return Wait(4f);
                }
                if (load == 2) { baseline = Undrawn<Mesh>(); baseMaterials = Undrawn<Material>(); }
            }
            string grown = Grown(baseline, Undrawn<Mesh>()) + Grown(baseMaterials, Undrawn<Material>());
            Assert.IsEmpty(grown, "meshes / materials nothing draws grew over two more stage loads (name: before → after)");
            // The ribbon of every shown or hidden tile is the only owner of its mesh.
            int ribbons = Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include).Count(f => f.name.StartsWith("Ribbon "));
            int ribbonMeshes = Resources.FindObjectsOfTypeAll<Mesh>().Count(m => m.name == "RoadRibbon");
            Assert.AreEqual(ribbons, ribbonMeshes, "one RoadRibbon mesh per ribbon object");
            Assert.IsEmpty(watch.Problems, watch.Summary);
        }

        /// <summary>Answers that land together are parsed a frame's budget at a time, and only a few cache reads are in flight.</summary>
        [UnityTest]
        public IEnumerator ParseBudget_SpreadsLargeAnswersOverFrames()
        {
            yield return null;
            var frames = new List<int>();
            async System.Threading.Tasks.Task One() { await Rally.Geo.ParseBudget.Take(5 << 20); frames.Add(Time.frameCount); }
            var all = System.Threading.Tasks.Task.WhenAll(One(), One(), One());
            float until = Time.realtimeSinceStartup + 5f;
            while (!all.IsCompleted && Time.realtimeSinceStartup < until) yield return null;
            Assert.IsTrue(all.IsCompleted, "the parses waited for ever");
            Assert.AreEqual(3, frames.Distinct().Count(), "5 MB + 5 MB is over the 8 MB of one frame: three frames for three answers");
            // Reads: MaxReads at once, the next one waits until a slot is handed back.
            var slots = new List<System.Threading.Tasks.Task>();
            for (int k = 0; k <= Rally.Geo.ParseBudget.MaxReads; k++) slots.Add(Rally.Geo.ParseBudget.EnterRead());
            Assert.AreEqual(Rally.Geo.ParseBudget.MaxReads, slots.Count(t => t.IsCompleted), "MaxReads reads in flight, the next one waits");
            Rally.Geo.ParseBudget.LeaveRead();
            Assert.IsTrue(slots[Rally.Geo.ParseBudget.MaxReads].IsCompleted, "a slot handed back goes to the waiting read");
            for (int k = 0; k < Rally.Geo.ParseBudget.MaxReads; k++) Rally.Geo.ParseBudget.LeaveRead();
            Assert.AreEqual(0, Rally.Geo.ParseBudget.Reading);
        }

        static IEnumerator Wait(float seconds)
        {
            float t = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < t) yield return null;
        }

        /// <summary>Live objects of type T (assets included) that no renderer, filter or collider in the scene uses, counted by name.</summary>
        static Dictionary<string, int> Undrawn<T>() where T : Object
        {
            var used = new HashSet<Object>();
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Include)) if (f.sharedMesh != null) used.Add(f.sharedMesh);
            foreach (var c in Object.FindObjectsByType<MeshCollider>(FindObjectsInactive.Include)) if (c.sharedMesh != null) used.Add(c.sharedMesh);
            foreach (var s in Object.FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include)) if (s.sharedMesh != null) used.Add(s.sharedMesh);
            foreach (var r in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include))
                foreach (var m in r.sharedMaterials) if (m != null) used.Add(m);
            var counts = new Dictionary<string, int>();
            foreach (var o in Resources.FindObjectsOfTypeAll<T>())
            {
                if (used.Contains(o)) continue;
                counts.TryGetValue(o.name, out int n);
                counts[o.name] = n + 1;
            }
            return counts;
        }

        /// <summary>Names whose count grew by more than one (a tile's own rebuild may be in flight at either moment).</summary>
        static string Grown(Dictionary<string, int> before, Dictionary<string, int> after)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in after)
            {
                before.TryGetValue(kv.Key, out int b);
                if (kv.Value > b + 1) sb.Append($"{kv.Key}: {b} → {kv.Value}; ");
            }
            return sb.ToString();
        }
    }
}
