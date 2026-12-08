using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.UI;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.UIElements;

namespace Rally.Gameplay
{
    /// <summary>
    /// Speed cameras (plan_20261123_speed_cameras): the <see cref="SpeedCameraSystem"/> over the live coarse tiles, its boxes in
    /// the world, the speed limit from each tile's NVDB signs data, the HUD part (<see cref="SpeedCameraHud"/>) and the road
    /// webcams. GameController.cs only calls the hooks below (create, update, waiting line, dispose).
    /// </summary>
    public sealed partial class GameController
    {
        SpeedCameraSystem speedCameras;
        SpeedCameraHud speedCameraHud;
        WebcamList webcams;   // the session's list (asked once, kept for the month in the cache)

        /// <summary>The speed cameras of this stage (tests, tools).</summary>
        public SpeedCameraSystem SpeedCameras => speedCameras;

        /// <summary>CreateWorld: the cameras' layer and system; live data only with the live sources (the offline scene has none).</summary>
        void CreateSpeedCameras()
        {
            var layer = new SpeedCameraLayer(world.Root, world.PropColliders, p => world.HeightAt(FloatingOrigin.ToWorldXZ(p)));
            speedCameras = new SpeedCameraSystem(roads, p => world.TunnelAt(FloatingOrigin.ToWorldXZ(p), out _), SpeedLimitAt, layer, flow);
            if (!fakeSources && cache != null)
            {
                var source = new NvdbSpeedCameras(cache) { Bundle = bundle };
                speedCameras.Source = source.Fetch;
                speedCameras.Breaker = breakers?.Nvdb;
                speedCameras.Webcams = webcams ??= new WebcamList(cache);
            }
            var root = Hud != null ? Hud.GetComponent<UIDocument>()?.rootVisualElement : null;
            if (root != null && speedCameraHud == null) speedCameraHud = new SpeedCameraHud(root);
            if (speedCameraHud != null)
            {
                speedCameras.Flashed += t => speedCameraHud.Ticket(t.Headline, t.Fine.Outcome, t.Detail);
                speedCameras.WebcamReady += speedCameraHud.ShowWebcam;
            }
        }

        /// <summary>The posted limit at a point: NVDB 105 of the coarse tile it lies in (0 when its signs data is not in).</summary>
        int SpeedLimitAt(Utm33 p)
        {
            if (!overlays.TryGetValue(TileKey.At(TileKind.Coarse, p), out var d) || d.Signs == null) return 0;
            return SignPlacement.KmhAt(d.Signs.SpeedLimits, p, 25);
        }

        void UpdateSpeedCameras(float3 carPos, float dt)
        {
            if (speedCameras == null) return;
            long t0 = FrameProbe.Start();
            float kmh = car != null ? math.abs(car.State.SpeedKmh) : 0f;
            speedCameras.Update(overlays.Keys, k => overlays.TryGetValue(k, out var d) && d.RoadsIn, FloatingOrigin.ToUtm(carPos), carPos, kmh,
                car != null && flow.Phase == Phase.Racing, dt);
            if (speedCameraHud != null)
            {
                speedCameraHud.Update(Time.unscaledDeltaTime);
                bool finished = flow.Phase == Phase.Finished;
                if (finished != finesListShown || speedCameras.Tickets.Count != finesShown)
                {
                    finesListShown = finished; finesShown = speedCameras.Tickets.Count;
                    var lines = new List<string>();
                    foreach (var t in speedCameras.Tickets) lines.Add(t.Line);
                    speedCameraHud.SetFines(speedCameras.TotalText, lines, finished);
                }
            }
            FrameProbe.Stop("speedcams.update", t0);
        }
        bool finesListShown; int finesShown = -1;

        /// <summary>The "waiting for" line: tiles without their camera answer (never holds up the start: not added while loading it).</summary>
        void AddSpeedCameraWaiting(List<OverlayFetch.Waiting> waiting)
        {
            int n = speedCameras?.Outstanding ?? 0;
            if (n > 0 && breakers != null) waiting.Add(new OverlayFetch.Waiting("NVDB speed cameras", n, breakers.Nvdb.RemainingMs, "NVDB"));
        }

        /// <summary>Teardown (the HUD part stays for the next stage) / OnDestroy (<paramref name="final"/>: it goes too).</summary>
        void DisposeSpeedCameras(bool final = false)
        {
            speedCameras?.Dispose();
            speedCameras = null;
            speedCameraHud?.SetFines("", null, false);
            finesShown = -1;
            if (final) { speedCameraHud?.Dispose(); speedCameraHud = null; }
        }
    }
}
