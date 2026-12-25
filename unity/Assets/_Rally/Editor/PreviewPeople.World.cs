using System.IO;
using System.Linq;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewPeople</c> with <c>&amp;people=near</c> in the query (2026-12-25): the cyclists and walkers the game itself puts by the road ahead of the car, from the
    /// driver's eye and close to; and the survey of everybody's possible ways over the small roads round there (people.txt; every fault count must be 0).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool peopleShots;

        static void PeopleShots(float3 car, float2 fwd)
        {
            float2 At(RoadPerson p) => FloatingOrigin.ToWorldXZ(new Utm33(p.Pos.x, p.Pos.y));
            shots.Enqueue(("people_survey", () => { var s = game.SurveyPeople(); Debug.Log(s); File.WriteAllText(Path.Combine(outDir, "people.txt"), s + "\n"); }));
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                shots.Enqueue(($"people_{k}_out", () => { game.ReplanPeople(); Zoom(-1f); Look(car.xz, 1.2f, car.xz + fwd * 60f, 0.8f); }));
                shots.Enqueue(($"people_{k}_driver", () => { }));
                shots.Enqueue(($"people_{k}_close", () =>
                {
                    var p = game.People.Skip(k).FirstOrDefault();
                    if (p == null) { Debug.Log($"PreviewShots people: no number {k}"); return; }
                    float2 at = At(p), ahead = new float2(math.sin(p.Heading), math.cos(p.Heading)), side = new float2(ahead.y, -ahead.x) * (p.Kind == PersonKind.Cyclist ? -1f : 1f);
                    Zoom(35f);
                    Look(at + ahead * (p.Speed * 1f + 6f) + side * 3.5f, 1.5f, at + ahead * p.Speed * 1f, 0.9f);
                    Debug.Log($"PreviewShots people: {k} {p.Kind} at {at.x:0.0},{at.y:0.0}");
                }));
            }
            // A hit, the camera standing still: a car's box driven through the walker and then the cyclist (the game's own car stands).
            foreach (int who in new[] { 1, 0 })
            {
                RoadPerson hit = null;
                for (int i = 0; i < 7; i++)
                {
                    int k = i, w = who;
                    shots.Enqueue(($"people_hit{(w == 0 ? "_cyclist" : "_walker")}_{k}", () =>
                    {
                        if (k == 0)
                        {
                            game.ReplanPeople();
                            return;
                        }
                        if (k == 1)
                        {
                            hit = game.People.Skip(w).FirstOrDefault();
                            if (hit == null) return;
                            float2 at = At(hit), ahead = new float2(math.sin(hit.Heading), math.cos(hit.Heading)), side = new float2(ahead.y, -ahead.x) * (hit.Kind == PersonKind.Cyclist ? -1f : 1f);
                            Zoom(45f);
                            var box = new RoadUser { Position = hit.Pos + (double2)(side * 0.4f), Velocity = (double2)ahead * 14, Forward = ahead, HalfLength = 2f, HalfWidth = 0.9f, Y = hit.Level, Player = true };
                            bool struck = hit.Step(1f / 60, new System.Collections.Generic.List<RoadUser> { box });
                            Look(at + ahead * 9f + side * 4f, 1.6f, at + ahead * 4f - side * 1.5f, 0.6f);
                            Debug.Log($"PreviewShots people: {hit.Kind} struck {struck}");
                        }
                        if (hit == null) return;
                        float2 lies = At(hit);
                        float drawn = Clipmap.DrawnHeight(lies, 2f, q => world.CarvedHeightAt(FloatingOrigin.ToUtm(q)), q => world.CarveMaskAt(FloatingOrigin.ToUtm(q)));
                        Debug.Log($"PreviewShots people: hit shot {k}: {hit.State} {hit.T:0.0} s, ground {world.HeightAtLevel(lies, hit.Level):0.00}, terrain drawn {drawn:0.00}, road level {hit.Level:0.00}");
                    }));
                }
            }
            shots.Enqueue(("people_done", () => Zoom(-1f)));
        }
    }
}
