using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>
    /// The Intelligent Driver Model (Treiber, Hennecke and Helbing 2000), deterministic (plan_20261212_traffic §2.2):
    /// a = a_max · [1 − (v/v0)^4 − (s*/s)^2], s* = s0 + v·T + v·Δv / (2√(a_max·b)). Δv = v − v_leader (closing speed).
    /// </summary>
    public static class Idm
    {
        /// <summary>The emergency braking caps (m/s²): cars 8, heavy vehicles 6.</summary>
        public const float EmergencyCar = 8f, EmergencyHeavy = 6f;

        /// <summary>Acceleration with no leader (free road towards <paramref name="v0"/>).</summary>
        public static float Free(float v, float v0, float aMax)
            => v0 <= 0.01f ? -aMax * 4f : aMax * (1f - math.pow(math.max(v, 0f) / v0, 4f));

        /// <summary>Acceleration behind a leader <paramref name="gap"/> m ahead (bumper to bumper) closing at <paramref name="dv"/> m/s, clamped
        /// to [−<paramref name="emergency"/>, a_max].</summary>
        public static float Accel(float v, float v0, float gap, float dv, float aMax, float b, float s0, float T, float emergency)
        {
            float free = Free(v, v0, aMax);
            if (float.IsPositiveInfinity(gap)) return math.clamp(free, -emergency, aMax);
            float sStar = s0 + math.max(0f, v * T + v * dv / (2f * math.sqrt(aMax * b)));
            float g = math.max(gap, 0.1f);
            float a = free - aMax * (sStar / g) * (sStar / g);
            return math.clamp(a, -emergency, aMax);
        }

        /// <summary>The steady gap behind a leader at speed v (v &lt; v0): s0 + v·T over the free-road term (√ of 1 − (v/v0)^4).</summary>
        public static float SteadyGap(float v, float v0, float s0, float T)
        {
            float r = 1f - math.pow(v / v0, 4f);
            return (s0 + v * T) / math.sqrt(math.max(r, 1e-4f));
        }

        /// <summary>Curve speed √(a_lat·R) (m/s), a_lat 2.0 m/s² for cars.</summary>
        public static float CurveSpeed(float radius, float aLat = 2f) => math.sqrt(aLat * math.max(radius, 1f));
    }
}
