using Rally.Core;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>The geometry of a speed check, pure (tests): crossing a gate in the measured direction, and a section's average.</summary>
    public static class SpeedCameraRules
    {
        /// <summary>A section's gates reach this far each side of its line's end (all lanes of a dual carriageway).</summary>
        public const double SectionGateHalf = 20;

        /// <summary>
        /// The car moved from <paramref name="a"/> to <paramref name="b"/> (E, N) across the line through <paramref name="point"/>
        /// at right angles to <paramref name="along"/> (unit), within <paramref name="half"/> m of the point, going the way of
        /// <paramref name="travel"/> (zero: either way). Touching the line counts once: from strictly before to on or after it.
        /// </summary>
        public static bool Crossed(double2 a, double2 b, double2 point, double2 along, double half, double2 travel)
        {
            double sa = math.dot(a - point, along), sb = math.dot(b - point, along);
            if (!((sa < 0 && sb >= 0) || (sa > 0 && sb <= 0))) return false;
            var x = a + (b - a) * (sa / (sa - sb));
            var across = new double2(-along.y, along.x);
            if (math.abs(math.dot(x - point, across)) > half) return false;
            return travel.Equals(double2.zero) || math.dot(b - a, travel) > 0;
        }

        /// <summary>A point camera's gate (<see cref="CameraSite"/>).</summary>
        public static bool Crossed(double2 a, double2 b, CameraSite s)
            => Crossed(a, b, P(s.Gate), new double2(s.Across.y, -s.Across.x), s.GateHalf, s.Travel);

        /// <summary>Average speed in km/h over <paramref name="metres"/> taken in <paramref name="seconds"/>; 0 for no time.</summary>
        public static double AverageKmh(double metres, double seconds) => seconds > 1e-6 ? metres / seconds * 3.6 : 0;

        /// <summary>The unit direction of a polyline at its start (<paramref name="end"/> false) or its end, over its first / last segment.</summary>
        public static double2 EndDirection(System.Collections.Generic.List<Utm33> line, bool end)
        {
            int n = line.Count;
            var d = end ? line[n - 1].Minus(line[n - 2]) : line[1].Minus(line[0]);
            return math.normalizesafe(d, new double2(1, 0));
        }

        public static double2 P(Utm33 u) => new double2(u.E, u.N);
    }
}
