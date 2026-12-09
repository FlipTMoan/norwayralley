using System;
using System.IO;
using Rally.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// The loading screen's approaching car (owner 2026-12-09: "make the approaching front of the car from one of the car
    /// models"): the red 911 Carrera 3.2 straight from the front, on a transparent background, into the web template
    /// (WebGLTemplates/Rally/car-front.png, copied next to index.html by the build). Run once after the car changes:
    /// Unity -batchmode -projectPath unity -executeMethod Rally.Editor.CarFrontPicture.Render -quit (not -nographics).
    /// </summary>
    public static class CarFrontPicture
    {
        public const string OutPath = "Assets/WebGLTemplates/Rally/car-front.png";
        const int W = 640, H = 360;

        [MenuItem("Rally/Render Loading Screen Car")]
        public static void Render()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var key = new GameObject("Key").AddComponent<Light>();
            key.type = LightType.Directional; key.intensity = 1.6f; key.shadows = LightShadows.None;
            key.transform.rotation = Quaternion.Euler(25f, 160f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
            RenderSettings.skybox = null;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Rally/Prefabs/Car_Carrera.prefab");
            var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
            var b = new Bounds(car.transform.position, Vector3.zero);
            foreach (var r in car.GetComponentsInChildren<Renderer>()) if (!(r is ParticleSystemRenderer)) b.Encapsulate(r.bounds);
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0, 0, 0, 0);
            cam.orthographic = true; cam.nearClipPlane = 0.1f; cam.farClipPlane = 100f;
            // Straight at the nose (the car faces +Z), a hair from above like a driver's eye; the car fills the width.
            cam.transform.rotation = Quaternion.Euler(3f, 180f, 0f);
            cam.transform.position = b.center - cam.transform.forward * 30f;
            cam.orthographicSize = Mathf.Max(b.extents.y * 1.2f, b.extents.x * 1.12f * H / W);   // a margin round roof and wheels
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.aspect = (float)W / H;
            Texture2D tex = null;
            for (int pass = 0; pass < 2; pass++)   // the first render after loading comes out unlit
            {
                cam.Render();
                var prev = RenderTexture.active; RenderTexture.active = rt;
                if (tex != null) UnityEngine.Object.DestroyImmediate(tex);
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false);
                tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
                RenderTexture.active = prev;
            }
            cam.targetTexture = null;
            File.WriteAllBytes(OutPath, tex.EncodeToPNG());
            Debug.Log($"CarFrontPicture: {OutPath} {W}x{H}, car bounds {b.center:F2} {b.size:F2}, ortho {cam.orthographicSize:F2}");
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(car);
        }
    }
}
