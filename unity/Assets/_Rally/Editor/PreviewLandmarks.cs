using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-executeMethod Rally.Editor.PreviewLandmarks.Run -previewLandmarks -previewOut DIR</c> (with a display): every landmark record
    /// (plan_20261214_landmarks) built by the game's own generator (<see cref="Buildings.LandmarkMeshes"/>) with the game's house
    /// material on flat ground in a low sun, shot from roughly where its reference photo was taken (<see cref="Views"/>), from above,
    /// and as its three LODs; plus stats.json (triangles per LOD, top). The review sheets are made from these beside the references.
    /// </summary>
    public static class PreviewLandmarks
    {
        /// <summary>Camera compass bearing from the landmark (0 north, 90 east) and elevation, per reference photo (estimated).</summary>
        static readonly Dictionary<string, (float az, float elev)> Views = new Dictionary<string, (float, float)>
        {
            ["nidarosdomen"] = (270, 4), ["akershus"] = (215, 6), ["akershus-festning"] = (210, 25), ["ishavskatedralen"] = (290, 5),
            ["operahuset"] = (250, 6), ["holmenkollbakken"] = (40, 12), ["slottet"] = (110, 3), ["radhuset"] = (0, 5), ["stortinget"] = (300, 3),
            ["nordkapphallen"] = (190, 4), ["nordkapp-globe"] = (200, 8), ["lindesnes-fyr"] = (270, 8), ["stavanger-domkirke"] = (80, 8),
            ["hakonshallen"] = (300, 5), ["rosenkrantztarnet"] = (200, 5), ["stegastein"] = (100, 2), ["fredriksten"] = (0, 30),
            ["vikingskipet"] = (270, 4), ["roros-kirke"] = (150, 5), ["vardohus"] = (200, 45), ["domkirkeodden"] = (160, 10),
            ["the-twist"] = (270, 8), ["frammuseet"] = (240, 4), ["gjoa"] = (240, 4),
        };

        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            int oi = System.Array.IndexOf(args, "-previewOut");
            string outDir = oi >= 0 && oi + 1 < args.Length ? args[oi + 1] : Path.GetFullPath("Logs/landmarks");
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2.0f; sun.color = new Color(1f, 0.95f, 0.86f); sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(35, 30, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.55f, 0.6f, 0.68f));
            RenderSettings.ambientProbe = sh;
            RenderSettings.ambientLight = new Color(0.42f, 0.47f, 0.55f);

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.74f, 0.86f);
            cam.nearClipPlane = 0.5f; cam.farClipPlane = 5000;
            const int W = 1280, H = 960;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;

            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.33f, 0.40f, 0.24f) };
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(200, 1, 200); ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            ground.transform.position = new Vector3(0, -0.02f, 0);

            var mat = new Material(Resources.Load<Shader>("House/House")) { name = "House" };
            cam.transform.position = new Vector3(0, 10, -60); cam.Render();   // warm-up

            var stats = new StringBuilder("[\n");
            bool first = true;
            foreach (var spec in LandmarkTable.All)
            {
                if (spec.Shape == LandmarkShape.Park || spec.Shape == LandmarkShape.Arch) continue;   // not built by LandmarkMeshes (World/VigelandPark, World/Torghatten; live shots)
                var piece = Buildings.LandmarkMeshes(spec, float2.zero, p => 0f, spec.Footprint);
                var gos = new GameObject[3];
                for (int l = 0; l < 3; l++)
                {
                    gos[l] = new GameObject("LOD" + l);
                    gos[l].AddComponent<MeshFilter>().sharedMesh = piece.Lods[l];
                    var mr = gos[l].AddComponent<MeshRenderer>(); mr.sharedMaterial = piece.Faces[l].With(mat); mr.shadowCastingMode = ShadowCastingMode.On;
                    gos[l].SetActive(false);
                }
                var b = piece.Lods[0].bounds;
                float size = math.max(math.max(b.size.x, b.size.z), b.size.y);
                var (az, elev) = Views.TryGetValue(spec.Slug, out var v) ? v : (225f, 8f);
                cam.orthographic = false; cam.fieldOfView = 40;
                float dist = size * 0.7f / math.tan(math.radians(20));
                var dir = new Vector3(math.sin(math.radians(az)), 0, math.cos(math.radians(az)));
                var look = new Vector3(b.center.x, b.min.y + b.size.y * 0.42f, b.center.z);
                for (int l = 0; l < 3; l++)
                {
                    gos[l].SetActive(true);
                    var pos = look + dir * dist * math.cos(math.radians(elev)) + Vector3.up * (dist * math.sin(math.radians(elev)));
                    pos.y = math.max(pos.y, 1.6f);
                    cam.transform.position = pos; cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
                    Save(cam, rt, Path.Combine(outDir, l == 0 ? $"{spec.Slug}_view.png" : $"{spec.Slug}_lod{l}.png"));
                    if (l == 0)
                    {
                        // From above at 55°, the other side: the plan and the roofs.
                        var dir2 = -dir;
                        var pos2 = look + dir2 * dist * math.cos(math.radians(55)) + Vector3.up * (dist * math.sin(math.radians(55)));
                        cam.transform.position = pos2; cam.transform.rotation = Quaternion.LookRotation(look - pos2, Vector3.up);
                        Save(cam, rt, Path.Combine(outDir, $"{spec.Slug}_above.png"));
                    }
                    gos[l].SetActive(false);
                }
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                stats.Append(first ? "" : ",\n").Append($"  {{\"slug\": \"{spec.Slug}\", \"tris\": [{piece.Triangles[0]}, {piece.Triangles[1]}, {piece.Triangles[2]}], \"top\": {piece.Top.ToString("0.0", ci)}, \"sizeX\": {b.size.x.ToString("0.0", ci)}, \"sizeZ\": {b.size.z.ToString("0.0", ci)}}}");
                first = false;
                foreach (var go in gos) Object.DestroyImmediate(go);
                foreach (var m in piece.Lods) Object.DestroyImmediate(m);
                piece.DestroyFaces();
            }
            File.WriteAllText(Path.Combine(outDir, "stats.json"), stats.Append("\n]\n").ToString());
            Debug.Log("[landmarks] preview done: " + outDir);
            EditorApplication.Exit(0);
        }

        static void Save(Camera cam, RenderTexture rt, string path)
        {
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }
    }
}
