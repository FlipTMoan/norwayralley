using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Actors;
using Rally.Core;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// What a struck animal does to the world beyond the clock and the car's damage (owner 2026-12-11: "If an animal is hit
    /// it should splat blood and die on the ground"): the blood (Actors/AnimalBlood), the thud with a wet slap, the bump of
    /// driving into a body lying on the road, and the <c>&amp;moose</c> / <c>&amp;muskox</c> / <c>&amp;reindeer</c> / <c>&amp;bear</c> /
    /// <c>&amp;wolf</c> debug links that put animals standing in the road near the start so a hit can be checked. Also the
    /// reindeer, bears and wolves of their areas (owner 2026-12-11, Actors/WildlifeRules), planned from the route and the game time.
    /// </summary>
    public sealed partial class GameController
    {
        AnimalBlood blood;
        bool debugMoose, debugMuskox, debugReindeer, debugBear, debugWolf, forceRudolph;
        Task wildlifeAreasLoad;

        /// <summary>
        /// The bundle's official wildlife areas (data/wildlife/areas.gtwa) into <see cref="WildlifeAreas.Data"/>, once, before the first
        /// stage is planned (CreateRoute awaits it); without the bundle or its "wildlife" group the hand-drawn areas stay.
        /// </summary>
        Task LoadWildlifeAreas() => wildlifeAreasLoad ??= LoadWildlifeAreasOnce();

        async Task LoadWildlifeAreasOnce()
        {
            var bytes = bundle != null ? await bundle.WildlifeAreas() : null;
            if (bytes == null) { WildlifeAreas.Data = null; RallyLog.Info("wildlife: areas built-in (no wildlife group in the bundle)"); return; }
            try
            {
                var map = WildlifeMap.Parse(bytes);
                WildlifeAreas.Data = map;
                RallyLog.Info($"wildlife: areas from the bundle ({bytes.Length / 1024} kB: herding {map.PieceCount("herding")}, pastures {map.PieceCount("winter")}/{map.PieceCount("summer")}, wild reindeer {map.PieceCount("wild")}, bear {map.PieceCount("bear")}, wolf {map.PieceCount("wolf")} pieces)");
            }
            catch (Exception e) { WildlifeAreas.Data = null; RallyLog.Info($"wildlife: areas built-in (bundle file unusable: {e.Message})"); }
        }

        /// <summary>
        /// Boot: <c>&amp;moose</c> three moose standing in the road at 250, 650 and 1050 m; <c>&amp;muskox</c> a bull in the road beside
        /// a grazing herd; <c>&amp;reindeer</c> a herd of eight standing in the road; <c>&amp;bear</c> a bear in the road;
        /// <c>&amp;wolf</c> a pair of wolves in the road (from 120 m, 400 m apart, after any moose / muskox); <c>&amp;rudolph</c> every
        /// reindeer with the red nose (and the herd if none asked).
        /// </summary>
        void WildlifeFromLink(string query)
        {
            debugMoose = HasFlag(query, "moose");
            debugMuskox = HasFlag(query, "muskox");
            forceRudolph = HasFlag(query, "rudolph");
            debugReindeer = HasFlag(query, "reindeer") || forceRudolph;
            debugBear = HasFlag(query, "bear");
            debugWolf = HasFlag(query, "wolf");
        }

        /// <summary>
        /// A sector's reindeer herds, bears and wolves (WildlifeRules.Plan): from the route's places and heights, the seed and the
        /// game time when it is planned (season, den season, light, December's Rudolphs). The road kind does not matter: they
        /// stray where they live, towns and motorways included.
        /// </summary>
        void PlanWildlife(ulong seed, int sector, float s0, float s1, Func<float, RoutePose> at, Action<List<SpawnPlan>> add)
        {
            // Never in a tunnel (stages and free drive alike).
            actors.Accept = (p, road) => !world.TunnelAt(road.Xz, out _);
            WildSite SiteAt(float s) => WildSiteOf(at(s));
            var start = SiteAt(s0);
            var utc = Sky != null ? Sky.Utc : DateTime.UtcNow;
            var when = new WildTime(OsloTime.ToLocal(utc), SunPosition.At(start.Lat, start.Lon, utc).Apparent, forceRudolph);
            var plans = WildlifeRules.Plan(seed, sector, s0, s1, SiteAt, when, ActorDensity);
            if (plans.Count == 0) return;
            add(plans);
            int reindeer = 0, herds = 0, bears = 0, wolves = 0, noses = 0;
            foreach (var p in plans)
            {
                if (p.Kind == ActorKind.Reindeer) { reindeer++; if (p.Member == 0) herds++; if (p.RedNose) noses++; }
                else if (p.Kind == ActorKind.Bear) bears++;
                else if (p.Kind == ActorKind.Wolf) wolves++;
            }
            RallyLog.Info($"actors: {reindeer} reindeer in {herds} herds{(noses > 0 ? $" ({noses} with a red nose)" : "")}, {bears} bears, {wolves} wolves planned in sector {sector} ({when.Local:yyyy-MM-dd HH:mm}, {WildlifeRules.LightOf(when.SunDeg).ToString().ToLowerInvariant()}, {WildlifeAreas.Source} areas)");
        }

        static WildSite WildSiteOf(RoutePose p)
        {
            var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(p.XZ));
            return new WildSite(ll.Lat, ll.Lon, p.Y);
        }

        static bool HasFlag(string query, string name)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part == name || part.StartsWith(name + "=", StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>
        /// The debug animals of sector 0 (free drive: GameController.FreeDrive.cs): they start in the road and move at a twentieth of their speed (SpeedFactor 0.05),
        /// so they stand there and cannot get out of the way of a car driven straight at them.
        /// </summary>
        void AddDebugAnimals(int sector, float s0, float s1)
        {
            if (sector != 0 || !DebugAnimals) return;
            var plans = DebugAnimalPlans(120f, s1, RoadAt, out float from);
            actors.AddPlans(plans);
            RallyLog.Info($"actors: debug link, {plans.Count} animals standing in the road from {from:0} m");
        }

        bool DebugAnimals => debugMoose || debugMuskox || debugReindeer || debugBear || debugWolf;

        /// <summary>
        /// The debug link's animals along a road <paramref name="roadAt"/> (a stage, or free drive's road ahead of the start), up to
        /// <paramref name="s1"/>: moose at 250, 650 and 1050 m, the muskox after them (or at 300 m), the reindeer, bear and wolves from
        /// <paramref name="first"/> (or after the moose / muskox), 400 m apart. <paramref name="from"/>: where the first one stands.
        /// </summary>
        List<SpawnPlan> DebugAnimalPlans(float first, float s1, Func<float, RoadPoint> roadAt, out float from)
        {
            var plans = new List<SpawnPlan>();
            SpawnPlan InRoad(ActorKind kind, float s, float side) => new SpawnPlan
            {
                Kind = kind, S = s, Side = side, Offset = -roadAt(s).HalfWidth, SpeedFactor = 0.05f, Move = ActorMove.WalkAndStand,
                Trigger = 400f, StandTime = 600f, Bull = true,
            };
            if (debugMoose)
                foreach (float s in new[] { 250f, 650f, 1050f })
                    if (s < s1 - 50f) plans.Add(InRoad(ActorKind.Moose, s, plans.Count % 2 == 0 ? 1f : -1f));
            float sm = debugMoose ? 1450f : 300f;
            if (debugMuskox && sm < s1 - 50f)
            {
                plans.Add(InRoad(ActorKind.Muskox, sm, 1f));
                for (int m = 1; m <= 5; m++)
                    plans.Add(new SpawnPlan
                    {
                        Kind = ActorKind.Muskox, S = sm, Side = 1f, Herd = 16f, Member = m, Offset = 12f + 3f * m, Along = m * 4f - 12f,
                        SpeedFactor = 1f, Move = ActorMove.Graze, Trigger = 200f, StandTime = 5f, Facing = m, Bull = m % 2 == 0,
                    });
            }
            // Reindeer, a bear, wolves: from `first` (120 m on a stage, in sight of the start line), or after the moose / muskox; 400 m apart.
            float at = debugMoose || debugMuskox ? sm + (debugMuskox ? 400f : 0f) : first;
            var local = OsloTime.ToLocal(Sky != null ? Sky.Utc : DateTime.UtcNow);
            void Group(ActorKind kind, int count, float spread)
            {
                if (at >= s1 - 50f) return;
                float half = roadAt(at).HalfWidth;
                for (int m = 0; m < count; m++)
                {
                    float across = count == 1 ? 0f : ((m % 3) - 1) * math.min(1.8f, half * 0.6f);   // m from the centre line
                    var p = InRoad(kind, at, 1f);
                    p.Member = m; p.Along = m == 0 ? 0f : (m - count * 0.5f) * spread; p.Offset = -half + across; p.Lane = across / half;
                    p.Bull = m % 2 == 0; p.Facing = m;
                    // In December the herd's leader is Rudolph (its draw is 0); &rudolph gives every reindeer the nose.
                    p.RedNose = kind == ActorKind.Reindeer && WildlifeRules.Rudolph(math.frac(m * 0.618f), local, forceRudolph);
                    plans.Add(p);
                }
                at += 400f;
            }
            if (debugReindeer) Group(ActorKind.Reindeer, 8, 2.5f);
            if (debugBear) Group(ActorKind.Bear, 1, 0f);
            if (debugWolf) Group(ActorKind.Wolf, 2, 3f);
            from = debugMoose ? 250f : debugMuskox ? sm : first;
            return plans;
        }

        /// <summary>A struck animal's blood, thud and log line (OnActorHit, after the penalty and the damage).</summary>
        void OnAnimalStruck(ActorHit hit)
        {
            float2 dir = math.normalizesafe(car.State.Vel, CarSim.Forward(car.State.Yaw));
            if (audio != null) audio.Impact(hit.CarSpeed, hit.Fatal);
            if (hit.Fatal && hit.Actor != null)
            {
                if (blood == null) blood = AnimalBlood.Create(world.Root, ExhaustMaterial(), world.HeightAt);
                blood.Struck(hit.Actor, dir, (hit.CarSpeed - CrossingActor.KillSpeed) / 20f);
            }
            var at = hit.Actor != null ? hit.Actor.Pos : float2.zero;
            var d = car.State.Damage;
            RallyLog.Info(FormattableString.Invariant($"actors: hit a {hit.Kind.ToString().ToLowerInvariant()} at {hit.CarSpeed * 3.6f:0} km/h at {at.x:0.0},{at.y:0.0} (car {car.State.Pos.x:0.0},{car.State.Pos.z:0.0}), the car down to {car.State.SpeedKmh:0} km/h, engine {d.Engine:P0} radiator {d.Radiator:P0} flats {d.FlatCount}, ")
                + (hit.Fatal ? "killed: thrown, falls onto its side" : "a nudge: it staggers and flees"));
        }

        /// <summary>
        /// The car drove into a body lying on the road: the springs kick, 12 % of the speed goes, a little damage to the front
        /// (as a 25 % of the animal's mass at the speed) and the thud. No time penalty: the hit already cost it.
        /// </summary>
        void OnCarcassBump(CrossingActor a)
        {
            var f = CarSim.Forward(car.State.Yaw);
            car.ApplyExternalHit(new float3(-f.x, 0, -f.y), a.HitSpeed * 0.5f, a.Spec.Mass * 0.25f);
            car.Bump(-1.2f, 0.88f);
            if (audio != null) audio.Impact(a.HitSpeed * 0.5f, false);
            RallyLog.Info($"actors: drove into the dead {a.Spec.Kind.ToString().ToLowerInvariant()} at {a.HitSpeed * 3.6f:0} km/h");
        }

        /// <summary>The car's exhaust particle material (Rally/Smoke with its puff texture), as CarPowder borrows it.</summary>
        Material ExhaustMaterial()
        {
            var ex = car != null ? car.GetComponent<CarExhaust>() : null;
            if (ex != null) foreach (var p in ex.Pipes) if (p != null && p.TryGetComponent<ParticleSystemRenderer>(out var r) && r.sharedMaterial != null) return r.sharedMaterial;
            return null;
        }
    }
}
