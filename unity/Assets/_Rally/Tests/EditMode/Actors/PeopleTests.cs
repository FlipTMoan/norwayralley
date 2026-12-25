using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Rally.Actors;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Tests.Edit.Actors
{
    /// <summary>
    /// The odd cyclist and pedestrian along the smaller roads (owner 2026-12-25): which roads, which side, when, the same people for the same road and day,
    /// how near they come out, what they do for a car, the hit (once, 60 s, off the road and up again), LEARNER and free drive.
    /// </summary>
    public class PeopleTests
    {
        const float Dt = 1f / 60f;
        static readonly PeopleWhen Noon = new PeopleWhen { Hour = 13f, SunDeg = 45f, Month = 7, WindMs = 3f };
        static string None(string _) => null;

        // ---- where ----

        [Test]
        public void OnlyOnSmallRoadsThatAllowThem()
        {
            foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
            {
                foreach (var road in new[] { "residential", "living_street", "unclassified", "tertiary", "service" }) Assert.IsTrue(PeopleRules.Allowed(k, road, None), $"{k} on {road}");
                foreach (var road in new[] { "motorway", "trunk", "motorway_link", "trunk_link", "primary", "primary_link", "track", "pedestrian", "busway", null })
                {
                    Assert.IsFalse(PeopleRules.Allowed(k, road, None), $"{k} on {road}");
                    Assert.AreEqual(0f, PeopleRules.Rate(k, road, 50, 1f));
                }
                Assert.IsFalse(PeopleRules.Allowed(k, "tertiary", t => t == "motorroad" ? "yes" : null), "a motor road");
                Assert.AreEqual(0f, PeopleRules.Rate(k, "secondary", 80, 1f), "a secondary road at 80");
                Assert.Greater(PeopleRules.Rate(k, "secondary", 50, 1f), 0f, "a secondary street at 50");
                Assert.AreEqual(0f, PeopleRules.Rate(k, "tertiary", 90, 1f));
                Assert.AreEqual(0f, PeopleRules.Rate(k, "service", 30, 0f), "a farm drive out in the country");
                foreach (var road in new[] { "residential", "tertiary", "unclassified", "service" })
                {
                    float town = PeopleRules.Rate(k, road, 50, 1f), country = PeopleRules.Rate(k, road, 50, 0f);
                    Assert.Greater(town, 3f * country, "more in a town"); Assert.LessOrEqual(town, PeopleRules.MaxPerKm);
                }
            }
            Assert.IsFalse(PeopleRules.Allowed(PersonKind.Cyclist, "tertiary", t => t == "bicycle" ? "no" : null));
            Assert.IsTrue(PeopleRules.Allowed(PersonKind.Walker, "tertiary", t => t == "bicycle" ? "no" : null), "no cycling is not no walking");
            Assert.IsFalse(PeopleRules.Allowed(PersonKind.Walker, "tertiary", t => t == "foot" ? "use_sidepath" : null));
        }

        [Test]
        public void ByDayInDecentWeatherAndFewCyclistsInWinter()
        {
            foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
            {
                Assert.Greater(PeopleRules.When(k, Noon), 0.95f, "a July noon");
                var night = Noon; night.Hour = 2f; night.SunDeg = -8f;
                Assert.Less(PeopleRules.When(k, night), 0.02f, "almost nobody at night");
                var rain = Noon; rain.PrecipMmH = 4f;
                Assert.Less(PeopleRules.When(k, rain), 0.1f, "heavy rain");
                var snow = Noon; snow.PrecipMmH = 1.5f; snow.Snowing = true;
                Assert.Less(PeopleRules.When(k, snow), 0.1f, "heavy snow");
                var polar = Noon; polar.SunDeg = -9f; polar.Month = 12;
                Assert.Greater(PeopleRules.When(k, polar), PeopleRules.When(k, night), "a December noon in Tromsø is dark but not night");
            }
            var winter = Noon; winter.Month = 1; winter.WinterRoad = true; winter.SunDeg = 6f;
            Assert.Less(PeopleRules.When(PersonKind.Cyclist, winter), 0.1f, "cyclists are rare in winter");
            Assert.Greater(PeopleRules.When(PersonKind.Walker, winter), 0.4f);
        }

        // ---- the same people ----

        [Test]
        public void TheSameRoadAndDayGiveTheSamePeople()
        {
            var day = new DateTime(2026, 7, 10);
            List<PersonPlan> Of(ulong road, int index, DateTime d) { var l = new List<PersonPlan>(); PeopleRules.Plan(PeopleRules.DaySeed(road, index, d), 0f, 40000f, 1f, l); return l; }
            var a = Of(77, 0, day); var b = Of(77, 0, day);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++) { Assert.AreEqual(a[i].S, b[i].S); Assert.AreEqual(a[i].Look, b[i].Look); Assert.AreEqual(a[i].Kind, b[i].Kind); Assert.AreEqual(a[i].Keep, b[i].Keep); }
            Assert.AreNotEqual(a[0].S, Of(77, 0, day.AddDays(1))[0].S, "others tomorrow");
            Assert.AreNotEqual(a[0].S, Of(77, 1, day)[0].S, "others further on");
            // Candidates at the most per km and kind; what is kept is the rate.
            foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
                Assert.AreEqual(40f * PeopleRules.MaxPerKm, a.Count(p => p.Kind == k), 15f);
            Assert.IsTrue(a.Any(p => p.Pair) && a.All(p => !p.Pair || p.Kind == PersonKind.Walker));
            Assert.AreEqual(2f * a.Count, PlanCount(2f), 0.3f * 2f * a.Count, "twice the density, twice as many");
            Assert.AreEqual(0, PlanCount(0f));
            int PlanCount(float density) { var l = new List<PersonPlan>(); PeopleRules.Plan(PeopleRules.DaySeed(77, 0, day), 0f, 40000f, density, l); return l.Count; }
        }

        // ---- how near ----

        [Test]
        public void NobodyAppearsInViewAndTheDriverCanStop()
        {
            foreach (var (phone, share) in new[] { (false, 1f), (false, 0.75f), (true, 1f), (true, 0.75f) })
            {
                float draw = PeopleRules.DrawM(phone, share);
                Assert.IsFalse(PeopleRules.ComesOut(draw, draw, false), "inside the drawn range while driving: never");
                Assert.IsTrue(PeopleRules.ComesOut(draw + 20f, draw, false));
                Assert.Greater(draw, 1.5f * PeopleRules.StopM(80), "seen long before the car has to brake");
                Assert.IsFalse(PeopleRules.ComesOut(30f, draw, true), "nor right beside the start");
                Assert.LessOrEqual(PeopleRules.LiveCap(phone, share), phone ? 3 : 6);
                Assert.GreaterOrEqual(PeopleRules.LiveCap(phone, share), 1);
            }
        }

        [Test]
        public void ABendOrACrestHidesHim()
        {
            List<double3> Arc(double r) { var l = new List<double3>(); for (int i = 0; i <= 60; i++) { double a = i * 5 / r; l.Add(new double3(r * math.cos(a), 100, r * math.sin(a))); } return l; }
            Assert.IsTrue(PeopleRules.InSight(Arc(1000), 30, PeopleRules.StopM(80), 4.5f), "a wide bend");
            Assert.IsFalse(PeopleRules.InSight(Arc(60), 30, PeopleRules.StopM(80), 4.5f), "a tight one");
            var crest = new List<double3>(); for (int i = 0; i <= 60; i++) crest.Add(new double3(0, 100 + 8 * math.exp(-math.pow((i - 38) / 6.0, 2)), i * 5));
            Assert.IsFalse(PeopleRules.InSight(crest, 30, PeopleRules.StopM(80), 4.5f), "behind a hilltop");
            Assert.IsTrue(PeopleRules.InSight(crest, 5, PeopleRules.StopM(50), 4.5f));
        }

        // ---- the way over the road graph ----

        static RoadWay Way(long id, string kind, string maxspeed, params double[] en)
        {
            var w = new RoadWay { Id = id };
            w.Tags["highway"] = kind; w.Tags["width"] = "6"; w.Tags["surface"] = "asphalt"; if (maxspeed != null) w.Tags["maxspeed"] = maxspeed;
            for (int i = 0; i + 1 < en.Length; i += 2) w.Nodes.Add(new Utm33(en[i], en[i + 1]));
            return w;
        }

        static PeopleRoads On(params RoadWay[] ways)
        {
            var d = new RoadGraphData(); d.Ways.AddRange(ways);
            var g = new RoadGraph(); g.SetTile(new TileKey(TileKind.Coarse, 0, 0), d, _ => 100f);
            return new PeopleRoads { Roads = g };
        }

        static RoadLink LinkOf(PeopleRoads r, long way, bool east = true) =>
            r.Roads.LinkNodes.SelectMany(n => r.Roads.LinksFrom(n)).First(l => l.Id == way && (l.Points[l.Points.Count - 1].x > l.Points[0].x) == east);

        [Test]
        public void CyclistsKeepRightWalkersFaceTheTraffic()
        {
            var r = On(Way(1, "tertiary", "60", 100, 500, 900, 500));
            var east = LinkOf(r, 1); float half = east.Half;
            var c = r.Build(PersonKind.Cyclist, east, 200f); var w = r.Build(PersonKind.Walker, east, 200f);
            Assert.IsNotNull(c); Assert.IsNotNull(w);
            Assert.AreEqual(300.0, c.P[0].x, 1.0); Assert.Greater(c.P[5].x, c.P[0].x, "along the link");
            Assert.Less(c.P[3].y, 500 - half + 1.0, "riding east: the south edge is his right"); Assert.Greater(c.P[3].y, 500 - half, "on the carriageway");
            Assert.Greater(w.P[3].y, 500 + half, "walking east: the north shoulder, the traffic coming at him there");
            Assert.Less(w.P[3].y, 500 + Rally.Core.RoadConstants.FlatHalf(half), "on the road's flat ground");
            var west = LinkOf(r, 1, east: false);
            Assert.Greater(r.Build(PersonKind.Cyclist, west, 200f).P[3].y, 500, "riding west: the other edge");
            // Behind the kerb on a town street.
            var town = On(Way(1, "residential", "30", 100, 500, 900, 500)); var street = LinkOf(town, 1);
            Assert.Greater(town.Build(PersonKind.Walker, street, 200f).P[3].y, 500 + street.Half + Rally.Core.RoadConstants.KerbWidth);
        }

        [Test]
        public void NeverOnTheWrongRoadNorBesideHisOwnWay()
        {
            var r = On(Way(1, "trunk", "80", 100, 500, 900, 500), Way(2, "tertiary", "60", 100, 800, 900, 800), Way(3, "tertiary", "60", 100, 1000, 500, 1000), Way(4, "primary", "80", 500, 1000, 1200, 1000));
            Assert.IsNull(r.Build(PersonKind.Cyclist, LinkOf(r, 1), 200f), "a trunk road");
            Assert.IsNotNull(r.Build(PersonKind.Cyclist, LinkOf(r, 2), 200f));
            Assert.LessOrEqual(r.Build(PersonKind.Cyclist, LinkOf(r, 3), 100f).P.Max(p => p.x), 501.0, "stops where the primary road goes on");
            var own = Way(9, "cycleway", null, 100, 809, 900, 809);
            r.Paths = _ => new List<RoadWay> { own };
            Assert.IsNull(r.Build(PersonKind.Walker, LinkOf(r, 2), 200f), "a foot and cycle way beside it");
            var crossing = Way(9, "cycleway", null, 300, 700, 300, 900);
            r.Paths = _ => new List<RoadWay> { crossing };
            Assert.IsNotNull(r.Build(PersonKind.Walker, LinkOf(r, 2), 200f), "one that only crosses it");
            r.Paths = _ => null;
            // One-way streets: with the traffic only, for a cyclist.
            var one = Way(5, "residential", "30", 100, 500, 900, 500); one.Tags["oneway"] = "yes";
            var o = On(one);
            Assert.IsNotNull(o.Build(PersonKind.Cyclist, LinkOf(o, 5), 200f)); Assert.IsNull(o.Build(PersonKind.Cyclist, LinkOf(o, 5, false), 200f));
            // A tunnel, and a house on the shoulder.
            var tube = Way(6, "tertiary", "60", 100, 500, 900, 500); tube.Tags["tunnel"] = "yes";
            var t = On(tube); Assert.IsNull(t.Build(PersonKind.Walker, LinkOf(t, 6), 200f));
            var h = On(Way(7, "tertiary", "60", 100, 500, 900, 500)); var link = LinkOf(h, 7);
            h.Free = p => !(p.y > 500 + link.Half && p.x > 340 && p.x < 360);
            var way = h.Build(PersonKind.Walker, link, 200f);
            for (int i = 0; i < way.P.Length; i++) Assert.IsTrue(h.Free(way.P[i]) && h.Free(way.P[i] + way.Out[i] * way.Room[i]), "never through a house, nor stepping aside into one");
        }

        [Test]
        public void NotRoundABlindBend()
        {
            var pts = new List<double> { 100, 500, 500, 500 };
            for (int i = 1; i <= 12; i++) { double a = math.PI_DBL * i / 12; pts.Add(500 + 25 * math.sin(a)); pts.Add(525 - 25 * math.cos(a)); }
            pts.Add(100); pts.Add(550);
            var r = On(Way(1, "tertiary", "80", pts.ToArray()));
            var l = r.Roads.LinkNodes.SelectMany(n => r.Roads.LinksFrom(n)).First(k => k.Points[0].y < 510);
            Assert.IsNull(r.Build(PersonKind.Walker, l, 435f), "in a hairpin");
            Assert.IsNotNull(r.Build(PersonKind.Walker, l, 150f), "on the straight before it");
        }

        // ---- the sim ----

        /// <summary>A straight way north along x = 0, the road to the west of it (out is east).</summary>
        static RoadPath North(float length = 400f)
        {
            int n = (int)(length / 5f) + 1;
            return new RoadPath
            {
                P = Enumerable.Range(0, n).Select(i => new double2(0, i * 5)).ToArray(), Out = Enumerable.Repeat(new double2(1, 0), n).ToArray(), S = Enumerable.Range(0, n).Select(i => i * 5f).ToArray(),
                Y = new float[n], Room = Enumerable.Repeat(0.5f, n).ToArray(), Verge = Enumerable.Repeat(1.2f, n).ToArray(),
            };
        }

        static RoadPerson Somebody(PersonKind k, Func<double2, bool> free = null) => new RoadPerson(new PersonPlan { Kind = k, SpeedFactor = 1f }, North(), 0f, free);

        static RoadUser Car(double x, double y, double vy, bool player = true) =>
            new RoadUser { Position = new double2(x, y), Velocity = new double2(0, vy), Forward = new double2(0, vy < 0 ? -1 : 1), HalfLength = 2.1f, HalfWidth = 0.9f, Player = player };

        [Test]
        public void HeGoesAlongTheRoadAndStopsAtItsEnd()
        {
            var a = new RoadPerson(new PersonPlan { Kind = PersonKind.Cyclist, SpeedFactor = 1f }, North(60f));
            var none = new List<RoadUser>();
            for (float t = 0; t < 5f; t += Dt) a.Step(Dt, none);
            Assert.AreEqual(5 * RoadPerson.CycleMs, a.Pos.y, 0.5); Assert.AreEqual(0.0, a.Pos.x, 1e-3); Assert.AreEqual(0f, a.Heading, 1e-3f);
            for (float t = 0; t < 20f; t += Dt) a.Step(Dt, none);
            Assert.AreEqual(PersonState.Wait, a.State); Assert.LessOrEqual(a.Pos.y, 60.01);
        }

        [Test]
        public void AFastCarMakesHimLookRoundAndStepAside()
        {
            foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
            {
                var a = Somebody(k);
                float look = 0f, aside = 0f, wobble = 0f; bool hit = false;
                for (float t = 0; t < 6f; t += Dt)
                {
                    hit |= a.Step(Dt, new List<RoadUser> { Car(-1.8, -60 + 25 * t, 25) });   // 0.6 m clear of his elbow
                    look = math.max(look, math.abs(a.Look)); aside = math.max(aside, a.Aside); wobble = math.max(wobble, a.Wobble);
                }
                Assert.IsFalse(hit, "passed close, not hit");
                Assert.Greater(look, 1f, "looks round"); Assert.Greater(aside, 0.3f, "keeps to the edge");
                if (k == PersonKind.Cyclist) Assert.Greater(wobble, 0.5f, "wobbles");
                var calm = Somebody(k);
                for (float t = 0; t < 2.5f; t += Dt) calm.Step(Dt, new List<RoadUser> { Car(-3.5, -15 + 6 * t, 6) });
                Assert.Less(calm.Aside, 0.05f, "a slow car with room is nothing");
            }
        }

        [Test]
        public void ACarStandingInTheWayStopsHimAndACarBehindIsLetBy()
        {
            var a = Somebody(PersonKind.Walker);
            for (float t = 0; t < 20f; t += Dt) Assert.IsFalse(a.Step(Dt, new List<RoadUser> { Car(0, 15, 0) }), "walking up to a standing car is no hit");
            Assert.Less(a.Pos.y, 15 - 2.1); Assert.Less(a.Speed, 0.05f);
            var c = Somebody(PersonKind.Cyclist); float aside = 0f, slow = 99f;
            for (float t = 0; t < 10f; t += Dt) { c.Step(Dt, new List<RoadUser> { Car(-1.2, c.Pos.y - 9, c.Speed) }); aside = math.max(aside, c.Aside); slow = math.min(slow, c.Speed); }
            Assert.Greater(aside, 0.4f, "pulls onto the shoulder for the car behind him"); Assert.Less(slow, 3f);
        }

        [Test]
        public void AHitThrowsHimOffTheRoadOnceAndHeGetsUp()
        {
            foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
            {
                var a = Somebody(k); int hits = 0; var states = new HashSet<PersonState>();
                for (float t = 0; t < 12f; t += Dt)
                {
                    // Driven through him, then back over the same road again and again.
                    var car = Car(-0.4, 25 * (t % 4f) - 30, 20);
                    if (a.Step(Dt, new List<RoadUser> { car })) hits++;
                    states.Add(a.State);
                }
                Assert.AreEqual(1, hits, $"{k}: hit once, never again"); Assert.IsTrue(a.WasHit);
                Assert.Greater(a.Pos.x, 1.2, "clear of the road's flat ground"); Assert.Greater(a.BikePos.x, 1.2);
                CollectionAssert.IsSupersetOf(states, new[] { PersonState.Tumble, PersonState.Down, PersonState.Sit, PersonState.Stand });
                Assert.AreEqual(PersonState.Stand, a.State, "on his feet again"); Assert.AreEqual(0f, a.Height);
            }
            // No room past the edge (a lake, a house): still off the carriageway, never into it.
            var b = Somebody(PersonKind.Walker, p => p.x < 1.3);
            for (float t = 0; t < 4f; t += Dt) b.Step(Dt, new List<RoadUser> { Car(-0.4, -20 + 20 * t, 20) });
            Assert.IsTrue(b.WasHit); Assert.Less(b.Pos.x, 1.3); Assert.Greater(b.Pos.x, 0.5);
            // Another driver's car, or the traffic, never hits anybody.
            var o = Somebody(PersonKind.Walker);
            for (float t = 0; t < 4f; t += Dt) Assert.IsFalse(o.Step(Dt, new List<RoadUser> { Car(-0.4, -20 + 20 * t, 20, player: false) }));
        }

        /// <summary>Owner 2026-12-25, about a picture of the fall: "The pedestrian is upside down?" Down on his back and over along the ground, never on his head.</summary>
        [Test]
        public void NobodyFallsHeadOverHeels()
        {
            var last = PersonPose.Tumbling(0f);
            for (float u = 0f; u <= 1f; u += 0.01f)
            {
                var p = PersonPose.Tumbling(u);
                Assert.Greater(math.mul(p.Body, new float3(0f, 1f, 0f)).y, -0.02f, $"{u:0.00}: the head no lower than the hips");
                Assert.Greater(math.abs(math.dot(p.Body.value, last.Body.value)), 0.99f, $"{u:0.00}: no jump");
                last = p;
            }
            var end = PersonPose.Tumbling(1f); var lying = PersonPose.Sitting(0f);
            Assert.Greater(math.abs(math.dot(end.Body.value, lying.Body.value)), 0.9999f, "ends as he lies"); Assert.AreEqual(lying.Lift.y, end.Lift.y, 0.01f);
            var side = math.mul(PersonPose.Tumbling(0.42f).Body, new float3(0f, 0f, 1f));
            Assert.Greater(side.x, 0.3f, "over to the right, away from the road");
        }

        // ---- the clock ----

        [Test]
        public void SixtySecondsOnAStageNoneForALearnerOrInFreeDrive()
        {
            GameFlow Racing(bool learner = false, bool free = false) { var g = new GameFlow { Learner = learner, FreeDrive = free }; g.WorldReady(); g.StartEngine(); g.Update(3.1f); return g; }
            Assert.AreEqual(60f, GameFlow.PersonHitPenaltySeconds);
            Assert.GreaterOrEqual(GameFlow.PersonHitPenaltySeconds, 3f * ActorSpec.Moose.PenaltySeconds);
            var stage = Racing(); stage.OnPersonHit(); stage.OnPersonHit();
            Assert.AreEqual(120f, stage.PenaltyTime); Assert.AreEqual(2, stage.PeopleHit);
            var learner = Racing(learner: true); learner.OnPersonHit();
            Assert.AreEqual(0f, learner.PenaltyTime); Assert.AreEqual(1, learner.PeopleHit, "still counted");
            var free = Racing(free: true); free.OnPersonHit();
            Assert.AreEqual(0f, free.PenaltyTime); Assert.AreEqual(1, free.PeopleHit);
            stage.Restart(); Assert.AreEqual(0, stage.PeopleHit); Assert.AreEqual(0f, stage.PenaltyTime);
            Assert.AreEqual("HIT A CYCLIST  +60 s", GameController.PersonHitText(true, false));
            Assert.AreEqual("HIT A PEDESTRIAN", GameController.PersonHitText(false, true));
        }

        [Test]
        public void AHitDentsTheCarAndNothingElse()
        {
            foreach (float kmh in new[] { 30f, 80f, 160f })
            {
                var d = new Rally.Vehicle.CarDamage(); d.Apply(float3.zero, kmh / 3.6f, RoadPerson.MassOf(PersonKind.Cyclist));   // CarController.HitPerson
                Assert.Greater(d.Body, 0f); Assert.Less(d.Body, 0.4f);
                Assert.AreEqual(0f, d.Engine); Assert.AreEqual(0f, d.Radiator); Assert.AreEqual(0, d.Flats); Assert.IsFalse(d.Wrecked);
            }
        }

        [Test]
        public void TheyFollowTraffic()
        {
            Assert.AreEqual(0f, GameController.PeopleShare(null, TrafficLevel.Off)); Assert.AreEqual(0.5f, GameController.PeopleShare(null, TrafficLevel.Low)); Assert.AreEqual(1f, GameController.PeopleShare(null, TrafficLevel.Normal));
            Assert.AreEqual(0f, GameController.PeopleShare("0", TrafficLevel.Normal)); Assert.AreEqual(5f, GameController.PeopleShare("5", TrafficLevel.Off)); Assert.AreEqual(0f, GameController.PeopleShare("near", TrafficLevel.Normal));
        }

        // ---- the figures ----

        [Test]
        public void TheFeetAreOnTheGroundAndOnThePedals()
        {
            float3 Foot(in PersonPose p, int s)
            {
                float3 hip = p.OnBody(PersonMesh.Pivots[6 + s]);
                var thigh = math.mul(p.Body, quaternion.RotateX(p.Leg[s].x)); var shin = math.mul(thigh, quaternion.RotateX(p.Leg[s].y));
                return hip + math.mul(thigh, new float3(0, -PersonMesh.Thigh, 0)) + math.mul(shin, new float3(0, -PersonMesh.Shin, 0));
            }
            for (float g = 0f; g < PersonPose.Stride; g += 0.05f)
            {
                var p = PersonPose.Walking(g, RoadPerson.WalkMs, 0f);
                Assert.AreEqual(0f, math.min(Foot(p, 0).y, Foot(p, 1).y), 0.03f, "one foot down at every moment of the stride");
            }
            for (float g = 0f; g < PersonPose.Development; g += 0.2f)
            {
                var p = PersonPose.Riding(g, RoadPerson.CycleMs, 0f, 0f, 0f, false);
                for (int s = 0; s < 2; s++)
                {
                    float a = p.Crank + s * math.PI; float2 pedal = PersonMesh.Crank.yz + new float2(math.cos(a), math.sin(a)) * PersonMesh.CrankR;
                    Assert.Less(math.distance(Foot(p, s).yz, pedal), 0.07f, "the feet follow the pedals round");
                }
            }
        }

        [Test]
        public void AdultsInPlainClothesHelmetsOnMostWinterClothesInWinter()
        {
            int helmets = 0;
            for (uint v = 0; v < PersonLook.Variants; v++)
            {
                foreach (PersonKind k in Enum.GetValues(typeof(PersonKind)))
                {
                    var l = PersonLook.Of(k, v, false, false);
                    Assert.That(l.Height, Is.InRange(1.55f, 1.95f), "an adult");
                    Assert.IsTrue(PersonLook.Of(k, v, false, true).Vest, "a reflective vest in the dark");
                    var w = PersonLook.Of(k, v, true, false); Assert.IsTrue(w.Winter && (w.Hat || w.Helmet));
                    Assert.IsFalse(l.Helmet && k == PersonKind.Walker);
                    if (l.Helmet) helmets++;
                }
            }
            Assert.Greater(helmets, PersonLook.Variants * 0.7f); Assert.Less(helmets, PersonLook.Variants + 1);
            foreach (var (lod, most) in new[] { (0, 6000), (1, 2200) })
            {
                var body = PersonMesh.Build(PersonLook.Of(PersonKind.Cyclist, 1, true, true), lod); var bike = PersonMesh.BuildBike(default, lod);
                Assert.AreEqual(PersonMesh.Bones, body.bindposes.Length); Assert.AreEqual(4, bike.bindposes.Length);
                Assert.Less(body.triangles.Length / 3 + bike.triangles.Length / 3, most, $"level {lod}: {body.triangles.Length / 3} + {bike.triangles.Length / 3} triangles");
                Assert.That(body.bounds.max.y, Is.InRange(1.7f, 1.9f)); Assert.GreaterOrEqual(body.bounds.min.y, -0.01f); Assert.AreEqual(0f, bike.bounds.min.y, 0.03f);
                UnityEngine.Object.DestroyImmediate(body); UnityEngine.Object.DestroyImmediate(bike);
            }
        }

        [Test]
        public void SteppingMakesNoGarbage()
        {
            var a = Somebody(PersonKind.Cyclist); var cars = new List<RoadUser> { Car(-3, 0, 20) };
            for (int i = 0; i < 10; i++) { a.Step(Dt, cars); PersonPose.Of(a); }
            Assert.That(() => { for (int i = 0; i < 100; i++) { a.Step(Dt, cars); PersonPose.Of(a); } }, new NUnit.Framework.Constraints.NotConstraint(new UnityEngine.TestTools.Constraints.AllocatingGCMemoryConstraint()));
        }
    }
}
