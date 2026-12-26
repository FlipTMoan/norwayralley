using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.Core;
using Rally.Roads;
using Rally.Track;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Animals in free drive (owner 2026-12-11: "Yes also in free drive"). Free drive has no stage line, so the road graph around
    /// the car is planned in sectors (<see cref="FreeDriveSectors"/>: the link the car is on and ~2 km ahead along the likely path,
    /// with the junctions' branches) and each sector gets the stage's animals (PlanSector: the same muskox range, reindeer/bear/wolf
    /// areas, seasons and light, NVDB 291 moose stretches and rates), seeded from the way and its junctions, so the same road gives
    /// the same animals on every visit and to everyone in a room. The plans carry their own road point (ActorManager.AddPlaced):
    /// they come out 150–350 m ahead, never beside the car, and go 450 m away. Free drive has no clock: a hit costs no time,
    /// the damage, the speed loss, the blood and the bump are the same (GameFlow.OnHit, OnActorHit).
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Seconds between two looks at the road around the car.</summary>
        const float FreePlanEvery = 0.5f;

        FreeDriveSectors freeSectors;
        RoadGraph freeRoads;
        ActorManager freeActors;
        float freeNext;
        bool freeDebugDone;
        int freeGeneration;
        readonly List<FreeSector> freeAdded = new List<FreeSector>();
        readonly List<long> freeRetired = new List<long>();

        /// <summary>
        /// Every <see cref="FreePlanEvery"/> s: plan the sectors newly ahead of the car, forget those given up. Animals in free drive only (a stage plans its
        /// own along its line); the cyclists and walkers (GameController.People.cs) on stages too.
        /// </summary>
        void UpdateFreeWildlife(float3 pos, float yaw)
        {
            if (roads == null || actors == null || !flow.FreeDrive && PeopleDensity() <= 0f) return;
            if (freeSectors == null || freeRoads != roads || freeActors != actors)
            {
                freeSectors = new FreeDriveSectors(roads.LinksFrom, (Utm33 p, double limit, out int sample) => roads.NearestLink(p, limit, out sample, withBarred: true), roads.AnyNear);
                freeRoads = roads; freeActors = actors;
                ResetFreeWildlife();
            }
            if (Time.time < freeNext) return;
            freeNext = Time.time + FreePlanEvery;
            freeSectors.Update(FloatingOrigin.ToUtm(pos), CarSim.Forward(yaw), freeAdded, freeRetired);
            PlanPeople(freeAdded, freeRetired);
            if (!flow.FreeDrive) return;
            foreach (var key in freeRetired) actors.ForgetSector(key);
            int waiting = actors.PlacedCount;
            float km = 0f;
            foreach (var sec in freeAdded) { PlanFreeSector(sec); km += sec.S1 - sec.S0; }
            if (freeAdded.Count > 0 || freeRetired.Count > 0)
                RallyLog.Info(FormattableString.Invariant($"free drive: {freeAdded.Count} road sectors planned ahead ({km / 1000f:0.0} km, {actors.PlacedCount - waiting} animals), {freeRetired.Count} retired; {freeSectors.Planned.Count} planned, {actors.PlacedCount} animals waiting"));
            if (!freeDebugDone && freeSectors.Current != null) { freeDebugDone = true; AddFreeDebugAnimals(); }
        }

        /// <summary>A restart or a new planner: everything planned again from the car (the plans come out the same).</summary>
        void ResetFreeWildlife()
        {
            freeSectors?.Clear();
            ClearPeople();   // GameController.People.cs
            freeDebugDone = false; freeNext = 0f; freeGeneration++;
        }

        /// <summary>
        /// One sector's animals, as a stage sector's (PlanSector), at road points along its link, over FreeSector.PlanFrom..PlanTo (the
        /// stage's rate along the road). Tunnel sectors never come here (FreeDriveSectors).
        /// </summary>
        void PlanFreeSector(FreeSector sec)
        {
            var owner = actors;
            long key = sec.Key;
            int generation = freeGeneration;
            RoutePose At(float s)
            {
                var p = sec.At(s, out var t, out float h);
                return new RoutePose { XZ = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)), Y = h, Yaw = (float)math.atan2(t.x, t.y) };
            }
            RoadPoint RoadOf(float s) => FreeRoadPoint(At(s));
            PlanSector(sec.Seed, sec.Index, sec.PlanFrom, sec.PlanTo, At,
                plans => owner.AddPlaced(key, plans, RoadOf),
                () => generation == freeGeneration && freeSectors != null && freeSectors.IsPlanned(key));
        }

        /// <summary>A pose on a free road as the actors' road point: the drawn half width there when its tile is in, else the default.</summary>
        RoadPoint FreeRoadPoint(RoutePose pose)
        {
            float half = roads.Nearest(FloatingOrigin.ToUtm(pose.XZ), 8, out var h) ? h.Half : route.RoadWidth;
            return new RoadPoint(pose.XZ, pose.Yaw, half);
        }

        /// <summary>
        /// <c>&amp;moose</c> / <c>&amp;muskox</c> / <c>&amp;reindeer</c> / <c>&amp;bear</c> / <c>&amp;wolf</c> / <c>&amp;rudolph</c> in free drive:
        /// the stage's debug groups along the road straight on from the start (FreeDriveSectors.PathAhead), from 200 m (a placed plan
        /// never comes out within 150 m of the car).
        /// </summary>
        void AddFreeDebugAnimals()
        {
            if (!DebugAnimals) return;
            var path = freeSectors.PathAhead(2600f);
            if (path.Count < 2) return;
            var along = FreeDriveSectors.Cumulative(path);
            RoadPoint RoadOf(float s)
            {
                var p = FreeDriveSectors.At(path, along, null, s, out var t, out _);
                var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                return FreeRoadPoint(new RoutePose { XZ = xz, Y = 0f, Yaw = (float)math.atan2(t.x, t.y) });
            }
            var plans = DebugAnimalPlans(200f, along[along.Length - 1], RoadOf, out float from);
            actors.AddPlaced(FreeDriveSectors.DebugSector, plans, RoadOf);
            RallyLog.Info($"actors: debug link, {plans.Count} animals standing in the road ahead from {from:0} m (free drive, {along[along.Length - 1]:0} m of road straight on)");
        }
    }
}
