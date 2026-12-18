using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>
    /// The pure rules of the OSM sights (tasks/plan_20261214_osm_features.md): heights, which tall things carry red aviation lights,
    /// which coarse tile draws a sight (each once), near-duplicates, and where a bus stop's sign and shelter or a viewpoint's brown sign
    /// stand beside the road — never on the carriageway or its shoulder.
    /// </summary>
    public static class SightRules
    {
        /// <summary>Heights (m) when OSM has none: a wind turbine's hub, a mast, a tower, a lighthouse.</summary>
        public const float TurbineHub = 80f, MastDefault = 40f, TowerDefault = 25f, LighthouseDefault = 12f;
        /// <summary>Height clamps (m) for tagged heights (the tallest Norwegian masts are about 360 m).</summary>
        public const float MinTall = 4f, MaxTall = 380f;
        /// <summary>
        /// Norwegian rules on aviation obstacles (forskrift om rapportering, registrering og merking av luftfartshinder, 2014): an obstacle
        /// 60 m or more over the ground is lit; we light everything from this height (and every wind turbine: they are lit in farms).
        /// </summary>
        public const float LightFrom = 60f;
        /// <summary>Same-family tall things closer than this (m) are one (the taller kept): a mast and a tower node for one structure.</summary>
        public const float DuplicateM = 25f;
        /// <summary>A tall thing within this (m) of a mapped building's outline box is drawn by the houses already: no model (its light stays).</summary>
        public const float HouseNearM = 3f;
        /// <summary>A house draws a tall sight mapped in it only when it stands at least this share of the sight's height (a mapped
        /// tower building); a low base building (Tryvannstårnet's offices) leaves the tower to the sights.</summary>
        public const float HouseDrawsShare = 0.5f;
        /// <summary>Lookouts: no trees within <see cref="ViewClearM"/>, gravel and mown verges (built-up class) within <see cref="ViewCoreM"/> (m).</summary>
        public const float ViewClearM = 40f, ViewCoreM = 22f;
        /// <summary>Cliffs: ground within this (m) of a <c>natural=cliff</c> line is bare rock.</summary>
        public const float CliffBandM = 10f;
        /// <summary>Bus stop: a road within this (m) of the stop is its road; the sign stands this far beyond the shoulder edge, the shelter further.</summary>
        public const float StopRoadM = 25f, SignGapM = 1.0f, ShelterGapM = 2.6f;
        /// <summary>
        /// Bus stops, one sign a stop side (owner rule: no duplicate objects, 2026-12-18): stop nodes closer than <see cref="StopMergeM"/> m
        /// whose signs stand on one side of the road are one stop; an NVDB 512 "Holdeplass for buss" post within <see cref="NvdbStopSignM"/> m
        /// on that side is the stop's sign already (the sign layer draws it); an untagged stop on the road's line takes the side opposite a
        /// stop within <see cref="StopPairM"/> m mapped beside the road (one stop each direction).
        /// </summary>
        public const float StopMergeM = 12f, NvdbStopSignM = 25f, StopPairM = 25f;
        /// <summary>Viewpoint and attraction signs: a road within this (m); the brown sign stands <see cref="SignGapM"/> beyond its shoulder.</summary>
        public const float SightSignRoadM = 120f;
        /// <summary>Anything placed beside a road keeps this (m) beyond every road's drawn shoulder edge (no solids on roads or shoulders).</summary>
        public const float RoadClearM = 0.5f;
        /// <summary>Waterfalls: drops under this (m) are not drawn as a falling strip.</summary>
        public const float MinDrop = 2f, MaxDrop = 120f;

        public static bool IsTall(SightKind k) => k == SightKind.Turbine || k == SightKind.Mast || k == SightKind.Tower || k == SightKind.Lighthouse;

        /// <summary>The structure's height over the ground (m): OSM <c>height</c> where tagged (a turbine's is its hub), else the kind's default.</summary>
        public static float HeightOf(Sight s)
        {
            float d = s.Kind switch
            {
                SightKind.Turbine => TurbineHub, SightKind.Mast => MastDefault, SightKind.Tower => TowerDefault, SightKind.Lighthouse => LighthouseDefault, _ => 0f,
            };
            if (float.IsNaN(s.Height)) return d;
            float h = s.Height;
            // A turbine's OSM height is often the tip height (hub + half the rotor): take the hub when the rotor is known and fits.
            if (s.Kind == SightKind.Turbine && !float.IsNaN(s.Rotor) && h > s.Rotor * 0.75f) h -= s.Rotor * 0.5f;
            return math.clamp(h, MinTall, MaxTall);
        }

        /// <summary>A turbine's rotor diameter (m): tagged, else ~1.1 × the hub height (Norwegian onshore turbines, 2010–2024).</summary>
        public static float RotorOf(Sight s, float hub) => float.IsNaN(s.Rotor) ? hub * 1.1f : math.clamp(s.Rotor, 10f, 200f);

        /// <summary>Red aviation lights: wind turbines (lit in their farms), everything else from <see cref="LightFrom"/> m.</summary>
        public static bool AviationLight(SightKind k, float height) => k == SightKind.Turbine || (IsTall(k) && k != SightKind.Lighthouse && height >= LightFrom);

        /// <summary>Does the coarse tile <paramref name="tile"/> draw this sight? A point by where it is; a line by its first point inside, so each is drawn once.</summary>
        public static bool Owns(Bounds25833 tile, Sight s)
        {
            if (s.Points.Count == 1 || !s.IsLine) return tile.Contains(s.Points[0]);
            foreach (var p in s.Points) if (tile.Contains(p)) return true;   // a line is drawn in pieces: the tile keeps its own segments (Segment)
            return false;
        }

        /// <summary>Is segment a→b this tile's piece of a line (its midpoint inside the tile)?</summary>
        public static bool Segment(Bounds25833 tile, Utm33 a, Utm33 b) => tile.Contains(new Utm33((a.E + b.E) / 2, (a.N + b.N) / 2));

        /// <summary>
        /// The tall sights kept of a list (indexes into <paramref name="all"/>): of two of the same family (mast / tower / communications
        /// tower, or two turbines, or two lighthouses) within <see cref="DuplicateM"/> m only the taller (then the lower id) is kept.
        /// </summary>
        public static List<int> Deduplicate(List<Sight> all)
        {
            var keep = new List<int>();
            for (int i = 0; i < all.Count; i++)
            {
                var a = all[i];
                if (!IsTall(a.Kind)) continue;
                bool drop = false;
                for (int j = 0; j < all.Count && !drop; j++)
                {
                    if (j == i) continue;
                    var b = all[j];
                    if (!IsTall(b.Kind) || Family(a.Kind) != Family(b.Kind)) continue;
                    double dx = a.Points[0].E - b.Points[0].E, dy = a.Points[0].N - b.Points[0].N;
                    if (dx * dx + dy * dy > DuplicateM * DuplicateM) continue;
                    float ha = HeightOf(a), hb = HeightOf(b);
                    drop = hb > ha || (hb == ha && b.Id < a.Id);
                }
                if (!drop) keep.Add(i);
            }
            return keep;
        }

        static int Family(SightKind k) => k == SightKind.Mast || k == SightKind.Tower ? 1 : (int)k + 10;

        /// <summary>A placement beside a road: the foot (EPSG:25833) and the yaw (radians, from grid north) the face looks along (towards the road).</summary>
        public struct Spot { public Utm33 Pos; public float Yaw; }

        /// <summary>
        /// Where a thing stands beside the road whose nearest point is <paramref name="hit"/>: on the side of <paramref name="p"/> (a stop
        /// mapped beside the road), or, for a stop mapped on the road's line, on the right of its direction of travel (<c>direction</c>
        /// forward / backward; untagged: the side picked by the id's hash — Norway drives on the right, so either side has a stop for one
        /// direction), <paramref name="gap"/> m beyond the shoulder edge. The face looks at the road.
        /// </summary>
        public static Spot Beside(Utm33 p, RoadHit hit, float gap, int direction, long id)
        {
            int side = SideOf(p, hit, direction);
            return At(hit, gap, side != 0 ? side : HashSide(id));
        }

        /// <summary>
        /// The side of the road (+1: left of the hit's tangent, −1: right) a thing mapped at <paramref name="p"/> stands on: its own side when
        /// mapped beside the road, else the right of its <c>direction</c> (forward +1 / backward −1); 0 when it lies on the road's line untagged.
        /// </summary>
        public static int SideOf(Utm33 p, RoadHit hit, int direction)
        {
            float edge = hit.Half + RoadConstants.ShoulderOf(hit.Half);
            if (hit.Distance > edge * 0.8) { double s = Lateral(new double2(p.E, p.N), hit); return s > 0 ? 1 : -1; }   // mapped beside the road: that side
            return direction != 0 ? -direction : 0;                                                                         // forward: the right of the way's direction
        }

        /// <summary>The side an untagged stop on the road's line gets when nothing else decides: from its id's hash.</summary>
        public static int HashSide(long id) => Hash(id) < 0.5f ? 1 : -1;

        /// <summary>Signed distance (m) of <paramref name="q"/> from the road's line at <paramref name="hit"/>, positive on the left of its tangent.</summary>
        public static double Lateral(double2 q, RoadHit hit)
        {
            var t = math.normalize(hit.Tangent);
            return math.dot(q - hit.Point, new double2(-t.y, t.x));
        }

        /// <summary>The spot <paramref name="gap"/> m beyond the shoulder edge on <paramref name="side"/> (+1 left, −1 right) of the road at <paramref name="hit"/>, facing the road.</summary>
        public static Spot At(RoadHit hit, float gap, int side)
        {
            var t = math.normalize(hit.Tangent);
            var left = new double2(-t.y, t.x);
            float edge = hit.Half + RoadConstants.ShoulderOf(hit.Half);
            var foot = hit.Point + left * side * (edge + gap);
            var face = -left * side;   // towards the road
            return new Spot { Pos = new Utm33(foot.x, foot.y), Yaw = (float)math.atan2(face.x, face.y) };
        }

        /// <summary>Is <paramref name="p"/> clear of every road's drawn shoulder by <paramref name="clear"/> m (and of tunnels' and decks' lines)?</summary>
        public static bool ClearOfRoads(IRoadQuery roads, Utm33 p, float clear)
        {
            if (roads == null) return false;
            if (!roads.Nearest(p, 40, out var hit)) return true;
            return hit.Distance >= hit.Half + RoadConstants.ShoulderOf(hit.Half) + clear;
        }

        /// <summary>Is <paramref name="p"/> outside every box (grown by <paramref name="grow"/> m) at least <paramref name="minHeight"/> m tall?</summary>
        public static bool ClearOfHouses(List<FootprintBox> houses, Utm33 p, float grow, float minHeight = 0f)
        {
            foreach (var b in houses)
            {
                if (b.Height < minHeight) continue;
                var d = new double2(p.E, p.N) - b.Centre;
                if (math.abs(d.x) > b.HalfLength + b.HalfWidth + grow && math.abs(d.y) > b.HalfLength + b.HalfWidth + grow) continue;
                double2 u = new double2(math.sin(b.Yaw), math.cos(b.Yaw)), v = new double2(-u.y, u.x);
                if (math.abs(math.dot(d, u)) < b.HalfLength + grow && math.abs(math.dot(d, v)) < b.HalfWidth + grow) return false;
            }
            return true;
        }

        public static float Hash(long id)
        {
            unchecked
            {
                ulong h = (ulong)id * 0x9E3779B97F4A7C15UL;
                h ^= h >> 31; h *= 0xBF58476D1CE4E5B9UL; h ^= h >> 29;
                return (h >> 40) / (float)(1UL << 24);
            }
        }
    }
}
