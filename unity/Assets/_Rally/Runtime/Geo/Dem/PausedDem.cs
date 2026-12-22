using System;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// An elevation service that is left alone while it is paused (the DTM circuit breaker): an ask waits until the pause is over. It wraps
    /// the service itself, not the whole ground source, so what the bundle answers never waits for Kartverket.
    /// </summary>
    public sealed class PausedDem : IDemSource
    {
        readonly IDemSource inner;
        readonly Func<double> pausedMs;

        /// <param name="pausedMs">Milliseconds left of the pause, 0 when there is none.</param>
        public PausedDem(IDemSource inner, Func<double> pausedMs) { this.inner = inner; this.pausedMs = pausedMs; }

        public async Task<HeightGrid> Fetch(Bounds25833 bounds, float cellM, CancellationToken ct, ProgressCallback progress = null)
        {
            for (double ms = pausedMs(); ms > 0; ms = pausedMs()) await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(100, ms)), ct);
            return await inner.Fetch(bounds, cellM, ct, progress);
        }
    }
}
