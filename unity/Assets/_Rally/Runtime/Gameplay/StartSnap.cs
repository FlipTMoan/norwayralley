using Rally.Core;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Gameplay
{
    /// <summary>
    /// Where a free-drive or <c>&amp;at=</c> start goes (owner 2026-12-14: "start at closest road, not inside houses and other
    /// structures", tasks/plan_20261214_start_here.md): the nearest road a car may use (<see cref="RoadGraph.NearestCarRoad"/>), on
    /// the ground, a bridge deck or in a tunnel (<see cref="LocatedStart.PickLayer"/>), in the right-hand lane facing along it
    /// (<see cref="Recovery.Pose"/>). Houses, posts, trees, rails and walls on the spot are CarController.Place's job afterwards.
    /// </summary>
    public static class StartSnap
    {
        /// <summary>
        /// The start nearest <paramref name="p"/> within <paramref name="radius"/> m of the loaded roads: <paramref name="pos"/> (EPSG:25833)
        /// and <paramref name="yaw"/> (CarSim's sense), facing along the way unless <paramref name="guide"/> (east, north; zero: none)
        /// says the other direction, or (no guide) out of a blind alley (<see cref="RoadGraph.WayOut"/>); <paramref name="hit"/> the road taken. False when no car road is that near.
        /// </summary>
        public const float LevelMargin = 1f;

        /// <summary>
        /// The height of the road a car put at <paramref name="p"/> stands on where a tube runs under a road on the ground (owner 2026-12-20,
        /// Tåsentunnelen: a drive link onto Bergrådveien started the car on the tube floor under it): the car road on the ground whose flat
        /// band (+ <see cref="LevelMargin"/>) holds the point; else NaN, the ground's own answer (a tube floor in a tube, decks as before).
        /// </summary>
        public static float Level(RoadGraph roads, Utm33 p)
            => roads != null && roads.TunnelSegmentCount > 0 && roads.NearestCarRoad(p, 16, RoadLayer.Ground, out var g) ? TubeCover.Level(roads, p, g, LevelMargin) : float.NaN;

        /// <summary>The right-hand lane of the road a route starts on, going the route's <paramref name="way"/>; false when the nearest road is not that one (a crossing street, over 5 m off).</summary>
        public static bool InLane(RoadGraph roads, Utm33 start, double2 way, out double2 pos, out float yaw)
            => Find(roads, start, 5, way, out pos, out yaw, out _) && math.dot(new double2(math.sin(yaw), math.cos(yaw)), math.normalizesafe(way)) > 0.9;

        public static bool Find(RoadGraph roads, Utm33 p, double radius, double2 guide, out double2 pos, out float yaw, out RoadHit hit)
        {
            pos = default; yaw = 0f; hit = default;
            if (roads == null) return false;
            RoadHit gh = default, dh = default, th = default;
            bool g = roads.NearestCarRoad(p, radius, RoadLayer.Ground, out gh);
            bool d = roads.BridgeSegmentCount > 0 && roads.NearestCarRoad(p, radius, RoadLayer.Deck, out dh);
            bool t = roads.TunnelSegmentCount > 0 && roads.NearestCarRoad(p, radius, RoadLayer.Tunnel, out th);
            int layer = LocatedStart.PickLayer(g ? gh.Distance : double.PositiveInfinity, d ? dh.Distance : double.PositiveInfinity, t ? th.Distance : double.PositiveInfinity);
            if (layer < 0) return false;
            hit = layer == 0 ? gh : layer == 1 ? dh : th;
            if (math.lengthsq(guide) == 0) guide = roads.WayOut(new Utm33(hit.Point.x, hit.Point.y), hit.Id);   // not nose first into a blind alley
            var (at, dir) = Recovery.Pose(hit.Point, hit.Tangent, hit.Half, guide);
            pos = at; yaw = Recovery.Yaw(dir);
            return true;
        }
    }
}
