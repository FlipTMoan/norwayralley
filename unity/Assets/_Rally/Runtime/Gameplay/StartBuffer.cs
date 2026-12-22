using System;
using System.Collections.Generic;

namespace Rally.Gameplay
{
    /// <summary>
    /// How far ahead along the route the world must be ready (ground and roads drawn) before the start, so that the stream
    /// never falls behind the car — a simple buffering model, pure arithmetic so it is unit-tested (StartBufferTests).
    /// <para>
    /// The stream readies the route at <c>R</c> m/s of wall clock (route metres per tile ÷ seconds per tile while driving);
    /// the car drives the speed profile <c>V(s)</c>, so it reaches <c>s</c> at <c>t(s) = ∫₀ˢ dσ / V(σ)</c>. Starting with
    /// <c>B</c> metres ready, the ready frontier is at <c>B + R·t</c>. The car must always have the minimum lead
    /// <c>Lmin(s) = V(s)·(latency + build time of one tile) + margin</c> of ready road in front of it (the next tile has to be
    /// fetched and built before the car gets there), except where the route ends:
    /// </para>
    /// <code>B + R·t(s) ≥ min(L, s + Lmin(s))  for every s in [0, L]   ⇒   B = max over s of [ min(L, s + Lmin(s)) − R·t(s) ]</code>
    /// <para>
    /// With <c>R ≥ V</c> everywhere the maximum is at the start: <c>B = Lmin(0)</c>. With <c>R &lt; V</c> the deficit
    /// <c>(V − R)·t</c> grows along the route and B covers it up to the end of the route (or the horizon of an endless stage).
    /// B is never more than the route (all of it ready) and never less than <c>Lmin(0)</c>.
    /// </para>
    /// </summary>
    public static class StartBuffer
    {
        /// <summary>What the stream does per coarse tile while driving (measured by <see cref="StreamRates"/>).</summary>
        public struct Rates
        {
            /// <summary>Wall seconds of main-thread building per tile at the driving budget.</summary>
            public double BuildSeconds;
            /// <summary>Wall seconds between tiles the downloads can deliver (parallel lanes: latency ÷ lanes, or more when throttled).</summary>
            public double DownloadSeconds;
            /// <summary>Seconds from asking for a tile's data to having it (the slowest data type a tile's roads need).</summary>
            public double LatencySeconds;
            /// <summary>Route metres readied per tile built (the route's length ÷ the tiles its corridor needs).</summary>
            public double RouteMetresPerTile;

            /// <summary>Seconds per tile: building and downloading overlap, the slower one sets the pace.</summary>
            public double TileSeconds => Math.Max(BuildSeconds, DownloadSeconds);
            /// <summary>R: route metres readied per wall second (infinite when a tile costs nothing).</summary>
            public double MetresPerSecond => TileSeconds <= 0 ? double.PositiveInfinity : RouteMetresPerTile / TileSeconds;
        }

        public struct Result
        {
            /// <summary>Metres of route that must be ready before the start.</summary>
            public double Buffer;
            /// <summary>The minimum lead at the start speed: ready road the car must have ahead (at the speed it drives: <see cref="MinLead"/>).</summary>
            public double MinLead;
            /// <summary>R, m/s.</summary>
            public double Rate;
            /// <summary>The fastest speed of the profile, m/s.</summary>
            public double TopSpeed;
            /// <summary>The stream is slower than the car somewhere (R &lt; V): the buffer covers a deficit, not just the lead.</summary>
            public bool Deficit;
        }

        /// <summary>Seconds the stream must stay idle (nothing queued, requested or waited for) before the start goes without the full buffer.</summary>
        public const double IdleStart = 3.0;

        /// <summary>
        /// The start may go: the tiles around the car are ready and either the buffer's metres ahead are ready, or the stream has been idle
        /// for <see cref="IdleStart"/> s — nothing more is coming for now (a NEAR detail range never loads 2.7 km ahead: an Android phone
        /// waited the whole 120 s timeout with nothing queued, owner 2026-12-19: "when sufficient data is loaded the game should be
        /// startable"). The soft top speed (StreamGovernor) keeps the car within the ready road while the rest streams in.
        /// </summary>
        public static bool Met(bool estimated, bool aroundReady, double readyAhead, double buffer, double idleSeconds)
            => estimated && aroundReady && (readyAhead >= buffer || idleSeconds >= IdleStart);

