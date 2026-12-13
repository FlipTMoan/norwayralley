using Rally.Vehicle;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>What a roadside repair fixes.</summary>
    public enum RepairKind : byte { None, Wheel, Radiator }

    /// <summary>How the HUD shows one repair option: not needed (hidden), offered, or already used this stage.</summary>
    public enum RepairOption : byte { Hidden, Ready, Used }

    /// <summary>
    /// Roadside repairs (owner, 2026-12-08: "for flat tires, and radiator user can stop car and get options to repair 1 time
    /// each"). Stopped on a stage with a flat tyre or a leaking radiator, the driver may fit the spare wheel (fixes ONE flat)
    /// and patch the radiator (the leak, and so the overheating, stops; engine damage already done stays), each once per stage.
    /// A repair holds the car still for a few real seconds and then adds the roadside time as a penalty to the clock, so the
    /// player is not kept waiting a full minute. Pure state (no Unity types), owned and reset by <see cref="GameFlow"/>;
    /// it only edits the local car's damage, like every other damage, so rooms stay deterministic.
    /// </summary>
    public sealed class RoadsideRepair
    {
        /// <summary>Stage time a wheel change costs (penalty seconds): jack, wheel brace, spare, about a minute for a rally crew.</summary>
        public const float WheelPenaltySeconds = 60f;
        /// <summary>Stage time a radiator patch costs (penalty seconds): find the hole, seal it, top up the coolant.</summary>
        public const float RadiatorPenaltySeconds = 90f;
        /// <summary>Real seconds the car is held still while the wheel is changed.</summary>
        public const float WheelHoldSeconds = 3f;
        /// <summary>Real seconds the car is held still while the radiator is patched.</summary>
        public const float RadiatorHoldSeconds = 4f;
        /// <summary>The car counts as stopped under this speed (1 km/h, in m/s).</summary>
        public const float StoppedSpeed = 1f / 3.6f;

        /// <summary>The spare wheel has been fitted this stage.</summary>
        public bool SpareUsed { get; private set; }
        /// <summary>The radiator has been patched this stage.</summary>
        public bool PatchUsed { get; private set; }
        /// <summary>The repair under way, <see cref="RepairKind.None"/> when none.</summary>
        public RepairKind Active { get; private set; }
        /// <summary>Real seconds left of the repair under way.</summary>
        public float HoldLeft { get; private set; }
        /// <summary>True while a repair holds the car still.</summary>
        public bool Holding => Active != RepairKind.None;
        /// <summary>0..1 through the repair under way (0 when none).</summary>
        public float Progress => Active == RepairKind.None ? 0f : math.saturate(1f - HoldLeft / HoldSeconds(Active));

        public static float HoldSeconds(RepairKind k) => k == RepairKind.Wheel ? WheelHoldSeconds : k == RepairKind.Radiator ? RadiatorHoldSeconds : 0f;
        public static float PenaltySeconds(RepairKind k) => k == RepairKind.Wheel ? WheelPenaltySeconds : k == RepairKind.Radiator ? RadiatorPenaltySeconds : 0f;

        /// <summary>The line beside the tools icon while a repair is under way: what is fixed (TYRE / RADIATOR), how, and its time; "" for none.</summary>
        public static string WorkText(RepairKind k, bool charged = true) => k == RepairKind.Wheel ? "TYRE - FITTING THE SPARE WHEEL" + (charged ? $"  +{WheelPenaltySeconds:0} S" : "")
            : k == RepairKind.Radiator ? "RADIATOR - PATCHING THE LEAK" + (charged ? $"  +{RadiatorPenaltySeconds:0} S" : "") : "";

        /// <summary>A new stage, a restart or the menu: the spare and the patch are back.</summary>
        public void Reset() { SpareUsed = PatchUsed = false; Active = RepairKind.None; HoldLeft = 0f; }

        /// <summary>Stopped on a running stage, on the ground, with a car that is not wrecked, and no repair under way.</summary>
        public bool CanStop(Phase phase, float speed, bool grounded, in CarDamage d)
            => phase == Phase.Racing && Active == RepairKind.None && grounded && speed < StoppedSpeed && !d.Wrecked;

        /// <summary>How the HUD shows option <paramref name="k"/> now.</summary>
        public RepairOption Option(RepairKind k, Phase phase, float speed, bool grounded, in CarDamage d)
        {
            if (!CanStop(phase, speed, grounded, d)) return RepairOption.Hidden;
            switch (k)
            {
                case RepairKind.Wheel: return d.Flats == 0 ? RepairOption.Hidden : SpareUsed ? RepairOption.Used : RepairOption.Ready;
                case RepairKind.Radiator: return d.Radiator <= 0f ? RepairOption.Hidden : PatchUsed ? RepairOption.Used : RepairOption.Ready;
                default: return RepairOption.Hidden;
            }
        }

        /// <summary>Start repair <paramref name="k"/> if it is offered: the car is held for <see cref="HoldSeconds"/>, the option is spent.</summary>
        public bool Begin(RepairKind k, Phase phase, float speed, bool grounded, in CarDamage d)
        {
            if (Option(k, phase, speed, grounded, d) != RepairOption.Ready) return false;
            if (k == RepairKind.Wheel) SpareUsed = true; else PatchUsed = true;
            Active = k;
            HoldLeft = HoldSeconds(k);
            return true;
        }

        /// <summary>
        /// Count down the repair under way (<paramref name="dt"/> real seconds); when it is done, fix the damage, put
        /// <see cref="PenaltySeconds"/> on <paramref name="flow"/>'s clock and return what was repaired (else None).
        /// Leaving the stage (finish, retirement) drops an unfinished repair.
        /// </summary>
        public RepairKind Update(float dt, ref CarDamage d, GameFlow flow)
        {
            if (Active == RepairKind.None) return RepairKind.None;
            if (flow.Phase != Phase.Racing) { Active = RepairKind.None; HoldLeft = 0f; return RepairKind.None; }
            HoldLeft -= dt;
            if (HoldLeft > 0f) return RepairKind.None;
            var done = Active;
            Active = RepairKind.None; HoldLeft = 0f;
            Apply(done, ref d);
            flow.OnRepair(PenaltySeconds(done));
            return done;
        }

        /// <summary>
        /// The fix itself. Wheel: the first flat in wheel order (front-left, front-right, rear-left, rear-right), so a front
        /// flat, which pulls the steering hardest, goes first; returns that wheel. Radiator: the leak to 0; returns -1.
        /// </summary>
        public static int Apply(RepairKind k, ref CarDamage d)
        {
            if (k == RepairKind.Wheel && d.Flats != 0)
            {
                int wheel = math.tzcnt(d.Flats);
                d.Flats &= ~(1 << wheel);
                return wheel;
            }
            if (k == RepairKind.Radiator) d.Radiator = 0f;
            return -1;
        }
    }
}
