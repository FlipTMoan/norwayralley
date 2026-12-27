using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>
    /// The ground of a road, railway or path where a bridge passes over it. Kartverket's terrain model has many bridges in it: under Ring 3 at Gjerdrums vei (59.95343, 10.76628; owner 2026-12-26: "Bridge at point is
    /// a mess") it is 121.2 m, 115.7 m to both sides, so the road underneath climbed 5.5 m and the deck was lifted 5 m over that. Under a deck, and as far to both sides as its fill reaches in the 20 m model, a way's
    /// ground is what it is beyond, straight from one side to the other; never higher than the model's own.
    /// </summary>
    public sealed class DeckShadows
    {
        /// <summary>A/B switch for scans and tests: false takes the terrain model as it is.</summary>
        public static bool On = true;
        /// <summary>The model's cells are 20.48 m: a deck in it reaches this far (m) past its edge.</summary>
        public const double Smear = 22;
        const double Cell = 60;
        /// <summary>
        /// STOPGAP, 2026-12-27, out again when the roads are dug down under their bridges (tasks/lessons.md): bridges that keep the rules of before that day's release. With the new ones (the ground under a deck from both sides, a raised
        /// deck that comes down to a fixed end over its length) the bridge stands lower, but among other roads the road underneath does not follow, and at these 15 a car lost the room it had: at the first ten from 3 m and more to less, at
        /// the others, short of room before too, over 0.5 m. OSM way ids; RoomUnderBridgesTests looks for each in the map data at its place.
        /// </summary>
        public static readonly HashSet<long> AsBefore = new HashSet<long>(Rally.Core.LongKeys.Comparer)
        {
            75361241,              // Vesterveien, 58.13707, 7.96177
            254465339,             // Kastellveien, 58.46272, 8.76825
            40486889,              // over the motorway at 59.75236, 10.78451
            23992761,              // Reitbakkbrua, 63.32219, 10.26564
            40769870, 528938126,   // Opofte bru over the E39, 58.24250, 6.85709
            34682036,              // Kaivegen, 60.47925, 5.73439
            40674905,              // Klampavikvegen, 60.40386, 5.21355
            608336221,             // Austfjordvegen, 60.76659, 5.34947
            35221366,              // Bergje bru, 59.10585, 5.70171
            102200835, 315369820,  // Trondheimsveien, Sinsenkrysset, 59.93777, 10.78514
            150888055, 8367461,    // Lysaker bru, 59.90941, 10.62743
            534272390,             // Grauthelleren bru, 58.14160, 7.90538
        };
        readonly Dictionary<(int, int), List<(RoadWay way, int seg, double half)>> decks = new Dictionary<(int, int), List<(RoadWay, int, double)>>();
        readonly Dictionary<long, List<(RoadWay way, bool start)>> wayEnds; readonly Func<Utm33, float> ground;
        readonly Dictionary<RoadWay, (double[] st, List<(double a, double b, double ga, double gb)> under)> known = new Dictionary<RoadWay, (double[], List<(double, double, double, double)>)>();

        readonly Dictionary<RoadWay, List<(int seg, double u, RoadWay deck, int on, double v)>> crossed = new Dictionary<RoadWay, List<(int, double, RoadWay, int, double)>>();
        /// <summary>Where road bridges cross over a way: its segment and how far along that, the bridge's way, its segment and how far along that.</summary>
        public List<(int seg, double u, RoadWay deck, int on, double v)> Crossed(RoadWay way) { if (decks.Count == 0) return none; Of(way); return crossed[way]; }
        static readonly List<(int seg, double u, RoadWay deck, int on, double v)> none = new List<(int, double, RoadWay, int, double)>();

        /// <param name="bridges">every way that may be a bridge: roads, railways, paths</param><param name="wayEnds">the roads by their end nodes, to look on beyond a short way's end</param>
        public DeckShadows(IEnumerable<(RoadWay way, double half)> bridges, Dictionary<long, List<(RoadWay way, bool start)>> wayEnds, Func<Utm33, float> ground)
        {
            this.wayEnds = wayEnds; this.ground = ground; if (!On) return;
            foreach (var (w, half) in bridges)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2 || !Bridges.IsBridgeTag(w.Tags) || AsBefore.Contains(w.Id)) continue;
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                {
                    Utm33 a = w.Nodes[i], b = w.Nodes[i + 1];
                    for (int x = (int)math.floor(math.min(a.E, b.E) / Cell); x <= (int)math.floor(math.max(a.E, b.E) / Cell); x++)
                        for (int y = (int)math.floor(math.min(a.N, b.N) / Cell); y <= (int)math.floor(math.max(a.N, b.N) / Cell); y++)
                        { if (!decks.TryGetValue((x, y), out var l)) decks[(x, y)] = l = new List<(RoadWay, int, double)>(); l.Add((w, i, half)); }
                }
            }
        }

        /// <summary>The ground of a way at a station (raw arc length) where the model has <paramref name="g"/>.</summary>
        /// <param name="pin">a region border's station (NaN: none): only shadows that lie on the way and within <see cref="Known"/> of it count, those both regions know</param>
        public double At(RoadWay way, double s, double g, double pin = double.NaN)
        {
            if (decks.Count == 0) return g;
            var (st, under) = Of(way);
            foreach (var (a, b, ga, gb) in under) if (s > a && s < b && Counts(a, b, st, pin)) g = math.min(g, math.lerp(ga, gb, (s - a) / (b - a)));
            return g;
        }

        /// <summary>A region has the ways within <see cref="RoadGraph.TilePad"/> of it: a deck farther from the border than this (m) may be known to one of the two regions only, and the road stepped there.</summary>
        const double Known = RoadGraph.TilePad - 5;
        static bool Counts(double a, double b, double[] st, double pin) => double.IsNaN(pin) || a >= 0 && b <= st[st.Length - 1] && math.abs(a - pin) < Known && math.abs(b - pin) < Known;

        /// <summary>How much of a road's body stands over the ground at a station: none under a deck (it lies in the ground there, or it took 0.3-0.5 m of the headroom), all of it past the shadow.</summary>
        public double Body(RoadWay way, double s, double pin = double.NaN)
        {
            double b0 = 1; if (decks.Count == 0) return b0;
            var (st, under) = Of(way);
            foreach (var (a, b, _, _) in under) if (s > a && s < b && Counts(a, b, st, pin)) b0 = math.min(b0, 1 - math.smoothstep(0, 1, math.min(s - a, b - s) / Smear));
            return b0;
        }

        /// <summary>The same on a segment of the way, <paramref name="u"/> of it along.</summary>
        public double At(RoadWay way, int seg, double u, double g)
        {
            if (decks.Count == 0) return g;
            var st = Of(way).st; return At(way, math.lerp(st[seg], st[seg + 1], u), g);
        }

        (double[] st, List<(double a, double b, double ga, double gb)> under) Of(RoadWay way)
        {
            if (known.TryGetValue(way, out var k)) return k;
            int n = way.Nodes.Count; var p = new double2[n]; var st = new double[n]; for (int i = 0; i < n; i++) { p[i] = new double2(way.Nodes[i].E, way.Nodes[i].N); if (i > 0) st[i] = st[i - 1] + math.distance(p[i], p[i - 1]); }
            var under0 = new List<(int seg, double u, RoadWay deck, int on, double v)>(); var spans = new List<(double a, double b)>(); var under = new List<(double, double, double, double)>();
            if (!Bridges.IsBridgeTag(way.Tags) && Tunnels.KindOf(way.Tags) != TunnelKind.Tube)
            {
                var seen = new HashSet<(RoadWay, int)>(); long k0 = RoadGraph.NodeKey(way.Nodes[0]), k1 = RoadGraph.NodeKey(way.Nodes[n - 1]);
                for (int i = 0; i + 1 < n; i++)
                    for (int x = (int)math.floor(math.min(p[i].x, p[i + 1].x) / Cell); x <= (int)math.floor(math.max(p[i].x, p[i + 1].x) / Cell); x++)
                        for (int y = (int)math.floor(math.min(p[i].y, p[i + 1].y) / Cell); y <= (int)math.floor(math.max(p[i].y, p[i + 1].y) / Cell); y++)
                        {
                            if (!decks.TryGetValue((x, y), out var l)) continue;
                            foreach (var (d, seg, half) in l)
                            {
                                double2 a = new double2(d.Nodes[seg].E, d.Nodes[seg].N), v = new double2(d.Nodes[seg + 1].E, d.Nodes[seg + 1].N) - a, u = p[i + 1] - p[i], w = a - p[i]; double den = u.x * v.y - u.y * v.x; if (math.abs(den) < 1e-9) continue;
                                double t = (w.x * v.y - w.y * v.x) / den, q = (w.x * u.y - w.y * u.x) / den; if (t < 0 || t > 1 || q < 0 || q > 1) continue;
                                if (!seen.Add((d, i * 4096 + seg)) || Meets(d, k0, k1)) continue;
                                double sin = math.abs(den) / math.max(1e-9, math.length(u) * math.length(v)), at = st[i] + t * (st[i + 1] - st[i]), reach = half / math.max(0.3, sin) + Smear; spans.Add((at - reach, at + reach)); if (ProfileGrader.LaneSpecFor(d.Tags) != null) under0.Add((i, t, d, seg, q));
                            }
                        }
                spans.Sort((x, y) => x.a.CompareTo(y.a));
                for (int i = 0; i < spans.Count; i++)
                {
                    var (a, b) = spans[i]; while (i + 1 < spans.Count && spans[i + 1].a <= b) { i++; b = math.max(b, spans[i].b); }
                    double ga = Ground(way, p, st, a), gb = Ground(way, p, st, b); if (!double.IsNaN(ga) && !double.IsNaN(gb)) under.Add((a, b, ga, gb));
                }
            }
            crossed[way] = under0; return known[way] = (st, under);
        }

        static bool Meets(RoadWay d, long k0, long k1) { long a = RoadGraph.NodeKey(d.Nodes[0]), b = RoadGraph.NodeKey(d.Nodes[d.Nodes.Count - 1]); return a == k0 || a == k1 || b == k0 || b == k1; }

        /// <summary>The model's ground at a station of the way, on along the road that goes on straightest where the station lies past its end (a few ways at most; the last one's end when it stops).</summary>
        double Ground(RoadWay way, double2[] p, double[] st, double s)
        {
            int n = p.Length;
            for (int hop = 0; hop < 6; hop++)
            {
                if (s >= 0 && s <= st[n - 1]) { int i = 0; while (i + 2 < n && st[i + 1] < s) i++; var q = math.lerp(p[i], p[i + 1], math.saturate((s - st[i]) / math.max(1e-9, st[i + 1] - st[i]))); return Model(q); }
                bool atStart = s < 0; double past = atStart ? -s : s - st[n - 1]; double2 end = atStart ? p[0] : p[n - 1], dir = math.normalizesafe(end - (atStart ? p[1] : p[n - 2])); RoadWay on = null; bool start = false; double best = 0.7;
                if (wayEnds != null && wayEnds.TryGetValue(RoadGraph.NodeKey(new Utm33(end.x, end.y)), out var l))
                    foreach (var (w, from) in l)
                    {
                        if (w == way || w.Nodes.Count < 2 || Bridges.IsBridgeTag(w.Tags) || Tunnels.KindOf(w.Tags) == TunnelKind.Tube) continue;
                        var a = w.Nodes[from ? 0 : w.Nodes.Count - 1]; var b = w.Nodes[from ? 1 : w.Nodes.Count - 2]; double c = math.dot(dir, math.normalizesafe(new double2(b.E - a.E, b.N - a.N))); if (c > best) { best = c; on = w; start = from; }
                    }
                if (on == null) return Model(end);
                way = on; n = way.Nodes.Count; p = new double2[n]; st = new double[n]; for (int i = 0; i < n; i++) { p[i] = new double2(way.Nodes[i].E, way.Nodes[i].N); if (i > 0) st[i] = st[i - 1] + math.distance(p[i], p[i - 1]); }
                s = start ? past : st[n - 1] - past;
            }
            return double.NaN;
        }
        double Model(double2 q) => math.max(RoadGraph.MinGradeGround, ground(new Utm33(q.x, q.y)));
    }
}
