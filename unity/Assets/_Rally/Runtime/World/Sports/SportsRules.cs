using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>The markings drawn on a sports area (Rally/Sports shader, uv1.x summer and uv1.z winter).</summary>
    public enum SportMark : byte { None = 0, Plain = 1, Football = 2, Athletics = 3, SkatingOval = 4, Bandy = 5, Hockey = 6, Tennis = 7, Court = 8 }

    /// <summary>The summer surface of a sports area (Rally/Sports shader, uv1.y).</summary>
    public enum SportSurface : byte { Grass = 0, Turf = 1, Tartan = 2, Gravel = 3, Clay = 4, Asphalt = 5, Concrete = 6, Sand = 7 }

    /// <summary>How one sports area is drawn: surface, summer and winter markings, boards, an oval.</summary>
    public struct SportLook
    {
        /// <summary>False: nothing on the ground (a stadium's outline around its pitches, an indoor hall).</summary>
        public bool Drawn;
        public SportSurface Surface;
        public SportMark Summer;
        /// <summary>The markings on the ice in winter; <see cref="SportMark.None"/>: no ice, the area takes the season's snow.</summary>
        public SportMark Winter;
        /// <summary>Height (m) of the boards round the area; 0 none. <see cref="BoardsWinter"/>: only while there is ice (bandy's low boards).</summary>
        public float Boards;
        public bool BoardsWinter;
        /// <summary>The area is an oval (a track): the shader's lanes follow the frame's stadium shape.</summary>
        public bool Oval;
        public override string ToString() => $"{(Drawn ? "" : "not drawn ")}{Surface} summer {Summer} winter {Winter}{(Boards > 0 ? $" boards {Boards:0.00} m{(BoardsWinter ? " (winter)" : "")}" : "")}{(Oval ? " oval" : "")}";
    }

    /// <summary>
    /// The frame of a sports area: the minimum-area rectangle round its outline (EPSG:25833), long axis <see cref="Axis"/>.
    /// Markings, lanes, boards, masts and stands are laid out in it.
    /// </summary>
    public struct SportFrame
    {
        public double2 Centre;
        /// <summary>Unit vector of the long side (east, north).</summary>
        public float2 Axis;
        public float HalfL, HalfW;
        public float2 Side => new float2(-Axis.y, Axis.x);
        public float2 Local(double2 p) { var d = (float2)(p - Centre); return new float2(math.dot(d, Axis), math.dot(d, Side)); }
        public double2 World(float2 uv) => Centre + (double2)(Axis * uv.x + Side * uv.y);
    }

    /// <summary>
    /// The rules for outdoor sports areas (tasks/plan_20261217_sports_areas.md; owner 2026-12-17 "the Frogner ice rink is missing"): what
    /// is drawn from the OSM tags of bundle layer osms, and where boards, floodlight masts and stands go. Pure C# (EditMode tests).
    /// Sizes: football pitch 105 × 68 m, lines 0.12 m (NFF / IFAB Law 1); athletics track 400 m, lanes 1.22 m (World Athletics C2.1);
    /// speed-skating oval 400 m, two 4 m lanes (ISU); bandy 90–110 × 45–65 m, boards 0.15 m along the sides (FIB); ice hockey
    /// 60 × 30 m, boards 1.07–1.22 m (IIHF); tennis 23.77 × 10.97 m (ITF).
    /// </summary>
    public static class SportsRules
    {
        public const float LaneM = 1.22f, SkateLaneM = 4f, HockeyBoardM = 1.1f, BandyBoardM = 0.15f;
        /// <summary>The default width of an athletics track mapped as a line (6 lanes and a kerb).</summary>
        public const float TrackLineWidth = 7.6f;
        /// <summary>The smallest lit area that gets floodlight masts when none are mapped beside it (m²).</summary>
        public const float LitMastMinArea = 1500f;
        /// <summary>A mapped floodlight mast belongs to an area within this distance of its frame (m).</summary>
        public const float MastReach = 40f;

        static bool Has(HashSet<string> s, params string[] any) { foreach (var a in any) if (s.Contains(a)) return true; return false; }

        public static HashSet<string> Sports(string sport)
        {
            var s = new HashSet<string>();
            if (!string.IsNullOrEmpty(sport)) foreach (var p in sport.Split(';')) { var t = p.Trim(); if (t.Length > 0) s.Add(t); }
            return s;
        }

        /// <summary>The ice sports: an area with one of them (or <c>leisure=ice_rink</c>) is ice while the season's snow lies.</summary>
        public static bool IceSport(HashSet<string> s) => Has(s, "skating", "ice_skating", "ice_hockey", "bandy", "speed_skating");

        /// <summary>The OSM <c>surface</c> as a drawn surface; null when unknown.</summary>
        public static SportSurface? SurfaceOf(string surface)
        {
            switch (surface)
            {
                case "grass": return SportSurface.Grass;
                case "artificial_turf": case "artificial_grass": case "turf": case "plastic": return SportSurface.Turf;
                case "tartan": case "rubber": case "synthetic": case "acrylic": case "pvc": return SportSurface.Tartan;
                case "gravel": case "fine_gravel": case "compacted": case "dirt": case "ground": case "earth": case "unpaved": case "pebblestone": case "grass_paver": return SportSurface.Gravel;
                case "clay": return SportSurface.Clay;
                case "asphalt": case "paved": case "ice": return SportSurface.Asphalt;
                case "concrete": case "paving_stones": case "wood": return SportSurface.Concrete;
                case "sand": return SportSurface.Sand;
                default: return null;
            }
        }

        /// <summary>
        /// The look of a sports area from its tags. <paramref name="hasInside"/>: another sports area lies inside it (a stadium around its
        /// pitch is then not drawn itself).
        /// </summary>
        public static SportLook Look(SportArea a, bool hasInside = false)
        {
            var s = Sports(a.Sport);
            bool ice = a.Leisure == "ice_rink" || IceSport(s);
            var look = new SportLook { Drawn = true, Summer = SportMark.Plain, Winter = SportMark.None };
            var tagged = SurfaceOf(a.Surface);
            SportSurface dflt = SportSurface.Grass;
            if (a.Leisure == "stadium")
            {
                // A stadium's outline holds its stands and pitch; drawn only when it is the playing area itself (Valle Hovin: an oval with a surface).
                if (hasInside || (tagged == null && !ice)) { look.Drawn = false; return look; }
            }
            if (a.Leisure == "track" || a.Line || (a.Leisure == "stadium" && Has(s, "speed_skating", "athletics")))
            {
                look.Oval = true;
                bool athletics = Has(s, "athletics", "running") || (!ice && (tagged == null || tagged == SportSurface.Tartan));
                look.Summer = athletics ? SportMark.Athletics : SportMark.Plain;
                dflt = athletics ? SportSurface.Tartan : SportSurface.Asphalt;
                if (ice) look.Winter = SportMark.SkatingOval;
            }
            else
            {
                if (Has(s, "soccer", "football", "american_football", "rugby", "rugby_union", "rugby_league", "gaelic_games")) look.Summer = SportMark.Football;
                else if (Has(s, "tennis", "padel")) { look.Summer = SportMark.Tennis; dflt = SportSurface.Asphalt; }
                else if (Has(s, "basketball", "handball", "volleyball", "netball", "futsal", "multi", "floorball", "korfball")) { look.Summer = SportMark.Court; dflt = SportSurface.Asphalt; }
                else if (a.Leisure == "ice_rink" || (ice && a.Leisure == null)) dflt = SportSurface.Asphalt;
                else if (Has(s, "athletics")) dflt = SportSurface.Tartan;
                else if (Has(s, "beachvolleyball", "beach_volleyball")) dflt = SportSurface.Sand;
                if (ice)
                {
                    if (Has(s, "speed_skating") && a.Leisure != "pitch") { look.Winter = SportMark.SkatingOval; look.Oval = true; }
                    else if (Has(s, "bandy")) { look.Winter = SportMark.Bandy; look.Boards = BandyBoardM; look.BoardsWinter = true; }
                    else if (Has(s, "ice_hockey")) { look.Winter = SportMark.Hockey; look.Boards = HockeyBoardM; }
                    else look.Winter = SportMark.Plain;
                    if (a.Leisure == "ice_rink" && look.Boards == 0f) look.Boards = HockeyBoardM;
                }
            }
            look.Surface = tagged ?? dflt;
            return look;
        }

        /// <summary>
        /// The minimum-area rectangle round <paramref name="pts"/> (its convex hull's edges tried as the long side; rotating calipers
        /// without the calipers: the hulls of sports areas have few points).
        /// </summary>
        public static SportFrame Frame(IReadOnlyList<Utm33> pts)
        {
            var hull = Hull(pts);
            var best = new SportFrame { Centre = hull.Count > 0 ? hull[0] : default, Axis = new float2(1, 0) };
            double bestArea = double.MaxValue;
            for (int i = 0; i < hull.Count; i++)
            {
                var e = hull[(i + 1) % hull.Count] - hull[i];
                double len = math.length(e);
                if (len < 1e-6) continue;
                var ax = e / len; var sd = new double2(-ax.y, ax.x);
                double u0 = double.MaxValue, u1 = double.MinValue, v0 = double.MaxValue, v1 = double.MinValue;
                foreach (var p in hull)
                {
                    double u = math.dot(p - hull[i], ax), v = math.dot(p - hull[i], sd);
                    u0 = math.min(u0, u); u1 = math.max(u1, u); v0 = math.min(v0, v); v1 = math.max(v1, v);
                }
                double area = (u1 - u0) * (v1 - v0);
                if (area >= bestArea - 1e-6) continue;
                bestArea = area;
                bool longU = u1 - u0 >= v1 - v0;
                var c = hull[i] + ax * ((u0 + u1) / 2) + sd * ((v0 + v1) / 2);
                best = new SportFrame
                {
                    Centre = c,
                    Axis = (float2)(longU ? ax : sd),
                    HalfL = (float)(longU ? u1 - u0 : v1 - v0) / 2,
                    HalfW = (float)(longU ? v1 - v0 : u1 - u0) / 2,
                };
            }
            // a stable direction (east-ish or north) so the markings do not depend on the ring's start point
            if (best.Axis.x < -1e-4f || (math.abs(best.Axis.x) <= 1e-4f && best.Axis.y < 0)) best.Axis = -best.Axis;
            return best;
        }

        /// <summary>Convex hull (Andrew's monotone chain), counter-clockwise, no repeated point.</summary>
        public static List<double2> Hull(IReadOnlyList<Utm33> pts)
        {
            var p = new List<double2>(pts.Count);
            foreach (var q in pts) p.Add(new double2(q.E, q.N));
            p.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
            var h = new List<double2>(2 * p.Count);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int k = 0; k < p.Count; k++)
                {
                    var q = pass == 0 ? p[k] : p[p.Count - 1 - k];
                    while (h.Count >= start + 2 && Cross(h[h.Count - 2], h[h.Count - 1], q) <= 0) h.RemoveAt(h.Count - 1);
                    h.Add(q);
                }
                h.RemoveAt(h.Count - 1);
            }
            return h;
        }

        static double Cross(double2 o, double2 a, double2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);

        /// <summary>Area (m²) of a ring (shoelace), holes not taken off.</summary>
        public static double Area(IReadOnlyList<Utm33> ring)
        {
            double s = 0;
            for (int i = 0; i < ring.Count; i++) { var a = ring[i]; var b = ring[(i + 1) % ring.Count]; s += (a.E - b.E) * (a.N + b.N); }
            return math.abs(s) / 2;
        }

        public static bool Inside(IReadOnlyList<Utm33> ring, double2 p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if ((a.N > p.y) != (b.N > p.y) && p.x < (b.E - a.E) * (p.y - a.N) / (b.N - a.N) + a.E) inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Floodlight masts where none are mapped (<c>lit=yes</c>, at least <see cref="LitMastMinArea"/> m²): four at the frame's corners, 4 m out
        /// along the diagonals; six along the long sides from 80 m. Heights: 15 m, 20 m from 6 000 m². The caller drops those on roads.
        /// </summary>
        public static void LitMasts(in SportFrame f, double area, List<(double2 pos, float height)> output)
        {
            if (area < LitMastMinArea) return;
            float h = area >= 6000 ? 20f : 15f;
            float u = f.HalfL + 3f, v = f.HalfW + 3f;
            output.Add((f.World(new float2(-u, -v)), h)); output.Add((f.World(new float2(u, -v)), h));
            output.Add((f.World(new float2(-u, v)), h)); output.Add((f.World(new float2(u, v)), h));
            if (f.HalfL >= 40f) { output.Add((f.World(new float2(0, -v)), h)); output.Add((f.World(new float2(0, v)), h)); }
        }

        /// <summary>
        /// A simple stand along one long side of <paramref name="f"/> (its footprint: centre, half length along the axis, depth outwards), for a
        /// stadium with no mapped building: 60 % of the side, 8 m deep, 2 m out from the frame; the side <paramref name="free"/> accepts (its
        /// footprint's sample points off roads, houses, water and other areas) is taken, the +side first. False: no side is free.
        /// </summary>
        public static bool Stand(in SportFrame f, Func<double2, bool> free, out double2 centre, out float2 outward, out float halfLen, out float depth)
        {
            halfLen = math.min(f.HalfL * 0.6f, 60f); depth = 8f;
            for (int side = 1; side >= -1; side -= 2)
            {
                float v0 = (f.HalfW + 2f) * side, v1 = (f.HalfW + 2f + depth) * side;
                bool ok = true;
                for (float u = -halfLen; u <= halfLen + 0.01f && ok; u += 4f)
                    for (int k = 0; k <= 4 && ok; k++)
                        ok = free(f.World(new float2(u, math.lerp(v0, v1, k / 4f))));
                if (!ok) continue;
                centre = f.World(new float2(0, (v0 + v1) / 2));
                outward = f.Side * side;
                return true;
            }
            centre = default; outward = default;
            return false;
        }

        /// <summary>Whether a sports area is a stadium (gets stands when no building is mapped round it): <c>leisure=stadium</c>, or named "… stadion".</summary>
        public static bool IsStadium(SportArea a) => a.Leisure == "stadium" || (a.Name != null && a.Name.ToLowerInvariant().Contains("stadion"));
    }
}
