using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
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
    /// under the minimum lead the stream gets more of the frame (<see cref="WorkBudget.BehindMs"/>); when the ready road ahead runs
    /// short, a soft top speed (<see cref="StreamGovernor"/>: what the stream keeps up with, never under a crawl while there is
    /// ground) named as a passing car fault on the HUD. The car is never stopped for loading (the LOADING AHEAD hold froze it
    /// until 2026-12-19). See ARCHITECTURE.md "Adaptive streaming".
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
        /// <summary>Metres of route ahead of the car whose coarse tiles have ground (roads drawn or not): the car can roll on to there.</summary>
        float groundAhead;
        bool behind, waitingForBuffer;
        float nextStreamCheck;
        int behindCount;
        /// <summary>The soft top speed while the road ahead loads (replaces the LOADING AHEAD hold).</summary>
        readonly StreamGovernor governor = new StreamGovernor();
        /// <summary>Cap episodes, seconds limited, the lowest cap (m/s), stops for loading, this stage; the episode's fault and speed at its start.</summary>
        int capEpisodes, loadStops, capFault;
        float capSeconds, lowestCap = float.PositiveInfinity, capEntrySpeed, capSince, capClear, lastCheckAt;
        bool capOn, stoppedForLoad;
        readonly List<float> speedProfile = new List<float>();
        /// <summary>The metres this start waits for: the estimate's buffer, or the short one on a slow device (<see cref="StartBuffer.BufferFor"/>).</summary>
        double startBuffer;
        /// <summary>
        /// A short start (DETAIL RANGE NEAR) holds the car to <see cref="StartBuffer.EarlyCap"/> (m/s, +∞ none) until the full buffer
        /// is ready, all of the line is, or nothing more is loading; then it is lifted for the stage.
        /// </summary>
        bool earlyOn;
        float earlyCap = float.PositiveInfinity, earlySince;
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
        /// <summary>
        /// While the start waits, only the 1 m tiles within this of the start pin load (the car's ground); the route's others are
        /// fetched once the car is placed and fade in (TileScheduler.FineHold; data delivery "start buffer without dtm1", 2026-12-21).
        /// </summary>
        const float StartFineRadius = 150f;
        /// <summary>The start waits at most this long for the buffer (a dead service): then it starts, and the governor covers the rest.</summary>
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
            var spec = car != null ? car.Spec : CarSpec.For(ChosenCar);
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

        /// <summary>The squares the road ahead goes into, with the metres to them; the road ahead in free drive.</summary>
        readonly Dictionary<TileKey, float> wayTiles = new Dictionary<TileKey, float>();
        WayAhead way;
        /// <summary>So far ahead (m) a gap in the drawn road is asked whether it is in a tunnel or on a bridge: well over what stops the car.</summary>
        const float GapLook = 800f;

        void FollowWay(Utm33 at, float yaw, float length)
        {
            way ??= new WayAhead(roads);
            long id = car != null && world.RoadUnder(car.State.Pos.xz, 15, out var h) ? h.Id : 0;
            way.Follow(at, new double2(math.sin(yaw), math.cos(yaw)), car != null ? car.State.Speed : 0f, id, ProfileStep, length);
        }

        /// <summary>In a tunnel or on a bridge there (with <paramref name="y"/>: a car at that height), as far as the roads are known.</summary>
        bool OnStructure(Utm33 p, float y)
        {
            if (!float.IsNaN(y)) return world.RoadUnder(FloatingOrigin.ToWorldXZ(p), 8, out var own) && (own.Tunnel || own.Bridge);
            return roads.Nearest(p, 6, out var h) && (h.Tunnel || h.Bridge);
        }

        /// <summary>Where the car is in <see cref="StreamGovernor.Tau"/> s at its speed, along its road.</summary>
        Utm33 CarAhead()
        {
            var at = CarOrStart; if (car == null) return at;
            var on = StreamGovernor.AheadPoint(at, car.State.Yaw, car.State.Speed);
            if (way == null || way.Points.Count == 0 || route != null && !route.Free) return on;
            return way.Points[math.min(way.Points.Count - 1, (int)(math.distance(new double2(on.E, on.N), new double2(at.E, at.N)) / ProfileStep))];
        }

        /// <summary>
        /// Four times a second: the speed profile and corridor of the route ahead, the estimate from the rates, the ready road
        /// and ground ahead and around the car; while racing the behind decision and the governor's cap (<see cref="StreamGovernor"/>).
        /// </summary>
        void UpdateStream(float carS, Utm33 carU, float yaw)
        {
            if (Time.unscaledTime < nextStreamCheck) return;
            nextStreamCheck = Time.unscaledTime + 0.25f;
            float top = TopSpeed();
            speedProfile.Clear(); corridorScratch.Clear(); wayTiles.Clear();
            readyAhead = groundAhead = float.PositiveInfinity;
            bool line = route != null && !route.Free;
            float length = line ? math.min(StreamHorizon, route.Length - carS) : StreamHorizon * 0.3f;
            bool closed = false, was = car != null && OnStructure(carU, car.State.Pos.y);
            if (!line) FollowWay(carU, yaw, length);
            for (float d = 0; d < length; d += ProfileStep)
            {
                var p = line ? FloatingOrigin.ToUtm(route.SampleAtDistance(carS + d).XZ) : way.Points[(int)math.round(d / ProfileStep)];
                speedProfile.Add(SpeedAt(p, top));
                var k = TileKey.At(TileKind.Coarse, p);
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++) corridorScratch.Add(new TileKey(TileKind.Coarse, k.I + di, k.J + dj));   // Showable needs the neighbours
                if (!wayTiles.ContainsKey(k)) wayTiles[k] = d;
                if (float.IsPositiveInfinity(readyAhead)) { bool now = d > 0 && d < GapLook ? OnStructure(p, float.NaN) : was; if (!TileReady(k)) { readyAhead = d; closed = was || now; } was = now; }
                if (float.IsPositiveInfinity(groundAhead) && !world.Scheduler.IsReady(k)) groundAhead = d;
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
            startBuffer = StartBuffer.BufferFor(estimate.Buffer, nearDetail);
            if (!estimated) { estimated = true; RallyLog.Info(FormattableString.Invariant($"stream: start buffer {estimate.Buffer / 1000:0.0} km ahead (lead {estimate.MinLead:0} m, stream {Rate(estimate.Rate)} vs car up to {estimate.TopSpeed * 3.6:0} km/h{(estimate.Deficit ? ", slower than the car" : "")}{(startBuffer < estimate.Buffer ? FormattableString.Invariant($"; DETAIL RANGE NEAR starts on {startBuffer / 1000:0.0} km, the car held to the road ready ahead until the rest is in") : "")}; {metresPerTile:0} m of route per tile; {rates.Describe()})")); }
            if (flow.Phase != Phase.Racing || car == null) { behind = false; governor.Reset(); lastCheckAt = Time.time; EndCap(); return; }
            UpdateEarlyCap(r);

            // Racing: the lead the car needs at its speed, the governor's cap from the ready road and its growth.
            float v = math.max(car.State.Speed, 10f);
            double lead = StartBuffer.MinLead(v, r, LeadMargin);
            bool wasBehind = behind;
            behind = readyAhead < lead || !aroundReady;
            if (behind && !wasBehind) { behindCount++; RallyLog.Info(FormattableString.Invariant($"stream: behind - ready road {Ahead()} ahead, the lead at {v * 3.6f:0} km/h is {lead:0} m{(aroundReady ? "" : ", roads missing around the car")}: streaming gets {WorkBudget.BehindMs:0} ms a frame ({rates.Describe()})")); }
            if (!behind && wasBehind) RallyLog.Info($"stream: caught up, {Ahead()} ready ahead");
            // The car's own tile without shown roads counts as no ready road (it rolls on the ground at the crawl).
            float road = TileReady(TileKey.At(TileKind.Coarse, carU)) ? readyAhead : 0f;
            float moved = car.State.Speed * math.min(1f, Time.time - lastCheckAt); lastCheckAt = Time.time;   // along the car's path (a rebase moves Pos)
            governor.Update(Time.timeAsDouble, moved, road, groundAhead, (float)math.min(estimate.Rate, 1000.0), closed);   // the model's stream rate: the floor of the growth
        }

        /// <summary>
        /// Every frame while racing: the governor's cap onto the car (<see cref="CarState.Governor"/>, 0 for none), the cap episodes
        /// (each logged once with its real cause and named on the HUD as a passing fault), the time limited, the lowest cap, a stop
        /// for loading (under 2 km/h with the throttle on and no ready road: should stay 0). Returns the stage clock's rate: while
        /// the cap limits the car the clock runs at cap / speed when the cap began, so the slower stretch costs no time.
        /// </summary>
        float UpdateGovernor(ref CarState s, float dt)
        {
            if (gpsOn) { EndCap(); s.Governor = 0f; return 1f; }   // the real car waits for no loading
            float top = TopSpeed();
            float cap = flow.Phase == Phase.Racing ? math.min(governor.Cap, earlyCap) : float.PositiveInfinity;
            s.Governor = cap < top ? math.max(cap, 0.01f) : 0f;
            bool limiting = s.Governor > 0f && StreamGovernor.Limiting(cap, s.Speed, top);
            float crossing = math.min(math.min(CrossingCap(), BorderCap()), math.min(WorksCap(), LightsCap(dt)));   // GameController.Trains.cs, GameController.Border.cs: LEARNER stops at a closed level crossing, at the border's boom and at red lights
            float bend = flow.Phase == Phase.Racing ? BendCap(ref s, dt) : float.PositiveInfinity;   // GameController.Learner.cs: and slows for the bends
            float slow = math.min(crossing, bend);
            bool barrier = slow < top && (s.Governor == 0f || slow < s.Governor); s.GovernorPull = !barrier ? 0f : bend < crossing ? bendPull : math.max(Roads.LevelCrossings.Brake, math.max(worksPull, lightsPull));
            if (barrier) s.Governor = math.max(slow, 0.01f);
            if (limiting)
            {
                capClear = 0f;
                if (!capOn)
                {
                    capOn = true; capSince = Time.unscaledTime; capEntrySpeed = math.max(s.Speed, cap);
                    capFault = StreamGovernor.Fault(StageSeed(), capEpisodes++);
                    RallyLog.Warn(FormattableString.Invariant($"stream: cap {cap * 3.6f:0} km/h ({(earlyOn ? "ROAD AHEAD LOADING, the short start's early cap" : StreamGovernor.Faults[capFault])} on the HUD; the cause is loading, not the car) - road ready {AheadLine()}, ground {(float.IsPositiveInfinity(groundAhead) ? "all" : FormattableString.Invariant($"{groundAhead:0} m"))}, road growing {governor.Rate * 3.6f:0} km/h, car {s.Speed * 3.6f:0} km/h; {PendingLine()}"));
                }
                capSeconds += dt;
            }
            else if (capOn && (capClear += dt) > 1f) EndCap();
            if (s.Governor > 0f) lowestCap = math.min(lowestCap, cap);
            bool stopped = flow.Phase == Phase.Racing && s.Speed < 2f / 3.6f && s.Throttle > 0.2f && governor.RoadAhead <= StreamGovernor.Margin && s.Governor > 0f;
            if (stopped && !stoppedForLoad) { loadStops++; RallyLog.Warn(FormattableString.Invariant($"stream: car stopped for loading - no ground ready ahead ({groundAhead:0} m), {PendingLine()}")); }
            stoppedForLoad = stopped;
            return limiting ? math.saturate(cap / math.max(1f, capEntrySpeed)) : 1f;
        }

        void EndCap()
        {
            if (!capOn) return;
            capOn = false;
            RallyLog.Info(FormattableString.Invariant($"stream: cap lifted after {Time.unscaledTime - capSince:0.0} s, road ready {AheadLine()}"));
        }

        /// <summary>The stage's seed for the governor's faults: the same for everyone on the stage (a friends room).</summary>
        int StageSeed() => (int)(math.floor(anchor.E) * 31 + math.floor(anchor.N));

        /// <summary>The truth instead of a passing car fault (owner's phone, 2 Jan 2027) where a file the roads are made from has been on its way this long (s).</summary>
        const double SayWaitAfter = 5;
        public const string MapDataWait = "WAITING FOR MAP DATA - WEAK CONNECTION";
        bool WaitsForFiles() => bundle != null && bundle.Asks.Longest(FileAsks.ForRoads) > SayWaitAfter;

        /// <summary>The HUD's line while the cap limits the car ("ENGINE HOT - EASING OFF - MAX 70 KM/H"), else null.</summary>
        string GovernorReason() => capOn && car != null && car.State.Governor > 0f ? WaitsForFiles() ? MapDataWait : (earlyOn ? StartBuffer.EarlyReason(car.State.Governor) : StreamGovernor.Reason(capFault, car.State.Governor)) : null;

        /// <summary>At the car's placement: a short start (less than the full buffer ready) turns the early cap on.</summary>
        void BeginEarlyCap()
        {
            earlyOn = nearDetail && estimated && readyAhead < estimate.Buffer;
            earlyCap = float.PositiveInfinity; earlySince = Time.realtimeSinceStartup; streamIdleSince = 0f;   // a fresh idle spell lifts it
            if (earlyOn) RallyLog.Info(FormattableString.Invariant($"stream: short start (DETAIL RANGE NEAR) - {readyAhead:0} m of the {estimate.Buffer:0} m buffer ready: the car is held to the road ready ahead (at least {StartBuffer.SlowStartSpeed * 3.6:0} km/h) until the rest is in"));
        }

        /// <summary>Four times a second while racing: the early cap from the ready road, lifted once the full buffer, the line or nothing more is loading.</summary>
        void UpdateEarlyCap(in StartBuffer.Rates r)
        {
            if (!earlyOn) return;
            bool lift = readyAhead >= estimate.Buffer || StreamIdleSeconds >= StartBuffer.IdleStart;
            if (lift)
            {
                earlyOn = false; earlyCap = float.PositiveInfinity; streamIdleSince = 0f;
                RallyLog.Info(FormattableString.Invariant($"stream: early cap lifted after {Time.realtimeSinceStartup - earlySince:0.0} s ({(float.IsPositiveInfinity(readyAhead) ? "all of the line" : FormattableString.Invariant($"{readyAhead:0} m"))} ready ahead{(readyAhead >= estimate.Buffer ? "" : ", nothing more loading")})"));
                return;
            }
            earlyCap = (float)StartBuffer.EarlyCap(readyAhead, estimate.Buffer, r, LeadMargin);
        }

        /// <summary>"640 m / 19 s (wanted 560 m)": the ready road ahead in metres and seconds at the car's speed, and the governor's horizon.</summary>
        string AheadLine()
        {
            float v = car != null ? math.max(1f, car.State.Speed) : 1f;
            float r = governor.RoadAhead;
            return float.IsPositiveInfinity(r) ? "all of the line" : FormattableString.Invariant($"{r:0} m / {r / v:0} s (wanted {StreamGovernor.Horizon(v):0} m)");
        }

        /// <summary>What the stream is busy with: the queued results, the recarves, the overlay stepping.</summary>
        string PendingLine() => FormattableString.Invariant($"pending: {results.Count} results, {world.RecarvePending} carves, active overlay {(activeOverlay != null ? activeOverlay.Key.ToString() : "none")}");

        /// <summary>The governor's counters for the debug window and the stream survey.</summary>
        public string GovernorReport()
            => FormattableString.Invariant($"road ready ahead: {AheadLine()} · growing {governor.Rate * 3.6f:0} km/h · cap {(float.IsPositiveInfinity(governor.Cap) ? "none" : FormattableString.Invariant($"{governor.Cap * 3.6f:0} km/h"))} · capped {capEpisodes}× {capSeconds:0.0} s, lowest {(float.IsPositiveInfinity(lowestCap) ? "-" : FormattableString.Invariant($"{lowestCap * 3.6f:0} km/h"))}, stops for loading {loadStops}");

        string Ahead() => float.IsPositiveInfinity(readyAhead) ? "all of the line" : FormattableString.Invariant($"{readyAhead:0} m");
        static string Rate(double r) => double.IsPositiveInfinity(r) ? "unlimited" : FormattableString.Invariant($"{r * 3.6:0} km/h");

        /// <summary>The start may go: the route's first <see cref="startBuffer"/> metres and the tiles around the car are ready.</summary>
        bool StartBufferMet() => StartBuffer.Met(estimated, aroundReady, readyAhead, startBuffer, StreamIdleSeconds);

        /// <summary>Since when the stream has had nothing queued, requested or waited for during the start buffer (0: busy).</summary>
        float streamIdleSince;
        float StreamIdleSeconds => streamIdleSince > 0f ? Time.realtimeSinceStartup - streamIdleSince : 0f;

        /// <summary>How much of the start buffer is ready, 0..1: the second half of the loading bar ("LOADING 82% · road 1.8 km ahead", LoadingFraction).</summary>
        float BufferFraction() => !estimated ? 0f : math.saturate((float.IsPositiveInfinity(readyAhead) ? (float)startBuffer : readyAhead) / math.max(1f, (float)startBuffer)) * (aroundReady ? 1f : 0.95f);

        /// <summary>
        /// The order overlays are applied in (<see cref="StreamGovernor.Turn"/>): the car's tile, those its road goes into, its neighbours (roads drawn around the car), then the route's
        /// corridor by distance along the route, then the rest by distance from <paramref name="ahead"/>, the point the car reaches in
        /// <see cref="StreamGovernor.Tau"/> s at its speed (<see cref="StreamGovernor.AheadPoint"/>; 2026-12-19: in free drive, with no
        /// route, tiles behind the car were drawn as early as those it was driving into).
        /// </summary>
        double Urgency(TileKey k, Utm33 at, Utm33 ahead)
        {
            var c = TileKey.At(TileKind.Coarse, at);
            return StreamGovernor.Turn(k.Equals(c), wayTiles.TryGetValue(k, out float way) ? way : double.NaN, math.max(math.abs(k.I - c.I), math.abs(k.J - c.J)) <= 1, k.RectDistance(at), world.Scheduler.RouteDistance(k), k.RectDistance(ahead));
        }

        /// <summary>The estimate, the rates and the hold counters in one line (the stream survey, the debug window).</summary>
        public string StreamReport()
            => !estimated ? "no estimate yet" : FormattableString.Invariant(
                $"buffer {estimate.Buffer:0} m{(startBuffer < estimate.Buffer ? FormattableString.Invariant($" (start on {startBuffer:0} m)") : "")}{(earlyOn ? FormattableString.Invariant($", early cap {earlyCap * 3.6f:0} km/h") : "")}, lead {estimate.MinLead:0} m, stream {Rate(estimate.Rate)} vs car {estimate.TopSpeed * 3.6:0} km/h, ready {Ahead()} ahead{(aroundReady ? "" : " (not around the car)")}, behind {behindCount}× now {behind}; {GovernorReport()}; {rates.Describe()}");
    }
}
