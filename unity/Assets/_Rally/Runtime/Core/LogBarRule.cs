namespace Rally.Core
{
    /// <summary>
    /// When the minimised LOG bar shows (owner 2026-12-09): always while loading; on the start screen before START ENGINE
    /// only when there are warnings to read (owner 2026-12-21: nothing is loading then, see <see cref="ShownBeforeStart"/>); while driving
    /// only when loading falls behind (the road ahead not ready, the car held, or the world well short of loaded) for
    /// <see cref="ShowAfter"/> s, and it goes away again once loading has kept up for <see cref="HideAfter"/> s.
    /// </summary>
    public static class LogBarRule
    {
        public const float ShowAfter = 1f, HideAfter = 3f;
        /// <summary>While driving the bar is up this long at most for one spell of loading behind (owner 2026-12-22).</summary>
        public const float DrivingMax = 5f;
        /// <summary>World loading under this counts as falling behind while driving.</summary>
        public const float BehindFraction = 0.9f;

        /// <param name="shown">Shown last frame.</param>
        /// <param name="driving">A run is going (racing).</param>
        /// <param name="lagging">Loading is behind right now.</param>
        /// <param name="lagFor">Seconds loading has been behind without a break.</param>
        /// <param name="okFor">Seconds loading has kept up without a break.</param>
        public static bool Shown(bool shown, bool driving, bool lagging, float lagFor, float okFor)
        {
            if (!driving) return true;
            if (lagging) return lagFor < DrivingMax && (shown || lagFor >= ShowAfter);
            return shown && okFor < HideAfter;
        }

        /// <summary>Waiting for START ENGINE (nothing loading): the bar only when the log has new warnings.</summary>
        public static bool ShownBeforeStart(int newWarnings) => newWarnings > 0;

        public static bool Lagging(float worldFraction, bool roadAheadBehind, bool held) =>
            held || roadAheadBehind || worldFraction < BehindFraction;
    }
}
