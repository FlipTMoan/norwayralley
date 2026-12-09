namespace Rally.Core
{
    /// <summary>
    /// When the minimised LOG bar shows (owner 2026-12-09): always outside a run (start screen, loading); while driving
    /// only when loading falls behind (the road ahead not ready, the car held, or the world well short of loaded) for
    /// <see cref="ShowAfter"/> s, and it goes away again once loading has kept up for <see cref="HideAfter"/> s.
    /// </summary>
    public static class LogBarRule
    {
        public const float ShowAfter = 1f, HideAfter = 3f;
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
            if (lagging) return shown || lagFor >= ShowAfter;
            return shown && okFor < HideAfter;
        }

        public static bool Lagging(float worldFraction, bool roadAheadBehind, bool held) =>
            held || roadAheadBehind || worldFraction < BehindFraction;
    }
}
