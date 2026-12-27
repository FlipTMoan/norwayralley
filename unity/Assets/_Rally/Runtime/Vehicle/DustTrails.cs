using Rally.Core;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Vehicle
{
    /// <summary>
    /// The dust behind the other cars (traffic, AI opponents): one shared particle system in the powder's material, fed by hand with what
    /// <see cref="CarPowder.Look"/> says for each of them (dry gravel, the sand the winter left on the asphalt). At most <see cref="Max"/> puffs alive.
    /// </summary>
    public sealed class DustTrails
    {
        public const int Max = 240;
        /// <summary>An AI car's puffs against the player's: seen from further off, fewer and larger.</summary>
        const float RateShare = 0.35f, SizeShare = 1.3f;
        readonly GameObject go;
        readonly ParticleSystem particles;
        uint seed = 1;

        public DustTrails(Transform parent, Material material, int max)
        {
            go = new GameObject("Dust of the other cars");
            go.transform.SetParent(parent, false);
            particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = -0.01f;   // as CarPowder's dust: it rises a little and hangs
            var em = particles.emission; em.enabled = false;
            var shape = particles.shape; shape.enabled = false;
            var drag = particles.limitVelocityOverLifetime; drag.enabled = true; drag.drag = 1.8f; drag.multiplyDragByParticleSize = false;
            var size = particles.sizeOverLifetime; size.enabled = true; size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 4f));
            var col = particles.colorOverLifetime; col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.1f), new GradientAlphaKey(0.55f, 0.55f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = material;
            r.sortMode = ParticleSystemSortMode.None;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.maxParticleSize = CarPowder.MaxScreenSize;
            particles.Play();
        }

        public int Alive => particles.particleCount;
        /// <summary>The world was moved under the camera.</summary>
        public void Clear() => particles.Clear();
        public void Dispose() { if (go != null) Object.Destroy(go); }

        /// <summary>One car's puffs for this frame at its rear axle; <paramref name="due"/>: what is left of a puff, kept per car by the caller.</summary>
        public void Emit(float3 rear, float2 vel, float halfTrack, in CarPowder.PowderLook look, float dt, ref float due)
        {
            if (look.Kind != CarPowder.Kind.Dust) { due = 0f; return; }
            due += look.Rate * RateShare * 2f * dt;
            var side = math.normalizesafe(new float2(vel.y, -vel.x));
            for (int n = 0; due >= 1f && n < 4; due -= 1f, n++)
            {
                var rnd = Unity.Mathematics.Random.CreateFromIndex(seed++);
                float s = rnd.NextBool() ? halfTrack : -halfTrack;
                var colour = CarPowder.DustColour; colour.a = look.Alpha;
                particles.Emit(new ParticleSystem.EmitParams
                {
                    position = new Vector3(rear.x + side.x * s, rear.y + 0.2f, rear.z + side.y * s),
                    velocity = new Vector3(vel.x * 0.5f + rnd.NextFloat(-1f, 1f), rnd.NextFloat(0.3f, 1.2f), vel.y * 0.5f + rnd.NextFloat(-1f, 1f)),
                    startSize = look.Size * SizeShare * rnd.NextFloat(0.7f, 1.2f), startLifetime = look.Life * rnd.NextFloat(0.6f, 1f), startColor = colour, rotation = rnd.NextFloat(0f, 360f),
                }, 1);
            }
            due = math.min(due, 1f);
        }
    }
}
