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
        /// <summary>
        /// In a tight bend less of the grip, with the steering let go: this share of it at <see cref="TightRadius"/>, all from <see cref="WideRadius"/>. At the limit the car has nothing left to come back with:
        /// in the ramp's ring at Nylandsveien it ran 3 to 5 m wide at 57 km/h with the steering at the lock's end and met the railing (59.91240, 10.75766; 1 Jan 2027).
        /// </summary>
        public const float TightShare = 0.7f, TightRadius = 20f, WideRadius = 80f;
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

        /// <summary>With nobody steering the car goes back to the right of the middle of a two-way road by itself; false: only while somebody comes. On since the owner said yes (30 Dec 2026).</summary>
        public static bool OwnLane = true;
        /// <summary>Two-way traffic on the road; and somebody comes towards the car on it in the next seconds: it keeps to the right of the middle. (Also on a one-way road: where two carriageways run together their surfaces lie on each other, Hamar 60.80107, 11.12683.)</summary>
        public bool TwoWay, Meets;

        public void Clear() { Count = 0; End = float.PositiveInfinity; TwoWay = Meets = false; }
        public void Add(float2 at, float2 along, float half) { if (Count == Points) return; Line[Count] = at; Half[Count] = half; Heading[Count++] = math.atan2(along.x, along.y); }

        /// <summary>A road's middle where a lane is closed: how far it moves (m, + right) and half the width left; false away from it (the roadworks' answer to the race cars, PathBuffer.Narrow).</summary>
        public delegate bool Narrowing(float2 centre, float2 along, ref float half, out float shift, out float speed);

        /// <summary>The line read is led round a closed lane, as the race cars': in its own lane the car drove into the cones at 176 km/h (30 Dec 2026).</summary>
        public void Narrow(Narrowing narrow)
        {
            for (int i = 0; i < Count; i++)
                if (narrow(Line[i], new float2(math.sin(Heading[i]), math.cos(Heading[i])), ref Half[i], out float shift, out _)) Line[i] += Side(i) * shift;
        }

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

        /// <summary>The most speed (m/s) now. <paramref name="grip"/>: the sideways grip to use (m/s²); <paramref name="plan"/>: the braking to plan with (m/s²); <paramref name="steered"/>: a driver steers, who takes tight bends his own way.</summary>
        public float Cap(float grip, float plan, bool steered = false)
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
                    float share = steered ? 1f : math.lerp(TightShare, 1f, math.saturate((radius - TightRadius) / (WideRadius - TightRadius)));
                    cap = math.min(cap, From(math.sqrt(grip * share * radius), i * Step, plan));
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

        /// <summary>The car's distance from the road's middle (m, + right) as it should be: right of the middle where there is traffic both ways, and as the road has room for it two seconds on: where it narrows the car moves in before the step.</summary>
        float InLane(in LearnerCar c, out float has)
        {
            has = math.dot(c.Pos - Line[0], Side(0)); float room = float.PositiveInfinity;
            for (int i = 0, n = math.min(Count, 2 + (int)(2f * math.length(c.Vel) / Step)); i < n; i++) room = math.min(room, Half[i]);
            room = math.max(0f, room - c.HalfTrack - 1f);
            if (Meets) room = math.max(room, math.min(c.HalfTrack + 0.3f, room + 0.6f));   // on a narrow road half over the shoulder, past each other
            return math.clamp(has, Meets || TwoWay && OwnLane ? math.min(room, math.max(c.HalfTrack + 0.3f, 0.35f * Half[0])) : -room, room);
        }

        /// <summary>
        /// Another vehicle (its middle, velocity and half its size): the most speed (m/s) now to stay behind it when it is in the car's way along the road, or to be slow where two cannot pass; infinite otherwise. Sets
        /// <see cref="Meets"/> for one that comes towards the car. <paramref name="front"/>: from the car's origin to its nose; <paramref name="wide"/>: half its width (m); <paramref name="steered"/>: the driver steers, and it stays where he has it; <paramref name="faces"/>: the other one points towards the car.
        /// </summary>
        public float Behind(in LearnerCar c, float2 at, float2 vel, float halfLength, float halfWidth, float front, float wide, float plan, bool steered, bool faces = false)
        {
            for (int i = 0; i + 1 < Count; i++)
            {
                float2 ab = Line[i + 1] - Line[i]; float len = math.length(ab); if (len < 0.1f) continue;
                var dir = ab / len; float s = math.dot(at - Line[i], dir);
                if (s < 0f && i > 0 || s > len) continue;
                float aside = math.dot(at - Line[i], new float2(dir.y, -dir.x)), ahead = i * Step + s, speed = math.dot(vel, dir), mine = math.length(c.Vel);
                if (math.abs(aside) > Half[i] + 1.5f || ahead < front) return float.PositiveInfinity;   // on another road, or beside the car
                float need = wide + halfWidth + 0.3f;
                bool stands = faces && math.abs(speed) < 1f && ahead - front < 25f, comes = speed < -1f || stands;   // one that stands facing the car (they have touched) is passed like one that comes, not waited for
                if (comes && ahead < 8f * (mine - speed)) Meets = true;
                // Where it will be when they meet: where the driver has it, or in its lane if there is time to get there. Behind somebody neither may be in the way.
                float lane = InLane(c, out float has); bool there = !steered && ahead / math.max(mine - speed, 1f) > math.abs(lane - has) / AsideSpeed;
                bool clear = math.abs(aside - has) > need, lanes = math.abs(aside - lane) > need;
                if (steered ? clear : comes ? there ? lanes : clear : clear && lanes) return float.PositiveInfinity;
                float gap = ahead - front - halfLength;
                if (stands) return gap < 1.2f ? 0f : From(CreepSpeed, math.max(0f, gap - 3f), plan);   // it backs away (TrafficSim.GiveWay): after it and aside at a crawl, not into it
                if (comes) return From(PassSpeed, math.max(0f, gap * mine / math.max(mine - speed, 1f) - 8f), plan);   // no room for two: slow where they meet
                speed = math.max(speed, 0f);
                return From(speed, math.max(0f, gap - 4f - 0.6f * speed), plan);
            }
            return float.PositiveInfinity;
        }

        /// <summary>The braking (m/s²) down to <paramref name="cap"/>, a speed <see cref="Behind"/> gave: firmer than for a bend when a car was suddenly there; <paramref name="most"/>: what the tyres give.</summary>
        public static float Pull(float speed, float cap, float most) => math.clamp(Brake + 1.5f * (speed - cap), Brake, math.max(Brake, most));

        /// <summary>How fast (m/s) the car gets back into its lane, about.</summary>
        const float AsideSpeed = 1.5f;
        /// <summary>The speed (m/s) past somebody there is hardly room for.</summary>
        const float PassSpeed = 4f, CreepSpeed = 1.6f;

        /// <summary>The car, nobody steering, is not where it belongs: the road ahead gets narrow there, or it is left of the middle of a two-way road. With somebody coming it is led along its lane all the time: going straight on until it was 0.4 m out it was half over the middle in a slight bend, and too late (Hamar, 27 Dec 2026: 160 km/h into one at 58).</summary>
        public bool Astray(in LearnerCar c) => Count > 1 && (Meets || Turns(math.length(c.Vel)) || math.abs(InLane(c, out float has) - has) > 0.4f);

        /// <summary>
        /// A tight bend begins where the steering looks: it is followed from there, not from the outer edge. Led only once the edge was near, the car went straight on into the bend and then round it 4 m off
        /// the middle and more (Nylandsveien 59.91240, 10.75766: 5.4 m of 5.9; 1 Jan 2027).
        /// </summary>
        bool Turns(float speed)
        {
            int n = math.min(Count - 1, 1 + (int)math.ceil(LeadLook(speed) / Step));
            return math.abs(Wrap(Heading[n] - Heading[0])) > n * Step / TightBend;
        }
        /// <summary>A bend of a smaller radius (m) is followed from its beginning.</summary>
        const float TightBend = 60f;

        float2 Side(int i) => new float2(math.cos(Heading[i]), -math.sin(Heading[i]));
        static float Wrap(float a) => a - 2f * math.PI * math.floor((a + math.PI) / (2f * math.PI));
    }
}
