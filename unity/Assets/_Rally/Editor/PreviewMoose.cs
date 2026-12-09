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
    /// Check pictures of the procedural animals (Actors/MooseMesh, MuskoxMesh, AnimalGait) without driving: cow and bull
    /// side-on, front-on, three-quarter and a head close-up standing, walking, a moose bull in mid-leap, a muskox galloping
    /// and grazing, on a grey-green ground under a sun.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewMoose.Run -mooseOut DIR</c>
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

            foreach (var kind in new[] { ActorKind.Moose, ActorKind.Muskox })
                foreach (bool bull in new[] { false, true })
                    foreach (var (pose, speed, height, phase, graze) in new[] { ("stand", 0f, 0f, -1f, false), ("walk", kind == ActorKind.Moose ? 1.6f : 1.1f, 0f, -1f, false), ("leap", 8f, 0.9f, 0.5f, false), ("gallop", 6.5f, 0f, -1f, false), ("graze", 0f, 0f, -1f, true) })
                    {
                        bool moose = kind == ActorKind.Moose;
                        if ((pose == "leap" && (!moose || !bull)) || (pose == "gallop" && moose) || (pose == "graze" && moose) || (pose == "walk" && !moose && bull)) continue;
                        var plan = new SpawnPlan { Kind = kind, Bull = bull, Side = 1, SpeedFactor = 1, S = 0.5f };
                        var actor = new CrossingActor(ActorSpec.For(kind), plan, new RoadPoint(float2.zero, 0f, 3f)) { Heading = 0f };
                        var view = AnimalView.Create(actor, null, null, 0);
                        view.enabled = false;
                        view.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                        view.transform.localScale = Vector3.one;
                        var gait = AnimalGait.For(kind);
                        AnimalPose p = default;
                        for (int f = 0; f < 90; f++) p = gait.Step(1f / 60, speed, height, phase, 0f, graze);
                        view.ApplyPose(p);
                        // Bake the skinned pose into a plain mesh: an editor render does not run the skinning update.
                        var smr = view.GetComponent<SkinnedMeshRenderer>();
                        var baked = new Mesh();
                        smr.BakeMesh(baked, true);
                        var still = new GameObject("still");
                        still.AddComponent<MeshFilter>().sharedMesh = baked;
                        var mr = still.AddComponent<MeshRenderer>();
                        mr.sharedMaterial = smr.sharedMaterial;
                        UnityEngine.Object.DestroyImmediate(view.gameObject);
                        string name = $"{(moose ? "moose" : "muskox")}_{(bull ? "bull" : "cow")}_{pose}";
                        float scale = moose ? 1f : 0.75f;
                        var c = new Vector3(0f, (moose ? 1.3f : 0.8f) + height * 0.5f, moose ? 0.4f : 0.2f);
                        for (int pass = 0; pass < 2; pass++)
                            Shot(cam, c, Quaternion.Euler(4f, 270f, 0f), 11f * scale, 960, 640, $"{dir}/{name}_side.png");
                        if (pose == "stand")
                        {
                            Shot(cam, c, Quaternion.Euler(6f, 180f, 0f), 10f * scale, 800, 640, $"{dir}/{name}_front.png");
                            Shot(cam, c, Quaternion.Euler(10f, 225f, 0f), 11f * scale, 960, 640, $"{dir}/{name}_34.png");
                            Shot(cam, c + new Vector3(0f, 0.2f, 0.5f), Quaternion.Euler(8f, 240f, 0f), 4.5f * scale, 960, 640, $"{dir}/{name}_head.png");
                        }
                        UnityEngine.Object.DestroyImmediate(still);
                        UnityEngine.Object.DestroyImmediate(baked);
                    }
            Debug.Log("PreviewMoose: pictures saved to " + dir);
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
