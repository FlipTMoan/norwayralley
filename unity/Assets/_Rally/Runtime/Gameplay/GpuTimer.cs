using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

namespace Rally.Gameplay
{
    /// <summary>
    /// The graphics chip's own time for a picture (WebGL 2's EXT_disjoint_timer_query_webgl2, Plugins/WebGL/timer.jslib), for one picture in <see cref="Every"/>, read some
    /// pictures later without waiting. Many phones' browsers do not offer it; then <see cref="Why"/> says so and nothing is guessed.
    /// </summary>
    static class GpuTimer
    {
        const int Every = 4;
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int RallyGpuTimer();
        [DllImport("__Internal")] static extern void RallyGpuBegin();
        [DllImport("__Internal")] static extern void RallyGpuEnd();
        [DllImport("__Internal")] static extern float RallyGpuTake();
        [DllImport("__Internal")] static extern float RallyPageSeconds();
#else
        static int RallyGpuTimer() => 0;
        static void RallyGpuBegin() { }
        static void RallyGpuEnd() { }
        static float RallyGpuTake() => -1f;
        static float RallyPageSeconds() => Time.realtimeSinceStartup;
#endif
        /// <summary>Seconds since the page was opened (the editor: since the game started).</summary>
        public static float PageSeconds => RallyPageSeconds();
        static int state = -1, frame; static bool open;
        static double sum; static int pictures;

        /// <summary>Why there is no number.</summary>
        public static string Why { get; private set; } = "not asked yet";

        /// <summary>Looks once whether the browser offers it.</summary>
        public static void Init()
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.WebGPU) { state = 0; Why = "the game's timer needs WebGL 2, this is WebGPU"; return; }
            state = RallyGpuTimer();
            Why = state == 1 ? "no answer yet" : Application.platform == RuntimePlatform.WebGLPlayer ? "this browser does not offer it" : "only in the browser";
        }

        public static void Begin() { if (state == 1 && ++frame % Every == 0) { RallyGpuBegin(); open = true; } }
        public static void End()
        {
            if (state != 1) return;
            if (open) { RallyGpuEnd(); open = false; }
            for (float ms = RallyGpuTake(); ms >= 0f; ms = RallyGpuTake()) { sum += ms; pictures++; }
        }

        /// <summary>The mean of the pictures measured since the last call, ms; NaN: none.</summary>
        public static float Take() { float ms = pictures > 0 ? (float)(sum / pictures) : float.NaN; sum = 0; pictures = 0; return ms; }
    }
}
