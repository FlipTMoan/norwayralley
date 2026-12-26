using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// The nature sites (World/Nature, owner 2026-12-24): the named waterfalls with their water, ice and sound by the scene's date and
    /// weather, and their spray on the road and the windscreen. Debug: <c>&amp;nature=0</c> leaves the layer out (frame-time A/B in one build), <c>&amp;fall=WATER,ICE</c> (0 … 1 each) holds every fall there.
    /// </summary>
    public sealed partial class GameController
    {
        NatureLayer nature;
        /// <summary>The road's wetness from a waterfall's spray at the car, 0 … 1 (GameController.RoadsideWinter: _RoadWeather.x).</summary>
        float NatureSpray => nature != null ? math.saturate(nature.Spray * 1.5f) : 0f;

        void CreateNature()
        {
            DisposeNature();
            if (("&" + BrowserDom.UrlParams().TrimStart('?') + "&").Contains("&nature=0&")) { RallyLog.Info("nature: off (&nature=0)"); return; }
            nature = new NatureLayer(world.Root, world);
            foreach (var part in BrowserDom.UrlParams().TrimStart('?').Split('&'))
            {
                var v = part.StartsWith("fall=", System.StringComparison.Ordinal) ? part.Substring(5).Split(',') : null;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (v != null && v.Length == 2 && float.TryParse(v[0], System.Globalization.NumberStyles.Float, inv, out float water) && float.TryParse(v[1], System.Globalization.NumberStyles.Float, inv, out float ice)) nature.Fixed = new float2(water, ice);
            }
        }

        void UpdateNature(float3 cameraPos, float3 carPos)
        {
            if (nature == null) return;
            long t0 = FrameProbe.Start();
            nature.Detail = (world.Scheduler.Budget < 1f ? 0.5f : 1f) * (QualityLadder.IsOn(QualityFeature.Vegetation) ? 1f : 0.7f);
            nature.Utc = Sky != null ? Sky.Utc : System.DateTime.UtcNow;
            nature.Update(FloatingOrigin.ToUtm(cameraPos), FloatingOrigin.ToUtm(carPos), OsloTime.ToLocal(Sky != null ? Sky.Utc : System.DateTime.UtcNow), Sky != null ? Sky.Weather : default);
            PrecipitationView.Spray = nature.Spray;
            if (audio != null) audio.FallRoar = world.CameraInTube ? 0f : nature.Loud;
            FrameProbe.Stop("nature.update", t0);
        }

        void DisposeNature()
        {
            nature?.Dispose(); nature = null;
            PrecipitationView.Spray = 0f;
            if (audio != null) audio.FallRoar = 0f;
        }

        /// <summary>The nature sites' layer (review shots, tests); null when off.</summary>
        public NatureLayer Nature => nature;
    }
}
