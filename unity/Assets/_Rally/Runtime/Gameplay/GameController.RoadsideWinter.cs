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
        static readonly int RoadWinterId = Shader.PropertyToID("_RoadWinter"), RoadWeatherId = Shader.PropertyToID("_RoadWeather"), RoadLookId = Shader.PropertyToID("_RoadLook"), RoadWaterId = Shader.PropertyToID("_RoadWater");
        /// <summary>Rally/Road's look of 2026-12-26 (roughness, sun highlight, sky and land in the wet); false: the plain one before it (link <c>&amp;roadlook=0</c>, A/B).</summary>
        public static bool RoadLook = true;
        /// <summary>The road held this wet: the film and how full its puddles are, 0..1 (link <c>&amp;wet=FILM[,PUDDLES]</c>, PreviewShots -previewRoadLook); null: by the weather.</summary>
        public static (float film, float puddles)? WetHeld;
        RoadsideWinterLayer roadside;
        float4 roadWinter, roadWinterTarget, roadWeather, roadWeatherTarget;
        bool roadWinterSet, wetQueryRead;
        float rainWet, freshSnow, nextRoadside, puddles, roadTempC = float.NaN;

        RoadsideWinterLayer Roadside => roadside ??= new RoadsideWinterLayer(
            p => world.HeightAt(FloatingOrigin.ToWorldXZ(p)),
            OnOtherRoad,
            (b, list) => lights?.PostsIn(b, list),
            OnDrivable, OwnFlat);

        /// <summary>The flat half width of <paramref name="way"/>'s band in the road network at a centre-line point (0 when another road is nearer):
        /// the bank stands outside it.</summary>
        float OwnFlat(double2 p, long way)
            => roads != null && roads.Nearest(new Utm33(p.x, p.y), 3, RoadLayer.Ground, out var g) && g.Id == way ? RoadConstants.FlatHalf(g.Half) : 0f;

        /// <summary>A bank point on something the car drives on (rule 2026-12-15, car never under drawn snow), 0 if not, else why: 1 another
        /// road's flat band (road and shoulder) or within <see cref="BankRoadMargin"/> of it, 2 its own road <paramref name="way"/> again,
        /// well inside the band (a hairpin's other leg; 2026-12-16: its own band's edge on a bend or a width change no longer counts, the
        /// banks broke there), 3 a junction's drawn surface or a car park, 4 a bridge deck.</summary>
        int OnDrivable(double2 p, long way)
        {
            if (roads == null) return 0;
            var at = new Utm33(p.x, p.y);
            if (roads.Nearest(at, 30, RoadLayer.Ground, out var g))
            {
                if (g.Id != way) { if (g.Distance < RoadConstants.FlatHalf(g.Half) + BankRoadMargin) return 1; }
                else if (g.Distance < RoadConstants.FlatHalf(g.Half) - OwnOverlap) return 2;
                else if (roads.Nearest(at, 30, RoadLayer.Ground, way, out var o) && o.Distance < RoadConstants.FlatHalf(o.Half) + BankRoadMargin) return 1;
            }
            if (roads.JunctionSurfaceAt(at, out _, out _)) return 3;
            return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half) + BankRoadMargin ? 4 : 0;
        }
        /// <summary>Its own road counts only this far inside its band (m), not on its edge (0.5 m let the bank onto the inside of tight bends).</summary>
        const float OwnOverlap = 0.05f;
        const float BankRoadMargin = 0.1f;   // (the bank's inner foot stands 0.15 m out: its own road never flags it)

        /// <summary>A pole's foot inside another road's flat band, on a junction's drawn surface (mouth, fillets) or on a bridge deck (its own road's band ends short of it).</summary>
        bool OnOtherRoad(double2 p)
        {
            if (roads == null) return false;
            var at = new Utm33(p.x, p.y);
            // Its own road's band ends just short of the foot (0–0.2 m: the pole stands at the shoulder's edge), so a band reaching past
            // the foot is another road's (2026-12-15: was 0.3 m past, which left feet up to 0.3 m inside another road's shoulder).
            if (roads.Nearest(at, 30, RoadLayer.Ground, out var g) && g.Distance < RoadConstants.FlatHalf(g.Half) - 0.05) return true;
            if (roads.JunctionSurfaceAt(at, out _, out _)) return true;   // a junction's drawn mouth or fillet: no pole on it
            return roads.BridgeSegmentCount > 0 && roads.Nearest(at, 30, RoadLayer.Deck, out var d) && d.Distance < RoadConstants.DeckHalf(d.Half) + 0.3;
        }

        /// <summary>
        /// The winter maintenance class of the road under <paramref name="p"/> (WinterRoads.ClassFor by its OSM class and surface, R610 §9.3), so the
        /// grip, the HUD's road word and Rally/Road's look agree: a salted main road is BARE where a small road beside it is PACKED SNOW. With no
        /// road near or its class unknown: DkC (the date-and-place model alone, as before).
        /// </summary>
        WinterClass WinterClassAt(float3 p, double lat) => WinterClassOf(world, roads, p, lat);

        /// <summary>A/B (PreviewShots -previewBrakeOff): false asks the ground layer alone, as before 2026-12-17. Always true in the game.</summary>
        public static bool LayeredWinterClass = true;

        /// <summary>
        /// The winter maintenance class of the road a car at <paramref name="p"/> (world, its body height) is on: the deck it is up on, the tube
        /// it drives in, else the road on the ground within 15 m (TileWorld.RoadUnder at the car's height); DkC where there is none. Asked of the
        /// ground layer alone, every bridge deck and tunnel answered DkC whatever its road (owner 2026-12-17, Knarrlagsundet bru: "the car only
        /// goes forward even if I press the brake"): a salted E6 or E39 (DkA, bare) turned to snow or ice on each bridge and in each tunnel.
        /// </summary>
        public static WinterClass WinterClassOf(TileWorld world, RoadGraph roads, float3 p, double lat)
        {
            if (roads == null) return WinterClass.DkC;
            RoadHit hit; bool found;
            if (world != null && LayeredWinterClass)
            {
                float was = world.ReferenceY;
                world.ReferenceY = p.y;
                found = world.RoadUnder(p.xz, 15, out hit);
                world.ReferenceY = was;
            }
            else found = roads.Nearest(FloatingOrigin.ToUtm(p), 15, RoadLayer.Ground, out hit);
            if (!found) return WinterClass.DkC;
            string kind = roads.KindOf(hit.Id);
            return kind == null ? WinterClass.DkC : WinterRoads.ClassFor(kind, hit.Surface == Surface.Asphalt, lat, p.y);
        }

        /// <summary>BuildRibbon: the tile's poles and bank stations from the runs its ribbon was made of (drawn later, near the car).</summary>
        void SetRoadside(TileKey key, GameObject ribbon, List<RoadPolyline> lines, Func<double2, int> zoneKmh)
        {
            if (world == null || ribbon == null) return;
            var b = key.Bounds;
            Roadside.SetTile(key, ribbon.transform, lines, zoneKmh, world.TreeLineAt(new Utm33((b.MinE + b.MaxE) / 2, (b.MinN + b.MaxN) / 2)));
            Roadside.Invalidate(key);   // the neighbours' banks and poles again, now with this tile's junctions and car parks
        }

        /// <summary>
        /// The start is loading its roads: each neighbour tile that comes in has the banks and poles built again (<see cref="RoadsideWinterLayer.Invalidate"/>),
        /// 3.9 s of a 22 s winter start (2026-12-24). They are built once, when the roads round the start are in (LoadWorld).
        /// </summary>
        bool roadsideWaits;

        /// <summary>Every frame (Update, after the lights): the season once a second, the eased globals, the nearest pole or bank mesh.</summary>
        void UpdateRoadside(float3 carPos)
        {
            if (Time.unscaledTime >= nextRoadside && winterDate != default)
            {
                float dt = nextRoadside > 0 ? math.min(Time.unscaledTime - nextRoadside + 1f, 5f) : 1f;
                nextRoadside = Time.unscaledTime + 1f;
                var w = Sky != null ? Sky.Weather : default;
                bool aboveZero = float.IsNaN(w.TempC) || w.TempC > 0.5f;
                float rain = aboveZero ? w.PrecipMmH : 0f;
                float tempC = Sky != null ? Sky.WeatherTarget.TempC : float.NaN;   // (the eased weather keeps an old temperature when the new one has none)
                roadTempC = !float.IsNaN(tempC) ? tempC : rain > 0f ? 8f : GroundFog.ClimateTempC(winterDate.DayOfYear, 14f, winterLat) - 0.0065f * winterHeight;   // no forecast: the season's
                rainWet = CarPowder.Wetness(rainWet, rain, dt);
                // A stage that starts in the rain: it has rained for a while (else a dry road, and ten minutes to the puddles).
                if (!roadWinterSet && rain >= 0.1f) { rainWet = 1f; puddles = RoadWater.Fill(0f, rain, roadTempC, 600f); }
                puddles = RoadWater.Fill(puddles, rain, roadTempC, dt);
                if (!wetQueryRead)
                {
                    wetQueryRead = true; WetHeld = RoadsideWinter.WetFromQuery(BrowserDom.UrlParams());
                    foreach (var part in BrowserDom.UrlParams().TrimStart('?').Split('&'))   // debug: &roaddbg=N switches Rally/Road's parts off (Road.shader _RoadDebug)
                        if (part.StartsWith("roaddbg=", StringComparison.Ordinal) && int.TryParse(part.Substring(8), out int dbg)) Shader.SetGlobalFloat("_RoadDebug", dbg);
                    if (BrowserDom.UrlParams().Contains("roadlook=0")) RoadLook = false;
                }
                bool snowing = !aboveZero && w.PrecipMmH >= 0.1f;
                if (!roadWinterSet && snowing) freshSnow = 1f;   // a stage that starts in the snow: it has fallen for a while
                freshSnow = math.lerp(freshSnow, snowing ? 1f : 0f, 1f - math.exp(-dt / (snowing ? 120f : 1800f)));
                float ground = SnowCover.Ground(winterDate, winterLat, winterHeight, winterCoast);
                float road = WinterRoads.SnowCover(winterDate, winterLat, winterHeight, winterCoast);
                roadWeatherTarget = new float4(WetHeld?.film ?? math.max(rainWet, NatureSpray), freshSnow, RoadsideWinter.Thaw(ground, road, w.TempC), winterLat < 65.0 ? 1f : 0f);
                roadWinterTarget = RoadsideWinter.RoadShaderParams(winterDate, winterLat, winterCoast);
                if (!roadWinterSet) { roadWinterSet = true; roadWinter = roadWinterTarget; roadWeather = roadWeatherTarget; }
                Roadside.SetSeason(RoadsideWinter.PoleSeason(winterDate, ground), SnowCover.ShaderParams(winterDate, winterLat, winterCoast));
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
            {
                var w = Sky != null ? Sky.Weather : default;
                float ice = RoadWater.Frozen(roadTempC);
                Shader.SetGlobalVector(RoadWaterId, new Vector4(WetHeld?.puddles ?? puddles, ice > 0f ? 0f : math.saturate(w.PrecipMmH / 3f), ice, 0f));
            }
            // y: the land, clouds, lamps and drop rings in the wet road; phones and QUALITY without the water reflection keep the cheap terms (the sky).
            Shader.SetGlobalVector(RoadLookId, new Vector4(RoadLook ? 1f : 0f, !nearDetail && QualityLadder.IsOn(QualityFeature.WaterMirror) ? 1f : 0f, 0f, 0f));
            UpdateGrit(carPos);   // GameController.RoadGrit.cs
            if (!roadsideWaits) roadside?.Update(FloatingOrigin.ToUtm(carPos));
            if (car != null && roadside != null)
            {
                ref var cs = ref car.State; var cu = FloatingOrigin.ToUtm(cs.Pos.xz); var size = car.Spec.BodySize;
                roadside.Bend(new PoleBend.Body { At = new double2(cu.E, cu.N), Yaw = cs.Yaw, HalfLength = size.z * 0.5f + 0.1f, HalfWidth = size.x * 0.5f + 0.05f, Way = cs.VF >= -0.2f ? 1f : -1f }, Time.deltaTime);
            }
            SetPoleBeam();
        }

        static readonly int PoleLampId = Shader.PropertyToID("_PoleLamp"), PoleBeamId = Shader.PropertyToID("_PoleBeam"), PoleConeId = Shader.PropertyToID("_PoleCone");
        CarEffects poleLamps;
        /// <summary>How far the snow poles' reflectors shine back in clear weather (m), high and dipped beam (owner 2026-12-15: up to 400 m).</summary>
        public const float PoleReachHigh = 400f, PoleReachDipped = 160f;

        /// <summary>Every frame: the headlights for Rally/PoleGlow (the poles' retro-reflective bands) - lamps' midpoint, axis, reach, cone.
        /// Snowfall and rain shorten the reach (fog is the shader's own); off with the lamps.</summary>
        void SetPoleBeam()
        {
            if (car == null) { Shader.SetGlobalVector(PoleLampId, Vector4.zero); return; }
            if (poleLamps == null || poleLamps.gameObject != car.gameObject) poleLamps = car.GetComponent<CarEffects>();
            Light a = poleLamps != null ? poleLamps.HeadlightL : null, b = poleLamps != null ? poleLamps.HeadlightR : null;
            bool la = a != null && a.enabled, lb = b != null && b.enabled;
            if (!la && !lb) { Shader.SetGlobalVector(PoleLampId, Vector4.zero); return; }
            var lamp = la ? a : b;
            Vector3 pos = la && lb ? (a.transform.position + b.transform.position) * 0.5f : lamp.transform.position;
            bool high = lamp.range > (HeadlightBeam.High.Range + HeadlightBeam.Dipped.Range) * 0.5f;
            var beam = high ? HeadlightBeam.High : HeadlightBeam.Dipped;
            var w = Sky != null ? Sky.Weather : default;
            float precip = float.IsNaN(w.PrecipMmH) ? 0f : math.max(w.PrecipMmH, 0f);
            float reach = (high ? PoleReachHigh : PoleReachDipped) / (1f + 0.6f * precip);
            // The axis without the toe (both lamps), pitched as the beam.
            var fwd = Quaternion.AngleAxis(beam.Pitch, car.transform.right) * car.transform.forward;
            Shader.SetGlobalVector(PoleLampId, new Vector4(pos.x, pos.y, pos.z, la && lb ? 1f : 0.6f));
            Shader.SetGlobalVector(PoleBeamId, new Vector4(fwd.x, fwd.y, fwd.z, reach));
            Shader.SetGlobalVector(PoleConeId, new Vector4(math.cos(math.radians(beam.SpotAngle * 0.5f)), math.cos(math.radians(beam.InnerAngle * 0.5f)), HeadlightBeam.CutParam, 0));
        }
    }
}
