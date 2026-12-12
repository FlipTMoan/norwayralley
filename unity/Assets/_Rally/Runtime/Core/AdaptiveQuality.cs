using System;
using System.Collections.Generic;

namespace Rally.Core
{
    /// <summary>
    /// The graphics features QUALITY turns off, in the order they go: the least visible for the most frame time first
    /// (tasks/adaptive_quality_20261210.md has the <c>&amp;qsweep</c> measurements: SSAO 12–29 ms, far shadows 6–12 ms by day,
    /// the water's land march 0 ms on a road view and ~11 ms on a water-filled one, SMAA 1–2 ms, dense vegetation 1–2 ms,
    /// each resolution step 6–8 ms, shadows 6–12 ms by day, at 2560×1440 on a GTX 1060; snow detail — glints, the soft blue
    /// snow light, meltwater puddles — 1.5–2.2 ms in a headless Chrome on a snowy view, 2026-12-12). A step <c>n</c> means the first
    /// <c>n</c> are off.
    /// </summary>
    public enum QualityFeature : byte { Ssao, LongShadows, WaterMirror, SnowDetail, Smaa, Vegetation, FullResolution, Resolution85, Shadows }

    /// <summary>QUALITY in SETTINGS: AUTO (the default: all on, then <see cref="AdaptiveQuality"/> lowers it) or a fixed level.</summary>
    public enum QualityChoice : byte { Auto, High, Medium, Low }

    /// <summary>
    /// The quality ladder: which features are on at the game's current step (<see cref="Current"/>, set by GameController.Quality)
    /// and what each one means for the knobs the World and the camera read. Pure.
    /// </summary>
    public static class QualityLadder
    {
        public const int Steps = 9;
        /// <summary>Features off, 0 = all on (<see cref="Steps"/> = all off).</summary>
        public static int Current;

        public static bool IsOn(QualityFeature f, int step) => (int)f >= step;
        public static bool IsOn(QualityFeature f) => IsOn(f, Current);

        public static float RenderScale(int step) => !IsOn(QualityFeature.Resolution85, step) ? 0.7f : !IsOn(QualityFeature.FullResolution, step) ? 0.85f : 1f;
        public static float ShadowDistance(float full) => IsOn(QualityFeature.LongShadows) ? full : Math.Min(full, 80f);
        public static int ShadowCascades(int full) => IsOn(QualityFeature.LongShadows) ? full : Math.Min(full, 2);
        /// <summary>The shader global <c>_RallySnowLite</c> (World/Shaders/SnowSeason.hlsl) at a step: 1 = no glints, plain snow light,
        /// no meltwater puddles; the patch cover (where the ground is white) is the same on every step.</summary>
        public static float SnowLite(int step) => IsOn(QualityFeature.SnowDetail, step) ? 0f : 1f;

        /// <summary>The steps a fixed level stands for: HIGH all on, MEDIUM the five that barely show off (SSAO, far shadows, water reflection, snow detail, SMAA), LOW all off.</summary>
        public static int StepOf(QualityChoice l) => l == QualityChoice.Medium ? (int)QualityFeature.Smaa + 1 : l == QualityChoice.Low ? Steps : 0;

        public static QualityChoice? Parse(string s) => s == "auto" ? QualityChoice.Auto : s == "high" ? QualityChoice.High : s == "medium" ? QualityChoice.Medium : s == "low" ? QualityChoice.Low : (QualityChoice?)null;
        public static string ToStored(QualityChoice l) => l.ToString().ToLowerInvariant();
        public static string Name(QualityChoice l) => l.ToString().ToUpperInvariant();

        public static string Name(QualityFeature f)
        {
            switch (f)
            {
                case QualityFeature.WaterMirror: return "water reflection";
                case QualityFeature.SnowDetail: return "snow detail (glints, soft light, puddles)";
                case QualityFeature.Ssao: return "ambient occlusion";
                case QualityFeature.Smaa: return "SMAA (FXAA instead)";
                case QualityFeature.LongShadows: return "far shadows (80 m, 2 cascades)";
                case QualityFeature.Vegetation: return "dense vegetation";
                case QualityFeature.FullResolution: return "full resolution (85 %)";
                case QualityFeature.Resolution85: return "85 % resolution (70 %)";
                default: return "shadows";
            }
        }

        /// <summary>"water reflection, ambient occlusion" for the debug window; "all on" at step 0.</summary>
        public static string OffList(int step)
        {
            if (step <= 0) return "all on";
            var names = new string[Math.Min(step, Steps)];
            for (int i = 0; i < names.Length; i++) names[i] = Name((QualityFeature)i);
            return "off: " + string.Join(", ", names);
        }
    }

