using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// The one web build: Brotli with the decompression fallback (GitHub Pages cannot send
    /// Content-Encoding, so the loader inflates in JS), WebGPU first with WebGL 2 as the fallback,
    /// a 512 MB geometric-growth heap for the tile and scatter buffers, and the Rally template with
    /// the Leaflet map and PeerJS. CI calls <see cref="Build"/> through game-ci's <c>buildMethod</c>;
    /// in the editor use the menu item. Output: <c>unity/Build/Web</c>.
    /// Textures: ASTC in the data file, DXT in the car files (<see cref="Build(string, GraphicsDeviceType[], WebGLExceptionSupport)"/>; <see cref="TextureFormatCheck"/> reads the finished files).
    /// <see cref="BuildWebGL2Only"/> is the diagnostic variant: OpenGLES3 as the only API into <c>Build/WebGL2</c>,
    /// so the build log lists every shader that does not compile for GLES 3.0 (what Chrome uses when WebGPU is off).
    /// </summary>
    public static class BuildWeb
    {
        public const string OutputDir = "Build/Web";
        static readonly GraphicsDeviceType[] WebApis = { GraphicsDeviceType.WebGPU, GraphicsDeviceType.OpenGLES3 };

        [MenuItem("Rally/Build Web (Brotli, WebGPU)")]
        public static void BuildFromMenu()
        {
            var report = Build();
            if (report.summary.result != BuildResult.Succeeded) throw new Exception($"Web build failed: {report.summary.result}");
        }

        [MenuItem("Rally/Build Web (WebGL 2 only, diagnostic)")]
        public static void BuildWebGL2Only()
        {
            BuildReport report;
            try { report = Build("Build/WebGL2", new[] { GraphicsDeviceType.OpenGLES3 }); }
            finally { PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, WebApis); AssetDatabase.SaveAssets(); }   // leave the project as the normal build wants it
            if (report.summary.result != BuildResult.Succeeded) throw new Exception($"WebGL 2 build failed: {report.summary.result}");
        }

        public static BuildReport Build() => Build(OutputDir, WebApis);

        /// <summary>
        /// Work-in-progress builds go to <c>Build/WebDev</c> (the user plays from Build/Web, which only gets a build that
        /// booted and drove in Chrome), with the function names embedded so a wasm stack trace is readable, and full exception
        /// support with stack traces: a release build's "ArgumentOutOfRangeException" comes without a word of where (2026-12-08).
        /// </summary>
        [MenuItem("Rally/Build Web (dev, Build/WebDev, symbols)")]
        public static void BuildDevFromMenu()
        {
            var old = PlayerSettings.WebGL.debugSymbolMode;
            BuildReport report;
            try { PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Embedded; report = Build("Build/WebDev", WebApis, WebGLExceptionSupport.FullWithStacktrace); }
            finally { PlayerSettings.WebGL.debugSymbolMode = old; PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly; AssetDatabase.SaveAssets(); }
            if (report.summary.result != BuildResult.Succeeded) throw new Exception($"Web dev build failed: {report.summary.result}");
        }

        /// <summary>
        /// The release build's settings (exceptions only where thrown, no stack-trace bookkeeping on every call) into
        /// <c>Build/WebDev</c>, with the function names embedded for the browser profiler: frame-time and load-time measurements
        /// of what Pages ships (the dev build's full exception support costs ~10 % of the CPU, 2026-12-09).
        /// </summary>
        public static void BuildDevReleaseLike()
        {
            var old = PlayerSettings.WebGL.debugSymbolMode;
            BuildReport report;
            try { PlayerSettings.WebGL.debugSymbolMode = WebGLDebugSymbolMode.Embedded; report = Build("Build/WebDev", WebApis); }
            finally { PlayerSettings.WebGL.debugSymbolMode = old; AssetDatabase.SaveAssets(); }
            if (report.summary.result != BuildResult.Succeeded) throw new Exception($"Web release-like build failed: {report.summary.result}");
        }

        /// <summary>
        /// The player's textures in ASTC: a phone that reads it but not DXT unpacked every texture to 4 to 8 times its size; a PC unpacks ASTC (~75 MB more there, no slower to start), and the file is a fifth smaller
        /// (22.3 -> 17.4 MB, 28 Dec 2026). The car files stay DXT: crunched they are a third smaller than in ASTC. The player takes the format from the build options, the car files from the editor's setting.
        /// </summary>
        static BuildReport Build(string outputDir, GraphicsDeviceType[] apis, WebGLExceptionSupport exceptions = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly)
        {
            ApplyPlayerSettings();
            WhatsNewAsset.Write();   // Help's WHAT'S NEW from CHANGES.md
            PlayerSettings.WebGL.exceptionSupport = exceptions;
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, apis);
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0) throw new Exception("No scenes are enabled in Build Settings.");
            Directory.CreateDirectory(outputDir);
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = outputDir,
                target = BuildTarget.WebGL,
                subtarget = (int)WebGLTextureSubtarget.ASTC,
                options = BuildOptions.None,
                assetBundleManifestPath = CarBundles.Manifest,   // what only the cars use is not stripped from the player
            };
            BuildReport report;
            var format = EditorUserBuildSettings.webGLBuildSubtarget;
            // Unity calls a build with a shader its compiler gave up on "Succeeded", and what that shader draws is missing (2026-12-28: holes in the ground). Not here.
            string shaderError = null;
            void Listen(string text, string stack, LogType type) { if (text.StartsWith("Shader error in") || text.Contains("Compiler timed out")) shaderError ??= text; }
            Application.logMessageReceivedThreaded += Listen;
            try
            {
                EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.DXT; CarBundles.Make();
                EditorUserBuildSettings.webGLBuildSubtarget = WebGLTextureSubtarget.ASTC; report = BuildPipeline.BuildPlayer(options);
            }
            finally { EditorUserBuildSettings.webGLBuildSubtarget = format; CarBundles.Done(); Application.logMessageReceivedThreaded -= Listen; }
            if (shaderError != null) throw new Exception("Web build: FAILED, a shader did not compile: " + shaderError);
            if (report.summary.result == BuildResult.Succeeded) { CarBundles.CopyTo(outputDir); Debug.Log("Web build: " + TextureFormatCheck.Check(outputDir, Path.Combine(EditorApplication.applicationContentsPath, "Tools"))); StampBuild(outputDir); }
            Debug.Log($"Web build: {report.summary.result}, {report.summary.totalSize / 1048576} MB in {report.summary.totalTime.TotalSeconds:F0} s → {outputDir}");
            return report;
        }

        /// <summary>
        /// The build's stamp: <c>window.rallyBuild = "3c7a79a+ 2026-12-11 10:15:42 UTC"</c> first in the output's index.html (the
        /// start diagnostics, the loading and start screens, the debug window F10 show it) and the same stamp in <c>version.json</c>
        /// beside it, which index.html fetches uncached on every start: a page of another build reloads once for fresh files
        /// (2026-12-19). The git commit (with "+" when tracked files differ from it) and the build time; without git (a CI image) the
        /// time alone.
        /// </summary>
        static void StampBuild(string outputDir)
        {
            string index = Path.Combine(outputDir, "index.html");
            if (!File.Exists(index)) return;
            string commit = Git("rev-parse --short HEAD");
            if (commit.Length > 0 && Git("status --porcelain --untracked-files=no").Length > 0) commit += "+";
            string stamp = $"{commit} {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC".Trim();
            string html = File.ReadAllText(index);
            int head = html.IndexOf("<head>", StringComparison.OrdinalIgnoreCase);
            if (head < 0) return;
            File.WriteAllText(index, html.Insert(head + "<head>".Length, $"\n<script>window.rallyBuild = \"{stamp}\";</script>"));
            File.WriteAllText(Path.Combine(outputDir, "version.json"), $"{{\"build\": \"{stamp}\"}}\n");
        }

        static string Git(string args)
        {
            try
            {
                var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("git", args)
                {
                    RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
                    WorkingDirectory = Path.GetDirectoryName(Application.dataPath),
                });
                string o = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit(5000);
                return p.ExitCode == 0 ? o : "";
            }
            catch (Exception) { return ""; }
        }

        /// <summary>What README.md tells you to click in Player Settings, applied by code so CI and the editor agree.</summary>
        public static void ApplyPlayerSettings()
        {
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Brotli;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.template = "PROJECT:Rally";
            PlayerSettings.WebGL.dataCaching = true;
            // Content-hashed file names: a browser (python http.server sends no cache headers) can never pair a cached
            // framework/loader of an older build with a new wasm, the likely cause of a stack overflow on 2026-11-19.
            PlayerSettings.WebGL.nameFilesAsHashes = true;
            PlayerSettings.WebGL.exceptionSupport = WebGLExceptionSupport.ExplicitlyThrownExceptionsOnly;
            PlayerSettings.WebGL.linkerTarget = WebGLLinkerTarget.Wasm;
            // Heap: start at 256 MB, grow geometrically (tiles, scatter and height copies are large). The wasm heap never shrinks,
            // so the limit is a ceiling on the peak: 4 GB (what wasm32 addresses in Chrome and Firefox) as a margin over the
            // ~1 GB a stage peaks at, not as room for leaks (WebGL OOM at 2 GB, 2026-11-23: see MemoryTests, ParseBudget).
            PlayerSettings.WebGL.initialMemorySize = 256;
            PlayerSettings.WebGL.maximumMemorySize = 4096;
            PlayerSettings.WebGL.memoryGrowthMode = WebGLMemoryGrowthMode.Geometric;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.WebGL, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.WebGL, WebApis);
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.WebGL, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetIl2CppCompilerConfiguration(NamedBuildTarget.WebGL, Il2CppCompilerConfiguration.Release);
            // Fast code, not small: OptimizeSize (one shared body for all generic methods) made the program a tenth smaller and the frames 12-18 % longer
            // (Fetsund 27 Dec 2026: phone size 37.0 -> 43.6 ms, desktop 67.8 -> 75.6).
            PlayerSettings.SetIl2CppCodeGeneration(NamedBuildTarget.WebGL, Il2CppCodeGeneration.OptimizeSpeed);
            PlayerSettings.SetDefaultShaderChunkSizeInMB(1); PlayerSettings.SetDefaultShaderChunkCount(4);   // unpacked shader text kept: 4 MB, not all of it (phone memory, 2026-12-27)
            PlayerSettings.SetManagedStrippingLevel(NamedBuildTarget.WebGL, ManagedStrippingLevel.Medium);   // library code nothing calls stays out (Assets/_Rally/link.xml keeps the game's own)
            PlayerSettings.runInBackground = true;
            AssetDatabase.SaveAssets();
        }
    }
}
