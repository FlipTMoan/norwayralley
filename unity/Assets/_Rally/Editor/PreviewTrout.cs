using System;
using System.IO;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTrout</c> with <c>-previewWind</c> (tasks/plan_20261223_wind_and_trout.md; editor only): after the winds, a leap 8 m out from
    /// the same shore in a calm, frame by frame at 50 ms of game time (trout_00 …), a rise with its rings, the same leap at 40 m, and the
    /// model close by from the side.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool troutShots;

        static void TroutPlan(float2 shore, float2 dir, float level)
        {
            if (!troutShots || game.Trout == null) return;
            double Now() => ((DateTime)typeof(Rally.Presentation.SkyAndTime).GetProperty("Utc").GetValue(game.Sky) - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            void Shot(string name, float outM, float eyeUp, bool leap, int frames, float len, float fov = 60f)
            {
                var spot = shore + dir * outM;
                windSteps.Enqueue(() =>
                {
                    windSet = 0.2f; Time.captureDeltaTime = 0.05f; cam.fieldOfView = fov;
                    cam.transform.position = new Vector3(shore.x, math.max(world.HeightAt(shore), level) + eyeUp, shore.y);
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(spot.x, level + 0.2f, spot.y) - cam.transform.position);
                    cam.targetTexture = rt; windNext += 0.5;
                });
                windSteps.Enqueue(() =>
                {
                    var r = new TroutRise { T = Now() + 0.25, At = FloatingOrigin.ToUtm(new float3(spot.x, 0, spot.y)), Leap = leap, Length = len, Roll = 1f, Heading = math.atan2(dir.x, dir.y) + 1.4f };
                    bool ok = game.Trout.Add(r);
                    windReport.AppendLine($"trout {name}: {(ok ? "added" : "no open lake there")}");
                    windNext = 0;
                });
                for (int i = 0; i < frames; i++) { string f = $"{name}_{i:00}"; windSteps.Enqueue(() => { WindGrab(f); windNext = 0; }); }
            }
            Shot("trout_leap", 6f, 1.4f, true, 24, 0.40f, 22f);
            Shot("trout_rings", 8f, 1.6f, false, 40, 0.35f, 40f);
            Shot("trout_far", 40f, 1.6f, true, 24, 0.40f);
            windSteps.Enqueue(() => { Time.captureDeltaTime = 0f; cam.fieldOfView = 60f; });
        }
    }
}
