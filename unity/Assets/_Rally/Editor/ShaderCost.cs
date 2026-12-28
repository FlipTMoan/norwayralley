using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace Rally.Editor
{
    /// <summary>
    /// What a change to a shared shader file costs: compiles the terrain's web vertex programs with each version of TerrainGround.hlsl in a folder and
    /// writes the seconds, the size and the errors. A program the compiler gives up on leaves the ground out of the web build (2026-12-28).
    /// -executeMethod Rally.Editor.ShaderCost.Run -shaderCostDir DIR [-shaderCostFile TerrainGround.hlsl -shaderCostShader TerrainClipmap.shader] [-shaderCostAll] (DIR/*.hlsl; the project's own file is put back).
    /// </summary>
    public static class ShaderCost
    {
        const string World = "Assets/_Rally/Runtime/World/Shaders/";

        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            string Arg(string key, string fallback) { int i = Array.IndexOf(args, key); return i >= 0 ? args[i + 1] : fallback; }
            string Ground = World + Arg("-shaderCostFile", "TerrainGround.hlsl"), Clipmap = World + Arg("-shaderCostShader", "TerrainClipmap.shader"), dir = args[Array.IndexOf(args, "-shaderCostDir") + 1], own = File.ReadAllText(Ground);
            var sb = new StringBuilder(); int passes = Array.IndexOf(args, "-shaderCostAll") >= 0 ? 99 : 1;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.hlsl").OrderBy(f => f))
                {
                    File.WriteAllText(Ground, File.ReadAllText(f)); AssetDatabase.ImportAsset(Ground, ImportAssetOptions.ForceUpdate); AssetDatabase.ImportAsset(Clipmap, ImportAssetOptions.ForceUpdate);
                    var sub = ShaderUtil.GetShaderData(AssetDatabase.LoadAssetAtPath<Shader>(Clipmap)).GetSubshader(0); passes = Math.Min(passes, sub.PassCount);
                    foreach (var api in new[] { ShaderCompilerPlatform.GLES3x, ShaderCompilerPlatform.WebGPU })
                        for (int p = 0; p < passes; p++)
                        {
                            var w = System.Diagnostics.Stopwatch.StartNew();
                            var r = sub.GetPass(p).CompileVariant(ShaderType.Vertex, p == 0 ? new[] { "_MAIN_LIGHT_SHADOWS_CASCADE" } : new string[0], api, BuildTarget.WebGL, true);
                            sb.AppendLine(FormattableString.Invariant($"{Path.GetFileNameWithoutExtension(f),-6} {api,-7} {sub.GetPass(p).Name,-14} {w.Elapsed.TotalSeconds,7:0.0} s  {r.ShaderData?.Length ?? 0,8} bytes  ok {r.Success}  {string.Join(" | ", r.Messages.Where(m => m.severity == ShaderCompilerMessageSeverity.Error).Select(m => m.message).Take(2))}"));
                            File.WriteAllText(Path.Combine(dir, "cost.txt"), sb.ToString());
                        }
                }
            }
            finally { File.WriteAllText(Ground, own); AssetDatabase.ImportAsset(Ground, ImportAssetOptions.ForceUpdate); }
            Debug.Log("ShaderCost\n" + sb); EditorApplication.Exit(0);
        }
    }
}
