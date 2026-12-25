using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// Finds where a tile's roadworks site stands (<see cref="RoadworksRules"/> says whether it has one): on a two-way, two-lane, paved trunk,
    /// primary, secondary or tertiary road, where 40 to 120 m and the lights at both ends fit without a junction, bridge, tunnel, level crossing,
    /// road or path beside it, steep hill (N301 3.4.3.1: not over 6 %), bend or crest that hides the lights (fig. 3.4.1: 80 m of sight at 50 km/h, 110 at 60), or real
    /// traffic lights near. The candidates are places on the roads (one per road and 40 m map square), taken in an order seeded by road and week, so
    /// it does not matter how the road data was cut or in which order it came. Pure but for the graph it reads; one tile at a time, when its roads
    /// and signals are in.
    /// </summary>
    public sealed class RoadworksPlanner
    {
        public const double Cell = 40, Edge = 200;
        public const float MinLength = 40f, MaxLength = 120f, MaxGrade = 0.06f;
        /// <summary>No real light within this distance (m) of the works' middle, no start or finish within that, no other road or path this near the lane.</summary>
        public const double LightsClear = 250, StartClear = 500, RoadClear = 14;
        /// <summary>No junction this near a stop line (m): room for a queue of five.</summary>
        public const float JunctionClear = 35f;
        /// <summary>A marked lane each way: 6 m and more of carriageway; not much more than two lanes.</summary>
        public const float MinHalf = RoadConstants.TwoLaneMin, MaxHalf = 4.75f;
        const int MaxTries = 80;

        readonly RoadGraph g;
        /// <summary>A real traffic light within so many metres of a point.</summary>
        public Func<double2, double, bool> LightsNear;
        /// <summary>The posted limit at a point where the road carries none in OSM (NVDB), 0 unknown.</summary>
        public Func<double2, int> KmhAt;
        /// <summary>Rails and paths of the tile, which no site may cross or stand on.</summary>
        public readonly List<List<Utm33>> KeepOff = new List<List<Utm33>>();
        /// <summary>The stage's start and finish (or the start of the drive).</summary>
        public readonly List<double2> StartsAndFinishes = new List<double2>();
        /// <summary>Why the last candidates were refused, for the survey and the log.</summary>
        public readonly Dictionary<string, int> Refused = new Dictionary<string, int>();

        public RoadworksPlanner(RoadGraph graph) { g = graph; }

        /// <summary>A two-way, two-lane, paved road for everybody, or an E-road or main road (trunk) of 80 km/h and less that is no motor road.</summary>
        public bool RoadFits(RoadLink l)
            => l.RoadClass <= 3 && l.Oneway == 0 && !l.Tunnel && !l.Roundabout && l.Paved && l.Lanes <= 2 && (l.Kmh == 0 || l.Kmh >= 50 && l.Kmh <= 90) && l.Half >= MinHalf - 0.01f && l.Half <= MaxHalf
               && (l.Access == RoadAccess.Public || l.Access == RoadAccess.Motorway && l.Kmh <= 80 && g.KindOf(l.Id) == "trunk" && g.TagOf(l.Id, "motorroad") != "yes");

        /// <summary>The bigger the road the more of its places are tried first (it is also where people drive).</summary>
        static float Weight(RoadLink l) => l.RoadClass <= 1 ? 3f : l.RoadClass == 2 ? 2f : 1f;

        struct Candidate { public RoadLink Link; public double2 P; public double D2; public ulong H; public double Order; }

        /// <summary>The tile's site for the week, or null when no place in it will do.</summary>
        public RoadworksSite Plan(TileKey key, int week) { RoadworksSite found = null; for (var it = PlanSteps(key, week, s => found = s); it.MoveNext();) { } return found; }

        /// <summary><see cref="Plan"/> with a step per place tried, for a frame's work budget.</summary>
        public System.Collections.IEnumerator PlanSteps(TileKey key, int week, Action<RoadworksSite> done)
        {
            Refused.Clear();
            var cells = new Dictionary<(long way, long i, long j), Candidate>();
            var b = key.Bounds;
            foreach (long node in g.LinkNodes)
                foreach (var l in g.LinksFrom(node))
                {
                    if (l.From > l.To || !RoadFits(l)) continue;
                    for (int k = 0; k + 1 < l.Points.Count; k++)
                    {
                        double2 a = l.Points[k], c = l.Points[k + 1], m = (a + c) * 0.5;
                        if (m.x < b.MinE + Edge || m.x > b.MaxE - Edge || m.y < b.MinN + Edge || m.y > b.MaxN - Edge) continue;
                        long i = (long)math.floor(m.x / Cell), j = (long)math.floor(m.y / Cell);
                        var centre = new double2((i + 0.5) * Cell, (j + 0.5) * Cell);
                        var ab = c - a;
                        var p = a + ab * math.saturate(math.dot(centre - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                        double d2 = math.distancesq(p, centre);
                        var id = (l.Id, i, j);
                        if (cells.TryGetValue(id, out var old) && old.D2 <= d2) continue;
                        cells[id] = new Candidate { Link = l, P = p, D2 = d2 };
                    }
                }
            var list = new List<Candidate>(cells.Count);
            foreach (var kv in cells)
            {
                var c = kv.Value;
                c.H = RoadworksRules.Hash(kv.Key.way, kv.Key.i * 100003 + kv.Key.j, week);
                c.Order = -math.log(math.max(1e-7, RoadworksRules.Unit(c.H))) / Weight(c.Link);
                list.Add(c);
            }
            list.Sort((x, y) => x.Order != y.Order ? x.Order.CompareTo(y.Order) : x.H.CompareTo(y.H));
            for (int k = 0; k < list.Count && k < MaxTries; k++)
            {
                yield return null;
                var c = list[k];
                var r = new RallyRandom(c.H);
                float length = math.round(math.lerp(MinLength, MaxLength, r.NextFloat() * r.NextFloat()) / 5f) * 5f;   // short ones more often
                var way = r.NextFloat() < 0.5f ? East(c.Link, c.P) : -East(c.Link, c.P);
                var site = Try(c.Link, c.P, way, length, c.H);
                if (site == null && length > MinLength) site = Try(c.Link, c.P, way, MinLength, c.H);
                if (site != null) { done(site); yield break; }
            }
        }

        /// <summary>The road's direction at a point, the one to the east (north when it runs due north): the same whichever way its link was cut.</summary>
        static double2 East(RoadLink l, double2 p)
        {
            var t = double2.zero; double best = double.MaxValue;
            for (int i = 0; i + 1 < l.Points.Count; i++)
            {
                double d = math.distancesq((l.Points[i] + l.Points[i + 1]) * 0.5, p);
                if (d < best) { best = d; t = l.Points[i + 1] - l.Points[i]; }
            }
            t = math.normalizesafe(t, new double2(1, 0));
            return t.x < -1e-3 || math.abs(t.x) <= 1e-3 && t.y < 0 ? -t : t;
        }

        RoadworksSite No(string why) { Refused.TryGetValue(why, out int n); Refused[why] = n + 1; return null; }

        /// <summary>
        /// A site of <paramref name="length"/> m with its middle at <paramref name="p"/> on <paramref name="link"/>, the lane driven towards
        /// <paramref name="way"/> closed; null when it does not fit there. <paramref name="asked"/>: a test link's site, which only needs the road and the room.
        /// </summary>
        public RoadworksSite Try(RoadLink link, double2 p, double2 way, float length, ulong seed, bool asked = false)
        {
            if (!asked)
            {
                foreach (var q in StartsAndFinishes) if (math.distancesq(q, p) < StartClear * StartClear) return No("start");
                if (LightsNear != null && LightsNear(p, LightsClear)) return No("lights");
            }
            float back = length * 0.5f + RoadworksSite.WarnAt + 10f, on = length * 0.5f + RoadworksSite.WarnAt + 10f;
            var s = new RoadworksSite { Length = length, Seed = seed, Id = (long)(seed >> 2 | 0x2000000000000000UL) & ~1L, Mid = p };
            float coreA = s.LineA - 12f, coreB = s.LineB + 12f;
            if (!Axis(s, link, p, way, back, on, out float junctionBefore, out float junctionAfter, out var ways)) return No("road ends");
            if (junctionBefore > s.LineA - JunctionClear || junctionAfter < s.LineB + JunctionClear) return No("junction");
            if (s.From > coreA || s.To < coreB) return No("road ends");
            foreach (var q in s.P) s.Reach = math.max(s.Reach, (float)math.distance(q, s.Mid));
            s.Reach += 6f;
            // the drawn road between the lines: one width, on the ground, nobody else's
            float min = float.MaxValue, max = 0f;
            for (float x = coreA; x <= coreB; x += 10f)
            {
                var q = s.At(x, 0f);
                if (!g.Nearest(new Utm33(q.x, q.y), 6, RoadLayer.Any, out var hit) || hit.Distance > 1.5 || !ways.Contains(hit.Id)) return No("other road");
                if (hit.Bridge || hit.Tunnel) return No("bridge or tunnel");
                min = math.min(min, hit.Half); max = math.max(max, hit.Half);
            }
            if (min < MinHalf - 0.01f || max > MaxHalf || max - min > 0.5f) return No("width");
            s.Half = min; s.WidestHalf = max;
            if (!asked)
            {
                for (float x = math.max(s.From, s.LineA - 60f); x + 20f <= math.min(s.To, s.LineB + 60f); x += 10f)
                    if (math.abs(s.RoadY(x + 20f) - s.RoadY(x)) > MaxGrade * 20f) return No("steep");
                if (Turn(s, coreA, coreB) > 30f || Sharpest(s, coreA, coreB) < 150f) return No("bend");
                if (!Seen(s, s.LineA - 110f, -RoadworksSite.LightBefore, 1) || !Seen(s, s.LineB + 110f, length + RoadworksSite.LightAfter, -1)) return No("not seen");
            }
            if (Beside(s, coreA, coreB, ways)) return No("road or rail beside");
            int posted = link.Kmh > 0 ? link.Kmh : KmhAt != null ? KmhAt(p) : 0;
            if (posted <= 0) posted = 80;
            if (posted < 50 || posted > 90) return No("limit");
            s.PostedKmh = posted; s.Kmh = RoadworksRules.LimitFor(posted);
            s.MakeLights();
            return s;
        }

        /// <summary>
        /// The centre line from <paramref name="back"/> m before <paramref name="p"/> to <paramref name="on"/> m past it along
        /// <paramref name="way"/>, over the joints of ways and the straightest way on at a junction, sampled every 5 m; with the nearest junction
        /// each side (in the site's metres). The axis may be shorter where the road ends.
        /// </summary>
        bool Axis(RoadworksSite s, RoadLink link, double2 p, double2 way, float back, float on, out float junctionBefore, out float junctionAfter, out HashSet<long> ways)
        {
            junctionBefore = float.NegativeInfinity; junctionAfter = float.PositiveInfinity;
            ways = new HashSet<long> { link.Id };
            int seg = 0; double best = double.MaxValue, at = 0;
            for (int i = 0; i + 1 < link.Points.Count; i++)
            {
                var a = link.Points[i]; var ab = link.Points[i + 1] - a;
                double t = math.saturate(math.dot(p - a, ab) / math.max(1e-9, math.lengthsq(ab)));
                double d = math.distancesq(a + ab * t, p);
                if (d < best) { best = d; seg = i; at = t; }
            }
            RoadLink reverse = null;
            foreach (var r in g.LinksFrom(link.To) ?? Array.Empty<RoadLink>()) if (r.Id == link.Id && r.To == link.From && r.Points.Count == link.Points.Count && math.distancesq(r.Points[0], link.Points[link.Points.Count - 1]) < 1e-6 && math.distancesq(r.Points[1], link.Points[link.Points.Count - 2]) < 1e-6) reverse = r;
            if (reverse == null) return false;
            bool fwd = math.dot(link.Points[seg + 1] - link.Points[seg], way) >= 0;
            var mid = math.lerp(link.Points[seg], link.Points[seg + 1], at);
            float midY = math.lerp(link.Heights[seg], link.Heights[seg + 1], (float)at);
            var ahead = new List<(double2 p, float y)> { (mid, midY) };
            var behind = new List<(double2 p, float y)> { (mid, midY) };
            float half = s.Length * 0.5f;
            float ja = Follow(fwd ? link : reverse, fwd ? seg + 1 : link.Points.Count - 1 - seg, ahead, on, ways);
            float jb = Follow(fwd ? reverse : link, fwd ? link.Points.Count - 1 - seg : seg + 1, behind, back, ways);
            junctionAfter = half + ja; junctionBefore = half - jb;
            behind.Reverse(); behind.RemoveAt(behind.Count - 1);
            float before = 0f;
            var line = behind; line.AddRange(ahead);
            // metres along it, 0 at the works' start
            for (int i = 0; i + 1 < line.Count - ahead.Count + 1; i++) before += (float)math.distance(line[i].p, line[i + 1].p);
            float total = before;
            for (int i = line.Count - ahead.Count; i + 1 < line.Count; i++) total += (float)math.distance(line[i].p, line[i + 1].p);
            s.From = half - before;
            int n = (int)math.floor(total / RoadworksSite.Step) + 1;
            if (n < 3) return false;
            s.P = new double2[n]; s.Y = new float[n];
            int k = 0; float k0 = 0f, len = (float)math.distance(line[0].p, line[1].p);
            for (int i = 0; i < n; i++)
            {
                float d = i * RoadworksSite.Step;
                while (d > k0 + len && k + 2 < line.Count) { k0 += len; k++; len = (float)math.distance(line[k].p, line[k + 1].p); }
                float t = len > 1e-4f ? math.saturate((d - k0) / len) : 0f;
                s.P[i] = math.lerp(line[k].p, line[k + 1].p, t); s.Y[i] = math.lerp(line[k].y, line[k + 1].y, t);
            }
            return true;
        }

        /// <summary>On along <paramref name="l"/> from its point <paramref name="i"/> for <paramref name="metres"/>; returns how far the first junction is (∞ none).</summary>
        float Follow(RoadLink l, int i, List<(double2 p, float y)> line, float metres, HashSet<long> ways)
        {
            float walked = 0f, junction = float.PositiveInfinity;
            for (int hops = 0; hops < 40; hops++)
            {
                for (; i < l.Points.Count; i++)
                {
                    float d = (float)math.distance(line[line.Count - 1].p, l.Points[i]);
                    if (d < 0.01f) continue;
                    walked += d; line.Add((l.Points[i], l.Heights[i]));
                    if (walked >= metres) return junction;
                }
                var outs = g.LinksFrom(l.To);
                if (outs == null) break;
                var t = math.normalizesafe(l.Points[l.Points.Count - 1] - l.Points[l.Points.Count - 2]);
                RoadLink next = null; double straight = 0.7;
                foreach (var o in outs)
                {
                    if (o.To == l.From && o.Id == l.Id || o.RoadClass > 4) continue;
                    double c = math.dot(t, math.normalizesafe(o.Points[1] - o.Points[0])) - 0.1 * math.abs(o.RoadClass - l.RoadClass);
                    if (c > straight) { straight = c; next = o; }
                }
                if ((outs.Count > 2 || next == null || next.Roundabout) && float.IsPositiveInfinity(junction)) junction = walked;
                if (next == null || next.Roundabout) break;
                if (float.IsPositiveInfinity(junction)) { if (!RoadFits(next)) junction = walked; else ways.Add(next.Id); }
                l = next; i = 1;
            }
            return junction;
        }

        /// <summary>Degrees the road turns between two places.</summary>
        static float Turn(RoadworksSite s, float a, float b)
        {
            double2 u = s.Tangent(a), v = s.Tangent(b);
            return math.degrees((float)math.abs(math.atan2(u.x * v.y - u.y * v.x, math.dot(u, v))));
        }

        /// <summary>The tightest radius (m) between two places, over ±15 m.</summary>
        static float Sharpest(RoadworksSite s, float a, float b)
        {
            float r = 1e4f;
            for (float x = a; x <= b; x += 5f)
            {
                double2 p = s.At(x - 15f, 0f), q = s.At(x, 0f), w = s.At(x + 15f, 0f);
                double area2 = math.abs((q.x - p.x) * (w.y - p.y) - (q.y - p.y) * (w.x - p.x));
                if (area2 > 1e-6) r = math.min(r, (float)(math.distance(p, q) * math.distance(q, w) * math.distance(p, w) / (2 * area2)));
            }
            return r;
        }

        /// <summary>A driver (eyes 1.1 m up) at <paramref name="from"/> sees the lamps (2.8 m up) at <paramref name="to"/>: no crest between, and
        /// the line of sight stays over the road and its verges.</summary>
        public static bool Seen(RoadworksSite s, float from, float to, int way)
        {
            if (from < s.From || from > s.To) return false;
            double2 a = s.At(from, way * s.Half * 0.5f), b = s.At(to, way * s.VergeLat);
            float ya = s.RoadY(from) + 1.1f, yb = s.RoadY(to) + 2.8f, d = math.abs(to - from);
            for (float x = 10f; x < d; x += 10f)
            {
                float at = from + math.sign(to - from) * x, t = x / d;
                if (s.RoadY(at) + 0.3f > math.lerp(ya, yb, t)) return false;
                if (!s.Project(math.lerp(a, b, t), out _, out float lat, 20f) || math.abs(lat) > s.OuterEdge + 3f) return false;
            }
            return true;
        }

        /// <summary>Another road within <see cref="RoadClear"/> m of the axis between two places, or a rail or path in or by the lane.</summary>
        bool Beside(RoadworksSite s, float a, float b, HashSet<long> ways)
        {
            double r = (b - a) * 0.5 + RoadClear + 10;
            var c = s.At((a + b) * 0.5f, 0f);
            foreach (long node in g.LinkNodes)
                foreach (var l in g.LinksFrom(node))
                {
                    if (l.From > l.To || ways.Contains(l.Id)) continue;
                    foreach (var p in l.Points)
                        if (math.distancesq(p, c) < r * r && s.Project(p, out float x, out _, (float)RoadClear) && x > a && x < b) return true;
                }
            float near = s.OuterEdge + 2f;
            foreach (var line in KeepOff)
                for (int i = 0; i + 1 < line.Count; i++)
                {
                    double2 p = new double2(line[i].E, line[i].N), q = new double2(line[i + 1].E, line[i + 1].N);
                    double len = math.distance(p, q);
                    if (math.distance((p + q) * 0.5, c) > r + len * 0.5) continue;
                    int n = (int)math.ceil(len / 4) + 1;
                    for (int k = 0; k <= n; k++) if (s.Project(math.lerp(p, q, (double)k / n), out float x, out _, near) && x > a && x < b) return true;
                }
            return false;
        }

        /// <summary>
        /// The test link's site (<c>&amp;works=N</c>): <paramref name="ahead"/> m on from <paramref name="from"/> towards <paramref name="heading"/>, or the
        /// first place after it within 3 km where one may stand; when none may, the first with room on the road.
        /// </summary>
        public RoadworksSite Ahead(double2 from, double2 heading, float ahead, bool oncoming, IReadOnlyList<double2> line = null)
        {
            var places = new List<double2>();
            if (line != null) { double run = 0; for (int i = 0; i < line.Count; i++) { if (i > 0) run += math.distance(line[i], line[i - 1]); if (run >= ahead && run < ahead + 3000 && (places.Count == 0 || math.distance(places[places.Count - 1], line[i]) >= 20)) places.Add(line[i]); } }
            else
            {
                var l = g.NearestLink(new Utm33(from.x, from.y), 60, out _, true);
                if (l == null) return No("no road at the start");
                var s = new RoadworksSite();
                if (!Axis(s, l, from, heading, 10f, ahead + 3000f, out _, out _, out _)) return No("no way on");
                if (s.To <= ahead) return No($"the road is known for {s.To:0} m only");
                for (float x = ahead; x < s.To; x += 20f) places.Add(s.At(x, 0f));
            }
            for (int pass = 0; pass < 2; pass++)
                foreach (var p in places)
                {
                    var l = g.NearestLink(new Utm33(p.x, p.y), 8, out int k, true);
                    if (l == null || !RoadFits(l)) { No("road not fit"); continue; }
                    var t = l.Points[math.min(k + 1, l.Points.Count - 1)] - l.Points[math.max(0, k - 1)];
                    var to = places.Count > 1 ? (p.Equals(places[places.Count - 1]) ? p - places[places.Count - 2] : places[places.IndexOf(p) + 1] - p) : heading;
                    if (math.dot(t, to) < 0) t = -t;
                    ulong h = RoadworksRules.Hash(l.Id, (long)(p.x / Cell) * 100003 + (long)(p.y / Cell), 0);
                    var starts = new List<double2>(StartsAndFinishes); StartsAndFinishes.Clear();
                    var site = Try(l, p, oncoming ? -t : t, 60f, h, pass == 1);
                    StartsAndFinishes.AddRange(starts);
                    if (site != null) return site;
                }
            return null;
        }
    }
}
