using System.IO;
using System.Linq;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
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
            shots.Enqueue(("people_done", () => Zoom(-1f)));
        }
    }
}
