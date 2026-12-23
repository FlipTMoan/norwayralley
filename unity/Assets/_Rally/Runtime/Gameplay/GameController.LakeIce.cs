using System;
using Rally.Core;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Frozen lakes (tasks/plan_20261211_lake_ice.md): once a second, with the snow season (GameController.Snow), which lakes carry
    /// ice for the scene's date at the car's latitude and coast (Core/LakeIce: the lowest frozen lake level), handed to the world
    /// (TileWorld.SetLakeIce: solid, dry, Ice or SnowyIce under the tyres) and to the water shader (global <c>_LakeIce</c>: x the
    /// same height, y = 1 once set, zw the ice's age, LakeIce.AgeParams: bare the first month, then snow settles; a lake drawn with UV.x = 1 turns to snow and wind-swept ice).
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int LakeIceId = Shader.PropertyToID("_LakeIce");
        float lakeIceFrom = float.NaN;
        float2 lakeIceAge = float.NaN;
        string lakeIceLogged;

        void SetLakeIce(DateTime date, double lat, bool coastal)
        {
            float from = LakeIce.MinFrozenHeight(date, lat, coastal);
            var age = LakeIce.AgeParams(date, lat, coastal);
            world?.SetLakeIce(from, snowSeasonTarget, age);
            if (from.Equals(lakeIceFrom) && age.Equals(lakeIceAge)) return;
            lakeIceFrom = from; lakeIceAge = age;
            Shader.SetGlobalVector(LakeIceId, new Vector4(Mathf.Clamp(from, -1e5f, 1e5f), 1f, age.x, age.y));
            // Logged when it changes by 50 m or more (the latitude moves it a little every second while driving).
            string what = float.IsPositiveInfinity(from) ? "no lake frozen" : float.IsNegativeInfinity(from) || from <= 0f ? "every lake frozen"
                : FormattableString.Invariant($"lakes from {Mathf.Round(from / 50f) * 50f:0} m up frozen");
            if (what == lakeIceLogged) return;
            lakeIceLogged = what;
            RallyLog.Info(FormattableString.Invariant($"lake ice: {what} ({date:yyyy-MM-dd} at {lat:0.00}° N, {(coastal ? "oceanic coast" : "inland")})"));
        }

        float lakeLogAt;
        bool onLakeIce;

        /// <summary>Every frame on a stage (TrackBraking): a log line when the car drives onto or off lake ice, and every 2 s on it (speed, tyres), for browser checks.</summary>
        void TrackLakeIce(in CarState s)
        {
            bool on = CarSim.IsLakeIce(s.SurfaceKind);
            if (on == onLakeIce && (!on || Time.time < lakeLogAt)) return;
            onLakeIce = on; lakeLogAt = Time.time + 2f;
            RallyLog.Info(FormattableString.Invariant($"lake ice: {(on ? "on " + SurfaceName(s, true) : "off the ice")} at {s.SpeedKmh:0} km/h, {WinterRoads.Name(tyres)} tyres, slip {math.degrees(math.atan2(math.abs(s.VR), math.max(0.5f, math.abs(s.VF)))):0}°"));
        }

        /// <summary>The surface under the car for the debug window and the HUD tag: road, lake ice, water or off road.</summary>
        static string SurfaceName(in CarState s, bool upper)
        {
            string name = s.SurfaceKind == Surface.Ice || s.SurfaceKind == Surface.SnowyIce ? LakeIce.Name(s.SurfaceKind == Surface.SnowyIce)
                : s.OnRoad ? (s.SurfaceKind == Surface.Asphalt ? "ASPHALT ROAD" : "GRAVEL ROAD")
                : s.WaterDepth > 0.3f ? "WATER" : "OFF ROAD";
            if (upper) return s.OnRoad ? name.Replace(" ROAD", "") : name;
            return name.ToLowerInvariant();
        }
    }
}
