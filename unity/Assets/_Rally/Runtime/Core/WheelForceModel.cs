using System;

namespace Rally.Core
{
    /// <summary>SETTINGS > CONTROLS > WHEEL FORCE: how strongly the steering wheel pushes back (localStorage <c>rally.wheelforce</c>).</summary>
    public enum WheelForceLevel : byte { Off, Light, Normal, Strong }

    /// <summary>What the car does this frame, as the wheel should feel it (filled by GameController.WheelForce from the car's state).</summary>
    public struct WheelForceInput
    {
        /// <summary>Racing (or free driving) and not paused: the forces are on. False: the wheel only recentres (start screen, countdown, a reset).</summary>
        public bool Driving;
        /// <summary>The car's speed (m/s).</summary>
        public float Speed;
        /// <summary>
        /// The front tyres' slip angle (rad): the angle between where the front wheels point and where they travel, as CarSim's two-axle
        /// model works it out (<c>atan2(vR + a·yawRate, vF) − steerAngle</c>). Negative in a right-hand bend (the path lags the wheels).
        /// </summary>
        public float FrontSlip;
        /// <summary>The ground under the car: how rough it feels and how much the tyres can pull back.</summary>
        public Surface Surface;
        /// <summary>All wheels off the ground: the wheel goes light.</summary>
        public bool Airborne;
        /// <summary>A knock this frame, −1..1 (sign: + kicks the wheel to the right): a wall, a hard landing, a kerb under one front wheel.</summary>
        public float Jolt;
    }

    /// <summary>What to send to the wheel: its built-in centring spring (0..1 of its strength) and a constant force (−1..1, + pulls the wheel right).</summary>
    public struct WheelForceOutput
    {
        public float Spring, Force;
    }

    /// <summary>
    /// Force feedback for a steering wheel (owner 2026-12-13: "the steering wheel should have force feedback and recentering";
    /// tasks/plan_20261213_wheel_force.md). Pure, so EditMode tests cover it (WheelForceModelTests); the bytes for the wheel are made
    /// in Plugins/WebGL/ffb.jslib. Reads the car, never changes it:
    /// <list type="bullet">
    /// <item>a centring spring (the wheel's own spring) light when parked, firm at speed;</item>
    /// <item>the self-aligning torque of the front tyres: grows with their slip angle up to the tyres' peak and fades past it, so the
    /// wheel goes light when the fronts slide; less on loose ground, little on ice;</item>
    /// <item>surface texture: a small, speed-dependent shake on gravel and off road, none on asphalt;</item>
    /// <item>short jolts (walls, landings, kerbs) that die away in ~0.1 s;</item>
    /// <item>when not driving or stopped: no pull, a moderate spring takes the wheel back to straight.</item>
    /// </list>
    /// Everything is clamped to the level's caps (at most 60 % of the wheel's force at STRONG) and smoothed.
    /// </summary>
    public sealed class WheelForceModel
    {
        /// <summary>The spring left on whenever the game is not driving the wheel (paused, hidden tab, page closed, recentre).</summary>
        public const float SafeSpring = 0.3f;
        /// <summary>The slip angle (rad) at which the fronts' aligning torque peaks on asphalt; loose ground peaks later.</summary>
        public const float PeakSlip = 0.09f;
        /// <summary>Below this speed (m/s) the car counts as stopped and the wheel is recentred.</summary>
        public const float StoppedSpeed = 0.5f;
        const float SpringTau = 0.25f, AlignTau = 0.04f, JoltTau = 0.08f, PullTau = 0.1f;

        float spring = SafeSpring, align, jolt, phase;

        /// <summary>Largest constant force per level (share of the wheel's maximum).</summary>
        public static float ForceCap(WheelForceLevel l) => l == WheelForceLevel.Light ? 0.25f : l == WheelForceLevel.Normal ? 0.4f : l == WheelForceLevel.Strong ? 0.6f : 0f;
        /// <summary>Largest centring spring per level (share of the wheel's spring).</summary>
        public static float SpringCap(WheelForceLevel l) => l == WheelForceLevel.Light ? 0.3f : l == WheelForceLevel.Normal ? 0.45f : l == WheelForceLevel.Strong ? 0.6f : 0f;

        /// <summary>How rough a surface feels (0 smooth … 1 rough) and how much aligning torque its grip gives (asphalt 1).</summary>
        public static void SurfaceFeel(Surface s, out float texture, out float align, out float peak)
        {
            switch (s)
            {
                case Surface.Gravel: texture = 0.5f; align = 0.75f; peak = PeakSlip * 1.4f; return;
                case Surface.Offroad: texture = 1f; align = 0.6f; peak = PeakSlip * 1.6f; return;
                case Surface.Water: texture = 0.3f; align = 0.4f; peak = PeakSlip * 1.6f; return;
                case Surface.Ice: texture = 0f; align = 0.15f; peak = PeakSlip; return;
                case Surface.SnowyIce: texture = 0.15f; align = 0.25f; peak = PeakSlip; return;
                default: texture = 0f; align = 1f; peak = PeakSlip; return;
            }
        }

