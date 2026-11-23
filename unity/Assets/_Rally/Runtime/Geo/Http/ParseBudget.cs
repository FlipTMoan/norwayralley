using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace Rally.Geo
{
    /// <summary>
    /// Meters the cached answers into the heap. In WebGL the garbage collector does not run while a frame does, and a cached
    /// area answers dozens of NVDB pages and Overpass tiles (up to 13 MB of text each) together: IndexedDB handed hundreds of
    /// entries back in one burst and their continuations all decoded and parsed them in one frame (the cache copy, the string
    /// and the parsed tree, ~10× the text), which grew the wasm heap by 400–600 MB in seconds after a stage load (abort OOM,
    /// 2026-11-23). Now at most <see cref="MaxReads"/> cache reads are in flight (<see cref="EnterRead"/>), and at most
    /// <see cref="BytesPerFrame"/> of JSON is decoded and parsed per frame (<see cref="Take"/>; an answer over the budget still
    /// goes, alone in its frame). Outside play mode (EditMode tests, tools) there are no frames to wait for: no wait.
    /// </summary>
    public static class ParseBudget
    {
        public const long BytesPerFrame = 8L << 20;
        public const int MaxReads = 8;
        static int frame = -1;
        static long used;
        static int reading;
        static readonly Queue<TaskCompletionSource<bool>> readers = new Queue<TaskCompletionSource<bool>>();

        /// <summary>Cache reads in flight (tests).</summary>
        public static int Reading => reading;

        /// <summary>A read slot: at once while fewer than <see cref="MaxReads"/> are in flight, else when one is handed back.</summary>
        public static Task EnterRead()
        {
            if (reading < MaxReads) { reading++; return Task.CompletedTask; }
            var t = new TaskCompletionSource<bool>();
            readers.Enqueue(t);
            return t.Task;
        }

        /// <summary>Hand the slot back: to the next waiting read (it keeps the count), else free it.</summary>
        public static void LeaveRead()
        {
            while (readers.Count > 0) if (readers.Dequeue().TrySetResult(true)) return;
            reading--;
        }

        /// <summary>Wait (frames) until <paramref name="bytes"/> fit into this frame's budget, then take them.</summary>
        public static async Task Take(long bytes)
        {
            if (!Application.isPlaying) return;
            while (true)
            {
                int f = Time.frameCount;
                if (f != frame) { frame = f; used = 0; }
                if (used == 0 || used + bytes <= BytesPerFrame) { used += bytes; return; }
                await Task.Yield();   // the game's synchronization context runs it next frame
            }
        }
    }
}
