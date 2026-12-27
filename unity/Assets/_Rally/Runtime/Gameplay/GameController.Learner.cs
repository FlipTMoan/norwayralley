using System;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Learner mode (owner 2026-12-13, tasks/plan_20261213_learner_mode.md): the L plate (red L on white while on, gray while off,
    /// 2026-12-15) on the start screen and on the driving HUD, saved in localStorage <c>rally.learner</c>, on for a new player with
    /// nothing saved; <c>&amp;learner=1|0</c> sets it for one visit (SHARE and the address bar carry the current state, so a friend
    /// drives the same; a click drops a link's value). While on, the car is kept on the surfaces a car may drive on (Core/LearnerGuide in Vehicle/CarController,
    /// asking <see cref="TileWorld.CarMayDrive"/> where the roads are loaded), slides as little as it can (SLIDING 0), shifts by
    /// itself and takes no damage, and nothing adds time to the clock (<see cref="GameFlow.Learner"/>); the saved SLIDING and GEARBOX
    /// stay as they are. Switched at any moment, also while driving: the car's guide disarms when it goes off and arms again once
    /// the car stands on a road; a run with LEARNER on at any moment is a learner run (<see cref="GameFlow.LearnerRun"/>).
    /// <c>&amp;learnerlog</c> logs the car's distance to the road edge four times a second (browser checks), on or off.
    /// </summary>
    public sealed partial class GameController
    {
        bool learner, learnerLog;
        Func<float2, LearnerGround> learnerProbe;
        float nextLearnerLog;

        /// <summary>WireSettings: the stored choice or a link's &amp;learner=, and the start screen's toggle.</summary>
        void WireLearner()
        {
            string query = BrowserDom.UrlParams();
            var fromLink = LearnerGuide.FromQuery(query);
            learner = fromLink ?? LearnerGuide.Parse(BrowserDom.LocalGet("rally.learner"));
            learnerLog = query.Contains("learnerlog");
            Hud.LearnerClicked += ToggleLearner;
            ApplyLearner();
            if (learner || fromLink != null) RallyLog.Info($"learner: {LearnerGuide.Name(learner)}{(fromLink != null ? " (link, for this visit)" : "")}");
        }

        /// <summary>The L plate (start screen or driving HUD): switched live; saved, a link's learner= dropped.</summary>
        void ToggleLearner()
        {
            learner = !learner;
            BrowserDom.LocalSet("rally.learner", LearnerGuide.ToStored(learner));
            BrowserDom.UrlReplace(ShareLinks.Without(BrowserDom.UrlParams(), "learner"));   // a link's learner= no longer holds
            ApplyLearner();
            if (!OnStartScreen) Say(learner ? "LEARNER ON" : flow.LearnerRun ? "LEARNER OFF · THIS RUN STAYS A LEARNER RUN (L)" : "LEARNER OFF", 2.5f);
            RallyLog.Info($"learner: {LearnerGuide.Name(learner)} ({(OnStartScreen ? "start screen" : "while driving")})");
        }

        /// <summary>
        /// The car's guide gets both its questions here, for every new car and every switch: where a car may drive, and whether the road goes on. The second was only set by the switch, so a game
        /// started with LEARNER on (everybody's) drove without the rule that keeps the speed at the roadside (26 Dec 2026).
        /// </summary>
        void GuideCar()
        {
            car.Learner = learner ? learnerProbe ??= LearnerProbe : null;
            car.Guide.Road = LearnerRoad;
            car.Guide.MayLeave = LearnerMayLeave;
        }

        /// <summary>Off the road at walking pace, to turn round: not into water, not over an edge (a bridge without a railing, a quay), not into the closed lane at roadworks.</summary>
        bool LearnerMayLeave(float2 xz) => !InClosedLane(xz) && world.WaterAt(xz).Depth < 0.3f && math.abs(world.HeightAt(xz) - car.State.Pos.y) < 2.5f;

        /// <summary>The flow, the car (a new one too: SpawnCar) and the HUD follow the setting.</summary>
        void ApplyLearner()
        {
            flow.Learner = learner;
            if (car != null) GuideCar();
            if (Hud == null) return;
            Hud.SetLearner(learner);
            RefreshSettings();
        }

        /// <summary>The car's question to the world: unknown where the coarse tile's ground and roads are not ready yet (no push there).</summary>
        LearnerGround LearnerProbe(float2 xz)
        {
            if (world == null || !TileReady(TileKey.At(TileKind.Coarse, FloatingOrigin.ToUtm(xz)))) return LearnerGround.Unknown;
            // A deck counts for an asker at most 1 m under it: on a bridge that climbs 4 % its own deck 25 m ahead did not, and the guide saw the road end there
            // (Fetsund bru, 26 Dec 2026). The question is asked from as high as a road can have climbed on the way (a deck crossing over it stays out of reach).
            float was = world.ReferenceY;
            if (float.IsNaN(was) || car == null) return MayDrive(xz) ? LearnerGround.Drivable : LearnerGround.Blocked;
            world.ReferenceY = was + LearnerClimb * math.min(30f, math.distance(xz, car.State.Pos.xz));
            try { return MayDrive(xz) ? LearnerGround.Drivable : LearnerGround.Blocked; }
            finally { world.ReferenceY = was; }
        }

        /// <summary>The steepest climb the look-ahead follows up a deck (rise over run).</summary>
        const float LearnerClimb = 0.09f;
        bool MayDrive(float2 xz) => world.CarMayDrive(xz) && !InClosedLane(xz) && !UnderParkedCar(xz);

        /// <summary>The road a car may use at a point: the street itself, not the pedestrian street or busway beside it.</summary>
        bool CarRoadUnder(float2 xz, double limit, out RoadHit h)
        {
            if (!world.RoadUnder(xz, limit, out h)) return false;
            if (roads.CarWay(h.Id) || h.Bridge || h.Tunnel) return true;
            return !roads.NearestCarRoad(FloatingOrigin.ToUtm(xz), limit, RoadLayer.Ground, out var c) || Take(c, out h);
            static bool Take(in RoadHit c, out RoadHit h) { h = c; return true; }
        }

        /// <summary><see cref="LearnerGuide.Road"/>: the road at the car, followed 24 m on in steps of 6 m; a road across its way (a roundabout, a T) to the side it leans to.</summary>
        bool LearnerRoad(float2 at, float2 vel, out float2 along, out float2 toMiddle)
        {
            along = toMiddle = 0f;
            if (world == null || roads == null) return false;
            float was = world.ReferenceY;
            try { return FollowRoad(at, vel, ref along, ref toMiddle); }
            finally { world.ReferenceY = was; }
        }

        bool FollowRoad(float2 at, float2 vel, ref float2 along, ref float2 toMiddle)
        {
            if (!CarRoadUnder(at, 14, out var h)) return false;
            var u = FloatingOrigin.ToUtm(at);
            var t = (float2)h.Tangent; var v = math.normalizesafe(vel);
            if (math.dot(t, v) < 0f) t = -t;
            along = t; toMiddle = (float2)(h.Point - new double2(u.E, u.N));
            var p = at + toMiddle;
            for (int k = 0; k < 4; k++)
            {
                p += t * 6f;
                if (!float.IsNaN(world.ReferenceY)) world.ReferenceY = h.RoadY + 1.5f;   // at the road's own height, up or down a bridge
                if (!CarRoadUnder(p, 8, out var g) || g.Distance > g.Flat || !MayDrive(p)) return false;   // (a slip road's line ends beside the road it joins)
                var w = (float2)g.Tangent; if (math.dot(w, t) < 0f) w = -w;
                if (math.dot(w, t) < 0.2f) return false;
                if (g.Distance < 2.5) { var q = FloatingOrigin.ToUtm(p); p += (float2)(g.Point - new double2(q.E, q.N)); }
                t = w; h = g;
            }
            return true;
        }

        /// <summary>The side of the road under a wheel, for its dust and snow (Vehicle/CarPowder): past the carriageway, out to a little beyond the shoulder.</summary>
        RoadVerge RoadEdgeAt(float2 xz)
        {
            if (world == null || roads == null || !world.RoadUnder(xz, 12, out var h) || h.Tunnel || h.Bridge) return RoadVerge.None;
            if (h.Distance < h.Half - 0.15 || h.Distance > h.Flat + 0.5) return RoadVerge.None;
            return h.Surface == Surface.Asphalt && roads.Kerbed(h.Id) ? RoadVerge.Kerb : RoadVerge.Shoulder;
        }

        /// <summary>The gearbox and sliding notes in SETTINGS while LEARNER overrides them (null: the usual notes).</summary>
        string LearnerNote(string usual) => learner ? "LEARNER is on: " + usual + " (your choice applies again when LEARNER is off)" : null;

        /// <summary>The debug window's learner line (empty while off).</summary>
        string LearnerDebug()
        {
            if (car == null || car.Learner == null) return "";
            var g = car.Guide;
            return FormattableString.Invariant($"learner {(g.Armed ? "armed" : "waiting for a road")}   pull {g.Bias:0.00}   brake {g.Brake:0.00}   clear ahead {g.Free:0.0} m   kerb holds {g.Holds} (last {g.LastHold:0.00} m)\n");
        }

        float speedBefore, nextLostLog;

        /// <summary><c>&amp;learnerlog</c>: where a frame takes a quarter of the car's speed or more, a map of where it may drive round it (its heading up; 16 m ahead, 6 m to each side, 0.5 m a letter: # not, C the car).</summary>
        void LogSpeedLost()
        {
            ref var s = ref car.State;
            float kmh = s.SpeedKmh, had = speedBefore; speedBefore = kmh;
            if (had < 30f || kmh > 0.75f * had || Time.unscaledTime < nextLostLog) return;
            nextLostLog = Time.unscaledTime + 1f;
            var u = FloatingOrigin.ToUtm(s.Pos);
            var f = new float2(math.sin(s.Yaw), math.cos(s.Yaw)); var r = new float2(f.y, -f.x);
            var map = new System.Text.StringBuilder();
            for (float z = 16f; z >= -4f; z -= 0.5f)
            {
                map.Append('\n');
                for (float x = -6f; x <= 6f; x += 0.5f) map.Append(math.abs(x) < 0.8f && math.abs(z) < 2f ? 'C' : LearnerProbe(s.Pos.xz + f * z + r * x) == LearnerGround.Blocked ? '#' : '.');
            }
            RallyLog.Info(FormattableString.Invariant($"learnerlog: speed lost {had:0} -> {kmh:0} km/h in {Time.deltaTime * 1000f:0} ms at E {u.E:0.0} N {u.N:0.0} yaw {math.degrees(s.Yaw):0.0} way {math.degrees(math.atan2(s.Vel.x, s.Vel.y)):0.0} steer {car.LastInput.Steer:0.00} kerb holds {car.Guide.Holds}{map}"));
        }

        /// <summary>
        /// <c>&amp;learnerlog</c> (browser checks, learner on or off): four times a second while racing, the car's offset from the nearest
        /// road's centre line against its edge (half width + shoulder), the surface, how many wheels stand where a car may drive, the guide.
        /// </summary>
        void LogLearner()
        {
            if (!learnerLog || car == null || flow.Phase != Phase.Racing) return;
            LogSpeedLost();
            if (Time.unscaledTime < nextLearnerLog) return;
            nextLearnerLog = Time.unscaledTime + 0.25f;
            ref var s = ref car.State;
            var u = FloatingOrigin.ToUtm(s.Pos);
            string road = "no road within 30 m";
            if (roads != null && roads.Nearest(u, 30, out var h))
            {
                float edge = h.Flat;
                road = FormattableString.Invariant($"road {h.Id} {roads.KindOf(h.Id) ?? "?"} offset {h.Distance:0.00} m edge {edge:0.00} m margin {edge - h.Distance:0.00} m");
            }
            int on = 0;
            for (int i = 0; i < 4; i++)
                if (world.CarMayDrive(LearnerGuide.Wheel(new LearnerCar { FrontAxle = car.Spec.FrontAxle, RearAxle = car.Spec.FrontAxle - car.Spec.Wheelbase, HalfTrack = car.Spec.Track * 0.5f }, s.Pos.xz, s.Yaw, i))) on++;
            var g = car.Guide;
            RallyLog.Info(FormattableString.Invariant($"learnerlog: {(learner ? "ON" : "OFF")} t {flow.StageTime:0.00} speed {s.SpeedKmh:0} km/h steer {car.LastInput.Steer:0.00} surface {SurfaceName(s, false)} onroad {(s.OnRoad ? 1 : 0)} wheels on car surface {on}/4 {road} armed {(g.Armed ? 1 : 0)} pull {g.Bias:0.00} holds {g.Holds} {(g.Out ? "OUT " : "")}goes on {(g.Road == null ? "NOT WIRED" : g.Road(s.Pos.xz, s.Vel, out _, out _) ? "1" : "0")} penalty {flow.PenaltyTime:0.0} damage {car.Damage * 100f:0.0}%") + WorksDebug());
        }
    }
}
