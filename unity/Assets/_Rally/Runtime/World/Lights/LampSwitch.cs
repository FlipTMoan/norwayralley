using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// When the street lights are on (plan_20261209_seasons_daylight_weather §2.3), pure so it is table-tested. A photocell
    /// says "dark" when the apparent sun is below <see cref="SunBelowDeg"/> or the scene is darker than <see cref="EvBelow"/>
    /// (a clear sky reaches EV 8 with the sun about 0.7° up; an overcast sky earlier). The global glow
    /// (<see cref="Step"/>, the shader's <c>_StreetLampGlow</c>) then runs 0 → 1 over <see cref="StaggerSeconds"/> of real time,
    /// and each mast switches on at its own point of that run (<see cref="MastAt"/>, a hash of its foot), so a street lights
    /// up lamp by lamp like real photocells (and goes off the same way at dawn). A jump of the scene's time (TIME menu, a new
    /// stage) sets the glow at once (<see cref="JumpDeg"/>).
    /// </summary>
    public static class LampSwitch
    {
        public const float SunBelowDeg = -0.5f, EvBelow = 8f;
        public const float StaggerSeconds = 20f;
        /// <summary>One mast's LED ramps up over this share of the run (1 s).</summary>
        public const float Fade = 0.05f;
        /// <summary>The sun moving more than this between two frames is a jump of the clock, not its running (0.25°/min at most).</summary>
        public const float JumpDeg = 0.5f;

        /// <summary>The photocells' verdict for a scene state: dark enough for the street lights.</summary>
        public static bool Dark(float apparentDeg, float exposureEv)
            => apparentDeg < SunBelowDeg || exposureEv < EvBelow;

        public static bool Dark(in SceneState s) => Dark((float)s.Sun.Apparent, s.ExposureEv);

        /// <summary>The global glow after <paramref name="dt"/> s: towards 1 when dark, towards 0 when light; <paramref name="snap"/> jumps there.</summary>
        public static float Step(float glow, bool dark, float dt, bool snap)
        {
            float target = dark ? 1f : 0f;
            if (snap || !math.isfinite(glow)) return target;
            float step = math.max(0f, dt) / StaggerSeconds;
            return dark ? math.min(1f, glow + step) : math.max(0f, glow - step);
        }

        /// <summary>A mast's switch point 0 … 1 − <see cref="Fade"/>, a hash of its foot (E, N): stable, spread evenly.</summary>
        public static float MastAt(double e, double n)
        {
            uint h = math.hash(new int2((int)math.floor(e * 10.0), (int)math.floor(n * 10.0)));
            return (h & 0xFFFF) / 65535f * (1f - Fade);
        }

        /// <summary>One mast's brightness 0 … 1 at the global <paramref name="glow"/> (the shader does the same: Tunnel.shader, LightPool.shader).</summary>
        public static float Mast(float glow, float at) => math.saturate((glow - at) / Fade);
    }
}
