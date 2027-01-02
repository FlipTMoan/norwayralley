using System;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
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
            car.Guide.Ahead = roadAhead;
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
            try { return MayDrive(xz) && !FarBelow(xz, was) ? LearnerGround.Drivable : LearnerGround.Blocked; }
            finally { world.ReferenceY = was; }
        }

        /// <summary>
        /// Near a bridge: a road that lies further under the car than a road can fall on the way there is the one below, over the deck's edge. It counted as ground to drive on, and
        /// LEARNER let the car off the side of the upper bridge at Kværner (59.90353, 10.78331; 31 Dec 2026).
        /// </summary>
        bool FarBelow(float2 xz, float level)
        {
            if (world.Roads == null || world.Roads.BridgeSegmentCount == 0) return false;
            float2 at = car.State.Pos.xz;
            if (!(math.distance(at, deckAsked) <= 5f)) { deckAsked = at; deckNear = world.Roads.Nearest(FloatingOrigin.ToUtm(at), 40, RoadLayer.Deck, out _); }
            return deckNear && world.RoadUnder(xz, 24, out var h) && h.RoadY < level - RoadConstants.PassOver - LearnerFall * math.distance(xz, at);
        }

        /// <summary>The steepest fall of a road ahead (rise over run).</summary>
        const float LearnerFall = 0.15f;
        float2 deckAsked = float.NaN;
        bool deckNear;

        /// <summary>The steepest climb the look-ahead follows up a deck (rise over run).</summary>
        const float LearnerClimb = 0.09f;
        bool MayDrive(float2 xz) => world.CarMayDrive(xz) && !InClosedLane(xz) && !UnderParkedCar(xz);

        /// <summary>The middle of a road that goes on: a car parked at its side does not end it.</summary>
        bool GoesOn(float2 xz) => world.CarMayDrive(xz) && !InClosedLane(xz);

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
            int sense = math.abs(math.dot(t, v)) < 0.5f ? Sense(h.Id) : 0;   // into a road across the way: the way it is driven, a roundabout never clockwise
            if (sense != 0 ? sense < 0 : math.dot(t, v) < 0f) t = -t;
            along = t; toMiddle = (float2)(h.Point - new double2(u.E, u.N));
            var p = at + toMiddle;
            for (int k = 0; k < 4; k++)
            {
                p += t * 6f;
                if (!float.IsNaN(world.ReferenceY)) world.ReferenceY = h.RoadY + 1.5f;   // at the road's own height, up or down a bridge
                if (!CarRoadUnder(p, 8, out var g) || g.Distance > g.Flat || !GoesOn(p)) return false;   // (a slip road's line ends beside the road it joins)
                var w = (float2)g.Tangent; if (math.dot(w, t) < 0f) w = -w;
                if (math.dot(w, t) < 0.2f) return false;
                if (g.Distance < 2.5) { var q = FloatingOrigin.ToUtm(p); p += (float2)(g.Point - new double2(q.E, q.N)); }
                t = w; h = g;
            }
            return true;
        }

        readonly LearnerBends roadAhead = new LearnerBends();
        LearnerBends.Narrowing roundWorks;
        float bendCap = float.PositiveInfinity, nextBendLook, bendsLost, bendPull = LearnerBends.Brake;

        /// <summary>LEARNER slows for bends, junctions and the road's end ahead (<see cref="LearnerBends"/>): the most speed now (m/s), infinite with nothing to slow for. Looked up ten times a second.</summary>
        float BendCap(ref CarState s, float dt)
        {
            if (!learner || !car.Guide.Armed || car.Guide.Out || s.VF < LearnerGuide.TurnSpeed) { nextBendLook = 0f; roadAhead.Clear(); return bendCap = float.PositiveInfinity; }
            if ((nextBendLook -= dt) > 0f) return bendCap;
            nextBendLook = 0.1f;
            var (mu, brakes) = Opponents.SpeedProfile.Grip(car.Spec, s.SurfaceKind, car.Winter, car.Tyres);
            bool steered = math.abs(car.LastInput.Steer - car.Guide.Bias) > LearnerGuide.LetGo;
            float grip = mu * CarSim.Gravity * (steered ? LearnerBends.SteeredShare : LearnerBends.GripShare);   // a driver who steers takes the bend his own way
            float plan = LearnerBends.Plan * math.min(1f, brakes), was = world.ReferenceY;
            world.ReferenceY = s.Pos.y;
            try { ReadRoadAhead(s.Pos.xz, s.Vel, s.Speed * s.Speed / (2f * plan) + 2f * LearnerBends.Step); }
            finally { world.ReferenceY = was; }
            roadAhead.Narrow(roundWorks ??= NarrowByWorks);   // GameController.Roadworks.cs
            // In the middle of a junction no road runs the car's way: it keeps to the speed it came with a moment longer, not full gas in the turn.
            bendsLost = roadAhead.Count > 0 ? 0f : bendsLost + 0.1f;
            bendCap = roadAhead.Count > 0 || bendsLost > 1f ? roadAhead.Cap(grip, plan) : math.max(math.min(bendCap, s.Speed), LearnerBends.AcrossSpeed);
            float behind = TrafficCapAhead(s, plan, steered); bendPull = behind < bendCap ? LearnerBends.Pull(s.Speed, behind, 18f * brakes) : LearnerBends.Brake;
            return bendCap = math.min(bendCap, behind);
        }

        readonly LearnerLights redStops = new LearnerLights();
        readonly System.Collections.Generic.List<TrafficPlant> lightPlants = new System.Collections.Generic.List<TrafficPlant>();
        readonly System.Collections.Generic.List<double2> lightPath = new System.Collections.Generic.List<double2>(LearnerBends.Points + 1);
        Func<StopLine, bool> lightMine;
        float lightsPull;

        /// <summary>The hardest LEARNER brakes for a red light (m/s²).</summary>
        float RedLightBrake()
        {
            var (mu, brakes) = Opponents.SpeedProfile.Grip(car.Spec, car.State.SurfaceKind, car.Winter, car.Tyres);
            return math.max(LevelCrossings.Brake, LearnerLights.Grip * mu * CarSim.Gravity * math.min(1f, brakes));
        }

        /// <summary>LEARNER stops at red lights (<see cref="LearnerLights"/>), along the road ahead it read for the bends, or straight on where it reads none (at walking pace); infinite with none ahead.</summary>
        float LightsCap(float dt)
        {
            lightsPull = 0f;
            if (!learner || car == null || trafficSignals == null || !car.Guide.Armed || car.Guide.Out || car.State.VF < -0.1f || flow.Phase != Phase.Racing) { redStops.Reset(); return float.PositiveInfinity; }
            ref var s = ref car.State; var u = FloatingOrigin.ToUtm(s.Pos); var at = new double2(u.E, u.N); var way = (double2)CarSim.Forward(s.Yaw); bool waited = redStops.Waiting;
            lightPlants.Clear(); trafficSignals.PlantsNear(at, 220, lightPlants); lightPlants.RemoveAll(p => p.Use == RoadworksSite.Use);   // (WorksCap)
            lightPath.Clear(); lightPath.Add(at);
            for (int i = 1; i < roadAhead.Count; i++) { var q = FloatingOrigin.ToUtm(roadAhead.Line[i]); var p = new double2(q.E, q.N); if (lightPath.Count > 1 || math.dot(p - at, way) > 1) lightPath.Add(p); }
            if (lightPath.Count == 1) lightPath.Add(at + way * 25);
            // The lights stand by the roads on the ground (SignalPlacement): not those over the car's tunnel or under its bridge.
            float cap = redStops.Cap(lightPlants, lightPath, s.Speed, RedLightBrake(), car.Pedal, trafficSignals.Clock(), dt, lightMine ??= OnMyLevel, out lightsPull);
            if (redStops.Waiting && !waited) RallyLog.Info("learner: stands at a red light");
            return cap;
        }

        bool OnMyLevel(StopLine line)
        {
            var xz = FloatingOrigin.ToWorldXZ(new Utm33(line.Point.x, line.Point.y)); float was = world.ReferenceY;
            world.ReferenceY = car.State.Pos.y + LearnerClimb * math.min(30f, math.distance(xz, car.State.Pos.xz));
            try { return !world.RoadUnder(xz, 8, out var h) || !h.Tunnel && !h.Bridge; }
            finally { world.ReferenceY = was; }
        }

        /// <summary>LEARNER stays behind a car ahead in its lane and keeps to its own when one comes (27 Dec 2026: head-on into one at 178 km/h with the gas held).</summary>
        float TrafficCapAhead(in CarState s, float plan, bool steered)
        {
            float cap = float.PositiveInfinity;
            if (trafficSim == null || roadAhead.Count < 2) return cap;
            var me = CarController.GuideView(s, car.Spec, 0f);
            for (int i = 0; i < Rally.Traffic.TrafficSim.Capacity; i++)
            {
                if (!trafficSim.Cars[i].Alive) continue;
                trafficSim.Pose(i, out var p, out var way, out float y);
                var at = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)); float far = math.distance(at, s.Pos.xz);
                if (far > 300f || math.abs(y - s.Pos.y) > 4f + LearnerClimb * far) continue;   // under or over it
                var type = Rally.Traffic.VehicleSheet.All[trafficSim.Cars[i].Type];
                cap = math.min(cap, roadAhead.Behind(me, at, (float2)way * trafficSim.Cars[i].V, type.Length * 0.5f, type.Width * 0.5f, car.Spec.BodyZ + car.Spec.BodySize.z * 0.5f, car.Spec.BodySize.x * 0.5f, plan, steered, math.dot((float2)way, CarSim.Forward(s.Yaw)) < -0.5f));
            }
            return cap;
        }

        /// <summary>The road ahead into <see cref="roadAhead"/>, <paramref name="reach"/> m on and at least as far as its steering looks.</summary>
        void ReadRoadAhead(float2 at, float2 vel, float reach)
        {
            if (ReadRouteAhead(at, vel, reach)) return;
            if (roadAhead.Beside(at, out var on, out var ran) && math.dot(ran, math.normalizesafe(vel)) > 0.5f) { at = on; vel = ran; }
            roadAhead.Clear();
            if (!CarRoadUnder(at, 14, out var h)) return;
            var t = (float2)h.Tangent; if (math.dot(t, vel) < 0f) t = -t;
            if (math.dot(t, math.normalizesafe(vel)) < 0.5f) return;   // across it: in a junction
            var u = FloatingOrigin.ToUtm(at); var p = at + (float2)(h.Point - new double2(u.E, u.N));
            roadAhead.Add(p, t, (float)h.Flat); roadAhead.TwoWay = Sense(h.Id) == 0;
            if (!roads.Ring(h.Id)) ringFrom = t;
            int most = math.clamp(2 + (int)(reach / LearnerBends.Step), 7, LearnerBends.Points), gap = 0, turned = 0;
            var fork = p; RoadHit forked = default, across = default;
            while (roadAhead.Count + gap < most)
            {
                p += t * LearnerBends.Step;
                if (!TileReady(TileKey.At(TileKind.Coarse, FloatingOrigin.ToUtm(p)))) return;
                if (!float.IsNaN(world.ReferenceY)) world.ReferenceY = h.RoadY + 1.5f;   // at the road's own height, up or down a bridge
                bool road = CarRoadUnder(p, 8, out var g) && g.Distance <= g.Flat && GoesOn(p);
                float along = road ? math.abs(math.dot((float2)g.Tangent, t)) : 0f;
                int into = 0;
                if (gap == 0 && roads.Ring(h.Id) && RingExit(h, p, t, out var exit, out var at2)) { g = exit; p = at2; }
                // Where roads meet the nearest one may be another's (a side road, a road across): the own one goes on within three steps, or the bend is into that one, or it is a T, a roundabout or the end.
                else if (along < 0.5f || along < 0.9f && g.Id != h.Id)
                {
                    if (gap == 0) { across = road ? g : default; forked = default; if (!road) roadAhead.End = GoesOn(p) ? float.PositiveInfinity : LearnerBends.EndSpeed; }
                    if (along >= 0.5f && forked.Id == 0) { forked = g; fork = p; }
                    if (++gap <= 3 && !(road && roads.Ring(g.Id))) continue;   // (no road goes on through a roundabout)
                    if (forked.Id != 0 && !roads.Ring(forked.Id)) { g = forked; p = fork; }
                    else
                    {
                        if (across.Id == 0 || turned++ > 0) { if (across.Id != 0) roadAhead.End = LearnerBends.AcrossSpeed; return; }
                        g = across; into = Sense(g.Id); if (into == 0) into = math.dot((float2)g.Tangent, new float2(t.y, -t.x) + t) < 0f ? -1 : 1;   // a T: to the right, the nearer lane
                        p = FloatingOrigin.ToWorldXZ(new Utm33(g.Point.x, g.Point.y));
                    }
                }
                else for (; gap > 0; gap--) roadAhead.Add(p - t * (gap * LearnerBends.Step), t, (float)h.Flat);
                gap = 0; roadAhead.End = float.PositiveInfinity;
                if (g.Distance < 2.5) { var q = FloatingOrigin.ToUtm(p); p += (float2)(g.Point - new double2(q.E, q.N)); }
                var w = (float2)g.Tangent; t = into != 0 ? w * into : math.dot(w, t) < 0f ? -w : w; h = g; roadAhead.Add(p, t, (float)g.Flat);
            }
        }

        /// <summary>The way the car came to the roundabout it is on.</summary>
        float2 ringFrom;

        /// <summary>The way a road is driven along its line: 1, −1 against it, 0 both ways.</summary>
        int Sense(long way) => roads.Ring(way) ? 1 : roads.WayOneway(way);

        /// <summary>Straight on through a roundabout: from <paramref name="p"/> on its ring the arm to the right that goes on about the way the car came. (On a route the route says which.)</summary>
        bool RingExit(in RoadHit ring, float2 p, float2 t, out RoadHit exit, out float2 at)
        {
            float turns = math.dot((float2)ring.Tangent, t) * Sense(ring.Id) < 0f ? -1f : 1f;   // -1: against its way, which a driver may have chosen
            var right = new float2(t.y, -t.x) * turns; at = p + right * 8f + t * 3f;
            if (!CarRoadUnder(at, 5, out exit) || roads.Ring(exit.Id) || !GoesOn(at)) return false;
            var w = (float2)exit.Tangent; if (math.dot(w, right) < 0f) w = -w;
            int sense = Sense(exit.Id);
            // With no arm straight on (three arms), the first past it.
            float past = (ringFrom.x * t.y - ringFrom.y * t.x) * turns;   // + : the ring has turned past the way it came
            return math.dot(w, ringFrom) > (past > 0.35f ? -0.5f : 0.6f) && math.dot(w, right) > 0.25f && (sense == 0 || math.dot((float2)exit.Tangent * sense, w) > 0f);
        }

        /// <summary>On a route the way ahead is the route's own (which exit of a roundabout, which arm of a fork), where the car is on it and it lies on roads a car may use; false otherwise.</summary>
        bool ReadRouteAhead(float2 at, float2 vel, float reach)
        {
            if (stage == null) return false;
            var q = stage.Nearest(at, 8f);
            if (!q.Hit || q.Distance > 7f || math.dot(q.Tangent, math.normalizesafe(vel)) < 0.5f || !CarRoadUnder(at, 14, out var h)) return false;
            roadAhead.Clear(); roadAhead.TwoWay = Sense(h.Id) == 0; float half = (float)h.Flat, was = world.ReferenceY; int off = 0;
            for (int i = 0, most = math.clamp(2 + (int)(reach / LearnerBends.Step), 7, LearnerBends.Points); i < most && q.S + i * LearnerBends.Step < stage.Length; i++)
            {
                var p = stage.SampleAtDistance(q.S + i * LearnerBends.Step);
                var g = LearnerProbe(p.XZ);
                if (g == LearnerGround.Unknown) break;
                // One or two points off the road are a joint or a jog of the line; more, and it leaves the roads.
                if (g == LearnerGround.Blocked && !UnderParkedCar(p.XZ)) { if (++off > 2) { roadAhead.Count = math.max(0, roadAhead.Count - 2); break; } } else off = 0;
                world.ReferenceY = was + LearnerClimb * i * LearnerBends.Step;
                // The road's own middle where it runs the route's way: the route's line lies up to some metres beside it and jogs where two ways meet.
                float2 on = p.XZ, way = CarSim.Forward(p.Yaw);
                if (CarRoadUnder(p.XZ, 8, out var r))
                {
                    var t = (float2)r.Tangent; float same = math.dot(t, way); half = math.max(1.8f, (float)(r.Flat - r.Distance));
                    if (math.abs(same) > 0.9f && r.Distance < 4) { on = FloatingOrigin.ToWorldXZ(new Utm33(r.Point.x, r.Point.y)); way = same < 0f ? -t : t; half = (float)r.Flat; }
                }
                world.ReferenceY = was;
                roadAhead.Add(on, way, half);
            }
            return roadAhead.Count > 2;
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
