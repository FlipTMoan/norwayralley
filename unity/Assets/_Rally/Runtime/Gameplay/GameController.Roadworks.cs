using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Net;
using Rally.Roads;
using Rally.Track;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Roadworks (owner 2026-12-25: "odd roadworks crews blocking one lane. Setting up temporary traffic lights"): one site here and there on two-lane
    /// roads (<see cref="RoadworksRules"/>, <see cref="RoadworksPlanner"/>), planned once per map tile when its roads and traffic lights are in and
    /// standing for the whole visit. This file plans, puts up and takes down, and tells the rest of the game about them: the lights go in with the
    /// real signals (red-light rule, traffic, race cars), the signs with the real signs, and learner mode, the road arrow, the race line, the pace
    /// notes, the speed limit and TO ROAD ask here for the way round the closed lane. Links: <c>&amp;works=0</c> none, <c>&amp;works=400</c> a site 400 m
    /// ahead of the start in our own lane (−400: in the oncoming one). They stand with TRAFFIC OFF too: they are road, not traffic.
    /// </summary>
    public sealed partial class GameController
    {
        sealed class Works
        {
            public RoadworksSite Site;
            public TileKey Tile;
            public RoadworksView View;
            public readonly List<TileKey> SignKeys = new List<TileKey>(), LightKeys = new List<TileKey>();
            public float StageS; public bool StageWith;
            public StageRoute StageOf;
            public bool[] Gone;
            public readonly List<Worker> Crew = new List<Worker>(4);
        }
        sealed class Worker { public RoadPerson Person; public PersonView View; public Transform Tool; }
        /// <summary>A site is taken up only when its place is this far from the car (a site never appears round a car, or right before it).</summary>
        const double WorksPutUpClear = 250;

        RoadworksPlanner worksPlanner;
        readonly Dictionary<TileKey, RoadworksSite> worksPlanned = new Dictionary<TileKey, RoadworksSite>();
        readonly List<TileKey> worksToPlan = new List<TileKey>();
        readonly Dictionary<TileKey, float> worksReadyAt = new Dictionary<TileKey, float>();
        readonly List<Works> works = new List<Works>();
        readonly List<WorksCar> worksCars = new List<WorksCar>(8);
        readonly List<TrafficPlant> worksPlants = new List<TrafficPlant>();
        IEnumerator worksPlanning; TileKey worksPlanningKey;
        int worksWeek; float worksShare; bool worksDated, worksRoomDate, worksRead, worksOn; float worksWaited;
        /// <summary>The crew's hours now, looked at once a second.</summary>
        bool worksCrew; float worksCrewAt;
        /// <summary>The test link's metres ahead (NaN: none asked, or it stands), and when to look again.</summary>
        float worksAsked = float.NaN, worksAskAt, worksAskUntil;

        /// <summary>The sites that stand now (surveys, pictures, tests).</summary>
        public IEnumerable<RoadworksSite> RoadworksSites { get { foreach (var w in works) yield return w.Site; } }

        /// <summary>The link's <c>&amp;works=</c>: (sites on, metres ahead of a test site or NaN); null without it. Pure, for tests.</summary>
        public static (bool on, float ahead)? WorksFromQuery(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("works=", StringComparison.Ordinal)) continue;
                var v = part.Substring(6);
                if (v == "0" || v == "off") return (false, float.NaN);
                if (v == "on" || v == "1") return (true, float.NaN);
                if (float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float m) && math.abs(m) >= 50f) return (true, math.sign(m) * math.min(math.abs(m), 5000f));
            }
            return null;
        }

        void ReadWorksLink()
        {
            worksRead = true;
            string query = BrowserDom.UrlParams();
            bool byDefault = true;
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;
            byDefault = !Application.isBatchMode;   // surveys, pictures and tests of the world: only when asked for, as traffic
#endif
            var q = WorksFromQuery(query);
            worksOn = q?.on ?? byDefault;
            worksAsked = q?.ahead ?? float.NaN;
            if (q != null) RallyLog.Info(FormattableString.Invariant($"roadworks: {(!worksOn ? "off" : float.IsNaN(worksAsked) ? "on" : $"a test site {worksAsked:0} m ahead of the start")} (&works=)"));
        }

        /// <summary>A coarse tile's roads and traffic lights are in (placed again when a neighbour comes): plan it once, put its site up again after it was away.</summary>
        void WorksTileReady(TileKey key)
        {
            if (gpsOn) return;   // GameController.Gps.cs: none in a real car's way
            if (!worksRead) ReadWorksLink();
            if (!worksOn || worksToPlan.Contains(key)) return;
            worksToPlan.Add(key);
            if (!worksReadyAt.ContainsKey(key)) worksReadyAt[key] = Time.unscaledTime;
        }

        void WorksTileGone(TileKey key)
        {
            worksToPlan.Remove(key);
            for (int i = works.Count - 1; i >= 0; i--) if (works[i].Tile.Equals(key)) TakeDown(i);
        }

        /// <summary>The week and season sites are planned by: the scene's date at the first tile; in a friend's room the host's.</summary>
        bool WorksDate()
        {
            if (Sky == null) return false;
            bool guest = InRoom && !session.IsHost;
            if (worksDated && !(SkyFromHost && !worksRoomDate)) return true;
            if (guest && roomSky == null && (worksWaited += Time.unscaledDeltaTime) < 15f) return false;   // the host's date is on its way (an older host sends none)
            var day = OsloTime.ToLocal(Sky.Utc);
            int week = RoadworksRules.Week(day);
            if (worksDated && week != worksWeek) ForgetWorks();   // joined with sites of our own date: the room's instead
            worksDated = true; worksRoomDate = SkyFromHost;
            worksWeek = week; worksShare = RoadworksRules.Share(RoadworksRules.MondayOf(week));
            return true;
        }

        void ForgetWorks()
        {
            for (int i = works.Count - 1; i >= 0; i--) TakeDown(i);
            worksPlanned.Clear(); worksPlanning = null;
            foreach (var kv in overlays) if (kv.Value.SignalsDone && !worksToPlan.Contains(kv.Key)) worksToPlan.Add(kv.Key);
        }

        void PlanWorks()
        {
            if (route == null || roads == null || !WorksDate()) return;
            worksPlanner ??= new RoadworksPlanner(roads) { LightsNear = RealLightsNear, KmhAt = p => SpeedLimitAt(new Utm33(p.x, p.y)) };
            if (worksPlanning != null)
            {
                bool more = true;
                while (WorkBudget.Left && (more = worksPlanning.MoveNext())) { }
                if (more) return;
                worksPlanning = null;
                var site = worksPlanned.TryGetValue(worksPlanningKey, out var found) ? found : null;
                if (site == null)
                {
                    worksPlanned[worksPlanningKey] = null;
                    var why = new System.Text.StringBuilder(); foreach (var kv in worksPlanner.Refused) why.Append($" {kv.Key} {kv.Value}");
                    RallyLog.Info($"roadworks: {worksPlanningKey} no place for a site:{why}");
                }
                else { var ll = Proj.ToLatLon(new Utm33(site.Mid.x, site.Mid.y)); RallyLog.Info(FormattableString.Invariant($"roadworks: {worksPlanningKey} a site at {ll.Lat:0.00000},{ll.Lon:0.00000}, {site.Length:0} m, {site.Kmh} km/h, road {site.Half * 2:0.0} m wide")); }
                return;
            }
            for (int i = 0; i < worksToPlan.Count; i++)
            {
                var key = worksToPlan[i];
                if (!worksPlanned.TryGetValue(key, out var site))
                {
                    if (!float.IsNaN(worksAsked)) { worksToPlan.RemoveAt(i); worksPlanned[key] = null; return; }   // a test link: its own site only
                    if (!RoadworksRules.TileHasSite(key, worksWeek, worksShare)) { worksPlanned[key] = null; worksToPlan.RemoveAt(i--); continue; }
                    // The speed limits come with the signs: the same answer for everybody in a room, so they are waited for (a minute).
                    if (overlays.TryGetValue(key, out var od) && od.Signs == null && Time.unscaledTime - (worksReadyAt.TryGetValue(key, out float since) ? since : 0f) < 60f) continue;
                    KeepWorksOff(key);
                    worksPlanningKey = key;
                    worksPlanning = worksPlanner.PlanSteps(key, worksWeek, s => worksPlanned[key] = s);
                    return;
                }
                if (site == null || Stands(site)) { worksToPlan.RemoveAt(i--); continue; }
                if (!PutUp(site, key)) continue;   // too near the car now: later
                worksToPlan.RemoveAt(i--);
            }
        }

        bool Stands(RoadworksSite site) { foreach (var w in works) if (w.Site == site) return true; return false; }

        /// <summary>What no site of the tile may cross, and the start and finish it stays away from (the room's shared start: the same for all in it).</summary>
        void KeepWorksOff(TileKey key)
        {
            worksPlanner.KeepOff.Clear(); worksPlanner.StartsAndFinishes.Clear();
            if (overlays.TryGetValue(key, out var d) && d.Roads != null)
            {
                foreach (var r in d.Roads.Rails) worksPlanner.KeepOff.Add(r.Nodes);
                foreach (var r in d.Roads.Paths) worksPlanner.KeepOff.Add(r.Nodes);
            }
            // a central barrier on a two-way road's middle: no way over into the other lane
            if (medianSegments.TryGetValue(key, out var rails)) foreach (var (m0, m1) in rails) worksPlanner.KeepOff.Add(new List<Utm33> { new Utm33(m0.x, m0.y), new Utm33(m1.x, m1.y) });
            worksPlanner.StartsAndFinishes.Add(new double2(anchor.E, anchor.N));
            var line = stage ?? finishedStage?.stage;
            if (line == null) return;
            var a = line.Samples[0]; worksPlanner.StartsAndFinishes.Add(new double2(a.E, a.N));
            if (walk == null) { var b = line.Samples[line.Samples.Length - 1]; worksPlanner.StartsAndFinishes.Add(new double2(b.E, b.N)); }
        }

        bool RealLightsNear(double2 p, double r)
        {
            worksPlants.Clear();
            trafficSignals?.PlantsNear(p, r, worksPlants);
            foreach (var plant in worksPlants) if (plant.Kind == PlantKind.Cycle && plant.Use != RoadworksSite.Use) return true;
            return false;
        }

        /// <summary>The site's signs and lights into their layers; false while the car is too near.</summary>
        bool PutUp(RoadworksSite site, TileKey tile)
        {
            if (signs == null || trafficSignals == null) return false;
            var at = CarOrStart;
            if (math.distance(new double2(at.E, at.N), site.Mid) < WorksPutUpClear) return false;
            var w = new Works { Site = site, Tile = tile };
            foreach (var kv in RoadworksSigns.Posts(site, roads)) { signs.SetTile(kv.Key, kv.Value); w.SignKeys.Add(kv.Key); }
            var ka = TileKey.At(TileKind.Fine, site.LightA.Poles[0].Position); var kb = TileKey.At(TileKind.Fine, site.LightB.Poles[0].Position);
            if (ka.Equals(kb)) { trafficSignals.SetTile(ka, new List<TrafficPlant> { site.LightA, site.LightB }); w.LightKeys.Add(ka); }
            else { trafficSignals.SetTile(ka, new List<TrafficPlant> { site.LightA }); trafficSignals.SetTile(kb, new List<TrafficPlant> { site.LightB }); w.LightKeys.Add(ka); w.LightKeys.Add(kb); }
            works.Add(w);
            return true;
        }

        void TakeDown(int i)
        {
            var w = works[i];
            foreach (var k in w.SignKeys) signs?.RemoveTile(k);
            foreach (var k in w.LightKeys) trafficSignals?.RemoveTile(k);
            SendHome(w);
            w.View?.Dispose();
            works.RemoveAt(i);
        }

        /// <summary>The ground was made again under a site: what stands on it is checked (<see cref="UpdateRoadworks"/>).</summary>
        void WorksGroundChanged(Bounds25833 box)
        {
            foreach (var w in works)
                if (w.View != null && w.Site.Mid.x > box.MinE - 120 && w.Site.Mid.x < box.MaxE + 120 && w.Site.Mid.y > box.MinN - 120 && w.Site.Mid.y < box.MaxN + 120) w.View.Stale = true;
        }

        float WorksGround(double2 p, float level) => PersonGround(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)), level);

        /// <summary>The snowbank past the shoulder at a site now (RoadsideWinter's), 0 without snow.</summary>
        float WorksSnow(RoadworksSite s) => roadside != null ? RoadsideWinter.MainBank * roadside.CoverAt(s.RoadY(0f)) : 0f;

        /// <summary>Every frame, before the signs and lights: plan, put up, and draw the sites near the car.</summary>
        void UpdateRoadworks(float3 carPos, float dt)
        {
            if (!worksOn) return;
            long t0 = FrameProbe.Start();
            PlanWorks();
            AskedWorks(dt);
            if (works.Count > 0)
            {
                var c = FloatingOrigin.ToUtm(carPos); var me = new double2(c.E, c.N);
                bool nearBudget = world.Scheduler.Budget < 1f, full = QualityLadder.IsOn(QualityFeature.FullTraffic);
                var (all, small) = RoadworksView.Ranges(nearBudget, full);
                if (Time.unscaledTime >= worksCrewAt) { worksCrewAt = Time.unscaledTime + 1f; worksCrew = Sky != null && RoadworksRules.CrewAtWork(OsloTime.ToLocal(Sky.Utc)); foreach (var w in works) if (w.View != null && math.abs(w.View.Snow - WorksSnow(w.Site)) > 0.15f) w.View.Stale = w.View.Season = true; }
                bool crew = worksCrew;
                float share = QualityLadder.AnimalShare(QualityLadder.Current), people = PeopleRules.DrawM(nearBudget, share);
                WorksCars();
                foreach (var w in works)
                {
                    float d = (float)math.distance(me, w.Site.Mid);
                    if (w.View != null && (d > all + 200f || w.View.Stale && w.View.Moved())) { w.Gone = w.View.Gone; w.View.Dispose(); w.View = null; }
                    if (w.View == null && d < all && signs != null) w.View = new RoadworksView(w.Site, world.Root, TunnelMaterial(), signs.Atlas, WorksGround, !nearBudget, w.Gone, WorksSnow(w.Site));
                    if (w.View == null) continue;
                    bool shadows = QualitySettings.shadows != ShadowQuality.Disable && (nearBudget ? d < 80f : QualityLadder.IsOn(QualityFeature.LongShadows) || d < 120f);
                    w.View.Update(dt, d, all, small, shadows, crew, worksCars);
                    if (car == null) continue;
                    if (w.Crew.Count == 0) { if (crew && d < people + 80f && d > (flow.Phase == Phase.Racing ? people - 40f : 0f)) BringCrew(w, nearBudget || share < 1f, people); }
                    else if (d > people + 200f || !crew && d > people) SendHome(w);   // nobody vanishes before the driver's eyes
                    StepCrew(w, dt);
                    if (w.View.LastKnock <= 0f) continue;
                    if (audio != null) audio.Impact(math.min(3f, w.View.LastKnock * 0.15f), false);
                    RallyLog.Info(FormattableString.Invariant($"roadworks: a board or cone knocked over at {w.View.LastKnock * 3.6f:0} km/h ({w.View.Knocked} at this site)"));
                    w.View.LastKnock = 0f;
                }
            }
            FrameProbe.Stop(".works", t0);
        }

        /// <summary>
        /// The crew (GameController.People's figures, hit rule and all): two dig at the open strip, one points for the digger, one walks; on a short
        /// site or a weak machine two. They stand in the closed lane and past it, never in the free one.
        /// </summary>
        void BringCrew(Works w, bool few, float draw)
        {
            var s = w.Site;
            PersonView.Lite = few;
            PersonView.SetDrawM(draw);
            bool cold = OsloTime.ToLocal(Sky.Utc).Month is >= 11 or <= 3;
            foreach (var c in RoadworksCrew.Places(s, few ? 2 : 4))
            {
                var person = new RoadPerson(new PersonPlan { Kind = PersonKind.Walker, SpeedFactor = 0.7f, Forward = true }, RoadworksCrew.Path(s, c), 0f, PersonFree) { Work = c.Work };
                var view = PersonView.Create(person, PersonLook.Worker((uint)(s.Seed >> 8) + (uint)w.Crew.Count * 5u, cold), world.Root, PersonToWorld, PersonGround, RallyLayers.Actors);
                Transform tool = null;
                if (c.Work == PersonWork.Dig)
                {
                    tool = new GameObject("Shovel").transform;
                    tool.SetParent(view.Body, false);
                    tool.gameObject.AddComponent<MeshFilter>().sharedMesh = w.View.Shovel;
                    tool.gameObject.AddComponent<MeshRenderer>().sharedMaterial = TunnelMaterial();
                }
                w.Crew.Add(new Worker { Person = person, View = view, Tool = tool });
            }
            RallyLog.Info($"roadworks: a crew of {w.Crew.Count} at work");
        }

        readonly List<RoadUser> crewSees = new List<RoadUser>(1);

        void StepCrew(Works w, float dt)
        {
            if (w.Crew.Count == 0) return;
            crewSees.Clear();
            ref var s = ref car.State;
            crewSees.Add(new RoadUser { Position = worksCars[0].Position, Velocity = s.Vel, Forward = worksCars[0].Forward, HalfLength = worksCars[0].HalfLength, HalfWidth = worksCars[0].HalfWidth, Y = s.Pos.y, Player = true });
            foreach (var c in w.Crew)
            {
                if (dt > 0f && c.Person.Step(dt, crewSees))
                {
                    OnPersonHit(c.Person);   // GameController.People.cs: +60 s, the car's knock; he rolls onto the verge and gets up
                    Say("HIT A ROAD WORKER" + (flow.FreeDrive || learner ? "" : FormattableString.Invariant($"  +{GameFlow.PersonHitPenaltySeconds:0} s")), 4f);
                }
                if (c.Tool == null) continue;
                bool digs = c.Person.OnFeet && c.Person.Speed < 0.05f && c.View.Shown;
                if (c.Tool.gameObject.activeSelf != digs) c.Tool.gameObject.SetActive(digs);
                if (!digs) continue;
                var (grip, blade) = PersonPose.Shovel(c.Person.T);
                c.Tool.localPosition = grip;
                c.Tool.localRotation = Quaternion.LookRotation(blade - grip, Vector3.up);
            }
        }

        void SendHome(Works w)
        {
            foreach (var c in w.Crew) if (c.View != null) Destroy(c.View.gameObject);
            w.Crew.Clear();
        }

        /// <summary>A walker's or cyclist's way that would lead through a site: he is not out today.</summary>
        bool PathInWorks(RoadPath path)
        {
            foreach (var w in works)
                foreach (var p in path.P)
                    if (w.Site.Project(p, out float s, out _) && s > w.Site.LineA - 5f && s < w.Site.LineB + 5f) return true;
            return false;
        }

        /// <summary>The cars that may run into boards and cones: the player's and the race cars near it.</summary>
        void WorksCars()
        {
            worksCars.Clear();
            if (car == null) return;
            ref var s = ref car.State;
            var u = FloatingOrigin.ToUtm(s.Pos.xz);
            var f = CarSim.Forward(s.Yaw);
            worksCars.Add(new WorksCar { Position = new double2(u.E, u.N) + (double2)(f * car.Spec.BodyZ), Forward = f, Velocity = s.Vel, HalfLength = car.Spec.BodySize.z * 0.5f, HalfWidth = car.Spec.BodySize.x * 0.5f });
            if (race == null) return;
            foreach (var c in race.Cars)
            {
                if (c.Out || math.distancesq(c.State.Pos.xz, s.Pos.xz) > 200f * 200f) continue;
                u = FloatingOrigin.ToUtm(c.State.Pos.xz); f = CarSim.Forward(c.State.Yaw);
                worksCars.Add(new WorksCar { Position = new double2(u.E, u.N) + (double2)(f * c.Spec.BodyZ), Forward = f, Velocity = c.State.Vel, HalfLength = c.Spec.BodySize.z * 0.5f, HalfWidth = c.Spec.BodySize.x * 0.5f });
            }
        }

        /// <summary>The test link: once the start's roads are in, the first good place from the metres asked for on.</summary>
        void AskedWorks(float dt)
        {
            if (float.IsNaN(worksAsked) || car == null || flow.Phase == Phase.Loading || Time.unscaledTime < worksAskAt || !WorksDate()) return;
            if (worksAskUntil == 0f) worksAskUntil = Time.unscaledTime + 30f;
            worksAskAt = Time.unscaledTime + 1f;
            worksPlanner ??= new RoadworksPlanner(roads) { LightsNear = RealLightsNear, KmhAt = p => SpeedLimitAt(new Utm33(p.x, p.y)) };
            worksPlanner.KeepOff.Clear(); worksPlanner.StartsAndFinishes.Clear(); worksPlanner.Refused.Clear();
            var u = FloatingOrigin.ToUtm(car.State.Pos.xz);
            List<double2> line = null;
            if (stage != null) { line = new List<double2>(stage.Samples.Length); float s0 = route.Nearest(car.State.Pos.xz, 120f).S; foreach (var p in stage.Samples) if (p.S >= s0) line.Add(new double2(p.E, p.N)); }
            var site = worksPlanner.Ahead(new double2(u.E, u.N), (double2)CarSim.Forward(car.State.Yaw), math.abs(worksAsked), worksAsked < 0f, line);
            if (site == null && Time.unscaledTime < worksAskUntil) return;
            if (site == null)   // none on the road ahead: the nearest place in the loaded tiles
            {
                double best = double.MaxValue;
                foreach (var kv in overlays)
                {
                    if (!kv.Value.SignalsDone) continue;
                    KeepWorksOff(kv.Key); worksPlanner.StartsAndFinishes.Clear();
                    var there = worksPlanner.Plan(kv.Key, worksWeek);
                    double d = there != null ? math.distance(there.Mid, new double2(u.E, u.N)) : 0;
                    if (d > WorksPutUpClear && d < best) { best = d; site = there; }
                }
            }
            float asked = worksAsked;
            worksAsked = float.NaN;
            if (site == null || !PutUp(site, TileKey.At(TileKind.Coarse, new Utm33(site.Mid.x, site.Mid.y)))) { var why = new System.Text.StringBuilder(); foreach (var kv in worksPlanner.Refused) why.Append($" {kv.Key} {kv.Value}"); RallyLog.Info(FormattableString.Invariant($"roadworks: no place for the test site from {asked:0} m ahead nor in the tiles loaded (refused:{why})")); return; }
            worksPlanned[TileKey.At(TileKind.Coarse, new Utm33(site.Mid.x, site.Mid.y))] = site;
            string At(float s, float lat) { var p = site.At(s, lat); var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); return FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}"); }
            RallyLog.Info(FormattableString.Invariant($"roadworks: test site {math.distance(site.Mid, new double2(u.E, u.N)):0} m from the car: line A {At(site.LineA, 1.5f)}, works {At(0, 0)} to {At(site.Length, 0)}, line B {At(site.LineB, -1.5f)}, {site.Length:0} m, {site.PostedKmh} to {site.Kmh} km/h, road {site.Half * 2:0.0} m, cycle {site.Timing.Cycle:0.0} s, green {site.Timing.Green:0} s, all red {site.Timing.AllRed:0.0} s"));
        }

        void DisposeRoadworks()
        {
            for (int i = works.Count - 1; i >= 0; i--) TakeDown(i);
            worksPlanned.Clear(); worksToPlan.Clear(); worksReadyAt.Clear(); worksPlanner = null; worksPlanning = null;
            worksRead = worksDated = worksRoomDate = false; worksWaited = worksAskUntil = worksAskAt = 0f; worksAsked = float.NaN;
        }

        // ---- the way round, for the rest of the game ----

        /// <summary>Inside a closed lane (world XZ): learner mode keeps the car out.</summary>
        bool InClosedLane(float2 xz)
        {
            if (works.Count == 0) return false;
            var u = FloatingOrigin.ToUtm(xz); var p = new double2(u.E, u.N);
            foreach (var w in works) if (w.Site.Closed(p)) return true;
            return false;
        }

        /// <summary>A point of the road arrow led round a closed lane.</summary>
        float2 RoundWorks(float2 xz)
        {
            if (works.Count == 0) return xz;
            var u = FloatingOrigin.ToUtm(xz); var p = new double2(u.E, u.N); var q = p;
            foreach (var w in works) q = w.Site.Round(q);
            return xz + (float2)(q - p);
        }

        /// <summary>The race cars' road at a site: its middle moved into the free lane, its half width there and the speed past it (Opponents/PathBuffer.Narrow).</summary>
        bool NarrowByWorks(float2 centre, float2 tangent, ref float half, out float shift, out float speed)
        {
            shift = 0f; speed = float.PositiveInfinity;
            if (works.Count == 0) return false;
            var u = FloatingOrigin.ToUtm(centre); var p = new double2(u.E, u.N);
            foreach (var w in works) if (w.Site.Narrow(p, (double2)tangent, ref half, out shift, out speed)) return true;
            return false;
        }

        /// <summary>The share of the tyres' grip LEARNER brakes with for a red light at roadworks, and how hard it must now (m/s²; 0: no more than for a level crossing).</summary>
        const float WorksGrip = 0.8f;
        /// <summary>For amber it stops when that takes no more than this (m/s²): at 50 km/h from 19 m on.</summary>
        const float AmberBrake = 6f;
        float worksPull;

        /// <summary>LEARNER, nobody steering: down to the site's limit at its light, and to a stop at a red one (as <see cref="LevelCrossings.Cap"/>); infinite away from the works.</summary>
        float WorksCap()
        {
            float cap = float.PositiveInfinity; worksPull = 0f;
            if (!learner || car == null || works.Count == 0 || math.abs(car.LastInput.Steer - car.Guide.Bias) > LearnerGuide.LetGo) return cap;
            var u = FloatingOrigin.ToUtm(car.State.Pos); var at = new double2(u.E, u.N); var way = (double2)CarSim.Forward(car.State.Yaw); float v = car.State.Speed;
            foreach (var w in works)
            {
                var site = w.Site;
                if (!site.Project(at, out float s, out _)) continue;
                bool with = math.dot(way, site.Tangent(s)) >= 0;
                cap = math.min(cap, site.SpeedCap(s, with, site.Kmh / 3.6f, RoadworksSite.RaceBrake));
                var light = with ? site.LightA : site.LightB; int group = with ? 0 : 1;
                bool amber = light.Kind == PlantKind.Cycle && SignalCycle.Vehicle(light, group, SignalClock()) == SignalState.Amber;
                if (!amber && !SignalCycle.MustStop(light, group, SignalClock(), 0f)) continue;
                var (mu, brakes) = Opponents.SpeedProfile.Grip(car.Spec, car.State.SurfaceKind, car.Winter, car.Tyres);
                float most = math.max(LevelCrossings.Brake, WorksGrip * mu * CarSim.Gravity * math.min(1f, brakes));
                float red = site.RedCap(s, with, v, amber ? math.min(most, AmberBrake) : most, out float pull);
                if (red < cap) { cap = red; worksPull = pull; }
            }
            return cap;
        }

        /// <summary>The lowered limit for a driver here, 0 outside the sites.</summary>
        int WorksLimit(Utm33 p, double2 heading)
        {
            foreach (var w in works) { int kmh = w.Site.LimitAt(new double2(p.E, p.N), heading); if (kmh > 0) return kmh; }
            return 0;
        }

        /// <summary>TO ROAD never puts the car between a site's lights: before the stop line of its way instead.</summary>
        void ClearOfWorks(ref double2 pos, ref double2 dir)
        {
            foreach (var w in works) if (w.Site.PutBack(pos, dir, out var p, out var d)) { pos = p; dir = d; return; }
        }

        /// <summary>The nearest site for <c>&amp;learnerlog</c> (browser drives): the car's place in its frame, where the line past it goes there, the heading off
        /// the road's, and the light of the car's way; empty with none within its signs.</summary>
        string WorksDebug()
        {
            if (works.Count == 0 || car == null) return "";
            ref var c = ref car.State;
            var u = FloatingOrigin.ToUtm(c.Pos.xz);
            foreach (var w in works)
            {
                var site = w.Site;
                if (!site.Project(new double2(u.E, u.N), out float s, out float lat)) continue;
                var t = site.Tangent(s); var f = (double2)CarSim.Forward(c.Yaw);
                bool with = math.dot(t, f) >= 0;
                float off = math.degrees((float)math.atan2((f.x * t.y - f.y * t.x) * (with ? 1 : -1), math.abs(math.dot(t, f))));
                var plant = with ? site.LightA : site.LightB;
                return FormattableString.Invariant($" works s {s:0.0} lat {lat:0.00} line {site.Line(s, (with ? 0.5f : -0.5f) * site.Half):0.00} way {(with ? 'A' : 'B')} heading {off:0.0} toline {(with ? site.LineA - s : s - site.LineB):0.0} light {SignalCycle.Vehicle(plant, with ? 0 : 1, SignalClock())} lane {trafficSim?.InLane(site) ?? 0}");
            }
            return "";
        }

        /// <summary>The next closed lane on the stage within 400 m of <paramref name="carS"/> (or round the car): metres to its light, and whether our lane is the closed one.</summary>
        bool WorksAhead(float carS, out float metres, out bool oursClosed)
        {
            metres = 0f; oursClosed = false;
            if (stage == null) return false;
            float best = 400f; bool any = false;
            foreach (var w in works)
            {
                if (w.StageOf != stage)
                {
                    w.StageOf = stage;
                    var q = stage.Nearest(FloatingOrigin.ToWorldXZ(new Utm33(w.Site.Mid.x, w.Site.Mid.y)), 15f);
                    w.StageS = q.Hit ? q.S : float.NaN;
                    w.StageWith = q.Hit && math.dot((double2)q.Tangent, w.Site.Tangent(w.Site.Length * 0.5f)) >= 0;
                }
                if (float.IsNaN(w.StageS)) continue;
                float half = w.Site.Length * 0.5f, to = w.StageS - (w.StageWith ? half - w.Site.LineA : w.Site.LineB - half) - carS;
                if (to > best || to < -w.Site.Between) continue;
                best = to; any = true; metres = math.max(0f, to); oursClosed = w.StageWith;
            }
            return any;
        }
    }
}
