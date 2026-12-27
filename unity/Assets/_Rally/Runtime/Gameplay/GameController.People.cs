using System;
using System.Collections.Generic;
using System.Globalization;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.Opponents;
using Rally.Roads;
using Rally.Traffic;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The odd cyclist and pedestrian along the smaller roads (owner 2026-12-25), on stages and in free drive: candidates planned with the road sectors ahead
    /// (GameController.FreeDrive.cs) from the road and the date (<see cref="PeopleRules"/>), brought out one by one past the drawn range when the hour, the
    /// weather, the houses about and the road's line allow it (<see cref="PeopleRoads"/>), walked and ridden by <see cref="RoadPerson"/>, drawn by
    /// <see cref="PersonView"/>. A hit costs <see cref="GameFlow.PersonHitPenaltySeconds"/>, a little speed and a dent; nothing of the animals' blood is used here.
    /// They follow SETTINGS &gt; TRAFFIC (OFF: none, LOW: half as many). A friends room meets the same people at the same places; how far each has
    /// got is each player's own. <c>&amp;people=0</c> none, <c>&amp;people=N</c> N times as many whatever the hour; <c>&amp;people=near</c> four just ahead of the start on
    /// their edge of the road, <c>&amp;people=lane</c> a cyclist and a walker near the middle of the road there, in the car's way (to try a hit).
    /// </summary>
    public sealed partial class GameController
    {
        struct PersonWaiting { public PersonPlan Plan; public FreeSector Sector; public double2 At; }
        sealed class PersonOut { public RoadPerson Person; public PersonView View; public int Slot; public float RaceS = float.NaN; }

        readonly List<PersonWaiting> peopleWaiting = new List<PersonWaiting>();
        readonly List<PersonOut> people = new List<PersonOut>();
        readonly List<PersonPlan> personPlans = new List<PersonPlan>();
        readonly List<RoadUser> roadUsers = new List<RoadUser>(48);
        readonly List<FootprintBox> peopleHouses = new List<FootprintBox>();
        double2 peopleHousesAt = double.PositiveInfinity;
        PeopleRoads peopleRoads;
        float nextPeople;
        bool peopleTestDone;
        string peopleLink;
        bool peopleLinkRead;
        Func<float2, bool> peopleAvoid;
        static readonly Func<double2, float2> PersonToWorld = p => FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));

        /// <summary>The people about now (surveys, tests).</summary>
        public IEnumerable<RoadPerson> People { get { foreach (var p in people) yield return p.Person; } }

        /// <summary>How many times the usual number: the link's &amp;people= (a number), else by TRAFFIC. Pure, for tests.</summary>
        public static float PeopleShare(string link, TrafficLevel traffic)
        {
            if (link == "near" || link == "lane") return 0f;   // only the test's own
            if (link != null && float.TryParse(link, NumberStyles.Float, CultureInfo.InvariantCulture, out float n)) return math.clamp(n, 0f, 50f);
            return traffic == TrafficLevel.Off ? 0f : traffic == TrafficLevel.Low ? 0.5f : 1f;
        }

        bool PeopleTest => peopleLink == "near" || peopleLink == "lane";

        float PeopleDensity()
        {
            if (!peopleLinkRead) { peopleLinkRead = true; peopleLink = QueryValue(OpponentQuery(), "people"); }
            if (!trafficAsked) return PeopleTest ? 1f : PeopleShare(peopleLink, TrafficWanted());
            return PeopleTest ? 1f : PeopleShare(peopleLink, trafficLevel);
        }

        /// <summary>Sectors newly planned or given up: their candidates.</summary>
        void PlanPeople(List<FreeSector> added, List<long> retired)
        {
            if (retired.Count > 0) peopleWaiting.RemoveAll(w => retired.Contains(w.Sector.Key));
            float density = PeopleDensity();
            if (PeopleTest || density <= 0f || Sky == null) return;
            var day = OsloTime.ToLocal(Sky.Utc).Date;
            foreach (var sec in added)
            {
                if (sec.Link.RoadClass < 2 || sec.Link.RoadClass > 4 || sec.Link.Access != RoadAccess.Public) continue;
                personPlans.Clear();
                PeopleRules.Plan(PeopleRules.DaySeed(sec.Seed, sec.Index, day), sec.S0, sec.S1, density, personPlans);
                foreach (var p in personPlans) peopleWaiting.Add(new PersonWaiting { Plan = p, Sector = sec, At = sec.At(p.S, out _, out _) });
            }
        }

        /// <summary>TRAFFIC changed: everybody away and the roads round the car planned again.</summary>
        public void ReplanPeople()
        {
            ClearPeople();
            if (freeSectors == null) return;
            var all = new List<FreeSector>();
            foreach (var s in freeSectors.Planned.Values) if (!s.Tunnel) all.Add(s);
            PlanPeople(all, new List<long>());
        }

        void ClearPeople()
        {
            foreach (var p in people) if (p.View != null) Destroy(p.View.gameObject);
            people.Clear(); peopleWaiting.Clear();
            peopleTestDone = false;
            trafficSim?.People.Clear();
            if (car != null) car.Guide.Avoid = null;
        }

        void UpdatePeople(float dt)
        {
            if (gpsOn || people.Count == 0 && peopleWaiting.Count == 0 && !PeopleTest) return;
            long t0 = FrameProbe.Start();
            bool phone = world.Scheduler.Budget < 1f;
            float share = QualityLadder.AnimalShare(QualityLadder.Current), draw = PeopleRules.DrawM(phone, share);
            PersonView.Lite = phone || share < 1f;
            if (PersonView.DrawM != draw || Time.frameCount % 300 == 0) PersonView.SetDrawM(draw);
            ref var s = ref car.State;
            var u = FloatingOrigin.ToUtm(s.Pos);
            var me = new double2(u.E, u.N);
            if (Time.time >= nextPeople) { nextPeople = Time.time + 0.25f; BringOut(me, draw, PeopleRules.LiveCap(phone, share)); }
            if (people.Count > 0)
            {
                ListRoadUsers(me, ref s);
                for (int i = people.Count - 1; i >= 0; i--)
                {
                    var p = people[i];
                    if (dt > 0f && p.Person.Step(dt, roadUsers)) OnPersonHit(p.Person);
                    if (math.distance(p.Person.Pos, me) < draw + 140f) continue;
                    Destroy(p.View.gameObject);
                    people.RemoveAt(i);
                }
            }
            if (trafficSim != null)
            {
                trafficSim.People.Clear();
                foreach (var p in people) if (p.Person.OnFeet) trafficSim.People.Add(new TrafficPerson { Position = p.Person.Pos, Velocity = p.Person.Velocity, HalfLength = p.Person.HalfLength });
            }
            car.Guide.Avoid = people.Count > 0 ? peopleAvoid ??= AvoidPeople : null;
            FrameProbe.Stop(".people", t0);
        }

        /// <summary>The candidates now just past the drawn range, once each: somebody comes out there, or nobody does.</summary>
        void BringOut(double2 me, float draw, int cap)
        {
            if (roads == null || freeSectors == null || Sky == null) return;
            peopleRoads ??= new PeopleRoads { Free = PersonFree, Ground = (p, y) => world.HeightAtLevel(PersonToWorld(p), y), Paths = p => world.PathsAt?.Invoke(p), Kmh = KmhFor };
            peopleRoads.Roads = roads;
            if (PeopleTest && !peopleTestDone && freeSectors.Current != null) { peopleTestDone = true; TestPeople(); }
            bool waiting = flow.Phase != Phase.Racing;
            for (int i = 0; i < peopleWaiting.Count && people.Count < cap; i++)
            {
                var w = peopleWaiting[i];
                if (!PeopleRules.ComesOut((float)math.distance(w.At, me), draw, waiting)) continue;
                peopleWaiting.RemoveAt(i--);
                var l = w.Sector.Link; float at = w.Plan.S;
                if (!w.Plan.Forward || w.Plan.Kind == PersonKind.Cyclist && l.Oneway < 0) { l = PeopleRoads.Reverse(roads, l) ?? l; if (l != w.Sector.Link) at = l.Length - at; }
                if (w.Plan.Kind == PersonKind.Cyclist && l.Oneway < 0) continue;   // that way only on a one-way street
                float rate = PeopleRules.Rate(w.Plan.Kind, roads.KindOf(l.Id), KmhFor(l, w.At), Built(w.At));
                float when = float.TryParse(peopleLink, NumberStyles.Float, CultureInfo.InvariantCulture, out _) ? 1f : PeopleRules.When(w.Plan.Kind, PeopleNow(w.At));
                if (w.Plan.Keep * PeopleRules.MaxPerKm >= rate * when) continue;
                var path = peopleRoads.Build(w.Plan.Kind, l, at);
                if (path != null && !PathInWorks(path)) ComeOut(w.Plan, path);   // GameController.Roadworks.cs: nobody walks or rides through a closed lane
            }
        }

        void ComeOut(PersonPlan plan, RoadPath path)
        {
            var now = PeopleNow(path.P[0]);
            path.Start = plan.Pair ? 1.4f : 0f;
            for (int k = 0; k < (plan.Pair ? 2 : 1) && people.Count < OpponentRace.MaxPeople; k++)
            {
                var person = new RoadPerson(plan, path, 1.4f * k, PersonFree);
                int slot = 0;
                while (people.Exists(p => p.Slot == slot)) slot++;
                var view = PersonView.Create(person, PersonLook.Of(plan.Kind, plan.Look + (uint)k * 5u, now.WinterClothes, now.Dark), world.Root, PersonToWorld, PersonGround, RallyLayers.Actors);
                people.Add(new PersonOut { Person = person, View = view, Slot = slot });
            }
            var u = FloatingOrigin.ToUtm(car.State.Pos);
            RallyLog.Info(FormattableString.Invariant($"people: a {(plan.Kind == PersonKind.Cyclist ? "cyclist" : plan.Pair ? "pair of walkers" : "walker")} comes out {math.distance(path.P[0], new double2(u.E, u.N)):0} m away, {path.Length:0} m of road to go ({people.Count} about)"));
        }

        /// <summary>
        /// The ways of both kinds every 60 m of every planned small road, both directions (-previewPeople): how many there are, and the points where somebody would
        /// stand in a house or water, off the road's ground by more than 0.4 m, or on another road's carriageway away from its junction. All but the first must be 0.
        /// </summary>
        public string SurveyPeople()
        {
            int asked = 0, ways = 0, points = 0, inHouse = 0, offGround = 0, onRoad = 0; float metres = 0f; string worst = "", roadWorst = "";
            foreach (var sec in freeSectors.Planned.Values)
                foreach (PersonKind kind in Enum.GetValues(typeof(PersonKind)))
                    for (float s = sec.S0; s < sec.S1; s += 60f)
                        for (int way = 0; way < 2; way++)
                        {
                            var l = way == 0 ? sec.Link : PeopleRoads.Reverse(roads, sec.Link);
                            if (l == null || !peopleRoads.Allowed(kind, l)) continue;
                            asked++;
                            var path = peopleRoads.Build(kind, l, way == 0 ? s : l.Length - s);
                            if (path == null) continue;
                            ways++; metres += path.Length;
                            for (int i = 0; i < path.P.Length; i++)
                            {
                                points++;
                                var xz = PersonToWorld(path.P[i]);
                                float off = world.HeightAtLevel(xz, path.Y[i]) - path.Y[i] - RoadConstants.RoadRibbonLift;
                                if (!PersonFree(path.P[i])) inHouse++;
                                if (math.abs(off) > 0.4f) { offGround++; if (worst.Length < 400) worst += FormattableString.Invariant($" [{off:0.0} m at {Proj.ToLatLon(new Utm33(path.P[i].x, path.P[i].y)).Lat:0.00000},{Proj.ToLatLon(new Utm33(path.P[i].x, path.P[i].y)).Lon:0.00000}]"); }
                                if (kind == PersonKind.Walker && roads.Nearest(new Utm33(path.P[i].x, path.P[i].y), 6, World.RoadLayer.Ground, out var h) && h.Distance < h.Half - 0.6 && math.abs(math.dot(h.Tangent, new double2(-path.Out[i].y, path.Out[i].x))) > 0.9 && math.abs(h.RoadY - path.Y[i]) < 1.5f) { onRoad++; if (roadWorst.Length < 400) roadWorst += FormattableString.Invariant($" ({Proj.ToLatLon(new Utm33(path.P[i].x, path.P[i].y)).Lat:0.00000},{Proj.ToLatLon(new Utm33(path.P[i].x, path.P[i].y)).Lon:0.00000} on {h.Id}, {h.Half - h.Distance:0.0} m in; his way from {l.Id})"); }
                            }
                        }
            return FormattableString.Invariant($"people survey: {ways} ways of {asked} asked ({metres / 1000f:0.0} km, {points} points): {inHouse} in a house or water, {offGround} off the ground, {onRoad} on a parallel carriageway{worst}{roadWorst}");
        }

        /// <summary>&amp;people=near / lane: along the road straight on from the start.</summary>
        void TestPeople()
        {
            void Put(PersonKind kind, float ahead, bool away, bool inLane, bool pair = false)
            {
                var l = freeSectors.Current; float s = FreeDriveSectors.Cumulative(l)[freeSectors.CurrentSample] + ahead;
                for (int guard = 0; guard < 40 && s > l.Length; guard++)
                {
                    RoadLink best = null; double cos = -1; int n = l.Points.Count;
                    var dir = math.normalizesafe(l.Points[n - 1] - l.Points[math.max(0, n - 4)]);
                    foreach (var o in roads.LinksFrom(l.To))
                    {
                        double c = math.dot(dir, math.normalizesafe(o.Points[math.min(3, o.Points.Count - 1)] - o.Points[0]));
                        if (!(o.Id == l.Id && o.To == l.From) && c > cos) { cos = c; best = o; }
                    }
                    if (best == null) return;
                    s -= l.Length; l = best;
                }
                if (!away) { s = l.Length - s; l = PeopleRoads.Reverse(roads, l); }
                if (l == null) return;
                var path = peopleRoads.Build(kind, l, s, anywhere: true, inLane: inLane ? 0.5f : float.NaN);
                if (path != null) ComeOut(new PersonPlan { Kind = kind, SpeedFactor = inLane ? 0.4f : 1f, Look = (uint)ahead, Pair = pair }, path);
            }
            if (peopleLink == "lane") { Put(PersonKind.Cyclist, 90f, true, true); Put(PersonKind.Walker, 260f, false, true); return; }
            Put(PersonKind.Cyclist, 60f, true, false); Put(PersonKind.Walker, 95f, false, false, true); Put(PersonKind.Cyclist, 230f, false, false);
        }

        PeopleWhen PeopleNow(double2 p)
        {
            var ll = Proj.ToLatLon(new Utm33(p.x, p.y));
            var local = OsloTime.ToLocal(Sky.Utc);
            var w = Sky.Weather;
            return new PeopleWhen
            {
                Hour = (float)local.TimeOfDay.TotalHours, Month = local.Month, SunDeg = (float)SunPosition.At(ll.Lat, ll.Lon, Sky.Utc).Apparent, PrecipMmH = w.PrecipMmH,
                Snowing = Precipitation.Kind(w) == PrecipKind.Snow, Fog = w.Fog, WindMs = w.WindMs, WinterRoad = winter != WinterRoad.Bare,
            };
        }

        /// <summary>0 open country .. 1 a town or a village: the mapped places, else the houses within 150 m.</summary>
        float Built(double2 p)
        {
            var u = new Utm33(p.x, p.y);
            var ll = Proj.ToLatLon(u);
            if (WildlifeAreas.InTown(ll.Lat, ll.Lon)) return 1f;
            int n = 0;
            var houses = world.BuildingsAt(u);
            if (houses != null) foreach (var b in houses.Boxes) if (math.distancesq(b.Centre, p) < 150.0 * 150.0) n++;
            return math.saturate(n / 10f);
        }

        int KmhFor(RoadLink l, double2 p)
        {
            if (l.Kmh > 0) return l.Kmh;
            int z = SpeedLimitHere(new Utm33(p.x, p.y), math.normalizesafe(l.Points[l.Points.Count - 1] - l.Points[0], new double2(0, 1)));
            return z > 0 ? z : RoadMarkings.DefaultKmh(roads.KindOf(l.Id));
        }

        /// <summary>No house within half a metre and no water. The houses about are kept while the questions stay in one place: a way is asked at every 5 m.</summary>
        bool PersonFree(double2 p)
        {
            var u = new Utm33(p.x, p.y);
            if (math.distancesq(p, peopleHousesAt) > 60.0 * 60.0)
            {
                peopleHousesAt = p; peopleHouses.Clear();
                var set = world.BuildingsAt(u);
                if (set != null) foreach (var b in set.Boxes) if (math.distance(b.Centre, p) < 62f + b.HalfLength + b.HalfWidth) peopleHouses.Add(b);
            }
            foreach (var b in peopleHouses)
            {
                var d = (float2)(p - b.Centre);
                float2 along = CarSim.Forward(b.Yaw);
                if (math.abs(math.dot(d, along)) < b.HalfLength + 0.5f && math.abs(d.x * along.y - d.y * along.x) < b.HalfWidth + 0.5f) return false;
            }
            return world.WaterAt(PersonToWorld(p)).Depth <= 0.05f;
        }

        /// <summary>What he stands or lies on: the road as the car has it; past the road's shoulder the terrain as it is drawn, which lies up to 0.3 m under the car's ground there.</summary>
        float PersonGround(float2 xz, float level)
        {
            float y = world.HeightAtLevel(xz, level);
            var u = FloatingOrigin.ToUtm(xz);
            return roads.Nearest(u, 16, World.RoadLayer.Any, out var h) && h.Distance <= h.Flat ? y : math.min(y, world.CarvedHeightAt(u));
        }

        /// <summary>The cars the people see: the player's, the traffic and the AI drivers near.</summary>
        void ListRoadUsers(double2 me, ref Rally.Vehicle.CarState s)
        {
            roadUsers.Clear();
            var fwd = CarSim.Forward(s.Yaw);
            roadUsers.Add(new RoadUser { Position = me + (double2)(fwd * car.Spec.BodyZ), Velocity = s.Vel, Forward = fwd, HalfLength = car.Spec.BodySize.z * 0.5f, HalfWidth = car.Spec.BodySize.x * 0.5f, Y = s.Pos.y, Player = true });
            if (trafficSim != null)
                for (int i = 0; i < TrafficSim.Capacity; i++)
                {
                    if (!trafficSim.Cars[i].Alive) continue;
                    trafficSim.Pose(i, out var p, out var t, out float y);
                    if (!NearPeople(p)) continue;
                    var type = VehicleSheet.All[trafficSim.Cars[i].Type];
                    roadUsers.Add(new RoadUser { Position = p, Velocity = t * trafficSim.Cars[i].V, Forward = t, HalfLength = type.Length * 0.5f, HalfWidth = type.Width * 0.5f, Y = y });
                }
            if (race != null)
                foreach (var c in race.Cars)
                {
                    if (c.Out) continue;
                    var cu = FloatingOrigin.ToUtm(c.State.Pos);
                    var p = new double2(cu.E, cu.N);
                    if (NearPeople(p)) roadUsers.Add(new RoadUser { Position = p, Velocity = c.State.Vel, Forward = CarSim.Forward(c.State.Yaw), HalfLength = c.Spec.BodySize.z * 0.5f, HalfWidth = c.Spec.BodySize.x * 0.5f, Y = c.State.Pos.y });
                }
        }

        bool NearPeople(double2 p)
        {
            foreach (var o in people) if (math.distancesq(o.Person.Pos, p) < 75.0 * 75.0) return true;
            return false;
        }

        /// <summary>LEARNER's look-ahead (LearnerGuide.Avoid): the ground a wheel keeps off so the car's side clears somebody.</summary>
        bool AvoidPeople(float2 xz)
        {
            var u = FloatingOrigin.ToUtm(xz);
            var p = new double2(u.E, u.N);
            foreach (var o in people)
            {
                var a = o.Person;
                if (!a.OnFeet) continue;
                var d = p - a.Pos; var f = new double2(math.sin(a.Heading), math.cos(a.Heading));
                if (math.abs(math.dot(d, f)) < a.HalfLength + 2.5 && math.abs(d.x * f.y - d.y * f.x) < 0.95) return true;   // 2.5 m: the look-ahead steps up to 5 m
            }
            return false;
        }

        /// <summary>The AI drivers of a RACE see the people on the stage line (<paramref name="path"/>: the path of the AI car nearest the player).</summary>
        void SeePeople(PathBuffer path)
        {
            race.PeopleCount = people.Count > 0 ? OpponentRace.MaxPeople : 0;
            if (people.Count == 0) return;
            for (int i = 0; i < OpponentRace.MaxPeople; i++) race.People[i] = new RaceCar { S = OpponentRace.Gone };
            foreach (var o in people)
            {
                if (!o.Person.OnFeet) continue;
                var xz = PersonToWorld(o.Person.Pos);
                if (float.IsNaN(o.RaceS)) o.RaceS = route.Nearest(xz, 120f).S;
                var v = o.Person.Velocity;
                var c = RaceCar.On(path, xz, o.RaceS, 0f, 2f * o.Person.HalfLength, 2f * RoadPerson.HalfWidth);
                var at = path.At(c.S);
                o.RaceS = c.S;
                c.Speed = math.dot((float2)v, at.Tangent);
                if (math.abs(c.Lat) > at.Half + 1f || math.distance(at.Centre, xz) > at.Half + 2f) { o.RaceS = float.NaN; continue; }   // on another road
                race.People[o.Slot] = c;
            }
        }

        /// <summary>A hit: the clock, a little speed and a dent by the weight, the thud and the line. No blood: he rolls onto the verge and gets up (RoadPerson).</summary>
        void OnPersonHit(RoadPerson p)
        {
            bool cyclist = p.Kind == PersonKind.Cyclist;
            flow.OnPersonHit();
            car.HitPerson(p.StruckAt, RoadPerson.MassOf(p.Kind));
            if (audio != null) audio.Impact(p.StruckAt, false);
            Hud?.FlashRed();
            Say(PersonHitText(cyclist, flow.FreeDrive || learner), 4f);
            RallyLog.Info(FormattableString.Invariant($"people: hit a {(cyclist ? "cyclist" : "walker")} at {p.StruckAt * 3.6f:0} km/h, the car down to {car.State.SpeedKmh:0} km/h, {flow.PeopleHit} hit, penalty {flow.PenaltyTime:0} s"));
        }

        /// <summary>"HIT A CYCLIST  +60 s"; without the seconds where none are added. Pure, for tests.</summary>
        public static string PersonHitText(bool cyclist, bool noTime) => $"HIT A {(cyclist ? "CYCLIST" : "PEDESTRIAN")}" + (noTime ? "" : FormattableString.Invariant($"  +{GameFlow.PersonHitPenaltySeconds:0} s"));
    }
}
