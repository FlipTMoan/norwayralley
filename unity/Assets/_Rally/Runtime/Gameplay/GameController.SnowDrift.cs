using System;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Drifting snow (tasks/plan_20261230_drifting_snow.md): once a second how loose the snow is and how open the land lies at the car
    /// (Core/SnowDrift), eased over some seconds; every frame the wind, the gust field's drift and the strength for World/Shaders/SnowDrift.hlsl.
    /// The snow cover itself is judged per pixel by height, as the ground's. Link <c>&amp;drift=0</c> switches it off (A/B).
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int DriftId = Shader.PropertyToID("_DriftSnow"), DriftWindId = Shader.PropertyToID("_DriftSnowWind"), DriftOffId = Shader.PropertyToID("_DriftSnowOff"),
            DriftOriginId = Shader.PropertyToID("_VergeOrigin");
        /// <summary>Off for a comparison (the link's <c>&amp;drift=0</c>, tests).</summary>
        public static bool SnowDriftOn = true;
        bool driftAsked;
        float nextDrift, driftShown, driftTarget, driftSince;

        /// <summary>Every frame after the wind (UpdateVegetationFrame): <paramref name="to"/> is the way it blows.</summary>
        void UpdateSnowDrift(float2 to)
        {
            if (!driftAsked) { driftAsked = true; if (BrowserDom.UrlParams().Contains("drift=0")) SnowDriftOn = false; }
            if (Time.unscaledTime >= nextDrift && winterDate != default)
            {
                nextDrift = Time.unscaledTime + 1f;
                var p = car != null ? car.State.Pos : float3.zero; var at = FloatingOrigin.ToUtm(p);
                var w = Sky != null ? Sky.Weather : default;
                driftSince = math.lerp(SnowedHeld ?? RoadGrit.SinceSnow(winterDate, at, winterHeight, winterCoast), 0f, math.saturate(freshSnow));
                float crown = world?.CoverAt(at)?.DensityAt(at) ?? 0f;
                bool town = world != null && roads != null && world.RoadUnder(p.xz, 12, out var h) && roads.Kerbed(h.Id);
                float rain = w.PrecipMmH > 0f && Precipitation.Kind(w) == PrecipKind.Rain ? w.PrecipMmH : 0f;
                driftTarget = SnowDriftOn && Sky != null && !Sky.Sheltered && SnowCover.CoverFromParams(snowSeason, winterHeight + 600f) > 0f
                    ? SnowDrift.Strength(math.max(windNow, float.IsNaN(w.WindMs) ? 3f : w.WindMs), driftSince, w.TempC, rain, SnowDrift.Open(crown, town)) : 0f;
            }
            driftShown = math.abs(driftTarget - driftShown) < 2e-3f ? driftTarget : math.lerp(driftShown, driftTarget, math.saturate(Time.unscaledDeltaTime * 0.5f));
            var edge = SnowDrift.Threshold(driftSince);
            var o = Shader.GetGlobalVector(DriftOriginId); var off = new float2(o.x, o.y) - windDrift; const float period = 8192f;
            off -= math.floor(off / period) * period;
            Shader.SetGlobalVector(DriftId, new Vector4(driftShown, to.x, to.y, QualityLadder.SnowLite(QualityLadder.Current) > 0.5f || BrowserDom.TouchUi() ? 0f : 1f));
            Shader.SetGlobalVector(DriftWindId, new Vector4(windNow, edge.x, edge.y, 0f));
            Shader.SetGlobalVector(DriftOffId, new Vector4(off.x, off.y, 0f, 0f));
            if (Sky == null || driftShown <= 0f && veil == null) return;
            if (veil == null) { veil = Sky.gameObject.AddComponent<SnowVeilView>(); veil.Ground = VeilGround; }
            bool lite = QualityLadder.SnowLite(QualityLadder.Current) > 0.5f || BrowserDom.TouchUi();
            var origin = FloatingOrigin.ToUtm(float3.zero);
            // The veil stands higher than the streamers on the ground and needs more wind; phones draw a third of it, slow machines none.
            veil.Draw(driftShown <= 0.004f || Sky.Sheltered || !QualityLadder.IsOn(QualityFeature.FullResolution) ? 0f : lite ? 0.33f : 1f, new Vector2(to.x, to.y), windNow, origin.E, origin.N);
        }

        SnowVeilView veil;

        /// <summary>The ground the car would drive on at a scene point, the deck it is on rather than the road below; NaN before the square is there.</summary>
        float VeilGround(float x, float z)
        {
            var at = new float2(x, z);
            if (world == null || !world.IsLoaded(at)) return float.NaN;
            float was = world.ReferenceY; if (car != null) world.ReferenceY = car.State.Pos.y;
            float h = world.HeightAt(at); world.ReferenceY = was; return h;
        }

        /// <summary>The debug window's line.</summary>
        string DescribeSnowDrift() => FormattableString.Invariant($"drifting snow: {driftShown:0.00} (wind {windNow:0.0} m/s, runs from {SnowDrift.Threshold(driftSince).x:0.0} in gusts, {driftSince:0.0} days since snow)");
    }
}
