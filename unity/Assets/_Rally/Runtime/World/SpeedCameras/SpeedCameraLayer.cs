using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.World
{
    /// <summary>
    /// The drawn speed cameras: one GameObject per box within <see cref="BuildRadius"/> of the car (all share one mesh,
    /// <see cref="SpeedCameraMesh"/>, in the Rally/Tunnel material the street lights use), dropped beyond
    /// <see cref="DropRadius"/>; their poles within <see cref="ColliderRadius"/> get capsules from the
    /// <see cref="PropColliderPool"/> (layer Props: solid). <see cref="Fire"/> lights a box's flash window for
    /// <see cref="StrobeSeconds"/>. The ground under a foot is read when the box is built.
    /// </summary>
    public sealed class SpeedCameraLayer : IDisposable
    {
        public const double BuildRadius = 900, DropRadius = 1300;
        public const float ColliderRadius = 35f, StrobeSeconds = 0.18f;

        sealed class Drawn { public CameraSite Site; public GameObject Go, Strobe; public int Collider; public float StrobeUntil; }

        readonly Transform parent;
        readonly PropColliderPool colliders;
        readonly Func<Utm33, float> ground;
        readonly Material material, strobeMaterial;
        readonly Mesh mesh, strobeMesh;
        readonly Dictionary<long, Drawn> sites = new Dictionary<long, Drawn>(LongKeys.Comparer);
        float nextColliderUpdate;

        public SpeedCameraLayer(Transform parent, PropColliderPool colliders, Func<Utm33, float> ground)
        {
            this.parent = parent; this.colliders = colliders; this.ground = ground;
            var shader = Resources.Load<Shader>("Tunnel/Tunnel");
            material = new Material(shader) { name = "SpeedCameras" };
            strobeMaterial = new Material(shader) { name = "SpeedCameraStrobe" };
            strobeMaterial.SetFloat("_LampGlow", 6f);
            mesh = SpeedCameraMesh.Build();
            strobeMesh = SpeedCameraMesh.Strobe();
        }

        public int Count => sites.Count;
        public int BuiltCount { get { int n = 0; foreach (var d in sites.Values) if (d.Go != null) n++; return n; } }
        /// <summary>A strobe is lit now (tests).</summary>
        public bool Strobing { get { foreach (var d in sites.Values) if (d.Strobe != null && d.Strobe.activeSelf) return true; return false; } }

        public void Add(CameraSite site)
        {
            if (site == null || !site.Drawn || sites.ContainsKey(site.Id)) return;
            sites[site.Id] = new Drawn { Site = site };
        }

        public void Remove(long id)
        {
            if (!sites.TryGetValue(id, out var d)) return;
            Drop(d);
            sites.Remove(id);
        }

        /// <summary>The box of <paramref name="id"/> fires (its strobe is built with it; a box not built yet is built now).</summary>
        public void Fire(long id)
        {
            if (!sites.TryGetValue(id, out var d)) return;
            if (d.Go == null) Build(d);
            d.StrobeUntil = Time.time + StrobeSeconds;
            d.Strobe.SetActive(true);
        }

        public void Update(Utm33 car, float3 carWorld)
        {
            foreach (var d in sites.Values)
            {
                double dist = math.length(d.Site.Foot.Minus(car));
                if (d.Go == null && dist <= BuildRadius) Build(d);
                else if (d.Go != null && dist > DropRadius) Drop(d);
                if (d.Strobe != null && d.Strobe.activeSelf && Time.time >= d.StrobeUntil) d.Strobe.SetActive(false);
            }
            if (Time.realtimeSinceStartup >= nextColliderUpdate) RefreshColliders(carWorld);
        }

        void Build(Drawn d)
        {
            var s = d.Site;
            d.Go = new GameObject("SpeedCamera " + s.Id + " " + s.Name);
            d.Go.transform.SetParent(parent, false);
            d.Go.transform.position = FloatingOrigin.ToWorld(s.Foot, ground(s.Foot));
            d.Go.transform.rotation = Quaternion.LookRotation(new Vector3((float)s.Facing.x, 0, (float)s.Facing.y), Vector3.up);
            d.Go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = d.Go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            d.Strobe = new GameObject("Strobe");
            d.Strobe.transform.SetParent(d.Go.transform, false);
            d.Strobe.AddComponent<MeshFilter>().sharedMesh = strobeMesh;
            var sr = d.Strobe.AddComponent<MeshRenderer>();
            sr.sharedMaterial = strobeMaterial;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            d.Strobe.SetActive(false);
        }

        void Drop(Drawn d)
        {
            if (d.Go != null) RallyObjects.Destroy(d.Go);
            d.Go = null; d.Strobe = null;
            if (d.Collider != 0) { colliders?.Release(d.Collider); d.Collider = 0; }
        }

        /// <summary>The poles within <see cref="ColliderRadius"/> of the car get a capsule; the others give theirs back.</summary>
        public void RefreshColliders(float3 carWorld)
        {
            nextColliderUpdate = Time.realtimeSinceStartup + 0.2f;
            if (colliders == null) return;
            foreach (var d in sites.Values)
            {
                var w = FloatingOrigin.ToWorldXZ(d.Site.Foot);
                bool near = math.distancesq(w, carWorld.xz) <= ColliderRadius * ColliderRadius;
                if (near && d.Collider == 0)
                    d.Collider = colliders.Acquire(PropShape.Capsule, new float3(w.x, ground(d.Site.Foot) - SpeedCameraMesh.Sink, w.y), quaternion.identity,
                        new float3(SpeedCameraMesh.FootRadius, SpeedCameraMesh.PoleHeight + SpeedCameraMesh.Height + SpeedCameraMesh.Sink, 0));
                else if (!near && d.Collider != 0) { colliders.Release(d.Collider); d.Collider = 0; }
            }
        }

        public void Dispose()
        {
            foreach (var d in sites.Values) Drop(d);
            sites.Clear();
            RallyObjects.Destroy(material); RallyObjects.Destroy(strobeMaterial);
            RallyObjects.Destroy(mesh); RallyObjects.Destroy(strobeMesh);
        }
    }
}
