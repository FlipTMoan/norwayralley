using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.Roads;
using Rally.Traffic;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Passenger trains by the timetable (owner 2026-12-26: "add trains based on time tables (make sure trains have right colors)", tasks/plan_20261226_trains.md): World/Trains
    /// says where every train of an ordinary week is at the scene's clock, Traffic/TrainView puts those near the player on the drawn tracks, Roads/LevelCrossings closes the
    /// crossings before them. A train is solid and far heavier than a car. A click on one shows its line and next stop. Everybody in a friends' room sees the same: only the
    /// clock and the tables decide. Links: <c>&amp;trains=0</c> none (the tracks stay), <c>&amp;trains=30</c> the timetable moved so that the next train here passes in 30 s.
    /// </summary>
    public sealed partial class GameController
    {
        TrainView trains; LevelCrossings crossings;
        bool trainsRead, trainsOn, crossingSeen; float trainsAsked = float.NaN; TimeSpan trainsShift;
        int trainsLogged = -1, trainTouched = -1; float trainTouchedAt = -9f;
        /// <summary>A train weighs so much against a car that only the car moves (kg).</summary>
        const float TrainMass = 200_000f;

        /// <summary>The link's <c>&amp;trains=</c>: (trains on, seconds until one passes or NaN); null without it. Pure, for tests.</summary>
        public static (bool on, float soon)? TrainsFromQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("trains=", StringComparison.Ordinal)) continue;
                var v = part.Substring(7);
                if (v == "0" || v == "off") return (false, float.NaN);
                if (v == "on" || v == "1") return (true, float.NaN);
                if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s > 1f) return (true, math.min(s, 3600f));
            }
            return null;
        }

        /// <summary>What a device draws: trains at most, how far (m), full cars and shadows to. <paramref name="near"/>: a phone's budget; <paramref name="step"/>: QUALITY's. Pure, for tests.</summary>
        public static (int most, float draw, float full, float shadow) TrainLimits(bool near, int step)
        {
            bool full = QualityLadder.IsOn(QualityFeature.FullTraffic, step), far = QualityLadder.IsOn(QualityFeature.FarTraffic, step), shadows = QualityLadder.IsOn(QualityFeature.LongShadows, step);
            if (near) return (full ? 2 : 1, far ? 900f : 500f, full ? 110f : 60f, 50f);
            return (full ? 5 : 3, far ? 3000f : 1000f, full ? 260f : 120f, shadows ? 160f : 80f);
        }

        /// <summary>With the world: the tables, before any tile's roads are drawn (the tracks need them, with trains off too).</summary>
        void CreateTrains()
        {
            DisposeTrains();
            string query = BrowserDom.UrlParams(); bool byDefault = true;
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;
            byDefault = !Application.isBatchMode;   // surveys, pictures and tests of the world: only when asked for, as traffic
#endif
            var q = TrainsFromQuery(query); trainsOn = q?.on ?? byDefault; trainsAsked = q?.soon ?? float.NaN; trainsShift = default;
            long t0 = FrameProbe.Start();
            var lines = RailLines.Data; RailTracks.Lines = lines;
            if (lines == null) { trainsOn = false; RallyLog.Warn("trains: the tables are missing (Resources/Trains)"); return; }
            RallyLog.Info(FormattableString.Invariant($"trains: {lines.Table.Patterns.Length} patterns, {lines.Links.Length} links, {lines.SiteAt.Length} level crossings{(trainsOn ? "" : "; off")}"));
            if (!trainsOn) return;
            var clock = new TrainClock(lines); var today = OsloTime.ToLocal(Sky != null ? Sky.Utc : DateTime.UtcNow);
            clock.Day(TrainTable.DayBit(today)); clock.Day(TrainTable.DayBit(today.AddDays(-1)));   // worked out here, not in the first frame
            trains = new TrainView(clock, world.Root) { Roads = roads, RailsAt = p => overlays.TryGetValue(TileKey.At(TileKind.Coarse, new Utm33(p.x, p.y)), out var d) ? d.Roads?.Rails : null };
            crossings = new LevelCrossings(clock, world.Root, TunnelMaterial(), PropHeight);
            MoreOutside += HearTrains;   // GameController.OutsideSound.cs: heard with the engine off, always when there are trains
            FrameProbe.Stop(".trains.load", t0);
        }

        void DisposeTrains() { trains?.Dispose(); trains = null; crossings?.Dispose(); crossings = null; MoreOutside -= HearTrains; }

        /// <summary>The trains drawn now and the crossings (surveys, pictures).</summary>
        public TrainView Trains => trains;
        public LevelCrossings Crossings => crossings;

        /// <summary>The trains' clock: Norwegian time of the scene, moved by the test link.</summary>
        public DateTime TrainTime() => TrainsHeld ?? OsloTime.ToLocal(Sky.Utc) + trainsShift;
        /// <summary>The trains stand still at this moment (pictures, tests); null: they run.</summary>
        [NonSerialized] public DateTime? TrainsHeld;

        void UpdateTrains(float3 cameraPos, float3 carPos, float dt)
        {
            if (trains == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            if (!float.IsNaN(trainsAsked) && car != null && flow.Phase != Phase.Loading) AskedTrain(carPos);
            bool near = world.Scheduler.Budget < 1f; var lim = TrainLimits(near, QualityLadder.Current);
            trains.MaxTrains = lim.most; trains.DrawM = lim.draw; trains.NearM = lim.full; trains.ShadowM = QualitySettings.shadows == ShadowQuality.Disable ? 0f : lim.shadow; trains.Plain = near || !QualityLadder.IsOn(QualityFeature.FullTraffic);
            trains.Update(TrainTime(), cameraPos);
            int first = trains.Now.Count == 0 ? 0 : trains.Now[0].Run.GetHashCode() ^ trains.Now.Count << 24;
            if (first != trainsLogged) { trainsLogged = first; RallyLog.Info(TrainsDebug().TrimEnd()); }   // once per change: which trains are near
            crossings.Update(trains.Around, cameraPos, near ? 250f : 600f);
            FrameProbe.Stop(".trains", t0);
        }

        /// <summary>The test link: the timetable is moved so that the next train on the nearest track passes the car in the asked seconds.</summary>
        void AskedTrain(float3 carPos)
        {
            float soon = trainsAsked; trainsAsked = float.NaN;
            var u = FloatingOrigin.ToUtm(carPos); var now = TrainTime();
            if (!trains.Clock.NextPast(new double2(u.E, u.N), 1500, now, out var when, out var what)) { RallyLog.Info("trains: no track of the timetable within 1.5 km (&trains=)"); return; }
            trainsShift += when - now - TimeSpan.FromSeconds(soon);
            RallyLog.Info(FormattableString.Invariant($"trains: {what} at {when:HH:mm:ss} passes here in {soon:0} s: the timetable is moved by {trainsShift.TotalMinutes:0.0} min (&trains=)"));
        }

        void HearTrains(float3 ear, List<OutsideVoice> into) { if (trains != null) TrainPass.Gather(trains, crossings, ear, car != null ? car.State.Vel : default, into); }

        /// <summary>After the car moved: a train is solid. It takes no notice; the car gets its speed, once per contact, and is pushed out of the way.</summary>
        void UpdateTrainContact()
        {
            if (trains == null || car == null || flow.Phase == Phase.Loading) return;
            for (int i = 0; i < trains.Boxes.Count; i++)
            {
                var b = trains.Boxes[i]; ref var s = ref car.State;
                if (math.distancesq(b.Middle.xz, s.Pos.xz) > 900f || s.Pos.y > b.Middle.y + 4.4f || s.Pos.y < b.Middle.y - 2.5f) continue;
                var box = new CarBox(b.Middle.xz, math.atan2(b.Forward.x, b.Forward.y), b.HalfWidth * 2f, b.HalfLength * 2f);
                if (!CarContact.Overlap(MyBox(s.Pos.xz, s.Yaw), box, out var n, out float depth)) continue;
                float2 its = b.Forward * b.Speed; float m = car.Spec.Mass, into = math.dot(its - s.Vel, n);
                car.PushOut(n * math.min(depth, 1.5f));
                bool first = trainTouched != b.Train || Time.time - trainTouchedAt > 1.5f; trainTouched = b.Train; trainTouchedAt = Time.time;
                if (into <= 0f) continue;
                if (first)
                {
                    car.ApplyCarHit(n * math.min(1.15f * into * TrainMass / (m + TrainMass), 30f), new float3(n.x, 0, n.y), into, TrainMass);
                    if (audio != null) audio.Impact(math.min(3f, into * 0.15f), false);
                    RallyLog.Info(FormattableString.Invariant($"trains: hit the {trains.Clock.Table.Lines[trains.Now[b.Train].Run.Pattern.Line].Code} train at {into * 3.6f:0} km/h, car {100f - car.Damage * 100f:0}%"));
                }
                else car.ApplyCarHit(n * into, new float3(n.x, 0, n.y), 0f, 0f);
            }
        }

        /// <summary>LEARNER brakes for a closed crossing (<see cref="LevelCrossings.Cap"/>); infinite with none ahead.</summary>
        float CrossingCap()
        {
            if (!learner || crossings == null || car == null) return float.PositiveInfinity;
            var u = FloatingOrigin.ToUtm(car.State.Pos); var at = new double2(u.E, u.N); float cap = float.PositiveInfinity;
            foreach (var c in crossings.All)
                if (c.Flash && math.distancesq(c.At, at) < 450 * 450) cap = math.min(cap, LevelCrossings.Cap(c.Plant.Lines, at, (double2)CarSim.Forward(car.State.Yaw), c.Closed > 0f ? 0f : car.State.Speed));
            if (float.IsPositiveInfinity(cap)) crossingSeen = false;
            else if (!crossingSeen && car.State.Speed > cap) { crossingSeen = true; RallyLog.Info(FormattableString.Invariant($"trains: LEARNER brakes for a closed level crossing, {car.State.Speed * 3.6f:0} km/h now")); }
            return cap;
        }

        /// <summary>
        /// A RACE's opponents stop at closed level crossings as the player must: the stop line of each on the stage. Those the game has loaded (near the player), as with red lights; one farther off
        /// is not closed for anybody.
        /// </summary>
        void RaceStops(List<(float s, bool down)> stops)
        {
            stops.Clear(); if (crossings == null || stage == null) return;
            foreach (var c in crossings.All)
            {
                if (!c.Flash) continue;
                foreach (var l in c.Plant.Lines)
                {
                    var q = stage.Nearest(FloatingOrigin.ToWorldXZ(new Utm33(l.Point.x, l.Point.y)), (float)l.Half + 3f);
                    if (q.Distance < l.Half + 2f && math.dot(q.Tangent, (float2)l.Dir) > 0.7f) stops.Add((q.S, c.Closed > 0f));
                }
            }
        }

        /// <summary>The debug window's trains line.</summary>
        string TrainsDebug()
        {
            if (trains == null) return "trains off\n";
            var sb = new System.Text.StringBuilder("trains: ").Append(trains.Now.Count).Append(" drawn of ").Append(trains.Around.Count).Append(" within 6.5 km");
            foreach (var n in trains.Now) sb.Append(FormattableString.Invariant($" · {n.Distance:0} m {trains.Clock.Describe(n).Replace('\n', ' ')} {n.Pose.V * 3.6f:0} km/h ({n.Run.Consist.Name})"));
            return sb.Append('\n').ToString();
        }

        /// <summary>A click on a train: its line, from where to where and the next stop (Core/AnimalPick, as the animals' names).</summary>
        sealed class TrainNames : IAnimalNames
        {
            readonly TrainView view; public TrainNames(TrainView view) { this.view = view; }
            public void Offer(AnimalPick pick)
            {
                for (int i = 0; i < view.Boxes.Count; i++)
                {
                    var b = view.Boxes[i]; var run = view.Now[b.Train].Run; int car = i;
                    for (int k = -2; k <= 2; k++)
                    {
                        float3 off = new float3(b.Forward.x, 0, b.Forward.y) * (k * b.HalfLength * 0.45f) + new float3(0, 2.2f, 0);
                        if (!pick.Near(b.Middle + off, 2.6f, out float score)) continue;
                        float3 at = b.Middle + off;
                        pick.Take(score, view.Clock.Describe(view.Now[b.Train]), null, at, () => { foreach (var x in view.Boxes) if (view.Now[x.Train].Run == run && math.distance(x.Middle, at) < 120f) { at = x.Middle + new float3(0, 4.6f, 0); return at; } return null; }, train: true);
                        break;
                    }
                }
            }
        }
    }
}
