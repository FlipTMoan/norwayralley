using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Traffic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// The traffic review pictures (tasks/plan_20261212_traffic.md; owner 2026-12-22: the cars "need to be improved, and look more realistic"): every roster body alone on a
    /// road, front three-quarter, side, rear and rear three-quarter, by day and by night with its lamps on, and a row of cars at 10, 25 and
    /// 60 m through the game's lens, each at the level the game draws there. The same camera, light and paint whatever the bodies' code,
    /// so two runs make a before / after sheet. Every level alone (levels_*.png), the skins (skin_*.png) and triangles.txt with triangles and bytes.
    /// <c>-trafficPhone</c>: the bodies, skins and distances of the phone budget.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewTraffic.Run -trafficOut DIR [-trafficPhone] -quit</c>
    /// </summary>
    public static class PreviewTraffic
    {
        static bool phone;
        static readonly Dictionary<string, Texture2D> Skins = new Dictionary<string, Texture2D>();

        [MenuItem("Rally/Render Traffic Pictures")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            phone = Array.IndexOf(args, "-trafficPhone") >= 0;
            Skins.Clear();
            int ai = Array.IndexOf(args, "-trafficOut");
            string dir = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.GetFullPath("Logs/traffic");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.skybox = null;
            Plane(new Vector3(0, 0, 0), new Vector3(100, 1, 100), new Color(0.16f, 0.22f, 0.10f));
            Plane(new Vector3(0, 0.01f, 0), new Vector3(0.9f, 1, 100), new Color(0.17f, 0.17f, 0.18f));
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 600f;
            var types = VehicleSheet.All;
            var log = new StringBuilder("type\tnear\tbody\tmid\tfar\tnear_bytes\n");
            foreach (var t in types)
            {
                var near = VehicleMesh.Near(t);
                log.Append($"{t.Id}\t{VehicleMesh.Triangles(near)}\t{VehicleMesh.Triangles(VehicleMesh.Body(t))}\t{VehicleMesh.Triangles(VehicleMesh.Mid(t))}\t{VehicleMesh.Triangles(VehicleMesh.Far(t))}\t{near.vertexCount * 44 + near.GetIndexCount(0) * 2}\n");
                int n = VehicleSkin.Layout; var px = VehicleSkin.Pixels(t, n);
                for (int i = 0; i < px.Length; i++) { byte r = (byte)(255 * Mathf.LinearToGammaSpace((px[i].r * 0.3f + px[i].g) / 255f)); px[i] = new Color32((byte)Mathf.Max(r, px[i].a), r, r, 255); }
                var pic = new Texture2D(n, n, TextureFormat.RGBA32, false); pic.SetPixels32(px); File.WriteAllBytes($"{dir}/skin_{t.Id}.png", pic.EncodeToPNG());
            }
            log.Append($"wheel\t{VehicleMesh.Triangles(VehicleMesh.Wheel(true))}\t{VehicleMesh.Triangles(VehicleMesh.Wheel(false))}\n");
            File.WriteAllText(Path.Combine(dir, "triangles.txt"), log.ToString());
            for (int pass = 0; pass < 2; pass++)
            {
                bool day = pass == 0;
                string tod = day ? "day" : "night";
                cam.backgroundColor = day ? new Color(0.62f, 0.74f, 0.88f) : new Color(0.02f, 0.03f, 0.06f);
                sun.intensity = day ? 2f : 0.08f; sun.color = day ? new Color(1f, 0.95f, 0.86f) : new Color(0.6f, 0.7f, 1f);
                sun.transform.rotation = Quaternion.Euler(35f, 150f, 0f);
                RenderSettings.ambientSkyColor = day ? new Color(0.55f, 0.68f, 0.88f) : new Color(0.03f, 0.04f, 0.07f);
                RenderSettings.ambientEquatorColor = day ? new Color(0.55f, 0.58f, 0.60f) : new Color(0.025f, 0.03f, 0.04f);
                RenderSettings.ambientGroundColor = day ? new Color(0.16f, 0.17f, 0.14f) : new Color(0.01f, 0.01f, 0.01f);
                for (int i = 0; i < types.Length; i++)
                {
                    var t = types[i];
                    var root = Car(t, i, 0, day ? new Vector4(1, 0, 0, 0) : new Vector4(1, 1, 1, 1));
                    float k = t.Length / 4.7f, y = t.Height * 0.47f;
                    Shot(cam, new Vector3(0, y, 0), Quaternion.Euler(8f, 214f, 0f), 11.5f * k, 20f, 720, 400, $"{dir}/{t.Id}_{tod}_1front34.png");
                    Shot(cam, new Vector3(0, y, 0), Quaternion.Euler(3f, 270f, 0f), 11.5f * k, 20f, 720, 400, $"{dir}/{t.Id}_{tod}_2side.png");
                    Shot(cam, new Vector3(0, y, 0), Quaternion.Euler(6f, 0f, 0f), 11.5f * k, 20f, 720, 400, $"{dir}/{t.Id}_{tod}_3rear.png");
                    Shot(cam, new Vector3(0, y, 0), Quaternion.Euler(8f, 38f, 0f), 11.5f * k, 20f, 720, 400, $"{dir}/{t.Id}_{tod}_4rear34.png");
                    UnityEngine.Object.DestroyImmediate(root);
                }
                for (int i = 0; day && i < types.Length; i++)
                    for (int level = 0; level < 4; level++)
                    {
                        var root = Car(types[i], i, 0, new Vector4(1, 0, 0, 0), level);
                        float k = types[i].Length / 4.7f, y = types[i].Height * 0.47f;
                        Shot(cam, new Vector3(0, y, 0), Quaternion.Euler(8f, 214f, 0f), 11.5f * k, 20f, 480, 266, $"{dir}/levels_{types[i].Id}_{level}.png");
                        UnityEngine.Object.DestroyImmediate(root);
                    }
                // The road as the driver sees it: the lens at 1.5 m, the cars at 10, 25 and 60 m, oncoming on the left, driven behind on the right.
                foreach (float d in new[] { 10f, 25f, 60f })
                    for (int set = 0; set < 2; set++)
                    {
                        var made = new GameObject[4];
                        for (int k = 0; k < 4; k++)
                        {
                            int i = (set * 4 + k) % types.Length;
                            made[k] = Car(types[i], i, d, new Vector4(1, 0, 0, 0));
                            float side = k % 2 == 0 ? -1.9f : 1.9f;
                            made[k].transform.SetPositionAndRotation(new Vector3(side, 0.01f, d + types[i].Length * 0.5f + (k / 2) * 9f), Quaternion.Euler(0, k % 2 == 0 ? 180 : 0, 0));
                        }
                        var eye = new Vector3(0.9f, 1.5f, 0);
                        cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(1f, 0, 0)); cam.fieldOfView = 60f;
                        Save(cam, 1280, 720, $"{dir}/road_{tod}_{d:00}m_{set}.png");
                        foreach (var g in made) UnityEngine.Object.DestroyImmediate(g);
                    }
            }
            Debug.Log("PreviewTraffic: pictures saved to " + dir);
        }

        static void Plane(Vector3 p, Vector3 s, Color c)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            g.transform.position = p; g.transform.localScale = s;
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", 0.05f);
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>One vehicle as the game draws it at <paramref name="d"/> metres.</summary>
        static GameObject Car(VehicleType t, int i, float d, Vector4 lamps, int level = -1)
        {
            var root = new GameObject(t.Id);
            var mat = new Material(Resources.Load<Material>(TrafficView.MaterialPath));
            mat.SetFloat("_Plain", phone ? 1f : 0f); mat.SetVector("_Dirt", TrafficView.Dirt(Vector4.zero, 0f));
            var c = VehicleSheet.Colours[(i + 1) % VehicleSheet.Colours.Length];
            if (t.WhiteShare > 0) c = VehicleSheet.Colours[1];   // white
            if (level < 0) level = TrafficView.Level(d, phone ? 30f : 60f, 300f, !phone);
            var body = level == 0 ? VehicleMesh.Near(t) : level == 1 ? VehicleMesh.Body(t) : level == 2 ? VehicleMesh.Mid(t) : VehicleMesh.Far(t);
            Part(root, body, mat, Skin(t), new Vector4(c.r, c.g, c.b, 0.65f), lamps);
            if (level == 3) return root;
            var wheel = VehicleMesh.Wheel(!phone);
            var centres = new Vector3[4];
            VehicleMesh.Wheels(t, centres, out var scale);
            for (int w = 0; w < 4; w++)
            {
                var g = new GameObject("wheel" + w);
                g.transform.SetParent(root.transform, false);
                g.transform.localPosition = centres[w]; g.transform.localScale = scale;
                g.transform.localRotation = Quaternion.Euler(0, d <= 0 && w < 2 ? 12f : 0f, 0) * Quaternion.Euler(20f * w, 0, 0);
                Part(g, wheel, mat, Skin(null), new Vector4(1, 1, 1, 0.6f), Vector4.zero);
            }
            return root;
        }

        static Texture2D Skin(VehicleType t)
        {
            string key = t == null ? "wheel" : t.Id;
            if (Skins.TryGetValue(key, out var s) && s != null) return s;
            int n = (t == null ? 128 : VehicleSkin.Layout) / (phone ? 2 : 1);
            return Skins[key] = VehicleSkin.Texture(t == null ? VehicleSkin.Wheel(n) : VehicleSkin.Pixels(t, n), n, 5);
        }

        static void Part(GameObject g, Mesh mesh, Material mat, Texture2D skin, Vector4 paint, Vector4 lamps)
        {
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = g.AddComponent<MeshRenderer>(); r.sharedMaterial = mat;
            var b = new MaterialPropertyBlock(); b.SetVector("_Paint", paint); b.SetVector("_Lamps", lamps); b.SetTexture("_Skin", skin); r.SetPropertyBlock(b);
        }

        static void Shot(Camera cam, Vector3 target, Quaternion look, float distance, float fov, int w, int h, string path)
        {
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(target - look * Vector3.forward * distance, look);
            Save(cam, w, h, path);
        }

        static void Save(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.aspect = (float)w / h;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
