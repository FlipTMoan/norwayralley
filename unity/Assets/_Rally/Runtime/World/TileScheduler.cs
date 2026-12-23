using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    public enum TileKind : byte { Coarse, Fine }
    public enum TileState : byte { Queued, Loading, Ready }

    /// <summary>
    /// A square tile of the streamed world, keyed by its integer grid cell in EPSG:25833: coarse tiles are
    /// 2048 m with 257 samples (8 m cells), fine tiles 256 m at 1 m. Fine tiles divide a coarse tile 8 × 8,
    /// which is what lets the coarse tile keep a 64-bit hole mask of the fine tiles that cover it.
    /// </summary>
    public readonly struct TileKey : IEquatable<TileKey>
    {
        public readonly TileKind Kind;
        public readonly int I, J;
        public TileKey(TileKind kind, int i, int j) { Kind = kind; I = i; J = j; }

        public float SizeM => Kind == TileKind.Coarse ? TileScheduler.CoarseSize : TileScheduler.FineSize;
        public float CellM => Kind == TileKind.Coarse ? TileScheduler.CoarseCell : TileScheduler.FineCell;
        public Utm33 Origin => new Utm33((double)I * SizeM, (double)J * SizeM);
        public Bounds25833 Bounds => new Bounds25833((double)I * SizeM, (double)J * SizeM, (double)(I + 1) * SizeM, (double)(J + 1) * SizeM);

        /// <summary>stream.js rectDistance: 0 inside the tile, else the distance to its edge.</summary>
        public double RectDistance(Utm33 p)
        {
            double x0 = (double)I * SizeM, y0 = (double)J * SizeM, s = SizeM;
            double dx = math.max(math.max(x0 - p.E, 0), p.E - (x0 + s));
            double dy = math.max(math.max(y0 - p.N, 0), p.N - (y0 + s));
            return math.sqrt(dx * dx + dy * dy);
        }

        public static TileKey At(TileKind kind, Utm33 p)
        {
            float s = kind == TileKind.Coarse ? TileScheduler.CoarseSize : TileScheduler.FineSize;
            return new TileKey(kind, (int)math.floor(p.E / s), (int)math.floor(p.N / s));
        }

        public bool Equals(TileKey o) => Kind == o.Kind && I == o.I && J == o.J;
        public override bool Equals(object obj) => obj is TileKey k && Equals(k);
        public override int GetHashCode() => (I * 73856093) ^ (J * 19349663) ^ ((int)Kind << 30);
        public override string ToString() => $"{Kind}({I},{J})";
    }

    /// <summary>
    /// Decides which tiles to fetch, in which order, and which to drop, as the car moves. Pure C#, no
    /// Unity objects, so the ring logic is unit-testable. Port of stream.js (coarse chunks: LOAD_RADIUS
    /// around a point led along the velocity, KEEP_RADIUS to dispose) and fine.js (1 m tiles in a
    /// ±FINE_BAND band around the road points near the car, nearest first, a fixed number held). On a stage (a prefetch
    /// path is set) the 1 m tiles follow the route instead: ±<see cref="RouteFineBand"/> around the line ahead, by distance along it.
    /// The consumer calls <see cref="TryDequeue"/> once per frame (one fetch/carve per frame budget) and
    /// <see cref="MarkReady"/> when the tile is usable.
    /// </summary>
    public sealed class TileScheduler
    {
        public const float CoarseSize = 2048f, CoarseCell = 8f;     // 257 samples per side
        public const float FineSize = 256f, FineCell = 1f;          // 257 samples per side
        public const int Samples = 257;
        public const float LoadRadius = 4400f;     // stream.js LOAD_RADIUS: fetch DEM within this range of the led point
        public const float KeepRadius = 5300f;     // stream.js KEEP_RADIUS: dispose chunks beyond this range of the car
        public const float LeadDistance = 2800f;   // stream.js LEAD_DISTANCE: max look-ahead along the velocity
        public const float FineBand = 100f;        // fine.js FINE_BAND: metres each side of a road
        public const float FineKeep = 900f;        // fine.js KEEP: dispose tiles farther than this from the car
        public const int FineMaxLive = 24;         // fine.js MAX_LIVE
        /// <summary>
        /// On a stage the 1 m tiles cover this many metres each side of the route line (owner, 2026-12-08: "the 1 m only along the
        /// route, a few hundred metres on each side"), not every road near the car; the coarse ground (8 m, bundled) is the rest.
        /// </summary>
        public const float RouteFineBand = 300f;
        /// <summary>
        /// Fine tiles held on a stage: a 600 m band is 3–5 tiles across, so 24 tiles reached only ~1 km ahead of the car; 32 (every
        /// slice of the fine atlas, TileWorld.FineSlices, already allocated: no more GPU memory, ~0.5 MB of CPU heights per tile)
        /// reach ~1.5–2 km ahead. Tiles behind the start of the route band are dropped at once so the slots go ahead.
        /// </summary>
        public const int RouteFineMaxLive = 32;
        /// <summary>The route line is walked in steps of at most this many metres for <see cref="RouteFineBand"/> (well under the band).</summary>
        public const double RouteStep = 40;
        public const int FinePerCoarse = 8;        // 2048 / 256
        /// <summary>Metres past the visible horizon that are still fetched, so a tile is ready before it can be seen (user, 2026-11-18).</summary>
        public const float HorizonMargin = 300f;
        /// <summary>Upper bound for the view ring; keeps the live coarse tiles inside the atlas (TileWorld.CoarseSlices).</summary>
        public const float MaxViewRadius = 7000f;

        /// <summary>
        /// The ring around the car itself: the visible horizon plus <see cref="HorizonMargin"/>, never less than
        /// <see cref="LoadRadius"/>. Set by <see cref="SetHorizon"/>; the lead ring (LoadRadius around the led point)
        /// still runs ahead of a fast car as in stream.js.
        /// </summary>
        public float ViewRadius { get; private set; } = LoadRadius;

        /// <summary>
        /// The phone memory budget (GameController.PhoneBudget, iPhone 2026-12-16): 1 = desktop; below 1 the lead and view rings, the
        /// keep distance and the fine tiles held shrink by this factor, so fewer tiles (and their houses, forest and roads) are alive.
        /// </summary>
        public float Budget { get; set; } = 1f;

        /// <summary>
        /// Fine (1 m) tiles farther than this from the focus are not created (m, +∞: no hold). The start sets it while it waits so
        /// the 1 m terrain does not hold up the start: fine tiles go before coarse ones in <see cref="TryDequeue"/>, and the route's
        /// 16–32 of them came before the road ahead's coarse tiles (GameController.StartFineRadius). Lifted, they load and fade in.
        /// </summary>
        public float FineHold { get; set; } = float.PositiveInfinity;

        /// <summary>
        /// Ready tiles are dropped beyond this distance from the car. It must exceed both rings, otherwise a tile
        /// that the lead ring wants (up to LeadDistance + LoadRadius = 7.2 km ahead) is dropped and fetched again
        /// every frame; stream.js used KEEP 5300 m, which thrashes like that at high speed.
        /// </summary>
        public float DropRadius => math.max(ViewRadius, (LeadDistance + LoadRadius) * Budget) + (KeepRadius - LoadRadius) * Budget;

        /// <summary>Set the visible horizon in metres (fog or far clip, see <see cref="HorizonFor"/>).</summary>
        public void SetHorizon(float horizonM) => ViewRadius = math.clamp(horizonM + HorizonMargin, LoadRadius * Budget, MaxViewRadius * Budget);

        /// <summary>
        /// Where the world disappears: URP exponential-squared fog leaves 2 % of the terrain colour at
        /// d = √(ln 50) / density ≈ 1.978 / density; without fog it is the camera's far clip.
        /// </summary>
        public static float HorizonFor(float fogDensity, float farClip) => fogDensity > 0f ? math.min(farClip, 1.978f / fogDensity) : farClip;

        /// <summary>
        /// Whether a wanted fine tile may be created now (null: every one). The game says no to tiles its own map data does not hold when they
        /// lie away from the road being driven, so Kartverket is not asked for them; the coarse ground (8 m) is there (owner 2026-12-23,
        /// GameController.FineGround.cs). Asked every frame, not kept: the answer may change as the car moves.
        /// </summary>
        public Func<TileKey, bool> FineAllowed;

        /// <summary>On a stage: the fine tile lies within <see cref="FineBand"/> of the route line (the road being driven).</summary>
        public bool BesideRoute(TileKey fine) => routeBeside.Contains(fine);
        public bool OnRoute => prefetch.Count > 0;

        sealed class Entry { public TileKey Key; public TileState State; public double Priority; }

        readonly Dictionary<TileKey, Entry> tiles = new Dictionary<TileKey, Entry>();
        readonly List<Entry> queue = new List<Entry>();
        readonly Dictionary<(int, int), ulong> holes = new Dictionary<(int, int), ulong>();
        // Scratch, reused every frame so the ring logic never allocates.
        readonly List<Entry> scratch = new List<Entry>();
        readonly Dictionary<TileKey, double> wantedFine = new Dictionary<TileKey, double>();
        readonly List<KeyValuePair<TileKey, double>> wantedSorted = new List<KeyValuePair<TileKey, double>>();
        readonly HashSet<TileKey> keepFine = new HashSet<TileKey>();
        readonly List<Utm33> fallbackPoint = new List<Utm33>(1) { default };
        // The fine tiles within FineBand of the road points, each once, in the order the points first reach them (see UpdateFine).
        readonly List<TileKey> fineCandidates = new List<TileKey>();
        readonly HashSet<TileKey> fineCandidateSet = new HashSet<TileKey>();
        int fineCandidatesStamp = -1;
        // Prefetch path (the route ahead on a stage): coarse tiles under it load behind the ring and are not dropped by distance;
        // the fine tiles within RouteFineBand of it, by metres along it (worked out again when the path changes).
        readonly List<Utm33> prefetch = new List<Utm33>();
        readonly List<KeyValuePair<TileKey, double>> routeFine = new List<KeyValuePair<TileKey, double>>();
        readonly Dictionary<TileKey, double> routeFineAlong = new Dictionary<TileKey, double>();
        readonly HashSet<TileKey> routeBeside = new HashSet<TileKey>();
        bool routeFineDirty;
        readonly HashSet<TileKey> prefetchKeys = new HashSet<TileKey>();
        /// <summary>Metres along the prefetch path to where it first enters each coarse tile of its corridor (the tile and its 8 neighbours).</summary>
        readonly Dictionary<TileKey, double> routeAlong = new Dictionary<TileKey, double>();
        static readonly Comparison<KeyValuePair<TileKey, double>> byDistance = (a, b) => a.Value.CompareTo(b.Value);
        // Ties broken by the key: the held set must not flip between frames (a ready tile dropped and fetched again).
        static readonly Comparison<KeyValuePair<TileKey, double>> byAlong = (a, b) =>
        {
            int c = a.Value.CompareTo(b.Value);
            if (c != 0) return c;
            c = a.Key.J.CompareTo(b.Key.J);
            return c != 0 ? c : a.Key.I.CompareTo(b.Key.I);
        };

        /// <summary>A tile is wanted: allocate its resources (it is still Queued until dequeued and loaded).</summary>
        public event Action<TileKey> Created;
        /// <summary>A tile is dropped in whatever state it was; release its resources.</summary>
        public event Action<TileKey> Disposed;

        public int Count => tiles.Count;
        public IEnumerable<TileKey> Keys => tiles.Keys;
        public bool Contains(TileKey k) => tiles.ContainsKey(k);
        /// <summary>Every wanted tile is Ready: nothing queued or loading.</summary>
        public bool AllReady { get { foreach (var e in tiles.Values) if (e.State != TileState.Ready) return false; return true; } }
        public bool IsReady(TileKey k) => tiles.TryGetValue(k, out var e) && e.State == TileState.Ready;
        public bool TryGetState(TileKey k, out TileState s) { if (tiles.TryGetValue(k, out var e)) { s = e.State; return true; } s = default; return false; }

        /// <summary>
        /// The neighbours of a route tile that the stage prefetch takes: every one (the 3 × 3 block) at full budget; below it
        /// (DETAIL RANGE NEAR) only those the line passes within the near lead ring (<see cref="LoadRadius"/> × <see cref="Budget"/>)
        /// of. The whole block round every tile of 6 km of stage was ~20 coarse tiles with their roads, houses and scenery, several
        /// times NEAR's own rings (Android, 2026-12-19, tasks/plan_20261219_android_heap.md).
        /// </summary>
        public double PrefetchSide => Budget < 1f ? LoadRadius * Budget : double.PositiveInfinity;

        /// <summary>
        /// The route ahead of the car, in order from the car (GameController.PrefetchStage): the coarse tiles under it and their
        /// neighbours (<see cref="PrefetchSide"/>; a tile's roads show only with its neighbours' that the world wants, RoadRegions.Showable) are fetched by distance along the route,
        /// ahead of ring tiles farther out than that, and are not dropped by distance; the fine tiles are then the ones within
        /// <see cref="RouteFineBand"/> of it (<see cref="UpdateFine"/>) instead of those around the roads near the car. Pass null or
        /// an empty list to stop prefetching.
        /// </summary>
        public void SetPrefetchPath(IReadOnlyList<Utm33> points)
        {
            prefetch.Clear();
            if (points != null) prefetch.AddRange(points);
            routeFineDirty = true;
        }

        /// <summary>Metres along the prefetch path to the coarse tile's corridor (see <see cref="SetPrefetchPath"/>), NaN when it is off the route.</summary>
        public double RouteDistance(TileKey coarse) => routeAlong.TryGetValue(coarse, out var d) ? d : double.NaN;

        /// <summary>streamStats() of the JS: ready tiles per kind and how many are still queued or loading.</summary>
        public void CountTiles(out int coarseReady, out int fineReady, out int pending)
        {
            coarseReady = fineReady = pending = 0;
            foreach (var e in tiles.Values)
            {
                if (e.State != TileState.Ready) pending++;
                else if (e.Key.Kind == TileKind.Coarse) coarseReady++;
                else fineReady++;
            }
        }

        /// <summary>stream.js world.update: led point = focus + velocity direction × min(LEAD, speed × 3.5 s).</summary>
        public static Utm33 LedPoint(Utm33 focus, double2 velocity)
        {
            double speed = math.length(velocity);
            if (speed < 0.01) return focus;
            double lead = math.min(LeadDistance, speed * 3.5);
            return focus + velocity * (lead / speed);
        }

        /// <summary>
        /// Per frame. <paramref name="roadPoints"/> are road samples near the led point (fine tiles follow
        /// the roads, not the car); with none the led point itself is used, as fine.js does. <paramref name="pointsStamp"/> (≥ 0)
        /// is the same as last frame when the points are: the fine tiles they reach are not worked out again (a town has 5 000+
        /// points within 550 m, ~0.8 ms a frame in the editor). −1: work them out.
        /// </summary>
        public void Update(Utm33 focus, double2 velocity, IReadOnlyList<Utm33> roadPoints, int pointsStamp = -1)
        {
            var led = LedPoint(focus, velocity);
            if (Budget < 1f) led = new Utm33(focus.E + (led.E - focus.E) * Budget, focus.N + (led.N - focus.N) * Budget);   // the lead shrinks with the rings
            UpdateCoarse(focus, led);
            if (roadPoints == null || roadPoints.Count == 0) { fallbackPoint[0] = led; roadPoints = fallbackPoint; pointsStamp = -1; }
            UpdateFine(focus, roadPoints, pointsStamp);
        }

        void UpdateCoarse(Utm33 focus, Utm33 led)
        {
            // Lead ring (stream.js): LoadRadius around the point ahead of a moving car, nearest to it first.
            float load = LoadRadius * Budget;
            int r = (int)math.ceil(load / CoarseSize);
            var centre = TileKey.At(TileKind.Coarse, led);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var key = new TileKey(TileKind.Coarse, centre.I + di, centre.J + dj);
                    if (tiles.ContainsKey(key)) continue;
                    double d = key.RectDistance(led);
                    if (d > load) continue;
                    Create(key, d + (di == 0 && dj == 0 ? -10 : 0));   // the tile under the led point first
                }
            // View ring: everything the camera can see around the car, out to just past the horizon. Queued after
            // the lead ring at equal distance (+LoadRadius), so the road ahead still comes first.
            r = (int)math.ceil(ViewRadius / CoarseSize);
            var home = TileKey.At(TileKind.Coarse, focus);
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    var key = new TileKey(TileKind.Coarse, home.I + di, home.J + dj);
                    if (tiles.ContainsKey(key)) continue;
                    double d = key.RectDistance(focus);
                    if (d > ViewRadius) continue;
                    Create(key, load + d);
                }
            prefetchKeys.Clear(); routeAlong.Clear();
            double along = 0, side = PrefetchSide;
            for (int n = 0; n < prefetch.Count; n++)
            {
                if (n > 0) along += math.distance(new double2(prefetch[n].E, prefetch[n].N), new double2(prefetch[n - 1].E, prefetch[n - 1].N));
                var under = TileKey.At(TileKind.Coarse, prefetch[n]);
                if (routeAlong.ContainsKey(under) && double.IsPositiveInfinity(side)) continue;
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        var key = new TileKey(TileKind.Coarse, under.I + di, under.J + dj);
                        if ((di != 0 || dj != 0) && key.RectDistance(prefetch[n]) > side) continue;   // NEAR: a neighbour the line passes near
                        if (!prefetchKeys.Add(key)) continue;
                        double p = along + (di == 0 && dj == 0 ? 0 : CoarseSize * 0.25);   // the tile under the route before its sides
                        routeAlong[key] = p;
                        if (tiles.TryGetValue(key, out var e)) { if (e.State == TileState.Queued && e.Priority > p) e.Priority = p; continue; }
                        Create(key, p);
                    }
            }
            scratch.Clear();
            foreach (var e in tiles.Values)
            {
                if (e.Key.Kind != TileKind.Coarse || prefetchKeys.Contains(e.Key)) continue;
                double d = e.Key.RectDistance(focus);
                if (e.State == TileState.Ready ? d > DropRadius : (e.State == TileState.Queued && d > DropRadius + CoarseSize)) scratch.Add(e);
            }
            for (int i = 0; i < scratch.Count; i++) Drop(scratch[i]);
        }

        /// <summary>
        /// fine.js wanted/pick: tiles within FINE_BAND of a road point and within KEEP of the car, nearest first, MAX_LIVE held.
        /// On a stage (a prefetch path): the tiles within <see cref="RouteFineBand"/> of the route ahead, by metres along it,
        /// <see cref="RouteFineMaxLive"/> held, and any other fine tile dropped (behind the car, or a road off the route).
        /// </summary>
        void UpdateFine(Utm33 focus, IReadOnlyList<Utm33> roadPoints, int pointsStamp)
        {
            bool route = prefetch.Count > 0;
            int maxLive = (int)math.ceil((route ? RouteFineMaxLive : FineMaxLive) * math.max(Budget, 0.5f));
            List<KeyValuePair<TileKey, double>> wanted = route ? RouteFine() : wantedSorted;
            if (!route) WantedNearRoads(focus, roadPoints, pointsStamp);
            keepFine.Clear();
            for (int i = 0; i < wanted.Count && keepFine.Count < maxLive; i++)
                if (FineAllowed == null || FineAllowed(wanted[i].Key)) keepFine.Add(wanted[i].Key);

            scratch.Clear();
            int live = 0;
            foreach (var e in tiles.Values)
            {
                if (e.Key.Kind != TileKind.Fine) continue;
                if (!keepFine.Contains(e.Key) && (route || e.State == TileState.Queued || e.Key.RectDistance(focus) > FineKeep)) scratch.Add(e);
                else live++;
            }
            for (int i = 0; i < scratch.Count; i++) Drop(scratch[i]);
            for (int i = 0; i < wanted.Count && live < maxLive; i++)
            {
                var key = wanted[i].Key;
                if (!keepFine.Contains(key)) continue;
                if (tiles.TryGetValue(key, out var e)) { if (e.State == TileState.Queued) e.Priority = wanted[i].Value; continue; }
                if (key.RectDistance(focus) > FineHold) continue;   // the start: only the car's ground at 1 m
                Create(key, wanted[i].Value);
                live++;
            }
        }

        /// <summary>
        /// The fine tiles within <see cref="RouteFineBand"/> of the prefetch path (rectangle distance to a point of the line walked in
        /// <see cref="RouteStep"/> steps), each with the metres along the path to where the band first reaches it, in that order.
        /// </summary>
        List<KeyValuePair<TileKey, double>> RouteFine()
        {
            if (!routeFineDirty) return routeFine;
            routeFineDirty = false;
            routeFine.Clear(); routeFineAlong.Clear(); routeBeside.Clear();
            double along = 0;
            for (int n = 0; n < prefetch.Count; n++)
            {
                var b = prefetch[n];
                var a = n > 0 ? prefetch[n - 1] : b;
                double len = math.distance(new double2(a.E, a.N), new double2(b.E, b.N));
                int steps = n > 0 ? math.max(1, (int)math.ceil(len / RouteStep)) : 1;
                for (int k = 1; k <= steps; k++)
                {
                    double t = n > 0 ? (double)k / steps : 1;
                    var p = new Utm33(a.E + (b.E - a.E) * t, a.N + (b.N - a.N) * t);
                    double at = along + len * t;
                    int i0 = (int)math.floor((p.E - RouteFineBand) / FineSize), i1 = (int)math.floor((p.E + RouteFineBand) / FineSize);
                    int j0 = (int)math.floor((p.N - RouteFineBand) / FineSize), j1 = (int)math.floor((p.N + RouteFineBand) / FineSize);
                    for (int tj = j0; tj <= j1; tj++)
                        for (int ti = i0; ti <= i1; ti++)
                        {
                            var key = new TileKey(TileKind.Fine, ti, tj);
                            double off = key.RectDistance(p);
                            if (off <= FineBand) routeBeside.Add(key);
                            if (off <= RouteFineBand && !routeFineAlong.ContainsKey(key)) routeFineAlong.Add(key, at);
                        }
                }
                along += len;
            }
            foreach (var kv in routeFineAlong) routeFine.Add(kv);
            routeFine.Sort(byAlong);
            return routeFine;
        }

        /// <summary>fine.js wanted: the tiles within FINE_BAND of a road point and within KEEP of the car, nearest first, into <see cref="wantedSorted"/>.</summary>
        void WantedNearRoads(Utm33 focus, IReadOnlyList<Utm33> roadPoints, int pointsStamp)
        {
            if (pointsStamp < 0 || pointsStamp != fineCandidatesStamp)
            {
                fineCandidates.Clear(); fineCandidateSet.Clear();
                for (int n = 0; n < roadPoints.Count; n++)
                {
                    var p = roadPoints[n];
                    int i0 = (int)math.floor((p.E - FineBand) / FineSize), i1 = (int)math.floor((p.E + FineBand) / FineSize);
                    int j0 = (int)math.floor((p.N - FineBand) / FineSize), j1 = (int)math.floor((p.N + FineBand) / FineSize);
                    for (int tj = j0; tj <= j1; tj++)
                        for (int ti = i0; ti <= i1; ti++)
                        {
                            var key = new TileKey(TileKind.Fine, ti, tj);
                            if (fineCandidateSet.Add(key)) fineCandidates.Add(key);
                        }
                }
                fineCandidatesStamp = pointsStamp;
            }
            wantedFine.Clear();
            for (int n = 0; n < fineCandidates.Count; n++)
            {
                var key = fineCandidates[n];
                double d = key.RectDistance(focus);
                if (d <= FineKeep) wantedFine.Add(key, d);
            }
            wantedSorted.Clear();
            foreach (var kv in wantedFine) wantedSorted.Add(kv);
            wantedSorted.Sort(byDistance);
        }

        void Create(TileKey key, double priority)
        {
            var e = new Entry { Key = key, State = TileState.Queued, Priority = priority };
            tiles.Add(key, e);
            queue.Add(e);
            Created?.Invoke(key);
        }

        void Drop(Entry e)
        {
            tiles.Remove(e.Key);
            if (e.State == TileState.Queued) queue.Remove(e);
            if (e.Key.Kind == TileKind.Fine && e.State == TileState.Ready) SetHole(e.Key, false);
            Disposed?.Invoke(e.Key);
        }

        /// <summary>The most urgent queued tile (fine tiles before coarse: they are small and under the car), now Loading.</summary>
        public bool TryDequeue(out TileKey key)
        {
            int best = -1;
            double bestP = double.PositiveInfinity;
            for (int i = 0; i < queue.Count; i++)
            {
                double p = queue[i].Priority + (queue[i].Key.Kind == TileKind.Coarse ? 1e4 : 0);
                if (p < bestP) { bestP = p; best = i; }
            }
            if (best < 0) { key = default; return false; }
            var e = queue[best];
            queue.RemoveAt(best);
            e.State = TileState.Loading;
            key = e.Key;
            return true;
        }

        public void MarkReady(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var e)) return;
            e.State = TileState.Ready;
            if (key.Kind == TileKind.Fine) SetHole(key, true);
        }

        /// <summary>A fetch failed: back in the queue behind everything else, like stream.js (`priority += 1e6`).</summary>
        public void Fail(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var e) || e.State != TileState.Loading) return;
            e.State = TileState.Queued;
            e.Priority += 1e6;
            queue.Add(e);
        }

        /// <summary>Bit (fi mod 8) + 8 × (fj mod 8) set for every ready fine tile inside coarse tile (ci, cj): the coarse ground is hidden there.</summary>
        public ulong HoleMask(int ci, int cj) => holes.TryGetValue((ci, cj), out var m) ? m : 0UL;

        void SetHole(TileKey fine, bool on)
        {
            int ci = (int)math.floor(fine.I / (double)FinePerCoarse), cj = (int)math.floor(fine.J / (double)FinePerCoarse);
            int bit = (fine.I - ci * FinePerCoarse) + FinePerCoarse * (fine.J - cj * FinePerCoarse);
            holes.TryGetValue((ci, cj), out var m);
            m = on ? m | (1UL << bit) : m & ~(1UL << bit);
            if (m == 0) holes.Remove((ci, cj)); else holes[(ci, cj)] = m;
        }
    }
}
