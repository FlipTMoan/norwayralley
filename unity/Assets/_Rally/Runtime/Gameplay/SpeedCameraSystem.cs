using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>One speed-camera fine (or report) in the stage.</summary>
    public sealed class SpeedTicket
    {
        public string Camera;
        /// <summary>An average-speed section (Streknings-ATK), not a spot check.</summary>
        public bool Section;
        public SpeedFine Fine;
        public Utm33 At;
        /// <summary>"SPEED CAMERA · 87 km/h in a 60 zone" / "AVERAGE SPEED CHECK · 87 km/h over 3.2 km in a 60 zone".</summary>
        public string Headline;
        /// <summary>"Ringebu mot Dombås (P1) · fined at 84 km/h" — the camera and the speed after the deduction.</summary>
        public string Detail;
        /// <summary>One line of the stage's list: "NOK 5 950 · 2 PRIKKER — 87/60 Ringebu mot Dombås (P1)".</summary>
        public string Line => $"{Fine.Outcome} — {Fine.RegisteredKmh}/{Fine.LimitKmh} {Camera}";
    }

    /// <summary>
    /// The speed cameras (ATK) of the loaded coarse tiles. Per tile it asks NVDB for its 162 ATK-punkt and 823 Streknings-ATK
    /// (<see cref="NvdbSpeedCameras"/>, its own lane: NVDB's pause (<see cref="ServiceBreakers.Nvdb"/>) and
    /// <see cref="CircuitBreaker.RetryMs"/> as the other NVDB data, never holding up the roads), places the boxes
    /// (<see cref="SpeedCameraPlacement"/>) once the tile's roads are drawn, and draws them (<see cref="SpeedCameraLayer"/>).
    /// While racing, a car that crosses a point camera's gate in its direction above the posted limit (NVDB 105, the signs'
    /// data) is flashed and fined at the Norwegian rates (<see cref="SpeedFines"/>, the measuring deduction first); through a
    /// section it is fined on its average speed between the two ends. No time penalty: the fines are counted
    /// (<see cref="Tickets"/>, <see cref="TotalNok"/>) and cleared at a new start. After a flash the nearest road webcam
    /// (<see cref="WebcamList"/>) is offered to the HUD (<see cref="WebcamReady"/>).
    /// </summary>
    public sealed class SpeedCameraSystem : IDisposable
    {
        /// <summary>Gates are checked within this distance of the car.</summary>
        public const double CheckRadius = 80;
        /// <summary>A frame's move longer than this is a placement (restart, reset), not driving: no gate is crossed.</summary>
        public const double JumpMetres = 40;
        /// <summary>One camera fines once per this many seconds.</summary>
        public const float Cooldown = 3f;
        /// <summary>The screen flash after a camera fires, seconds.</summary>
        public const float FlashSeconds = 0.35f;

        sealed class TileCams { public SpeedCameraSet Data; public bool Placed; public readonly List<long> Sites = new List<long>(); public readonly List<long> Sections = new List<long>(); }

        /// <summary>The fetch (null: no cameras, as with the offline sources).</summary>
        public Func<Bounds25833, CancellationToken, Task<SpeedCameraSet>> Source;
        public CircuitBreaker Breaker;
        public Func<double, CancellationToken, Task> Delay = (ms, ct) => Task.Delay(TimeSpan.FromMilliseconds(ms), ct);
        public WebcamList Webcams;
        /// <summary>A camera fired (the HUD flashes, shows the ticket).</summary>
        public event Action<SpeedTicket> Flashed;
        /// <summary>The webcam nearest a flash, and its distance (m).</summary>
        public event Action<Webcam, double> WebcamReady;

        readonly IRoadQuery roads;
        readonly Func<Utm33, bool> inTunnel;
        readonly Func<Utm33, int> limitAt;
        readonly SpeedCameraLayer layer;
        readonly GameFlow flow;
        readonly Dictionary<TileKey, TileCams> tiles = new Dictionary<TileKey, TileCams>();
        readonly Dictionary<long, CameraSite> sites = new Dictionary<long, CameraSite>(LongKeys.Comparer);
        readonly Dictionary<long, AtkSection> sections = new Dictionary<long, AtkSection>(LongKeys.Comparer);
        readonly Dictionary<long, double> entered = new Dictionary<long, double>(LongKeys.Comparer);
        readonly Dictionary<long, double> lastFired = new Dictionary<long, double>(LongKeys.Comparer);
        readonly CancellationTokenSource cts = new CancellationTokenSource();
        readonly List<TileKey> gone = new List<TileKey>();
        double clock;
        double2? last;

        public readonly List<SpeedTicket> Tickets = new List<SpeedTicket>();
        public int TotalNok { get; private set; }
        /// <summary>The screen flash is on until this <see cref="Clock"/> time.</summary>
        public double FlashUntil { get; private set; } = double.NegativeInfinity;
        public double Clock => clock;
        public int SiteCount => sites.Count;
        public int SectionCount => sections.Count;

        public SpeedCameraSystem(IRoadQuery roads, Func<Utm33, bool> inTunnel, Func<Utm33, int> limitAt, SpeedCameraLayer layer, GameFlow flow)
        {
            this.roads = roads; this.inTunnel = inTunnel; this.limitAt = limitAt; this.layer = layer; this.flow = flow;
            if (flow != null) flow.PhaseChanged += OnPhase;
        }

        void OnPhase(Phase p) { if (p == Phase.Countdown || p == Phase.Intro || p == Phase.Loading) ClearTickets(); }

        public void ClearTickets() { Tickets.Clear(); TotalNok = 0; entered.Clear(); last = null; }

        /// <summary>Tiles still without their camera answer, for the "waiting for" line.</summary>
        public int Outstanding { get { if (Source == null) return 0; int n = 0; foreach (var t in tiles.Values) if (t.Data == null) n++; return n; } }

        /// <summary>
        /// Once per frame: follow the live coarse tiles (<paramref name="live"/>; new ones are asked for, dropped ones lose their
        /// cameras), place a tile's cameras once <paramref name="roadsIn"/> says its roads are drawn, then check the gates the
        /// car crossed since the last frame (only while <paramref name="armed"/>: racing).
        /// </summary>
        public void Update(ICollection<TileKey> live, Func<TileKey, bool> roadsIn, Utm33 car, float3 carWorld, float speedKmh, bool armed, float dt)
        {
            clock += dt;
            if (live != null)
            {
                foreach (var k in live)
                    if (k.Kind == TileKind.Coarse && !tiles.ContainsKey(k)) { var t = new TileCams(); tiles[k] = t; if (Source != null) _ = Ask(k, t); }
                gone.Clear();
                foreach (var k in tiles.Keys) if (!live.Contains(k)) gone.Add(k);
                foreach (var k in gone) RemoveTile(k);
                foreach (var kv in tiles)
                    if (kv.Value.Data != null && !kv.Value.Placed && roadsIn != null && roadsIn(kv.Key)) Place(kv.Key, kv.Value);
            }
            layer?.Update(car, carWorld);
            var at = new double2(car.E, car.N);
            if (!armed) { last = null; return; }
            if (last.HasValue && math.distance(last.Value, at) <= JumpMetres) Check(last.Value, at, speedKmh);
            else if (last.HasValue) entered.Clear();   // a placement: a section run does not survive it
            last = at;
        }

        async Task Ask(TileKey key, TileCams t)
        {
            for (;;)
            {
                SpeedCameraSet value = null;
                if (Breaker == null || !Breaker.IsOpen)
                {
                    try { value = await Source(key.Bounds, cts.Token); }
                    catch (OperationCanceledException) when (cts.IsCancellationRequested) { return; }
                    catch (Exception e) { RallyLog.Info($"overlay: {key} NVDB speed cameras failed: {e.Message}"); }
                    if (value == null && Breaker != null && !Breaker.IsOpen)
                    {
                        Breaker.Trip();
                        RallyLog.Warn($"overlay: NVDB paused {CircuitBreaker.OpenMs / 1000:0} s (NVDB speed cameras of {key} got no answer); other data keeps loading");
                    }
                }
                if (cts.IsCancellationRequested || !tiles.TryGetValue(key, out var cur) || cur != t) return;
                if (value != null)
                {
                    t.Data = value;
                    RallyLog.Info($"overlay: {key} NVDB speed cameras: {value.Points.Count} boxes, {value.Sections.Count} average-speed sections");
                    return;
                }
                double ms = Breaker != null && Breaker.IsOpen ? Math.Max(1000, Breaker.RemainingMs) : CircuitBreaker.RetryMs;
                RallyLog.Info($"overlay: {key} NVDB speed cameras: no answer, asking again in {ms / 1000:0} s");
                try { await Delay(ms, cts.Token); }
                catch (OperationCanceledException) { return; }
            }
        }

        void Place(TileKey key, TileCams t)
        {
            t.Placed = true;
            var placed = SpeedCameraPlacement.Place(t.Data, roads, key.Bounds, inTunnel, out var st);
            foreach (var s in placed) AddSite(s, t);
            int newSections = 0;
            foreach (var s in t.Data.Sections)
                if (!sections.ContainsKey(s.Id) && key.Bounds.Contains(s.Line[0])) { sections[s.Id] = s; t.Sections.Add(s.Id); newSections++; }
            RallyLog.Info($"overlay: {key} speed cameras: {st.Placed} boxes placed ({st.Hidden} in tunnels / on bridges, not drawn; {st.Both} watching both ways), {st.OffRoad} away from the drawn roads, {newSections} average-speed sections start here");
        }

        void AddSite(CameraSite s, TileCams t)
        {
            if (sites.ContainsKey(s.Id)) return;
            sites[s.Id] = s;
            t?.Sites.Add(s.Id);
            layer?.Add(s);
        }

        /// <summary>A site outside the tile lanes (tests, tools).</summary>
        public void AddSite(CameraSite s) => AddSite(s, null);

        /// <summary>A section outside the tile lanes (tests, tools).</summary>
        public void AddSection(AtkSection s) { if (s != null && s.Line.Count >= 2) sections[s.Id] = s; }

        void RemoveTile(TileKey key)
        {
            if (!tiles.TryGetValue(key, out var t)) return;
            foreach (var id in t.Sites) { sites.Remove(id); layer?.Remove(id); }
            foreach (var id in t.Sections) { sections.Remove(id); entered.Remove(id); }
            tiles.Remove(key);
        }

        void Check(double2 a, double2 b, float speedKmh)
        {
            foreach (var s in sites.Values)
            {
                if (s.SectionId != 0) continue;   // a section's end box measures the average, below
                var g = SpeedCameraRules.P(s.Gate);
                if (math.distancesq(g, b) > CheckRadius * CheckRadius || !SpeedCameraRules.Crossed(a, b, s)) continue;
                if (lastFired.TryGetValue(s.Id, out var tf) && clock - tf < Cooldown) continue;
                int limit = limitAt != null ? limitAt(s.Gate) : 0;
                var fine = SpeedFines.Assess(limit, speedKmh, limit >= 100);
                RallyLog.Info($"speed camera: passed {s.Name} at {speedKmh:0.0} km/h, limit {limit} → {(fine.Offence ? fine.Outcome : "no offence")}");
                if (!fine.Offence) continue;
                lastFired[s.Id] = clock;
                layer?.Fire(s.Id);
                Ticket(new SpeedTicket
                {
                    Camera = s.Name ?? "ATK", Fine = fine, At = s.Gate,
                    Headline = $"SPEED CAMERA · {(int)speedKmh} km/h in a {limit} zone",
                    Detail = $"{s.Name} · fined at {fine.RegisteredKmh} km/h",
                });
            }
            foreach (var sec in sections.Values)
            {
                var line = sec.Line;
                var d0 = SpeedCameraRules.EndDirection(line, false);
                if (SpeedCameraRules.Crossed(a, b, SpeedCameraRules.P(line[0]), d0, SpeedCameraRules.SectionGateHalf, d0))
                {
                    entered[sec.Id] = clock;
                    RallyLog.Info($"speed camera: entered the average-speed section {sec.Name} ({sec.Length / 1000:0.0} km)");
                    continue;
                }
                if (!entered.TryGetValue(sec.Id, out var t0)) continue;
                var d1 = SpeedCameraRules.EndDirection(line, true);
                if (!SpeedCameraRules.Crossed(a, b, SpeedCameraRules.P(line[line.Count - 1]), d1, SpeedCameraRules.SectionGateHalf, d1)) continue;
                entered.Remove(sec.Id);
                double avg = SpeedCameraRules.AverageKmh(sec.Length, clock - t0);
                int limit = limitAt != null ? limitAt(line[line.Count - 1]) : 0;
                var fine = SpeedFines.Assess(limit, avg, limit >= 100);
                RallyLog.Info($"speed camera: section {sec.Name}: {sec.Length:0} m in {clock - t0:0.0} s = {avg:0.0} km/h, limit {limit} → {(fine.Offence ? fine.Outcome : "no offence")}");
                if (!fine.Offence) continue;
                Ticket(new SpeedTicket
                {
                    Camera = sec.Name ?? "Streknings-ATK", Section = true, Fine = fine, At = line[line.Count - 1],
                    Headline = $"AVERAGE SPEED CHECK · {(int)avg} km/h over {sec.Length / 1000:0.0} km in a {limit} zone",
                    Detail = $"{sec.Name} · fined at {fine.RegisteredKmh} km/h",
                });
            }
        }

        void Ticket(SpeedTicket t)
        {
            Tickets.Add(t);
            TotalNok += t.Fine.Nok;
            FlashUntil = clock + FlashSeconds;
            RallyLog.Info($"speed camera: {t.Headline} — {t.Fine.Outcome} (stage total NOK {SpeedFines.Nok(TotalNok)}, {Tickets.Count} tickets)");
            Flashed?.Invoke(t);
            if (Webcams != null && WebcamReady != null) _ = OfferWebcam(t.At);
        }

        async Task OfferWebcam(Utm33 at)
        {
            var list = await Webcams.Load(cts.Token);
            if (list == null || cts.IsCancellationRequested) return;
            var cam = WebcamList.Nearest(list, at, out double dist);
            if (cam != null) WebcamReady?.Invoke(cam, dist);
        }

        /// <summary>"FINES NOK 9 300 (2)"; empty without a ticket.</summary>
        public string TotalText => Tickets.Count == 0 ? "" : $"SPEED FINES NOK {SpeedFines.Nok(TotalNok)} ({Tickets.Count})";

        public void Dispose()
        {
            cts.Cancel();
            if (flow != null) flow.PhaseChanged -= OnPhase;
            layer?.Dispose();
        }
    }
}
