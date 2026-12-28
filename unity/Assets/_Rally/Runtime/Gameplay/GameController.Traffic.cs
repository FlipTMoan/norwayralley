using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Traffic;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>TRAFFIC setting (tasks/plan_20261212_traffic.md): live vehicles at most 0 / 12 / 32.</summary>
    public enum TrafficLevel { Off, Low, Normal }

    /// <summary>
    /// Road traffic, phase P1 (tasks/plan_20261212_traffic.md): computer-driven cars and vans on the loaded roads round the player
    /// (Rally.Traffic: TrafficNet lane links, TrafficSim IDM following and the junction box lock, TrafficView instanced bodies). NORMAL by default
    /// (owner 2026-12-24); <c>&amp;traffic=off|low|normal</c> in the link, or the player's own choice (localStorage <c>rally.traffic</c>), wins. Traffic is
    /// local to this client (not sent to a friends room). The lane graph is rebuilt in WorkBudget slices when the road graph changed (at most
    /// every <see cref="TrafficNetEvery"/> s); the sim steps after the player's car, the player is its leader and obstacle, and a contact
    /// pushes and damages the player's car by the masses (<see cref="CarController.ApplyCarHit"/>). FrameProbe ".traffic" and
    /// ".traffic.draw"; with <c>?probe</c> the average and p95 per frame are logged every 10 s ("traffic:").
    /// </summary>
    public sealed partial class GameController
    {
        const float TrafficNetEvery = 3f;
        /// <summary>The longest frame the traffic follows in full near roadworks (s).</summary>
        const float TrafficCatchUp = 0.25f;
        /// <summary>Animals within this many metres of the player are obstacles for the traffic (the actors live only near the player).</summary>
        const float TrafficAnimalReach = 600f;
        TrafficNet trafficNet;
        TrafficSim trafficSim;
        TrafficView trafficView;
        IEnumerator trafficBuild;
        float trafficNetAt = -999f;
        /// <summary>Owner 2026-12-24: "Default should be traffic normal".</summary>
        public const TrafficLevel TrafficDefault = TrafficLevel.Normal;
        TrafficLevel trafficLevel = TrafficDefault;
        bool trafficAsked;
        readonly List<TrafficObstacle> trafficObstacles = new List<TrafficObstacle>(4);
        readonly List<(Vector3 pos, Vector3 fwd, int paint)> trafficGhosts = new List<(Vector3, Vector3, int)>();
        readonly List<double2> trafficGhostsWas = new List<double2>();
        readonly List<float> trafficMs = new List<float>(1024);
        float trafficNextLog;

        /// <summary>The link's <c>&amp;traffic=off|low|normal</c>, null without it. Pure, for tests.</summary>
        public static TrafficLevel? TrafficFromQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("traffic=", StringComparison.Ordinal)) return ParseTraffic(part.Substring(8));
            return null;
        }

        public static TrafficLevel? ParseTraffic(string v)
        {
            switch ((v ?? "").ToLowerInvariant())
            {
                case "off": case "0": return TrafficLevel.Off;
                case "low": case "1": return TrafficLevel.Low;
                case "normal": case "on": case "2": return TrafficLevel.Normal;
                default: return null;
            }
        }

        /// <summary>Live vehicles at most for a level.</summary>
        public static int TrafficCap(TrafficLevel l) => l == TrafficLevel.Normal ? 32 : l == TrafficLevel.Low ? 12 : 0;

        /// <summary>Spawn ring and draw ranges on the phone budget / NEAR detail range (desktop: TrafficSim.SpawnMax, TrafficView 1000 m).</summary>
        public const float TrafficNearReachM = 700f, TrafficNearFarM = 700f;

        /// <summary>
        /// What the machine allows (the owner's rule: every rendered feature throttled by the machine's performance): the cap, the spawn
        /// ring and the body / draw ranges for a level, on the phone budget (<paramref name="nearBudget"/>: half the cap, a 700 m ring)
        /// and at a QUALITY step (QualityLadder: FullTraffic off halves the cap and draws boxes beyond 120 m, FarTraffic off draws none
        /// beyond 300 m and spawns within 600 m). Pure, for tests.
        /// </summary>
        public static (int cap, float reach, float nearM, float farM) TrafficLimits(TrafficLevel l, bool nearBudget, int step)
        {
            int cap = TrafficCap(l);
            if (nearBudget) cap = (cap + 1) / 2;
            cap = (int)math.ceil(cap * QualityLadder.TrafficShare(step));
            float reach = QualityLadder.TrafficReachM(nearBudget ? TrafficNearReachM : TrafficSim.SpawnMax, step);
            float far = QualityLadder.TrafficFarM(nearBudget ? TrafficNearFarM : 1000f, step);
            float near = math.min(QualityLadder.TrafficNearM(300f, step), far);
            return (cap, reach, near, far);
        }

        /// <summary>The full traffic bodies, wheels and skins (TrafficView.Detailed): not on the phone budget, nor once QUALITY turns full traffic
        /// off; every level is then one step coarser. Pure, for tests.</summary>
        public static bool TrafficDetailed(bool nearBudget, int step) => !nearBudget && QualityLadder.IsOn(QualityFeature.FullTraffic, step);

        /// <summary>The nearest body level's range: 60 m (plan §1.4), 30 m without <see cref="TrafficDetailed"/>. Pure, for tests.</summary>
        public static float TrafficLod0M(bool nearBudget, int step) => TrafficDetailed(nearBudget, step) ? 60f : 30f;

        TrafficLevel TrafficWanted()
        {
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;
            if (Application.isBatchMode) return TrafficFromQuery(query) ?? TrafficLevel.Off;   // surveys, pictures and tests of the world: other cars only when asked for
#endif
            return TrafficFromQuery(query) ?? ParseTraffic(BrowserDom.LocalGet("rally.traffic")) ?? TrafficDefault;
        }

        /// <summary>The traffic sim (surveys, tests); null when off.</summary>
        public TrafficSim Traffic => trafficSim;

        void UpdateTraffic(float dt)
        {
            if (!trafficAsked) { trafficLevel = TrafficWanted(); trafficAsked = true; if (trafficLevel != TrafficLevel.Off) RallyLog.Info($"traffic: {trafficLevel} (cap {TrafficCap(trafficLevel)})"); }
            if (trafficLevel == TrafficLevel.Off || car == null || roads == null || RaceRunning) { StopTraffic(); DrawCars(); return; }   // a race runs on a closed road: the AI drivers use its whole width
            long t0 = FrameProbe.Start(), w0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (trafficNet == null)
            {
                trafficNet = new TrafficNet { Shut = l => border != null && border.Shuts(l) };   // GameController.Border.cs
                trafficSim = new TrafficSim(trafficNet);
            }
            var lim = TrafficLimits(trafficLevel, world != null && world.Scheduler.Budget < 1f, QualityLadder.Current);
            trafficSim.Cap = lim.cap; trafficSim.Reach = lim.reach;
            // The lane graph: rebuilt in slices when the roads changed; the old one serves meanwhile.
            if (trafficBuild == null && trafficNet.Stale(roads) && Time.unscaledTime - trafficNetAt > TrafficNetEvery)
            {
                trafficBuild = trafficNet.BuildSteps(roads, null);
                trafficNetAt = Time.unscaledTime;
            }
            if (trafficBuild != null && !trafficBuild.MoveNext())
            {
                trafficBuild = null;
                trafficSim.Remap();
            }
            ref var s = ref car.State;
            var me = FloatingOrigin.ToUtm(s.Pos);
            var fwd = CarSim.Forward(s.Yaw);
            var view = MainCamera != null ? math.normalizesafe(((float3)MainCamera.transform.forward).xz, fwd) : fwd;
            trafficObstacles.Clear();
            trafficObstacles.Add(new TrafficObstacle
            {
                Position = new double2(me.E, me.N) + (double2)(fwd * car.Spec.BodyZ), Velocity = s.Vel, Forward = fwd,
                HalfLength = car.Spec.BodySize.z * 0.5f, HalfWidth = car.Spec.BodySize.x * 0.5f, Mass = car.Spec.Mass,
            });
            // Friends' cars (ghosts) are leaders and obstacles too (plan §3.4), never contacts: a friend is not driven through.
            if (session != null && !session.Closed && Ghosts != null) Ghosts.Shown(trafficGhosts); else trafficGhosts.Clear();
            AddGhostObstacles(trafficGhosts, trafficGhostsWas, dt, trafficObstacles);
            // Animals in the road (plan P2): leaders, so the traffic stops for a moose in its lane; never a contact (only the player is one).
            if (actors != null)
                foreach (var animal in actors.Live)
                {
                    var u = FloatingOrigin.ToUtm(animal.Pos);
                    var ap = new double2(u.E, u.N);
                    if (math.distancesq(ap, new double2(me.E, me.N)) > TrafficAnimalReach * TrafficAnimalReach) continue;
                    trafficObstacles.Add(new TrafficObstacle { Position = ap, Forward = new double2(0, 1), HalfLength = 1.3f, HalfWidth = 1.3f, Mass = 400f });
                }
            var hour = Sky != null ? (float)OsloTime.ToLocal(Sky.Utc).TimeOfDay.TotalHours : 12f;
            trafficSim.Density = TrafficSim.HourFactor(hour);
            trafficSim.Dark = SceneState.Current.ExposureEv < HeadlightRule.HighBelowEv;
            // The signals the AI obeys (plan P2): the plants within the ring, on the signals' own clock.
            trafficSim.Plants.Clear();
            if (trafficSignals != null) { trafficSignals.PlantsNear(new double2(me.E, me.N), trafficSim.SpawnRadius + 200f, trafficSim.Plants); trafficSim.SignalTime = trafficSignals.Clock(); }
            trafficSim.Works.Clear();   // their lights are among the plants
            foreach (var w in works) if (math.distance(w.Site.Mid, new double2(me.E, me.N)) < trafficSim.SpawnRadius + 600f) trafficSim.Works.Add(w.Site);
            // A step is at most 0.05 s. Under 20 frames a second the traffic then runs slow, but the lights do not: at roadworks, where the one lane
            // must be empty before the other way gets green, a long frame is taken in several steps.
            for (float left = trafficSim.Works.Count > 0 ? math.min(dt, TrafficCatchUp) : math.min(dt, 0.05f); left > 0f;)
            {
                float step = math.min(left, 0.05f);
                left = left - step < 0.002f ? 0f : left - step;
                trafficSim.Step(step, new double2(me.E, me.N), view, trafficObstacles);
                if (gpsOn) { trafficSim.MakeWay(new double2(me.E, me.N), fwd, s.Speed); continue; }   // GameController.Gps.cs: no contacts
                foreach (var hit in trafficSim.Hits)
                {
                    // Impulse by the masses, restitution 0.15 (plan §2.6): a heavy vehicle stops the player.
                    float m = car.Spec.Mass, mv = hit.Mass;
                    float dv = 1.15f * hit.ClosingSpeed * mv / (m + mv);
                    var n = (float2)hit.Normal;
                    car.ApplyCarHit(n * dv, new float3(n.x, 0, n.y), hit.ClosingSpeed, mv);
                    RallyLog.Info(FormattableString.Invariant($"traffic: hit {VehicleSheet.All[trafficSim.Cars[hit.Car].Type].Id} at {hit.ClosingSpeed * 3.6f:0} km/h"));
                }
                // Solid: while the boxes overlap the player is pushed out and keeps no speed into the vehicle (it is never driven through).
                foreach (var push in trafficSim.Pushes)
                {
                    var n = (float2)push.Normal;
                    car.PushOut(n * push.Depth);
                    float into = math.dot(car.State.Vel, n);
                    if (into < 0f) car.ApplyCarHit(-n * into, new float3(n.x, 0, n.y), 0f, 0f);   // speedInto 0: no second damage
                }
                if (trafficSim.Pushes.Count > 0) break;   // the player's box has moved: the rest of the frame is let go
            }
            FrameProbe.Stop(".traffic", t0);
            DrawCars();
            if (!FrameProbe.Enabled) return;
            trafficMs.Add((float)MsSince(w0));
            if (Time.unscaledTime < trafficNextLog) return;
            trafficNextLog = Time.unscaledTime + 10f;
            if (trafficMs.Count == 0) return;
            trafficMs.Sort();
            double sum = 0; foreach (var x in trafficMs) sum += x;
            float p95 = trafficMs[Math.Min(trafficMs.Count - 1, (int)Math.Ceiling(0.95 * trafficMs.Count) - 1)];
            RallyLog.Info(FormattableString.Invariant(
                $"traffic: cap {trafficSim.Cap} ring {trafficSim.Reach:0} m draw {trafficView.FarM:0} m, avg {sum / trafficMs.Count:0.000} ms p95 {p95:0.000} ms max {trafficMs[trafficMs.Count - 1]:0.00} ms over {trafficMs.Count} frames, live {trafficSim.LiveCount}, drawn {trafficView.Drawn}, parked {trafficView.StillDrawn}, draws {trafficView.Draws}, nearest {trafficView.Nearest:0} m, lanes {trafficNet.Lanes.Count}"));
            trafficMs.Clear();
        }

        /// <summary>The traffic, when there is any, and the parked cars (GameController.ParkedCars.cs) in one view.</summary>
        void DrawCars()
        {
            bool still = parked != null && parked.Count > 0 && car != null && !(world.CameraInTube);
            if (trafficSim == null && !still) { if (parked == null) { trafficView?.Dispose(); trafficView = null; } return; }
            long t1 = FrameProbe.Start();
            trafficView ??= new TrafficView();
            bool near = world != null && world.Scheduler.Budget < 1f; int step = QualityLadder.Current;
            var lim = TrafficLimits(TrafficLevel.Normal, near, step);
            trafficView.NearM = lim.nearM; trafficView.FarM = lim.farM;
            trafficView.Detailed = TrafficDetailed(near, step) && trafficLevel != TrafficLevel.Off;   // TRAFFIC: OFF: the parked cars with the small skins, a quarter of the memory
            trafficView.Lod0M = math.min(TrafficLod0M(near, step), lim.nearM);
            trafficView.Dark = WindowLights.Darkness(SceneState.Current.ExposureEv);
            trafficView.Shadows = QualitySettings.shadows != ShadowQuality.Disable;
            trafficView.Draw(trafficSim, MainCamera, Time.timeAsDouble, null, still ? parked.Still : null, still ? parked.Count : 0, still ? parked.Reach : 0f);   // every camera, like the boats
            FrameProbe.Stop(".traffic.draw", t1);
        }

        /// <summary>
        /// Appends the shown ghosts (world position and forward) to <paramref name="into"/> as obstacles of a typical car, with the
        /// velocity from the nearest ghost of the frame before (<paramref name="was"/>, updated); 0 for a new one.
        /// </summary>
        public static void AddGhostObstacles(List<(Vector3 pos, Vector3 fwd, int paint)> ghosts, List<double2> was, float dt, List<TrafficObstacle> into)
        {
            int before = was.Count;
            for (int i = 0; i < ghosts.Count; i++)
            {
                var u = FloatingOrigin.ToUtm((float3)ghosts[i].pos);
                var p = new double2(u.E, u.N);
                double2 v = 0;
                double best = (3.0 + 70.0 * dt) * (3.0 + 70.0 * dt);   // at most ~250 km/h between frames
                for (int k = 0; k < before && dt > 1e-4f; k++)
                {
                    double d2 = math.distancesq(p, was[k]);
                    if (d2 < best) { best = d2; v = (p - was[k]) / dt; }
                }
                var f = math.normalizesafe(new double2(ghosts[i].fwd.x, ghosts[i].fwd.z), new double2(0, 1));
                into.Add(new TrafficObstacle { Position = p, Velocity = v, Forward = f, HalfLength = 2.2f, HalfWidth = 0.9f, Mass = 1400f });
                was.Add(p);
            }
            was.RemoveRange(0, before);
        }

        /// <summary>SETTINGS TRAFFIC: OFF / LOW / NORMAL, kept in localStorage rally.traffic (the link's &amp;traffic= wins at the next start).</summary>
        void StepTraffic(int dir)
        {
            if (!trafficAsked) { trafficLevel = TrafficWanted(); trafficAsked = true; }
            trafficLevel = (TrafficLevel)((((int)trafficLevel + dir) % 3 + 3) % 3);
            BrowserDom.LocalSet("rally.traffic", trafficLevel.ToString().ToLowerInvariant());
            RallyLog.Info($"traffic: {trafficLevel} (cap {TrafficCap(trafficLevel)}, settings)");
            ReplanPeople();   // GameController.People.cs: the cyclists and pedestrians follow TRAFFIC
        }

        void DisposeTraffic()
        {
            StopTraffic();
            trafficView?.Dispose(); trafficView = null;
        }

        /// <summary>No traffic; its view stays for the parked cars.</summary>
        void StopTraffic()
        {
            trafficSim = null; trafficNet = null; trafficBuild = null;
            trafficNetAt = -999f;
        }
    }
}
