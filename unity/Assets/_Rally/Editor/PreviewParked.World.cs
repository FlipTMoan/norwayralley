using System.IO;
using System.Linq;
using Rally.Core;
using Rally.Traffic;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewParked</c> (2026-12-26): the parked cars the game puts round the start, one of every kind there from close by and from down the road, and the survey of all of them against the
    /// drawn world (parked.txt; every fault count must be 0). <c>&amp;parked=all</c> in the query takes every spot; <c>&amp;time=</c> sets the hour.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool parkedShots;

        static void ParkedShots(float3 car)
        {
            shots.Enqueue(("parked_survey", () => { var s = game.SurveyParked(); Debug.Log(s); File.WriteAllText(Path.Combine(outDir, "parked.txt"), s + "\n"); }));
            foreach (ParkedKind kind in System.Enum.GetValues(typeof(ParkedKind)))
                for (int i = 0; i < 2; i++)
                {
                    var k = kind; bool far = i == 1;
                    shots.Enqueue(($"parked_{k}_{(far ? "far" : "near")}".ToLowerInvariant(), () =>
                    {
                        var here = FloatingOrigin.ToUtm(car); var me = new double2(here.E, here.N);
                        var c = game.Parked?.All.Where(x => x.Stands && x.Spot.Kind == k).OrderBy(x => math.distancesq(x.Spot.P, me)).Select(x => (ParkedCars.Car?)x).FirstOrDefault();
                        if (c == null) { Debug.Log($"PreviewShots parked: no {k}"); return; }
                        var at = FloatingOrigin.ToWorldXZ(new Utm33(c.Value.Spot.P.x, c.Value.Spot.P.y)); float2 f = (float2)c.Value.Spot.Forward, r = new float2(f.y, -f.x);
                        Zoom(far ? 35f : 50f);
                        Look(at + (f * 0.7f + r) * (far ? 32f : 7f), far ? 3f : 1.6f, at, 0.7f);
                    }));
                }
            shots.Enqueue(("parked_done", () => Zoom(-1f)));
        }
    }
}
