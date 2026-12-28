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
    /// <c>-executeMethod Rally.Editor.PreviewStaveChurches.Run -previewStaveChurches -previewOut DIR</c> (with a display): every stave church
    /// record (plan_20261214_stave_churches) built by the game's own generator (<see cref="Buildings.StaveChurchMeshes"/>) with the game's
    /// house material on a flat ground in a low sun, shot from the direction its reference photo was taken (estimated, <see cref="Views"/>),
    /// as an orthographic south elevation (for the measured drawings), and its three LODs; plus stats.json (triangles per LOD, top).
    /// The review sheets beside the references are made from these by the plan's sheet script.
    /// </summary>
    public static class PreviewStaveChurches
    {
        /// <summary>Camera compass bearing from the church (0 north, 90 east, the church's axis east) and elevation, per reference photo.</summary>
        static readonly Dictionary<string, (float az, float elev)> Views = new Dictionary<string, (float, float)>
        {
            ["borgund"] = (225, 14), ["heddal"] = (220, 6), ["urnes"] = (240, 4), ["hopperstad"] = (200, 3), ["lom"] = (180, 3), ["gol"] = (270, 6),
            ["ringebu"] = (250, 6), ["kaupanger"] = (260, 9), ["hegge"] = (215, 5), ["torpo"] = (250, 5), ["uvdal"] = (265, 7), ["roldal"] = (210, 7),
            ["hoyjord"] = (190, 4), ["reinli"] = (180, 3), ["nore"] = (220, 4), ["rollag"] = (225, 5), ["flesberg"] = (190, 3), ["hedalen"] = (250, 6),
            ["lomen"] = (235, 2), ["oye"] = (270, 5), ["undredal"] = (180, 3), ["garmo"] = (250, 3), ["fantoft"] = (260, 0), ["grip"] = (280, 4),
            ["haltdalen"] = (225, 6), ["rodven"] = (250, 5), ["kvernes"] = (180, 3), ["eidsborg"] = (230, 6), ["hore"] = (225, 5), ["gol-nye"] = (270, 4),
            ["template"] = (225, 6),
        };

        public static string Slug(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in name.ToLowerInvariant())
                sb.Append(ch switch { 'ø' => "o", 'å' => "a", 'æ' => "ae", ' ' => "-", _ => ch.ToString() });
            return sb.ToString();
        }

        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            int oi = System.Array.IndexOf(args, "-previewOut");
            string outDir = oi >= 0 && oi + 1 < args.Length ? args[oi + 1] : Path.GetFullPath("Logs/stave");
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2.0f; sun.color = new Color(1f, 0.95f, 0.86f); sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(32, 20, 0);   // a low sun from the south-south-west (the light travels north-north-east)
            RenderSettings.ambientMode = AmbientMode.Flat;
            var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(new Color(0.55f, 0.6f, 0.68f));
            RenderSettings.ambientProbe = sh;
            RenderSettings.ambientLight = new Color(0.42f, 0.47f, 0.55f);

            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.62f, 0.74f, 0.86f);
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 2000;
            const int W = 1280, H = 960;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;

            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.33f, 0.40f, 0.24f) };
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(20, 1, 20); ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            var shader = Resources.Load<Shader>("House/House");
            var mat = new Material(shader) { name = "House" };

            cam.transform.position = new Vector3(0, 10, -60); cam.Render();   // warm-up: the first render's shadows and ambient are not settled
            var stats = new StringBuilder("[\n");
            var specs = new List<StaveChurchSpec>(StaveChurchTable.All) { StaveChurches.Template(400146512, 10.5f, 6.5f) };
            bool first = true;
            foreach (var spec in specs)
            {
                string slug = spec.Name == "template" ? "template" : Slug(spec.Name);
                var piece = Buildings.StaveChurchMeshes(spec, float2.zero, new float2(1, 0), new float2(1, 1), 0f, 0.3f);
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
                var (az, elev) = Views.TryGetValue(slug, out var v) ? v : (225f, 6f);
                // Perspective, 40° vertical field, far enough that the whole church fits with a margin.
                cam.orthographic = false; cam.fieldOfView = 40;
                float dist = size * 0.65f / math.tan(math.radians(20));   // the church about two thirds of the frame
                var dir = new Vector3(math.sin(math.radians(az)), 0, math.cos(math.radians(az)));
                var look = new Vector3(b.center.x, b.size.y * 0.42f, b.center.z);
                var pos = look + dir * dist * math.cos(math.radians(elev)) + Vector3.up * (dist * math.sin(math.radians(elev)));
                pos.y = math.max(pos.y, 1.6f);
                for (int l = 0; l < 3; l++)
                {
                    gos[l].SetActive(true);
                    cam.transform.position = pos; cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
                    Save(cam, rt, Path.Combine(outDir, l == 0 ? $"{slug}_view.png" : $"{slug}_lod{l}.png"));
                    if (l == 0)
                    {
                        // Orthographic south elevation: looking north, the axis left (west) to right (east), like the drawings.
                        cam.orthographic = true;
                        cam.orthographicSize = math.max(b.size.y * 0.55f, b.size.x * 0.55f * H / W) + 0.5f;
                        var c = new Vector3(b.center.x, b.size.y * 0.5f - 0.3f, b.center.z);
                        cam.transform.position = c + new Vector3(0, 0, -60); cam.transform.rotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
                        Save(cam, rt, Path.Combine(outDir, $"{slug}_south.png"));
                        cam.orthographic = false;
                    }
                    gos[l].SetActive(false);
                }
                stats.Append(first ? "" : ",\n").Append($"  {{\"slug\": \"{slug}\", \"way\": {spec.Way}, \"tris\": [{piece.Triangles[0]}, {piece.Triangles[1]}, {piece.Triangles[2]}], \"top\": {piece.Top.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}, \"length\": {b.size.x.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}, \"width\": {b.size.z.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}}}");
                first = false;
                foreach (var go in gos) Object.DestroyImmediate(go);
                foreach (var m in piece.Lods) Object.DestroyImmediate(m);
                piece.DestroyFaces();
            }
            File.WriteAllText(Path.Combine(outDir, "stats.json"), stats.Append("\n]\n").ToString());
            Debug.Log("[stave] preview done: " + outDir);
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
