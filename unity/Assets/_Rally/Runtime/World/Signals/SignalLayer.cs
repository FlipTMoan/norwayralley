using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The traffic signals of the loaded coarse tiles (NVDB, placed by <see cref="SignalPlacement"/>), as <see cref="LightLayer"/>
    /// does street lights: every tile keeps its plants as data; tiles within <see cref="BuildRadius"/> of the car get two meshes
    /// (<see cref="SignalMesh"/>: poles and housings, and the lamps; one tile per frame) and lose them beyond
    /// <see cref="DropRadius"/>. Every <see cref="LampInterval"/> s each built tile's lamps are set to what their heads show
    /// (<see cref="SignalCycle.HeadState"/>) and its lamp colours uploaded only when one changed. Poles within
    /// <see cref="ColliderRadius"/> get capsules from the <see cref="PropColliderPool"/>. <see cref="Invalidate"/> rebuilds the
    /// meshes over ground graded again. <see cref="PlantsNear"/> feeds the red-light rule (<see cref="RedLightWatch"/>).
    /// </summary>
    public sealed class SignalLayer : IDisposable
    {
        public const double BuildRadius = 800, DropRadius = 1200;
        public const float ColliderRadius = 35f, LampInterval = 0.1f;

        sealed class TileSignals
        {
            public TileKey Key;
            public List<TrafficPlant> Plants;
            public GameObject Go;
            public Mesh Body, Lamps;
            public readonly List<LampRef> LampRefs = new List<LampRef>();
            public Color[] Colours;
            public bool[] Lit;
            public readonly List<int> Handles = new List<int>();
        }

        readonly Transform parent;
        readonly PropColliderPool colliders;
        readonly Func<Utm33, float> ground;
        readonly Material material;
        readonly bool ownsMaterial;
        readonly Dictionary<TileKey, TileSignals> tiles = new Dictionary<TileKey, TileSignals>();
        float nextColliderUpdate, nextLamps;

        /// <summary>The clock the signals run on (s); the game's Time.timeAsDouble unless a test sets it.</summary>
        public Func<double> Clock = () => Time.timeAsDouble;

        public SignalLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float> ground, Material material = null)
        {
            this.parent = parent; this.colliders = colliders; this.ground = ground;
            ownsMaterial = material == null;
            this.material = material != null ? material : new Material(Resources.Load<Shader>("Tunnel/Tunnel")) { name = "Signals" };
        }

        public int TileCount => tiles.Count;
        public int BuiltTiles { get { int n = 0; foreach (var t in tiles.Values) if (t.Go != null) n++; return n; } }
        public int PlantCount { get { int n = 0; foreach (var t in tiles.Values) n += t.Plants.Count; return n; } }

        /// <summary>A coarse tile's plants (replacing any earlier set for it).</summary>
        public void SetTile(TileKey key, List<TrafficPlant> plants)
        {
            RemoveTile(key);
            tiles[key] = new TileSignals { Key = key, Plants = plants ?? new List<TrafficPlant>() };
        }

        public void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            Drop(t);
            ReleaseColliders(t);
            tiles.Remove(key);
        }

        /// <summary>The plants whose centre is within <paramref name="radius"/> m of <paramref name="p"/> (E, N).</summary>
        public void PlantsNear(double2 p, double radius, List<TrafficPlant> output)
        {
            var u = new Utm33(p.x, p.y);
            foreach (var t in tiles.Values)
            {
                if (t.Key.RectDistance(u) > radius) continue;
                foreach (var plant in t.Plants) if (math.distancesq(plant.Centre, p) <= radius * radius) output.Add(plant);
            }
        }

        /// <summary>Every plant of the loaded tiles (the preview tool, tests).</summary>
        public IEnumerable<TrafficPlant> AllPlants { get { foreach (var t in tiles.Values) foreach (var p in t.Plants) yield return p; } }

        /// <summary>The ground under the tiles reaching into <paramref name="bounds"/> changed (roads graded again): rebuild their meshes.</summary>
        public void Invalidate(Bounds25833 bounds)
        {
            foreach (var t in tiles.Values)
            {
                var b = t.Key.Bounds;
                if (t.Go != null && b.MinE < bounds.MaxE && b.MaxE > bounds.MinE && b.MinN < bounds.MaxN && b.MaxN > bounds.MinN) Drop(t);
            }
        }

        void Drop(TileSignals t)
        {
            if (t.Go != null) RallyObjects.Destroy(t.Go);
            if (t.Body != null) RallyObjects.Destroy(t.Body);
            if (t.Lamps != null) RallyObjects.Destroy(t.Lamps);
            t.Go = null; t.Body = null; t.Lamps = null; t.LampRefs.Clear(); t.Colours = null; t.Lit = null;
        }

        void ReleaseColliders(TileSignals t)
        {
            foreach (var h in t.Handles) colliders?.Release(h);
            t.Handles.Clear();
        }

        /// <summary>Once per frame: drop far tiles, build one near tile, set the lamps (every 0.1 s), move the colliders (every 0.2 s).</summary>
        public void Update(Utm33 car, float3 carWorld)
        {
            TileSignals next = null; double nearest = double.PositiveInfinity;
            foreach (var t in tiles.Values)
            {
                double d = t.Key.RectDistance(car);
                if (d > DropRadius) { if (t.Go != null) Drop(t); continue; }
                if (d <= BuildRadius && t.Go == null && d < nearest) { nearest = d; next = t; }
            }
            if (next != null) Build(next);
            if (Time.realtimeSinceStartup >= nextLamps) { nextLamps = Time.realtimeSinceStartup + LampInterval; UpdateLamps(); }
            if (Time.realtimeSinceStartup >= nextColliderUpdate) RefreshColliders(carWorld);
        }

        /// <summary>Builds every tile in range now and sets its lamps (tests, the preview tool).</summary>
        public void BuildAll(Utm33 car)
        {
            foreach (var t in tiles.Values) if (t.Go == null && t.Key.RectDistance(car) <= BuildRadius) Build(t);
            UpdateLamps();
        }

        void Build(TileSignals t)
        {
            var (body, lamps) = SignalMesh.Build(t.Plants, t.Key.Origin, ground, t.LampRefs);
            t.Go = new GameObject("Signals " + t.Key + (body == null ? " (empty)" : ""));
            t.Go.transform.SetParent(parent, false);
            if (body == null) return;
            t.Body = body; t.Lamps = lamps;
            t.Go.transform.position = FloatingOrigin.ToWorld(t.Key.Origin, 0);
            t.Go.AddComponent<MeshFilter>().sharedMesh = body;
            var r = t.Go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            var glass = new GameObject("Lamps");
            glass.transform.SetParent(t.Go.transform, false);
            glass.AddComponent<MeshFilter>().sharedMesh = lamps;
            var gr = glass.AddComponent<MeshRenderer>();
            gr.sharedMaterial = material;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            t.Colours = lamps.colors;
            t.Lit = new bool[t.LampRefs.Count];
            for (int i = 0; i < t.Lit.Length; i++) t.Lit[i] = false;
            int poles = 0; foreach (var p in t.Plants) poles += p.Poles.Count;
            RallyLog.Info($"signals: {t.Key} built {t.Plants.Count} plants, {poles} poles, {t.LampRefs.Count} lamps, {body.vertexCount + lamps.vertexCount} vertices");
            SetLamps(t, Clock(), true);
        }

        void UpdateLamps()
        {
            double now = Clock();
            foreach (var t in tiles.Values) if (t.Go != null && t.Lamps != null) SetLamps(t, now, false);
        }

        /// <summary>Each lamp to what its head shows at <paramref name="now"/>; the colours go to the mesh only when one changed.</summary>
        void SetLamps(TileSignals t, double now, bool force)
        {
            bool changed = force;
            for (int i = 0; i < t.LampRefs.Count; i++)
            {
                var r = t.LampRefs[i];
                bool lit = SignalMesh.Lit(r, SignalCycle.HeadState(r.Plant, r.Head, now));
                if (lit == t.Lit[i] && !force) continue;
                t.Lit[i] = lit;
                var c = SignalMesh.Colour(r.Colour, lit);
                for (int k = 0; k < r.Count; k++) t.Colours[r.Start + k] = c;
                changed = true;
            }
            if (changed) t.Lamps.colors = t.Colours;
        }

        /// <summary>How many lamps of the built tiles are lit now (tests).</summary>
        public int LitLamps { get { int n = 0; foreach (var t in tiles.Values) if (t.Lit != null) foreach (var l in t.Lit) if (l) n++; return n; } }

        readonly List<(float d2, TileSignals tile, float3 w)> near = new List<(float, TileSignals, float3)>();

        /// <summary>The poles within <see cref="ColliderRadius"/> of <paramref name="carWorld"/> get the pooled capsules now, nearest first.</summary>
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
                foreach (var plant in t.Plants)
                    foreach (var p in plant.Poles)
                    {
                        var w = FloatingOrigin.ToWorldXZ(p.Position);
                        float d2 = math.distancesq(w, carWorld.xz);
                        if (d2 <= ColliderRadius * ColliderRadius) near.Add((d2, t, new float3(w.x, p.Arm > 0 ? SignalMesh.OverheadHeight : SignalMesh.PoleHeight, w.y)));
                    }
            }
            near.Sort((a, b) => a.d2.CompareTo(b.d2));
            foreach (var (d2, t, w0) in near)
            {
                var w = w0;
                float height = w.y;
                w.y = ground(FloatingOrigin.ToUtm(w.xz)) - SignMesh.PostSink;
                int h = colliders.Acquire(PropShape.Capsule, w, quaternion.identity, new float3(SignalMesh.PoleRadius * 1.6f, height + SignMesh.PostSink, 0));
                if (h == 0) break;
                t.Handles.Add(h);
            }
        }

        public void Dispose()
        {
            foreach (var t in tiles.Values) { Drop(t); ReleaseColliders(t); }
            tiles.Clear();
            if (ownsMaterial) RallyObjects.Destroy(material);
        }
    }
}
