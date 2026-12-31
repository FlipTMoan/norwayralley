using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Rally.Opponents;
using Rally.Track;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// AI opponents (tasks/plan_20261218_ai_opponents.md), Mode A RACE (P1): <c>&amp;opp=N</c> puts N AI cars from the
    /// roster (<see cref="OpponentRace"/>, picked by the stage's start so a shared link gives the same field) on the grid ahead of the
    /// player, who starts last; <c>&amp;skill=easy|normal|hard</c> sets their grip use. Off (FREE) by default; the start screen's MODE or a link turns it on. Road traffic is off while a race runs (UpdateTraffic).
    /// Each car is an <see cref="OpponentCar"/> (Rally.Opponents): CarSim physics within 300 m of the player on loaded ground for the
    /// nearest <see cref="PhysicsSlots"/> cars, the kinematic model for the rest; they follow and pass each other and the player
    /// (<see cref="RaceTraffic"/>). Its view is the garage prefab of the character's car (another kind when that car is not in the
    /// garage), in the character's paint with its start number, drawn from the AI car's state by <see cref="CarController.Pose"/>; the
    /// prefab's CarController, audio, effects and damage visuals are removed and its colliders are off (contact: <see cref="OpponentContact"/>).
    /// Updated after the player's car with the same frame step (≤ 50 ms, none while paused), before the friends' car contact, inside
    /// FrameProbe "opp" (".opp.sim", ".opp.view"); with <c>?probe</c> the average and p95 per frame are logged every 10 s ("opp:").
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Most AI cars on a desktop and on a phone (NEAR detail range), plan §7.2.</summary>
        public const int MaxOpponents = 7, MaxOpponentsPhone = 3;
        /// <summary>
        /// Cars under physics at once on a desktop and on a phone: P0 measured ~0.15–0.2 ms per CarSim substep per car in wasm, so a
        /// 30 fps phone (4 substeps) pays ~0.6 ms a car, over the 0.4 ms gate: phones get 1 physics slot (plan §9 P0 gate).
        /// </summary>
        public const int PhysicsSlotsDesktop = 4, PhysicsSlotsPhone = 1;
        /// <summary>Not drawn beyond this (m).</summary>
        public const float OpponentDrawMetres = 600f;

        OpponentRace race;
        GameObject[] oppViews;
        Transform[][] oppPivots, oppSpins;
        Renderer[][] oppRenderers;   // the parts that cast a shadow
        bool[] oppPhysics, oppShadow;
        float[] oppOffLogged, oppOffNext;
        int oppPlacedResets = -1;
        readonly List<float> oppMs = new List<float>(1024);
        float oppNextLog;

        /// <summary>
        /// What the machine allows (the owner's rule: every rendered feature throttled by the machine's performance): the physics slots and
        /// the draw range on the phone budget (<paramref name="nearBudget"/>) and at a QUALITY step (QualityLadder.FarTraffic off: one slot,
        /// 300 m). Read each frame, so AUTO works during a race. Pure, for tests.
        /// </summary>
        public static (int slots, float draw) OpponentLimits(bool nearBudget, int step) =>
            (QualityLadder.OpponentPhysicsSlots(nearBudget ? PhysicsSlotsPhone : PhysicsSlotsDesktop, step),
             QualityLadder.TrafficFarM(nearBudget ? OpponentDrawMetres * 0.5f : OpponentDrawMetres, step));

        /// <summary>Most AI cars on this device.</summary>
        int OpponentsMax => nearDetail ? MaxOpponentsPhone : MaxOpponents;

        /// <summary>OPPONENTS one step from the count shown (at most <paramref name="max"/>), round from the last to 1. Pure, for tests.</summary>
        public static int StepCount(int count, int dir, int max) => (math.min(count, max) - 1 + dir + max) % max + 1;

        /// <summary>An AI car casts a shadow this near (m): 60, 25 on a phone or once QUALITY turns far shadows off (a garage car has many parts, drawn again per shadow cascade). Pure, for tests.</summary>
        public static float ShadowMetres(bool nearBudget, int step) => nearBudget || !QualityLadder.IsOn(QualityFeature.LongShadows, step) ? 25f : 60f;

        int PhysicsSlots => OpponentLimits(nearDetail, QualityLadder.Current).slots;
        float OpponentDraw => OpponentLimits(nearDetail, QualityLadder.Current).draw;

        /// <summary>In a friends room: no race there until phase P3 (the AI cars would be this player's alone).</summary>
        bool InRoom => session != null && !session.Closed;

        /// <summary>A race is on: no road traffic then (the stage is a closed road; UpdateTraffic asks).</summary>
        bool RaceRunning => race != null;

        static string QueryValue(string query, string key)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith(key + "=", StringComparison.Ordinal)) return part.Substring(key.Length + 1);
            return null;
        }

        /// <summary>The link's <c>&amp;opp=N</c> / <c>&amp;mode=race</c>: AI cars wanted, 0 without them, at most <see cref="MaxOpponents"/> (<see cref="MaxOpponentsPhone"/> on a phone). Pure, for tests.</summary>
        public static int OpponentsFromQuery(string query, bool phone = false)
        {
            string mode = QueryValue(query, "mode");
            if (mode != null && mode != "race") return 0;   // &mode=free (TAG is P2)
            if (int.TryParse(QueryValue(query, "opp"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                return math.clamp(n, 0, phone ? MaxOpponentsPhone : MaxOpponents);
            return mode == "race" ? DefaultOpponents : 0;   // &mode=race alone: the default field (owner Q5)
        }

        /// <summary>RACE without &amp;opp=: 3 AI cars (plan Q5, phones and desktops alike).</summary>
        public const int DefaultOpponents = 3;

        /// <summary>A stage sample this close to a ferry line (m) is on it; this many metres of them make a ferry leg (a quay's approach is shorter).</summary>
        public const float FerryClear = 60f, FerryRefuseMetres = 400f;

        /// <summary>Metres of the stage line on a ferry line (<paramref name="onFerry"/>: a point within <see cref="FerryClear"/> of one). Pure, for tests.</summary>
        public static float FerryMetres(RouteSample[] samples, Func<Utm33, bool> onFerry)
        {
            float metres = 0f;
            for (int i = 1; i < samples.Length; i++)
            {
                var a = samples[i - 1]; var b = samples[i];
                if (onFerry(new Utm33(0.5 * (a.E + b.E), 0.5 * (a.N + b.N)))) metres += b.S - a.S;
            }
            return metres;
        }

        /// <summary>A race on the endless stage without <c>&amp;len=</c>: 10 km (plan_20261218_ai_opponents §2.1).</summary>
        public const float DefaultRaceKm = 10f;

        /// <summary>The link's <c>&amp;len=</c> race length on the endless stage (km, 1 to 100; <see cref="DefaultRaceKm"/> without it). Pure, for tests.</summary>
        public static float RaceLengthKm(string query) =>
            float.TryParse(QueryValue(query, "len"), NumberStyles.Float, CultureInfo.InvariantCulture, out float km) && km > 0f ? math.clamp(km, 1f, 100f) : DefaultRaceKm;

        /// <summary>The link's <c>&amp;skill=</c> (NORMAL without it). Pure, for tests.</summary>
        public static Skill SkillFromQuery(string query) => Roster.ParseSkill(QueryValue(query, "skill"));

        string OpponentQuery()
        {
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;   // editor / batch runs (PreviewShots -previewQuery), as Boot
#endif
            return query;
        }

        bool raceOn;
        int raceCount = DefaultOpponents;
        Skill raceSkill = Skill.Normal;

        /// <summary>
        /// The race choice for this visit: a link's <c>&amp;mode=</c> / <c>&amp;opp=</c> / <c>&amp;skill=</c> where it says, else the start
        /// screen's saved MODE / OPPONENTS / SKILL (localStorage <c>rally.mode</c>, <c>rally.opp</c>, <c>rally.skill</c>). FREE without
        /// either. <paramref name="count"/> is the field for RACE (1 to <see cref="MaxOpponents"/>), kept while FREE. Pure, for tests.
        /// </summary>
        public static void RaceChoice(string query, string storedMode, string storedOpp, string storedSkill, out bool on, out int count, out Skill skill)
        {
            count = int.TryParse(storedOpp, NumberStyles.Integer, CultureInfo.InvariantCulture, out int c) ? math.clamp(c, 1, MaxOpponents) : DefaultOpponents;
            if (QueryValue(query, "mode") != null || QueryValue(query, "opp") != null)
            {
                int n = OpponentsFromQuery(query);
                on = n > 0;
                if (on) count = n;
            }
            else on = storedMode == "race";
            skill = Roster.ParseSkill(QueryValue(query, "skill") ?? storedSkill);
        }

        /// <summary>WireSettings: the race choice from the link or the saved one.</summary>
        void WireRace()
        {
            RaceChoice(OpponentQuery(), BrowserDom.LocalGet("rally.mode"), BrowserDom.LocalGet("rally.opp"), BrowserDom.LocalGet("rally.skill"), out raceOn, out raceCount, out raceSkill);
            if (raceOn) RallyLog.Info($"race: {raceCount} AI cars, {raceSkill.ToString().ToUpperInvariant()}");
            ShowRaceChoice();   // the settings rows were filled before this (WireLearner)
        }

        /// <summary>The start screen's MODE / OPPONENTS / SKILL buttons (a click steps +1): saved, a link's keys dropped, the field made again.</summary>
        void StepRace(string name, int dir)
        {
            if (!OnStartScreen) { Say("ESC or MENU: back to the start screen to change the race", 2.5f); return; }
            if (name == "raceModeBtn")
            {
                if (gpsOn) { Say("STOP FOLLOWING FIRST", 3f); return; }
                int mode = NextMode(gpsAsked ? 2 : raceOn ? 1 : 0, dir);   // GameController.Gps.cs
                raceOn = mode == 1;
                if (gpsAsked != (mode == 2)) ChooseGps(mode == 2);
            }
            else if (name == "raceOppBtn") raceCount = StepCount(raceCount, dir, OpponentsMax);
            else raceSkill = (Skill)(((int)raceSkill + dir + 3) % 3);
            BrowserDom.LocalSet("rally.mode", raceOn ? "race" : "free");
            BrowserDom.LocalSet("rally.opp", raceCount.ToString(CultureInfo.InvariantCulture));
            BrowserDom.LocalSet("rally.skill", raceSkill.ToString().ToLowerInvariant());
            string q = BrowserDom.UrlParams();
            foreach (var k in new[] { "mode", "opp", "skill", "track" }) q = ShareLinks.Without(q, k);   // the address bar follows (UpdateAddress)
            BrowserDom.UrlReplace(q);
            DisposeOpponents();   // the next frame on a stage makes the new field
            RallyLog.Info($"race: {(raceOn ? $"{raceCount} AI cars, {raceSkill.ToString().ToUpperInvariant()}" : gpsAsked ? "FOLLOW GPS" : "FREE")} (start screen)");
        }

        /// <summary>RefreshSettings: the start screen's race buttons.</summary>
        void ShowRaceChoice()
        {
            Hud?.SetRaceChoice(gpsOn || gpsAsked ? "MODE: FOLLOW GPS" : raceOn ? "MODE: RACE" : "MODE: FREE", raceOn && !gpsOn && !gpsAsked ? $"OPPONENTS: {math.min(raceCount, OpponentsMax)}" : null,
                raceOn && !gpsOn && !gpsAsked ? "SKILL: " + raceSkill.ToString().ToUpperInvariant() : null);
        }

        /// <summary>A race on the endless stage needs this much road before it turns back (m).</summary>
        const float MinRaceMetres = 500f;

        /// <summary>The stage's metre 40 m (and 2 %: the stage cuts corners, its metres are fewer) before the road's first turn back; infinite without one.</summary>
        static float RoadEndOf(RoadLine road, float stageLength)
        {
            double back = road.FirstTurnBack();
            return back >= road.Length ? float.PositiveInfinity : (float)(0.98 * back * stageLength / road.Length) - 40f;
        }

        /// <summary>
        /// The seed of an endless stage: the link's own, but for a race the first of its variants whose first two sectors do not turn back
        /// on themselves within the race's length (else the one that goes farthest): a free drive may turn round in a dead end, a field of
        /// cars cannot. When none of them gets far, the start road is tried the other way too (<paramref name="first"/> and firstSample then
        /// face the other way from the same spot). The same link gives the same stage.
        /// </summary>
        ulong StageSeed(ref RoadEdge first)
        {
            if (!raceOn || InRoom) return link.Seed;
            float want = RaceLengthKm(OpponentQuery()) * 1000f * 1.05f + 100f;
            ulong best = link.Seed; double far = -1;
            var pts = new List<Utm33>();
            var ways = new List<(RoadEdge edge, int sample)> { (first, firstSample) };
            if (edges.Link(first) is { } l)
            {
                var back = first; back.From = first.To; back.To = first.From; back.Length = math.max(1f, l.Length - first.Length);
                if (edges.Link(back) is { } lb) ways.Add((back, math.clamp(l.Points.Count - 1 - firstSample, 0, lb.Points.Count - 2)));
            }
            int k = 0, chosen = 0;
            for (; k < 32 * ways.Count && far < want; k++)
            {
                int way = k / 32;
                if (way == 1 && far >= 0.25 * want) break;   // far enough the usual way
                ulong seed = link.Seed + (ulong)(k % 32) * 0x9E3779B97F4A7C15ul;
                var w = new RoadWalk(edges, seed, ways[way].edge);
                pts.Clear();
                for (int sector = 0; sector < 2 && w.ExtendSector(); sector++) edges.AppendPoints(w.LastSector, pts, ways[way].sample, null);
                if (pts.Count < 2) continue;
                double r = new RoadLine(pts).FirstTurnBack();
                if (r > far + 1) { far = r; best = seed; chosen = way; }
            }
            (first, firstSample) = ways[chosen];
            RallyLog.Info(FormattableString.Invariant($"race: endless stage {best:x}{(chosen == 1 ? " the other way along the start road" : "")} after {k} tries, {far / 1000:0.0} km before the road turns back"));
            return best;
        }

        readonly List<TrafficPlant> oppPlants = new List<TrafficPlant>(8);

        /// <summary>
        /// The red-light rule for the AI cars (plan §6.2, the rules equal for both): a car that crosses a stop line on red at 1 m/s
        /// or more gets the player's 10 s (one <see cref="RedLightWatch"/> per car, where the signals are loaded: near the player).
        /// </summary>
        void CheckOpponentRedLights()
        {
            if (trafficSignals == null || oppWatch == null) return;
            double clock = trafficSignals.Clock();
            for (int i = 0; i < race.Cars.Length; i++)
            {
                var c = race.Cars[i];
                var u = FloatingOrigin.ToUtm(c.State.Pos.xz);
                var now = new double2(u.E, u.N);
                if (!c.Out && !double.IsNaN(c.LastUtm.x))
                {
                    oppPlants.Clear();
                    trafficSignals.PlantsNear(now, 80, oppPlants);
                    var plant = oppPlants.Count > 0 ? oppWatch[i].Check(oppPlants, c.LastUtm, now, c.Speed, clock) : null;
                    if (plant != null)
                    {
                        c.RanRedLight();
                        RallyLog.Info(FormattableString.Invariant($"opp: {race.Character(i).Name} ran a red light at plant {plant.Id} at {c.Speed * 3.6f:0} km/h, +{OpponentCar.RedLightPenalty:0} s"));
                    }
                }
                c.LastUtm = now;
            }
        }

        const string RaceNotInRoom = "RACE: NOT IN A ROOM YET · FREE DRIVE";
        RedLightWatch[] oppWatch;
        /// <summary>The player's metre in the race, followed along the line (<see cref="PathBuffer.Follow"/>): places, gaps and the finish on an endless stage.</summary>
        float playerS;
        PathBuffer playerPath;
        RoadLine raceRoad;      // the road under the stage line (its points before simplifying), and the stage it is of
        StageRoute raceRoadOf;

        /// <summary>The race (surveys, tests); null when off.</summary>
        public OpponentRace Race => race;

        /// <summary>The field's seed: the stage's start rounded to 10 m (the same link gives the same opponents on every device).</summary>
        static ulong RaceSeed(StageRoute s)
        {
            var p = s.Samples[0];
            return ((ulong)(long)math.round(p.E / 10.0) * 0x9E3779B1ul) ^ ((ulong)(long)math.round(p.N / 10.0) << 20) ^ 0xA1u;
        }

        const float OpponentCarsWaitS = 30f;
        float oppCarsAsked = -1f;

        /// <summary>The files of the cars this stage's race drives are here (they are asked for); true without a race.</summary>
        bool OpponentCarsHere()
        {
            int n = raceOn && !InRoom ? math.min(raceCount, OpponentsMax) : 0;
            if (n == 0 || stage == null || carFiles == null) return true;
            bool all = true;
            foreach (int i in Roster.Pick(RaceSeed(stage), n, raceSkill)) if (Roster.All[i].Car != CarKind.Buggy) all &= WantCar(Roster.All[i].Car);
            return all;
        }

        void UpdateOpponents(float dt)
        {
            if (stage == null || car == null || world == null)
            {
                if (race != null && finishedStage != null) { DisposeOpponents(FinishRace()); }   // the player crossed the line this frame (ContinueFree): the table stays
                else DisposeOpponents();
                if (raceResultUntil > 0f && Time.unscaledTime > raceResultUntil) { raceResultUntil = 0f; Hud?.ShowRace(null, null); }
                return;
            }
            if (raceResultUntil > 0f) { raceResultUntil = 0f; Hud?.ShowRace(null, null); }   // a new start: the table goes
            if (race != null && InRoom) { DisposeOpponents(); oppPlacedResets = -2; Say(RaceNotInRoom, 4f); return; }   // joined a room during the race
            if (race == null)
            {
                if (oppPlacedResets == -2) return;   // asked once per stage
                int n = raceOn ? math.min(raceCount, OpponentsMax) : 0;   // the start screen's MODE / OPPONENTS / SKILL
                if (n == 0) { oppPlacedResets = -2; return; }
                if (InRoom) { oppPlacedResets = -2; Say(RaceNotInRoom, 4f); return; }
                float ferry = boats != null ? FerryMetres(stage.Samples, u => boats.NearFerry(u, FerryClear)) : 0f;
                if (ferry >= FerryRefuseMetres)
                {
                    // The AI drives the stage line; a ferry leg is open water (plan §6.4): no race on such a route (owner Q: refuse, not split).
                    oppPlacedResets = -2;
                    Say("RACE: NOT ON ROUTES WITH A FERRY · FREE DRIVE", 6f);
                    RallyLog.Info(FormattableString.Invariant($"race: refused, {ferry:0} m of the stage on a ferry line (NVDB 770)"));
                    return;
                }
                if (walk != null && RoadEndOf(new RoadLine(stagePoints), stage.Length) - route.Nearest(car.State.Pos.xz, 120f).S < MinRaceMetres)
                {
                    oppPlacedResets = -2;
                    Say("RACE: THE ROAD IS TOO SHORT HERE · FREE DRIVE", 6f);
                    RallyLog.Info("race: refused, the road turns back too soon");
                    return;
                }
                // RACE switched on with the world already here: the cars' files first (a car that does not come is replaced by one that did).
                if (!OpponentCarsHere())
                {
                    if (oppCarsAsked < 0f) oppCarsAsked = Time.unscaledTime;
                    if (Time.unscaledTime - oppCarsAsked < OpponentCarsWaitS) return;
                }
                oppCarsAsked = -1f;
                CreateOpponents(n, raceSkill);
                if (race == null) { oppPlacedResets = -2; return; }
                if (walk != null) race.Length = RaceLengthKm(OpponentQuery()) * 1000f;   // the endless stage has no end: the race has a length
            }
            long t0 = FrameProbe.Start(), w0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var cars = race.Cars;
            ref var me = ref car.State;
            if (raceRoadOf != stage) { raceRoadOf = stage; raceRoad = new RoadLine(stagePoints); if (walk != null) race.RoadEnd = RoadEndOf(raceRoad, stage.Length); }   // the endless stage has grown
            foreach (var c in cars)
            {
                c.Path.SetRoute(stage, raceRoad);   // the endless stage grows into a new StageRoute with the same start
                c.Path.Tyres = tyres; c.Path.Winter = winter; c.Path.Grit = trackGrit;   // the player's tyres and the winter road where the player is (fair, same season)
            }
            bool racing = flow.Phase == Phase.Racing;
            bool newStart = oppPlacedResets == -1 || (!racing && oppPlacedResets != me.Resets);
            if (playerPath == null) playerPath = new PathBuffer(stage) { Spec = car.Spec };
            playerPath.SetRoute(stage, raceRoad);
            float myS = playerS = playerPath.Follow(me.Pos.xz, newStart ? float.NaN : playerS, route.Nearest(me.Pos.xz, 120f).S);
            ChoosePhysics(me.Pos.xz);
            if (newStart)
            {
                // A new start (stage loaded, RESTART, a resumed drive): the grid ahead of the player, who is last.
                oppPlacedResets = me.Resets;
                race.PlaceGrid(myS, world, i => oppPhysics[i]);
                Array.Clear(oppOffLogged, 0, oppOffLogged.Length);   // the cars' counters start again too
                RallyLog.Info(FormattableString.Invariant($"opp: grid of {cars.Length} ahead of the player at {myS:0} m of {stage.Length / 1000f:0.0} km, pole at {cars[0].S:0} m"));
            }
            // The player as the AI sees them, on the path of the AI car nearest along the line (its window holds them).
            int near = 0;
            for (int i = 1; i < cars.Length; i++) if (math.abs(cars[i].S - myS) < math.abs(cars[near].S - myS)) near = i;
            var body = car.Spec.BodySize;
            var player = RaceCar.On(cars[near].Path, me.Pos.xz, myS, me.Speed, body.z, body.x);
            SeePeople(cars[near].Path);   // GameController.People.cs: the AI drivers pass cyclists and pedestrians like slow cars
            race.LearnerPlayer = car.Learner != null;   // no blocking against a learner
            if (Time.timeScale > 0f)   // the help screen pauses the game: no step (CarSim must not see dt 0)
                RaceStops(race.Stops);   // GameController.Trains.cs: closed level crossings on the stage
                race.Frame(math.max(1e-4f, dt), world, stage, player, true, i => oppPhysics[i], !racing && flow.Phase != Phase.Finished);   // the player's car's step (CarController); a retired player's rivals race on
            if (racing) CheckOpponentRedLights();
            for (int i = 0; i < cars.Length; i++)   // stuck: RECOVER out of view and more than 60 m away (plan §3.7), 5 s as for the player
            {
                var c = cars[i];
                if (!c.WantsRecover || (c.StuckFor < OpponentCar.StuckInViewSeconds && (math.distance(c.State.Pos.xz, me.Pos.xz) < 60f || Seen(c.State.Pos)))) continue;
                if (math.distance(c.Path.At(c.S + 5f).Line, me.Pos.xz) < 6f) continue;   // the player stands there
                c.Recover(world);
                RallyLog.Info(FormattableString.Invariant($"opp: {race.Character(i).Name} stuck at {c.S:0} m: RECOVER, +{OpponentCar.RecoverPenalty:0} s ({c.Recoveries} so far)"));
            }
            for (int i = 0; i < cars.Length; i++)   // survey: where a car leaves the road (every 2 s while it adds off-road metres)
            {
                var c = cars[i];
                if (c.OffroadMetres > oppOffLogged[i] + 0.5f && Time.unscaledTime > oppOffNext[i])
                {
                    var p = c.Path.At(c.S);
                    var r = RaceCar.Of(c);
                    float yawErr = math.degrees(math.atan2(math.sin(c.State.Yaw - p.Yaw), math.cos(c.State.Yaw - p.Yaw)));
                    RallyLog.Info(FormattableString.Invariant($"opp: {race.Character(i).Name} off the road at {c.S:0} m, {c.Speed * 3.6f:0} km/h (profile {p.Speed * 3.6f:0}, bend {p.Limit * 3.6f:0}, R {1f / math.max(1e-4f, math.abs(p.Kappa)):0} m), {r.Lat:+0.0;-0.0} m from the centre (half {p.Half:0.0}, line {p.Offset:+0.0;-0.0}, shift {c.Driver.Extra:+0.0;-0.0}{(c.Driver.PassOf >= 0 ? ", passing" : "")}{(c.Driver.Blocking ? ", blocking" : "")}), heading {yawErr:+0;-0}° off the road's, {c.State.SurfaceKind}, {(c.Physics ? "physics" : "kinematic")}, {c.OffroadMetres:0} m in all"));
                    oppOffNext[i] = Time.unscaledTime + 2f;
                    oppOffLogged[i] = c.OffroadMetres;
                }
            }
            if (flow.Phase != Phase.Loading)
            {
                double now = Time.realtimeSinceStartupAsDouble;
                race.Collide(oppContacts, now);   // AI against AI
                OpponentPlayerContact(now);
            }
            FrameProbe.Stop(".opp.sim", t0);
            long tv = FrameProbe.Start();
            for (int i = 0; i < cars.Length; i++)
            {
                var c = cars[i];
                bool show = !c.Out && math.distance(c.State.Pos.xz, me.Pos.xz) < OpponentDraw;   // past the line it leaves the road (P1 slice 3 parks it)
                if (oppViews[i].activeSelf != show) oppViews[i].SetActive(show);
                bool shadow = show && math.distance(c.State.Pos.xz, me.Pos.xz) < ShadowMetres(nearDetail, QualityLadder.Current);
                if (show && oppShadow[i] != shadow)
                {
                    oppShadow[i] = shadow;
                    foreach (var r in oppRenderers[i]) r.shadowCastingMode = shadow ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                if (show) CarController.Pose(oppViews[i].transform, oppPivots[i], oppSpins[i], c.Spec, c.State);
                TagPoint(i, c, show && racing, me.Pos);
            }
            ShowTags();
            ShowRaceHud(myS, me.Speed, racing);
            FrameProbe.Stop(".opp.view", tv);
            FrameProbe.Stop("opp", t0);
            if (FrameProbe.Enabled) LogOpponentCost((float)((System.Diagnostics.Stopwatch.GetTimestamp() - w0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency));
        }

        readonly Rally.Net.ContactBook oppContacts = new Rally.Net.ContactBook();
        static readonly string[] OppKeys = { "opp:0", "opp:1", "opp:2", "opp:3", "opp:4", "opp:5", "opp:6" };

        /// <summary>
        /// The player against each AI car (slice 2): pushed apart by mass shares, a new contact an impact and damage for both, as with
        /// friends' cars (GameController.CarContact.cs) but both sides owned here. Learner mode: the push, no damage on either side.
        /// </summary>
        void OpponentPlayerContact(double now)
        {
            ref var s = ref car.State;
            var me = MyBox(s.Pos.xz, s.Yaw);
            bool learner = car.Learner != null;
            for (int i = 0; i < race.Cars.Length; i++)
            {
                var c = race.Cars[i];
                if (c.Out || !oppViews[i].activeSelf || math.abs(c.State.Pos.x - s.Pos.x) > 12f || math.abs(c.State.Pos.z - s.Pos.z) > 12f) continue;
                var b = OpponentContact.Box(c.State, c.Spec);
                if (!Rally.Net.CarContact.Overlap(me, b, out _, out _)) continue;
                bool fresh = oppContacts.Touch(OppKeys[i], now);
                if (!OpponentContact.Resolve(me, s.Vel, car.Spec.Mass, b, c.State.Vel, c.Spec.Mass, fresh, out var hit)) continue;
                car.PushOut(hit.PushA);
                if (hit.New) car.ApplyCarHit(hit.DvA, new float3(hit.Normal.x, 0f, hit.Normal.y), hit.Closing, hit.Mass);
                else car.ApplyCarHit(hit.DvA, float3.zero, 0f, 0f);
                c.TakeHit(hit.PushB, hit.DvB, -hit.Normal, hit.Closing, hit.Mass, hit.New && !learner);
                if (hit.New)
                    RallyLog.Info(FormattableString.Invariant($"contact: {race.Character(i).Name} at {hit.Closing * 3.6f:0} km/h closing{(learner ? " (learner: no damage)" : "")}, car {100f - car.Damage * 100f:0}%, theirs {100f - c.State.Damage.Total * 100f:0}%{(c.Dnf ? " (DNF)" : "")}"));
            }
        }

        string racePlace, raceGaps;
        float raceResultUntil;
        /// <summary>The player's time at the line with penalties (ContinueFree sets the clock back to 0 before the table is made).</summary>
        float finishedTime;
        /// <summary>The result table stays this long after the finish (s).</summary>
        const float RaceResultSeconds = 30f;

        /// <summary>
        /// The player is over the line: the cars still running are projected to the line (kinematic, "~"), the result table goes in
        /// the race box for <see cref="RaceResultSeconds"/> and in the LOG.
        /// </summary>
        bool FinishRace()
        {
            race.ProjectRest();
            int n = race.Cars.Length;
            var rows = new (string name, float time, bool projected, bool you)[n + 1];
            for (int i = 0; i < n; i++) rows[i] = (race.Character(i).Name, race.FinishTime[i], race.Projected[i], false);
            rows[n] = ("YOU", finishedTime, false, true);
            var (table, place) = RaceResultText(rows);
            raceResult = RacePlace(race.FinishTime, finishedTime);   // the time card
            Hud?.ShowRace(FormattableString.Invariant($"P{place}/{n + 1} FINISH"), table, true);
            raceResultUntil = Time.unscaledTime + RaceResultSeconds;
            RallyLog.Info("race: result " + table.Replace("\n", " · "));
            return true;
        }

        /// <summary>The time card was closed (or restarted from): the race's box goes at once, not after <see cref="RaceResultSeconds"/>.</summary>
        void HideRaceResult()
        {
            if (raceResultUntil <= 0f) return;
            raceResultUntil = 0f;
            Hud?.ShowRace(null, null);
        }

        /// <summary>
        /// The result table: by time, DNF last, one line each ("1 OLA 4:12.30", "2 YOU 4:15.00", "3 KARI ~4:20.10", "4 NILS DNF"),
        /// and the player's place. Pure, for tests.
        /// </summary>
        public static (string table, int place) RaceResultText((string name, float time, bool projected, bool you)[] rows)
        {
            var order = new List<int>(rows.Length);
            for (int i = 0; i < rows.Length; i++) order.Add(i);
            order.Sort((a, b) =>
            {
                float ta = rows[a].time, tb = rows[b].time;
                if (float.IsNaN(ta) != float.IsNaN(tb)) return float.IsNaN(ta) ? 1 : -1;
                int c = float.IsNaN(ta) ? 0 : ta.CompareTo(tb);
                return c != 0 ? c : rows[a].you.CompareTo(rows[b].you);   // a tie goes to the AI car (it was there first)
            });
            var lines = new List<string>(rows.Length);
            int place = rows.Length;
            for (int k = 0; k < order.Count; k++)
            {
                var r = rows[order[k]];
                if (r.you) place = k + 1;
                string t = float.IsNaN(r.time) ? "DNF" : (r.projected ? "~" : "") + Rally.UI.HudController.Clock(r.time);
                lines.Add(FormattableString.Invariant($"{k + 1} {r.name} {t}"));
            }
            return (string.Join("\n", lines), place);
        }

        /// <summary>The place chip and gaps (slice 3): "P3/5", then the car ahead and behind with seconds; hidden outside the race.</summary>
        void ShowRaceHud(float myS, float mySpeed, bool racing)
        {
            if (Hud == null) return;
            if (!racing) { Hud.ShowRace(null, null); return; }
            var (place, ahead, ga, behind, gb) = race.Around(myS, mySpeed);
            int field = 1;
            foreach (var c in race.Cars) if (!c.Retired) field++;
            racePlace = RacePlaceText(place, field) + (float.IsPositiveInfinity(race.FinishAt) ? "" : RaceLeftText(race.FinishAt - myS));
            raceGaps = RaceGapsText(ahead >= 0 ? race.Character(ahead).Name : null, ga, behind >= 0 ? race.Character(behind).Name : null, gb);
            Hud.ShowRace(racePlace, raceGaps);
        }

        /// <summary>The endless stage's race: "  6.2 KM" to its finish. Pure, for tests.</summary>
        public static string RaceLeftText(float metres) => FormattableString.Invariant($"  {math.max(0f, metres) / 1000f:0.0} KM");

        /// <summary>"P3/5". Pure, for tests.</summary>
        public static string RacePlaceText(int place, int field) => FormattableString.Invariant($"P{place}/{field}");

        /// <summary>"NILS +1.8 s" for the car ahead, then a line "KARI -0.6 s" for the car behind (either may be missing). Pure, for tests.</summary>
        public static string RaceGapsText(string ahead, float gapAhead, string behind, float gapBehind)
        {
            string a = ahead != null ? FormattableString.Invariant($"{ahead} +{gapAhead:0.0} s") : null;
            string b = behind != null ? FormattableString.Invariant($"{behind} -{gapBehind:0.0} s") : null;
            return a != null && b != null ? a + "\n" + b : a ?? b ?? "";
        }

        /// <summary>Name tags within this distance (m), plan §2.4.</summary>
        const float TagMetres = 150f;

        float3[] tagAt = new float3[MaxOpponents];   // viewport x, y and distance (m); z < 0: no tag

        /// <summary>Where car i's name tag goes: 2 m above it, if it is within <see cref="TagMetres"/> m and the camera sees it.</summary>
        void TagPoint(int i, OpponentCar c, bool show, float3 me)
        {
            tagAt[i] = new float3(0f, 0f, -1f);
            if (!show || MainCamera == null) return;
            float d = math.distance(c.State.Pos, me);
            if (d >= TagMetres) return;
            var v = MainCamera.WorldToViewportPoint((Vector3)(c.State.VisualPos + new float3(0f, 2f, 0f)));
            if (v.z > 0f) tagAt[i] = new float3(v.x, v.y, d);
        }

        void ShowTags()
        {
            if (Hud == null) return;
            int n = race.Cars.Length;
            HideOverlappingTags(tagAt.AsSpan(0, n), 80f / math.max(1, Screen.width), 20f / math.max(1, Screen.height));
            for (int i = 0; i < n; i++)
                if (tagAt[i].z < 0f) Hud.ShowTag(i, null, 0f, 0f);
                else Hud.ShowTag(i, race.Character(i).Name, tagAt[i].x, tagAt[i].y);
        }

        /// <summary>
        /// Tags (viewport x, y, distance; distance &lt; 0 = none) that would lie on a nearer car's tag (within <paramref name="w"/> ×
        /// <paramref name="h"/> of the viewport) are dropped, so bunched cars show the nearest name only. Pure, for tests.
        /// </summary>
        public static void HideOverlappingTags(Span<float3> tags, float w, float h)
        {
            for (int i = 0; i < tags.Length; i++)
            {
                if (tags[i].z < 0f) continue;
                for (int j = 0; j < tags.Length; j++)
                {
                    if (j == i || tags[j].z < 0f || tags[j].z > tags[i].z || (tags[j].z == tags[i].z && j > i)) continue;
                    if (math.abs(tags[j].x - tags[i].x) < w && math.abs(tags[j].y - tags[i].y) < h) { tags[i].z = -1f; break; }
                }
            }
        }

        /// <summary>In the camera's view within the draw distance (a margin of 10 % round the frame).</summary>
        bool Seen(float3 pos)
        {
            if (MainCamera == null) return false;
            var v = MainCamera.WorldToViewportPoint((Vector3)pos);
            return v.z > 0f && v.z < OpponentDraw && v.x > -0.1f && v.x < 1.1f && v.y > -0.1f && v.y < 1.1f;
        }

        /// <summary>Which cars run physics this frame: those that want it (near, loaded; never handed over in view), nearest first, up to the tier's slots.</summary>
        void ChoosePhysics(float2 me)
        {
            var cars = race.Cars;
            int slots = PhysicsSlots;
            Span<float> dist = stackalloc float[cars.Length];
            for (int i = 0; i < cars.Length; i++)
            {
                var c = cars[i];
                float d = math.distance(c.State.Pos.xz, me);
                bool seen = Seen(c.State.Pos);
                dist[i] = OpponentCar.WantPhysics(c.Physics, d, world.IsLoaded(c.State.Pos.xz), seen) ? d : float.PositiveInfinity;
            }
            for (int i = 0; i < cars.Length; i++)
            {
                int closer = 0;
                for (int j = 0; j < cars.Length; j++) if (dist[j] < dist[i] || (dist[j] == dist[i] && j < i)) closer++;
                oppPhysics[i] = !float.IsPositiveInfinity(dist[i]) && closer < slots;
            }
        }

        /// <summary>?probe: the AI cars' cost per frame (sim + view), average and p95 over the last 10 s, with the models and counters.</summary>
        void LogOpponentCost(float ms)
        {
            oppMs.Add(ms);
            if (Time.unscaledTime < oppNextLog) return;
            oppNextLog = Time.unscaledTime + 10f;
            if (oppMs.Count == 0) return;
            oppMs.Sort();
            double sum = 0; foreach (var m in oppMs) sum += m;
            float p95 = oppMs[Math.Min(oppMs.Count - 1, (int)Math.Ceiling(0.95 * oppMs.Count) - 1)];
            int phys = 0; float off = 0f, stuck = 0f; int hand = 0;
            foreach (var c in race.Cars) { if (c.Physics) phys++; off += c.OffroadMetres; stuck += c.StuckSeconds; hand += c.Handovers; }
            RallyLog.Info(FormattableString.Invariant(
                $"opp: avg {sum / oppMs.Count:0.000} ms p95 {p95:0.000} ms max {oppMs[oppMs.Count - 1]:0.00} ms over {oppMs.Count} frames, {race.Cars.Length} cars, {phys} physics, ")
                + FormattableString.Invariant($"leader {race.Cars[0].S:0} m, off-road {off:0} m, stuck {stuck:0} s, handovers {hand}"));
            foreach (var c in race.Cars)
            {
                var p = c.Path.At(c.S);
                RallyLog.Info(FormattableString.Invariant($"opp: at {c.S:0} m {c.Speed * 3.6f:0} km/h y {c.State.Pos.y:0.0} road {p.RoadY:0.0} (profile {p.Speed * 3.6f:0}, cap {c.Driver.SpeedCap * 3.6f:0}), {RaceCar.Of(c).Lat:+0.0;-0.0} m right (half {p.Half:0.0}, line {p.Offset:+0.0;-0.0}), throttle {c.LastInput.Throttle:0.00} brake {c.LastInput.Brake:0.00} steer {c.LastInput.Steer:+0.00;-0.00} slip {c.State.WheelSlip:0.0}, gear {c.State.Gear}, houses {c.HouseSeconds:0.0} s, {(c.State.OnRoad ? "on" : "off")} road (drawn {world.SurfaceAt(c.State.Pos.xz)}, {DrawnRoad(c)}), car {100f - c.State.Damage.Total * 100f:0}%"));
            }
            oppMs.Clear();
        }

        /// <summary>Where an AI car is against the drawn road (?probe): its place, the nearest road and the stage line's distance from it.</summary>
        string DrawnRoad(OpponentCar c)
        {
            var u = FloatingOrigin.ToUtm(c.State.Pos.xz);
            var ll = Proj.ToLatLon(u);
            string car = roads != null && roads.Nearest(u, 30, out var h) ? FormattableString.Invariant($"{h.Id} {h.Distance:0.0} m off its centre, half {h.Half:0.0}") : "no road within 30 m";
            string line = roads != null && roads.Nearest(FloatingOrigin.ToUtm(c.Path.At(c.S).Centre), 30, out var g) ? FormattableString.Invariant($"{g.Distance:0.0}") : "-";
            return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}, {car}, stage line {line} m off the road");
        }

        void CreateOpponents(int n, Skill skill)
        {
            var kinds = ChooserKinds();
            race = new OpponentRace(stage, RaceSeed(stage), n, skill);
            n = race.Cars.Length;
            oppWatch = new RedLightWatch[n];
            for (int i = 0; i < n; i++) oppWatch[i] = new RedLightWatch();
            oppViews = new GameObject[n]; oppPivots = new Transform[n][]; oppSpins = new Transform[n][]; oppPhysics = new bool[n]; oppShadow = new bool[n]; oppRenderers = new Renderer[n][]; oppOffLogged = new float[n]; oppOffNext = new float[n]; oppLamps = new CarLamps[n];
            var names = new List<string>(n);
            for (int i = 0; i < n; i++)
            {
                var who = race.Character(i);
                int pick = Array.IndexOf(kinds, who.Car);
                if (pick < 0 || PrefabOf(pick) == null)   // not in this garage or not loaded: another car, at worst the player's
                    for (int k = 1; k <= kinds.Length; k++) if (PrefabOf(pick = (Math.Max(0, carIndex) + i + k) % kinds.Length) != null) break;
                var c = race.Cars[i];
                if (kinds[pick] != who.Car)
                {
                    // Drive what is drawn.
                    race.Cars[i] = c = new OpponentCar(kinds[pick], stage, (ulong)(i + 1) * 0x9E37ul);
                    c.Path.Skill = Roster.GripUse(skill, who.Pace); c.Path.Attack = Roster.AttackOf(skill);
                    c.Path.Margin = who.Aggression > 0.5f ? 0.3f : 0.5f;
                }
                // The corridor from the drawn road where the graph knows it (NVDB width), the surface from the drawn road; the stage's
                // own (2.25 m half, gravel: the safe side) where they are not loaded yet.
                c.Path.HalfAt = xz => roads != null && roads.NearestCarRoad(FloatingOrigin.ToUtm(xz), 4, Rally.World.RoadLayer.Any, out var hit) ? hit.Half : 0f;
                c.Path.SurfaceAt = world.SurfaceAt;
                c.Path.LevelAt = RoadLevel;
                c.Path.Narrow = NarrowByWorks;   // GameController.Roadworks.cs: round a closed lane
                oppViews[i] = OpponentView(PrefabOf(pick), new Color(who.Paint.x, who.Paint.y, who.Paint.z), i + 1, out oppPivots[i], out oppSpins[i]);
                oppRenderers[i] = Array.FindAll(oppViews[i].GetComponentsInChildren<Renderer>(true), r => r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off);
                oppShadow[i] = true;
                oppLamps[i] = CarLamps.Fit(oppViews[i], kinds[pick], "the opponents' cars");   // GameController.CarLamps.cs
                names.Add($"{i + 1} {who.Name} ({Garage.Info(kinds[pick]).Id})");
            }
            oppPlacedResets = -1;
            FloatingOrigin.Rebased += OnOpponentRebased;
            RallyLog.Info($"opp: race of {n} AI cars, skill {skill}, physics slots {PhysicsSlots}: {string.Join(", ", names)}");
        }

        /// <summary><see cref="PathBuffer.LevelAt"/> from the road graph.</summary>
        float RoadLevel(float2 centre, float2 tangent, float near)
        {
            if (roads == null) return float.NaN;
            var u = FloatingOrigin.ToUtm(centre);
            float best = float.NaN; double least = double.MaxValue;
            for (int k = 0; k < 3; k++)
                if (roads.Nearest(u, 12, k == 0 ? Rally.World.RoadLayer.Ground : k == 1 ? Rally.World.RoadLayer.Deck : Rally.World.RoadLayer.Tunnel, out var h)) TakeLevel(h, tangent, near, ref best, ref least);
            // Decks or tubes over each other: the nearest in plan may be the other one.
            if (!float.IsNaN(near) && least > RoadConstants.PassOver)
                for (int k = 0; k < 2; k++) if (roads.NearestAtLevel(u, 12, k == 0 ? Rally.World.RoadLayer.Deck : Rally.World.RoadLayer.Tunnel, near, out var own)) TakeLevel(own, tangent, near, ref best, ref least);
            return best;
        }

        /// <summary>A road at a point counts when the point is on it and the line runs along it (a road crossing over or under does not); of several the one nearest the height before, or nearest in plan.</summary>
        public static void TakeLevel(in Rally.World.RoadHit h, float2 tangent, float near, ref float best, ref double least)
        {
            if (h.Distance > h.Half + 1.0 || math.abs(math.dot((float2)h.Tangent, tangent)) < 0.8f) return;
            double d = float.IsNaN(near) ? h.Distance : math.abs(h.RoadY - near);
            if (d < least) { least = d; best = h.RoadY; }
        }

        void OnOpponentRebased(double2 delta)
        {
            if (race == null) return;
            foreach (var c in race.Cars) c.Shift((float2)delta);
            playerPath?.Shift((float2)delta);
        }

        void DisposeOpponents(bool keepTable = false)
        {
            oppPlacedResets = -1;   // the next stage reads the link again
            if (race == null && oppViews == null) return;
            FloatingOrigin.Rebased -= OnOpponentRebased;
            if (oppViews != null)
                foreach (var v in oppViews)
                {
                    if (v == null) continue;
                    foreach (var r in v.GetComponentsInChildren<MeshRenderer>(true))   // the start numbers' own mesh and materials
                        if (r.name.StartsWith("number ", StringComparison.Ordinal)) { foreach (var m in r.sharedMaterials) Destroy(m); Destroy(r.GetComponent<MeshFilter>().sharedMesh); }
                    Destroy(v);
                }
            if (race != null && Hud != null) for (int i = 0; i < race.Cars.Length; i++) Hud.ShowTag(i, null, 0f, 0f);
            raceRoad = null; raceRoadOf = null; playerPath = null; playerS = 0f;
            race = null; oppViews = null; oppLamps = null; oppMs.Clear();
            if (!keepTable) Hud?.ShowRace(null, null);
        }

        /// <summary>
        /// A garage prefab as a drawn-only car: instantiated under an inactive holder so nothing wakes before it is stripped of its
        /// audio, effects, exhaust, mud, damage visuals and CarController (their Awake would build sounds, particles and a damage mask),
        /// its colliders off; the body painted (a property block on the untextured paint materials, or on all of the body's when every
        /// one is textured) and a start number on both doors and the roof. The wheel transforms come back for the pose.
        /// </summary>
        static GameObject OpponentView(GameObject prefab, Color paint, int number, out Transform[] pivots, out Transform[] spins)
        {
            var holder = new GameObject("opponent holder");
            holder.SetActive(false);
            var go = Instantiate(prefab, holder.transform);
            go.name = $"opponent {number}";
            Renderer body = go.TryGetComponent<CarDamageVisual>(out var dv) ? dv.Body : null;
            foreach (var c in go.GetComponentsInChildren<CarAudio>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarEffects>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarExhaust>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarMud>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<CarDamageVisual>(true)) DestroyImmediate(c);
            foreach (var c in go.GetComponentsInChildren<AudioSource>(true)) DestroyImmediate(c);
            foreach (var ps in go.GetComponentsInChildren<ParticleSystem>(true)) { var em = ps.emission; em.enabled = false; }
            foreach (var col in go.GetComponentsInChildren<Collider>(true)) col.enabled = false;
            var ctl = go.GetComponent<CarController>();
            pivots = ctl.WheelPivots; spins = ctl.WheelSpins;
            DestroyImmediate(ctl);   // draws only: no Update, no rebase hook (the opponent shifts its own state)
            if (body != null)
            {
                Paint(body, paint);
                StartNumbers(go.transform, body, number);
            }
            go.transform.SetParent(null, false);
            Destroy(holder);
            go.SetActive(true);
            return go;
        }

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), BaseMapId = Shader.PropertyToID("_BaseMap");

        static void Paint(Renderer body, Color paint)
        {
            var mats = body.sharedMaterials;
            bool anyPlain = false;
            foreach (var m in mats) anyPlain |= m != null && m.HasProperty(BaseColorId) && (!m.HasProperty(BaseMapId) || m.GetTexture(BaseMapId) == null);
            var mpb = new MaterialPropertyBlock();
            for (int i = 0; i < mats.Length; i++)
            {
                var m = mats[i];
                if (m == null || !m.HasProperty(BaseColorId) || m.name.ToLowerInvariant().Contains("glass")) continue;
                if (anyPlain && m.HasProperty(BaseMapId) && m.GetTexture(BaseMapId) != null) continue;
                mpb.Clear();
                mpb.SetColor(BaseColorId, paint);
                body.SetPropertyBlock(mpb, i);
            }
        }

        /// <summary>
        /// The start number: a white disc with black seven-segment digits, on each door (facing out, at the body's side where the doors
        /// are) and on the roof (facing up), placed on the body mesh's own surface (its outermost vertices there), 1 cm proud of it.
        /// </summary>
        static void StartNumbers(Transform car, Renderer body, int number)
        {
            if (!body.TryGetComponent<MeshFilter>(out var mf) || mf.sharedMesh == null || !mf.sharedMesh.isReadable) return;
            var verts = mf.sharedMesh.vertices;   // car space: the body mesh is baked in the root's frame (CarGarageBuilder.BakeBody)
            var b = mf.sharedMesh.bounds;
            float midZ = b.center.z, low = b.min.y + b.size.y * 0.35f, high = b.min.y + b.size.y * 0.6f;
            float sideR = float.MinValue, sideL = float.MaxValue, roof = float.MinValue;
            foreach (var v in verts)
            {
                if (math.abs(v.z - midZ) < 0.3f && v.y > low && v.y < high) { sideR = math.max(sideR, v.x); sideL = math.min(sideL, v.x); }
                if (math.abs(v.z - midZ) < 0.4f && math.abs(v.x) < 0.3f) roof = math.max(roof, v.y);
            }
            var src = body.sharedMaterials.Length > 0 ? body.sharedMaterials[0] : null;
            if (src == null) return;
            var white = new Material(src) { name = "start number white" };
            var black = new Material(src) { name = "start number black" };
            foreach (var m in new[] { white, black }) if (m.HasProperty(BaseMapId)) m.SetTexture(BaseMapId, null);
            white.SetColor(BaseColorId, new Color(0.95f, 0.95f, 0.95f));
            black.SetColor(BaseColorId, new Color(0.03f, 0.03f, 0.03f));
            var mesh = NumberMesh(number, 0.24f);
            float y = (low + high) * 0.5f;
            void Plate(string name, Vector3 pos, Quaternion rot)
            {
                var t = new GameObject(name).transform;
                t.SetParent(car, false);
                t.localPosition = pos; t.localRotation = rot;
                t.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = t.gameObject.AddComponent<MeshRenderer>();
                r.sharedMaterials = new[] { white, black };
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            // The plate's face is its local −z (a quad seen from the front by a camera looking along +z).
            if (sideR > float.MinValue) Plate("number right", new Vector3(sideR + 0.01f, y, midZ), Quaternion.LookRotation(Vector3.left));
            if (sideL < float.MaxValue) Plate("number left", new Vector3(sideL - 0.01f, y, midZ), Quaternion.LookRotation(Vector3.right));
            if (roof > float.MinValue) Plate("number roof", new Vector3(0f, roof + 0.01f, midZ), Quaternion.LookRotation(Vector3.down, Vector3.forward));
        }

        /// <summary>A disc of <paramref name="radius"/> (sub-mesh 0) with the number in seven-segment digits (sub-mesh 1), facing −z.</summary>
        static Mesh NumberMesh(int number, float radius)
        {
            var v = new List<Vector3>(); var disc = new List<int>(); var digits = new List<int>();
            const int seg = 24;
            v.Add(Vector3.zero);
            for (int k = 0; k <= seg; k++) { float a = k * 2f * math.PI / seg; v.Add(new Vector3(math.cos(a) * radius, math.sin(a) * radius, 0f)); }
            for (int k = 1; k <= seg; k++) { disc.Add(0); disc.Add(k + 1); disc.Add(k); }   // clockwise seen from −z (Unity's front face)
            string text = math.clamp(number, 0, 99).ToString(CultureInfo.InvariantCulture);
            float h = radius * 1.1f, w = h * 0.5f, t = h * 0.14f, gap = w * 0.35f;
            float total = text.Length * w + (text.Length - 1) * gap, x0 = -total * 0.5f;
            // Segments a..g as (x, y, width, height) in a w × h box from its lower-left corner.
            var boxes = new (float x, float y, float sw, float sh)[]
            {
                (0, h - t, w, t), (w - t, h * 0.5f, t, h * 0.5f), (w - t, 0, t, h * 0.5f), (0, 0, w, t), (0, 0, t, h * 0.5f), (0, h * 0.5f, t, h * 0.5f), (0, (h - t) * 0.5f, w, t),
            };
            // Which segments light per digit (bits a..g).
            int[] lit = { 0x3F, 0x06, 0x5B, 0x4F, 0x66, 0x6D, 0x7D, 0x07, 0x7F, 0x6F };
            for (int d = 0; d < text.Length; d++)
            {
                int mask = lit[text[d] - '0'];
                float dx = x0 + d * (w + gap);
                for (int sgm = 0; sgm < 7; sgm++)
                {
                    if ((mask & (1 << sgm)) == 0) continue;
                    var bx = boxes[sgm];
                    int i0 = v.Count;
                    float ax = dx + bx.x, ay = bx.y - h * 0.5f, z = -0.002f;
                    v.Add(new Vector3(ax, ay, z)); v.Add(new Vector3(ax, ay + bx.sh, z)); v.Add(new Vector3(ax + bx.sw, ay + bx.sh, z)); v.Add(new Vector3(ax + bx.sw, ay, z));
                    digits.Add(i0); digits.Add(i0 + 1); digits.Add(i0 + 2); digits.Add(i0); digits.Add(i0 + 2); digits.Add(i0 + 3);
                }
            }
            var mesh = new Mesh { name = "start number" };
            mesh.SetVertices(v);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(disc, 0);
            mesh.SetTriangles(digits, 1);
            var n = new Vector3[v.Count];
            for (int i = 0; i < n.Length; i++) n[i] = Vector3.back;
            mesh.normals = n;
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
