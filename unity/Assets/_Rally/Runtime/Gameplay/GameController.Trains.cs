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
        TrainView trains; LevelCrossings crossings; TrainSound trainSound;
        bool trainsRead, trainsOn; float trainsAsked = float.NaN; TimeSpan trainsShift;
        int trainTouched = -1; float trainTouchedAt = -9f, trainNearWas = float.NaN;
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
            trainSound = new TrainSound();
            FrameProbe.Stop(".trains.load", t0);
        }

        void DisposeTrains() { trains?.Dispose(); trains = null; crossings?.Dispose(); crossings = null; trainSound?.Dispose(); trainSound = null; }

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
            crossings.Update(trains.Around, cameraPos, near ? 250f : 600f);
            HearTrains(cameraPos, dt);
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

        void HearTrains(float3 ear, float dt)
        {
            float best = 0, distance = 1e9f, speed = 0, side = 0; bool diesel = false; float3 right = MainCamera != null ? (float3)MainCamera.transform.right : new float3(1, 0, 0);
            foreach (var b in trains.Boxes)
            {
                float3 d = b.Middle - ear; float along = math.clamp(-math.dot(d.xz, b.Forward), -b.HalfLength, b.HalfLength); d.xz += b.Forward * along; float m = math.length(d), l = TrainSound.Level(m, b.Speed) + 1f / (50f + m);
                if (l <= best) continue;
                best = l; distance = m; speed = b.Speed; side = math.dot(d / math.max(1f, m), right); diesel = !trains.Now[b.Train].Run.Consist.Electric;
            }
            float bell = float.PositiveInfinity;
            foreach (var c in crossings.All) if (c.Flash && c.Closed < 0.999f) bell = math.min(bell, math.distance(FloatingOrigin.ToWorldXZ(new Utm33(c.At.x, c.At.y)), ear.xz));
            float closing = float.IsNaN(trainNearWas) || dt <= 0f || math.abs(trainNearWas - distance) > 90f * dt + 1f ? 0f : (trainNearWas - distance) / dt; trainNearWas = distance;
            bool inTube = car != null && tunnelShade != null && world.TunnelAt(car.State.Pos.xz, out _);
            trainSound.Update(distance, speed, closing, side, diesel, bell, inTube ? 0f : 1f, dt);
        }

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

        /// <summary>LEARNER brakes for a closed crossing: the most speed (m/s) from which 2.2 m/s² (CarSim.GovernorDecel) stops the car at the line ahead; infinite with none.</summary>
        float CrossingCap()
        {
            if (!learner || crossings == null || car == null) return float.PositiveInfinity;
            ref var s = ref car.State; var u = FloatingOrigin.ToUtm(s.Pos); var at = new double2(u.E, u.N); var fwd = (double2)CarSim.Forward(s.Yaw); float cap = float.PositiveInfinity;
            foreach (var c in crossings.All)
            {
                if (!c.Flash || math.distancesq(c.At, at) > 200 * 200) continue;
                foreach (var l in c.Plant.Lines)
                {
                    double ahead = math.dot(l.Point - at, l.Dir) - 2.5, aside = math.abs((at.x - l.Point.x) * l.Dir.y - (at.y - l.Point.y) * l.Dir.x);
                    if (math.dot(fwd, l.Dir) < 0.6 || ahead < -1.5 || aside > l.Half + ahead * 0.35) continue;   // (the road may bend towards it)
                    cap = math.min(cap, math.sqrt((float)math.max(0, ahead - 0.5) * 4.4f));
                }
            }
            return cap;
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
