using System;
using System.Collections.Generic;
using Rally.Actors;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewMammals LIST</c> (2026-12-23, tasks/plan_20261217_more_mammals.md; ActorKind names or "all"): the animals beside the real road
    /// ahead of the car, in the game's own renderer, light and season: a group per kind, sheep also resting on the road. Two pictures each at a
    /// 35° field of view: as the driver comes up to it (<c>mammals_KIND_road</c>) and across the road (<c>mammals_KIND_side</c>). The
    /// animals are the game's AnimalView on the Actors layer on the world's ground; no ActorManager (they do not move). Pick a straight road.
    /// <c>-previewLive -previewMammals all -previewQuery "?drive=LAT,LON&amp;t=2026-07-15T14:00"</c>
    /// </summary>
    public static partial class PreviewShots
    {
        static string mammalShots;
        static float mammalFov = -1f;
        static readonly List<GameObject> mammals = new List<GameObject>();

        static void MammalArgs(string[] args) => mammalShots = Arg(args, "-previewMammals");

        /// <summary>The game camera's field of view for these shots (negative: back to what it was).</summary>
        static void Zoom(float fov)
        {
            if (fov > 0f) { if (mammalFov < 0f) mammalFov = cam.fieldOfView; cam.fieldOfView = fov; }
            else if (mammalFov > 0f) { cam.fieldOfView = mammalFov; mammalFov = -1f; }
        }

        static void ClearMammals()
        {
            foreach (var g in mammals) if (g != null) UnityEngine.Object.Destroy(g);
            mammals.Clear();
        }

        /// <summary>One group per kind, 22 m ahead of the car along its heading, on the left verge; its size sets how near the camera goes.</summary>
        static void MammalShots(float3 car, float2 fwd)
        {
            float2 left = new float2(-fwd.y, fwd.x);
            float heading = math.atan2(fwd.x, fwd.y);
            const float half = 3.2f;
            float2 at = car.xz + fwd * 22f;
            var only = mammalShots == "all" ? null : mammalShots.ToLowerInvariant().Split(',');
            foreach (ActorKind kind in Enum.GetValues(typeof(ActorKind)))
            {
                string name = kind.ToString().ToLowerInvariant();
                if (only != null && Array.IndexOf(only, name) < 0) continue;
                bool sheep = kind == ActorKind.Sheep, big = kind == ActorKind.Moose || kind == ActorKind.Muskox || kind == ActorKind.RedDeer || kind == ActorKind.Reindeer;
                bool alone = kind == ActorKind.Lynx || kind == ActorKind.Fox || kind == ActorKind.Bear;
                float off = half + (big ? 3f : 1f);
                // (grown / male, metres from the centre line to the left, along, lying, facing relative to the road, grazing)
                var members = sheep ? new[] { (true, 0.8f, 0f, true, 1.2f, false), (false, -0.9f, 2.2f, true, 2.6f, false), (true, off, 3.5f, false, 1.4f, true), (false, off + 1f, 5f, false, -0.4f, false) }
                            : alone ? new[] { (true, off, 0f, false, 2.4f, false) }
                            : new[] { (true, off, 0f, false, 2.4f, false), (false, off + 1.5f, 3.5f, false, 1.4f, kind != ActorKind.Wolf) };
                void Place()
                {
                    ClearMammals();
                    var road = new RoadPoint(at, heading, half);
                    foreach (var (grown, across, along, lie, face, graze) in members)
                    {
                        var plan = new SpawnPlan { Kind = kind, Bull = grown, Side = 1f, SpeedFactor = 1f, S = 0.5f, Along = along, Lane = across / half,
                            Offset = lie ? 0f : across - half, Move = lie ? ActorMove.Rest : graze ? ActorMove.Graze : ActorMove.Walk, Facing = heading + face, Trigger = 1f };
                        var actor = new CrossingActor(ActorSpec.For(kind), plan, road) { Pos = at + left * across + fwd * along, Heading = heading + face, CarPos = car.xz };
                        var view = AnimalView.Create(actor, world.Root, world.HeightAt, RallyLayers.Actors);
                        view.ShowLod(0);   // the game has built the near mesh long before the car is this close
                        mammals.Add(view.gameObject);
                    }
                    Debug.Log($"PreviewShots mammals: {name}, {members.Length} at {at.x:0.0},{at.y:0.0} (ground {world.HeightAt(at):0.00})");
                }
                float2 focus = at + left * (sheep ? 1f : off) + fwd * (alone ? 0f : 1.5f);
                float up = big ? 0.9f : 0.35f, back = big ? 9f : alone && kind != ActorKind.Bear ? 4f : 6f;
                shots.Enqueue(($"mammals_{name}_road", () => { Place(); Zoom(35f); Look(at - fwd * back + left * (off - 2f), 1.3f, focus, up); }));
                shots.Enqueue(($"mammals_{name}_side", () => Look(focus - left * back - fwd * 1.5f, 1.2f, focus, up)));
            }
            shots.Enqueue(("mammals_done", () => { ClearMammals(); Zoom(-1f); }));
        }
    }
}
