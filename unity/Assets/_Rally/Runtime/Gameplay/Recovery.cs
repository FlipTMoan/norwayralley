using System;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// TO ROAD (owner 2026-12-10, after coastlinedrive.com; named RECOVER until 2026-12-25): the car put back on the nearest drivable road after a crash, stuck
    /// off the road or in water. Pure decisions, no Unity types: where it goes (<see cref="Pose"/>), when it may
    /// (<see cref="Allowed"/>), and what it costs on a timed stage (<see cref="PenaltySeconds"/>, GameFlow.OnRecover).
    /// </summary>
    public static class Recovery
    {
        /// <summary>Stage time a recovery costs (racing on a stage; free drive is free), so it is never a shortcut.</summary>
        public const float PenaltySeconds = 5f;
        /// <summary>Seconds after a recovery in which nothing damages the car (it may be put next to a post or a rock).</summary>
        public const float ShieldSeconds = 2f;
        /// <summary>Seconds between two recoveries (held keys and double taps do not stack penalties).</summary>
        public const float CooldownSeconds = 2f;
        /// <summary>How far (m) the road graph is searched for a road around the car or the stage line's nearest point.</summary>
        public const double SearchRadius = 150;

        /// <summary>
        /// Where the car goes on a road: <paramref name="centre"/> and <paramref name="tangent"/> on the road's centre line (east,
        /// north), <paramref name="half"/> its half width. The direction is the tangent turned to agree with
        /// <paramref name="guide"/> (the stage line's direction on a stage, else the car's last heading on a road); the car sits
        /// in the middle of the right-hand lane of a two-lane road (Norway drives on the right), on the centre of a one-lane one.
        /// </summary>
        public static (double2 Pos, double2 Dir) Pose(double2 centre, double2 tangent, float half, double2 guide)
        {
            double l = math.length(tangent);
            var dir = l > 1e-9 ? tangent / l : new double2(0, 1);
            if (math.dot(dir, guide) < 0) dir = -dir;
            var right = new double2(dir.y, -dir.x);   // CarSim.Right: the car's right of its forward (sin, cos)
            double offset = RoadConstants.IsTwoLane(half) ? half * 0.5 : 0;
            return (centre + right * offset, dir);
        }

        /// <summary>A stage recovery never puts the car further along the stage than this (m) past where it last drove on it.</summary>
        public const float StageSlack = 30f;

        /// <summary>
        /// Where on a stage line the car goes: the nearest point (<paramref name="nearestS"/>), but no further along than
        /// <paramref name="bestS"/> (the furthest point reached on the stage road) + <see cref="StageSlack"/>, so cutting a hairpin
        /// across country and recovering is not a shortcut.
        /// </summary>
        public static float StageS(float nearestS, float bestS) => math.min(nearestS, bestS + StageSlack);

        /// <summary>The car's yaw (CarSim's sense: forward = (sin, cos)) for a direction.</summary>
        public static float Yaw(double2 dir) => (float)math.atan2(dir.x, dir.y);

        /// <summary>
        /// Why a recovery is refused now, null when it is allowed: only while racing, not during a roadside repair or a LOADING
        /// AHEAD hold (the car is held still on purpose), not within <see cref="CooldownSeconds"/> of the last one.
        /// </summary>
        public static string Refusal(Phase phase, bool repairing, bool held, float sinceLast)
        {
            if (phase != Phase.Racing) return phase == Phase.Countdown ? "WAIT FOR THE START" : "WORKS WHILE DRIVING";
            if (repairing) return "REPAIR UNDER WAY";
            if (held) return "LOADING AHEAD - CAR HELD";
            if (sinceLast < CooldownSeconds) return "";   // silently ignored: a double tap
            return null;
        }

        public static bool Allowed(Phase phase, bool repairing, bool held, float sinceLast) => Refusal(phase, repairing, held, sinceLast) == null;
    }

    /// <summary>
    /// LEARNER at a road's end (28 Dec 2026: with the gas held and nobody steering the car crept over the end at 5 km/h and stood in the reeds of a harbour for good): after <see cref="Seconds"/> s at a standstill with the
    /// gas down, no steering, and no road ahead, a wall ahead or a wheel off it, it is turned round, not twice within <see cref="Again"/> s. A driver who steers turns it himself; one who steered off the
    /// road may creep on there. A car nobody steered for the last 3 s creeps over the end by itself (28 Dec 2026, Oslo: far out on the grass): that one is turned too.
    /// </summary>
    public sealed class DeadEnd
    {
        /// <summary><see cref="Creep"/>: a little over LEARNER's 5 km/h off the road (m/s).</summary>
        public const float Seconds = 3f, Pace = 0.6f, Creep = 1.8f, Again = 20f;
        float stood, rest, handsOff = Seconds;
        bool own;   // the driver steered it off the road, or steers there: it may creep on

        /// <summary>A route farther away than this (m) is no place to be put on: the car is turned where it stands, if the road there leads out (a jump of 400 m at a harbour; 28 Dec 2026).</summary>
        public const float RouteNear = 100f;

        /// <summary>One frame; true once, when the car is to be turned round. <paramref name="goesOn"/> is asked only for a slow car with the gas down.</summary>
        public bool Update(float dt, bool learner, float speed, float throttle, float brake, bool steered, Func<bool> goesOn)
        {
            rest -= dt; handsOff = steered ? 0f : handsOff + dt;
            if (speed > Creep) own = false;
            if (!learner || rest > 0f || speed > Creep || throttle < 0.5f || brake > 0.1f) { stood = 0f; return false; }
            if (goesOn()) { own = false; stood = 0f; return false; }
            own |= handsOff < Seconds;
            if (steered || own && speed > Pace) { stood = 0f; return false; }
            if ((stood += dt) < Seconds) return false;
            stood = 0f; rest = Again; return true;
        }
    }

    /// <summary>
    /// When to suggest TO ROAD ("STUCK? BACK TO THE ROAD (BACKSPACE)" and its button shown): racing, off the road or in water, and under
    /// <see cref="StuckSpeed"/> for <see cref="StuckSeconds"/> s. Moving faster than <see cref="MovingSpeed"/>, back on the road
    /// or not racing clears it. (The car sim keeps the car on its wheels, so there is no roof case to watch.)
    /// </summary>
    public sealed class RecoverHint
    {
        public const float StuckSpeed = 1.5f, MovingSpeed = 3f, StuckSeconds = 4f;
        /// <summary>Water deeper than this (m) counts as stuck even on a road (a flooded ford, a ferry ramp).</summary>
        public const float WaterDepth = 0.3f;
        float stuck;
        public bool Show { get; private set; }

        /// <summary>One frame; returns <see cref="Show"/>.</summary>
        public bool Update(float dt, bool racing, bool onRoad, float waterDepth, float speed)
        {
            bool off = !onRoad || waterDepth > WaterDepth;
            if (!racing || !off || speed > MovingSpeed) { stuck = 0f; Show = false; return false; }
            if (speed < StuckSpeed) stuck += dt;
            Show = stuck >= StuckSeconds;
            return Show;
        }

        public void Clear() { stuck = 0f; Show = false; }
    }
}
