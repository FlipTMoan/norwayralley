using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Draws the nature sites round the camera (<see cref="NatureSites"/>): the named waterfalls, one mesh and one draw each, built when the
    /// camera is within <see cref="FallRange"/> and again when the ground under them changed (tiles arrive, coarse then fine). The water, ice,
    /// mist, spray and sound of each follow <see cref="FallFlow"/> for the scene's date and weather. The cliffs (<see cref="NatureSites.Rocks"/>) are built once, within
    /// <see cref="RockRange"/>.
    /// </summary>
    public sealed class NatureLayer : IDisposable
    {
        public const float FallRange = 8000f, RockRange = 9000f, LookoutRange = 2500f, ColliderRange = 30f, Drop = 500f, RebuildEvery = 1.5f;

        sealed class Fall
        {
            public FallSpec Spec;
            /// <summary>Its bed is a drawn cliff (NatureGround), which keeps the true heights at any distance.</summary>
            public bool OnCliff;
            public GameObject Go;
            public Mesh Mesh;
            public Material Mat;
            public float Signature = float.NaN, NextCheck, Flow, Ice, Detail;
            public int Vertices, Triangles;
            public double2 Origin;
            public readonly List<float4> Landings = new List<float4>();
        }

        sealed class Look
        {
            public LookoutSpec Spec;
            public GameObject Go;
            public Mesh Mesh;
            public double2 At;
            public Utm33 Origin;
            public float Signature = float.NaN, NextCheck;
            public int Vertices, Triangles;
            public readonly List<SightSolid> Solids = new List<SightSolid>();
            public readonly List<int> Handles = new List<int>();
        }

        sealed class Rock
        {
            public RockSpec Spec;
            public NatureGround Ground, Drawn;
            public float[] Errors;
            public double ErrorsMs;
            public GameObject Go;
            public Mesh Cliff, Shape;
            public int Vertices, Triangles;
        }

        readonly Transform parent;
        readonly TileWorld world;
        readonly Shader fallShader;
        readonly Material cliff, near;
        readonly List<Rock> rocks = new List<Rock>();
        readonly CliffMesh rockMesh = new CliffMesh();
        readonly Material sight;
        GameObject straits; Mesh straitMesh; Material straitMat;
        /// <summary>The scene's UTC time: Saltstraumen's current (<see cref="Tide"/>).</summary>
        public DateTime Utc;
        readonly List<Look> looks = new List<Look>();
        readonly LookoutBuild lookBuild = new LookoutBuild();
        float nextColliders;
        /// <summary>The pool's boxes are shared with the roads' fences: the nearest this many.</summary>
        const int MaxSolids = 20;
        readonly List<(float d, Look l, SightSolid s, float3 at)> nearSolids = new List<(float, Look, SightSolid, float3)>();
        readonly List<Fall> falls = new List<Fall>();
        readonly FallMesh mesh = new FallMesh();
        static readonly int FlowId = Shader.PropertyToID("_FallFlow");

        /// <summary>The lookouts' solids of the last survey: pieces placed and those on a road (must be 0), for the review shots and tests.</summary>
        public (int placed, int onRoad) SurveyLookouts()
        {
            int placed = 0, on = 0;
            foreach (var l in looks)
                foreach (var s in l.Solids)
                {
                    placed++;
                    if (!SightRules.ClearOfRoads(world.Roads, new Utm33(l.Origin.E + s.Pos.x, l.Origin.N + s.Pos.z), 0f)) on++;
                }
            return (placed, on);
        }

        /// <summary>1, or less on phones and when QUALITY drops the vegetation: fewer rows and less mist (built again when it changes).</summary>
        public float Detail = 1f;
        /// <summary>Debug: every fall's water and ice (0 … 1), whatever the date (&amp;fall=WATER,ICE).</summary>
        public float2? Fixed;
        /// <summary>The spray at the car, 0 … 1 (rain on the road and the windscreen), and how loud the nearest fall is at the camera, 0 … 1.</summary>
        public float Spray { get; private set; }
        public float Loud { get; private set; }

        public NatureLayer(Transform parent, TileWorld world)
        {
            this.parent = parent; this.world = world;
            fallShader = Resources.Load<Shader>("Nature/Fall");
            if (fallShader != null && !fallShader.isSupported) fallShader = null;
            foreach (var f in NatureSites.Falls)
            {
                var c = f.Centre;
                falls.Add(new Fall { Spec = f, OnCliff = NatureGround.All.Exists(g => c.x > g.E0 && c.y > g.N0 && c.x < g.E0 + g.Span && c.y < g.N0 + g.Span) });
            }
            var s = Resources.Load<Shader>("Nature/Cliff");
            if (s != null && s.isSupported)
            {
                cliff = new Material(s) { name = "Cliffs" };
                near = new Material(s) { name = "Cliff shapes" };
                near.SetFloat("_Pull", 0.012f); near.SetFloat("_ShadowLift", 0.5f);
            }
            var sightShader = Resources.Load<Shader>("Sights/Sights");
            if (sightShader != null && sightShader.isSupported) sight = new Material(sightShader) { name = "Lookouts" };
            foreach (var l in NatureSites.Lookouts) { var a = l.At; looks.Add(new Look { Spec = l, At = new double2(a.E, a.N), Origin = new Utm33(math.floor(a.E / 64) * 64, math.floor(a.N / 64) * 64) }); }
            foreach (var k in NatureSites.Rocks) { var g = k.Ground; if (g != null) rocks.Add(new Rock { Spec = k, Ground = g }); }
        }

        /// <summary>Falls and cliffs drawn, their vertices and triangles (log, tests).</summary>
        public (int count, int vertices, int triangles) Totals()
        {
            int n = 0, v = 0, t = 0;
            foreach (var f in falls) if (f.Go != null) { n++; v += f.Vertices; t += f.Triangles; }
            foreach (var k in rocks) if (k.Go != null) { n++; v += k.Vertices; t += k.Triangles; }
            foreach (var l in looks) if (l.Go != null) { n++; v += l.Vertices; t += l.Triangles; }
            return (n, v, t);
        }

        static double Ms(long since) => (System.Diagnostics.Stopwatch.GetTimestamp() - since) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        /// <summary>The drawn ground at a point; NaN where no tile with heights is in (the table's own heights then).</summary>
        float Ground(double2 p)
        {
            var u = new Utm33(p.x, p.y);
            if (!(world.Tiles.TryGetValue(TileKey.At(TileKind.Coarse, u), out var t) && t.HasHeights)) return float.NaN;
            return world.CarvedHeightAt(u);
        }

        /// <summary>A road on the ground (not a bridge over the water) at a point: the water does not run over it.</summary>
        bool OnRoad(double2 p)
            => world.Roads != null && world.Roads.Nearest(new Utm33(p.x, p.y), 20, RoadLayer.Ground, out var h) && h.Distance < h.Half + RoadConstants.ShoulderOf(h.Half) + 0.5
               && !(world.Roads.BridgeSegmentCount > 0 && world.Roads.Nearest(new Utm33(p.x, p.y), 20, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half));

        /// <summary>Every frame: at most one mesh built (within the streaming budget), the water of the day, the spray at the car and the sound at the camera.</summary>
        public void Update(Utm33 camera, Utm33 car, DateTime localDate, in WeatherState weather)
        {
            var c = new double2(camera.E, camera.N);
            var at = new double2(car.E, car.N);
            Spray = 0f; Loud = 0f;
            Fall build = null; double buildD = double.MaxValue;
            foreach (var f in falls)
            {
                double d = math.distance(f.Spec.Centre, c);
                if (d > FallRange + Drop) { if (f.Go != null) Release(f); continue; }
                if (d > FallRange && f.Go == null) continue;
                f.Flow = FallFlow.Now(localDate, weather.PrecipMmH, f.Spec.FromDay, f.Spec.ToDay);
                f.Ice = FallFlow.Ice(localDate, weather.TempC, f.Spec.Strands[0].HeightAt(0));
                if (Fixed is float2 x) { f.Flow = x.x; f.Ice = x.y; }
                if (f.Mat != null) f.Mat.SetVector(FlowId, new Vector4(f.Flow, f.Ice, f.OnCliff ? 0 : 1, Detail < 0.8f ? 1 : 0));
                if (Time.realtimeSinceStartup >= f.NextCheck && d < buildD) { build = f; buildD = d; }
                if (f.Go == null) continue;
                Near(f, at, c, d);
            }
            if (build != null && fallShader != null && WorkBudget.Left) Check(build);
            UpdateLookouts(c, at);
            UpdateMaelstrom(c);
            if (cliff == null) return;
            foreach (var k in rocks)
            {
                double d = math.distance(k.Ground.Centre, c);
                if (k.Go != null && d > RockRange + Drop) Release(k);
                else if (k.Go == null && d < RockRange && WorkBudget.Left)
                {
                    // Two steps, a frame each: the network's errors, then the mesh.
                    if (k.Errors == null)
                    {
                        k.Drawn = Detail < 0.6f ? k.Ground.Halved() : k.Ground;
                        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                        k.Errors = CliffMesh.Errors(k.Drawn.H, k.Drawn.N);
                        k.ErrorsMs = Ms(t0);
                    }
                    else Build(k);
                    break;
                }
            }
        }

        // ---- Saltstraumen --------------------------------------------------------------------------------------------------------

        void UpdateMaelstrom(double2 camera)
        {
            double d = math.distance(Maelstrom.Centre, camera);
            if (d > Maelstrom.Range + (straits != null ? Drop : 0) || fallShader == null)
            {
                if (straits != null) ReleaseMaelstrom();
                return;
            }
            float now = Tide.Current(Utc), strength = math.smoothstep(0.12f, 0.85f, math.abs(now));
            if (straits == null)
            {
                if (float.IsNaN(Ground(Maelstrom.Centre)) || !WorkBudget.Left) return;
                straitMesh = Maelstrom.Build(p => !(Ground(p) > 0.4f));
                straitMat = new Material(fallShader) { name = "Saltstraumen", renderQueue = 3010 };   // after the sea (Transparent, no depth)
                straits = new GameObject("Saltstraumen");
                straits.transform.SetParent(parent, false);
                straits.transform.position = FloatingOrigin.ToWorld(new Utm33(Maelstrom.Centre.x, Maelstrom.Centre.y), 0);
                straits.AddComponent<MeshFilter>().sharedMesh = straitMesh;
                var r = straits.AddComponent<MeshRenderer>();
                r.sharedMaterial = straitMat; r.shadowCastingMode = ShadowCastingMode.Off;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                RallyLog.Info(FormattableString.Invariant($"nature: Saltstraumen: {straitMesh.vertexCount} vertices, current {now:0.00}"));
            }
            straitMat.SetVector(FlowId, new Vector4(strength, 0, now < 0 ? -1 : 1, 0));
            float g = 160f / (160f + (float)d);
            if (d < 1500) Loud = math.max(Loud, g * g * strength * 0.8f);
        }

        void ReleaseMaelstrom()
        {
            if (straitMesh != null) RallyObjects.Destroy(straitMesh);
            if (straitMat != null) RallyObjects.Destroy(straitMat);
            if (straits != null) RallyObjects.Destroy(straits);
            straitMesh = null; straitMat = null; straits = null;
        }

        // ---- lookouts ------------------------------------------------------------------------------------------------------------

        void UpdateLookouts(double2 camera, double2 car)
        {
            if (sight == null) return;
            bool built = false;
            foreach (var l in looks)
            {
                double d = math.distance(l.At, camera);
                if (d > LookoutRange + Drop) { if (l.Go != null) Release(l); continue; }
                if (d > LookoutRange || built || Time.realtimeSinceStartup < l.NextCheck || !WorkBudget.Left) continue;
                l.NextCheck = Time.realtimeSinceStartup + RebuildEvery;
                built = Check(l);
            }
            if (Time.realtimeSinceStartup < nextColliders || world.PropColliders == null) return;
            nextColliders = Time.realtimeSinceStartup + 0.25f;
            nearSolids.Clear();
            foreach (var l in looks)
            {
                foreach (int h in l.Handles) world.PropColliders.Release(h);
                l.Handles.Clear();
                if (l.Go == null || math.distance(l.At, car) > 400) continue;
                var o = (float3)FloatingOrigin.ToWorld(l.Origin, 0);
                var p = FloatingOrigin.ToWorldXZ(new Utm33(car.x, car.y));
                foreach (var s in l.Solids)
                {
                    var w = o + s.Pos;
                    float d = math.distance(w.xz, p);
                    if (d <= ColliderRange) nearSolids.Add((d, l, s, w));
                }
            }
            nearSolids.Sort((x, y) => x.d.CompareTo(y.d));
            for (int i = 0; i < math.min(MaxSolids, nearSolids.Count); i++)
            {
                var (_, l, s, w) = nearSolids[i];
                int h = world.PropColliders.Acquire(s.Shape, w, quaternion.RotateY(s.Yaw), s.Size);
                if (h == 0) return;
                l.Handles.Add(h);
            }
        }

        /// <summary>Builds a lookout when the ground or the roads under it changed; false: nothing to do.</summary>
        bool Check(Look l)
        {
            float sum = world.Roads != null ? world.Roads.Version : 0;
            foreach (var w in l.Spec.Walks) for (int i = 0; i < w.Count; i++) { var p = w.At(i); float g = Ground(new double2(p.E, p.N)); if (float.IsNaN(g)) return false; sum += g; }
            if (float.IsNaN(Ground(l.At))) return false;
            sum += Ground(l.At);
            if (l.Go != null && math.abs(sum - l.Signature) < 0.2f) return false;
            l.Signature = sum;
            lookBuild.Clear();
            lookBuild.Origin = l.Origin; lookBuild.Roads = world.Roads; lookBuild.Ground = u => world.CarvedHeightAt(u);
            lookBuild.Add(l.Spec);
            if (l.Mesh != null) RallyObjects.Destroy(l.Mesh);
            l.Vertices = lookBuild.Mesh.Vertices; l.Triangles = lookBuild.Mesh.Triangles;
            l.Solids.Clear(); l.Solids.AddRange(lookBuild.Solids);
            l.Mesh = lookBuild.Mesh.Finish("Lookout " + l.Spec.Name);
            if (l.Go == null)
            {
                l.Go = new GameObject("Lookout " + l.Spec.Name);
                l.Go.transform.SetParent(parent, false);
                l.Go.AddComponent<MeshFilter>();
                var r = l.Go.AddComponent<MeshRenderer>();
                r.sharedMaterial = sight; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            l.Go.GetComponent<MeshFilter>().sharedMesh = l.Mesh;
            l.Go.transform.position = FloatingOrigin.ToWorld(l.Origin, 0);
            RallyLog.Info(FormattableString.Invariant($"nature: {l.Spec.Name}: lookout {l.Vertices} vertices, {l.Triangles} triangles, {l.Solids.Count} solids, {lookBuild.LeftOut} pieces left out for a road"));
            return true;
        }

        void Release(Look l)
        {
            foreach (int h in l.Handles) world.PropColliders?.Release(h);
            l.Handles.Clear(); l.Solids.Clear();
            if (l.Mesh != null) RallyObjects.Destroy(l.Mesh);
            if (l.Go != null) RallyObjects.Destroy(l.Go);
            l.Mesh = null; l.Go = null; l.Signature = float.NaN;
        }

        void Build(Rock k)
        {
            long t0 = FrameProbe.Start(), t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            var o = k.Ground.Centre;
            k.Go = new GameObject("Cliffs " + k.Spec.Name);
            k.Go.transform.SetParent(parent, false);
            k.Go.transform.position = FloatingOrigin.ToWorld(new Utm33(o.x, o.y), 0);
            rockMesh.Clear();
            rockMesh.Ground(k.Drawn, o, k.Spec.Error / math.clamp(Detail, 0.4f, 1f), k.Errors);
            k.Errors = null; k.Drawn = null;
            k.Vertices = rockMesh.Vertices; k.Triangles = rockMesh.Triangles;
            k.Cliff = rockMesh.Finish("Cliffs " + k.Spec.Name);
            Part("cliffs", k.Cliff, cliff, ShadowCastingMode.Off);
            if (k.Spec.Shapes != null)
            {
                rockMesh.Clear();
                k.Spec.Shapes(rockMesh, k.Ground);
                k.Vertices += rockMesh.Vertices; k.Triangles += rockMesh.Triangles;
                k.Shape = rockMesh.Finish("Rock " + k.Spec.Name);
                Part("shapes", k.Shape, near, ShadowCastingMode.On);
            }
            rockMesh.Clear();
            FrameProbe.Stop(".nature.rock", t0);
            RallyLog.Info(FormattableString.Invariant($"nature: {k.Spec.Name}: cliffs {k.Vertices} vertices, {k.Triangles} triangles, {k.ErrorsMs:0.0} + {Ms(t1):0.0} ms"));

            void Part(string name, Mesh m, Material mat, ShadowCastingMode shadows)
            {
                if (m == null) return;
                var go = new GameObject(name);
                go.transform.SetParent(k.Go.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = mat; r.shadowCastingMode = shadows; r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        static void Release(Rock k)
        {
            if (k.Cliff != null) RallyObjects.Destroy(k.Cliff);
            if (k.Shape != null) RallyObjects.Destroy(k.Shape);
            if (k.Go != null) RallyObjects.Destroy(k.Go);
            k.Cliff = k.Shape = null; k.Go = null;
        }

        /// <summary>The spray a landing throws at the car, and its sound at the camera.</summary>
        void Near(Fall f, double2 car, double2 camera, double d)
        {
            float wet = 0f, alive = f.Flow * (1f - f.Ice);
            if (f.Spec.SprayM > 0f)
                foreach (var l in f.Landings)
                {
                    float dist = (float)math.distance(car, f.Origin + new double2(l.x, l.z));
                    wet = math.max(wet, math.saturate(1.35f - dist / (f.Spec.SprayM * (0.45f + 0.55f * f.Flow))) * math.saturate(l.w / 7f));
                }
            Spray = math.max(Spray, wet * math.smoothstep(0.15f, 0.8f, alive));
            if (d > 2500) return;
            double near = d;
            foreach (var l in f.Landings) near = math.min(near, math.distance(camera, f.Origin + new double2(l.x, l.z)));
            float reach = 30f + 0.35f * f.Spec.Drop;
            float g = reach / (reach + (float)near);
            Loud = math.max(Loud, g * g * (0.25f + 0.75f * math.sqrt(math.max(alive, 0f))) * math.saturate(alive * 8f));
        }

        void Check(Fall f)
        {
            f.NextCheck = Time.realtimeSinceStartup + RebuildEvery;
            float sum = 0f; int n = 0;
            foreach (var s in f.Spec.Strands)
                for (int i = 0; i < s.Count; i++) { var p = s.At(i); float g = Ground(p); if (!float.IsNaN(g)) { sum += g; n++; } if (OnRoad(p)) sum += 1000f; }
            sum += n;
            if (f.Go != null && math.abs(sum - f.Signature) < 1f && f.Detail == Detail) return;
            long t0 = FrameProbe.Start(), t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            f.Signature = sum; f.Detail = Detail;
            f.Origin = math.floor(f.Spec.Centre / 256) * 256;
            mesh.Clear();
            mesh.Add(f.Spec, Ground, OnRoad, f.Origin, Detail);
            if (f.Mesh != null) RallyObjects.Destroy(f.Mesh);
            f.Vertices = mesh.Vertices; f.Triangles = mesh.Triangles;
            f.Landings.Clear(); f.Landings.AddRange(mesh.Landings);
            f.Mesh = mesh.Finish("Fall " + f.Spec.Name);
            if (f.Go == null)
            {
                f.Go = new GameObject("Fall " + f.Spec.Name);
                f.Go.transform.SetParent(parent, false);
                f.Go.AddComponent<MeshFilter>();
                f.Mat = new Material(fallShader) { name = "Fall " + f.Spec.Name };
                f.Mat.SetVector(FlowId, new Vector4(f.Flow, f.Ice, f.OnCliff ? 0 : 1, Detail < 0.8f ? 1 : 0));
                var r = f.Go.AddComponent<MeshRenderer>();
                r.sharedMaterial = f.Mat; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            f.Go.GetComponent<MeshFilter>().sharedMesh = f.Mesh;
            f.Go.transform.position = FloatingOrigin.ToWorld(new Utm33(f.Origin.x, f.Origin.y), 0);
            FrameProbe.Stop(".nature.fall", t0);
            RallyLog.Info(FormattableString.Invariant($"nature: {f.Spec.Name}: {f.Vertices} vertices, {f.Triangles} triangles, {f.Landings.Count} landings, flow {f.Flow:0.00}, ice {f.Ice:0.00}, {Ms(t1):0.0} ms"));
        }

        void Release(Fall f)
        {
            if (f.Mesh != null) RallyObjects.Destroy(f.Mesh);
            if (f.Mat != null) RallyObjects.Destroy(f.Mat);
            if (f.Go != null) RallyObjects.Destroy(f.Go);
            f.Mesh = null; f.Mat = null; f.Go = null; f.Signature = float.NaN; f.Landings.Clear();
        }

        public void Dispose()
        {
            foreach (var f in falls) Release(f);
            foreach (var k in rocks) Release(k);
            foreach (var l in looks) Release(l);
            ReleaseMaelstrom();
            if (sight != null) RallyObjects.Destroy(sight);
            if (cliff != null) RallyObjects.Destroy(cliff);
            if (near != null) RallyObjects.Destroy(near);
        }
    }
}
