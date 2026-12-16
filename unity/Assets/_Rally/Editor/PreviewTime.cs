using Rally.Core;
using Rally.Gameplay;
using Rally.Presentation;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTimes "NAME=TIME;…"</c> (TIME as the TIME menu or a share link takes it: 2026-12-09T12:10, dusk, night …): the
    /// same views of the start (chase, the driver's seat, a look ahead along the road) at each time of day, the light set through the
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
                shots.Enqueue(($"20_{n}_seat", () => { if (rig != null) rig.CurrentMode = CameraRig.Mode.Seat; }));   // the driver's seat (rain and snow seen from the cabin)
                shots.Enqueue(($"20_{n}_ahead", () => { if (rig != null) { rig.CurrentMode = CameraRig.Mode.Chase; rig.enabled = false; } Look(c.xz + fwd * 3f, 1.1f, c.xz + fwd * 60f, 0.3f); }));
                shots.Enqueue(($"20_{n}_wide", () => { if (rig != null) rig.enabled = false; Look(c.xz - fwd * 40f, 25f, c.xz + fwd * 400f, 0f); }));
                // The night sky: north, 40° up (Polaris at the latitude's height, the Plough, Cassiopeia), and towards the moon.
                shots.Enqueue(($"20_{n}_north", () => { if (rig != null) rig.enabled = false; LookSky(c.xz, SceneLook.Direction(40f, 0f)); }));
                shots.Enqueue(($"20_{n}_moon", () =>
                {
                    if (rig != null) rig.enabled = false;
                    var m = SceneState.Current;
                    Debug.Log(System.FormattableString.Invariant($"PreviewShots times: {n} moon el {m.Moon.Apparent:0.0}° az {m.Moon.Azimuth:0.0}°, lit {m.Moon.Illuminated:0.000}, light {m.MoonLight:0.00}, leads {m.MoonLeads}"));
                    LookSky(c.xz, m.Moon.Apparent > -2 ? m.ToMoon : SceneLook.Direction(25f, 180f));
                }));
            }
        }

        /// <summary>The camera 2 m over the ground at <paramref name="at"/>, looking along a world direction (the sky).</summary>
        static void LookSky(float2 at, Vector3 dir)
        {
            ClearLineup();
            cam.transform.position = new Vector3(at.x, world.HeightAt(at) + 2f, at.y);
            cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }
    }
}
