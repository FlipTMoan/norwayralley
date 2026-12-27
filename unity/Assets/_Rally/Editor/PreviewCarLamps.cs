using System;
using System.IO;
using System.Linq;
using Rally.Core;
using Rally.Vehicle;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Rally.Editor
{
    /// <summary>
    /// The garage cars' lamps (Vehicle/CarLampTable), checked outside the game. <c>DISPLAY=:0 Unity -batchmode -projectPath unity
    /// -executeMethod Rally.Editor.PreviewCarLamps.Measure -lampOut DIR -quit</c>: every car straight from the front and from behind, 2 mm a
    /// pixel (x ±1.2 m, y 0…1.8 m), and its geometry in car space (DIR/KIND.car: what the lamp table is read off). <c>Bake</c>: the lenses' shapes
    /// off the models into Resources/CarLamps/shapes.bytes, after every change of the table or a model. <c>Look</c>: every car with its lamps on a grey
    /// plane in the game's own light and exposure, from the chase camera and from in front, by day, at dusk and at night, braking, reversing, with a broken
    /// lamp, in fog and far off (DIR/KIND_VIEW_LIGHT.png).
    /// </summary>
    public static class PreviewCarLamps
    {
        static string Out()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-lampOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/lamps");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void Bake()
        {
            var cars = Garage.Choosable.Select(k => (k, CarLampTable.Cut(CarLampTable.For(k), CarLampTable.Triangles(AssetDatabase.LoadAssetAtPath<GameObject>(CarGarageBuilder.PrefabPath(k)))))).ToArray();
            string path = "Assets/_Rally/Runtime/Vehicle/Resources/" + CarLampTable.ShapesPath + ".bytes";
            File.WriteAllBytes(path, CarLampTable.Encode(cars));
            AssetDatabase.ImportAsset(path);
            Debug.Log($"PreviewCarLamps: the lenses of {cars.Length} cars in {path}, {new FileInfo(path).Length} bytes");
        }

        /// <summary>The sun's height (°), the weather's fog.</summary>
        static readonly (string name, double sun, float fog)[] Lights = { ("day", 25, 0f), ("dusk", -4, 0f), ("night", -25, 0f), ("fog", -25, 1f) };

        public static void Look()
        {
            string dir = Out();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 200f;
            var asphalt = new Material(Shader.Find("Universal Render Pipeline/Lit")); asphalt.SetColor("_BaseColor", new Color(0.1f, 0.1f, 0.1f)); asphalt.SetFloat("_Smoothness", 0.2f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = asphalt;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.nearClipPlane = 0.1f; cam.farClipPlane = 1500f; cam.fieldOfView = 60f; cam.allowHDR = true;
            cam.GetUniversalAdditionalCameraData().renderPostProcessing = true;
            var style = new GameObject("Post").AddComponent<Volume>();
            style.isGlobal = true; style.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/_Rally/Settings/RallyPost.asset");
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var exposure = profile.Add<ColorAdjustments>(true);
            var over = new GameObject("Exposure").AddComponent<Volume>(); over.isGlobal = true; over.priority = 10; over.sharedProfile = profile;
            RenderSettings.skybox = null; RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared;
            foreach (var kind in Garage.Choosable)
            {
                var car = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CarGarageBuilder.PrefabPath(kind)));
                foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                var lamps = CarLamps.Fit(car, kind, "the pictures");
                foreach (var (name, el, fog) in Lights)
                {
                    var w = WeatherState.Layers(0f, 0f, 0f, 0f, WeatherSource.Chosen, 0f); w.Fog = fog;
                    var s = SceneLook.Evaluate(new Sun(el, el, 140, 0), DayPalette.Default, w);
                    sun.color = s.SunColor; sun.intensity = s.SunIntensity; sun.shadowStrength = s.ShadowStrength; sun.transform.rotation = Quaternion.LookRotation(-s.ToSun);
                    RenderSettings.ambientSkyColor = s.AmbientSky; RenderSettings.ambientEquatorColor = s.AmbientEquator; RenderSettings.ambientGroundColor = s.AmbientGround;
                    RenderSettings.fogColor = s.FogColor; RenderSettings.fogDensity = fog > 0f ? 0.02f : 0.0007f; cam.backgroundColor = s.FogColor;
                    exposure.postExposure.Override(s.PostExposure + s.DayLift);
                    float dark = WindowLights.Darkness(s.ExposureEv);
                    void Lamps(bool brake, bool reverse, float left = 1f) => lamps.Show(left, 1f, brake, reverse, dark, fog, 0f, true);
                    void From(string view, float yaw, float back, float up, float fov = 60f)
                    {
                        cam.fieldOfView = fov;
                        cam.transform.position = Quaternion.Euler(0f, yaw, 0f) * new Vector3(0f, up, -back);
                        cam.transform.LookAt(new Vector3(0f, 0.7f, 0f));
                        for (int pass = 0; pass < 2; pass++) Shot(cam, 640, 400, $"{dir}/{kind}_{view}_{name}.png");
                    }
                    Lamps(false, false);
                    From("chase", 0f, 6.5f, 2.4f); From("front", 155f, 5.5f, 1.5f);
                    if (name == "day") continue;
                    if (name != "fog") { From("side", 78f, 5.5f, 1.4f); Lamps(true, false); From("brake", 20f, 5.5f, 1.8f); }
                    if (name != "night") continue;
                    Lamps(false, true); From("reverse", -20f, 5.5f, 1.8f);
                    Lamps(false, false, 0f); From("broken", 180f, 5.5f, 1.5f);
                    if (kind != CarKind.Porsche && kind != CarKind.Volvo240) continue;
                    Lamps(false, false);
                    foreach (int far in new[] { 40, 120, 400 }) { From("tail" + far, 3f, far, 2.4f); From("head" + far, 177f, far, 2.4f); }
                    Lamps(true, false); From("brake120", 3f, 120f, 2.4f);
                }
                UnityEngine.Object.DestroyImmediate(car);
            }
            Debug.Log("PreviewCarLamps: looked into " + dir);
        }

        public static void Measure()
        {
            string dir = Out();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 0.8f;
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.8f, 0.8f, 0.8f);
            RenderSettings.skybox = null;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.1f, 0.12f, 0.2f, 1f);
            cam.orthographic = true; cam.orthographicSize = 0.9f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 8.5f;
            foreach (var kind in Garage.Choosable)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CarGarageBuilder.PrefabPath(kind));
                if (prefab == null) continue;
                var car = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                foreach (var l in car.GetComponentsInChildren<Light>(true)) l.enabled = false;
                Dump(car, $"{dir}/{kind}.car");
                for (int side = 0; side < 2; side++)
                {
                    var look = Quaternion.Euler(0f, side == 0 ? 180f : 0f, 0f);
                    sun.transform.rotation = look * Quaternion.Euler(25f, 20f, 0f);
                    cam.transform.rotation = look;
                    cam.transform.position = new Vector3(0f, 0.9f, 0f) - look * Vector3.forward * 5f;
                    for (int pass = 0; pass < 2; pass++) Shot(cam, 1200, 900, $"{dir}/{kind}_{(side == 0 ? "front" : "rear")}.png");   // the first picture of a car comes out unlit
                }
                UnityEngine.Object.DestroyImmediate(car);
            }
            Debug.Log("PreviewCarLamps: measured into " + dir);
        }

        /// <summary>Every drawn mesh in car space: name, then per sub-mesh its material's name and colour, positions, normals, texture coordinates, triangles (little endian).</summary>
        static void Dump(GameObject car, string path)
        {
            using var w = new BinaryWriter(File.Create(path));
            var filters = car.GetComponentsInChildren<MeshFilter>(true);
            w.Write(filters.Length);
            foreach (var f in filters)
            {
                var mesh = f.sharedMesh; var mats = f.GetComponent<MeshRenderer>().sharedMaterials;
                var m = car.transform.worldToLocalMatrix * f.transform.localToWorldMatrix; var nm = m.inverse.transpose;
                var v = mesh.vertices; var n = mesh.normals; var uv = mesh.uv;
                w.Write(f.name); w.Write(mesh.isReadable); w.Write(v.Length);
                for (int i = 0; i < v.Length; i++)
                {
                    var p = m.MultiplyPoint3x4(v[i]); var q = i < n.Length ? nm.MultiplyVector(n[i]).normalized : Vector3.up; var t = i < uv.Length ? uv[i] : Vector2.zero;
                    w.Write(p.x); w.Write(p.y); w.Write(p.z); w.Write(q.x); w.Write(q.y); w.Write(q.z); w.Write(t.x); w.Write(t.y);
                }
                w.Write(mesh.subMeshCount);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var mat = mats.Length > 0 ? mats[Mathf.Min(s, mats.Length - 1)] : null;
                    var c = mat != null && mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
                    w.Write(mat != null ? mat.name : ""); w.Write(mat != null && mat.mainTexture != null ? AssetDatabase.GetAssetPath(mat.mainTexture) : "");
                    w.Write(c.r); w.Write(c.g); w.Write(c.b); w.Write(c.a);
                    var tris = mesh.GetTriangles(s);
                    w.Write(tris.Length);
                    foreach (int k in tris) w.Write(k);
                }
            }
        }

        static void Shot(Camera cam, int w, int h, string path)
        {
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt; cam.aspect = (float)w / h;
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
