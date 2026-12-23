using System;
using System.IO;
using Rally.World;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// Review sheets of the bird models of 2026-12-23 (World/Birds/BirdModels): one picture per species
    /// with the game's own material: side, three-quarter, from above and from below in flight, wings up, and as large as on the
    /// screen at 15 m (1080 lines, 60 degrees).
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewBirdModels.Run -birdOut DIR</c>
    /// </summary>
    public static class PreviewBirdModels
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-birdOut");
            string dir = at >= 0 && at + 1 < args.Length ? args[at + 1] : Path.GetFullPath("Logs/birds");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.6f; sun.transform.rotation = Quaternion.Euler(48f, 30f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.53f, 0.58f); RenderSettings.skybox = null; RenderSettings.fog = false;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.62f, 0.66f, 1f); cam.nearClipPlane = 0.02f; cam.farClipPlane = 100f;
            var bird = new GameObject("Bird");
            var mf = bird.AddComponent<MeshFilter>();
            var material = new Material(Resources.Load<Material>("Boats/Boats"));
            bird.AddComponent<MeshRenderer>().sharedMaterial = material;
            const int S = 320;
            foreach (BirdSpecies s in Enum.GetValues(typeof(BirdSpecies)))
            {
                if (!BirdRules.Modelled(s)) continue;
                var sheet = new Texture2D(S * 6, S, TextureFormat.RGB24, false);
                float body = BirdRules.Length(s) * 0.62f, wing = BirdRules.Span(s) * 0.56f;
                var views = new[] { (BirdPose.Folded, 4f, 270f, body), (BirdPose.Folded, 12f, 215f, body), (BirdPose.Glide, 60f, 215f, wing), (BirdPose.Glide, -45f, 240f, wing), (BirdPose.Up, 6f, 270f, wing), (BirdPose.Folded, 4f, 250f, 0f) };
                for (int v = 0; v < views.Length; v++)
                {
                    var (pose, tilt, yaw, half) = views[v];
                    if (mf.sharedMesh != null) UnityEngine.Object.DestroyImmediate(mf.sharedMesh);
                    mf.sharedMesh = BirdMesh.Build(s, pose);
                    var c = mf.sharedMesh.bounds.center;
                    var rot = Quaternion.Euler(tilt, yaw, 0f);
                    float dist = 15f;
                    cam.orthographic = half > 0f; cam.orthographicSize = half;
                    cam.fieldOfView = 2f * Mathf.Rad2Deg * Mathf.Atan(Mathf.Tan(30f * Mathf.Deg2Rad) * S / 1080f);   // a crop of the 1080-line picture
                    cam.transform.SetPositionAndRotation(c - rot * Vector3.forward * dist, rot);
                    var rt = new RenderTexture(S, S, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
                    cam.targetTexture = rt; cam.Render(); cam.Render();
                    RenderTexture.active = rt; sheet.ReadPixels(new Rect(0, 0, S, S), v * S, 0); RenderTexture.active = null;
                    cam.targetTexture = null; rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
                }
                sheet.Apply();
                File.WriteAllBytes($"{dir}/bird_{(int)s:00}_{s}.png", sheet.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheet);
            }
            Debug.Log("PreviewBirdModels: sheets saved to " + dir);
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }
    }
}
