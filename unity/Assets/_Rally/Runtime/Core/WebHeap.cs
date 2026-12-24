using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// The web build's memory, which can only grow (tasks/plan_20261224_iphone_memory.md): one growth at the start on iPhone and iPad
    /// instead of ~25 that copy everything. Nothing outside the web build.
    /// </summary>
    public static class WebHeap
    {
        /// <summary>MB reserved on iOS, the first that is granted: well over what a start in DETAIL RANGE NEAR needs, so nothing is copied while driving.</summary>
        static readonly int[] ReserveMB = { 1280, 1024, 768 };

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int RallyHeapReserve(int mb, int anywhere);
        [DllImport("__Internal")] static extern void RallyHeapUsed(int mb);
        [DllImport("__Internal")] static extern void GC_set_free_space_divisor(uint divisor);
        [DllImport("__Internal")] static extern void GC_set_min_bytes_allocd(uint bytes);
        [DllImport("__Internal")] static extern IntPtr sbrk(int bytes);
#else
        static int RallyHeapReserve(int mb, int anywhere) => 0;
        static void RallyHeapUsed(int mb) { }
        static void GC_set_free_space_divisor(uint divisor) { }
        static void GC_set_min_bytes_allocd(uint bytes) { }
        static IntPtr sbrk(int bytes) => IntPtr.Zero;
#endif

        /// <summary>The top of the used part of the wasm memory in MB (its size where nothing was reserved); 0 outside the web build.</summary>
        public static int UsedMB => (int)((uint)sbrk(0).ToInt64() >> 20);

        /// <summary>
        /// The managed heap in small steps (DETAIL RANGE NEAR). The web player collects only between frames; an allocation that finds no room within one
        /// grows the heap by a third of its size (the collector's GC_free_space_divisor 3), and it never shrinks: 4 MB asked for at the Oslo
        /// start made 326 MB into 438 (2026-12-24). A sixteenth here; the divisor also sets how often it collects, so that is set apart:
        /// after 32 MB, about what it was.
        /// </summary>
        public static void SmallSteps() { GC_set_free_space_divisor(16); GC_set_min_bytes_allocd(32u << 20); }

        static float nextTell;
        /// <summary>Every frame: once a second the page's start diagnostics hear how much is used.</summary>
        public static void Tell()
        {
            if (Time.unscaledTime < nextTell) return;
            nextTell = Time.unscaledTime + 1f;
            RallyHeapUsed(UsedMB);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reserve()
        {
            foreach (int mb in ReserveMB)
            {
                int r = RallyHeapReserve(mb, 0);
                if (r == 0) return;
                RallyLog.Info(r > 0 ? $"heap: {mb} MB reserved in one step (iOS copies the whole memory at every growth)" : $"heap: {mb} MB refused");
                if (r > 0) return;
            }
        }
    }
}
