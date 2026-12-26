using Unity.Mathematics;

namespace Rally.Core
{
    /// <summary>
    /// Standing water on the roads (2026-12-26, tasks/plan_20261226_natural_look.md R2): how full the puddles are by the weather
    /// (<see cref="Fill"/>, GameController.RoadsideWinter → Rally/Road's <c>_RoadWater</c>) and how deep the water stands at a point of the
    /// carriageway (<see cref="DepthMm"/>, the C# twin of Road.shader <c>PuddleMm</c>: keep them the same). A puddle is where the water's
    /// level is over the road's own small hollows, so it fills from the deepest place outward and dries from its edges inward. The look only:
    /// the grip knows nothing of it.
    /// </summary>
    public static class RoadWater
    {
        /// <summary>Steady rain fills the hollows with this time constant (s); once it stops a full puddle is gone after this long (s).</summary>
        public const float FillSeconds = 150f, DrySeconds = 2400f;
        /// <summary>mm: how much deeper the wheel tracks' ruts, a kerb's gutter and an open road's edge lie than the lane between them; the
        /// lean of a banked road from its middle to its edge; the span of the slow noise; the level of full and of empty puddles.</summary>
        public const float RutMm = 7f, KerbMm = 7f, EdgeMm = 3f, LeanMm = 3f, NoiseMm = 36f, FullMm = -9.5f, EmptyMm = -25.5f;
        /// <summary>mm: how much higher the middle of the road stands (a real road's crown; the drawn one is flat across), and how much better a sound stretch
        /// drains than a worn one (a noise over some 55 m: most roads have only a few puddles, some many).</summary>
        public const float CrownMm = 5f, SoundMm = 9f;
        /// <summary>Water runs off along the road from a grade of 1 %; on 4 % and steeper none stands.</summary>
        public const float GradeFrom = 0.01f, GradeTo = 0.04f, GradeMm = 16f;

        /// <summary>
        /// The puddles' fill 0..1 one step on: towards full while it rains (light rain fills them partly), falling evenly once it stops, held in frost
        /// (<paramref name="tempC"/>, NaN unknown). <paramref name="precipMmH"/>: rain, not snow.
        /// </summary>
        public static float Fill(float prev, float precipMmH, float tempC, float dt)
        {
            dt = math.max(dt, 0f);
            float target = math.saturate((precipMmH - 0.1f) / 1.4f);
            if (target > prev) return math.lerp(prev, target, 1f - math.exp(-dt / FillSeconds));
            return tempC < 0f ? prev : math.max(target, prev - dt / DrySeconds);
        }

        /// <summary>0 open water … 1 ice on the puddles.</summary>
        public static float Frozen(float tempC) => float.IsNaN(tempC) ? 0f : math.saturate((-0.5f - tempC) / 1.5f);

        /// <summary>The water's level (mm) at a fill: it sinks slowly at first, so puddles last while they shrink.</summary>
        public static float LevelMm(float fill) => FullMm + (EmptyMm - FullMm) * (1f - fill) * (1f - fill);

        /// <summary>
        /// Depth of the standing water (mm, under 0 none). <paramref name="rut"/> 0..1 in a wheel track; <paramref name="edge"/> 0..1 at the
        /// carriageway's edge; <paramref name="fall"/> the cross slope towards this side's edge (+ the low side, − the high one);
        /// <paramref name="out01"/> 0 the middle … 1 the edge; <paramref name="grade"/> the slope along the road; <paramref name="noise"/> 0..1;
        /// <paramref name="place"/> 0 a sound stretch … 1 a worn one.
        /// </summary>
        public static float DepthMm(float fill, float rut, float edge, bool kerbed, float fall, float out01, float grade, float noise, float place)
        {
            float low = math.clamp(fall / 0.03f, -1f, 1f);
            return LevelMm(fill) + RutMm * rut * (1f - 0.5f * math.smoothstep(0.02f, 0.06f, math.abs(fall)))
                 + (kerbed ? KerbMm : EdgeMm) * edge * math.saturate(low + 1f) + LeanMm * low * out01
                 + (noise - 0.5f) * NoiseMm - GradeMm * math.smoothstep(GradeFrom, GradeTo, math.abs(grade))
                 - CrownMm * (1f - math.smoothstep(0f, 0.35f, out01)) - SoundMm * (1f - math.smoothstep(0.35f, 0.65f, place));
        }
    }
}
