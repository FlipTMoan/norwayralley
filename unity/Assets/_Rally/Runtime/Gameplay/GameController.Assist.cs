using System;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Rally.Gameplay
{
    /// <summary>
    /// Driving helpers after coastlinedrive.com (owner 2026-12-10, plan tasks/hud_coastline_20261210.md): the posted speed limit
    /// on the HUD (<see cref="SpeedLimitRule"/>), TO ROAD, back onto the road (<see cref="Recovery"/>, Backspace, gamepad View,
    /// the HUD button; suggested by <see cref="RecoverHint"/>) and the first-drive welcome card (<see cref="WelcomeCard"/>).
    /// GameController.cs only calls the hooks below.
    /// </summary>
    public sealed partial class GameController
    {
        readonly SpeedLimitRule limitRule = new SpeedLimitRule();
        readonly RecoverHint recoverHint = new RecoverHint();
        readonly DeadEnd deadEnd = new DeadEnd(); System.Func<bool> roadGoesOn;
        float limitTimer, lastRecoverAt = -99f, welcomeOpenedAt;
        float bestStageS;          // furthest point reached on the stage road this run (Recovery.StageS)
        double2 roadHeading;       // the car's heading the last time it drove on a road (free-drive recovery)
        bool hintSaid;

        /// <summary>Start: the HUD's RECOVER and TO ROAD buttons and the welcome card's buttons.</summary>
        void WireAssist()
        {
            Hud.RecoverClicked += Recover;
            Hud.ToRoadClicked += () => TryRecover();
            Hud.WelcomeHelpClicked += () => ShowWelcome(true);
        }

        /// <summary>Every frame with a car: the speed sign (5× a second), the stage progress and road heading RECOVER uses, the stuck hint.</summary>
        void UpdateAssist(ref CarState s, in Rally.Track.RouteQuery q, float dt)
        {
            if (deadEnd.Update(dt, learner && flow.Phase == Phase.Racing && !gpsOn && !redStops.Waiting, s.Speed, car.LastInput.Throttle, car.LastInput.Brake, math.abs(car.LastInput.Steer - car.Guide.Bias) > LearnerGuide.LetGo, roadGoesOn ??= () => !car.Guide.Out && !BarredAhead() && LearnerRoad(car.State.Pos.xz, CarSim.Forward(car.State.Yaw) * 5f, out _, out _)))
            {
                if (car.Guide.Out || !BarredAhead() || !TurnAtWall()) TryRecover(true);
            }
            if (Hud == null) return;
            bool racing = flow.Phase == Phase.Racing;
            if (s.OnRoad && s.Speed > 2f) roadHeading = (double2)CarSim.Forward(s.Yaw);
            if (stage != null && racing && q.Distance <= q.HalfWidth + 4f) bestStageS = math.max(bestStageS, q.S);
            limitTimer -= Time.unscaledDeltaTime;
            if (limitTimer <= 0f)
            {
                float step = 0.2f - limitTimer; limitTimer = 0.2f;
                int raw = s.OnRoad ? SpeedLimitHere(FloatingOrigin.ToUtm(s.Pos), (double2)CarSim.Forward(s.Yaw), world.TunnelAt(s.Pos.xz, out _)) : 0;
                int before = limitRule.Shown;
                limitRule.Update(raw, s.OnRoad, math.min(step, 1f));
                if (limitRule.Shown != before) RallyLog.Info(limitRule.Shown > 0 ? $"speed sign: {limitRule.Shown} km/h" : "speed sign: hidden");
            }
            Hud.SetSpeedLimit(flow.Phase == Phase.Countdown || racing || flow.Phase == Phase.Finished ? limitRule.Shown : 0, SpeedLimitRule.Over(math.abs(s.SpeedKmh), limitRule.Shown));
            bool stuck = recoverHint.Update(dt, racing && !gpsOn, s.OnRoad, s.WaterDepth, s.Speed);
            Hud.ToRoadSuggested = stuck;
            if (stuck && !hintSaid) Say($"STUCK? BACK TO THE ROAD ({WelcomeCard.RecoverKey(CurrentInput())})", 5f);
            hintSaid = stuck;
        }

        /// <summary>The NVDB limit at a point and heading: the coarse tile's Fartsgrense polylines (0 when its signs data is not in).</summary>
        int SpeedLimitHere(Utm33 p, double2 heading, bool? tube = null)
        {
            int lowered = WorksLimit(p, heading);   // roadworks (GameController.Roadworks.cs)
            if (lowered > 0) return lowered;
            if (!overlays.TryGetValue(TileKey.At(TileKind.Coarse, p), out var d) || d.Signs == null) return 0;
            return SpeedLimitRule.KmhAt(d.Signs.SpeedLimits, p, heading, tube: tube);
        }

        /// <summary>
        /// A route driven alone starts in the right-hand lane (traffic is on by default since 2026-12-24; the route's line is the road's middle).
        /// Not from a link's <c>at</c> (that spot is exact), not on a grid (a race, a room), not where another road than the route's is nearest.
        /// </summary>
        void PlaceInLane()
        {
            if (stage == null || resume != null || raceOn || InRoom || car == null) return;
            var at = FloatingOrigin.ToUtm(car.State.Pos.xz);
            var way = (double2)CarSim.Forward(car.State.Yaw);
            if (!StartSnap.InLane(roads, at, way, out var pos, out float yaw)) return;
            var u = new Utm33(pos.x, pos.y);
            car.ResetTo(FloatingOrigin.ToWorldXZ(u), yaw, StartSnap.Level(roads, u));
            RallyLog.Info(FormattableString.Invariant($"start: in the right-hand lane, {math.length(u.Minus(at)):0.0} m from the road's middle"));
        }

        /// <summary>RECOVER and R (owner 2026-12-25): the car repaired and back at the start, the clock at zero.</summary>
        void Recover() { if (gpsOn) return; Restart(); Say("REPAIRED - BACK AT THE START", 2f); }

        /// <summary>
        /// TO ROAD (Backspace, gamepad View, the HUD button while stuck): the car onto the nearest road's right-hand lane, facing along it, standing
        /// still, with <see cref="Recovery.ShieldSeconds"/> without damage; +<see cref="Recovery.PenaltySeconds"/> s on a stage. On a
        /// stage the place is the stage line's nearest point (never past where the car left it, <see cref="Recovery.StageS"/>), facing
        /// the stage's way; in free drive the nearest road, facing the car's last heading on a road.
        /// </summary>
        /// <param name="turn">LEARNER at a road's end (<see cref="DeadEnd"/>): in free drive the way out; on a stage the stage's way as always.</param>
        void TryRecover(bool turn = false)
        {
            if (car == null || gpsOn) return;
            string no = Recovery.Refusal(flow.Phase, flow.Repair.Holding, false, Time.time - lastRecoverAt);
            if (no != null) { if (no.Length > 0 && !turn) Say(no, 1.5f); return; }
            ref var s = ref car.State;
            double2 anchor, guide;
            double2 fallbackPos = default, fallbackDir = default; bool fallback = false;
            bool here = turn && TurnHere(s.Pos.xz, out _);
            if (stage != null && !here)
            {
                var q = stage.Nearest(s.Pos.xz, 200f);
                var p = stage.SampleAtDistance(Recovery.StageS(q.S, bestStageS));
                var u = FloatingOrigin.ToUtm(p.XZ); anchor = new double2(u.E, u.N);
                guide = (double2)CarSim.Forward(p.Yaw);
                fallbackPos = anchor; fallbackDir = guide; fallback = true;
            }
            else
            {
                var u = FloatingOrigin.ToUtm(s.Pos.xz); anchor = new double2(u.E, u.N);
                guide = math.lengthsq(roadHeading) > 0 ? roadHeading : (double2)CarSim.Forward(s.Yaw);
            }
            if (here) TurnHere(s.Pos.xz, out guide);
            double2 pos, dir;
            float level = float.NaN;   // the road found: a road on the ground at its height (not a tube under it), a tube or deck as the ground answers
            var au = new Utm33(anchor.x, anchor.y);
            double reach = stage != null ? 15 : Recovery.SearchRadius;
            bool inTube = CarInTube(s.Pos);   // in a tube under a street: back onto the tube's road, not up onto the street
            if (roads != null && ((inTube && roads.Nearest(au, reach, RoadLayer.Tunnel, out var hit)) || (turn ? roads.NearestCarRoad(au, Recovery.SearchRadius, RoadLayer.Ground, out hit) : roads.Nearest(au, reach, out hit))))
            {
                (pos, dir) = Recovery.Pose(hit.Point, hit.Tangent, hit.Half, guide);
                if (!hit.Tunnel && !hit.Bridge) level = hit.RoadY;
            }
            else if (fallback)
                (pos, dir) = Recovery.Pose(fallbackPos, fallbackDir, route.RoadWidth, guide);
            else { Say("NO ROAD NEAR - RECOVER GOES TO THE START", 2.5f); return; }
            ClearOfWorks(ref pos, ref dir);   // GameController.Roadworks.cs
            var xz = FloatingOrigin.ToWorldXZ(new Utm33(pos.x, pos.y));
            if (!world.IsLoaded(xz)) { Say("ROAD NOT LOADED YET", 1.5f); return; }
            var from = s.Pos;
            PutBack(xz, (float2)dir, level);
            bool charged = !flow.FreeDrive && !learner;   // learner mode: no penalties (GameFlow.Learner)
            Say(charged ? FormattableString.Invariant($"BACK ON THE ROAD +{Recovery.PenaltySeconds:0} S") : turn ? !here ? "THE ROAD ENDS - BACK ON THE ROUTE" : "THE ROAD ENDS - TURNED ROUND" : "BACK ON THE ROAD", 2f);
            RallyLog.Info(FormattableString.Invariant($"recover: #{flow.Recoveries} from ({from.x:0.0},{from.y:0.0},{from.z:0.0}) {(s.OnRoad ? "on" : "off")} road to ({car.State.Pos.x:0.0},{car.State.Pos.z:0.0}) yaw {math.degrees(car.State.Yaw):0}°{(charged ? $", +{Recovery.PenaltySeconds:0} s" : "")}"));
        }

        /// <summary>The car stands at <paramref name="xz"/> facing <paramref name="dir"/>, on the road at <paramref name="level"/> (NaN: as the ground answers).</summary>
        void PutBack(float2 xz, float2 dir, float level)
        {
            // A friend's car on the spot (friends room): further back along the road, a car length at a time.
            for (int i = 0; i < 6 && PeerCarAt(xz, Recovery.Yaw((double2)dir)); i++) xz -= dir * StartGrid.Gap;
            car.ResetTo(xz, Recovery.Yaw((double2)dir), level);
            InterruptQuality();   // GameController.Quality.cs
            car.Shield = Recovery.ShieldSeconds;
            lastRecoverAt = Time.time;
            flow.OnRecover();
            limitRule.Reset(); limitTimer = 0f;
            recoverHint.Clear();
        }

        /// <summary>No way on: something solid (a wall, a house, a post; not another car) less than a metre in front of the car, or the border's closed boom it was stopped at. A closed level crossing opens again: not that.</summary>
        bool BarredAhead() => !car.IsFree(car.State.Pos.xz + CarSim.Forward(car.State.Yaw), car.State.Yaw) || BorderCap() < 1.2f;

        /// <summary>
        /// LEARNER at a wall or a closed border boom across a road that goes on behind it (28 Dec 2026, the E6 at Kværner: a bridge's end wall over the lane, the car stood there for good): turned round on the road where it stands, a little back.
        /// False: no room there.
        /// </summary>
        bool TurnAtWall()
        {
            if (Recovery.Refusal(flow.Phase, flow.Repair.Holding, false, Time.time - lastRecoverAt) != null) return true;   // not now, and nothing else either
            var at = car.State.Pos; var ahead = CarSim.Forward(car.State.Yaw);
            var way = LearnerRoad(at.xz, ahead * 5f, out var along, out _) && math.dot(along, ahead) > 0.5f ? -math.normalize(along) : -ahead;
            for (float back = 2f; back <= 10f; back += 1f)
            {
                var xz = at.xz - ahead * back;
                if (!world.IsLoaded(xz) || !world.CarMayDrive(xz) || !car.IsFree(xz, Recovery.Yaw((double2)way))) continue;
                PutBack(xz, way, at.y);
                roadHeading = (double2)way;
                Say("NO WAY THROUGH - TURNED ROUND", 2f);
                RallyLog.Info(FormattableString.Invariant($"learner: no way on, turned round at ({at.x:0.0},{at.y:0.0},{at.z:0.0}), {back:0} m back"));
                return true;
            }
            return false;
        }

        /// <summary>LEARNER at a road's end: turned round on the road it came by, which way is out of it. On a route only where that is far off and the road here is known to lead out (<see cref="DeadEnd.RouteNear"/>).</summary>
        bool TurnHere(float2 xz, out double2 way)
        {
            way = 0; var u = FloatingOrigin.ToUtm(xz);
            if (stage != null) { var q = stage.Nearest(xz, 2000f); if (math.distance(stage.SampleAtDistance(Recovery.StageS(q.S, bestStageS)).XZ, xz) < DeadEnd.RouteNear) return false; }
            if (roads == null || !roads.NearestCarRoad(u, stage != null ? 30 : Recovery.SearchRadius, RoadLayer.Ground, out var end)) return stage == null;
            way = roads.WayOut(new Utm33(end.Point.x, end.Point.y), end.Id);
            if (math.lengthsq(way) > 0) return true;
            way = -(math.lengthsq(roadHeading) > 0 ? roadHeading : (double2)CarSim.Forward(car.State.Yaw));
            return stage == null;
        }

        /// <summary>The player's input for the welcome card and the stuck hint.</summary>
        InputKind CurrentInput() => WelcomeCard.Pick(BrowserDom.TouchUi(), Gamepad.current != null, car != null && car.WheelSeen);

        /// <summary>A phase change: a new run forgets its stage progress; the first countdown of a browser shows the welcome card.</summary>
        void OnPhaseAssist(Phase p)
        {
            if (car != null) car.Engine.Reset();   // a new start, the start screen: the engine runs
            if (p == Phase.Countdown) { bestStageS = 0f; limitRule.Reset(); recoverHint.Clear(); }
            if (p == Phase.Intro || p == Phase.Loading) Hud?.SetSpeedLimit(0, false);
            if (Hud != null && !bench && !gpsOn && WelcomeCard.ShouldShow(BrowserDom.LocalGet(WelcomeCard.StorageKey), p)) ShowWelcome(false);
        }

        /// <summary>The welcome card for the player's input (<paramref name="fromHelp"/>: HELP's WELCOME button).</summary>
        void ShowWelcome(bool fromHelp)
        {
            var k = CurrentInput();
            if (fromHelp) Hud.HelpVisible = false;
            Hud.ShowWelcome(WelcomeCard.Title(k), WelcomeCard.GoalFor(learner), WelcomeCard.Controls(k, TiltActive), WelcomeCard.CloseHint(k));
            welcomeOpenedAt = Time.unscaledTime;
            BrowserDom.LocalSet(WelcomeCard.StorageKey, "1");
            RallyLog.Info($"welcome: card shown for {k}{(fromHelp ? " (from help)" : "")}");
        }

        /// <summary>HandleKeys while the welcome card is up: any key or pad button closes it (not in its first 0.4 s, so the Enter or
        /// button that started the countdown does not close it at once). True while it is up: the keys stay with it.</summary>
        bool WelcomeKeys()
        {
            if (Hud == null || !Hud.WelcomeVisible) return false;
            if (Time.unscaledTime - welcomeOpenedAt < 0.4f) return true;
            var kb = Keyboard.current; var gp = Gamepad.current;
            bool key = kb != null && kb.anyKey.wasPressedThisFrame;
            bool pad = gp != null && (gp.buttonSouth.wasPressedThisFrame || gp.buttonEast.wasPressedThisFrame || gp.buttonWest.wasPressedThisFrame
                || gp.buttonNorth.wasPressedThisFrame || gp.startButton.wasPressedThisFrame || gp.selectButton.wasPressedThisFrame);
            if (key || pad) Hud.WelcomeVisible = false;
            return true;
        }

        /// <summary>The car is inside a road tube at its own height (TileWorld.TunnelAt as the car sees it).</summary>
        bool CarInTube(float3 pos) => CarInTube(pos, out _);

        /// <summary>As above, with the OSM way of the tube.</summary>
        bool CarInTube(float3 pos, out long way)
        {
            way = 0;
            if (world == null) return false;
            float was = world.ReferenceY;
            world.ReferenceY = pos.y;
            try { return world.TunnelWayAt(pos.xz, out way); }
            finally { world.ReferenceY = was; }
        }
    }
}
