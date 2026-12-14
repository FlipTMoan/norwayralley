using System;
using Rally.Core;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Ground fog (tasks/ground_fog_20261211.md): every frame the weather rule (Core/GroundFog: calm, humid, clear night to
    /// dawn, steam over warm water) decides how much, the field (World/GroundFogField: lakes, bogs, fields, valley floors
    /// around the car) where, and Presentation/GroundFogRender draws it as one full-screen pass. Since 2026-12-14 it forms only on
    /// some nights (seeded by the date and the place), is capped, and is drawn only near the camera by day (the far shore stays clear). The link's <c>&amp;fog=0..1</c>
    /// forces the amount (screenshots, tests). Nothing is built or drawn while the amount is zero, or in a tunnel.
    /// </summary>
    public sealed partial class GameController
    {
        /// <summary>Density at the pool's base per metre at full fog (~600 m visibility inside the thickest patch); the alpha cap and the
        /// reach come from the rule (Core/GroundFog.MaxAlpha, ReachM: lower and shorter in the sun).</summary>
        const float GroundFogDensity = 0.005f;

        static readonly int GroundFogFieldId = Shader.PropertyToID("_GroundFogField"), GroundFogRectId = Shader.PropertyToID("_GroundFogRect"),
            GroundFogAmountId = Shader.PropertyToID("_GroundFogAmount"), GroundFogNoiseId = Shader.PropertyToID("_GroundFogNoise"), GroundFogColorId = Shader.PropertyToID("_GroundFogColor"),
            GroundFogReachId = Shader.PropertyToID("_GroundFogReach");

        GroundFogField groundFogField;
        GroundFogState groundFog;
        float? groundFogForced;
        float groundFogShown, groundFogNext;
        double2 groundFogDrift;

        /// <summary>PlaceWeather: the link's <c>&amp;fog=</c> (kept for the visit until another link sets or clears it).</summary>
        void PlaceGroundFog(string query)
        {
            groundFogForced = GroundFog.ForcedByQuery(query);
            if (groundFogForced != null) RallyLog.Info(FormattableString.Invariant($"ground fog: forced to {groundFogForced.Value:0.00} by the link"));
        }

        /// <summary>Every frame (UpdateWinter): the amount (weather twice a second, eased), the field in steps, the shader globals.</summary>
        void UpdateGroundFog()
        {
            if (Sky == null || world == null) { GroundFogRender.Active = false; return; }
            if (Time.unscaledTime >= groundFogNext)
            {
                groundFogNext = Time.unscaledTime + 0.5f;
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(car != null ? car.State.Pos : float3.zero));
                // Seeded by the date and the place: most calm clear mornings stay clear (Core/GroundFog.Formed).
                groundFog = groundFogForced != null ? GroundFog.Force(groundFogForced.Value)
                    : GroundFog.Amount(Sky.Weather, (float)Sky.State.Sun.Apparent, Sky.Utc, ll.Lat, ll.Lon);
            }
            float target = world.CameraInTube ? 0f : groundFog.Max;
            Sky.GroundFogNow = groundFog.Land;   // the height fog's low haze keeps at least this share (Core/AirLook.HeightFogThin)
            groundFogShown = Mathf.MoveTowards(groundFogShown, target, Time.unscaledDeltaTime / 3f);   // fades over ~3 s
            bool wanted = groundFogShown > 0.005f;
            float3 pos = car != null ? car.State.Pos : float3.zero;
            if (wanted || target > 0.005f)
            {
                groundFogField ??= new GroundFogField();
                groundFogField.Step(world, pos, Time.unscaledTime);
            }
            bool active = wanted && groundFogField != null && groundFogField.Ready;
            if (active)
            {
                GroundFogRender.Install();
                var w = Sky.Weather;
                var to = WindField.Toward(w.WindFromDeg);
                float ms = float.IsNaN(w.WindMs) ? 1f : math.clamp(w.WindMs * 0.5f, 0.3f, 3f);   // the fog drifts slower than the wind
                groundFogDrift = math.fmod(groundFogDrift + (double2)(to * ms * Time.deltaTime) + 8192.0, 8192.0);
                var o = FloatingOrigin.Origin;
                var f = groundFogField;
                float scale = groundFogShown / math.max(groundFog.Max, 1e-4f);
                Shader.SetGlobalTexture(GroundFogFieldId, f.Texture);
                Shader.SetGlobalVector(GroundFogRectId, new Vector4((float)(f.Min.E - o.E), (float)(f.Min.N - o.N), 1f / GroundFogField.SizeM, f.OriginY));
                Shader.SetGlobalVector(GroundFogAmountId, new Vector4(groundFog.Land * scale, groundFog.Water * scale, GroundFogDensity, groundFog.MaxAlpha));
                Shader.SetGlobalVector(GroundFogReachId, new Vector4(groundFog.ReachM, 0f, 0f, 0f));
                Shader.SetGlobalColor(GroundFogColorId, RenderSettings.fogColor);
                Shader.SetGlobalVector(GroundFogNoiseId, new Vector4((float)Wrap(o.E - groundFogDrift.x), (float)Wrap(o.N - groundFogDrift.y), 0f, 0f));
            }
            GroundFogRender.Active = active;
        }

        static double Wrap(double v) => v - Math.Floor(v / 8192.0) * 8192.0;

        /// <summary>The debug window's line: "ground fog land 62 % water 80 % (calm 1.00 dry 1.00 humid 0.90 clear 1.00 time 0.80 season 0.95 steam 0.40), field …".</summary>
        string GroundFogDebug()
        {
            var g = groundFog;
            string why = g.Forced ? "forced by &fog=" : FormattableString.Invariant(
                $"calm {g.Calm:0.00} dry {g.Dry:0.00} humid {g.Humid:0.00} clear {g.Clear:0.00} time {g.Time:0.00} season {g.Season:0.00} steam {g.Steam:0.00} formed tonight {g.Formed:0.00} reach {g.ReachM:0} m");
            string field = groundFogField == null || !groundFogField.Ready ? "no field"
                : FormattableString.Invariant($"field {groundFogField.TilesUsed} tiles, {groundFogField.BuildMs:0.0} ms in {groundFogField.BuildSteps} steps (longest {groundFogField.StepMaxMs:0.0} ms)");
            return FormattableString.Invariant($"ground fog land {g.Land * 100f:0} % water {g.Water * 100f:0} %, shown {groundFogShown * 100f:0} %{(GroundFogRender.Active ? "" : " (off)")}   {why}   {field}\n");
        }
    }
}
