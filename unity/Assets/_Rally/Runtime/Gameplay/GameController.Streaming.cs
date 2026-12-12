using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Build the route as the car drives: this session's streaming rates (<see cref="StreamRates"/>, measured from the start
    /// area's own tiles and kept up to date while driving), the start buffer they ask for (<see cref="StartBuffer"/>: how far
    /// along the route ground and roads must be ready before START ENGINE), and while racing the ready road ahead of the car:
    /// under the minimum lead the stream gets more of the frame (<see cref="WorkBudget.BehindMs"/>); when the car would reach
    /// road that is not drawn within <see cref="HoldSeconds"/>, a LOADING AHEAD hold (car stopped, clock paused) until the lead
    /// is back. See ARCHITECTURE.md "Adaptive streaming".
    /// </summary>
    public partial class GameController
    {
        /// <summary>Measured once per session: a second stage starts from the first one's rates.</summary>
        readonly StreamRates rates = new StreamRates();
        StartBuffer.Result estimate;
        bool estimated;
        /// <summary>Metres of route ahead of the car (the start pin while loading) whose coarse tiles have ground and shown roads.</summary>
        float readyAhead;
        /// <summary>Every coarse tile within <see cref="AroundRadius"/> of the car has its ground and roads shown.</summary>
        bool aroundReady;
        bool behind, holding, waitingForBuffer;
        float nextStreamCheck, holdSince;
        int behindCount, holdCount;
        float holdTotal;
        readonly List<float> speedProfile = new List<float>();
        double carveMsSeen;
        static double MsSince(long stamp) => (System.Diagnostics.Stopwatch.GetTimestamp() - stamp) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        readonly HashSet<TileKey> corridorScratch = new HashSet<TileKey>();

        /// <summary>Speed profile and ready distance are sampled every this many metres.</summary>
        const float ProfileStep = 50f;
        /// <summary>The route the estimate looks at: the stage (or the known endless line) up to this far ahead.</summary>
        const float StreamHorizon = 10000f;
        /// <summary>The most the start may wait for: the coarse atlas holds ~7 km around the car (TileScheduler.MaxViewRadius).</summary>
        const float MaxBuffer = 6000f;
        /// <summary>Added to every lead: the camera sees the road this far ahead, and a tile's last steps (carve, show) trail it.</summary>
        const float LeadMargin = 300f;
        /// <summary>Roads must be drawn this far around the car in every direction (its tile and the neighbours it can see first).</summary>
        const float AroundRadius = 300f;
        /// <summary>Hold when the car would reach undrawn road within this many seconds (plus <see cref="HoldMargin"/>).</summary>
        const float HoldSeconds = 1.5f;
        const float HoldMargin = 40f;
        /// <summary>The start waits at most this long for the buffer (a dead service): then it starts, and the hold covers the rest.</summary>
        const float StartBufferTimeout = 120f;
        /// <summary>Main-thread work per tile assumed until the first tile is measured (ms, a rural tile in the web build).</summary>
        const double FallbackTileWorkMs = 400;

        /// <summary>A fetch function timed into <see cref="rates"/> (asked → answered or failed).</summary>
        Func<Bounds25833, CancellationToken, Task<T>> Timed<T>(StreamRates.Kind kind, Func<Bounds25833, CancellationToken, Task<T>> fetchFn)
            => async (b, ct) =>
            {
                double asked = Time.realtimeSinceStartupAsDouble;
                rates.Asked(kind, asked);
                try { return await fetchFn(b, ct); }
                finally { double now = Time.realtimeSinceStartupAsDouble; rates.Answered(kind, now, now - asked); }
            };

        /// <summary>What the stream gets per frame while racing at a good frame rate (WorkBudget.Scale's racing rule).</summary>
        double DrivingBudgetMs()
        {
            double frame = rates.RenderMs + WorkBudget.BaseMs;
            return Math.Max(WorkBudget.BaseMs, Math.Min(33.0, 0.25 * frame));
        }

        /// <summary>The top speed (m/s) of the car, or of the chosen one before it is placed.</summary>
        float TopSpeed()
        {
            var spec = car != null ? car.Spec : CarSpec.For(ChosenPrefab != null && ChosenPrefab.TryGetComponent<CarController>(out var c) ? c.Kind : CarKind.Porsche);
            return math.min(spec.TopSpeed, spec.GearTopSpeed) / 3.6f;
        }

        /// <summary>
        /// How fast the car can go at <paramref name="p"/>: its top speed, capped where the road there is known and narrow or
        /// gravel (a rally driver ignores the limit signs, not the road). Unknown road counts as fast (the larger buffer).
        /// </summary>
        float SpeedAt(Utm33 p, float top)
        {
            if (roads == null || !roads.Nearest(p, 15, out var hit)) return top;
            if (hit.Surface == Surface.Gravel) return math.min(top, 120f / 3.6f);
            return hit.Half < 3f ? math.min(top, 140f / 3.6f) : top;
        }

        /// <summary>
        /// While the start waits for its buffer the car is not placed yet (the loading view stays over the pin): the stream works
        /// from the route's start pose.
        /// </summary>
        void UpdateStreamBeforeCar()
        {
            if (!waitingForBuffer || route == null) return;
            var p = StartHere();   // the start line, or a link's at= (GameController.Share.cs)
            float s = route.Free ? 0f : resume == null ? route.Nearest(p.XZ, 120f).S : route.Nearest(p.XZ, 2000f).S;
            PrefetchStage(s);
            UpdateStream(s, FloatingOrigin.ToUtm(p.XZ), p.Yaw);
        }

        /// <summary>A coarse tile is ready to drive on: ground in and its roads shown (drawn and carved).</summary>
        bool TileReady(TileKey k) => world.Scheduler.IsReady(k) && roadsCarved.Contains(k);

        /// <summary>
        /// Four times a second (every frame while held): the speed profile and corridor of the route ahead, the estimate from
        /// the rates, the ready road ahead and around the car; while racing the behind / hold decisions.
        /// </summary>
        void UpdateStream(float carS, Utm33 carU, float yaw)
        {
            if (Time.unscaledTime < nextStreamCheck && !holding) return;
            nextStreamCheck = Time.unscaledTime + 0.25f;
            float top = TopSpeed();
            speedProfile.Clear(); corridorScratch.Clear();
            readyAhead = float.PositiveInfinity;
            bool line = route != null && !route.Free;
            float length = line ? math.min(StreamHorizon, route.Length - carS) : StreamHorizon * 0.3f;
            var dir = new double2(math.sin(yaw), math.cos(yaw));
            for (float d = 0; d < length; d += ProfileStep)
            {
                var p = line ? FloatingOrigin.ToUtm(route.SampleAtDistance(carS + d).XZ) : carU + dir * d;   // free drive: straight on
                speedProfile.Add(SpeedAt(p, top));
                var k = TileKey.At(TileKind.Coarse, p);
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++) corridorScratch.Add(new TileKey(TileKind.Coarse, k.I + di, k.J + dj));   // Showable needs the neighbours
                if (float.IsPositiveInfinity(readyAhead) && !TileReady(k)) readyAhead = d;
            }
            aroundReady = true;
            for (int dj = -1; dj <= 1; dj += 2)
                for (int di = -1; di <= 1; di += 2)
                    if (!TileReady(TileKey.At(TileKind.Coarse, carU + new double2(di, dj) * AroundRadius))) aroundReady = false;
            if (!TileReady(TileKey.At(TileKind.Coarse, carU))) aroundReady = false;
            double metresPerTile = speedProfile.Count == 0 ? TileScheduler.CoarseSize : speedProfile.Count * ProfileStep / math.max(1, corridorScratch.Count);
            var r = rates.RatesFor(DrivingBudgetMs(), metresPerTile, FallbackTileWorkMs);
            estimate = StartBuffer.Estimate(speedProfile, ProfileStep, r, LeadMargin);
            estimate.Buffer = math.min((float)estimate.Buffer, MaxBuffer);
            if (!estimated) { estimated = true; RallyLog.Info(FormattableString.Invariant($"stream: start buffer {estimate.Buffer / 1000:0.0} km ahead (lead {estimate.MinLead:0} m, stream {Rate(estimate.Rate)} vs car up to {estimate.TopSpeed * 3.6:0} km/h{(estimate.Deficit ? ", slower than the car" : "")}; {metresPerTile:0} m of route per tile; {rates.Describe()})")); }
            if (flow.Phase != Phase.Racing || car == null) { behind = holding = false; return; }

            // Racing: the lead the car needs at its speed, the hold when undrawn road is about to be reached.
            float v = math.max(car.State.Speed, 10f);
            double lead = StartBuffer.MinLead(v, r, LeadMargin);
            bool wasBehind = behind;
            behind = readyAhead < lead || !aroundReady;
            if (behind && !wasBehind) { behindCount++; RallyLog.Info(FormattableString.Invariant($"stream: behind - ready road {Ahead()} ahead, the lead at {v * 3.6f:0} km/h is {lead:0} m{(aroundReady ? "" : ", roads missing around the car")}: streaming gets {WorkBudget.BehindMs:0} ms a frame ({rates.Describe()})")); }
            if (!behind && wasBehind) RallyLog.Info($"stream: caught up, {Ahead()} ready ahead");
            bool reach = readyAhead < car.State.Speed * HoldSeconds + HoldMargin || !TileReady(TileKey.At(TileKind.Coarse, carU));
            if (!holding && reach && car.State.Speed > 1f)
            {
                holding = true; holdSince = Time.unscaledTime; holdCount++;
                RallyLog.Warn(FormattableString.Invariant($"stream: LOADING AHEAD hold - at {car.State.Speed * 3.6f:0} km/h the car would reach road that is not drawn yet in {readyAhead / math.max(1f, car.State.Speed):0.0} s ({Ahead()} ready); car stopped and clock paused until {lead:0} m are ready"));
            }
            else if (holding && readyAhead >= math.min((float)lead, length - 1f) && aroundReady)
            {
                holding = false; holdTotal += Time.unscaledTime - holdSince;
                RallyLog.Info(FormattableString.Invariant($"stream: hold over after {Time.unscaledTime - holdSince:0.0} s, {Ahead()} ready ahead"));
            }
            car.Frozen = holding;
        }

        string Ahead() => float.IsPositiveInfinity(readyAhead) ? "all of the line" : FormattableString.Invariant($"{readyAhead:0} m");
        static string Rate(double r) => double.IsPositiveInfinity(r) ? "unlimited" : FormattableString.Invariant($"{r * 3.6:0} km/h");

        /// <summary>The start may go: the route's first <see cref="StartBuffer.Result.Buffer"/> metres and the tiles around the car are ready.</summary>
        bool StartBufferMet() => estimated && aroundReady && readyAhead >= estimate.Buffer;

        /// <summary>How much of the start buffer is ready, 0..1: the second half of the loading bar ("LOADING 82% · road 1.8 km ahead", LoadingFraction).</summary>
        float BufferFraction() => !estimated ? 0f : math.saturate((float.IsPositiveInfinity(readyAhead) ? (float)estimate.Buffer : readyAhead) / math.max(1f, (float)estimate.Buffer)) * (aroundReady ? 1f : 0.95f);

        /// <summary>
        /// The order overlays are applied in: the car's tile and its neighbours first (roads drawn around the car), then the route's
        /// corridor by distance along the route, then the rest by distance.
        /// </summary>
        double Urgency(TileKey k, Utm33 at)
        {
            var c = TileKey.At(TileKind.Coarse, at);
            if (math.max(math.abs(k.I - c.I), math.abs(k.J - c.J)) <= 1) return k.RectDistance(at);
            double along = world.Scheduler.RouteDistance(k);
            return double.IsNaN(along) ? 1e6 + k.RectDistance(at) : 1e5 + along;
        }

        /// <summary>The estimate, the rates and the hold counters in one line (the stream survey, the debug window).</summary>
        public string StreamReport()
            => !estimated ? "no estimate yet" : FormattableString.Invariant(
                $"buffer {estimate.Buffer:0} m, lead {estimate.MinLead:0} m, stream {Rate(estimate.Rate)} vs car {estimate.TopSpeed * 3.6:0} km/h, ready {Ahead()} ahead{(aroundReady ? "" : " (not around the car)")}, behind {behindCount}× now {behind}, holds {holdCount} ({holdTotal:0.0} s); {rates.Describe()}");
    }
}