    /// <summary>
    /// QUALITY AUTO (tasks/adaptive_quality_20261210.md): watches the frame time while the player drives and turns one feature
    /// of the <see cref="QualityLadder"/> off when the game is slow. Only driving frames count (GameController passes
    /// <c>driving</c> false while loading, on the start screen, in the countdown, paused, holding for LOADING AHEAD: that and
    /// <see cref="Interrupt"/> (a recover, a teleport) clear the window and the next <see cref="GraceS"/> s are not counted
    /// either). A frame longer than <see cref="MaxFrameS"/> (a hidden tab coming back, a stall) is left out without clearing
    /// the window: a slow machine with frequent stalls still fills its windows.
    /// Slow = the median frame of a <see cref="WindowS"/> s window over <see cref="TargetMs"/>: streaming hitches move the
    /// average and the tail, steady GPU/CPU load moves the median. After a step the window starts again after the grace
    /// time, so steps come at most every ~9 s. Back up one step only after <see cref="UpAfterS"/> s of windows whose 90th
    /// percentile is under <see cref="UpShare"/> of the target, once per stage, and never again in the session once a step
    /// down followed a step up within <see cref="RelapseS"/> s. Pure (no Unity): EditMode tests drive it with frame times.
    /// </summary>
    public sealed class AdaptiveQuality
    {
        /// <summary>~28 fps: a vsync-locked 30 fps (33.3 ms frames with jitter) is not slow.</summary>
        public const float TargetMs = 36f;
        /// <summary>After the countdown the stage's world is still loading around the car for a while (overlays, roads): not counted.</summary>
        public const float StartGraceS = 15f;
        public const float WindowS = 6f, GraceS = 3f, UpAfterS = 60f, UpShare = 0.6f, MaxFrameS = 1f, RelapseS = 120f;

        public int Step { get; private set; }
        /// <summary>The numbers behind the last step ("median 41 ms, avg 43 ms, p90 52 ms over 6 s").</summary>
        public string LastReason { get; private set; } = "";

        readonly List<float> window = new List<float>(1024);
        float windowS, graceS = GraceS, goodS, sinceUp = float.PositiveInfinity;
        bool upUsed, upBlocked;

        /// <summary>A recover, a teleport, a stage (re)start: forget the window, skip the next seconds.</summary>
        public void Interrupt() { window.Clear(); windowS = 0f; graceS = Math.Max(graceS, GraceS); goodS = 0f; }

        /// <summary>A new stage (the countdown): one step back up is allowed again; the first <see cref="StartGraceS"/> s of driving are not counted.</summary>
        public void NewStage() { upUsed = false; Interrupt(); graceS = StartGraceS; }

        /// <summary>One frame: +1 when one more feature should go off, −1 when the last one may come back, else 0.</summary>
        public int Tick(float dtSeconds, bool driving)
        {
            if (!driving) { Interrupt(); return 0; }
            if (dtSeconds <= 0f || dtSeconds > MaxFrameS) return 0;
            sinceUp += dtSeconds;
            if (graceS > 0f) { graceS -= dtSeconds; return 0; }
            window.Add(dtSeconds * 1000f);
            windowS += dtSeconds;
            if (windowS < WindowS) return 0;

            window.Sort();
            float median = Pct(0.5f), p90 = Pct(0.9f), sum = 0f;
            foreach (float v in window) sum += v;
            string numbers = FormattableString.Invariant($"median {median:0} ms, avg {sum / window.Count:0} ms, p90 {p90:0} ms over {windowS:0} s");
            window.Clear(); windowS = 0f;

            if (median > TargetMs && Step < QualityLadder.Steps)
            {
                Step++;
                if (sinceUp < RelapseS) upBlocked = true;
                LastReason = numbers;
                goodS = 0f; graceS = GraceS;
                return 1;
            }
            goodS = p90 < UpShare * TargetMs ? goodS + WindowS : 0f;
            if (goodS >= UpAfterS && Step > 0 && !upUsed && !upBlocked)
            {
                Step--;
                upUsed = true; sinceUp = 0f;
                LastReason = numbers;
                goodS = 0f; graceS = GraceS;
                return -1;
            }
            return 0;
        }

        float Pct(float p) => window[Math.Max(0, Math.Min(window.Count - 1, (int)Math.Ceiling(p * window.Count) - 1))];
    }
}
