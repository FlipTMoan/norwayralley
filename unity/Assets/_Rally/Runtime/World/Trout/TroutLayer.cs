using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.World
{
    /// <summary>
    /// Trout rising and leaping on the lakes near the camera (TroutRules, TroutMesh). Scenery only. The rings are drawn by the water shader
    /// (globals <c>_TroutRings</c>, <c>_TroutRingCount</c>: the 4 strongest, nothing at all without one), a leaping fish and its drops with
    /// the boats' material (instanced, at most a few). Cells within <see cref="Reach"/> m are asked once per slot of the scene's clock; only
    /// the few that have a rise look up the lake.
    /// </summary>
    public sealed class TroutLayer : IDisposable, IAnimalNames
    {
        /// <summary>Rises are looked for this far from the camera; at low QUALITY (the water's reflection off) <see cref="LowReach"/>, without drops.</summary>
        public const float Reach = 150f, LowReach = 90f;
        const int MaxRings = 4;

        /// <summary>A lake with open water at a point, and its surface: not the sea, a river or ice, and deep enough.</summary>
        readonly Func<Utm33, (bool lake, float surface)> lake;
        readonly Material material;
        readonly Mesh[] fish = new Mesh[3];
        Mesh drop;
        struct Active { public TroutRise R; public float Y; }
        readonly List<Active> active = new List<Active>();
        readonly Vector4[] rings = new Vector4[MaxRings];
        readonly List<Matrix4x4>[] poses = { new List<Matrix4x4>(4), new List<Matrix4x4>(4), new List<Matrix4x4>(4) };
        readonly List<Matrix4x4> drops = new List<Matrix4x4>(64);
        double checkedTo = double.NaN, rateUntil = double.NaN, drawnAt;
        float rate = 1f;
        static readonly int RingsId = Shader.PropertyToID("_TroutRings"), CountId = Shader.PropertyToID("_TroutRingCount");

        /// <summary>How many rises a minute in view at full activity: drawn at random for every minute (owner 2026-12-23: "random from 1 to 5 a
        /// minute"). By each player's own game; in a room the player with the lower rate sees a part of the same fish (the chance is a threshold).</summary>
        public static float PerMinute() => UnityEngine.Random.Range(1f, 5f);

        /// <summary>Rises and leaps so far, for the debug window.</summary>
        public int Rises, Leaps;
        public int FishDrawn { get; private set; }
        public int RingsDrawn { get; private set; }

        public TroutLayer(Func<Utm33, (bool lake, float surface)> openLake)
        {
            lake = openLake;
            var m = Resources.Load<Material>("Boats/Boats");   // lit vertex colour, instancing on in the asset (InstancingMaterialTests)
            material = m != null ? new Material(m) { name = "Trout" } : null;
        }

        /// <summary>Plans the next moments' rises around the camera (<paramref name="activity"/> 0..1: TroutRules.Activity).</summary>
        public void Update(Utm33 eye, double t, float activity, bool low)
        {
            const double ahead = 0.4;
            if (double.IsNaN(checkedTo) || Math.Abs(t - checkedTo) > 5) { checkedTo = t; rateUntil = t; active.Clear(); }   // the first time, or the clock was moved
            if (t >= rateUntil) { rate = PerMinute(); rateUntil = t + 60; }
            if (t + ahead * 0.5 > checkedTo)
            {
                double to = t + ahead;
                if (activity > 0.005f) Plan(eye, checkedTo, to, activity * rate, low ? LowReach : Reach);
                checkedTo = to;
            }
            for (int i = active.Count - 1; i >= 0; i--) if (t - active[i].R.T > 7) active.RemoveAt(i);
        }

        void Plan(Utm33 eye, double from, double to, float activity, float reach)
        {
            long x0 = (long)Math.Floor((eye.E - reach) / TroutRules.CellM), x1 = (long)Math.Floor((eye.E + reach) / TroutRules.CellM);
            long y0 = (long)Math.Floor((eye.N - reach) / TroutRules.CellM), y1 = (long)Math.Floor((eye.N + reach) / TroutRules.CellM);
            long s0 = (long)Math.Floor(from / TroutRules.SlotS), s1 = (long)Math.Floor(to / TroutRules.SlotS);
            for (long s = s0; s <= s1; s++)
                for (long y = y0; y <= y1; y++)
                    for (long x = x0; x <= x1; x++)
                    {
                        if (!TroutRules.Rise(x, y, s, activity, out var r) || r.T < from || r.T >= to) continue;
                        double dx = r.At.E - eye.E, dy = r.At.N - eye.N;
                        if (dx * dx + dy * dy > reach * reach) continue;
                        Add(r);
                    }
        }

        /// <summary>A rise, if there is an open lake there (review shots add their own).</summary>
        public bool Add(in TroutRise r)
        {
            var (wet, y) = lake(r.At);
            if (!wet || active.Count >= 12) return false;
            active.Add(new Active { R = r, Y = y });
            if (r.Leap) Leaps++; else Rises++;
            return true;
        }

        public void Draw(float3 eye, double now, bool low, Camera camera = null)
        {
            int n = 0;
            drawnAt = now;
            foreach (var l in poses) l.Clear();
            drops.Clear();
            foreach (var a in active)
            {
                float t = (float)(now - a.R.T);
                var p = FloatingOrigin.ToWorld(a.R.At, a.Y);
                float air = a.R.Leap ? TroutRules.AirTime(a.R) : 0f;
                float size = math.lerp(0.55f, 1f, math.saturate((a.R.Length - 0.2f) / 0.25f));
                AddRing(ref n, p.xz, t, a.R.Leap ? size * 0.6f : size);
                if (!a.R.Leap) { AddRing(ref n, p.xz, t - 0.45f, size * 0.5f); continue; }
                math.sincos(a.R.Heading, out float s, out float c);
                var land = p + new float3(s, 0, c) * (1.3f * air);
                AddRing(ref n, land.xz, t - air, 1.2f * size);
                if (TroutRules.Pose(a.R, t, out var at, out var rot, out float bend))
                    poses[bend < -0.33f ? 0 : bend > 0.33f ? 2 : 1].Add(Matrix4x4.TRS(p + at, rot, Vector3.one * a.R.Length));
                if (low) continue;
                Splash(p, t, 6, 1.5f, a.R.Heading);
                Splash(land, t - air, 14, 2.1f, a.R.Heading + 2f);
            }
            for (int i = n; i < MaxRings; i++) rings[i] = Vector4.zero;
            if (n > 0 || RingsDrawn > 0) Shader.SetGlobalVectorArray(RingsId, rings);
            if (n != RingsDrawn) Shader.SetGlobalFloat(CountId, n);
            RingsDrawn = n;
            FishDrawn = poses[0].Count + poses[1].Count + poses[2].Count;
            if (material == null || (FishDrawn == 0 && drops.Count == 0)) return;
            var rp = new RenderParams(material)
            {
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, camera = camera, worldBounds = new Bounds(eye, Vector3.one * 600f),
                lightProbeUsage = LightProbeUsage.Off, reflectionProbeUsage = ReflectionProbeUsage.Off,
            };
            for (int i = 0; i < 3; i++)
            {
                if (poses[i].Count == 0) continue;
                if (fish[i] == null) fish[i] = TroutMesh.Build(i - 1);
                Graphics.RenderMeshInstanced(rp, fish[i], 0, poses[i]);
            }
            if (drops.Count == 0) return;
            if (drop == null) drop = TroutMesh.Drop();
            Graphics.RenderMeshInstanced(rp, drop, 0, drops);
        }

        /// <summary>A click on a leaping fish or its rings (Core/AnimalPick).</summary>
        public void Offer(AnimalPick pick)
        {
            foreach (var a in active)
            {
                if (!(At(a) is float3 at) || !pick.Near(at, 0.8f, out float score)) continue;
                pick.Take(score, "ørret", "brown trout", at, () => At(a));
            }
        }

        /// <summary>Where a rise is now: the fish in the air, then its rings; null before it and once they are gone.</summary>
        float3? At(Active a)
        {
            float t = (float)(drawnAt - a.R.T);
            if (t < 0f || t > 5.5f) return null;
            var p = FloatingOrigin.ToWorld(a.R.At, a.Y);
            if (TroutRules.Pose(a.R, t, out var at, out _, out _)) return p + at;
            if (!a.R.Leap) return p;
            math.sincos(a.R.Heading, out float s, out float c);
            return p + new float3(s, 0, c) * (1.3f * TroutRules.AirTime(a.R));
        }

        void AddRing(ref int n, float2 at, float t, float size)
        {
            if (!TroutRules.Ring(t, size, out float radius, out float strength) || strength < 0.02f) return;
            var v = new Vector4(at.x, at.y, radius, strength);
            if (n < MaxRings) { rings[n++] = v; return; }
            int weakest = 0;
            for (int i = 1; i < MaxRings; i++) if (rings[i].w < rings[weakest].w) weakest = i;
            if (rings[weakest].w < strength) rings[weakest] = v;
        }

        /// <summary>Drops thrown up in a crown <paramref name="t"/> s ago, each on its own arc.</summary>
        void Splash(float3 at, float t, int count, float speed, float seed)
        {
            if (t < 0f || t > 0.7f || drops.Count > 48) return;
            for (int i = 0; i < count; i++)
            {
                float a = seed + i * 2.399f, q = math.frac(math.sin(seed * 12.9f + i * 78.2f) * 437.5f);
                float up = speed * (0.55f + 0.45f * q), v = 0.35f + 0.55f * math.frac(q * 7.3f);
                float y = up * t - 0.5f * TroutRules.Gravity * t * t;
                if (y < 0f) continue;
                drops.Add(Matrix4x4.TRS(at + new float3(math.sin(a) * v * t, y, math.cos(a) * v * t), Quaternion.identity, Vector3.one * (0.007f + 0.011f * q)));
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < 3; i++) if (fish[i] != null) { RallyObjects.Destroy(fish[i]); fish[i] = null; }
            if (drop != null) { RallyObjects.Destroy(drop); drop = null; }
            if (material != null) RallyObjects.Destroy(material);
            Shader.SetGlobalFloat(CountId, 0f);
        }
    }
}
