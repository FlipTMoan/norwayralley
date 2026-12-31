using System;
using System.Text.RegularExpressions;
using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>What a learner probe finds at a point: a surface a car may drive on, one it may not, or ground not loaded yet.</summary>
    public enum LearnerGround : byte { Unknown, Drivable, Blocked }

    /// <summary>The car as <see cref="LearnerGuide"/> sees it: its plan pose, its velocity and where its wheels are.</summary>
    public struct LearnerCar
    {
        /// <summary>World XZ of the car's origin (Vehicle.CarState.Pos) and its yaw (radians clockwise from +z, Vehicle.CarSim.Forward).</summary>
        public float2 Pos;
        public float Yaw;
        /// <summary>World planar velocity (m/s) and yaw rate (rad/s, + turning right).</summary>
        public float2 Vel;
        public float YawRate;
        /// <summary>The curvature the driver's steering asks for (1/m, + right, per metre driven forwards): tan(wheel angle) / wheelbase.</summary>
        public float Curvature;
        /// <summary>The curvature full lock gives at this speed (1/m): how far a pull of the steering bends the path.</summary>
        public float LockCurvature;
        /// <summary>Wheel centres in car space: the axles' z (front +, rear −) and half the track (x = ±).</summary>
        public float FrontAxle, RearAxle, HalfTrack;
    }

    /// <summary>What the guide adds to the driver's input this frame: steering (−1..1, + right) and a brake (0..1).</summary>
    public struct LearnerAssist
    {
        public float Steer, Brake;
        /// <summary>A change of the car's velocity (m/s, world XZ) away from an edge it is about to cross: only ever takes speed away.</summary>
        public float2 Push;
        /// <summary>A yaw change (radians) that turns a car pointing into the edge along it, about the wheel nearest the edge, and the
        /// move of the car's origin that this turn about the wheel brings (world XZ).</summary>
        public float Turn;
        public float2 Shift;
    }

    /// <summary>
    /// Learner mode (owner 2026-12-13, tasks/plan_20261213_learner_mode.md): keeps the car on the surfaces a car may drive on, as a
    /// soft guide, not a wall and not an autopilot. Pure (the world is asked through a probe <c>Func&lt;float2, LearnerGround&gt;</c>),
    /// so EditMode tests drive it with analytic roads (LearnerGuideTests).
    /// <list type="bullet">
    /// <item><b>Armed</b> once a wheel stands on known drivable ground and none on blocked ground; every placement of the car
    /// (start, <c>&amp;at=</c>, R, RECOVER) disarms it. A car started off the road is left alone until it reaches one.</item>
    /// <item><b>Steer</b> (<see cref="Before"/>, before the sim step): the leading wheels (the front ones, the rear ones when reversing)
    /// are followed along the arc the driver's steering asks for, about <see cref="LookSeconds"/> of travel ahead. If one would leave
    /// the drivable surface, arcs bent a little to either side are tried and the steering is pulled toward the one that stays on
    /// longer, at most <see cref="MaxBias"/> of full lock and more the sooner the edge comes. Following the driver's own steering (not
    /// the car's heading) means a turn into a side road is not fought and the pull never feeds back on itself. Where no bend helps (a
    /// dead end) and the edge is inside the braking distance, a gentle brake (forwards only, so it never turns into reverse).</item>
    /// <item><b>Kerb</b> (<see cref="Hold"/>, after the step): a wheel that was not on blocked ground before the step and is after it
    /// stops the step where the wheel reaches the edge (bisected, position and yaw together); the rest of the step slides along the
    /// edge, and the velocity into it is taken away (never added: no bounce, no launch).</item>
    /// </list>
    /// Unknown ground (not loaded yet) counts as drivable, so the guide never pushes against a road that is still streaming in.
    /// </summary>
    public sealed class LearnerGuide
    {
        /// <summary>No steering pull below this speed (m/s); the kerb holds at any speed.</summary>
        public const float MinSpeed = 1.5f;
        /// <summary>How far ahead the wheels are followed: this many seconds of travel, between <see cref="LookMin"/> and <see cref="LookMax"/> m.</summary>
        public const float LookSeconds = 0.9f, LookMin = 4f, LookMax = 30f;
        /// <summary>Points tested along each arc.</summary>
        public const int Samples = 6;
        /// <summary>The most the guide steers (share of full lock) and how fast its pull follows its target (1/s, exponential).</summary>
        public const float MaxBias = 0.5f, BiasRate = 8f;
        /// <summary>The bent arcs reach at least this far (m) to the side at the end of the look-ahead (else: the most the pull can bend).</summary>
        public const float Swing = 1.5f;
        /// <summary>A car pointing into the edge is turned along it until it points at most this far (degrees) into it: before the edge
        /// (<see cref="Cushion"/>) at this rate (degrees a second), a wheel held at the edge (<see cref="Hold"/>) about that wheel at twice it.</summary>
        public const float AlignDeg = 8f, AlignRate = 60f;
        /// <summary>The soft kerb looks this far ahead (seconds at the car's velocity) for a wheel about to cross the edge.</summary>
        public const float CushionSeconds = 0.35f;
        /// <summary>The kerb leaves a held wheel this far (m) inside the edge; a wheel found just past it is brought back at <see cref="ReturnSpeed"/> (m/s).</summary>
        public const float EdgeMargin = 0.005f, ReturnSpeed = 1.5f;
        /// <summary>Dead end: the deceleration the brake assist plans with (m/s²), its strongest pedal, and the least speed it works at (m/s:
        /// ~22 km/h; slower, the kerb holds the car gently and a turn at walking pace is not stopped short of the corner).</summary>
        public const float BrakeDecel = 5f, MaxBrake = 0.7f, BrakeFrom = 6f;
        /// <summary>The kerb: bisection steps, the radius (m) and number of probes that find the edge's inward direction.</summary>
        public const int BisectSteps = 6, EdgeProbes = 12;
        public const float EdgeRadius = 0.6f;
        /// <summary>The sideways acceleration (m/s²) of the bends the pull looks for, and the most the kerb turns the car's way with.</summary>
        public const float GripAccel = 9f, TurnAccel = 40f;
        /// <summary>Real edges have notches and steps in width: the way ahead is looked at every so many metres.</summary>
        const float EdgeStep = 0.6f;
        /// <summary>An edge faces the car when it meets it at more than this (sine; about 15°).</summary>
        const float FacingShare = 0.26f;
        /// <summary>The least speed (m/s) the car keeps going round a corner of the edge with, if it had it.</summary>
        const float PastSpeed = 3f;
        /// <summary>Slower than this (m/s) the tyres hold the car against a push aside: it is eased past a corner sideways, at this speed (m/s).</summary>
        const float SlowSpeed = 6f, AsideSpeed = 2f;
        /// <summary>The way of a car turned by more than this in one frame (cosine; about 11°) is thrown, not steered.</summary>
        const float ThrownCos = 0.98f;
        /// <summary>From this speed (m/s) a notch in the edge up to so deep (m) is passed, the car eased aside at up to this speed (m/s): a wheel may cross its corner.</summary>
        const float NotchSpeed = 12f, NotchDeep = 1.4f, PastNotch = 5f;
        /// <summary>Curvatures are kept to this (1/m): a 2.5 m radius, tighter than any car's lock.</summary>
        const float MaxCurvature = 0.4f;

        /// <summary>
        /// Somebody at the edge of the road (owner 2026-12-25: cyclists and walkers): points the look-ahead keeps the wheels off besides the
        /// blocked ground, so the pull goes round them and, with no way round, the car brakes behind them. Only the look-ahead: the kerb never holds a wheel at a person. Null: nobody near.
        /// </summary>
        public Func<float2, bool> Avoid;
        Func<float2, LearnerGround> ahead, aheadOf, somebody;

        /// <summary>
        /// Owner 26 Dec 2026: "In learner mode allow driving outside roads at below 5km/h for turning car around etc". Slower than this (m/s) no edge holds the car or turns it; off the road it goes no faster
        /// (<see cref="Out"/>), until all four wheels are on a road again.
        /// </summary>
        public const float TurnSpeed = 5f / 3.6f;
        /// <summary>The HUD's word for it (it gave the car's own rough-ground limit, 75 km/h, until 2026-12-27).</summary>
        public static readonly string OutReason = FormattableString.Invariant($"OFF ROAD - MAX {TurnSpeed * 3.6f:0} KM/H");
        /// <summary>Across the road (a car being turned round) it is let out from this speed too (m/s), slowed to <see cref="TurnSpeed"/> there: one tap on the gas is more than 5 km/h.</summary>
        const float AcrossTo = 10f / 3.6f;

        /// <summary>The driver is turning round: at walking pace, or slowly and more than about 37° across the road (or past its end).</summary>
        bool TurningRound(in LearnerCar c)
        {
            float v = math.length(c.Vel);
            if (v < TurnSpeed) return true;
            if (v >= AcrossTo || Road == null) return false;
            return !Road(c.Pos, c.Vel, out var along, out _) || math.dot(c.Vel, along) < 0.8f * v;
        }
        /// <summary>The car left the road at walking pace, a wheel or all of it.</summary>
        public bool Out { get; private set; }
        /// <summary>Where a wheel may go off the road at walking pace (not into water, over a drop, into a closed lane). Null: anywhere.</summary>
        public Func<float2, bool> MayLeave;
        /// <summary>The car is on a bridge, and at this point it would fall from it (<see cref="OverAnEdge"/>). Not a bank, a quay or a tunnel's wall: LEARNER slows for no roadside.</summary>
        public Func<float2, bool> Falls;
        /// <summary>A car standing against a wall with the gas down is led along the road after so long (s): time enough to change gear while turning round.</summary>
        const float PinnedFor = 1.5f;
        float pinned;

        /// <summary>
        /// The road the car is on, if it goes on ahead the way the car moves: its direction there and the way to its middle (m); false at its end, off a road, or across it.
        /// While it goes on, the edge turns the car along the road and never takes its speed (owner 2026-12-26: "Make sure they do not stop the speed of the car"). Null: the edges alone decide (tests).
        /// </summary>
        public delegate bool RoadOn(float2 at, float2 vel, out float2 along, out float2 toMiddle);
        public RoadOn Road;
        /// <summary>The road ahead, kept by the game: with the steering let go the pull follows its middle line round a bend, not its edge (27 Dec 2026). Null: the edges alone (tests).</summary>
        public LearnerBends Ahead;
        /// <summary>Steering (share of the lock) per rad/s the car turns less than the road ahead asks: at speed the tyres' slip made it run wide, into the other lane.</summary>
        const float LeadYaw = 1.2f;
        /// <summary>The steering counts as let go under this share of the lock.</summary>
        public const float LetGo = 0.05f;
        /// <summary>The driver brakes: then the speed is the driver's to take.</summary>
        public bool Braking;
        /// <summary>From this speed (m/s) the road decides at its edge; the least share of the speed an edge may leave; how fast it turns the car's way (rad/s) and moves it in (m/s).</summary>
        const float RoadSpeed = 2f, Kept = 0.985f, RoadTurn = 3f, RoadIn = 4f;

        /// <summary>Into a road across the car's way (a roundabout's ring, a T): along it, at no more than this (m/s, 40 km/h).</summary>
        const float AcrossSpeed = 11f;

        /// <summary>After walls and railings (Vehicle/CarController): the velocity the car goes on with where the road does, from the one it had (<paramref name="vel"/>).</summary>
        /// <param name="heading">where the car points (a car that stands has no way)</param>
        /// <param name="speed">what the engine or the brakes made of its speed this frame, before the wall</param>
        /// <param name="aside">this frame's step (m) away from the wall, toward the road's middle</param>
        public bool GoesOn(float2 at, float2 vel, float2 heading, float speed, float dt, out float2 onward, out float2 aside)
        {
            onward = vel; aside = 0f;
            if (!Armed || Out || Road == null) return false;
            if (math.max(speed, math.length(vel)) < TurnSpeed)
            {
                pinned += dt;
                if (pinned < PinnedFor) return false;
                pinned = 0f;
            }
            var going = math.length(vel) > RoadSpeed ? vel : heading * RoadSpeed;
            bool on = Road(at, going, out var along, out var inward);
            if (math.lengthsq(along) < 0.5f) return false;   // no road near
            // Where the road does not go on (a house corner on a square, a closed street): only off the wall and on at walking pace, never pinned to it.
            float2 way = math.normalize(along + 0.12f * math.normalizesafe(inward) * math.saturate(math.length(inward)));
            float keep = Braking ? speed : math.max(speed, math.length(vel));
            if (!on) { if (keep > 3f) return false; keep = Braking ? speed : math.max(keep, 1.5f); }
            onward = way * SpeedOn(going, way, keep);
            aside = Limit(inward, (on ? RoadIn : 1.5f) * dt);
            return true;
        }

        static float SpeedOn(float2 vel, float2 way, float speed) => math.dot(math.normalizesafe(vel), way) < 0.25f ? math.min(speed, AcrossSpeed) : speed;

        /// <summary>The car's way along the road from <paramref name="vel"/>, leaning a little toward its middle.</summary>
        bool AlongRoad(float2 at, float2 vel, out float2 way, out float2 inward, Func<float2, LearnerGround> ground = null)
        {
            way = inward = 0f;
            if (Road == null || math.lengthsq(vel) < RoadSpeed * RoadSpeed) return false;
            if (!Road(at, vel, out var along, out inward))
            {
                // The road under the car says it ends (two carriageways run together, a slip road's line stops beside the one it joins) while the line read ahead goes on: the car stood at a notch there for
                // three seconds at 160 km/h on the clock (Hamar 60.80127, 11.13063; 27 Dec 2026). Asked only for a car that stands (with the ground), and the car's middle stays on it: past a notch, not over the inside of a hairpin.
                if (ground == null || Ahead == null || Ahead.Count < 4 || !Ahead.Beside(at, out var on, out along) || math.dot(along, vel) <= 0f || ground(at) == LearnerGround.Blocked || ground(at + along * 3f) == LearnerGround.Blocked) return false;
                inward = on - at;
            }
            way = math.normalize(along + 0.12f * math.normalizesafe(inward) * math.saturate(math.length(inward)));
            return true;
        }

        static float2 Toward(float2 vel, float2 way, float most)
        {
            float turn = Wrap(math.atan2(way.x, way.y) - math.atan2(vel.x, vel.y));
            return Rotate(vel, math.clamp(turn, -most, most));
        }

        /// <summary>The guide works (see the class summary).</summary>
        public bool Armed { get; private set; }
        /// <summary>The steering the guide adds now (eased), and its brake.</summary>
        public float Bias { get; private set; }
        public float Brake { get; private set; }
        /// <summary>Metres the leading wheels stay on along the driver's arc (the look-ahead when nothing is near), last frame.</summary>
        public float Free { get; private set; }
        /// <summary>Frames the kerb held a wheel since the last placement, and the last hold's pull-back (m), for the debug window.</summary>
        public int Holds { get; private set; }
        public float LastHold { get; private set; }
        int side;

        /// <summary>A placement (start, R, RECOVER, a new stage): off until the car stands on a road again.</summary>
        public void Disarm()
        {
            Armed = false; Out = false; Bias = 0f; Brake = 0f; Free = 0f; side = 0; Holds = 0; LastHold = 0f; pinned = 0f;
        }

        /// <summary>Wheel <paramref name="i"/> (0 FL, 1 FR, 2 RL, 3 RR, as Vehicle.CarSim.WheelOffset) at a pose, world XZ.</summary>
        public static float2 Wheel(in LearnerCar c, float2 pos, float yaw, int i)
        {
            float x = (i & 1) == 0 ? -c.HalfTrack : c.HalfTrack;
            float z = i < 2 ? c.FrontAxle : c.RearAxle;
            return pos + new float2(math.sin(yaw), math.cos(yaw)) * z + new float2(math.cos(yaw), -math.sin(yaw)) * x;
        }

        /// <summary>
        /// Before the sim step: arm or disarm from the wheels' ground, then the steering pull and the dead-end brake for this frame
        /// (<paramref name="dt"/> eases the pull, so 30 and 60 frames a second behave alike).
        /// </summary>
        public LearnerAssist Before(in LearnerCar c, Func<float2, LearnerGround> ground, float dt)
        {
            int drivable = 0, blocked = 0;
            for (int i = 0; i < 4; i++)
            {
                var g = ground(Wheel(c, c.Pos, c.Yaw, i));
                if (g == LearnerGround.Drivable) drivable++;
                else if (g == LearnerGround.Blocked) blocked++;
            }
            pinned = math.max(0f, pinned - 0.3f * dt);
            if (Out)
            {
                if (blocked > 0) { Bias = 0f; Brake = 0f; Free = 0f; side = 0; return default; }
                Out = false; Armed = true;
            }
            if (!Armed && drivable > 0 && blocked == 0) Armed = true;
            else if (Armed && blocked == 4) Armed = false;   // wholly off (pushed out by a house, a teleport): wait for a road again

            float target = 0f, brake = 0f;
            var forward = new float2(math.sin(c.Yaw), math.cos(c.Yaw));
            float vf = math.dot(c.Vel, forward), speed = math.abs(vf);
            Free = 0f; bool leads = false; float2 leadWay = 0f;
            bool turning = Armed && TurningRound(c);
            if (Armed && !turning && speed >= MinSpeed)
            {
                float dir = vf >= 0f ? 1f : -1f;
                float look = math.clamp(speed * LookSeconds, LookMin, LookMax);
                float k0 = math.clamp(c.Curvature, -MaxCurvature, MaxCurvature);
                var arcs = ground;
                if (Avoid != null)
                {
                    if (ahead == null || aheadOf != ground) { aheadOf = ground; ahead = p => Avoid != null && Avoid(p) ? LearnerGround.Blocked : aheadOf(p); }
                    arcs = ahead;
                }
                float f0 = FreeAlong(c, arcs, k0, dir, look, out int hitSide);
                Free = f0;
                if (Ahead != null && dir > 0f && (f0 < look || Ahead.Astray(c)) && math.abs(c.Curvature) <= LetGo * math.abs(c.LockCurvature) && Ahead.Lead(c, out float lead, out leadWay)
                    && (Avoid == null || FreeAlong(c, somebody ??= p => Avoid != null && Avoid(p) ? LearnerGround.Blocked : LearnerGround.Drivable, lead, dir, LearnerBends.LeadLook(speed), out _) >= LearnerBends.LeadLook(speed)))   // (not into a parked car or a cyclist)
                {
                    side = 0; leads = true;
                    target = math.clamp(lead / math.max(math.abs(c.LockCurvature), 1e-4f) + LeadYaw * (lead * speed - c.YawRate), -LearnerBends.MostLock, LearnerBends.MostLock);
                }
                else if (f0 < look)
                {
                    // The arcs bent a little either way, and as a last resort straight on and full lock either way: the best side of
                    // the driver's arc is where the pull goes; only when none of them gets further is it a dead end.
                    // Only bends the tyres can hold: with full lock's own at speed, the mouth of a side road looked like the longest way on
                    // and the guide steered a fast car into it (owner 2026-12-25: "roadsides are a bit sticky").
                    float grip = GripAccel / (speed * speed);
                    float dk = math.max(2f * Swing / (look * look), MaxBias * math.min(math.abs(c.LockCurvature), grip));
                    float fp = FreeAlong(c, arcs, k0 + dk, dir, look, out _);
                    float fm = FreeAlong(c, arcs, k0 - dk, dir, look, out _);
                    float lockK = math.min(math.min(math.abs(c.LockCurvature), MaxCurvature), math.max(grip, dk));
                    for (int j = 0; j < 3; j++)   // no array: this runs every frame near an edge
                    {
                        float k = j == 0 ? 0f : j == 1 ? lockK : -lockK;
                        if (math.abs(k - k0) <= dk) continue;
                        float f = FreeAlong(c, arcs, k, dir, look, out _);
                        if (k > k0) fp = math.max(fp, f); else fm = math.max(fm, f);
                    }
                    int better = fp > fm + 0.5f ? 1 : fm > fp + 0.5f ? -1 : side != 0 ? side : -hitSide;
                    if (side != 0 && better != side && math.abs(fp - fm) < 2f) better = side;   // hysteresis: no flip-flop between equal sides
                    float best = better > 0 ? fp : better < 0 ? fm : math.max(fp, fm);
                    if (best <= f0 + 0.25f && hitSide != 0) better = -hitSide;   // no bend clears it soon: away from the side that leaves
                    if (better != 0 && (best > f0 + 0.25f || hitSide != 0))
                    {
                        side = better;
                        float urgency = 1f - f0 / look;
                        target = better * MaxBias * math.saturate(1.5f * urgency);
                    }
                    else
                    {
                        side = 0;   // a dead end: both wheels leave together and no bend helps
                        float stop = vf * vf / (2f * BrakeDecel);
                        if (vf > BrakeFrom && f0 < stop + 2f) brake = MaxBrake * math.saturate((stop + 2f - f0) / math.max(2f, stop));
                    }
                }
                else side = 0;
            }
            else side = 0;
            float turn = 0f; float2 shift = 0f;
            var push = Armed && !turning ? Cushion(c, ground, dt, out turn, out shift) : (float2)0f;
            if (leads && (math.any(push != 0f) || turn != 0f))
            {
                // Still too near the edge: the way and the car turned together to where the road goes. The cushion's own way is the nearest free one, which at a fork is the other road's.
                float most = math.clamp(4f * GripAccel / math.max(math.length(c.Vel), 1f), 1f, RoadTurn) * dt;
                turn = math.clamp(Wrap(math.atan2(leadWay.x, leadWay.y) - math.atan2(c.Vel.x, c.Vel.y)), -most, most);
                push = Rotate(c.Vel, turn) - c.Vel; shift = 0f;
            }
            if (brake > 0f && AlongRoad(c.Pos, c.Vel, out var roadWay, out _))
            {
                // No dead end: the road goes on, only no bend the guide tried stays on it. Toward the road's own way, no brake.
                brake = 0f;
                float to = Wrap(math.atan2(roadWay.x, roadWay.y) - c.Yaw);
                target = MaxBias * math.clamp(to * 3f, -1f, 1f);
            }
            if (Armed && !turning && vf > BrakeFrom && OverAnEdge(c, ground, vf)) brake = 1f;
            float going = math.length(c.Vel);
            if (Armed && going > RoadSpeed && math.length(c.Vel + push) < Kept * going && AlongRoad(c.Pos, c.Vel, out var cushionWay, out _))
                { var to = Toward(c.Vel, cushionWay, RoadTurn * dt); push = math.normalizesafe(to) * SpeedOn(c.Vel, cushionWay, going) - c.Vel; }
            Bias = target + (Bias - target) * math.exp(-BiasRate * math.max(0f, dt));
            if (math.abs(Bias) < 1e-3f && target == 0f) Bias = 0f;
            Brake = brake;
            return new LearnerAssist { Steer = Bias, Brake = brake, Push = push, Turn = turn, Shift = shift };
        }

        /// <summary>What the car brakes with before an edge that falls away (m/s²).</summary>
        const float EdgeBrake = 7f;

        /// <summary>
        /// Every way the tyres can hold leaves the road within half of what the car needs to stop, and beyond it the car would fall from the bridge (<see cref="Falls"/>): the only place where the edge of a road
        /// slows the car. At the notch in the bridge on Nylandsveien (59.91235, 10.75838) it steered with all it had for 0.7 s, went from 62 to 70 km/h meanwhile, and fell 6 m (31 Dec 2026, Tools/drivescan).
        /// </summary>
        bool OverAnEdge(in LearnerCar c, Func<float2, LearnerGround> ground, float v)
        {
            if (Falls == null) return false;
            float reach = v * v / (4f * EdgeBrake), most = math.min(math.min(math.abs(c.LockCurvature), MaxCurvature), GripAccel / (v * v));
            bool falls = false;
            for (int j = -2; j <= 2; j++)
            {
                float k = most * 0.5f * j, free = FreeAlong(c, ground, k, 1f, reach, out _);
                if (free >= reach) return false;
                float yaw = c.Yaw + k * (free + 1f), z = c.FrontAxle; var at = c.Pos + new float2(math.sin(0.5f * (c.Yaw + yaw)), math.cos(0.5f * (c.Yaw + yaw))) * (free + 1f);
                var f = new float2(math.sin(yaw), math.cos(yaw)); var side = new float2(f.y, -f.x) * c.HalfTrack;
                falls |= Falls(at + f * z - side) || Falls(at + f * z + side);
            }
            return falls;
        }

        /// <summary>
        /// The soft kerb before the edge: a wheel that would cross onto blocked ground within <see cref="CushionSeconds"/> at the car's
        /// velocity is led along the free way over the time left, at the speed it has (<see cref="FreeWay"/>; where nothing is free the velocity toward
        /// the edge is taken away; the speed is never raised), and a car pointing into the edge is turned toward it at <see cref="AlignRate"/>, to
        /// <see cref="AlignDeg"/> at most. <paramref name="turn"/>: the yaw change (radians) for this frame.
        /// </summary>
        float2 Cushion(in LearnerCar c, Func<float2, LearnerGround> ground, float dt, out float turn, out float2 shift)
        {
            turn = 0f; shift = 0f;
            float2 best = 0f, bestN = 0f;
            int bestWheel = -1, onMask = 0;
            for (int i = 0; i < 4; i++) if (ground(Wheel(c, c.Pos, c.Yaw, i)) != LearnerGround.Blocked) onMask |= 1 << i;
            float bestDv = 0f, bestLeft = 0f;
            bool leads = math.dot(c.Vel, new float2(math.sin(c.Yaw), math.cos(c.Yaw))) >= 0f;   // forwards the front wheels
            for (int i = 0; i < 4; i++)
            {
                var w = Wheel(c, c.Pos, c.Yaw, i);
                var ahead = w + c.Vel * CushionSeconds;
                if ((onMask & (1 << i)) == 0) continue;
                // The first blocked spot on the way there, not only its end: a notch or a narrower stretch between was met at full speed.
                // The wheels that lead are followed closely, the others by the end of their way (they come where the first have been).
                int steps = i < 2 == leads ? math.clamp((int)math.ceil(math.length(c.Vel) * CushionSeconds / EdgeStep), 1, 34) : 1, at = 1;
                while (at <= steps && ground(math.lerp(w, ahead, at / (float)steps)) != LearnerGround.Blocked) at++;
                if (at > steps) continue;
                float lo = (at - 1f) / steps, hi = at / (float)steps;
                for (int k = 0; k < 5; k++) { float mid = 0.5f * (lo + hi); if (ground(math.lerp(w, ahead, mid)) == LearnerGround.Blocked) hi = mid; else lo = mid; }
                var n = EdgeNormal(math.lerp(w, ahead, hi), ground, -c.Vel);
                float vn = -math.dot(c.Vel, n);   // speed toward the edge
                if (vn <= 0f) continue;
                float tLeft = math.max(hi * CushionSeconds, math.max(dt, 1e-3f));
                float dv = math.min(vn, vn * dt / tLeft);   // all of it by the time the wheel would get there
                if (dv > bestDv) { bestDv = dv; best = n * dv; bestN = n; bestWheel = i; bestLeft = tLeft; }
            }
            // A wheel already just past the edge (rounding, a tile's road drawn a little differently on its second build): no speed
            // outward, and the car eased back in, a little per frame, never more than ReturnSpeed.
            for (int i = 0; i < 4; i++)
            {
                if ((onMask & (1 << i)) != 0 || onMask == 0) continue;
                var w = Wheel(c, c.Pos, c.Yaw, i);
                var n = EdgeNormal(w, ground, float2.zero);
                if (math.lengthsq(n) < 0.5f) continue;   // no road within reach of the probes: leave it
                float vn = -math.dot(c.Vel, n);
                if (vn > 0f && vn > bestDv) { bestDv = vn; best = n * vn; bestN = n; bestWheel = i; bestLeft = 0f; }
                var back = n * math.min(ReturnSpeed * dt, 0.05f);
                if (math.all(shift == 0f) && OnAt(c, c.Pos + back, c.Yaw, onMask, ground)) shift = back;
            }
            if (bestDv <= 0f || bestWheel < 0) return best;
            var fwd = new float2(math.sin(c.Yaw), math.cos(c.Yaw));
            float dir = math.dot(c.Vel, fwd) < 0f ? -1f : 1f;
            var head = fwd * dir;
            float into = -math.dot(head, bestN);   // sine of the angle the car points into the edge
            float over = math.asin(math.clamp(into, -1f, 1f)) - math.radians(AlignDeg);
            // turn toward the edge's tangent: d(into)/d(yaw) = −dir · (right · n), so the sign of dir · (right · n) reduces it
            var right = new float2(math.cos(c.Yaw), -math.sin(c.Yaw));
            float sense = math.sign(dir * math.dot(right, bestN));
            // Where the road goes on, the way of the car is turned to it and the speed kept (the far corner of a side road's mouth faces the
            // car: taking the speed toward it stopped the car there); only where nothing is free ahead is the speed taken.
            // An edge that runs along with the car (a straight road) only takes the little speed across it, as before: no weaving.
            bool faces = -math.dot(c.Vel, bestN) > FacingShare * math.length(c.Vel);
            if (faces && !FreeWay(c, ground, onMask, bestN, out _) && Beside(c, ground, onMask, bestN, out var beside))
            {
                best = beside * math.min(1f / math.max(bestLeft, dt), PastNotch / math.max(math.length(beside), 1e-3f));   // aside by the time it is there, the speed kept
                return Limit(best, TurnAccel * dt);
            }
            if (faces && FreeWay(c, ground, onMask, bestN, out float way))
            {
                float speed = math.length(c.Vel);
                float step = way * math.min(1f, dt / math.max(bestLeft, dt));
                float most = math.min(math.radians(30f), TurnAccel * dt / math.max(speed, 1f));
                best = Rotate(c.Vel, math.clamp(step, -most, most)) - c.Vel;
                float point = Wrap(math.atan2(c.Vel.x, c.Vel.y) + way - math.atan2(head.x, head.y));   // from where the car points to that way
                over = math.abs(point) - math.radians(AlignDeg); sense = math.sign(point);
                if (speed < SlowSpeed && math.all(shift == 0f))
                {
                    var aside = SideStep(c.Vel, way, dt);
                    if (OnAt(c, c.Pos + aside, c.Yaw, onMask, ground)) shift = aside;
                }
            }
            if (over > 0f)
            {
                turn = sense * math.min(over, math.radians(AlignRate) * dt);
                // about the wheel nearest the edge (it stays where it is), and only as far as no other wheel is turned off the road
                var pivot = Wheel(c, c.Pos, c.Yaw, bestWheel);
                var eased = shift;   // a wheel eased back on, above
                for (int k = 0; k < 4 && turn != 0f; k++, turn *= 0.5f)
                {
                    shift = eased + Rotate(c.Pos - pivot, turn) + pivot - c.Pos;
                    if (OnAt(c, c.Pos + shift, c.Yaw + turn, onMask, ground)) break;
                    if (k == 3) { turn = 0f; shift = eased; }
                }
            }
            return best;
        }

        /// <summary>This frame's step across the way <paramref name="v"/>, to the side of the turn <paramref name="way"/>.</summary>
        static float2 SideStep(float2 v, float way, float dt) => math.normalize(new float2(v.y, -v.x)) * (math.sign(way) * AsideSpeed * dt);

        /// <summary>
        /// The smallest turn (radians, + to the right) of the car's way that keeps its wheels (those in <paramref name="mask"/>) on for the next
        /// stretch, tried first away from the edge (<paramref name="n"/>, its inward direction); false when nothing up to 80° to either side is free (35° at speed).
        /// </summary>
        static bool FreeWay(in LearnerCar c, Func<float2, LearnerGround> ground, int mask, float2 n, out float way)
        {
            way = 0f;
            float speed = math.length(c.Vel);
            if (speed < 0.2f || mask == 0) return false;
            var v = c.Vel / speed;
            float reach = math.clamp(1.5f * speed * CushionSeconds, 1.5f, 18f);
            int parts = math.clamp((int)math.ceil(reach / EdgeStep), 3, 30);
            float first = v.y * n.x - v.x * n.y >= 0f ? 1f : -1f;   // + : the inside lies to the right of the car's way
            float widest = math.lerp(80f, 35f, math.saturate((speed - 3f) / 11f));   // at speed only a bend; what needs more is the end of the road, and the speed is taken
            for (int a = 3; a <= widest; a += a < 24 ? 3 : 8)
                for (int j = 0; j < 2; j++)
                {
                    float turn = math.radians(a) * (j == 0 ? first : -first);
                    var d = Rotate(v, turn) * reach;
                    bool free = true;
                    for (int k = 1; k <= parts && free; k++) free = OnAt(c, c.Pos + d * (k / (float)parts), c.Yaw, mask, ground);
                    if (free) { way = turn; return true; }
                }
            return false;
        }

        /// <summary>
        /// At speed: the least step aside (m, up to <see cref="NotchDeep"/>, away from the edge) from which the way the car goes is free for the next stretch. The edge
        /// of a real road has notches and steps; no bend clears one a few metres ahead at 170 km/h, and the car stood still at it (26 Dec 2026).
        /// </summary>
        static bool Beside(in LearnerCar c, Func<float2, LearnerGround> ground, int mask, float2 n, out float2 aside)
        {
            aside = 0f;
            float speed = math.length(c.Vel);
            if (speed < NotchSpeed) return false;
            var v = c.Vel / speed;
            var side = new float2(v.y, -v.x); if (math.dot(side, n) < 0f) side = -side;
            float reach = speed * CushionSeconds;
            int parts = (int)math.ceil(reach / EdgeStep);
            for (float a = 0.2f; a <= NotchDeep + 0.01f; a += 0.2f)
            {
                bool free = true;
                for (int k = 0; k <= parts && free; k++) free = OnAt(c, c.Pos + side * a + v * (reach * k / parts), c.Yaw, mask, ground);
                if (free) { aside = side * a; return true; }
            }
            return false;
        }

        static float2 Limit(float2 d, float most) { float l = math.length(d); return l > most ? d * (most / l) : d; }

        /// <summary>The inward direction of the edge at a point just past it: the mean of the directions to the probes around it that are
        /// not blocked; <paramref name="fallback"/> when none is (zero when that is zero too).</summary>
        static float2 EdgeNormal(float2 at, Func<float2, LearnerGround> ground, float2 fallback)
        {
            float2 n = 0f;
            for (int j = 0; j < EdgeProbes; j++)
            {
                float a = 2f * math.PI * j / EdgeProbes;
                var d = new float2(math.sin(a), math.cos(a));
                if (ground(at + d * EdgeRadius) != LearnerGround.Blocked) n += d;
            }
            if (math.lengthsq(n) < 1e-6f) n = fallback;
            return math.lengthsq(n) > 1e-12f ? math.normalize(n) : float2.zero;
        }

        /// <summary>
        /// Metres the leading wheels stay off blocked ground along an arc of curvature <paramref name="k"/> (forward sense, see
        /// <see cref="LearnerCar.Curvature"/>) driven in direction <paramref name="dir"/>, up to <paramref name="look"/>.
        /// <paramref name="hitSide"/>: −1 the left wheel left first, +1 the right one, 0 both or none.
        /// </summary>
        public static float FreeAlong(in LearnerCar c, Func<float2, LearnerGround> ground, float k, float dir, float look, out int hitSide)
        {
            hitSide = 0;
            float z = dir > 0f ? c.FrontAxle : c.RearAxle;
            float kp = k * dir;   // heading change per metre travelled (reversing turns the other way for the same wheel angle)
            for (int i = 1; i <= Samples; i++)
            {
                float s = look * i / Samples;
                float yaw = c.Yaw + kp * s;
                float2 p;
                if (math.abs(kp) < 1e-4f) p = c.Pos + new float2(math.sin(c.Yaw), math.cos(c.Yaw)) * (dir * s);
                else p = c.Pos + dir * new float2(math.cos(c.Yaw) - math.cos(yaw), math.sin(yaw) - math.sin(c.Yaw)) / kp;
                var f = new float2(math.sin(yaw), math.cos(yaw));
                var r = new float2(math.cos(yaw), -math.sin(yaw));
                bool left = ground(p + f * z - r * c.HalfTrack) == LearnerGround.Blocked;
                bool right = ground(p + f * z + r * c.HalfTrack) == LearnerGround.Blocked;
                if (left || right)
                {
                    hitSide = left && right ? 0 : left ? -1 : 1;
                    return look * (i - 0.5f) / Samples;
                }
            }
            return look;
        }

        /// <summary>
        /// After the sim step (<paramref name="before"/> → <paramref name="after"/>): keep every wheel that was off blocked ground on it.
        /// Changes <paramref name="after"/>'s pose, velocity and yaw rate and returns true when it held the car.
        /// </summary>
        public bool Hold(in LearnerCar before, ref LearnerCar after, Func<float2, LearnerGround> ground, float dt)
        {
            if (Out) return Outside(before, ref after, ground, dt);
            if (!Armed) return false;
            int was = 0, off = 0;
            for (int i = 0; i < 4; i++)
            {
                if (ground(Wheel(before, before.Pos, before.Yaw, i)) == LearnerGround.Blocked) continue;
                was |= 1 << i;
                if (ground(Wheel(after, after.Pos, after.Yaw, i)) == LearnerGround.Blocked) off |= 1 << i;
            }
            if (off == 0) return false;
            if (TurningRound(before) && MayStep(before, after, ground)) { Out = true; return Outside(before, ref after, ground, dt); }
            var to = after;

            // The step is cut back where the wheel reaches the edge: the position alone when the new heading is fine at the old position
            // (a car turning away from the edge keeps turning), else position and heading together.
            float dYaw = Wrap(after.Yaw - before.Yaw);
            bool keepYaw = OnAt(before, before.Pos, after.Yaw, was, ground);
            float yaw0 = keepYaw ? after.Yaw : before.Yaw, yawStep = keepYaw ? 0f : dYaw;   // the heading at a fraction f: yaw0 + yawStep · f
            float lo = 0f, hi = 1f;
            for (int k = 0; k < BisectSteps; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (OnAt(before, math.lerp(before.Pos, after.Pos, mid), yaw0 + yawStep * mid, was, ground)) lo = mid; else hi = mid;
            }
            // The edge's inward direction: the probes around each wheel that left, at the first pose past the edge.
            float2 hiPos = math.lerp(before.Pos, after.Pos, hi); float hiYaw = yaw0 + yawStep * hi;
            float2 n = float2.zero;
            for (int i = 0; i < 4; i++)
            {
                if ((off & (1 << i)) == 0) continue;
                var w = Wheel(before, hiPos, hiYaw, i);
                for (int j = 0; j < EdgeProbes; j++)
                {
                    float a = 2f * math.PI * j / EdgeProbes;
                    var d = new float2(math.sin(a), math.cos(a));
                    if (ground(w + d * EdgeRadius) != LearnerGround.Blocked) n += d;
                }
            }
            var move = after.Pos - before.Pos;
            if (math.lengthsq(n) < 1e-6f) n = math.lengthsq(move) > 1e-8f ? -move : -new float2(math.sin(after.Yaw), math.cos(after.Yaw));
            n = math.normalize(n);

            var pos = math.lerp(before.Pos, after.Pos, lo);
            float yaw = Wrap(yaw0 + yawStep * lo);
            var rest = move * (1f - lo);
            float into = math.dot(rest, n);
            if (into < 0f) rest -= into * n;
            if (math.lengthsq(rest) > 1e-8f && OnAt(before, pos + rest, yaw, was, ground)) pos += rest;   // slide along the edge
            bool turned = math.abs(Wrap(after.Yaw - yaw)) > 1e-4f;

            // A car pointing into the edge is turned along it (a kerb steers the wheel that runs along it): about the held wheel, until it
            // points at most AlignDeg into the edge, so it rolls on along the road instead of standing nose-first at the kerb.
            var fwd = new float2(math.sin(yaw), math.cos(yaw));
            float dir = math.dot(after.Vel, fwd) < -0.1f ? -1f : 1f;
            var head = fwd * dir;
            float sinMax = math.sin(math.radians(AlignDeg));
            if (-math.dot(head, n) > sinMax)
            {
                var t = head - math.dot(head, n) * n;
                t = math.lengthsq(t) > 1e-8f ? math.normalize(t) : new float2(-n.y, n.x);
                var want = t * math.sqrt(1f - sinMax * sinMax) - n * sinMax;   // the heading AlignDeg into the edge
                var wantFwd = want * dir;
                float turn = Wrap(math.atan2(wantFwd.x, wantFwd.y) - yaw);
                turn = math.clamp(turn, -2f * math.radians(AlignRate) * dt, 2f * math.radians(AlignRate) * dt);   // never a sudden swing
                int pivotWheel = math.tzcnt(off);
                var pivot = Wheel(before, pos, yaw, pivotWheel);
                float cs = math.cos(turn), sn = math.sin(turn);
                var d = pos - pivot;
                var turnedPos = pivot + new float2(d.x * cs + d.y * sn, -d.x * sn + d.y * cs);
                if (OnAt(before, turnedPos, yaw + turn, was & ~(1 << pivotWheel), ground)) { pos = turnedPos; yaw = Wrap(yaw + turn); turned = true; }
            }

            // A few millimetres inside, so float rounding of the next pose does not find the wheel just past the edge.
            if (OnAt(before, pos + n * EdgeMargin, yaw, was, ground)) pos += n * EdgeMargin;
            LastHold = math.length(after.Pos - pos);
            after.Pos = pos;
            if (turned) after.YawRate = 0f;
            after.Yaw = yaw;
            float vn = math.dot(after.Vel, n);
            if (vn < 0f)
            {
                float had = math.length(after.Vel);
                after.Vel -= vn * n;
                float left = math.length(after.Vel);
                if (left > 0.7f * had) after.Vel *= had / left;   // a glancing touch: along the edge at the speed it had
                else if (had > 0.2f)
                {
                    // A corner that faces the car: past it on the side that is free, never a stop there.
                    var held = before; held.Pos = pos; held.Yaw = yaw; held.Vel = before.Vel;
                    if (math.lengthsq(held.Vel) < 0.04f) held.Vel = new float2(math.sin(yaw), math.cos(yaw)) * had;
                    if (!FreeWay(held, ground, was, n, out float way))
                    {
                        // A notch or a step in the edge met at speed, and the road goes on beside it: past it, the car eased aside, not stopped.
                        if (Beside(held, ground, was, n, out var beside))
                        {
                            after.Pos = to.Pos + Limit(beside, PastNotch * dt); after.Yaw = to.Yaw; after.YawRate = to.YawRate; after.Vel = to.Vel;
                        }
                    }
                    else
                    {
                        float go = math.min(had, math.length(held.Vel)) * math.max(0.4f, math.cos(way));
                        after.Vel = Rotate(math.normalize(held.Vel), way) * math.max(go, math.min(had, PastSpeed));
                        var on = after.Vel * dt;
                        if (OnAt(before, after.Pos + on, yaw, was, ground)) after.Pos += on;
                        var aside = SideStep(held.Vel, way, dt);
                        if (OnAt(before, after.Pos + aside, yaw, was, ground)) after.Pos += aside;
                    }
                }
            }
            Holds++;
            // The road goes on: along it at the speed the car had, whatever the edge looks like there. (A wheel held at the edge with the steering turned away also dragged
            // the car down: 47 to 9 km/h in 2.5 s at full throttle by Digernestunnelen.)
            float speed = Braking ? math.length(to.Vel) : math.max(math.length(to.Vel), math.length(before.Vel));
            // And a car at speed held at a notch, its place cut back in every frame, stood still for up to 1.6 s with 70 km/h on the clock (27 Dec 2026): the way it makes counts as the speed does.
            // So does its direction: led round a corner of the edge its way was turned by up to 80 degrees in one frame, the car not, and it went on sideways for two seconds and came to a stop turned round.
            bool slowed = math.length(after.Vel) < Kept * speed, stands = speed > NotchSpeed && math.distance(after.Pos, before.Pos) < 0.5f * speed * dt;
            bool thrown = speed > SlowSpeed && math.dot(after.Vel, before.Vel) < ThrownCos * math.length(after.Vel) * math.length(before.Vel);
            if (speed > RoadSpeed && (slowed || stands || thrown) && AlongRoad(before.Pos, before.Vel, out var way2, out var inward2, stands ? ground : null))
            {
                float keep = SpeedOn(before.Vel, way2, speed);
                after.Pos = before.Pos + way2 * (keep * dt) + Limit(inward2, RoadIn * dt);
                if (!slowed && !thrown) return true;
                // Its place follows the road; its way and the car itself come round together, quickly but not at once.
                float most = 2f * RoadTurn * dt;
                bool back = math.dot(before.Vel, new float2(math.sin(before.Yaw), math.cos(before.Yaw))) < 0f;
                after.Vel = math.normalizesafe(speed > SlowSpeed ? Toward(before.Vel, way2, most) : way2) * keep;
                after.Yaw = Wrap(before.Yaw + math.clamp(Wrap(math.atan2(way2.x, way2.y) + (back ? math.PI : 0f) - before.Yaw), -most, most));
                after.YawRate = 0f;
            }
            return true;
        }

        /// <summary>No wheel comes off the road where it may not (<see cref="MayLeave"/>); one that is there already does not hold the car.</summary>
        bool MayStep(in LearnerCar before, in LearnerCar after, Func<float2, LearnerGround> ground)
        {
            if (MayLeave == null) return true;
            for (int i = 0; i < 4; i++)
            {
                var w = Wheel(after, after.Pos, after.Yaw, i);
                if (ground(w) == LearnerGround.Blocked && !MayLeave(w) && MayLeave(Wheel(before, before.Pos, before.Yaw, i))) return false;
            }
            return true;
        }

        /// <summary>Off the road at walking pace: no faster than <see cref="TurnSpeed"/>, not where a wheel may not go; a car half on the road that wants to drive on along it is moved in.</summary>
        bool Outside(in LearnerCar before, ref LearnerCar after, Func<float2, LearnerGround> ground, float dt)
        {
            if (!MayStep(before, after, ground)) { after.Pos = before.Pos; after.Yaw = before.Yaw; after.Vel = 0f; after.YawRate = 0f; return true; }
            float speed = math.length(after.Vel);
            if (speed <= TurnSpeed) return false;
            after.Vel *= TurnSpeed / speed;
            after.Pos = before.Pos + Limit(after.Pos - before.Pos, TurnSpeed * dt);
            int on = 0;
            for (int i = 0; i < 4; i++) if (ground(Wheel(after, after.Pos, after.Yaw, i)) != LearnerGround.Blocked) on++;
            var way = after.Vel / TurnSpeed;
            if (on >= 2 && Road != null && Road(after.Pos, way * RoadSpeed, out var along, out var inward) && math.dot(way, along) > 0.8f) after.Pos += Limit(inward, TurnSpeed * dt);
            return true;
        }

        /// <summary>An offset in the plane turned with the car by <paramref name="yaw"/> (radians, + to the right).</summary>
        static float2 Rotate(float2 d, float yaw)
        {
            float cs = math.cos(yaw), sn = math.sin(yaw);
            return new float2(d.x * cs + d.y * sn, -d.x * sn + d.y * cs);
        }

        /// <summary>Every wheel in <paramref name="mask"/> off blocked ground at the pose.</summary>
        static bool OnAt(in LearnerCar c, float2 pos, float yaw, int mask, Func<float2, LearnerGround> ground)
        {
            for (int i = 0; i < 4; i++)
                if ((mask & (1 << i)) != 0 && ground(Wheel(c, pos, yaw, i)) == LearnerGround.Blocked) return false;
            return true;
        }

        static float Wrap(float a)
        {
            a = (a + math.PI) % (2f * math.PI);
            if (a < 0f) a += 2f * math.PI;
            return a - math.PI;
        }

        // ---- the setting (the L plate on the start screen and the HUD; localStorage rally.learner; a link's &learner=) ----

        /// <summary>The stored value (localStorage <c>rally.learner</c>): "0" is off; anything else on, nothing saved too (owner 2026-12-15: on for new players).</summary>
        public static bool Parse(string stored) => stored != "0";
        public static string ToStored(bool on) => on ? "1" : "0";
        public static string Name(bool on) => on ? "ON" : "OFF";

        /// <summary>A link's <c>&amp;learner=1|0</c> (also on / off; this visit only, never written): true / false, null when absent or unknown.</summary>
        public static bool? FromQuery(string query)
        {
            var m = Regex.Match(query ?? "", @"(?:^|[?&])learner=(1|0|on|off)(?:&|$)", RegexOptions.IgnoreCase);
            if (!m.Success) return null;
            var v = m.Groups[1].Value.ToLowerInvariant();
            return v == "1" || v == "on";
        }
    }
}
