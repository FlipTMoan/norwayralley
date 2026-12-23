using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewWind "0.2,2,5,12"</c> (tasks/plan_20261223_wind_and_trout.md; editor only): the same water in each of these winds (m/s,
    /// set on the shaders' globals just before the camera renders). Finds the water nearest the start by itself: one view from the shore at
    /// eye height along the longest open stretch and one from 14 m up; <c>-previewPoses</c> adds more. Every view and wind is shot twice,
    /// half a second apart, and wind.txt says how much of the picture moved: in a calm the trees, plants and flags must be still.
    /// <c>-previewWindBench</c>: the time of a 1920 × 1080 frame per view and wind (a burst of renders ended by a readback), against the
    /// water shader named by <c>-previewWindOld</c> (an old copy of it, for before / after) in the order new, old, old, new.
    /// </summary>
    public static partial class PreviewShots
    {
        static float[] windLevels;
        static bool windBench;
        static string windOldShader;
        static float windSet, windClock;
        static float2 windDriftSet;
        static readonly StringBuilder windReport = new StringBuilder();
        static readonly Queue<Action> windSteps = new Queue<Action>();
        static double windNext;
        static Color32[] windFirst;

        static void WindArgs(string[] args)
        {
            var spec = Arg(args, "-previewWind");
            windLevels = spec == null ? null : Array.ConvertAll(spec.Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
            windBench = Array.IndexOf(args, "-previewWindBench") >= 0;
            windOldShader = Arg(args, "-previewWindOld");
            troutShots = Array.IndexOf(args, "-previewTrout") >= 0;   // PreviewTrout.cs
        }

        static void WindGlobals(ScriptableRenderContext _, Camera c)
        {
            var to = WindField.Toward(240f);
            float now = Time.time, dt = math.clamp(now - windClock, 0f, 0.1f);
            windClock = now;
            windDriftSet = WindField.Drift(windDriftSet, to, windSet, dt);
            Shader.SetGlobalVector("_RallyWind", new Vector4(to.x, to.y, windSet, WindField.Strength(windSet)));
            Shader.SetGlobalVector("_RallyWindDrift", new Vector4(windDriftSet.x, windDriftSet.y, 0, 0));
        }

        /// <summary>A point on the shore of the water nearest the start and the longest open stretch over it.</summary>
        static bool WindShore(out float2 shore, out float2 dir, out float level)
        {
            shore = dir = 0; level = 0;
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            float2 at = car.State.Pos.xz;
            float best = 1e9f; float2 wet = 0;
            for (int x = -60; x <= 60; x++)
                for (int z = -60; z <= 60; z++)
                {
                    var q = at + new float2(x, z) * 15f;
                    float d = math.distance(q, at);
                    if (d >= best || !world.IsLoaded(q) || world.WaterAt(q).Depth < 0.3f) continue;
                    // wide water only: wet 150 m further out in some direction
                    bool wide = false;
                    for (int k = 0; k < 8 && !wide; k++) { math.sincos(k * math.PI / 4, out float s, out float c); wide = world.WaterAt(q + new float2(s, c) * 150f).Depth > 0.3f; }
                    if (wide) { best = d; wet = q; }
                }
            if (best > 1e8f) return false;
            // back towards the start until dry
            float2 back = math.normalizesafe(at - wet, new float2(0, 1));
            shore = wet;
            for (int i = 0; i < 200 && world.WaterAt(shore).Depth > 0f; i++) shore += back;
            level = world.WaterAt(wet).SurfaceY;
            float far = 0;
            for (int k = 0; k < 48; k++)
            {
                math.sincos(k * math.PI / 24, out float s, out float c);
                var v = new float2(s, c);
                float r = 8; while (r < 1500 && world.IsLoaded(shore + v * r) && world.WaterAt(shore + v * r).Depth > 0f) r += 8;
                if (r > far) { far = r; dir = v; }
            }
            windReport.AppendLine(FormattableString.Invariant($"shore {BoatLL(FloatingOrigin.ToUtm(new float3(shore.x, 0, shore.y)))}, level {level:0.0} m, {best:0} m from the start, open water {far:0} m along {math.degrees(math.atan2(dir.x, dir.y)):0}°"));
            return true;
        }

        static void WindPlan()
        {
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Rally.Presentation.CameraRig>(FindObjectsInactive.Exclude)) r.enabled = false;
            rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            RenderPipelineManager.beginCameraRendering += WindGlobals;
            var views = new List<(string name, Vector3 pos, Vector3 at)>();
            bool haveShore = WindShore(out var shore, out var dir, out float level);
            if (haveShore)
            {
                float y = math.max(world.HeightAt(shore), level);
                views.Add(("eye", new Vector3(shore.x, y + 1.7f, shore.y), new Vector3(shore.x + dir.x * 60, level + 0.2f, shore.y + dir.y * 60)));
                var up = shore - dir * 12;
                views.Add(("high", new Vector3(up.x, level + 14f, up.y), new Vector3(shore.x + dir.x * 90, level, shore.y + dir.y * 90)));
            }
            else windReport.AppendLine("no open water within 900 m of the start");
            if (poseSpec != null)
                foreach (var one in poseSpec.Split(';'))
                {
                    var f = one.Split('|');
                    Vector3 P(string s)
                    {
                        var v = Array.ConvertAll(s.Split(','), x => double.Parse(x, CultureInfo.InvariantCulture));
                        var xz = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(v[0], v[1])));
                        return new Vector3(xz.x, world.HeightAt(xz) + (float)v[2], xz.y);
                    }
                    views.Add((f[0], P(f[1]), P(f[2])));
                }
            if (views.Count > 0) windSteps.Enqueue(() => { cam.transform.position = views[0].pos; cam.transform.rotation = Quaternion.LookRotation(views[0].at - views[0].pos); cam.targetTexture = rt; windNext += 4; });   // shadows, tiles and exposure settle
            foreach (var v in views)
                foreach (float u in windLevels)
                {
                    var (view, wind) = (v, u);
                    string name = FormattableString.Invariant($"{view.name}_{wind:00.0}");
                    windSteps.Enqueue(() => { cam.transform.position = view.pos; cam.transform.rotation = Quaternion.LookRotation(view.at - view.pos); cam.targetTexture = rt; windSet = wind; windNext += 1.2; });
                    windSteps.Enqueue(() => { windFirst = WindGrab(name + "_a"); windNext += 0.5; });
                    windSteps.Enqueue(() => WindCompare(name, windFirst, WindGrab(name + "_b")));
                    if (windBench) windSteps.Enqueue(() => WindTime(name));
                }
            if (haveShore) TroutPlan(shore, dir, level);   // PreviewTrout.cs
            windSteps.Enqueue(() => { try { WindShaders(); } catch (Exception e) { windReport.AppendLine("shaders: " + e); } });
            windSteps.Enqueue(() =>
            {
                RenderPipelineManager.beginCameraRendering -= WindGlobals;
                File.WriteAllText(Path.Combine(outDir, "wind.txt"), windReport.ToString());
                Debug.Log("PreviewShots wind: " + windReport);
                Finish(0);
            });
        }

        /// <summary>The wind's shaders compiled for the web (WebGL 2 = GLES 3.0, and WebGPU), with the textures and instructions of the main pass: an editor on OpenGL or Vulkan says nothing about those.</summary>
        static void WindShaders()
        {
            foreach (var name in new[] { "Rally/Water", "Rally/Tree", "Rally/Verge", "Rally/Flagpole" })
            {
                var data = ShaderUtil.GetShaderData(Shader.Find(name));
                foreach (var platform in new[] { UnityEditor.Rendering.ShaderCompilerPlatform.GLES3x, UnityEditor.Rendering.ShaderCompilerPlatform.WebGPU })
                {
                    int ok = 0; string line = "";
                    for (int ss = 0; ss < data.SubshaderCount && ok == 0; ss++)   // the first subshader the platform takes (Tree has one for GLES 3.0)
                    {
                        var pass = data.GetSubshader(ss).GetPass(0);
                        foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                        {
                            var v = pass.CompileVariant(stage, new[] { "_MAIN_LIGHT_SHADOWS_CASCADE", "FOG_EXP2" }, platform, BuildTarget.WebGL);
                            line += FormattableString.Invariant($" [{ss}] {stage} {(v.Success ? "ok" : "FAILED")} {v.ShaderData?.Length ?? 0} B, {v.TextureBindings?.Length ?? 0} textures");
                            if (v.Success) ok++;
                            if (v.Messages != null) foreach (var m in v.Messages) if (!v.Success) line += " | " + m.message + " (" + m.file + ":" + m.line + ")";
                        }
                    }
                    windReport.AppendLine($"shader {name} {platform}:{line}");
                }
            }
        }

        static void WindTick(double now)
        {
            if (windNext == 0) windNext = now;
            if (now < windNext || windSteps.Count == 0) return;
            windNext = now + 0.1;
            windSteps.Dequeue()();
        }

        static Color32[] WindGrab(string name)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;   // the last frame of the game's own loop (a cam.Render() here would lack the trees, drawn per frame)
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(outDir, name + ".png"), tex.EncodeToPNG());
            var px = tex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tex);
            return px;
        }

        /// <summary>The share of pixels that moved, in the upper (land, trees, sky) and the lower half (water, shore), and the picture of what moved.</summary>
        static void WindCompare(string name, Color32[] a, Color32[] b)
        {
            int up = 0, low = 0; double sum = 0;
            var diff = new Color32[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                int d = math.max(math.abs(a[i].r - b[i].r), math.max(math.abs(a[i].g - b[i].g), math.abs(a[i].b - b[i].b)));
                sum += d;
                byte v = (byte)math.min(255, d * 8);
                diff[i] = new Color32(v, v, v, 255);
                if (d > 6) { if (i >= a.Length / 2) up++; else low++; }
            }
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.SetPixels32(diff); File.WriteAllBytes(Path.Combine(outDir, name + "_moved.png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
            windReport.AppendLine(FormattableString.Invariant($"{name}: moved in 0.5 s: upper half {up * 200.0 / a.Length:0.00} %, lower half {low * 200.0 / a.Length:0.00} %, mean difference {sum / a.Length:0.000}"));
        }

        static void WindTime(string name)
        {
            var big = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var tiny = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var style = game.Style;
            var mats = new[] { style.LakeMaterial, style.SeaMaterial, style.RiverMaterial };
            var now = mats[0].shader; var old = windOldShader != null ? Shader.Find(windOldShader) : null;
            double Burst(int n)
            {
                var prev = RenderTexture.active;
                cam.targetTexture = big;
                void Sync() { RenderTexture.active = big; tiny.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); }
                cam.Render(); Sync();
                double t = Time.realtimeSinceStartupAsDouble;
                for (int i = 0; i < n; i++) cam.Render();
                Sync();
                t = (Time.realtimeSinceStartupAsDouble - t) * 1000 / n;
                RenderTexture.active = prev; cam.targetTexture = rt;
                return t;
            }
            void Use(Shader s) { foreach (var m in mats) m.shader = s; }
            const int N = 40;
            double a1 = Burst(N), b1 = 0, b2 = 0;
            if (old != null) { Use(old); b1 = Burst(N); b2 = Burst(N); Use(now); }
            double a2 = Burst(N);
            Use(Shader.Find("Hidden/InternalErrorShader")); double none = Burst(N); Use(now);
            windReport.AppendLine(FormattableString.Invariant($"{name}: 1080p frame {a1:0.00} / {a2:0.00} ms{(old != null ? $", old water {b1:0.00} / {b2:0.00} ms" : "")}, flat colour for water {none:0.00} ms"));
            big.Release();
            UnityEngine.Object.DestroyImmediate(big); UnityEngine.Object.DestroyImmediate(tiny);
        }
    }
}
