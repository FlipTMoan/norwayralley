using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// The road ahead as LEARNER sees it: how fast it can be driven, and the steering that follows it (27 Dec 2026, Tools/drivescan). With the gas held the car came to town corners, T junctions
    /// and roundabouts at 140-200 km/h and to the outside of every bend; the roadside (<see cref="LearnerGuide"/>) then threw its way round at up to 12 g and the car went on sideways for seconds,
    /// was turned back the way it came or left the road: 5 to 15 slides in 150 s in Oslo, against 0 to 2 for the RACE's drivers, who brake. The roadside still never takes the speed (owner
    /// 26 Dec 2026); what a bend cannot be driven at is gone before it. Pure: the game writes the line (GameController.Learner.cs), <see cref="Cap"/> goes to <c>CarState.Governor</c>.
    /// </summary>
    public sealed class LearnerBends
    {
        /// <summary>The road's middle is read every so many metres, at most so many times (150 m: from 140 km/h down to a town corner).</summary>
        public const float Step = 6f;
        public const int Points = 26;
        /// <summary>The share of the tyres' grip a bend may ask with the steering let go, and the most of the lock <see cref="Lead"/> may use for it; and the share with a driver who steers: all of it.</summary>
        public const float GripShare = 0.9f, MostLock = 0.9f, SteeredShare = 1.1f;
        /// <summary>The braking (m/s²) it plans with, as late as that allows, and the braking of the car over the cap.</summary>
        public const float Plan = 6f, Brake = 8f;
        /// <summary>How far (m) from the middle of its lane a car may cut a kink.</summary>
        const float LaneRoom = 0.6f;
        /// <summary>The speed (m/s) at a road across the way (a T, a roundabout), and at an end with no way on.</summary>
        public const float AcrossSpeed = 8f, EndSpeed = 5f;

        /// <summary>The road's middle (world XZ) at the car and every <see cref="Step"/> m ahead, and its direction there (radians); <see cref="Count"/> of them (0: no road known).</summary>
        public readonly float2[] Line = new float2[Points];
        public readonly float[] Heading = new float[Points];
        public int Count;
        /// <summary>The speed the car must be down to one step past the last point (infinite: the road goes on there, or is not known).</summary>
        public float End = float.PositiveInfinity;
        /// <summary>Half the width a car may use at each point (m).</summary>
        public readonly float[] Half = new float[Points];

        public void Clear() { Count = 0; End = float.PositiveInfinity; }
        public void Add(float2 at, float2 along, float half) { if (Count == Points) return; Line[Count] = at; Half[Count] = half; Heading[Count++] = math.atan2(along.x, along.y); }

        /// <summary>The point of the line read before beside the car, and the road's direction there; false when the car is no longer on it. The next reading begins there: where another road runs into this one the nearest to the car may be that one.</summary>
        public bool Beside(float2 car, out float2 at, out float2 along)
        {
            at = along = 0f;
            for (int i = 1; i < math.min(Count, 4); i++)
            {
                float2 a = Line[i - 1], ab = Line[i] - a; float t = math.dot(car - a, ab) / math.max(math.lengthsq(ab), 0.01f);
                if (t > 1f && i + 1 < math.min(Count, 4)) continue;
                at = a + ab * math.saturate(t); along = math.normalizesafe(ab);
                return t <= 1.2f && math.distance(car, at) < Half[i];
            }
            return false;
        }

        /// <summary>The most speed (m/s) now. <paramref name="grip"/>: the sideways grip to use (m/s²); <paramref name="plan"/>: the braking to plan with (m/s²).</summary>
        public float Cap(float grip, float plan)
        {
            float cap = float.PositiveInfinity;
            for (int i = 0; i + 1 < Count; i++)
                for (int span = 2; span <= 8; span *= 2)
                {
                    // Over 12, 24 and 48 m: the bend's radius, and what a car gains in its lane on a single kink of the map's line (8 e / turn²: a kink of 6 degrees is no bend, one of 90 a street corner).
                    if (span > 2 && i + span >= Count) break;
                    float turn = math.abs(Wrap(Heading[math.min(i + span, Count - 1)] - Heading[i]));
                    if (turn < 0.03f) continue;
                    float radius = span * Step / turn + 8f * LaneRoom / (turn * turn);
                    cap = math.min(cap, From(math.sqrt(grip * radius), i * Step, plan));
                }
            return Count == 0 || math.isinf(End) ? cap : math.min(cap, From(End, (Count - 1) * Step, plan));
        }

        /// <summary>The most speed now to be down to <paramref name="v"/> after <paramref name="metres"/>.</summary>
        static float From(float v, float metres, float plan) => math.sqrt(v * v + 2f * plan * metres);

        /// <summary>How far ahead (m) <see cref="Lead"/> aims at a speed (m/s).</summary>
        public static float LeadLook(float speed) => 5f + 0.6f * speed;

        /// <summary>The curvature (1/m, + right) that leads the car on along the road at the distance from its middle it has now, inside its edges, and the direction there from the car (<paramref name="way"/>); false where the road ahead is not known far enough.</summary>
        public bool Lead(in LearnerCar c, out float curvature, out float2 way)
        {
            curvature = 0f; way = 0f;
            if (Count < 2) return false;
            float look = LeadLook(math.length(c.Vel)), side = InLane(c, out _);
            for (int i = 1; i < Count; i++)
            {
                var a = Line[i - 1] + Side(i - 1) * side; var b = Line[i] + Side(i) * side;
                if (math.distance(b, c.Pos) < look && i < Count - 1) continue;
                float da = math.distance(a, c.Pos), db = math.distance(b, c.Pos);
                if (db < 0.5f * look) return false;
                var to = math.lerp(a, b, math.saturate((look - da) / math.max(db - da, 0.1f))) - c.Pos;
                float x = to.x * math.cos(c.Yaw) - to.y * math.sin(c.Yaw), z = to.x * math.sin(c.Yaw) + to.y * math.cos(c.Yaw);
                if (z <= 0f) return false;
                curvature = 2f * x / math.max(1f, x * x + z * z); way = math.normalize(to);
                return true;
            }
            return false;
        }

        /// <summary>The car's distance from the road's middle (m, + right) as the road ahead has room for it, two seconds on: where it narrows the car moves in before the step.</summary>
        float InLane(in LearnerCar c, out float has)
        {
            has = math.dot(c.Pos - Line[0], Side(0)); float room = float.PositiveInfinity;
            for (int i = 0, n = math.min(Count, 2 + (int)(2f * math.length(c.Vel) / Step)); i < n; i++) room = math.min(room, Half[i]);
            room = math.max(0f, room - c.HalfTrack - 1f);
            return math.clamp(has, -room, room);
        }

        /// <summary>The road ahead has no room for the car where it drives now.</summary>
        public bool Narrows(in LearnerCar c) => Count > 1 && math.abs(InLane(c, out float has) - has) > 0.3f;

        float2 Side(int i) => new float2(math.cos(Heading[i]), -math.sin(Heading[i]));
        static float Wrap(float a) => a - 2f * math.PI * math.floor((a + math.PI) / (2f * math.PI));
    }
}
