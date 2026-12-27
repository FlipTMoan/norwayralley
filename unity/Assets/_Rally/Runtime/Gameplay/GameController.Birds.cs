using System;
using System.Globalization;
using Rally.Actors;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Birds (World/Birds, tasks/plan_20261217_birds.md): hooded crows, pigeons in cities, house sparrows and great tits in towns
    /// and gardens, gulls on the coast, golden and white-tailed eagles soaring now and then; geese, swans, herons, waders, cranes and
    /// grouse where and when they really are, and many more of the wild ones in protected areas (2026-12-21). Scenery only. Made with the sights,
    /// updated and drawn round the camera; the date, the sun at the camera and the weather once a second from the scene clock (a
    /// friends room shares it); the car makes ground flocks take off. NEAR detail range (GameController.PhoneBudget.cs) plans a
    /// smaller ring and draws fewer; QUALITY's full-birds step (Core/QualityLadder) draws half. Debug: <c>&amp;birds=0</c> leaves the layer out (frame-time A/B in one build), <c>&amp;birds=N</c>
    /// multiplies every rate by N (review shots; eagles included).
    /// </summary>
    public sealed partial class GameController
    {
        BirdLayer birds;
        TileBirdWorld birdWorld;
        BirdChoir choir;
        float nextBirdScene, nextBirdLog = 60f;
        BirdTime birdTime;
        static readonly DateTime BirdEpoch = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        /// <summary>The link's <c>&amp;birds=</c>: 0 off, N (0.1–50) times the rates; 1 without it. Pure, for tests.</summary>
        public static float BirdDensity(string query)
        {
            foreach (var part in (query ?? "").TrimStart('?').Split('&'))
                if (part.StartsWith("birds=", StringComparison.Ordinal) && float.TryParse(part.Substring(6), NumberStyles.Float, CultureInfo.InvariantCulture, out float n))
                    return !(n > 0f) ? 0f : math.clamp(n, 0.1f, 50f);
            return 1f;
        }

        void CreateBirds()
        {
            DisposeBirds();
            string query = BrowserDom.UrlParams();
#if UNITY_EDITOR
            if (string.IsNullOrEmpty(query)) query = EditorQuery;   // editor / batch runs (PreviewShots -previewQuery), as Boot
#endif
            float density = BirdDensity(query);
            if (density <= 0f) { RallyLog.Info("birds: off (&birds=0)"); return; }
            birdWorld = new TileBirdWorld(world);
            // More birds in protected areas (owner 2026-12-21): the wildlife bundle's protected layer, none without it.
            birds = new BirdLayer(birdWorld) { Density = density, ReserveAt = WildlifeAreas.Reserve, ReservesIn = () => WildlifeAreas.Data != null };
            if (density != 1f) RallyLog.Info(FormattableString.Invariant($"birds: {density:0.#} times the rates (&birds=)"));
        }

        void UpdateBirds(float3 cameraPos, float3 carPos)
        {
            if (birds == null || Sky == null) return;
            long t0 = FrameProbe.Start();
            var utc = Sky.Utc;
            if (UnityEngine.Time.unscaledTime >= nextBirdScene)
            {
                nextBirdScene = UnityEngine.Time.unscaledTime + 1f;
                var local = OsloTime.ToLocal(utc);
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(cameraPos));
                var w = Sky.Weather;
                birdTime = new BirdTime(local, (float)SunPosition.At(ll.Lat, ll.Lon, utc).Apparent, w.PrecipMmH, w.Fog);
                birds.SetDate(local);
                birds.Near = world != null && world.Scheduler.Budget < 1f;   // the phone budget / NEAR detail range (GameController.PhoneBudget.cs) shrinks the rings
                birds.Share = QualityLadder.BirdShare(QualityLadder.Current);   // QUALITY: half the birds from the full-birds step
                if (UnityEngine.Time.unscaledTime >= nextBirdLog)
                {
                    nextBirdLog = UnityEngine.Time.unscaledTime + 60f;   // once a minute: what was planned so far (species, reserves)
                    RallyLog.Info($"birds: {birds.Stats}");
                }
            }
            double sec = (utc - BirdEpoch).TotalSeconds;
            birds.Update(FloatingOrigin.ToUtm(cameraPos), sec, FloatingOrigin.ToUtm(carPos), car != null ? math.abs(car.State.Speed) : 0f);
            birds.Draw(cameraPos, sec, birdTime, look: MainCamera != null ? (float3)MainCamera.transform.forward : default);
            FrameProbe.Stop("birds.update", t0);
            UpdateBirdsong(cameraPos, sec);
        }

        /// <summary>The birds near the car are heard with its engine off, faintly over an idling one (World/Birds/BirdSong, BirdChoir); from the first tap on, as the engine.</summary>
        void UpdateBirdsong(float3 cameraPos, double sec)
        {
            if (audio == null || !audio.Started) return;
            choir ??= new BirdChoir();
            choir.Near = birds.Near;
            float ear = !birding ? 0f : BirdSong.Ear(car.EngineOff, math.abs(car.State.Speed), audio.InTunnel);
            long t0 = FrameProbe.Start();
            choir.Update(birds, ear, cameraPos, Camera.main != null ? (quaternion)Camera.main.transform.rotation : quaternion.identity, sec, birdTime, Sky.Weather.Cloud, Sky.Weather.WindMs, UnityEngine.Time.deltaTime);
            FrameProbe.Stop("birds.song", t0);
        }

        void DisposeBirds() { choir?.Dispose(); choir = null; birds?.Dispose(); birds = null; birdWorld?.Dispose(); birdWorld = null; }

        /// <summary>The birds layer (review shots, surveys); null when off.</summary>
        public BirdLayer Birds => birds;
    }
}
