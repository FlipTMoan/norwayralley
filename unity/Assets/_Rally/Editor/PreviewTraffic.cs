using System;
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
    /// The traffic lineup (tasks/plan_20261212_traffic.md P0): every roster body (Traffic/VehicleSheet, VehicleMesh, Rally/TrafficBody) side by side
    /// at LOD0 in one paint each, side-on, front-on, from behind and three-quarter, by day and at dusk with the lamps on (one with brake and an indicator),
    /// plus triangles.txt with the triangle counts and the mesh bytes.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewTraffic.Run -trafficOut DIR -quit</c>
    /// </summary>
    public static class PreviewTraffic
    {
        [MenuItem("Rally/Render Traffic Lineup")]
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int ai = Array.IndexOf(args, "-trafficOut");
            string dir = ai >= 0 && ai + 1 < args.Length ? args[ai + 1] : Path.GetFullPath("Logs/traffic");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2f; sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(40f, 140f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.53f, 0.58f);
            RenderSettings.skybox = null;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 10f;
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.30f, 0.31f, 0.32f)); gm.SetFloat("_Smoothness", 0.1f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.8f, 0.88f, 1f);
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 300f;

            var shader = Shader.Find("Rally/TrafficBody");
            var mat = new Material(shader) { enableInstancing = true };
            var wheel = VehicleMesh.Wheel();
            var types = VehicleSheet.All;
            var roots = new GameObject[types.Length];
            var mpbs = new MaterialPropertyBlock[types.Length];
            var log = new StringBuilder("type\tlod0_tris\tlod1_tris\tlod2_tris\twheel_tris\tlod0_bytes\n");
            long bytes = 0;
            const float Gap = 3.2f;
            var centres = new Vector3[4];
            for (int i = 0; i < types.Length; i++)
            {
                var t = types[i];
                // The lineup shows LOD0 (what a car closer than 60 m looks like); LOD1 and LOD2 are counted.
                var body = VehicleMesh.Near(t);
                var lod1 = VehicleMesh.Body(t);
                var far = VehicleMesh.Far(t);
                long b = body.vertexCount * (12 + 12 + 16 + 8) + body.GetIndexCount(0) * 4;
                bytes += b + lod1.vertexCount * 48 + lod1.GetIndexCount(0) * 4 + far.vertexCount * 48 + far.GetIndexCount(0) * 4;
                log.Append($"{t.Id}\t{VehicleMesh.Triangles(body)}\t{VehicleMesh.Triangles(lod1)}\t{VehicleMesh.Triangles(far)}\t{VehicleMesh.Triangles(wheel)}\t{b}\n");
                var root = new GameObject(t.Id);
                root.transform.position = new Vector3((i - (types.Length - 1) * 0.5f) * Gap, 0, 0);
                root.AddComponent<MeshFilter>().sharedMesh = body;
                var mr = root.AddComponent<MeshRenderer>(); mr.sharedMaterial = mat;
                var c = VehicleSheet.Colours[i % VehicleSheet.Colours.Length];
                if (t.WhiteShare > 0) c = VehicleSheet.Colours[0];
                mpbs[i] = new MaterialPropertyBlock();
                mpbs[i].SetVector("_Paint", new Vector4(c.r, c.g, c.b, 1));
                mpbs[i].SetVector("_Lamps", new Vector4(1, 0, 0, 0));
                mr.SetPropertyBlock(mpbs[i]);
                VehicleMesh.Wheels(t, centres, out var scale);
                for (int w = 0; w < 4; w++)
                {
                    var wg = new GameObject("wheel" + w);
                    wg.transform.SetParent(root.transform, false);
                    wg.transform.localPosition = centres[w]; wg.transform.localScale = scale;
                    wg.AddComponent<MeshFilter>().sharedMesh = wheel;
                    var wr = wg.AddComponent<MeshRenderer>(); wr.sharedMaterial = mat;
                    var wb = new MaterialPropertyBlock(); wb.SetVector("_Paint", Vector4.one); wb.SetVector("_Lamps", Vector4.zero); wr.SetPropertyBlock(wb);
                }
                roots[i] = root;
            }
            log.Append($"total mesh bytes\t{bytes}\n");
            File.WriteAllText(Path.Combine(dir, "triangles.txt"), log.ToString());

            for (int pass = 0; pass < 2; pass++)
            {
                string tod = pass == 0 ? "day" : "dusk";
                if (pass == 1)
                {
                    cam.backgroundColor = new Color(0.10f, 0.12f, 0.20f, 1f); sun.intensity = 0.15f; sun.transform.rotation = Quaternion.Euler(4f, 250f, 0f);
                    RenderSettings.ambientLight = new Color(0.10f, 0.11f, 0.16f);
                    // One car braking with its left indicator on, to see every lamp channel.
                    mpbs[2].SetVector("_Lamps", new Vector4(1, 1, 1, 0)); roots[2].GetComponent<MeshRenderer>().SetPropertyBlock(mpbs[2]);
                }
                cam.orthographic = true;
                cam.orthographicSize = 1.75f;
                // Side-on in two rows of five (6.6 m apart), front-on and from behind all ten (3.2 m apart); 3000 px wide.
                for (int row = 0; row < 2; row++)
                {
                    for (int i = 0; i < types.Length; i++)
                    {
                        int k = i - row * 5;
                        roots[i].transform.SetPositionAndRotation(new Vector3(k >= 0 && k < 5 ? (k - 2) * 6.6f : 1000f, 0, 0), Quaternion.Euler(0, 90, 0));
                    }
                    Shot(cam, new Vector3(0, 1.45f, 0), Quaternion.Euler(0f, 0f, 0f), 60f, 3000, (int)(3000 * 3.5f / 34f), $"{dir}/lineup_side{row + 1}_{tod}.png");
                }
                for (int i = 0; i < types.Length; i++) roots[i].transform.SetPositionAndRotation(new Vector3((i - (types.Length - 1) * 0.5f) * Gap, 0, 0), Quaternion.identity);
                Shot(cam, new Vector3(0, 1.45f, 0), Quaternion.Euler(0f, 180f, 0f), 60f, 3000, (int)(3000 * 3.5f / 33f), $"{dir}/lineup_front_{tod}.png");
                Shot(cam, new Vector3(0, 1.45f, 0), Quaternion.Euler(0f, 0f, 0f), 60f, 3000, (int)(3000 * 3.5f / 33f), $"{dir}/lineup_rear_{tod}.png");
                cam.orthographic = false; cam.fieldOfView = 30f;
                for (int i = 0; i < types.Length; i++) roots[i].transform.SetPositionAndRotation(new Vector3((i - (types.Length - 1) * 0.5f) * Gap, 0, 0), Quaternion.identity);
                Shot(cam, new Vector3(0, 0.8f, 0), Quaternion.Euler(14f, 215f, 0f), 42f, 1920, 800, $"{dir}/lineup_34front_{tod}.png");
                Shot(cam, new Vector3(0, 0.8f, 0), Quaternion.Euler(14f, 35f, 0f), 42f, 1920, 800, $"{dir}/lineup_34rear_{tod}.png");
                for (int i = 0; i < types.Length; i++)
                {
                    var p = roots[i].transform.position;
                    Shot(cam, p + new Vector3(0, 0.8f, 0), Quaternion.Euler(10f, 215f, 0f), 13f, 960, 600, $"{dir}/{types[i].Id}_34_{tod}.png");
                }
            }
            Debug.Log("PreviewTraffic: pictures saved to " + dir + "\n" + log);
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
            UnityEngine.Object.DestroyImmediate(tex);
            rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
