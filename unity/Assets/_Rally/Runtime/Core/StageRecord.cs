using System;

namespace Rally.Core
{
    /// <summary>
    /// What the time card at the finish shows of a run (owner 2026-12-22): the clock with penalties about every 2 km ("the times should be
    /// about every 2km"), the top speed and the metres driven. The stage is cut in equal parts, so a route always has the same splits; a short
    /// one has none, a very long one at most <see cref="Most"/>. A split not driven past in order (a link that starts further on) stays NaN. Pure.
    /// </summary>
    public sealed class StageRecord
    {
        public const float Every = 2000f;
        public const int Most = 100;
        /// <summary>The clock (s) at each split; empty until the stage's length is known.</summary>
        public float[] Splits = Array.Empty<float>();
        public float TopKmh, Metres;
        float length;

        public void Clear() { Splits = Array.Empty<float>(); TopKmh = Metres = length = 0f; }

        /// <summary>How many splits a stage of <paramref name="metres"/> has before its finish.</summary>
        public static int CountFor(float metres) => Math.Min(Most, Math.Max(1, (int)Math.Round(metres / Every)) - 1);

        /// <summary>Metres along the stage of split <paramref name="i"/>.</summary>
        public static float At(int i, float metres) => metres * (i + 1) / (CountFor(metres) + 1);

        /// <summary>One frame: the car at <paramref name="s"/> m of <paramref name="metres"/>, the clock, its speed.</summary>
        public void Step(float s, float metres, float clock, float speed, float dt)
        {
            TopKmh = Math.Max(TopKmh, speed * 3.6f);
            Metres += speed * dt;
            if (!(metres > 0f) || float.IsInfinity(metres)) return;
            if (metres != length)
            {
                length = metres;
                Splits = new float[CountFor(metres)];
                for (int i = 0; i < Splits.Length; i++) Splits[i] = float.NaN;
            }
            float part = metres / (Splits.Length + 1);
            int k = (int)(s / part) - 1;
            if (k >= 0 && k < Splits.Length && float.IsNaN(Splits[k])) Splits[k] = clock;
        }

        /// <summary>"+2.63", "-0.50", "+1:02.63"; "-" where either time is missing.</summary>
        public static string Gap(double seconds)
        {
            if (double.IsNaN(seconds)) return "–";
            double a = Math.Round(Math.Abs(seconds), 2);
            string sign = seconds < 0 && a > 0 ? "−" : "+";
            int m = (int)(a / 60);
            return m > 0 ? FormattableString.Invariant($"{sign}{m}:{a - m * 60:00.00}") : FormattableString.Invariant($"{sign}{a:0.00}");
        }
    }
}
