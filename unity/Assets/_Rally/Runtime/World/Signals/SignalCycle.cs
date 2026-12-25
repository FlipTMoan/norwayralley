using Rally.Geo;

namespace Rally.World
{
    /// <summary>What a signal head shows: off, the four Norwegian phases, or one half of a flash.</summary>
    public enum SignalState : byte { Dark, Red, RedAmber, Green, Amber, FlashOn, FlashOff }

    /// <summary>
    /// The simulated signal timing (NVDB has none). Every controller (a junction's plants joined by
    /// <see cref="SignalPlacement"/>) runs one fixed cycle of <see cref="Cycle"/> s from its own deterministic offset
    /// (<see cref="Offset"/>, from its id), so all its heads switch together: per group red+amber <see cref="RedAmber"/> s, green
    /// <see cref="Green"/> s, amber <see cref="Amber"/> s, then red. The two conflicting groups of a crossing run half a cycle
    /// apart, so one is red for the other's whole red+amber, green and amber, with <see cref="AllRed"/> s of all-red between.
    /// Pedestrian heads are green while the vehicle group they walk beside is green, red otherwise. The temporary lights of a roadworks
    /// site run the same phases on their own <see cref="SignalTiming"/> (<see cref="TrafficPlant.Timing"/>). Pure (tests).
    /// </summary>
    public static class SignalCycle
    {
        public const float Cycle = 50f, RedAmber = 1.5f, Green = 18f, Amber = 3f;
        public const float AllRed = Cycle / 2 - RedAmber - Green - Amber;
        /// <summary>A flashing head is on for the first half of each period.</summary>
        public const float FlashPeriod = 1f;
        /// <summary>Red for less than this after the amber is not "running a red" yet.</summary>
        public const float Grace = 0.5f;
        /// <summary>Every dark plant's red flash on (the preview tool's tunnel shots; a debug switch), as if each had <see cref="TrafficPlant.Flashing"/>.</summary>
        public static bool FlashAllDark;

        /// <summary>The plant's place in the cycle (0 ≤ offset &lt; <see cref="Cycle"/>), the same on every machine for one id.</summary>
        public static float Offset(long plantId)
        {
            ulong h = (ulong)plantId * 0x9E3779B97F4A7C15UL;
            h ^= h >> 29; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 32;
            return (float)(h % 5000UL) / 5000f * Cycle;
        }

        /// <summary>Seconds into group <paramref name="group"/>'s own cycle (0 = its red+amber starts).</summary>
        public static double Phase(float offset, int group, double t) => Phase(offset, group, t, SignalTiming.Junction);
        public static double Phase(float offset, int group, double t, in SignalTiming k)
        {
            double p = (t + offset - group * (k.Cycle / 2)) % k.Cycle;
            return p < 0 ? p + k.Cycle : p;
        }

        public static SignalState Vehicle(float offset, int group, double t) => Vehicle(offset, group, t, SignalTiming.Junction);
        public static SignalState Vehicle(TrafficPlant plant, int group, double t) => Vehicle(plant.Offset, group, t, plant.Timing);
        public static SignalState Vehicle(float offset, int group, double t, in SignalTiming k)
        {
            double p = Phase(offset, group, t, k);
            return p < RedAmber ? SignalState.RedAmber : p < RedAmber + k.Green ? SignalState.Green : p < RedAmber + k.Green + Amber ? SignalState.Amber : SignalState.Red;
        }

        /// <summary>Seconds the group has shown red (after its amber); negative when it is not red.</summary>
        public static double SinceRed(TrafficPlant plant, int group, double t)
        {
            double p = Phase(plant.Offset, group, t, plant.Timing) - (RedAmber + plant.Timing.Green + Amber);
            return p >= 0 ? p : -1;
        }

        public static SignalState Pedestrian(float offset, int group, double t)
            => Vehicle(offset, group, t) == SignalState.Green ? SignalState.Green : SignalState.Red;

        public static SignalState Flash(float offset, double t)
        {
            double p = (t + offset) % FlashPeriod;
            if (p < 0) p += FlashPeriod;
            return p < FlashPeriod / 2 ? SignalState.FlashOn : SignalState.FlashOff;
        }

        /// <summary>What <paramref name="head"/> of <paramref name="plant"/> shows at time <paramref name="t"/> (s).</summary>
        public static SignalState HeadState(TrafficPlant plant, PlacedHead head, double t)
        {
            if (head.Kind == SignalHeadKind.AmberFlash) return Flash(plant.Offset, t);
            switch (plant.Kind)
            {
                case PlantKind.Cycle:
                    switch (head.Kind)
                    {
                        case SignalHeadKind.Main: case SignalHeadKind.ArrowLeft: case SignalHeadKind.ArrowStraight: case SignalHeadKind.ArrowRight: case SignalHeadKind.Bicycle:
                            return Vehicle(plant, head.Group, t);
                        case SignalHeadKind.Pedestrian:
                            return Pedestrian(plant.Offset, head.Group, t);
                    }
                    return SignalState.Dark;
                case PlantKind.Dark:
                    return (plant.Flashing || FlashAllDark) && (head.Kind == SignalHeadKind.RedFlash || head.Kind == SignalHeadKind.Main) ? Flash(plant.Offset, t) : SignalState.Dark;
            }
            return SignalState.Dark;
        }

        /// <summary>
        /// Must a car stop at a line of group <paramref name="group"/> now? Red (after <paramref name="grace"/> s of it) and
        /// red+amber (in Norway also "stop") in a cycling plant; any time while a dark plant's red flash is on.
        /// </summary>
        public static bool MustStop(TrafficPlant plant, int group, double t, double grace = Grace)
        {
            if (plant.Kind == PlantKind.Dark) return plant.Flashing || FlashAllDark;
            if (plant.Kind != PlantKind.Cycle) return false;
            var s = Vehicle(plant, group, t);
            return s == SignalState.RedAmber || s == SignalState.Red && SinceRed(plant, group, t) >= grace;
        }
    }
    /// <summary>A controller's cycle and green (s) for its two groups, half a cycle apart; red+amber and amber are the same everywhere.</summary>
    public readonly struct SignalTiming
    {
        public readonly float Cycle, Green;
        public SignalTiming(float cycle, float green) { Cycle = cycle; Green = green; }
        public static readonly SignalTiming Junction = new SignalTiming(SignalCycle.Cycle, SignalCycle.Green);
        /// <summary>One direction at a time through one lane: <paramref name="clearing"/> s of red both ways after each amber.</summary>
        public static SignalTiming Shuttle(float green, float clearing) => new SignalTiming(2 * (SignalCycle.RedAmber + green + SignalCycle.Amber + clearing), green);
        /// <summary>Seconds of red both ways between one group's amber and the other's red+amber.</summary>
        public float AllRed => Cycle / 2 - SignalCycle.RedAmber - Green - SignalCycle.Amber;
    }
}
