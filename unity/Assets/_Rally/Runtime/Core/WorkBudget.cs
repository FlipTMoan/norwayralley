using System.Diagnostics;
using System.Threading.Tasks;

namespace Rally.Core
{
    /// <summary>
    /// How much main-thread time the streaming may take per frame. The web build has no worker threads (Burst jobs run on
    /// the main thread there too), so heavy steps — the DEM resample, the overlay stages, re-carves — are cut into pieces
    /// that run while <see cref="Left"/> and continue next frame otherwise. GameController calls <see cref="BeginFrame"/>
    /// first thing in its Update; everything after it in the frame (async continuations included) counts.
    /// </summary>
    public static class WorkBudget
    {
        /// <summary>Milliseconds of streaming work per frame; a step that started always finishes its piece.</summary>
        public static float FrameMs = 5f;
        /// <summary>The budget while driving at a good frame rate (FrameMs is derived from it each frame, see <see cref="Scale"/>).</summary>
        public static float BaseMs = 5f;
        /// <summary>While the world loads, on the start screen and during the countdown nobody drives: this much per frame.</summary>
        public const float WaitingMs = 50f;
        /// <summary>
        /// Behind the loading screen (no car, no start screen yet) frame rate does not matter: the start area's roads are
        /// graded and drawn in bigger pieces, so the start screen opens on a drawn network (2026-11-22: grading the 8 town tiles
        /// around Lillehammer's start took ~15 s at 50 ms a frame).
        /// </summary>
        public const float LoadingMs = 150f;
        /// <summary>
        /// While racing with less ready road ahead than the minimum lead (GameController.Streaming.cs): the stream gets this much
        /// first, so it catches up before the car reaches undrawn road (a 25–30 ms frame for a few seconds instead of a stall).
        /// </summary>
        public const float BehindMs = 12f;

        /// <summary>
        /// This frame's budget: <see cref="WaitingMs"/> while the car waits, <see cref="BehindMs"/> at least while the
        /// stream is behind the car (or the stream governor caps it), else <see cref="BaseMs"/> or a quarter of the
        /// recent frame time if that is more — at 10 fps (a slow device, a throttled tab) 5 ms a frame would stretch the
        /// first road under the car over minutes; a fixed share of the frame keeps the wall-clock pace.
        /// </summary>
        public static void Scale(bool waiting, float avgFrameMs, bool loading = false, bool behind = false)
            => FrameMs = loading ? System.Math.Max(BaseMs, LoadingMs) : waiting ? System.Math.Max(BaseMs, WaitingMs)
                : System.Math.Max(behind ? BehindMs : BaseMs, System.Math.Min(33f, 0.25f * avgFrameMs));
        static long start;
        static readonly double tickMs = 1000.0 / Stopwatch.Frequency;

        /// <summary>
        /// Managed bytes the streaming may allocate per frame, 0 = no limit (DETAIL RANGE NEAR: GameController.PhoneBudget.cs). The WebGL
        /// player collects garbage only between frames and the wasm heap never shrinks, so many builds' scratch in one frame (region
        /// networks and ribbons at the start: ~200 MB in 2 s) became a permanent ~700 MB managed reservation; with a cap the next
        /// piece waits for the next frame, after a collection could reuse the last one's garbage.
        /// </summary>
        public static long FrameAllocBytes;
        /// <summary>The managed heap in use (Profiler.GetMonoUsedSizeLong), set with <see cref="FrameAllocBytes"/>.</summary>
        public static System.Func<long> HeapUsed;
        static long heapAtStart;

        public static void BeginFrame()
        {
            start = Stopwatch.GetTimestamp();
            if (FrameAllocBytes > 0 && HeapUsed != null) heapAtStart = HeapUsed();
        }
        /// <summary>This frame's managed allocation so far (0 without <see cref="FrameAllocBytes"/>).</summary>
        public static long AllocatedBytes => FrameAllocBytes > 0 && HeapUsed != null && start != 0 ? HeapUsed() - heapAtStart : 0;
        /// <summary>Back to "no frame yet" (unlimited): tests and tools that drive the streaming without a game loop.</summary>
        public static void Reset() => start = 0;
        public static double SpentMs => start == 0 ? 0 : (Stopwatch.GetTimestamp() - start) * tickMs;
        /// <summary>True while this frame's budget lasts (always true before the first <see cref="BeginFrame"/>: tests, tools).</summary>
        public static bool Left => start == 0 || (SpentMs < FrameMs && (FrameAllocBytes <= 0 || AllocatedBytes < FrameAllocBytes));

        /// <summary>
        /// Await between pieces of an async step that makes much garbage (a map answer rebuilt from the bundle): goes on next frame once this
        /// one has allocated <see cref="FrameAllocBytes"/>, so a collection comes in between. No limit set (every desktop): goes on at once.
        /// </summary>
        public static async Task SliceBytes()
        {
            while (start != 0 && FrameAllocBytes > 0 && AllocatedBytes >= FrameAllocBytes) await Task.Yield();
        }

        /// <summary>Await between pieces of an async step: continues at once while the budget lasts, else next frame.</summary>
        public static async Task Slice()
        {
            if (!Left) await Task.Yield();
        }
    }
}
