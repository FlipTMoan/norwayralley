using System;
using System.IO;
using Rally.Actors;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// Check pictures of the procedural animals (Actors/MooseMesh, MuskoxMesh, ReindeerMesh, BearMesh, WolfMesh, AnimalGait;
    /// Rudolph's nose by day and at night) without driving: cow and bull
    /// side-on, front-on, three-quarter and a head close-up standing, walking, a moose bull in mid-leap, a muskox galloping
    /// and grazing, and each lying dead on its side, on a grey-green ground under a sun; a sheep also lying down as it rests on the road (2026-12-23).
    /// <c>-mooseKinds sheep,fox</c> renders only those kinds (ActorKind names, any case). <c>-mooseSheet</c>: instead, every kind and
    /// sex standing, side-on, three-quarter, and as the driver sees it at 10 m and 40 m (<see cref="Sheet"/>), for before / after sheets.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewMoose.Run -mooseOut DIR [-mooseKinds LIST] [-mooseSheet]</c>
    /// </summary>
    public static class PreviewMoose
    {
        [MenuItem("Rally/Render Moose Previews")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-mooseOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/moose");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(45f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.53f, 0.58f);
            RenderSettings.skybox = null;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 4f;
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.42f, 0.45f, 0.36f)); gm.SetFloat("_Smoothness", 0.1f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.8f, 0.88f, 1f);
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;

            int ki = Array.IndexOf(args, "-mooseKinds");
            var only = ki >= 0 && ki + 1 < args.Length ? args[ki + 1].ToLowerInvariant().Split(',') : null;
            if (Array.IndexOf(args, "-mooseSheet") >= 0) { Sheet(cam, dir, only); return; }
            foreach (ActorKind kind in Enum.GetValues(typeof(ActorKind)))
                foreach (bool bull in new[] { false, true })
                    foreach (var (pose, speed, height, phase, graze) in new[] { ("stand", 0f, 0f, -1f, false), ("walk", ActorSpec.For(kind).WalkSpeed, 0f, -1f, false), ("leap", 8f, 0.9f, 0.5f, false), ("gallop", kind == ActorKind.Muskox ? 6.5f : ActorSpec.For(kind).RunSpeed * 0.7f, 0f, -1f, false), ("graze", 0f, 0f, -1f, true), ("dead", 0f, 0f, -1f, false), ("lie", 0f, 0f, -1f, false) })
                    {
                        if (only != null && Array.IndexOf(only, kind.ToString().ToLowerInvariant()) < 0) continue;
                        if (pose == "lie" && kind != ActorKind.Sheep) continue;                            // sheep rest on the road
                        bool moose = kind == ActorKind.Moose, muskox = kind == ActorKind.Muskox, newKind = !moose && !muskox;
                        if ((pose == "dead" && !bull) || (pose == "leap" && (!moose || !bull)) || (pose == "gallop" && moose) || (pose == "graze" && moose) || (pose == "walk" && muskox && bull)) continue;
                        if (newKind && !bull && pose != "stand") continue;                                  // cows / females: standing only
                        if (pose == "graze" && kind == ActorKind.Wolf) continue;
                        var gait = AnimalGait.For(kind);
                        AnimalPose p = default;
                        for (int f = 0; f < 90; f++) p = gait.Step(1f / 60, speed, height, phase, 0f, graze, pose == "dead" ? math.saturate(f / 42f) : -1f, 1f, pose == "lie" ? 1f : 0f);
                        var still = Still(kind, bull, p, 0, out var baked);
                        string name = $"{kind.ToString().ToLowerInvariant()}_{(bull ? "bull" : "cow")}_{pose}";
                        var (scale, midY) = Frame(kind);
                        var c = new Vector3(0f, pose == "dead" ? 0.4f * math.min(1f, scale * 1.4f) : pose == "lie" ? midY * 0.6f : midY + height * 0.5f, moose ? 0.4f : 0.2f);
                        for (int pass = 0; pass < 2; pass++)
                            Shot(cam, c, Quaternion.Euler(4f, 270f, 0f), 11f * scale, 960, 640, $"{dir}/{name}_side.png");
                        if (pose == "dead" || pose == "lie") Shot(cam, c, Quaternion.Euler(35f, 225f, 0f), 11f * scale, 960, 640, $"{dir}/{name}_34.png");
                        if (pose == "stand")
                        {
                            Shot(cam, c, Quaternion.Euler(6f, 180f, 0f), 10f * scale, 800, 640, $"{dir}/{name}_front.png");
                            Shot(cam, c, Quaternion.Euler(10f, 225f, 0f), 11f * scale, 960, 640, $"{dir}/{name}_34.png");
                            Shot(cam, c + new Vector3(0f, 0.2f, 0.5f), Quaternion.Euler(8f, 240f, 0f), 4.5f * scale, 960, 640, $"{dir}/{name}_head.png");
                        }
                        UnityEngine.Object.DestroyImmediate(still);
                        UnityEngine.Object.DestroyImmediate(baked);
                    }
            if (only == null || Array.IndexOf(only, "reindeer") >= 0) Rudolph(cam, sun, dir);
            Debug.Log("PreviewMoose: pictures saved to " + dir);
        }

        /// <summary>How far off and how high to look for a kind's pictures.</summary>
        static (float scale, float midY) Frame(ActorKind kind) => kind switch
        {
            ActorKind.Moose => (1f, 1.3f), ActorKind.Muskox => (0.75f, 0.8f), ActorKind.Reindeer => (0.62f, 1f), ActorKind.Bear => (0.6f, 0.6f), ActorKind.RedDeer => (0.75f, 1.2f),
            ActorKind.Sheep => (0.36f, 0.45f), ActorKind.RoeDeer => (0.42f, 0.6f), ActorKind.Lynx => (0.34f, 0.42f), ActorKind.Fox => (0.3f, 0.28f), _ => (0.45f, 0.5f),
        };

        /// <summary>The animal in a pose as a plain mesh at its true size: an editor render does not run the skinning update.</summary>
        static GameObject Still(ActorKind kind, bool bull, in AnimalPose p, int lod, out Mesh baked)
        {
            var plan = new SpawnPlan { Kind = kind, Bull = bull, Side = 1, SpeedFactor = 1, S = 0.5f };
            var actor = new CrossingActor(ActorSpec.For(kind), plan, new RoadPoint(float2.zero, 0f, 3f)) { Heading = 0f };
            var view = AnimalView.Create(actor, null, null, 0);
            view.enabled = false;
            view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            view.transform.localScale = Vector3.one;
            view.ShowLod(lod);
            view.ApplyPose(p);
            var smr = view.GetComponent<SkinnedMeshRenderer>();
            baked = new Mesh();
            smr.BakeMesh(baked, true);
            var still = new GameObject("still");
            still.AddComponent<MeshFilter>().sharedMesh = baked;
            still.AddComponent<MeshRenderer>().sharedMaterial = smr.sharedMaterial;
            UnityEngine.Object.DestroyImmediate(view.gameObject);
            return still;
        }

        /// <summary>
        /// Four pictures of every kind and sex in September and, where the coat changes, in January (<c>KINDwinter</c>), the same camera and light each time: <c>KIND_SEX_side</c>, <c>_34</c> (front three-quarter), <c>_10m</c> and
        /// <c>_40m</c> (from a driver's eye 1.2 m up, a 640 × 360 cut of a 1080-line screen at 60° field of view, one pixel to one).
        /// </summary>
        static void Sheet(Camera cam, string dir, string[] only)
        {
            foreach (var month in new[] { 9, 1 })
            foreach (ActorKind kind in Enum.GetValues(typeof(ActorKind)))
                foreach (bool bull in new[] { false, true })
                {
                    if (only != null && Array.IndexOf(only, kind.ToString().ToLowerInvariant()) < 0) continue;
                    AnimalView.Date = new DateTime(2026, month, 1);
                    if (month == 1 && !AnimalLooks.WinterCoat(kind, AnimalView.Date)) continue;
                    var gait = AnimalGait.For(kind);
                    AnimalPose p = default;
                    for (int f = 0; f < 90; f++) p = gait.Step(1f / 60, 0f, 0f, -1f, 0.35f);
                    var still = Still(kind, bull, p, 0, out var baked);
                    var far = Still(kind, bull, p, 1, out var bakedFar);
                    far.SetActive(false);
                    string name = $"{dir}/{kind.ToString().ToLowerInvariant()}{(month == 1 ? "winter" : "")}_{(bull ? "bull" : "cow")}";
                    var (scale, midY) = Frame(kind);
                    var c = new Vector3(0f, midY, 0.15f * scale);
                    cam.fieldOfView = 30f;
                    for (int pass = 0; pass < 2; pass++) Shot(cam, c, Quaternion.Euler(4f, 270f, 0f), 7.5f * scale, 960, 640, name + "_side.png");
                    Shot(cam, c, Quaternion.Euler(8f, 215f, 0f), 7.5f * scale, 960, 640, name + "_34.png");
                    cam.fieldOfView = 2f * Mathf.Rad2Deg * math.atan(math.tan(math.radians(30f)) * 360f / 1080f);
                    foreach (int d in new[] { 10, 40 })
                    {
                        still.SetActive(d == 10); far.SetActive(d == 40);   // the game's own level at that distance
                        Shot(cam, c, Quaternion.Euler(math.degrees(math.asin((1.2f - midY) / d)), 235f, 0f), d, 640, 360, $"{name}_{d}m.png");
                    }
                    UnityEngine.Object.DestroyImmediate(far); UnityEngine.Object.DestroyImmediate(bakedFar);
                    UnityEngine.Object.DestroyImmediate(still);
                    UnityEngine.Object.DestroyImmediate(baked);
                }
            Debug.Log("PreviewMoose: sheet pictures saved to " + dir);
        }

        /// <summary>Rudolph (December, 5 % of the reindeer): a bull with the glowing nose by day and at night (_Xmas.y darkness 1).</summary>
        static void Rudolph(Camera cam, Light sun, string dir)
        {
            var plan = new SpawnPlan { Kind = ActorKind.Reindeer, Bull = true, Side = 1, SpeedFactor = 1, S = 0.5f, RedNose = true };
            var actor = new CrossingActor(ActorSpec.Reindeer, plan, new RoadPoint(float2.zero, 0f, 3f)) { Heading = 0f };
            var view = AnimalView.Create(actor, null, null, 0);
            view.enabled = false;
            view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            view.transform.localScale = Vector3.one;
            var gait = AnimalGait.For(ActorKind.Reindeer);
            AnimalPose p = default;
            for (int f = 0; f < 90; f++) p = gait.Step(1f / 60, 0f, 0f, -1f, 0.5f);
            view.ShowLod(0);
            view.ApplyPose(p);
            var smr = view.GetComponent<SkinnedMeshRenderer>();
            var baked = new Mesh();
            smr.BakeMesh(baked, true);
            var still = new GameObject("still");
            still.AddComponent<MeshFilter>().sharedMesh = baked;
            still.AddComponent<MeshRenderer>().sharedMaterial = smr.sharedMaterial;
            var parts = new System.Collections.Generic.List<Transform>();
            foreach (var t in view.GetComponentsInChildren<Transform>()) if (t.name.StartsWith("Rudolph")) parts.Add(t);
            foreach (var t in parts) t.SetParent(null, true);
            UnityEngine.Object.DestroyImmediate(view.gameObject);
            var c = new Vector3(0f, 1.0f, 0.5f);
            Shader.SetGlobalVector("_Xmas", new Vector4(1f, 0f, 0f, 0f));
            Shot(cam, c, Quaternion.Euler(8f, 225f, 0f), 5f, 960, 640, $"{dir}/rudolph_day.png");
            var bg = cam.backgroundColor; float si = sun.intensity; var amb = RenderSettings.ambientLight;
            cam.backgroundColor = new Color(0.02f, 0.03f, 0.06f, 1f); sun.intensity = 0.05f; RenderSettings.ambientLight = new Color(0.05f, 0.06f, 0.09f);
            Shader.SetGlobalVector("_Xmas", new Vector4(1f, 1f, 0f, 0f));
            Shot(cam, c, Quaternion.Euler(8f, 225f, 0f), 5f, 960, 640, $"{dir}/rudolph_night.png");
            Shot(cam, c + new Vector3(0f, 0f, 0.4f), Quaternion.Euler(4f, 180f, 0f), 3f, 960, 640, $"{dir}/rudolph_night_front.png");
            cam.backgroundColor = bg; sun.intensity = si; RenderSettings.ambientLight = amb;
            foreach (var t in parts) UnityEngine.Object.DestroyImmediate(t.gameObject);
            UnityEngine.Object.DestroyImmediate(still);
            UnityEngine.Object.DestroyImmediate(baked);
        }

        static void Shot(Camera cam, Vector3 target, Quaternion look, float distance, int w, int h, string path)
        {
            cam.transform.rotation = look;
            cam.transform.position = target - look * Vector3.forward * distance;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt;
            cam.aspect = (float)w / h;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
