using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Actors
{
    /// <summary>
    /// The blood of a struck animal (owner 2026-12-11: "it should splat blood and die on the ground"), brief and not
    /// excessive, no gore: a burst of dark red droplets and a little mist at the impact (one world-space ParticleSystem on an
    /// instance of the exhaust's Rally/Smoke material), a ragged splat on the ground where it was struck and a pool that
    /// spreads under the body once it lies still. Stains are Rally/RoadMark vertex-colour discs that follow the ground,
    /// darken as they soak in over the first minute and fade out between <see cref="FadeFrom"/> and <see cref="FadeTo"/>;
    /// at most <see cref="MaxStains"/> (the oldest goes). Lives under TileWorld.Root, so stains move with it at a
    /// FloatingOrigin rebase; droplets in flight are cleared then.
    /// </summary>
    public sealed class AnimalBlood : MonoBehaviour
    {
        public const int MaxStains = 12;
        public const float FadeFrom = 120f, FadeTo = 360f;   // s after the stain was made
        public const float PoolGrowTime = 30f;               // s for the pool under a body to spread to its full size
        const int Rim = 20;                                  // vertices round each ring
        static readonly float[] RingAt = { 0.45f, 0.8f, 1f };
        static readonly float[] RingAlpha = { 0.85f, 0.6f, 0f };
        const float CentreAlpha = 0.9f;
        static readonly Color Droplet = new Color(0.30f, 0.015f, 0.02f, 0.95f), Mist = new Color(0.36f, 0.04f, 0.04f, 0.3f);
        static readonly Color32 Fresh = new Color32(92, 8, 10, 255), Soaked = new Color32(52, 5, 7, 255);
        static readonly int BrightId = Shader.PropertyToID("_Bright"), SunWeightId = Shader.PropertyToID("_SunWeight"), LitId = Shader.PropertyToID("_Lit");

        sealed class Stain
        {
            public GameObject Go;
            public Mesh Mesh;
            public float2 Centre;          // world xz (shifted at a rebase)
            public float Born, Size, Grow;  // Grow: s to spread from a third of its size (0: born full size)
            public float[] Radius;          // per rim angle, × Size
            public Vector3[] V;
            public Color32[] C;
            public bool Done;
        }

        ParticleSystem burst;
        Material burstMat, stainMat;
        Func<float2, float> ground;
        RallyRandom rng = new RallyRandom(0xB100DUL);
        readonly List<Stain> stains = new List<Stain>();
        readonly List<CrossingActor> waitingForRest = new List<CrossingActor>();
        float nextTick;

        public int StainCount => stains.Count;

        /// <summary>The blood layer under <paramref name="root"/>; <paramref name="particleMaterial"/> is a Rally/Smoke material (the car's exhaust).</summary>
        public static AnimalBlood Create(Transform root, Material particleMaterial, Func<float2, float> groundHeight)
        {
            var go = new GameObject("Blood");
            go.transform.SetParent(root, false);
            var b = go.AddComponent<AnimalBlood>();
            b.ground = groundHeight;
            var shader = Resources.Load<Shader>("Marks/RoadMark");
            if (shader != null) { b.stainMat = new Material(shader) { name = "BloodStain" }; b.stainMat.SetFloat(LitId, 1f); }
            if (particleMaterial != null)
            {
                b.burstMat = new Material(particleMaterial) { name = "Blood" };
                b.burstMat.SetFloat(BrightId, 0.8f);
                b.burstMat.SetFloat(SunWeightId, 0.5f);
            }
            b.burst = BuildBurst(go.transform, b.burstMat);
            FloatingOrigin.Rebased += b.OnRebased;
            return b;
        }

        static ParticleSystem BuildBurst(Transform parent, Material mat)
        {
            var go = new GameObject("Splat");
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<ParticleSystem>();
            p.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = p.main;
            main.loop = false; main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.maxParticles = 160;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, math.PI * 2f);
            var emission = p.emission; emission.enabled = false;
            var shape = p.shape; shape.enabled = false;
            var col = p.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = mat != null;
            return p;
        }

        /// <summary>
        /// A struck animal: the burst at its impact (about chest height, thrown along the car's travel), the splat on the
        /// ground there, and a pool under the body once it lies still. <paramref name="strength"/> 0..1 from the speed.
        /// </summary>
        public void Struck(CrossingActor a, float2 carDir, float strength)
        {
            strength = math.saturate(strength);
            float chest = AnimalRig.For(a.Spec.Kind).BodyPivot.y * 0.85f;
            float2 hit = a.HitPoint;
            Splat(new float3(hit.x, GroundAt(hit) + chest, hit.y), carDir, strength);
            AddStain(hit + carDir * 0.6f, 0.55f + 0.4f * strength, carDir, 1.6f, 0f);
            if (!waitingForRest.Contains(a)) waitingForRest.Add(a);
        }

        /// <summary>The droplet burst and a little mist.</summary>
        public void Splat(float3 at, float2 dir, float strength)
        {
            if (burst == null || burstMat == null) return;
            var d3 = new float3(dir.x, 0f, dir.y);
            int drops = (int)(16 + 28 * strength);
            for (int i = 0; i < drops; i++)
            {
                var v = d3 * rng.Range(1.5f, 2.5f + 4f * strength) + new float3(rng.Range(-1.4f, 1.4f), rng.Range(0.6f, 2.6f), rng.Range(-1.4f, 1.4f));
                burst.Emit(new ParticleSystem.EmitParams
                {
                    position = at + new float3(rng.Range(-0.25f, 0.25f), rng.Range(-0.2f, 0.2f), rng.Range(-0.25f, 0.25f)),
                    velocity = v, startSize = rng.Range(0.05f, 0.13f), startLifetime = rng.Range(0.45f, 0.75f), startColor = Droplet,
                }, 1);
            }
            for (int i = 0; i < 4; i++)
                burst.Emit(new ParticleSystem.EmitParams
                {
                    position = at + d3 * 0.3f, velocity = d3 * rng.Range(1f, 2.5f) + new float3(0f, rng.Range(0.3f, 1f), 0f),
                    startSize = rng.Range(0.45f, 0.8f), startLifetime = rng.Range(0.3f, 0.45f), startColor = Mist,
                }, 1);
        }

        void Update()
        {
            for (int i = waitingForRest.Count - 1; i >= 0; i--)
            {
                var a = waitingForRest[i];
                if (!a.Resting) continue;
                waitingForRest.RemoveAt(i);
                RallyLog.Info(FormattableString.Invariant($"actors: the dead {a.Spec.Kind.ToString().ToLowerInvariant()} lies at {a.Pos.x:0.0},{a.Pos.y:0.0}, {math.distance(a.Pos, a.HitPoint):0.0} m from the impact, on its {(a.FallSide > 0 ? "left" : "right")} side"));
                AddStain(a.Pos, math.clamp(math.sqrt(a.Spec.Mass / 500f), 0.45f, 1f), new float2(math.sin(a.Heading), math.cos(a.Heading)), 1.3f, PoolGrowTime);
            }
            if (Time.time < nextTick) return;
            nextTick = Time.time + 0.5f;
            for (int i = stains.Count - 1; i >= 0; i--)
            {
                var s = stains[i];
                Rebuild(s);
                if (s.Done) { Drop(s); stains.RemoveAt(i); }
            }
        }

        float GroundAt(float2 p) => ground != null ? ground(p) : 0f;

        /// <summary>A stain of <paramref name="size"/> m, stretched <paramref name="stretch"/>× along <paramref name="dir"/>, with a ragged rim.</summary>
        void AddStain(float2 centre, float size, float2 dir, float stretch, float grow)
        {
            if (stainMat == null) return;
            if (stains.Count >= MaxStains) { Drop(stains[0]); stains.RemoveAt(0); }
            var s = new Stain { Centre = centre, Born = Time.time, Size = size, Grow = grow, Radius = new float[Rim] };
            float p1 = rng.Range(0f, 6.3f), p2 = rng.Range(0f, 6.3f), along = math.atan2(dir.x, dir.y);
            for (int k = 0; k < Rim; k++)
            {
                float a = k * 2f * math.PI / Rim;
                float r = 1f + 0.16f * math.sin(3f * a + p1) + 0.09f * math.sin(5f * a + p2);
                if (rng.NextFloat() < 0.2f) r *= rng.Range(1.15f, 1.45f);                  // a splash reaching out
                float c = math.cos(a - along);                                              // stretched along the throw
                s.Radius[k] = r * math.lerp(1f, stretch, c * c) * (c > 0f ? 1f : 0.85f);
            }
            int n = 1 + RingAt.Length * Rim;
            s.V = new Vector3[n]; s.C = new Color32[n];
            var normals = new Vector3[n]; var uv = new Vector2[n];
            for (int i = 0; i < n; i++) normals[i] = Vector3.up;
            var tris = new List<int>();
            for (int k = 0; k < Rim; k++)
            {
                int k1 = (k + 1) % Rim;
                tris.Add(0); tris.Add(1 + k1); tris.Add(1 + k);
                for (int ring = 0; ring + 1 < RingAt.Length; ring++)
                {
                    int a0 = 1 + ring * Rim + k, a1 = 1 + ring * Rim + k1, b0 = a0 + Rim, b1 = a1 + Rim;
                    tris.Add(a0); tris.Add(a1); tris.Add(b1);
                    tris.Add(a0); tris.Add(b1); tris.Add(b0);
                }
            }
            s.Mesh = new Mesh { name = "BloodStain" };
            s.Mesh.MarkDynamic();
            s.Go = new GameObject("Stain");
            s.Go.transform.SetParent(transform, false);
            s.Go.transform.position = new Vector3(centre.x, 0f, centre.y);
            Rebuild(s);
            s.Mesh.normals = normals; s.Mesh.uv = uv;
            s.Mesh.SetTriangles(tris, 0);
            s.Go.AddComponent<MeshFilter>().sharedMesh = s.Mesh;
            var mr = s.Go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = stainMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            stains.Add(s);
        }

        /// <summary>The stain's vertices on the ground at its current spread, and its colours (soaking in, fading).</summary>
        void Rebuild(Stain s)
        {
            float age = Time.time - s.Born;
            float spread = s.Grow > 0f ? math.lerp(0.35f, 1f, math.saturate(age / s.Grow)) : 1f;
            float fade = 1f - math.saturate((age - FadeFrom) / (FadeTo - FadeFrom));
            s.Done = fade <= 0f;
            var tint = Color32.Lerp(Fresh, Soaked, math.saturate(age / 60f));
            float y0 = GroundAt(s.Centre);
            s.V[0] = new Vector3(0f, y0 + 0.03f, 0f);
            s.C[0] = Tint(tint, CentreAlpha * fade);
            for (int ring = 0; ring < RingAt.Length; ring++)
                for (int k = 0; k < Rim; k++)
                {
                    float a = k * 2f * math.PI / Rim, r = s.Size * spread * RingAt[ring] * s.Radius[k];
                    var o = new float2(math.sin(a) * r, math.cos(a) * r);
                    int i = 1 + ring * Rim + k;
                    s.V[i] = new Vector3(o.x, GroundAt(s.Centre + o) + 0.03f, o.y);
                    s.C[i] = Tint(tint, RingAlpha[ring] * fade);
                }
            s.Mesh.vertices = s.V;
            s.Mesh.colors32 = s.C;
            s.Mesh.RecalculateBounds();
        }

        static Color32 Tint(Color32 c, float alpha) => new Color32(c.r, c.g, c.b, (byte)math.round(255f * math.saturate(alpha)));

        void Drop(Stain s)
        {
            if (s.Go != null) Destroy(s.Go);
            if (s.Mesh != null) Destroy(s.Mesh);
        }

        /// <summary>A restart: no blood left anywhere.</summary>
        public void Clear()
        {
            foreach (var s in stains) Drop(s);
            stains.Clear();
            waitingForRest.Clear();
            if (burst != null) burst.Clear();
        }

        void OnRebased(double2 delta)
        {
            var d = (float2)delta;
            foreach (var s in stains) s.Centre -= d;   // their GameObjects move with TileWorld.Root
            if (burst != null) burst.Clear();
        }

        void OnDestroy()
        {
            FloatingOrigin.Rebased -= OnRebased;
            foreach (var s in stains) if (s.Mesh != null) Destroy(s.Mesh);
            stains.Clear();
            if (burstMat != null) Destroy(burstMat);
            if (stainMat != null) Destroy(stainMat);
        }
    }
}