        /// <summary>The aligning torque's shape (−1..1): x·e^((1−x²)/2) of x = slip / peak, 1 at the peak, ~0.45 at twice it, ~0 at 3×.</summary>
        public static float AlignShape(float slip, float peak)
        {
            float x = Math.Abs(slip) / Math.Max(1e-4f, peak);
            float v = x * MathF.Exp(0.5f * (1f - x * x));
            return slip < 0f ? -v : v;
        }

        /// <summary>The spring while driving, before the level's cap: 0.15 parked to 1 from ~90 km/h.</summary>
        public static float DrivingSpring(float speed)
        {
            float t = Math.Clamp(speed / 25f, 0f, 1f);
            return 0.15f + 0.85f * t * t * (3f - 2f * t);
        }

        /// <summary>A stage reset or a new car: back to the recentring state at once.</summary>
        public void Reset() { spring = SafeSpring; align = 0f; jolt = 0f; }

        /// <summary>One frame (<paramref name="dt"/> seconds of game time; 0 while paused).</summary>
        public WheelForceOutput Step(in WheelForceInput i, WheelForceLevel level, float dt)
        {
            if (level == WheelForceLevel.Off) { Reset(); return new WheelForceOutput { Spring = 0f, Force = 0f }; }
            dt = Math.Max(0f, dt);
            float forceCap = ForceCap(level), springCap = SpringCap(level);
            bool pulling = i.Driving && i.Speed >= StoppedSpeed;
            SurfaceFeel(i.Surface, out float texture, out float alignGain, out float peak);

            // The spring: the wheel's own centring, firmer with speed; stopped or not driving, a moderate recentre.
            float springTarget = !pulling ? SafeSpring : i.Airborne ? 0.1f * springCap : DrivingSpring(i.Speed) * springCap;
            spring = Ease(spring, springTarget, SpringTau, dt);

            // The fronts' aligning torque: as the slip, faded in from walking pace (slip angles mean little below ~2 m/s).
            float fade = Smooth(2f, 10f, i.Speed);
            float alignTarget = pulling && !i.Airborne ? AlignShape(i.FrontSlip, peak) * alignGain * fade * forceCap : 0f;
            align = Ease(align, alignTarget, pulling ? AlignTau : PullTau, dt);

            // Texture: two sines whose rate grows with speed, scaled by the ground's roughness.
            phase = (phase + dt * MathF.Min(18f, 6f + 0.4f * i.Speed) * 2f * MathF.PI) % (2000f * MathF.PI);
            float shake = pulling && !i.Airborne ? texture * 0.15f * forceCap * Smooth(1f, 15f, i.Speed) * (0.6f * MathF.Sin(phase) + 0.4f * MathF.Sin(1.73f * phase + 1f)) : 0f;

            // Jolts: the strongest knock wins, then dies away.
            jolt *= MathF.Exp(-dt / JoltTau);
            float j = i.Driving ? Math.Clamp(i.Jolt, -1f, 1f) * 0.6f * forceCap : 0f;
            if (Math.Abs(j) > Math.Abs(jolt)) jolt = j;

            float force = Math.Clamp(align + shake + jolt, -forceCap, forceCap);
            return new WheelForceOutput { Spring = Math.Clamp(spring, 0f, Math.Max(springCap, SafeSpring)), Force = force };
        }

        static float Ease(float v, float target, float tau, float dt) => dt <= 0f ? v : target + (v - target) * MathF.Exp(-dt / tau);

        static float Smooth(float a, float b, float x)
        {
            float t = Math.Clamp((x - a) / (b - a), 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        public static string Name(WheelForceLevel l) => l.ToString().ToUpperInvariant();

        /// <summary>The stored choice (localStorage <c>rally.wheelforce</c>): off / light / normal / strong; anything else is NORMAL.</summary>
        public static WheelForceLevel Parse(string s)
        {
            switch ((s ?? "").Trim().ToLowerInvariant())
            {
                case "off": return WheelForceLevel.Off;
                case "light": return WheelForceLevel.Light;
                case "strong": return WheelForceLevel.Strong;
                default: return WheelForceLevel.Normal;
            }
        }

        public static string ToStored(WheelForceLevel l) => l.ToString().ToLowerInvariant();

        /// <summary>The next level up (+1) or down (−1), wrapping.</summary>
        public static WheelForceLevel Next(WheelForceLevel l, int dir) => (WheelForceLevel)((((int)l + dir) % 4 + 4) % 4);
    }
}