        /// <summary>The ready road the car needs in front of it at speed <paramref name="v"/> m/s.</summary>
        public static double MinLead(double v, in Rates r, double margin) => v * (r.LatencySeconds + r.BuildSeconds) + margin;

        /// <summary>
        /// The speed whose <see cref="MinLead"/> is <paramref name="readyAhead"/> m (m/s, +∞ for all of the line or a stream that
        /// costs nothing): <see cref="MinLead"/> inverted.
        /// </summary>
        public static double LeadSpeed(double readyAhead, in Rates r, double margin)
        {
            double per = r.LatencySeconds + r.BuildSeconds;
            if (double.IsPositiveInfinity(readyAhead) || per <= 0) return double.PositiveInfinity;
            return Math.Max(0.0, readyAhead - margin) / per;
        }

        /// <summary>
        /// A slow device (DETAIL RANGE NEAR: phones, owner 2026-12-21 "start sooner") starts on a short buffer:
        /// <see cref="SlowBuffer"/> m, never more than the full buffer. The car is then held
        /// to <see cref="EarlyCap"/> until the rest is in. Same route and start point as every other device; only the wait differs.
        /// </summary>
        public const double SlowStartSpeed = 60.0 / 3.6;
        /// <summary>What a slow device waits for along the route (m). 1 km was tried first (2026-12-21): road gets ready a 2 km tile at a
        /// time, so a start 450 m from a tile edge waited out the whole timeout.</summary>
        public const double SlowBuffer = 300.0;

        /// <summary>The metres a start waits for: <paramref name="full"/> (the estimate's buffer), or the short one on a slow device.</summary>
        public static double BufferFor(double full, bool slow) => slow ? Math.Min(full, SlowBuffer) : full;

        /// <summary>
        /// The early cap of a short start (m/s, +∞ for none): none once <paramref name="readyAhead"/> reaches the full buffer
        /// <paramref name="full"/>; before that the speed the ready road allows (<see cref="LeadSpeed"/>), never under
        /// <see cref="SlowStartSpeed"/> (the governor's own cap still keeps the car within the ready road).
        /// </summary>
        public static double EarlyCap(double readyAhead, double full, in Rates r, double margin)
            => readyAhead >= full ? double.PositiveInfinity : Math.Max(SlowStartSpeed, LeadSpeed(readyAhead, r, margin));

        /// <summary>The HUD's line while the early cap limits the car: "ROAD AHEAD LOADING - MAX 60 KM/H".</summary>
        public static string EarlyReason(double cap) => FormattableString.Invariant($"ROAD AHEAD LOADING - MAX {Math.Max(0.0, cap) * 3.6:0} KM/H");

        /// <summary>
        /// The start buffer for the speed profile <paramref name="speeds"/> (m/s, one value per <paramref name="step"/> metres from the
        /// start; its length × step is the route, or the horizon of an endless stage) and the measured <paramref name="r"/>.
        /// </summary>
        public static Result Estimate(IReadOnlyList<float> speeds, double step, in Rates r, double margin)
        {
            var res = new Result { Rate = r.MetresPerSecond };
            int n = speeds?.Count ?? 0;
            if (n == 0 || step <= 0) return res;
            double length = n * step, t = 0, best = 0, rate = res.Rate;
            bool free = double.IsPositiveInfinity(rate);   // nothing to build or fetch: only the first lead must be there
            for (int i = 0; i <= n; i++)
            {
                double v = Math.Max(1.0, speeds[Math.Min(i, n - 1)]);
                double s = i * step;
                double lead = MinLead(v, r, margin);
                if (i == 0) res.MinLead = lead;
                res.TopSpeed = Math.Max(res.TopSpeed, v);
                if (v > rate) res.Deficit = true;
                double need = free ? (i == 0 ? lead : 0) : Math.Min(length, s + lead) - rate * t;
                best = Math.Max(best, need);
                if (i < n) t += step / v;
            }
            res.Buffer = Math.Min(length, Math.Max(res.MinLead, best));
            return res;
        }
    }
}
