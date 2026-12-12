using System;

namespace Rally.Core
{
    /// <summary>
    /// The analogue speedometer on the HUD (owner 2026-12-12, tasks/plan_20261212_speedo.md): the scale, where a value sits on
    /// the 270° sweep, the needle's easing and the SETTINGS choice (DIAL / DIGITAL, localStorage <c>rally.speedo</c>).
    /// Pure, so the view (UI/SpeedDialView) only draws.
    /// </summary>
    public static class SpeedDial
    {
        /// <summary>The sweep: 0 at the lower left (−135° from straight up), the scale's end at the lower right (+135°).</summary>
        public const float StartDeg = -135f, SweepDeg = 270f;

        /// <summary>The scale's end for a car: the next 20 km/h above its top speed with 5 % to spare, 120..300 (225 → 240, 260 → 280).</summary>
        public static int ScaleMax(float topSpeedKmh)
        {
            if (!(topSpeedKmh > 0f)) return 240;
            int max = (int)Math.Ceiling(topSpeedKmh * 1.05f / 20f) * 20;
            return Math.Clamp(max, 120, 300);
        }

        /// <summary>Km/h between numbers: 20, or 40 when there would be more than 13 (past 240) or the dial is the small touch one.</summary>
        public static int LabelStep(int max, bool compact) => compact || max > 240 ? 40 : 20;

        /// <summary>Km/h between ticks: 10, or 5 on a short scale.</summary>
        public static int MinorStep(int max) => max < 160 ? 5 : 10;

        /// <summary>Degrees from straight up, clockwise, for <paramref name="kmh"/> on a 0..<paramref name="max"/> scale (clamped; a little past the end like a real needle on its stop).</summary>
        public static float AngleDeg(float kmh, int max)
        {
            float f = max > 0 ? kmh / max : 0f;
            return StartDeg + SweepDeg * Math.Clamp(f, 0f, 1.02f);
        }

        /// <summary>The needle eased toward <paramref name="target"/> (first order, <paramref name="rate"/> per second): smooth, never past it, frame-rate independent.</summary>
        public static float Ease(float shown, float target, float dt, float rate = 10f)
        {
            if (float.IsNaN(shown)) return target;
            return target + (shown - target) * (float)Math.Exp(-rate * Math.Max(0f, dt));
        }

        /// <summary>The SETTINGS choice: true = the analogue dial (the default), false = the digital row.</summary>
        public static bool ParseDial(string stored) => stored != "digital";
        public static string ToStored(bool dial) => dial ? "dial" : "digital";
        public static string Name(bool dial) => dial ? "DIAL" : "DIGITAL";
    }
}
