using System;
using System.IO;
using Rally.Actors;
using Unity.Mathematics;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// Check pictures of the cyclists and walkers (Actors/PersonMesh, PersonPose) without driving: a line of the different people, summer and winter, riding
    /// and walking through a stride, the way from the tumble to standing, the coarse level, and the triangles of each.
    /// <c>DISPLAY=:0 Unity -batchmode -projectPath unity -executeMethod Rally.Editor.PreviewPeople.Run -peopleOut DIR</c>
    /// </summary>
    public static class PreviewPeople
    {
        public static void Run()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-peopleOut");
            string dir = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.GetFullPath("Logs/people");
            Directory.CreateDirectory(dir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 2f; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(40f, 150f, 0f);
            RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(0.5f, 0.53f, 0.58f); RenderSettings.skybox = null;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane); ground.transform.localScale = Vector3.one * 4f;
            var gm = new Material(Shader.Find("Universal Render Pipeline/Lit")); gm.SetColor("_BaseColor", new Color(0.35f, 0.36f, 0.36f)); gm.SetFloat("_Smoothness", 0.1f);
            ground.GetComponent<MeshRenderer>().sharedMaterial = gm;
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.8f, 0.88f, 1f); cam.fieldOfView = 30f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
            Shader.SetGlobalVector("_Xmas", Vector4.zero);
            PersonView.SetDrawM(500f);
            var log = new System.Text.StringBuilder();
            foreach (bool winter in new[] { false, true })
                foreach (PersonKind kind in new[] { PersonKind.Walker, PersonKind.Cyclist })
                {
                    var root = new GameObject("row");
                    for (int k = 0; k < 8; k++)
                    {
                        var look = PersonLook.Of(kind, (uint)(k * 5 % PersonLook.Variants), winter, false);
                        var pose = kind == PersonKind.Walker ? PersonPose.Walking(k * PersonPose.Stride / 8f, 1.4f, k == 3 ? 1f : 0f) : PersonPose.Riding(k * PersonPose.Development / 8f, 5f, k == 5 ? 1f : 0f, 0.17f, k == 3 ? 1.2f : 0f, k == 7);
                        Still(look, pose, 0, new Vector3((k - 3.5f) * (kind == PersonKind.Walker ? 0.95f : 1.0f), 0f, 0f), kind == PersonKind.Cyclist, root.transform);
                    }
                    string n = $"{dir}/{(winter ? "winter" : "summer")}_{kind.ToString().ToLowerInvariant()}";
                    for (int pass = 0; pass < 2; pass++) Shot(cam, new Vector3(0f, 0.9f, 0f), Quaternion.Euler(6f, 205f, 0f), 13f, 1600, 500, n + "_front.png");
                    Shot(cam, new Vector3(0f, 0.9f, 0f), Quaternion.Euler(6f, 25f, 0f), 13f, 1600, 500, n + "_back.png");
                    UnityEngine.Object.DestroyImmediate(root);
                }
            // One of each, near, from the side; the coarse level beside the fine one; the cost.
            foreach (PersonKind kind in new[] { PersonKind.Walker, PersonKind.Cyclist })
            {
                var root = new GameObject("side");
                var look = PersonLook.Of(kind, 1, false, false);
                for (int l = 0; l < 2; l++)
                {
                    int tris = Still(look, kind == PersonKind.Walker ? PersonPose.Walking(0.36f, 1.4f, 0f) : PersonPose.Riding(0.9f, 5f, 0f, 0f, 0f, false), l, new Vector3(0f, 0f, l * -2.1f + 1.05f), kind == PersonKind.Cyclist, root.transform);
                    log.AppendLine($"{kind} level {l}: {tris} triangles");
                }
                Shot(cam, new Vector3(0f, 0.9f, 0f), Quaternion.Euler(3f, 270f, 0f), 7f, 1400, 800, $"{dir}/{kind.ToString().ToLowerInvariant()}_side.png");
                UnityEngine.Object.DestroyImmediate(root);
            }
            // From the hit to his feet.
            {
                var root = new GameObject("fall"); var look = PersonLook.Of(PersonKind.Walker, 4, false, false);
                var poses = new[] { PersonPose.Tumbling(0.25f), PersonPose.Tumbling(0.5f), PersonPose.Tumbling(1f), PersonPose.Sitting(0f), PersonPose.Sitting(0.5f), PersonPose.Sitting(1f), PersonPose.GettingUp(0.35f, 0f), PersonPose.GettingUp(0.65f, 0f), PersonPose.GettingUp(1f, 0f) };
                for (int k = 0; k < poses.Length; k++) Still(look, poses[k], 0, new Vector3(0f, 0f, (k - 4) * -1.5f), false, root.transform);
                Shot(cam, new Vector3(0f, 0.7f, 0f), Quaternion.Euler(8f, 270f, 0f), 16f, 1800, 420, $"{dir}/fall.png");
                UnityEngine.Object.DestroyImmediate(root);
            }
            // At night in a car's headlights: tape and lamps.
            {
                var root = new GameObject("night");
                Still(PersonLook.Of(PersonKind.Cyclist, 0, false, true), PersonPose.Riding(1f, 5f, 0f, 0f, 0f, false), 0, new Vector3(1f, 0f, 0f), true, root.transform);
                Still(PersonLook.Of(PersonKind.Walker, 3, true, true), PersonPose.Walking(0.3f, 1.4f, 0f), 0, new Vector3(-0.6f, 0f, 0f), false, root.transform);
                cam.backgroundColor = new Color(0.02f, 0.03f, 0.06f, 1f); sun.intensity = 0.02f; RenderSettings.ambientLight = new Color(0.03f, 0.035f, 0.05f);
                Shader.SetGlobalVector("_Xmas", new Vector4(0f, 1f, 0f, 0f));
                Rally.Core.HeadlightBeam.Publish();
                var lamp = new GameObject("lamp").AddComponent<Light>(); lamp.type = LightType.Spot; lamp.range = 130f; lamp.intensity = 185f; lamp.spotAngle = 80f; lamp.innerSpotAngle = 30f;
                lamp.transform.SetPositionAndRotation(new Vector3(0.6f, 0.7f, -18f), Quaternion.Euler(-1f, 0f, 0f));
                cam.fieldOfView = 14f;
                for (int pass = 0; pass < 2; pass++) Shot(cam, new Vector3(0f, 0.9f, 0f), Quaternion.Euler(1.5f, 0f, 0f), 18f, 1200, 700, $"{dir}/night.png");
                UnityEngine.Object.DestroyImmediate(root);
            }
            File.WriteAllText(dir + "/people.txt", log.ToString());
            Debug.Log("PreviewPeople: pictures saved to " + dir + "\n" + log);
        }

        /// <summary>Somebody in a pose as plain meshes (an editor render does not run the skinning); the triangles.</summary>
        static int Still(in PersonLook look, in PersonPose pose, int lod, Vector3 at, bool bike, Transform parent)
        {
            int tris = 0;
            var bones = new Transform[PersonMesh.Bones];
            var body = new GameObject("p").transform;
            body.localScale = Vector3.one * PersonView.SizeOf(look);
            var s = PersonView.Rig(body, PersonMesh.Pivots, PersonMesh.Parents, bones, new Bounds(Vector3.zero, Vector3.one * 3f));
            s.sharedMesh = PersonMesh.Build(look, lod);
            PersonView.Apply(bones, pose);
            Bake(s);
            if (!bike) return tris;
            var wheels = new Transform[4];
            var b = new GameObject("b").transform;
            s = PersonView.Rig(b, PersonMesh.BikePivots, new[] { -1, 0, 0, 0 }, wheels, new Bounds(Vector3.zero, Vector3.one * 3f));
            s.sharedMesh = PersonMesh.BuildBike(look.Bike, lod);
            PersonView.ApplyBike(wheels, pose);
            Bake(s);
            return tris;

            void Bake(SkinnedMeshRenderer smr)
            {
                var m = new Mesh(); smr.BakeMesh(m, true);
                var still = new GameObject("still"); still.transform.SetParent(parent, false); still.transform.localPosition = at; still.transform.localScale = smr.transform.localScale;
                still.AddComponent<MeshFilter>().sharedMesh = m; still.AddComponent<MeshRenderer>().sharedMaterial = PersonView.Mat;
                tris += m.triangles.Length / 3;
                UnityEngine.Object.DestroyImmediate(smr.gameObject);
            }
        }

        static void Shot(Camera cam, Vector3 target, Quaternion look, float distance, int w, int h, string path)
        {
            cam.transform.rotation = look; cam.transform.position = target - look * Vector3.forward * distance;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 8 };
            cam.targetTexture = rt; cam.aspect = (float)w / h; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = null;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
        }
    }
}
