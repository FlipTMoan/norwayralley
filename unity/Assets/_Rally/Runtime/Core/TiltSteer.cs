using System;
using System.Text.RegularExpressions;

namespace Rally.Core
{
    /// <summary>
    /// Tilt steering on phones (owner 2026-12-13, tasks/plan_20261213_tilt_steering.md; SETTINGS > STEERING: TILT): the
    /// browser's device orientation (beta, gamma in degrees, W3C DeviceOrientationEvent) and the screen's rotation become a
    /// steer value −1..1 for the car (+1 = right, as <c>Vehicle.CarInput.Steer</c>). The roll is the tilt of the screen's
    /// horizontal axis below the horizon (asin of gravity along it), so the same code serves portrait, both landscapes and
    /// any pitch the phone is held at. Neutral is the first reading after <see cref="Recentre"/> (the race start, a tap on
    /// the speedometer); a small deadzone, linear to full lock at <see cref="FullLockDeg"/>, and a short first-order
    /// smoothing (~33 ms) against sensor jitter. Pure, so EditMode tests cover it (TiltSteerTests).
    /// </summary>
    public sealed class TiltSteer
    {
        public const float DeadzoneDeg = 2f, FullLockDeg = 25f, SmoothRate = 30f;

        float neutral, shown = float.NaN;
        bool centred;

        /// <summary>The neutral roll in use (degrees); meaningful once <see cref="Centred"/>.</summary>
        public float Neutral => neutral;
        public bool Centred => centred;

        /// <summary>The next reading becomes the neutral (how the phone is held now).</summary>
        public void Recentre() { centred = false; shown = float.NaN; }

        /// <summary>
        /// Roll in degrees, + when the screen's right edge is lower than its left. <paramref name="screenAngle"/> is
        /// screen.orientation.angle (0 portrait, 90 landscape with the device's top to the left, 270 top to the right, 180
        /// upside down; window.orientation's −90 = 270).
        /// </summary>
        public static float RollDeg(float betaDeg, float gammaDeg, float screenAngle)
        {
            double b = betaDeg * Math.PI / 180.0, g = gammaDeg * Math.PI / 180.0, a = screenAngle * Math.PI / 180.0;
            // "Up" in device axes (x right, y top, z out of the screen) for R = Rz(alpha) Rx(beta) Ry(gamma):
            // (−cos b sin g, sin b, cos b cos g). The screen's right axis in device axes: (cos a, −sin a, 0).
            double upAlongRight = -Math.Cos(b) * Math.Sin(g) * Math.Cos(a) - Math.Sin(b) * Math.Sin(a);
            return (float)(Math.Asin(Math.Clamp(-upAlongRight, -1.0, 1.0)) * 180.0 / Math.PI);
        }

        /// <summary>Roll from neutral (degrees) → steer −1..1: zero inside the deadzone, then linear to full lock, clamped.</summary>
        public static float Map(float rollFromNeutralDeg)
        {
            float m = Math.Abs(rollFromNeutralDeg);
            if (!(m > DeadzoneDeg)) return 0f;
            float s = Math.Min(1f, (m - DeadzoneDeg) / (FullLockDeg - DeadzoneDeg));
            return rollFromNeutralDeg < 0f ? -s : s;
        }

        /// <summary>One reading: the steer value, smoothed. The first reading after a re-centre sets the neutral (and steers 0).</summary>
        public float Update(float rollDeg, float dt)
        {
            if (!centred) { neutral = rollDeg; centred = true; }
            float target = Map(rollDeg - neutral);
            shown = float.IsNaN(shown) ? target : target + (shown - target) * (float)Math.Exp(-SmoothRate * Math.Max(0f, dt));
            return shown;
        }

        /// <summary>The SETTINGS choice (localStorage <c>rally.steer</c>): true = TILT, false = BUTTONS; without one TILT on a phone or tablet (owner 2026-12-24:
        /// "let tilt be default on mobile"), BUTTONS elsewhere.</summary>
        public static bool Parse(string stored, bool phone) => stored == "tilt" || phone && stored != "buttons";
        public static string ToStored(bool tilt) => tilt ? "tilt" : "buttons";
        public static string Name(bool tilt) => tilt ? "TILT" : "BUTTONS";

        /// <summary>A link's <c>&amp;steer=tilt|buttons</c> (this visit, never written): true / false, null when absent or unknown.</summary>
        public static bool? FromQuery(string query)
        {
            var m = Regex.Match(query ?? "", @"(?:^|[?&])steer=(tilt|buttons)(?:&|$)");
            return m.Success ? m.Groups[1].Value == "tilt" : (bool?)null;
        }
    }
}
