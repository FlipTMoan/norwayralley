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
            DriftOriginId = Shader.PropertyToID("_VergeOrigin"), DriftHashId = Shader.PropertyToID("_DriftHash");
        /// <summary>Off for a comparison (the link's <c>&amp;drift=0</c>, tests).</summary>
        public static bool SnowDriftOn = true;
        bool driftAsked, veilOff;   // veilOff: &drift=ground, the streamers without the veil (A/B)
        float nextDrift, driftShown, driftTarget, driftSince;
        float2 driftDir = new float2(1f, 0f); bool driftDirSet; double driftRun;

        /// <summary>Every frame after the wind (UpdateVegetationFrame): <paramref name="to"/> is the way it blows.</summary>
        void UpdateSnowDrift(float2 to)
        {
            if (!driftAsked) { driftAsked = true; if (BrowserDom.UrlParams().Contains("drift=0")) SnowDriftOn = false; if (BrowserDom.UrlParams().Contains("drift=ground")) veilOff = true; }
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
            float aim = driftDirSet && math.dot(driftDir, to) < 0.94f ? 0f : driftTarget;
            driftShown = math.abs(aim - driftShown) < 2e-3f ? aim : math.lerp(driftShown, aim, math.saturate(Time.unscaledDeltaTime * 0.5f));
            var edge = SnowDrift.Threshold(driftSince);
            // The threads' frame turns only when the wind has: the old ones fade out first (their strength is eased to 0), then the new way counts.
            bool turned = math.dot(driftDir, to) < 0.94f;   // some 20 degrees
            if (!driftDirSet || turned && driftShown <= 0.01f) { driftDir = to; driftDirSet = true; turned = false; }
            driftRun = (driftRun + windNow * 0.85 * math.min(Time.deltaTime, 0.1f)) % 8192.0;
            var o = Shader.GetGlobalVector(DriftOriginId); var gusts = new float2(o.x, o.y) - windDrift; const float period = 8192f;
            gusts -= math.floor(gusts / period) * period;
            var org = FloatingOrigin.ToUtm(float3.zero);
            static double Wrap(double x) => x - Math.Floor(x / 8192.0) * 8192.0;
            var off = new float2((float)Wrap(org.E * driftDir.x + org.N * driftDir.y - driftRun), (float)Wrap(org.N * driftDir.x - org.E * driftDir.y));
            if (driftShown > 0f && driftHash == null) Shader.SetGlobalTexture(DriftHashId, driftHash = DriftHash());
            Shader.SetGlobalVector(DriftId, new Vector4(driftShown, driftDir.x, driftDir.y, QualityLadder.SnowLite(QualityLadder.Current) > 0.5f || BrowserDom.TouchUi() ? 0f : 1f));
            Shader.SetGlobalVector(DriftWindId, new Vector4(windNow, edge.x, edge.y, 0f));
            Shader.SetGlobalVector(DriftOffId, new Vector4(off.x, off.y, gusts.x, gusts.y));
            if (Sky == null || veilOff || driftShown <= 0f && veil == null) return;
            if (veil == null) { veil = Sky.gameObject.AddComponent<SnowVeilView>(); veil.Ground = VeilGround; }
            bool lite = QualityLadder.SnowLite(QualityLadder.Current) > 0.5f || BrowserDom.TouchUi();
            var origin = FloatingOrigin.ToUtm(float3.zero);
            // The veil stands higher than the streamers on the ground and needs more wind; phones draw a third of it, slow machines none.
            veil.Draw(driftShown <= 0.004f || Sky.Sheltered || !QualityLadder.IsOn(QualityFeature.FullResolution) ? 0f : lite ? 0.33f : 1f, new Vector2(driftDir.x, driftDir.y), windNow, origin.E, origin.N);
        }

        SnowVeilView veil; Texture2D driftHash;

        /// <summary>The random numbers of SnowDrift.hlsl's noise, 128 × 128 cells: RallySnowHash (SnowSeason.hlsl) of the cell, so the snow runs in the gusts of the trees.</summary>
        static Texture2D DriftHash()
        {
            const int n = 128; var px = new byte[n * n];
            for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
            {
                var p = math.frac(new float3(x, y, x) * 0.1031f); p += math.dot(p, p.yzx + 33.33f);
                px[y * n + x] = (byte)math.round(255f * math.frac((p.x + p.y) * p.z));
            }
            var t = new Texture2D(n, n, TextureFormat.R8, false, true) { name = "DriftHash", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
            t.SetPixelData(px, 0); t.Apply(false, true); return t;
        }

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
