using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Vehicle;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// The road's look in winter and in the wet (tasks/plan_20261212_roadlook.md): the snow poles and snowbanks of the loaded tiles
    /// (Roads/RoadsideWinterLayer, fed by BuildRibbon) and the globals Rally/Road and Rally/Roadside read:
    /// <c>_RoadWinter</c> (the road's snow window by height and the coast flag, RoadsideWinter.RoadShaderParams: the same model as the
    /// grip's WinterRoads) and <c>_RoadWeather</c> (x rain wetness — CarPowder.Wetness from the scene's precipitation above freezing,
    /// or the link's <c>&amp;wet=</c>; y fresh snow while it snows; z thaw, RoadsideWinter.Thaw; w 1 south of 65° N, where DkA / DkB roads are salted). Worked out once a second with the
    /// winter road (UpdateWinter's date and place) and eased every frame, so a TIME change or a shower changes the road over seconds.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int RoadWinterId = Shader.PropertyToID("_RoadWinter"), RoadWeatherId = Shader.PropertyToID("_RoadWeather");
        RoadsideWinterLayer roadside;
        float4 roadWinter, roadWinterTarget, roadWeather, roadWeatherTarget;
        bool roadWinterSet, wetQueryRead;
        float? wetQuery;
        float rainWet, freshSnow, nextRoadside;

        RoadsideWinterLayer Roadside => roadside ??= new RoadsideWinterLayer(
            p => world.HeightAt(FloatingOrigin.ToWorldXZ(p)),
            OnOtherRoad,
            (b, list) => lights?.PostsIn(b, list));

        /// <summary>A pole's foot inside another road's flat band, on a junction's drawn surface (mouth, fillets) or on a bridge deck (its own road's band ends short of it).</summary>
        bool OnOtherRoad(double2 p)
        {
            if (roads == null) return false;
            var at = new Utm33(p.x, p.y);
            // Its own road's band ends just short of the foot (0–0.2 m: the pole stands at the shoulder's edge), so only a band reaching
            // 0.3 m past the foot is another road's.
            if (roads.Nearest(at, 30, RoadLayer.Ground, out var g) && g.Distance < RoadConstants.FlatHalf(g.Half) - 0.3) return true;
            if (roads.JunctionSurfaceAt(at, out _, out _)) return true;   // a junction's drawn mouth or fillet: no pole on it
            return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half) + 0.3;
        }

        /// <summary>
        /// The winter maintenance class of the road under <paramref name="p"/> (WinterRoads.ClassFor by its OSM class and surface, R610 §9.3), so the
        /// grip, the HUD's road word and Rally/Road's look agree: a salted main road is BARE where a small road beside it is PACKED SNOW. With no
        /// road near or its class unknown: DkC (the date-and-place model alone, as before).
        /// </summary>
        WinterClass WinterClassAt(float3 p, double lat)
        {
            if (roads == null || !roads.Nearest(FloatingOrigin.ToUtm(p), 15, RoadLayer.Ground, out var hit)) return WinterClass.DkC;
            string kind = roads.KindOf(hit.Id);
            return kind == null ? WinterClass.DkC : WinterRoads.ClassFor(kind, hit.Surface == Surface.Asphalt, lat, p.y);
        }

        /// <summary>BuildRibbon: the tile's poles and bank stations from the runs its ribbon was made of (drawn later, near the car).</summary>
        void SetRoadside(TileKey key, GameObject ribbon, List<RoadPolyline> lines, Func<double2, int> zoneKmh)
        {
            if (world == null || ribbon == null) return;
            var b = key.Bounds;
            Roadside.SetTile(key, ribbon.transform, lines, zoneKmh, world.TreeLineAt(new Utm33((b.MinE + b.MaxE) / 2, (b.MinN + b.MaxN) / 2)));
        }

        /// <summary>Every frame (Update, after the lights): the season once a second, the eased globals, the nearest pole or bank mesh.</summary>
        void UpdateRoadside(float3 carPos)
        {
            if (Time.unscaledTime >= nextRoadside && winterDate != default)
            {
                float dt = nextRoadside > 0 ? math.min(Time.unscaledTime - nextRoadside + 1f, 5f) : 1f;
                nextRoadside = Time.unscaledTime + 1f;
                var w = Sky != null ? Sky.Weather : default;
                bool aboveZero = float.IsNaN(w.TempC) || w.TempC > 0.5f;
                rainWet = CarPowder.Wetness(rainWet, aboveZero ? w.PrecipMmH : 0f, dt);
                if (!wetQueryRead)
                {
                    wetQueryRead = true; wetQuery = RoadsideWinter.WetFromQuery(BrowserDom.UrlParams());
                    foreach (var part in BrowserDom.UrlParams().TrimStart('?').Split('&'))   // debug: &roaddbg=N switches Rally/Road's parts off (Road.shader _RoadDebug)
                        if (part.StartsWith("roaddbg=", StringComparison.Ordinal) && int.TryParse(part.Substring(8), out int dbg)) Shader.SetGlobalFloat("_RoadDebug", dbg);
                }
                bool snowing = !aboveZero && w.PrecipMmH >= 0.1f;
                freshSnow = math.lerp(freshSnow, snowing ? 1f : 0f, 1f - math.exp(-dt / (snowing ? 120f : 1800f)));
                float ground = SnowCover.Ground(winterDate, winterLat, winterHeight, winterCoast);
                float road = WinterRoads.SnowCover(winterDate, winterLat, winterHeight, winterCoast);
                roadWeatherTarget = new float4(wetQuery ?? rainWet, freshSnow, RoadsideWinter.Thaw(ground, road, w.TempC), winterLat < 65.0 ? 1f : 0f);
                roadWinterTarget = RoadsideWinter.RoadShaderParams(winterDate, winterLat, winterCoast);
                if (!roadWinterSet) { roadWinterSet = true; roadWinter = roadWinterTarget; roadWeather = roadWeatherTarget; }
                Roadside.SetSeason(RoadsideWinter.PoleSeason(winterDate, winterLat, winterHeight), SnowCover.ShaderParams(winterDate, winterLat, winterCoast));
            }
            if (roadWinterSet)
            {
                float k = math.saturate(Time.unscaledDeltaTime * 0.7f);   // ~3 s, as the ground's snow (GameController.Snow)
                roadWinter = math.cmax(math.abs(roadWinterTarget - roadWinter)) < 1e-3f ? roadWinterTarget : roadWinter + (roadWinterTarget - roadWinter) * k;
                roadWinter.w = roadWinterTarget.w;
                roadWeather = math.cmax(math.abs(roadWeatherTarget - roadWeather)) < 1e-3f ? roadWeatherTarget : roadWeather + (roadWeatherTarget - roadWeather) * k;
                Shader.SetGlobalVector(RoadWinterId, (Vector4)roadWinter);
                Shader.SetGlobalVector(RoadWeatherId, (Vector4)roadWeather);
            }
            roadside?.Update(FloatingOrigin.ToUtm(carPos));
        }
    }
}
