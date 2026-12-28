using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The street lights of the loaded coarse tiles (NVDB, placed by <see cref="LightPlacement"/>), as <see cref="SignLayer"/>
    /// does signs: every tile keeps its posts as data; tiles within <see cref="BuildRadius"/> of the car get one mesh
    /// (<see cref="LightMesh"/>, one tile per frame) and lose it beyond <see cref="DropRadius"/>. Masts within
    /// <see cref="ColliderRadius"/> get capsules from the <see cref="PropColliderPool"/> (layer Props: solid, damage), nearest
    /// first; <see cref="RefreshColliders"/> moves them at once when the car is placed, so it never spawns inside a mast.
    /// <see cref="Invalidate"/> rebuilds the meshes of tiles whose roads were graded again (the foot follows the new ground).
    /// At night (<see cref="LampSwitch"/>, from SceneState.Current, the state Rally.Presentation.SkyAndTime applied) the LED
    /// heads glow warm white and every built tile draws its light pools (<see cref="LightMesh.BuildPools"/>, Rally/LightPool:
    /// one more draw per tile, none by day); the masts switch on one by one over 20 s (shader global _StreetLampGlow). The pools
    /// are only built once it gets dark, nearest built tile first, a few masts a frame (<see cref="PoolsUpdate"/>: each mast
    /// samples the ground 25 times, ~0.3 ms in the browser; a town tile has up to ~900 masts).
    /// </summary>
    public sealed class LightLayer : IDisposable
    {
        public const double BuildRadius = 1000, DropRadius = 1500;
        public const float ColliderRadius = 35f;

        sealed class TileLights
        {
            public TileKey Key;
            public List<LightPost> Posts;
            public GameObject Go;
            public Mesh Mesh;
            public GameObject Pools;
            public Mesh PoolMesh;
            /// <summary>Pools being built (a few masts per frame): the next post and the vertices so far.</summary>
            public int PoolNext;
            public ChunkList<Vector3> PV, PUV; public ChunkList<int> PT;
            /// <summary>The masts being built (a few per frame, a town tile's mesh was 20–40 ms in one frame): the next post and the mesh so far.</summary>
            public int MastNext;
            public LightMesh.Builder MB;
            public double BuildMs;
            public readonly List<int> Handles = new List<int>();
        }

        readonly Transform parent;
        readonly PropColliderPool colliders;
        readonly Func<Utm33, float> ground;
        readonly Material material, poolMaterial;
        readonly Dictionary<TileKey, TileLights> tiles = new Dictionary<TileKey, TileLights>();
        float nextColliderUpdate;
        float glow, lastSunDeg = float.NaN;
        bool poolsShown, dark;
        /// <summary>Pool masts built per frame at least (more while the frame's WorkBudget lasts).</summary>
        public const int PoolMastsPerFrame = 6;
        static readonly int GlowId = Shader.PropertyToID("_StreetLampGlow"), StreetLampId = Shader.PropertyToID("_StreetLamp");

        /// <summary>The street lights' global glow 0 (day) … 1 (every mast on).</summary>
        public float Glow => glow;

        public LightLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float> ground, Material material = null)
        {
            this.parent = parent; this.colliders = colliders; this.ground = ground;
            // Its own copy of the Rally/Tunnel material: _StreetLamp switches the heads by night; the tunnels' lamps stay lit.
            this.material = material != null ? new Material(material) : new Material(Resources.Load<Shader>("Tunnel/Tunnel"));
            this.material.name = "Lights";
            this.material.SetFloat(StreetLampId, 1f);
            poolMaterial = new Material(Resources.Load<Shader>("Lights/LightPool")) { name = "Light pools" };
        }

        public int TileCount => tiles.Count;
        public int BuiltTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.Go != null) n++; return n; } }
        public int PostCount { get { int n = 0; foreach (var t in tiles.Values) n += t.Posts.Count; return n; } }

        /// <summary>The feet (E, N) of the masts inside <paramref name="b"/> (the verge plants keep clear of them).</summary>
        public void PostsIn(Bounds25833 b, List<double2> output)
        {
            foreach (var t in tiles.Values)
            {
                var tb = t.Key.Bounds;
                if (tb.MinE > b.MaxE || tb.MaxE < b.MinE || tb.MinN > b.MaxN || tb.MaxN < b.MinN) continue;
                foreach (var p in t.Posts) if (b.Contains(p.Position)) output.Add(new double2(p.Position.E, p.Position.N));
            }
        }

        /// <summary>A coarse tile's posts (replacing any earlier set for it).</summary>
        public void SetTile(TileKey key, List<LightPost> posts)
        {
            RemoveTile(key);
            tiles[key] = new TileLights { Key = key, Posts = posts ?? new List<LightPost>() };
        }

        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            Drop(t);
            ReleaseColliders(t);
            tiles.Remove(key);
        }

        /// <summary>The ground under the tiles reaching into <paramref name="bounds"/> changed (roads graded again): rebuild their meshes.</summary>
        public void Invalidate(Bounds25833 bounds)
        {
            foreach (var t in tiles.Values)
            {
                var b = t.Key.Bounds;
                if ((t.Go != null || t.MB != null) && b.MinE < bounds.MaxE && b.MaxE > bounds.MinE && b.MinN < bounds.MaxN && b.MaxN > bounds.MinN) Drop(t);
            }
        }

        void Drop(TileLights t)
        {
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            if (t.Mesh != null) RallyObjects.Destroy(t.Mesh);
            if (t.PoolMesh != null) RallyObjects.Destroy(t.PoolMesh);
            t.Go = null; t.Mesh = null; t.Pools = null; t.PoolMesh = null;
            t.PoolNext = 0; t.PV = null; t.PUV = null; t.PT = null;
            t.MastNext = 0; t.MB = null; t.BuildMs = 0;
        }

        void ReleaseColliders(TileLights t)
        {
            foreach (var h in t.Handles) colliders?.Release(h);
            t.Handles.Clear();
        }

        /// <summary>Once per frame: the night glow, drop far tiles, build one near tile, move the colliders (every 0.2 s).</summary>
        public void Update(Utm33 car, float3 carWorld)
        {
            UpdateGlow(SceneState.Current, Time.unscaledDeltaTime);
            UpdateWetLamps();
            TileLights next = null; double nearest = double.PositiveInfinity;
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if (d > DropRadius) { if (t.Go != null) Drop(t); continue; }
                if (d <= BuildRadius && t.Go == null && d < nearest) { nearest = d; next = t; }
            }
            if (next != null) Build(next, false);
            else PoolsUpdate(car, false);
            if (Time.realtimeSinceStartup >= nextColliderUpdate) RefreshColliders(carWorld);
        }

        /// <summary>Lamps a wet road mirrors (Rally/Road LampShine): the nearest to a point this far ahead of the camera, within this radius of it (m).</summary>
        public const int WetLamps = 8;
        const float WetAhead = 55f, WetRadius = 95f;
        static readonly int WetLampsId = Shader.PropertyToID("_WetLamps"), WetLampCountId = Shader.PropertyToID("_WetLampCount");
        readonly Vector4[] wetLamps = new Vector4[WetLamps];
        readonly List<(double d, LightPost post)> wetNear = new List<(double, LightPost)>();
        float nextWetLamps;

        /// <summary>Five times a second at night: the lit lamps ahead for the wet road, fading out with distance so none pops.</summary>
        void UpdateWetLamps()
        {
            if (Time.unscaledTime < nextWetLamps) return;
            nextWetLamps = Time.unscaledTime + 0.2f;
            var cam = glow > 0f ? Camera.main : null;
            if (cam == null) { Shader.SetGlobalFloat(WetLampCountId, 0f); return; }
            float2 fwd = math.normalizesafe(((float3)cam.transform.forward).xz);
            var at = FloatingOrigin.ToUtm(((float3)cam.transform.position).xz + fwd * WetAhead);
            wetNear.Clear();
            foreach (var t in tiles.Values)
            {
                if (t.Go == null || t.Key.RectDistance(at) > WetRadius) continue;
                foreach (var p in t.Posts)
                {
                    double d = math.distance(new double2(p.Position.E, p.Position.N), new double2(at.E, at.N));
                    if (d < WetRadius) wetNear.Add((d, p));
                }
            }
            wetNear.Sort((a, b) => a.d.CompareTo(b.d));
            int n = math.min(wetNear.Count, WetLamps);
            double reach = wetNear.Count > WetLamps ? wetNear[WetLamps].d : WetRadius;
            for (int i = 0; i < n; i++)
            {
                var (d, p) = wetNear[i];
                var head = new double2(p.Position.E, p.Position.N) + math.normalizesafe(new double2(p.ToRoad.x, p.ToRoad.y)) * (p.Arm + LightMesh.HeadLength / 2);
                var w = FloatingOrigin.ToWorldXZ(new Utm33(head.x, head.y));
                wetLamps[i] = new Vector4(w.x, ground(p.Position) + p.Height, w.y, LampSwitch.Mast(glow, LampSwitch.MastAt(p.Position.E, p.Position.N)) * math.saturate((float)(reach - d) / 15f));
            }
            Shader.SetGlobalVectorArray(WetLampsId, wetLamps);
            Shader.SetGlobalFloat(WetLampCountId, n);
        }

        /// <summary>
        /// The photocells (<see cref="LampSwitch"/>) for the scene's light <paramref name="s"/>: the glow runs towards on or off,
        /// at once when the sun jumped (TIME menu, a new stage); the pools draw only while any mast is on.
        /// </summary>
        public void UpdateGlow(in SceneState s, float dt)
        {
            float sun = (float)s.Sun.Apparent;
            bool jump = !(math.abs(sun - lastSunDeg) <= LampSwitch.JumpDeg);   // also the first frame (NaN)
            lastSunDeg = sun;
            dark = LampSwitch.Dark(s);
            glow = LampSwitch.Step(glow, dark, dt, jump);
            Shader.SetGlobalFloat(GlowId, glow);
            bool show = glow > 0f;
            if (show == poolsShown) return;
            poolsShown = show;
            foreach (var t in tiles.Values) if (t.Pools != null) t.Pools.SetActive(show);
        }

        /// <summary>Builds every tile in range now (tests, the preview tool).</summary>
        public void BuildAll(Utm33 car)
        {
            foreach (var t in tiles.Values) if (t.Go == null && t.Key.RectDistance(car) <= BuildRadius) Build(t, true);
            foreach (var t in tiles.Values) if (t.Go != null) while (t.Pools == null && t.PoolNext < t.Posts.Count) PoolsUpdate(car, true);
        }

        /// <summary>
        /// While it is dark (or the lamps are still on): continues the light pools of the nearest built tile without them, at least
        /// <see cref="PoolMastsPerFrame"/> masts and more while the frame's <see cref="WorkBudget"/> lasts (<paramref name="all"/>: the whole tile).
        /// </summary>
        void PoolsUpdate(Utm33 car, bool all)
        {
            if (!all && !dark && glow <= 0f) return;
            TileLights t = null; double nearest = double.PositiveInfinity;
            foreach (var x in tiles.Values)
            {
                if (x.Go == null || x.Pools != null || x.PoolNext >= x.Posts.Count) continue;
                double d = x.Key.RectDistance(car);
                if (d < nearest) { nearest = d; t = x; }
            }
            if (t == null) return;
            if (t.PV == null) { t.PV = new ChunkList<Vector3>(); t.PUV = new ChunkList<Vector3>(); t.PT = new ChunkList<int>(); }
            for (int n = 0; t.PoolNext < t.Posts.Count && (all || n < PoolMastsPerFrame || WorkBudget.Left); n++)
                LightMesh.AddPool(t.Posts[t.PoolNext++], t.Key.Origin, ground, t.PV, t.PUV, t.PT);
            if (t.PoolNext < t.Posts.Count) return;
            t.PoolMesh = LightMesh.PoolMesh(t.PV, t.PUV, t.PT);
            t.PV = null; t.PUV = null; t.PT = null;
            if (t.PoolMesh == null) return;
            t.Pools = new GameObject("Light pools");
            t.Pools.transform.SetParent(t.Go.transform, false);
            t.Pools.AddComponent<MeshFilter>().sharedMesh = t.PoolMesh;
            var pr = t.Pools.AddComponent<MeshRenderer>();
            pr.sharedMaterial = poolMaterial;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            pr.receiveShadows = false;
            t.Pools.SetActive(poolsShown);
            RallyLog.Info($"lights: {t.Key} light pools for {t.Posts.Count} masts, {t.PoolMesh.vertexCount} vertices");
        }

        /// <summary>
        /// Continues the masts of <paramref name="t"/>: at least <see cref="PoolMastsPerFrame"/> and more while the frame's
        /// <see cref="WorkBudget"/> lasts (<paramref name="all"/>: the whole tile), then its object (the tile counts as built from then on).
        /// </summary>
        void Build(TileLights t, bool all)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            t.MB ??= new LightMesh.Builder();
            for (int n = 0; t.MastNext < t.Posts.Count && (all || n < PoolMastsPerFrame || WorkBudget.Left); n++)
                LightMesh.AddMast(t.MB, t.Posts[t.MastNext++], t.Key.Origin, ground);
            t.BuildMs += watch.Elapsed.TotalMilliseconds;
            if (t.MastNext < t.Posts.Count) return;
            var mesh = LightMesh.Finish(t.MB);
            t.MB = null; t.MastNext = 0;
            double ms = t.BuildMs; t.BuildMs = 0;
            t.Go = new GameObject("Lights " + t.Key + (mesh == null ? " (empty)" : ""));
            t.Go.transform.SetParent(parent, false);
            if (mesh == null) return;
            t.Mesh = mesh;
            t.Go.transform.position = FloatingOrigin.ToWorld(t.Key.Origin, 0);
            t.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = t.Go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            int filled = 0; foreach (var p in t.Posts) if (p.Filled) filled++;
            RallyLog.Info($"lights: {t.Key} built {t.Posts.Count} masts ({filled} along lit stretches without points), {mesh.vertexCount} vertices, {ms:0.0} ms");
        }

        readonly List<(float d2, TileLights tile, float3 w, float height)> near = new List<(float, TileLights, float3, float)>();
        bool warnedFull;

        /// <summary>
        /// The masts within <see cref="ColliderRadius"/> of <paramref name="carWorld"/> get the pooled capsules now, nearest first
        /// (built or not: the foot is the ground at the post). Called by the car's placement through TileWorld.RefreshColliders.
        /// </summary>
        public void RefreshColliders(float3 carWorld)
        {
            nextColliderUpdate = Time.realtimeSinceStartup + 0.2f;
            if (colliders == null) return;
            near.Clear();
            var car = FloatingOrigin.ToUtm(carWorld.xz);
            foreach (var t in tiles.Values)
            {
                ReleaseColliders(t);
                if (t.Key.RectDistance(car) > ColliderRadius) continue;
                foreach (var p in t.Posts)
                {
                    var w = FloatingOrigin.ToWorldXZ(p.Position);
                    float d2 = math.distancesq(w, carWorld.xz);
                    if (d2 <= ColliderRadius * ColliderRadius) near.Add((d2, t, new float3(w.x, 0, w.y), p.Height));
                }
            }
            near.Sort((a, b) => a.d2.CompareTo(b.d2));
            for (int i = 0; i < near.Count; i++)
            {
                var (d2, t, w, height) = near[i];
                w.y = ground(FloatingOrigin.ToUtm(w.xz)) - SignMesh.PostSink;
                int h = colliders.Acquire(PropShape.Capsule, w, quaternion.identity, new float3(LightMesh.FootRadius, height + SignMesh.PostSink, 0));
                if (h == 0)
                {
                    if (!warnedFull) { warnedFull = true; RallyLog.Warn($"lights: collider pool full, {near.Count - i} masts beyond {math.sqrt(d2):0} m have no collision (nearest first)"); }
                    break;
                }
                t.Handles.Add(h);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) { Drop(t); ReleaseColliders(t); }
            tiles.Clear();
            RallyObjects.Destroy(material);
            RallyObjects.Destroy(poolMaterial);
        }
    }
}
