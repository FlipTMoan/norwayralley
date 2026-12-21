using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Rally.Tests.World
{
    /// <summary>
    /// Instanced draws on the web (2026-12-20): GraphicsSettings instancing stripping "Strip Unused" keeps a shader's instancing
    /// variants in a build only when a material ASSET in the build with instancing on uses the shader. A material made at runtime
    /// (new Material(shader) { enableInstancing = true }) drew nothing through Graphics.RenderMeshInstanced in the web build (traffic,
    /// boats, birds, the Vigeland statues and trees), while the Editor showed them. The rule: every material drawn instanced is a
    /// material asset with instancing on (loaded from Resources or referenced from the scene), never a runtime new Material(shader).
    /// </summary>
    public class InstancingMaterialTests
    {
        [Test]
        public void EveryInstancedShaderHasAnInstancingMaterialAssetInTheBuild()
        {
            // What the build takes: the enabled scenes and every asset in a Resources folder, with their dependencies.
            var roots = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)
                .Concat(AssetDatabase.GetAllAssetPaths().Where(p => p.StartsWith("Assets/") && p.Contains("/Resources/") && !AssetDatabase.IsValidFolder(p)));
            var built = AssetDatabase.GetDependencies(roots.ToArray(), true).Where(p => p.EndsWith(".mat"))
                .Select(AssetDatabase.LoadAssetAtPath<Material>).Where(m => m != null && m.enableInstancing && m.shader != null)
                .Select(m => m.shader).ToHashSet();
            var shaders = 0;
            var missing = new List<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:Shader", new[] { "Assets/_Rally" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (!path.EndsWith(".shader") || !File.ReadAllText(path).Contains("multi_compile_instancing")) continue;
                shaders++;
                var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
                if (!built.Contains(shader)) missing.Add($"{shader.name} ({path})");
            }
            Assert.Greater(shaders, 2, "the scan found the instanced shaders (Rally/Boats, Rally/Statues, the trees)");
            Assert.IsEmpty(missing, "an instanced shader without a material asset with instancing on in the build: its instancing variants are " +
                "stripped and RenderMeshInstanced draws nothing on the web. Add a .mat (Enable GPU Instancing) under Resources and load it");

            // And no runtime material switches instancing on for itself: that is the pattern that hid the boats, birds and statues.
            var runtimeOnly = new Regex(@"new\s+Material\s*\([^;{]*\)\s*\{[^}]*enableInstancing\s*=\s*true");
            var offenders = Directory.GetFiles(Path.Combine(Application.dataPath, "_Rally/Runtime"), "*.cs", SearchOption.AllDirectories)
                .Where(f => runtimeOnly.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();
            Assert.IsEmpty(offenders, "new Material(shader) { enableInstancing = true }: load a material asset with instancing on instead");
        }
    }
}
