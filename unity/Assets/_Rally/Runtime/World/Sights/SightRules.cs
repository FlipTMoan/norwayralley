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
        /// <summary>Heights (m) when OSM has none: a wind turbine's hub (a small one: every tall one is in the obstacle register and has its height), a mast, a tower, a lighthouse.</summary>
        public const float TurbineHub = 15f, MastDefault = 40f, TowerDefault = 25f, LighthouseDefault = 12f;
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
        /// <summary>
        /// Waterfalls (2026-12-25): the stream drawn through one within <see cref="FallStreamM"/> m is its line; it runs from <see cref="FallAbove"/> m above the mapped point
        /// while the ground falls at least <see cref="FallSlope"/> (over 10 m), at most <see cref="FallLength"/> m; less than <see cref="MinDrop"/> m in all: no fall there.
        /// </summary>
        public const float FallStreamM = 30f, FallAbove = 8f, FallLength = 90f, FallStep = 2f, FallSlope = 0.45f, MinDrop = 3f;

        /// <summary>
        /// The line of a mapped waterfall, top first, every <see cref="FallStep"/> m: along the way it is mapped as, else along the nearest stream, else straight along
        /// its downstream bearing; null where the ground has no real drop. <paramref name="width"/>: the water's width (m).
        /// </summary>
        public static List<Utm33> FallLine(Sight s, List<Waterway> streams, System.Func<Utm33, float> ground, out float width)
        {
            width = 4f;
            var p = new double2(s.Points[0].E, s.Points[0].N);
            List<Utm33> path = null; double at = 0;   // the point's place along it (m)
            if (s.IsLine) path = s.Points;
            else if (streams != null)
            {
                double best = FallStreamM;
                foreach (var way in streams)
                {
                    if (way.Culvert || way.Points == null || way.Points.Count < 2) continue;
                    double run = 0;
                    for (int i = 1; i < way.Points.Count; i++)
                    {
                        double2 a = new double2(way.Points[i - 1].E, way.Points[i - 1].N), b = new double2(way.Points[i].E, way.Points[i].N), ab = b - a;
                        double len = math.length(ab), t = len > 0 ? math.saturate(math.dot(p - a, ab) / (len * len)) : 0, d = math.distance(p, a + ab * t);
                        if (d < best) { best = d; path = way.Points; at = run + t * len; width = math.clamp(Water.RiverWidth(way), 2.4f, 12f); }
                        run += len;
                    }
                }
            }
            if (path == null)
            {
                if (float.IsNaN(s.Dir)) return null;
                float a = math.radians(s.Dir); var dir = new double2(math.sin(a), math.cos(a)) * FallLength;
                path = new List<Utm33> { new Utm33(p.x - dir.x, p.y - dir.y), s.Points[0], new Utm33(p.x + dir.x, p.y + dir.y) }; at = FallLength;
            }
            var total = 0.0;
            for (int i = 1; i < path.Count; i++) total += math.distance(new double2(path[i - 1].E, path[i - 1].N), new double2(path[i].E, path[i].N));
            Utm33 On(double m)
            {
                m = math.clamp(m, 0, total);
                for (int i = 1; i < path.Count; i++)
                {
                    double2 a = new double2(path[i - 1].E, path[i - 1].N), b = new double2(path[i].E, path[i].N);
                    double len = math.distance(a, b);
                    if (m <= len || i == path.Count - 1) { var q = math.lerp(a, b, len > 0 ? math.min(m / len, 1) : 0); return new Utm33(q.x, q.y); }
                    m -= len;
                }
                return path[0];
            }
            // Downstream is where the ground falls (a way may be drawn either way round).
            int sign = ground(On(at + 25)) <= ground(On(at - 25)) ? 1 : -1;
            // Down from the lip: the steep run that holds the mapped point or begins within FallLength / 2 below it.
            var line = new List<Utm33>(); int lowAt = -1; float top = 0, low = 0;
            const int window = (int)(10f / FallStep);
            int n = (int)((FallAbove + FallLength) / FallStep), begun = -1;
            var h = new float[n + window + 1];
            for (int k = 0; k < h.Length; k++) h[k] = ground(On(at + sign * (k * FallStep - FallAbove)));
            for (int k = 0; k < n; k++)
            {
                bool steep = h[k] - h[k + window] >= FallSlope * window * FallStep;
                double m = at + sign * (k * FallStep - FallAbove);
                if (m < 0 || m > total) { if (begun >= 0) break; continue; }
                if (begun < 0)
                {
                    if (!steep) { if (k * FallStep - FallAbove > FallLength / 2) break; continue; }
                    begun = k; top = low = h[k];
                }
                line.Add(On(m));
                if (h[k] < low - 0.2f) { low = h[k]; lowAt = line.Count - 1; }
                if (!steep && k - begun > window && h[k] - h[k + window] < 0.2f * window * FallStep) break;   // it has eased off: the pool
            }
            if (lowAt < 2 || top - low < MinDrop) return null;
            line.RemoveRange(lowAt + 1, line.Count - lowAt - 1);
            return line;
        }

        public static bool IsTall(SightKind k) => k == SightKind.Turbine || k == SightKind.Mast || k == SightKind.Tower || k == SightKind.Lighthouse;

        /// <summary>A turbine's hub and rotor as shares of its height to the blade tip, where only that is known: Norway's parks lie at 0.57–0.64 and 0.72–0.87 (V117 87 + 58.5 = 146 m, N149 105 + 74.5 = 179 m).</summary>
        public const float HubShare = 0.6f, RotorShare = 0.8f;

        /// <summary>The structure's height over the ground (m), a turbine's to its hub: OSM <c>height</c> where tagged, else the kind's default.</summary>
        public static float HeightOf(Sight s)
        {
            float d = s.Kind switch
            {
                SightKind.Turbine => TurbineHub, SightKind.Mast => MastDefault, SightKind.Tower => TowerDefault, SightKind.Lighthouse => LighthouseDefault, _ => 0f,
            };
            if (float.IsNaN(s.Height)) return d;
            float h = s.Height;
            // A turbine's OSM height is the tip's (1,417 of 1,434 are from the aviation obstacle register, ref:hinder): taken for the hub's, a 150 m turbine stood 232 m tall (2026-12-27).
            if (s.Kind == SightKind.Turbine) h = float.IsNaN(s.Rotor) ? h * HubShare : h > s.Rotor * 0.75f ? h - s.Rotor * 0.5f : h;
            return math.clamp(h, MinTall, MaxTall);
        }

        /// <summary>A turbine's rotor diameter (m): tagged, else in its usual proportion to the hub.</summary>
        public static float RotorOf(Sight s, float hub) => float.IsNaN(s.Rotor) ? hub * (RotorShare / HubShare) : math.clamp(s.Rotor, 10f, 200f);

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
