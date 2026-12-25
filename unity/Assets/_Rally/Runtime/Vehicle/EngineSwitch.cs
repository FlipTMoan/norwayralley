using Unity.Mathematics;

namespace Rally.Vehicle
{
    /// <summary>
    /// STOP ENGINE / START ENGINE (owner 2026-12-25): while the car stands still the drift button (DRIFT, Shift, gamepad B) is the
    /// ignition. A press stops the engine, the next one or the gas starts it. With it off the car is held by its handbrake, the view stays
    /// where it is turned (CameraRig.StickyLook) and the birds are heard. Pure decisions, no Unity types: CarController runs it.
    /// </summary>
    public struct EngineSwitch
    {
        /// <summary>The car stands still under this speed (m/s), for <see cref="StandSeconds"/>, the gas up.</summary>
        public const float StandSpeed = 0.4f, StandSeconds = 0.5f;

        public bool Off;
        float stood;
        bool held;

        /// <summary>What the drift button is now: the ignition (true) or the handbrake.</summary>
        public bool IsIgnition => Off || stood >= StandSeconds;

        /// <summary>The engine running, the button the handbrake (a new start, RECOVER, the start screen).</summary>
        public void Reset() { Off = false; stood = 0f; }

        /// <summary>One frame of a player at the wheel; true when the engine was started or stopped. <paramref name="frozen"/>: the countdown or a repair holds the car.</summary>
        public bool Step(ref CarInput input, float speed, bool frozen, float dt)
        {
            bool press = input.Handbrake && !held;
            held = input.Handbrake;
            if (frozen) { stood = 0f; return false; }
            bool was = Off;
            if (Off) { if (press || input.Throttle > 0.05f) { Off = false; stood = press ? StandSeconds : 0f; } }
            else
            {
                stood = math.abs(speed) < StandSpeed && input.Throttle < 0.05f ? stood + dt : 0f;
                if (press && stood >= StandSeconds) Off = true;
            }
            if (Off) { input.Throttle = 0f; input.Brake = 0f; input.Jump = false; input.Handbrake = true; }
            return Off != was;
        }
    }
}
