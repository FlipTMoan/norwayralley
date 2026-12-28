using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace Rally.Core
{
    /// <summary>
    /// The web build's memory, which can only grow (tasks/plan_20261224_iphone_memory.md): one growth at the start on iPhone and iPad
    /// instead of some 20 that copy everything. Nothing outside the web build.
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
        [DllImport("__Internal")] static extern int GC_expand_hp(uint bytes);
        [DllImport("__Internal")] static extern void GC_set_all_interior_pointers(int on);
        [DllImport("__Internal")] static extern int RallyForgetTypes();
        [DllImport("__Internal")] static extern IntPtr sbrk(int bytes);
#else
        static int RallyHeapReserve(int mb, int anywhere) => 0;
        static void RallyHeapUsed(int mb) { }
        static void GC_set_free_space_divisor(uint divisor) { }
        static void GC_set_min_bytes_allocd(uint bytes) { }
        static int GC_expand_hp(uint bytes) => 1;
        static void GC_set_all_interior_pointers(int on) { }
        static int RallyForgetTypes() => 0;
        static IntPtr sbrk(int bytes) => IntPtr.Zero;
#endif

        /// <summary>The top of the used part of the wasm memory in MB (its size where nothing was reserved); 0 outside the web build.</summary>
        public static int UsedMB => (int)((uint)sbrk(0).ToInt64() >> 20);

        /// <summary>
        /// The managed heap in small steps (DETAIL RANGE NEAR). The web player collects only between frames; an allocation that finds no room within one
        /// grows the heap by a third of its size (the collector's GC_free_space_divisor 3), and it never shrinks: 4 MB asked for at the Oslo
        /// start made 326 MB into 438 (2026-12-24). A sixteenth here, and it collects after every 16 MB: with 32, about what it was, the same start took
        /// 688 to 798 MB from run to run, with 16 640 to 693 in the same time; 8 MB saves no more and starts later.
        /// </summary>
        public static void SmallSteps() { GC_set_free_space_divisor(16); GC_set_min_bytes_allocd(16u << 20); }

        /// <summary>
        /// TRIAL (2026-12-28, <c>&amp;gcroom=240</c>): the managed heap in one piece of this many MB from the start, not in some twenty with native memory between them. The collector grows by at most
        /// 16 MB at a time and puts no large array on pages some number in memory seems to point into (blacklst.c), so one array of a megabyte took four or five growths, 64 to 80 MB, in one frame of
        /// central Oslo. Pages nobody has written take no memory of the phone.
        /// </summary>
        public static bool Room(int mb) => mb > 0 && GC_expand_hp((uint)mb << 20) != 0;

        /// <summary>TRIAL (2026-12-28, <c>&amp;gcint=0</c>): only a pointer to an object's start keeps it alive, not every number that lies within it. The engine's own code (il2cpp) keeps no others, and the web
        /// collects with an empty stack. Fewer dead lists are kept for a number that looks like their address, and fewer pages are refused.</summary>
        public static void StartsOnly() => GC_set_all_interior_pointers(0);

        /// <summary>The page lets go of the engine's type table, read once at the start (Plugins/WebGL/heap.jslib); <c>&amp;types=1</c> in a link keeps it.</summary>
        public static void ForgetTypes() { int b = RallyForgetTypes(); if (b > 0) RallyLog.Info(FormattableString.Invariant($"heap: the page let go of {b / 1048576.0:0.0} MB read once at the start")); }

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
