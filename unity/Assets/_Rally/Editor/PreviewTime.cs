using Rally.Core;
using Rally.Gameplay;
using Rally.Presentation;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTimes "NAME=TIME;…"</c> (TIME as the TIME menu or a share link takes it: 2026-12-09T12:10, dusk, night …): the
    /// same views of the start (chase, the seat, a look ahead along the road) at each time of day, the light set through the
    /// game's own <see cref="SkyAndTime.Choose"/>. Phase 1 of plan_20261209_seasons_daylight_weather (noon, golden hour, dusk, night).
    /// </summary>
    public static partial class PreviewShots
    {
        static string timesSpec;

        static void TimeShots(CameraRig rig, float3 c, float2 fwd)
        {
            var sky = game.Sky;
            if (sky == null) { Debug.Log("PreviewShots times: no SkyAndTime in the scene"); return; }
            foreach (var spec in timesSpec.Split(';'))
            {
                var kv = spec.Split('=');
                var t = kv.Length == 2 ? TimeChoice.Parse(kv[1]) : null;
                if (t == null) { Debug.Log($"PreviewShots times: cannot read '{spec}'"); continue; }
                string n = kv[0];
                shots.Enqueue(($"skip_{n}", () =>
                {
                    sky.Choose(t.Value);
                    var s = sky.State;
                    Debug.Log(System.FormattableString.Invariant(
                        $"PreviewShots times: {n} {OsloTime.ToLocal(sky.Utc):yyyy-MM-dd HH:mm} Oslo: sun {s.Sun.Apparent:0.00}° az {s.Sun.Azimuth:0.0}°, {s.Phase}, intensity {s.SunIntensity:0.00}, EV {s.ExposureEv:0.0}, post {s.PostExposure:0.00}, beams {s.HeadlightBeams}"));
                    if (rig != null) { rig.enabled = true; }
                }));
                shots.Enqueue(($"20_{n}_chase", () => { }));
                shots.Enqueue(($"20_{n}_ahead", () => { if (rig != null) rig.enabled = false; Look(c.xz + fwd * 3f, 1.1f, c.xz + fwd * 60f, 0.3f); }));
                shots.Enqueue(($"20_{n}_wide", () => { if (rig != null) rig.enabled = false; Look(c.xz - fwd * 40f, 25f, c.xz + fwd * 400f, 0f); }));
            }
        }
    }
}
