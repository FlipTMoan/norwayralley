using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.Vehicle;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// Sand and dirt on the roads (Core/RoadGrit has the rule): once a second the season's part of it for the car's place - the sand the winter left, how long ago it
    /// snowed - goes to Rally/Road and Rally/Roadside as <c>_RoadGrit</c> (x the sand there was, 0 before the spring; y how dirty the snow is; z 1 = on), and
    /// <see cref="GritAt"/> answers the wheels (CarController's grip, CarPowder's dust). The other cars near raise dust too (<see cref="DustTrails"/>). Link <c>&amp;sand=0</c>: none
    /// of it (A/B); <c>&amp;snowed=DAYS</c>: the last snowfall held so long ago.
    /// </summary>
    public sealed partial class GameController
    {
        static readonly int RoadGritId = Shader.PropertyToID("_RoadGrit"), RoadRimId = Shader.PropertyToID("_RoadRim");
        /// <summary>Sand and dirt on the roads (link <c>&amp;sand=0</c> off, A/B).</summary>
        public static bool RoadSand = true;
        /// <summary>The last snowfall held so many days back (link, PreviewShots); null: by the weather and RoadGrit.SinceSnow.</summary>
        public static float? SnowedHeld;
        bool sandAsked;
        float nextGrit, gritHad, gritDays = -365f, gritDirt, gritGrade, trackGrit;
        float4 gritShown;
        /// <summary>The sand in the wheel tracks under the player (the AI drivers get the same).</summary>
        public float TrackGrit => trackGrit;

        /// <summary>Every frame (UpdateRoadside).</summary>
        void UpdateGrit(float3 p)
        {
            if (!sandAsked)
            {
                sandAsked = true;
                string query = BrowserDom.UrlParams();
                if (query.Contains("sand=0")) RoadSand = false;
                SnowedHeld = RoadGrit.FromQuery(query) ?? SnowedHeld;
            }
            if (Time.unscaledTime >= nextGrit && winterDate != default)
            {
                nextGrit = Time.unscaledTime + 1f;
                gritHad = RoadGrit.Had(winterLat, winterHeight, winterCoast);
                gritDays = RoadGrit.DaysSinceMelt(winterDate, winterLat, winterHeight, winterCoast);
                float since = SnowedHeld ?? RoadGrit.SinceSnow(winterDate, FloatingOrigin.ToUtm(p), winterHeight, winterCoast);
                gritDirt = RoadGrit.Dirt(since) * (1f - math.saturate(freshSnow));
                gritGrade = 0f;
                if (world != null && roads != null && car != null && world.RoadUnder(p.xz, 12, out var h))
                {
                    float was = world.ReferenceY; world.ReferenceY = p.y;
                    var t = (float2)h.Tangent * 6f;
                    gritGrade = (world.HeightAt(p.xz + t) - world.HeightAt(p.xz - t)) / 12f;
                    world.ReferenceY = was;
                }
                trackGrit = car != null ? GritHere(p.xz, p.y, true) : 0f;
            }
            var target = RoadSand ? new float4(gritDays > -365f ? gritHad : 0f, gritDirt, 1f, 0f) : float4.zero;
            float k = math.saturate(Time.unscaledDeltaTime * 0.7f);
            gritShown = roadWinterSet && gritShown.z == target.z ? math.lerp(gritShown, target, k) : target;
            Shader.SetGlobalVector(RoadGritId, (Vector4)gritShown);
            // Where the fine terrain is not in (phones; much of the north), the coarse ground is carved some 0.4 m under every road's edge: no ragged rim to see through ("Road hanging air", Gamvik 2026-12-26).
            Shader.SetGlobalFloat(RoadRimId, world != null && Rally.Roads.RibbonMesh.CloseEnds ? 1f - world.FineCover(FloatingOrigin.ToUtm(p)) : 0f);
        }

        /// <summary>The sand under a wheel of the player's car 0..1 (CarController.GritAt).</summary>
        float GritAt(float2 xz) => car == null ? 0f : GritHere(xz, car.State.Pos.y, false);

        /// <summary>The sand on the road at a point (RoadGrit): the winter's on snow and ice, else what the spring has left; none in tunnels, off the road and on gravel in summer dress.</summary>
        float GritHere(float2 xz, float y, bool inTrack)
        {
            bool snowy = winter != WinterRoad.Bare;
            if (!RoadSand || world == null || roads == null || !snowy && (gritDays < -10f || gritDays > RoadGrit.SweepLast + 3f || gritHad <= 0f)) return 0f;
            float was = world.ReferenceY; world.ReferenceY = y;
            bool on = world.RoadUnder(xz, 12, out var h);
            world.ReferenceY = was;
            if (!on || h.Tunnel || h.Distance > h.Half + 0.3) return 0f;
            float d = (float)h.Distance, junction = roads.JunctionSurfaceAt(FloatingOrigin.ToUtm(xz), out _, out _) ? 1f : 0f;
            float track = inTrack ? 1f : junction > 0f ? 0f : RoadGrit.Track(d, h.Half);
            if (snowy) return RoadGrit.Sanded(track, junction, gritGrade, gritDirt);
            if (h.Surface != Surface.Asphalt) return 0f;   // gravel is loose already
            string kind = roads.KindOf(h.Id);
            var cls = kind == null ? WinterClass.DkC : WinterRoads.ClassFor(kind, true, winterLat, y);
            return gritHad * RoadGrit.Left(gritDays, RoadGrit.SweepDays(roads.Kerbed(h.Id), cls))
                 * RoadGrit.Across(track, inTrack ? 0f : RoadGrit.Edge(d, h.Half), junction, gritGrade, cls == WinterClass.DkA || cls == WinterClass.DkB, false);
        }

        // ---- the other cars' dust ----
        const float OtherDustM = 110f;
        const int OtherDustCars = 6, OtherDustCarsPhone = 2;
        DustTrails otherDust;
        readonly float[] otherDue = new float[TrafficDue + 8];
        const int TrafficDue = Rally.Traffic.TrafficSim.Capacity;
        readonly System.Collections.Generic.List<(float d, int i)> otherNear = new System.Collections.Generic.List<(float, int)>();

        /// <summary>Every frame after the traffic and the opponents: dust behind the nearest of them on dry gravel and sanded asphalt.</summary>
        void UpdateOtherDust(float dt)
        {
            bool dry = roadWeather.x < 0.5f && winter == WinterRoad.Bare;
            if (car == null || world == null || !dry || (trafficSim == null && race == null)) return;
            float3 me = car.State.Pos;
            otherNear.Clear();
            if (trafficSim != null)
                for (int i = 0; i < trafficSim.Cars.Length; i++)
                {
                    if (!trafficSim.Cars[i].Alive || trafficSim.Cars[i].V < 5f) continue;
                    trafficSim.Pose(i, out var p, out _, out _);
                    float d = math.distance(FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y)), me.xz);
                    if (d < OtherDustM) otherNear.Add((d, i));
                }
            if (race != null)
                for (int i = 0; i < race.Cars.Length && i < 8; i++)
                    if (!race.Cars[i].Out && race.Cars[i].State.Speed > 5f && math.distance(race.Cars[i].State.Pos.xz, me.xz) is float d && d < OtherDustM) otherNear.Add((d, TrafficDue + i));
            if (otherNear.Count == 0) return;
            otherNear.Sort((a, b) => a.d.CompareTo(b.d));
            for (int n = 0; n < otherNear.Count && n < (nearDetail || !QualityLadder.IsOn(QualityFeature.FullTraffic) ? OtherDustCarsPhone : OtherDustCars); n++)
            {
                int i = otherNear[n].i;
                float3 at; float2 vel; float back, half;
                var s = default(Rally.Vehicle.CarState);
                if (i < TrafficDue)
                {
                    ref var c = ref trafficSim.Cars[i];
                    trafficSim.Pose(i, out var p, out var t, out float y);
                    var type = Rally.Traffic.VehicleSheet.All[c.Type];
                    var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                    at = new float3(xz.x, Rally.Traffic.TrafficView.RoadTop(y), xz.y); vel = (float2)t * c.V; back = type.Length * 0.5f - type.RearOverhang; half = type.Width * 0.4f;
                }
                else { ref readonly var o = ref race.Cars[i - TrafficDue].State; at = o.Pos; vel = CarSim.Forward(o.Yaw) * o.Speed; back = 1.3f; half = 0.7f; }
                s.Speed = s.VF = math.length(vel); s.Grounded = s.OnRoad = true;
                float was = world.ReferenceY; world.ReferenceY = at.y;
                bool on = world.RoadUnder(at.xz, 12, out var h);
                world.ReferenceY = was;
                if (!on || h.Tunnel) continue;
                s.SurfaceKind = h.Surface;
                var look = CarPowder.Look(s, 0f, 0f, roadWeather.x, roadTempC, h.Surface == Surface.Asphalt ? GritHere(at.xz + CarSim.Right(math.atan2(vel.x, vel.y)) * half, at.y, false) : 0f);
                if (look.Kind != CarPowder.Kind.Dust) { otherDue[i] = 0f; continue; }
                if (otherDust == null)
                {
                    if (CarPowder.PowderMaterial == null) return;
                    otherDust = new DustTrails(transform, CarPowder.PowderMaterial, nearDetail ? DustTrails.Max / 3 : DustTrails.Max);
                }
                var fwd = math.normalizesafe(vel);
                otherDust.Emit(at - new float3(fwd.x, 0f, fwd.y) * back, vel, half, look, dt, ref otherDue[i]);
            }
        }

        void DisposeOtherDust() { otherDust?.Dispose(); otherDust = null; }
    }
}
