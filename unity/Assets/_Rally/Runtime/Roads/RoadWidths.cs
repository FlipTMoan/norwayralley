using System.Collections.Generic;
using System.Globalization;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>Where a road's drawn width came from (RoadGraph's width statistics).</summary>
    public enum WidthSource : byte { Nvdb, OsmTag, Norm }

    /// <summary>
    /// How wide a road is drawn (2026-11-25: "exactly as wide as it really is"). Per 5 m sample, in this order:
    /// <list type="number">
    /// <item>NVDB Vegbredde (838 computed, else 583 historic: <see cref="RoadWidthIndex"/>), its Dekkebredde (paved width); a one-way
    /// OSM way that is one half of a road NVDB registers as one carriageway (<see cref="RoadSurfaceLine.BothWays"/>: its line more than
    /// <see cref="SplitOffset"/> off the way, between the two halves, or the width at least <see cref="SplitRatio"/> × the way's own) takes half
    /// of it;</item>
    /// <item>the OSM <c>width</c> (or <c>est_width</c>) tag;</item>
    /// <item>the Statens vegvesen norm for the class and lanes (<see cref="Norm"/>; tasks/norms_20261123_vegvesen_roads.md §A1).</item>
    /// </list>
    /// The width is the carriageway of the ribbon (u 0..1, the asphalt); the shoulder beyond it and the edge lines follow it
    /// (RoadConstants.ShoulderOf, EdgeInset). Widths are rounded to <see cref="Quantum"/> so a run is not cut at every centimetre NVDB
    /// changes by.
    /// </summary>
    public static class RoadWidths
    {
        /// <summary>A one-way way this far or more from a both-ways NVDB width line is one carriageway of two (half the width).</summary>
        public const double SplitOffset = 2.5;
        /// <summary>A one-way way whose both-ways NVDB width is this many times its own (tag / norm) width or more is one of two halves even
        /// when NVDB's line runs along it (NVDB often lays the road's line on one of the two carriageways).</summary>
        public const float SplitRatio = 1.6f;
        /// <summary>Widths are drawn to this step (m).</summary>
        public const float Quantum = 0.25f;
        /// <summary>A roundabout ring without a lanes tag: one circulating lane, about 6 m (N100 Fig. D.10, the normal exit width §A4).</summary>
        public const float RingWidth = 6f;

        public static float Quantize(float w) => math.round(w / Quantum) * Quantum;

        /// <summary>One-way by the tags (oneway=yes/1/-1/true, a roundabout, a motorway).</summary>
        public static bool IsOneway(Dictionary<string, string> tags)
        {
            if (tags == null) return false;
            if (tags.TryGetValue("oneway", out var o)) { if (o == "yes" || o == "1" || o == "-1" || o == "true") return true; if (o == "no") return false; }
            if (tags.TryGetValue("junction", out var j) && (j == "roundabout" || j == "circular")) return true;
            return tags.TryGetValue("highway", out var k) && k == "motorway";
        }

        /// <summary>
        /// The norm's paved width (m) for an OSM class, its lane count (0: untagged) and one-way: lanes × lane width + 2 × paved shoulder
        /// (N100 §C.3: H1 9.0, Hø1 7.5, L1 6.5; ramps one 3.5 m lane; minor roads and streets one lane, 3.5–4.5 m).
        /// </summary>
        public static float Norm(string kind, int lanes, bool oneway, bool ring = false)
        {
            float lane, shoulder, single;   // single: the lane width of a one-lane road of the class
            int byDefault;
            switch (kind)
            {
                case "motorway": case "trunk": lane = 3.5f; shoulder = 1f; single = 3.5f; byDefault = 2; break;
                case "primary": lane = 3.25f; shoulder = 1f; single = 3.25f; byDefault = oneway ? 1 : 2; break;
                case "secondary": lane = 3f; shoulder = 0.75f; single = 3f; byDefault = oneway ? 1 : 2; break;
                case "tertiary": lane = 2.75f; shoulder = 0.5f; single = 3f; byDefault = oneway ? 1 : 2; break;
                case "motorway_link": case "trunk_link": case "primary_link": case "secondary_link": case "tertiary_link":
                    lane = 3.5f; shoulder = 0.25f; single = 3.5f; byDefault = 1; break;
                case "residential": lane = 2.75f; shoulder = 0.25f; single = 4f; byDefault = 1; break;
                case "unclassified": case "living_street": lane = 2.75f; shoulder = 0.25f; single = 3.5f; byDefault = 1; break;
                case "service": lane = 2.75f; shoulder = 0.25f; single = 3f; byDefault = 1; break;
                // A pedestrian street (gågate): one 6 m surface wall to wall unless tagged; a busway: two 3.25 m bus lanes (tasks/road_types_20261211.md).
                case "pedestrian": lane = 3f; shoulder = 0.25f; single = 6f; byDefault = 1; break;
                case "busway": lane = 3.25f; shoulder = 0.25f; single = 3.5f; byDefault = oneway ? 1 : 2; break;
                // A race track (Rudskogen, Valerbanen): 10–12 m of asphalt, one direction.
                case "raceway": lane = 5.5f; shoulder = 0.5f; single = 5.5f; byDefault = 2; break;
                default: lane = 2.75f; shoulder = 0.25f; single = 2.75f; byDefault = 1; break;   // track
            }
            int n = lanes >= 1 ? math.min(lanes, 6) : byDefault;
            float w = n == 1 ? single + 2 * shoulder : n * lane + 2 * shoulder;
            if (ring && lanes < 1) w = math.max(w, RingWidth);
            return w;
        }

        /// <summary>The OSM <c>width</c> tag (else <c>est_width</c>) in metres: "6", "6.5", "6,5", "6 m"; feet ("20'") converted; null when
        /// absent or not a road's width (under 2 m or over 40 m).</summary>
        public static float? Tagged(Dictionary<string, string> tags)
        {
            if (tags == null) return null;
            foreach (var key in new[] { "width", "est_width" })
            {
                if (!tags.TryGetValue(key, out var v) || string.IsNullOrWhiteSpace(v)) continue;
                var s = v.Trim().Replace(',', '.');
                int i = 0;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
                if (i == 0 || !float.TryParse(s.Substring(0, i), NumberStyles.Float, CultureInfo.InvariantCulture, out var w)) continue;
                var unit = s.Substring(i).Trim();
                if (unit.StartsWith("'", System.StringComparison.Ordinal) || unit.StartsWith("ft", System.StringComparison.Ordinal)) w *= 0.3048f;
                if (w >= 2f && w <= 40f) return w;
            }
            return null;
        }

        /// <summary>A way's own width before NVDB: the OSM tag, else the norm (<paramref name="source"/> says which).</summary>
        public static float OfTags(Dictionary<string, string> tags, out WidthSource source)
        {
            var t = Tagged(tags);
            if (t.HasValue) { source = WidthSource.OsmTag; return t.Value; }
            source = WidthSource.Norm;
            string kind = tags != null && tags.TryGetValue("highway", out var k) ? k : "track";
            int lanes = tags != null && tags.TryGetValue("lanes", out var ls) && int.TryParse(ls, out var l) ? l : 0;
            bool ring = tags != null && tags.TryGetValue("junction", out var j) && (j == "roundabout" || j == "circular");
            return Norm(kind, lanes, IsOneway(tags), ring);
        }

        /// <summary>
        /// The width a registered NVDB line gives a way's sample <paramref name="distance"/> m from it: its paved width, halved for a
        /// one-way way beside a both-ways line (OSM's two halves of one NVDB carriageway).
        /// </summary>
        public static float FromNvdb(RoadSurfaceLine line, bool oneway, double distance, float own = float.PositiveInfinity, HashSet<RoadSurfaceLine> split = null)
            => oneway && line.BothWays && (distance >= SplitOffset || line.Width >= SplitRatio * own || split != null && split.Contains(line)) ? line.Width * 0.5f : line.Width;

        /// <summary>A wider NVDB line than this is not a service way's or track's own where a street runs along beside it (<see cref="StreetPoints"/>): over 8 m and twice its own width, a bus lane
        /// (RoadGraph.BusLane) a quarter more than its own. Where no street does, a wide yard road or bus terminal keeps its registered width.</summary>
        public static float MostOf(Dictionary<string, string> tags, float own)
            => RoadGraph.BusLane(tags) ? 1.25f * own : tags != null && tags.TryGetValue("highway", out var k) && (k == "service" || k == "track") ? math.max(8f, 2f * own) : float.PositiveInfinity;

        /// <summary>The streets' points of a tile by 16 m squares, made when a service way first asks.</summary>
        public sealed class StreetPoints
        {
            const double Cell = 16, Reach = 15, MinCos = 0.9;
            readonly Dictionary<long, List<(double2 p, double2 dir)>> cells = new Dictionary<long, List<(double2, double2)>>(LongKeys.Comparer);
            static long Key(int x, int y) => ((long)x << 32) | (uint)y;
            public void Add(IReadOnlyList<double2> pts)
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    long k = Key((int)math.floor(pts[i].x / Cell), (int)math.floor(pts[i].y / Cell));
                    if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<(double2, double2)>(8);
                    l.Add((pts[i], math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)] - pts[math.max(i - 1, 0)])));
                }
            }
            /// <summary>A street within 15 m that runs the same way or against it.</summary>
            public bool Beside(double2 p, double2 dir)
            {
                int x = (int)math.floor(p.x / Cell), y = (int)math.floor(p.y / Cell);
                for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++)
                    if (cells.TryGetValue(Key(x + i, y + j), out var l)) foreach (var (q, d) in l) if (math.distancesq(p, q) < Reach * Reach && math.abs(math.dot(d, dir)) > MinCos) return true;
                return false;
            }
        }

        /// <summary>A way in a tube takes no width line further than this (m) from it: that is the next tube's road (a ramp beside Bjørvika's main tubes got their 12.5 m;
        /// 2026-12-24). OSM's two halves of one tube lie up to 6 m off its line (Nibetunnelen).</summary>
        public const double TubeReach = 7;

        /// <summary>A/B switch for previews and tests: false leaves out <see cref="SplitLines"/> (each one-way half judged by its distance and width alone).</summary>
        public static bool SplitPartners = true;

        /// <summary>
        /// The both-ways NVDB width lines that one-way ways running both ways along are matched to (<paramref name="oneways"/>: their points,
        /// with their way ids): OSM's two halves of one NVDB carriageway, each drawn at half its width (<see cref="FromNvdb"/>), however close to
        /// the line one of them runs. Owner 2026-12-19, Nibetunnelen (Rv 523): NVDB 838 gives the one tube 8.3 m; the east-bound way 3–4 m off
        /// the line took half, the west-bound one 2.2 m off it took all 8.3 m (8.3 &lt; 1.6 × its own 5.25 m), so its 5.9 m-half tube held the
        /// east-bound lane and its portal face stood across that lane's mouth. A one-way street (only one direction on its line) keeps its width;
        /// roundabout rings take no part (RoadGraph).
        /// </summary>
        public static HashSet<RoadSurfaceLine> SplitLines(IEnumerable<(long way, IReadOnlyList<double2> pts)> oneways, RoadWidthIndex index)
        {
            var split = new HashSet<RoadSurfaceLine>();
            if (index == null || !SplitPartners) return split;
            var along = new Dictionary<RoadSurfaceLine, (long with, long against)>();
            foreach (var (way, pts) in oneways)
            {
                for (int i = 0; pts != null && i < pts.Count; i++)
                {
                    var dir = math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)] - pts[math.max(i - 1, 0)]);
                    var line = index.Nearest(pts[i], dir, out _, out var seg);
                    if (line == null || !line.BothWays) continue;
                    along.TryGetValue(line, out var w);
                    if (math.dot(seg, dir) >= 0) w.with = way; else w.against = way;
                    along[line] = w;
                    if (w.with != 0 && w.against != 0 && w.with != w.against) split.Add(line);
                }
            }
            return split;
        }

        /// <summary>
        /// The drawn width per sample of a way (<paramref name="dirs"/> the unit tangents): NVDB where a width line runs along it, else
        /// <paramref name="own"/>; a running median over ±<paramref name="window"/> samples irons out single odd NVDB objects (a 4 m
        /// "width" of a 10 m stretch at an island), then the widths are rounded (<see cref="Quantum"/>). <paramref name="source"/> per sample.
        /// </summary>
        public static float[] PerSample(IReadOnlyList<double2> points, RoadWidthIndex index, float own, WidthSource ownSource, bool oneway,
            WidthSource[] source, int window = 2, HashSet<RoadSurfaceLine> split = null, double reach = RoadWidthIndex.MaxDist, float most = float.PositiveInfinity,
            System.Func<double2, double2, bool> street = null)
        {
            int n = points.Count;
            var raw = new float[n];
            for (int i = 0; i < n; i++)
            {
                raw[i] = own; source[i] = ownSource;
                if (index == null || n < 2) continue;
                var dir = math.normalizesafe(points[math.min(i + 1, n - 1)] - points[math.max(i - 1, 0)]);
                var line = index.Nearest(points[i], dir, out var d, reach);
                if (line == null) continue;
                float nvdb = FromNvdb(line, oneway, d, own, split);
                if (nvdb > most && (street == null || street(points[i], dir))) continue;   // the street's beside it
                raw[i] = nvdb; source[i] = WidthSource.Nvdb;
            }
            var w = new float[n];
            var buf = new List<float>(2 * window + 1);
            for (int i = 0; i < n; i++)
            {
                buf.Clear();
                for (int k = math.max(0, i - window); k <= math.min(n - 1, i + window); k++) buf.Add(raw[k]);
                buf.Sort();
                w[i] = Quantize(buf[buf.Count / 2]);
            }
            return w;
        }
    }
}
