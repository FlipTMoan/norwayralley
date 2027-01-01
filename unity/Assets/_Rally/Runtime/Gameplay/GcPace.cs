using System;
using System.Runtime.InteropServices;
using Rally.Core;
using UnityEngine;
using UnityEngine.Profiling;

namespace Rally.Gameplay
{
    /// <summary>
    /// The collector of the game's heap on the web. It goes through the whole heap in one stop between two pictures, and left to itself it did so after every 18 MB given out: 35 times a minute on a drive through
    /// Oslo, 85–115 ms each on a PC at 260–290 MB in use (2027-01-01). From the moment the car stands on the road it waits for <see cref="WaitMB"/>; while the game loads, a stop disturbs nobody and the heap
    /// (which never shrinks) stays small. One line a minute tells what it did, in the LOG and the debug text.
    /// </summary>
    public static class GcPace
    {
        /// <summary>MB given out before the next collection: fewer stops for a heap larger by what Unity's own 16 MB lack.</summary>
        public static int WaitMB(bool phone) => phone ? 32 : 48;

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern UIntPtr GC_get_min_bytes_allocd();
        [DllImport("__Internal")] static extern void GC_set_min_bytes_allocd(UIntPtr bytes);
        [DllImport("__Internal")] static extern void GC_start_performance_measurement();
        [DllImport("__Internal")] static extern UIntPtr GC_get_full_gc_total_time();   // ms
#else
        static UIntPtr GC_get_min_bytes_allocd() => UIntPtr.Zero;
        static void GC_set_min_bytes_allocd(UIntPtr bytes) { }
        static void GC_start_performance_measurement() { }
        static UIntPtr GC_get_full_gc_total_time() => UIntPtr.Zero;
#endif
        static int asked = -1, seen, stops; static uint totalMs; static float from; static long longest, sum;

        /// <summary>The last whole minute, or null.</summary>
        public static string Last { get; private set; }

        /// <summary><c>&amp;gcwait=</c> MB (0: as Unity has it), to compare.</summary>
        public static void Begin(string query)
        {
            var m = System.Text.RegularExpressions.Regex.Match(query, @"[?&]gcwait=(\d+)");
            if (m.Success) asked = Math.Min(256, int.Parse(m.Groups[1].Value));
            GC_start_performance_measurement(); seen = GC.CollectionCount(0);
        }

        /// <summary>The car stands on the road.</summary>
        public static void Driving(bool phone)
        {
            int mb = asked >= 0 ? asked : WaitMB(phone);
            long own = (long)GC_get_min_bytes_allocd() >> 20;
            if (mb > own) GC_set_min_bytes_allocd((UIntPtr)((uint)mb << 20));   // never under Unity's own
            RallyLog.Info($"collector: waits for {Math.Max(mb, own)} MB given out (Unity: {own})");
            stops = 0; longest = sum = 0; from = Time.realtimeSinceStartup;
        }

        /// <summary>Every frame.</summary>
        public static void Tick()
        {
            int n = GC.CollectionCount(0);
            if (n != seen)
            {
                uint t = (uint)GC_get_full_gc_total_time(); long ms = unchecked(t - totalMs); totalMs = t;
                stops += n - seen; seen = n; sum += ms; longest = Math.Max(longest, ms);
            }
            float now = Time.realtimeSinceStartup;
            if (from == 0f || now - from < 60f) return;
            Last = Line(stops * 60f / (now - from), longest, sum, Profiler.GetMonoUsedSizeLong() >> 20, Profiler.GetMonoHeapSizeLong() >> 20);
            RallyLog.Info(Last);
            stops = 0; longest = sum = 0; from = now;
        }

        public static string Line(float aMinute, long longestMs, long sumMs, long usedMB, long heapMB)
            => FormattableString.Invariant($"collector: {aMinute:0} stops a minute, longest {longestMs} ms, {sumMs / 1000f:0.0} s in all | {usedMB} of {heapMB} MB of the game's heap in use");
    }
}
