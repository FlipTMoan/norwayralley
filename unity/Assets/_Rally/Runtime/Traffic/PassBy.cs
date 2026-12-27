using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>
    /// The hum of cars that pass (owner 2026-12-26: "The humm from passing cars should be heard when engine is off"): tyres on the road, louder and brighter with speed, low and dull far off,
    /// the tone falling as the car goes by. The rules, without Unity: how loud, how bright, which pitch.
    /// </summary>
    public static class PassBy
    {
        /// <summary>Nothing is heard from here on (m); full loudness inside <see cref="Close"/>.</summary>
        public const float Reach = 260f, Close = 6f;
        /// <summary>The recording's speed (m/s): pitch 1, level 1.</summary>
        public const float At = 22f;
        const float Sound = 340f;

        /// <summary>How well one hears out of the car (0..1): all with the engine off, a little over an idling engine, nothing over the car's own noise or through a tunnel's.</summary>
        public static float Ear(bool engineOff, float ownSpeed) => engineOff ? 1f - math.smoothstep(4f, 14f, ownSpeed) : 0.3f * (1f - math.smoothstep(1f, 6f, ownSpeed));

        /// <summary>The loudness 0..1 of a car <paramref name="distance"/> m away at <paramref name="speed"/> m/s; a van or a lorry (<paramref name="mass"/>, kg) is louder. A standing car is not heard.</summary>
        public static float Level(float distance, float speed, float mass)
        {
            float v = math.saturate((speed - 1.5f) / 4f) * math.min(1.4f, math.pow(math.max(speed, 0f) / At, 1.4f));   // tyre noise: about 9 dB a doubling of the speed
            float d = Close / math.max(Close, distance) * (1f - math.smoothstep(0.6f * Reach, Reach, distance));
            return math.saturate(0.7f * v * d * math.min(1.5f, math.pow(math.max(mass, 800f) / 1500f, 0.35f)));
        }

        /// <summary>The share of the bright sound: all close by, none far off (the air and the ground take the high tones).</summary>
        public static float Bright(float distance) => 1f - math.smoothstep(15f, 140f, distance);

        /// <summary>The pitch from the car's speed and the Doppler shift of its speed toward the ear (<paramref name="closing"/> m/s, + nearing).</summary>
        public static float Pitch(float speed, float closing) => math.lerp(0.75f, 1.15f, math.saturate(speed / 36f)) * Sound / (Sound - math.clamp(closing, -60f, 60f));

        /// <summary>The cars heard at <paramref name="ear"/> (world), appended to <paramref name="into"/>.</summary>
        public static void Gather(TrafficSim sim, float3 ear, float2 ownVel, List<OutsideVoice> into)
        {
            if (sim == null) return;
            for (int i = 0; i < sim.Cars.Length; i++)
            {
                ref var c = ref sim.Cars[i];
                if (!c.Alive || c.V < 1.5f) continue;
                sim.Pose(i, out var p, out var t, out float y);
                var w = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y + 0.6f);
                float d = math.distance(w, ear);
                if (d > Reach) continue;
                float closing = math.dot((float2)t * c.V - ownVel, math.normalizesafe((ear - w).xz));
                into.Add(new OutsideVoice { Id = c.Seed, Kind = OutsideKind.Tyres, At = w, Level = Level(d, c.V, VehicleSheet.All[c.Type].Mass), Bright = Bright(d), Pitch = Pitch(c.V, closing) });
            }
        }
    }
}
