using System.Collections.Generic;
using System.IO;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-executeMethod Rally.Editor.PreviewSights.Run -previewOut DIR</c> (with a display): the OSM sights' models (World/Sights,
    /// tasks/plan_20261214_osm_features.md) built by the game's own <see cref="SightLayer.Build"/> on a flat test tile with one straight
    /// road and a slope, drawn with the game's Rally/Sights and Rally/Waterfall shaders, by day and by night, plus stats.txt.
    /// </summary>
    public static class PreviewSights
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 50, 3300);
        const double RoadN = 1000;

        sealed class FlatWorld : ISightWorld, IRoadQuery
        {
            public Features FeaturesAt(Utm33 p) => null;
            // flat at 0, a slope falling east from E 1500 (the waterfall)
            public float Ground(Utm33 p) { double x = p.E - Key.Origin.E; return x > 1500 ? -(float)(x - 1500) * 0.7f : 0f; }
            public IRoadQuery Roads => this;
            public void Houses(Bounds25833 b, List<FootprintBox> output) { }
            public void BusStopSigns(Bounds25833 b, List<double2> output) { }
            public int Version => 0;
            public bool Nearest(Utm33 p, double limit, out RoadHit hit)
            {
                double n0 = Key.Origin.N + RoadN, d = math.abs(p.N - n0);
                hit = new RoadHit { Distance = d, Point = new double2(p.E, n0), Tangent = new double2(1, 0), Half = 3f };
                return d <= limit;
            }
            public bool Nearest(Utm33 p, double limit, RoadLayer layer, out RoadHit hit) => Nearest(p, limit, out hit);
            public bool AnyNear(Utm33 p, double limit) => Nearest(p, limit, out _);
            public int BridgeSegmentCount => 0;
            public int TunnelSegmentCount => 0;
            public void TunnelSegmentsNear(Utm33 p, double radius, List<TunnelPiece> output) { }
            public void CollectCarveSegments(Bounds25833 b, Utm33 origin, List<CarveSegment> output) { }
            public void PointsNear(Utm33 p, double radius, List<Utm33> output) { }
            public double CellSize => 48;
        }

        static Utm33 At(double e, double n) => Key.Origin + new double2(e, n);

        public static void Run()
        {
            var args = System.Environment.GetCommandLineArgs();
            int oi = System.Array.IndexOf(args, "-previewOut");
            string outDir = oi >= 0 && oi + 1 < args.Length ? args[oi + 1] : Path.GetFullPath("Logs/sights");
            Directory.CreateDirectory(outDir);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            FloatingOrigin.Set(Key.Origin);

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft;
            RenderSettings.ambientMode = AmbientMode.Flat;
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.nearClipPlane = 0.3f; cam.farClipPlane = 8000; cam.fieldOfView = 45;
            const int W = 1280, H = 800;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            cam.targetTexture = rt;

            var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            Plane("ground", new Vector3(1000, -0.03f, 1000), new Vector3(300, 1, 300), new Color(0.30f, 0.38f, 0.22f), lit);
            Plane("road", new Vector3(1000, 0.0f, (float)RoadN), new Vector3(300, 1, 0.6f), new Color(0.18f, 0.18f, 0.19f), lit);
            var slope = GameObject.CreatePrimitive(PrimitiveType.Plane);   // the waterfall's rock face: falling east at 0.7 from E 1500
            slope.transform.position = new Vector3(1540, -28f, 400); slope.transform.localScale = new Vector3(9.8f, 1, 20);
            slope.transform.rotation = Quaternion.Euler(0, 0, -35f);
            slope.GetComponent<Renderer>().sharedMaterial = new Material(lit) { color = new Color(0.36f, 0.35f, 0.33f) };

            var sights = new List<Sight>
            {
                new Sight { Id = 1, Kind = SightKind.Turbine, Height = 150, Rotor = 112, Points = { At(300, 600) } },
                new Sight { Id = 2, Kind = SightKind.Turbine, Points = { At(450, 640) } },
                new Sight { Id = 3, Kind = SightKind.Mast, Height = 120, Points = { At(650, 650) } },
                new Sight { Id = 4, Kind = SightKind.Mast, Height = 45, Points = { At(760, 660) } },
                new Sight { Id = 5, Kind = SightKind.Tower, Height = 118, TowerType = "communication", Points = { At(900, 660) } },
                new Sight { Id = 6, Kind = SightKind.Lighthouse, Height = 16, Points = { At(1050, 900) } },
                new Sight { Id = 7, Kind = SightKind.Dam, Points = { At(1100, 860), At(1180, 840) } },
                new Sight { Id = 8, Kind = SightKind.BusStop, Shelter = true, Points = { At(1000, RoadN + 5) } },
                new Sight { Id = 9, Kind = SightKind.BusStop, Points = { At(1040, RoadN) }, Direction = 1 },
                new Sight { Id = 10, Kind = SightKind.Viewpoint, Points = { At(960, RoadN + 40) } },
                new Sight { Id = 11, Kind = SightKind.Waterfall, Dir = 90, Points = { At(1506, 400) } },
            };
            var world = new FlatWorld();
            var mesh = new SightMesh(); var falls = new WaterfallMesh(); var st = new SightStats();
            SightLayer.Build(Key, sights, world, true, new List<FootprintBox>(), mesh, falls, st);
            st.Vertices = mesh.Vertices + falls.Vertices;
            var root = new GameObject("Sights");
            root.transform.position = Vector3.zero;
            Draw(root, mesh.Finish("sights"), new Material(Resources.Load<Shader>("Sights/Sights")));
            Draw(root, falls.Finish("falls"), new Material(Resources.Load<Shader>("Sights/Waterfall")));
            File.WriteAllText(Path.Combine(outDir, "stats.txt"), st + $"\nsolids on roads (independent check): {st.CountOnRoads(world)}\ntriangles: {mesh.Triangles}\n");

            var shots = new (string name, Vector3 pos, Vector3 look)[]
            {
                ("overview", new Vector3(1150, 70, 1180), new Vector3(700, 40, 650)),
                ("turbines", new Vector3(380, 30, 880), new Vector3(370, 70, 610)),
                ("masts", new Vector3(780, 20, 900), new Vector3(780, 50, 650)),
                ("lighthouse_dam", new Vector3(1100, 12, 960), new Vector3(1110, 8, 870)),
                ("busstop", new Vector3(1010, 2.0f, (float)RoadN - 9), new Vector3(1004, 1.5f, (float)RoadN + 5)),
                ("viewpoint_sign", new Vector3(948, 1.8f, (float)RoadN + 1.5f), new Vector3(962, 1.6f, (float)RoadN + 5)),
                ("waterfall", new Vector3(1600, -20, 330), new Vector3(1520, -10, 400)),
            };
            for (int pass = 0; pass < 2; pass++)
            {
                bool night = pass == 1;
                sun.intensity = night ? 0.03f : 2.0f; sun.color = night ? new Color(0.5f, 0.6f, 0.9f) : new Color(1f, 0.95f, 0.86f);
                sun.transform.rotation = Quaternion.Euler(night ? 10 : 35, 210, 0);
                var sh = new SphericalHarmonicsL2(); sh.AddAmbientLight(night ? new Color(0.03f, 0.035f, 0.05f) : new Color(0.55f, 0.6f, 0.68f));
                RenderSettings.ambientProbe = sh;
                cam.backgroundColor = night ? new Color(0.02f, 0.03f, 0.06f) : new Color(0.62f, 0.74f, 0.86f);
                Shader.SetGlobalFloat("_SceneDark", night ? 0.9f : 0f);
                foreach (var (name, pos, look) in shots)
                {
                    if (night && name != "overview" && name != "turbines" && name != "lighthouse_dam") continue;
                    cam.transform.position = pos; cam.transform.rotation = Quaternion.LookRotation(look - pos, Vector3.up);
                    Save(cam, rt, Path.Combine(outDir, $"{name}{(night ? "_night" : "")}.png"));
                }
            }
            Debug.Log("[sights] preview done: " + outDir + " " + st);
            EditorApplication.Exit(0);
        }

        static void Plane(string name, Vector3 pos, Vector3 scale, Color c, Material lit)
        {
            var p = GameObject.CreatePrimitive(PrimitiveType.Plane);
            p.name = name; p.transform.position = pos; p.transform.localScale = scale;
            p.GetComponent<Renderer>().sharedMaterial = new Material(lit) { color = c };
        }

        static void Draw(GameObject root, Mesh mesh, Material mat)
        {
            if (mesh == null) return;
            var go = new GameObject(mesh.name);
            go.transform.SetParent(root.transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = ShadowCastingMode.On;
        }

        static void Save(Camera cam, RenderTexture rt, string path)
        {
            for (int i = 0; i < 2; i++) cam.Render();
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
