using System.Collections.Generic;
using Rally.Core;
using Rally.Roads;
using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>
    /// How a passing train is heard (owner 2026-12-26: "Make sure trains ... make sound when engine is off"): the rules, as <see cref="PassBy"/> has them for cars. A train is a line: its nearest
    /// point sounds, and close to a long one the loudness falls slower with distance than from a point. Steel wheels are about 9 dB louder at twice the speed; a diesel engine is heard
    /// standing too. A closed level crossing's bell rings until the barriers are down.
    /// </summary>
    public static class TrainPass
    {
        /// <summary>Nothing is heard from here on (m); full loudness inside <see cref="Close"/>; the bell's reach.</summary>
        public const float Reach = 1800f, Close = 9f, BellReach = 160f;
        /// <summary>The noise's speed (m/s): pitch 1.</summary>
        public const float At = 22f;
        const float Sound = 340f;

        /// <summary>The loudness 0..1 at <paramref name="distance"/> m from its nearest point, <paramref name="speed"/> m/s, <paramref name="length"/> m long.</summary>
        public static float Level(float distance, float speed, float length, bool diesel)
        {
            float v = math.saturate((speed - 0.5f) / 3f) * math.min(1.9f, math.pow(math.max(speed, 0f) / At, 1.35f)); if (diesel) v = math.max(0.75f * v, 0.28f + 0.3f * math.saturate(speed / 8f));
            float line = math.max(Close, length / math.PI), d = math.max(Close, distance), fall = math.sqrt(Close / math.min(d, line)) * (d > line ? line / d : 1f);
            return math.saturate(0.62f * v * fall) * (1f - math.smoothstep(0.55f * Reach, Reach, distance));
        }

        public static float Bright(float distance) => 1f - math.smoothstep(25f, 420f, distance);

        public static float Pitch(float speed, float closing) => math.lerp(0.78f, 1.22f, math.saturate(speed / 55f)) * Sound / (Sound - math.clamp(closing, -62f, 62f));

        public static float Bell(float distance) => distance >= BellReach ? 0f : 0.22f * 8f / math.max(8f, distance) * (1f - math.smoothstep(0.5f * BellReach, BellReach, distance));

        /// <summary>The trains and the ringing crossings heard at <paramref name="ear"/> (world), appended to <paramref name="into"/>.</summary>
        public static void Gather(TrainView view, LevelCrossings crossings, float3 ear, float2 ownVel, List<OutsideVoice> into)
        {
            for (int t = 0; t < view.Now.Count; t++)
            {
                float best = float.MaxValue; float3 at = default; float2 way = default;
                foreach (var b in view.Boxes)
                {
                    if (b.Train != t) continue;
                    float along = math.clamp(math.dot((ear - b.Middle).xz, b.Forward), -b.HalfLength, b.HalfLength); var p = b.Middle + new float3(b.Forward.x * along, 1f, b.Forward.y * along); float d = math.distance(p, ear);
                    if (d < best) { best = d; at = p; way = b.Forward; }
                }
                if (best >= Reach) continue;
                var n = view.Now[t]; bool diesel = !n.Run.Consist.Electric; float v = n.Pose.V, level = Level(best, v, n.Run.Consist.Length, diesel); if (level < 0.002f) continue;
                into.Add(new OutsideVoice { Id = (ulong)(uint)n.Run.GetHashCode(), Kind = diesel ? OutsideKind.Diesel : OutsideKind.Train, At = at, Level = level, Bright = Bright(best), Pitch = Pitch(v, math.dot(way * v - ownVel, math.normalizesafe((ear - at).xz))) });
            }
            if (crossings == null) return;
            foreach (var c in crossings.All)
            {
                if (!c.Flash || c.Closed > 0.999f || c.Kind < 3) continue;
                var w = FloatingOrigin.ToWorld(new Utm33(c.At.x, c.At.y), ear.y); float d = math.distance(w, ear), level = Bell(d);
                if (level > 0f) into.Add(new OutsideVoice { Id = (ulong)c.Site, Kind = OutsideKind.Bell, At = w, Level = level, Bright = 1f, Pitch = 1f });
            }
        }
    }
}
