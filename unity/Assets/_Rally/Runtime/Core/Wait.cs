using System;
using System.Threading;
using System.Threading.Tasks;

namespace Rally.Core
{
    /// <summary>
    /// A wait that ends on the web too. The web build has no thread for timers: <c>Task.Delay</c> never ends there, and whatever was to be asked for again "in 59 s" never was (roads, houses, signs, the map files, Overpass's pause; found 2 Jan 2027
    /// behind the road that ended in Maridalen, 59.99885, 10.77187). There the time is looked at every frame. Use this, never <c>Task.Delay</c>; nor <c>CancelAfter</c>, which needs the same thread.
    /// </summary>
    public static class Wait
    {
        /// <summary>Until <paramref name="ms"/> have passed; cancelled with <paramref name="ct"/>.</summary>
        public static Task For(double ms, CancellationToken ct = default)
#if UNITY_WEBGL && !UNITY_EDITOR
            => ByFrames(ms, ct);
#else
            => Task.Delay(TimeSpan.FromMilliseconds(Math.Max(0, ms)), ct);
#endif

        /// <summary>The web's way (tests run it anywhere): on from frame to frame until the time is up.</summary>
        public static async Task ByFrames(double ms, CancellationToken ct = default)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            do { ct.ThrowIfCancellationRequested(); await Task.Yield(); } while (watch.Elapsed.TotalMilliseconds < ms);
            ct.ThrowIfCancellationRequested();
        }
    }
}
